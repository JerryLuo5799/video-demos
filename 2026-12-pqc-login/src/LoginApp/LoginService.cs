namespace LoginApp;

public enum LoginOutcome { Failed, SignedIn }

/// <summary>The password check shown in the video: verify with the old rule, migrate on success, then sign in.</summary>
public sealed class LoginService(ICredentialStore users, HybridPasswordHasher hasher)
{
    public async Task<(LoginOutcome Outcome, UserRecord? User)> LoginAsync(string userName, string password)
    {
        var user = await users.FindAsync(userName);
        if (user is null)
            return (LoginOutcome.Failed, null);

        var check = hasher.Verify(user.PasswordHash, password);
        if (!check.Succeeded)
            return (LoginOutcome.Failed, null);   // 输错：不改任何记录

        if (check.NeedsRehash)
        {
            var replacement = hasher.Hash(password);   // 用这次提交的密码 + 新的随机盐
            var updated = await users.TryReplaceHashAsync(user.Id, user.CredentialVersion, replacement);

            if (!updated)
            {
                // 记录在这期间被改过（别的登录已迁移，或密码被重置）：按最新记录再验证一次
                var current = await users.FindAsync(userName);
                if (current is null || !hasher.Verify(current.PasswordHash, password).Succeeded)
                    return (LoginOutcome.Failed, null);
                user = current;
            }
        }

        return (LoginOutcome.SignedIn, user);   // 记录写好以后才签发会话
    }
}
