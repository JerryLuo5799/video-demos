using LoginApp;
using Xunit;

namespace LoginApp.Tests;

public class HasherTests
{
    private readonly HybridPasswordHasher _hasher = new();

    [Fact]
    public void Legacy_hash_verifies_and_asks_for_rehash()
    {
        var legacy = HybridPasswordHasher.HashLegacy("pw");
        Assert.Equal(new PasswordCheck(true, true), _hasher.Verify(legacy, "pw"));
        Assert.Equal(new PasswordCheck(false, false), _hasher.Verify(legacy, "wrong"));
        Assert.StartsWith("pbkdf2 (HMAC-SHA512, ", HybridPasswordHasher.Describe(legacy));
    }

    [Fact]
    public void New_hash_is_argon2id_with_owasp_parameters()
    {
        var hash = _hasher.Hash("pw");
        Assert.StartsWith("$argon2id$v=19$m=19456,t=2,p=1$", hash);
        Assert.Equal(new PasswordCheck(true, false), _hasher.Verify(hash, "pw"));
        Assert.Equal(new PasswordCheck(false, false), _hasher.Verify(hash, "wrong"));
        Assert.NotEqual(hash, _hasher.Hash("pw"));   // random salt
    }
}

public class LoginServiceTests
{
    private readonly HybridPasswordHasher _hasher = new();

    [Fact]
    public async Task Wrong_password_changes_nothing_right_password_migrates_once()
    {
        var store = new MemoryStore(HybridPasswordHasher.HashLegacy("pw"));
        var login = new LoginService(store, _hasher);

        Assert.Equal(LoginOutcome.Failed, (await login.LoginAsync("alice", "wrong")).Outcome);
        Assert.Equal(1, store.Record.CredentialVersion);

        Assert.Equal(LoginOutcome.SignedIn, (await login.LoginAsync("alice", "pw")).Outcome);
        Assert.Equal(2, store.Record.CredentialVersion);
        Assert.True(HybridPasswordHasher.IsArgon2id(store.Record.PasswordHash));

        Assert.Equal(LoginOutcome.SignedIn, (await login.LoginAsync("alice", "pw")).Outcome);
        Assert.Equal(2, store.Record.CredentialVersion);
    }

    [Fact]
    public async Task Stale_version_updates_zero_rows()
    {
        var store = new MemoryStore(HybridPasswordHasher.HashLegacy("pw"));
        Assert.False(await store.TryReplaceHashAsync(1, expectedVersion: 0, "x"));
        Assert.Equal(1, store.Record.CredentialVersion);
    }

    [Fact]
    public async Task Lost_update_after_password_reset_does_not_sign_in()
    {
        // Between our read and our write, an admin reset the password to something else.
        var store = new MemoryStore(HybridPasswordHasher.HashLegacy("pw"))
        {
            BeforeWrite = s => s.Record = s.Record with { PasswordHash = HybridPasswordHasher.HashLegacy("reset"), CredentialVersion = 2 }
        };
        var result = await new LoginService(store, _hasher).LoginAsync("alice", "pw");
        Assert.Equal(LoginOutcome.Failed, result.Outcome);
    }

    [Fact]
    public async Task Lost_update_after_parallel_migration_still_signs_in()
    {
        // Between our read and our write, another login with the same password already migrated the record.
        var store = new MemoryStore(HybridPasswordHasher.HashLegacy("pw"));
        store.BeforeWrite = s => s.Record = s.Record with { PasswordHash = _hasher.Hash("pw"), CredentialVersion = 2 };
        var result = await new LoginService(store, _hasher).LoginAsync("alice", "pw");
        Assert.Equal(LoginOutcome.SignedIn, result.Outcome);
        Assert.Equal(2, store.Record.CredentialVersion);
    }

    [Fact]
    public async Task Sqlite_conditional_update_rejects_stale_version_and_bumps_version()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pqc-login-{Guid.NewGuid():N}.db");
        try
        {
            var store = new SqliteCredentialStore($"Data Source={path};Pooling=False");
            await store.InitializeAsync("alice", "pw");
            await store.InitializeAsync("alice", "other");   // re-init must not reset the seeded row
            var user = (await store.FindAsync("alice"))!;
            Assert.Equal(1, user.CredentialVersion);
            Assert.True(_hasher.Verify(user.PasswordHash, "pw").Succeeded);

            Assert.True(await store.TryReplaceHashAsync(user.Id, 1, _hasher.Hash("pw")));
            Assert.False(await store.TryReplaceHashAsync(user.Id, 1, "stale write"));
            var after = (await store.FindAsync("alice"))!;
            Assert.Equal(2, after.CredentialVersion);
            Assert.True(HybridPasswordHasher.IsArgon2id(after.PasswordHash));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Stronger_or_malformed_argon2id_is_never_downgraded()
    {
        var stronger = Isopoh.Cryptography.Argon2.Argon2.Hash("pw", timeCost: 3, memoryCost: 32768, parallelism: 1,
            type: Isopoh.Cryptography.Argon2.Argon2Type.HybridAddressing);
        Assert.Equal(new PasswordCheck(true, false), _hasher.Verify(stronger, "pw"));
        Assert.Equal(new PasswordCheck(false, false), _hasher.Verify("$argon2id$v=19$m=999999999,t=1,p=1$AAAA$AAAA", "pw"));
        Assert.Equal(new PasswordCheck(false, false), _hasher.Verify("$argon2id$garbage", "pw"));
    }

    private sealed class MemoryStore(string hash) : ICredentialStore
    {
        public UserRecord Record { get; set; } = new(1, "alice", hash, 1);
        public Action<MemoryStore>? BeforeWrite { get; set; }

        public Task<UserRecord?> FindAsync(string userName) =>
            Task.FromResult<UserRecord?>(userName == Record.UserName ? Record : null);

        public Task<bool> TryReplaceHashAsync(long userId, long expectedVersion, string newHash)
        {
            BeforeWrite?.Invoke(this);
            BeforeWrite = null;
            if (Record.Id != userId || Record.CredentialVersion != expectedVersion)
                return Task.FromResult(false);
            Record = Record with { PasswordHash = newHash, CredentialVersion = Record.CredentialVersion + 1 };
            return Task.FromResult(true);
        }
    }
}
