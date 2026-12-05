using System.Text.RegularExpressions;
using Isopoh.Cryptography.Argon2;
using Microsoft.AspNetCore.Identity;

namespace LoginApp;

/// <summary>Result of checking a submitted password against a stored hash.</summary>
public readonly record struct PasswordCheck(bool Succeeded, bool NeedsRehash);

/// <summary>
/// Reads both the legacy ASP.NET Core Identity V3 format (PBKDF2) and the new Argon2id format,
/// and writes only Argon2id.
/// </summary>
public sealed partial class HybridPasswordHasher
{
    // Policy: OWASP Password Storage Cheat Sheet minimum for Argon2id (19 MiB, 2 iterations, 1 lane).
    public const int MemoryKiB = 19456;
    public const int Iterations = 2;
    public const int Parallelism = 1;

    // Refuse stored parameters above these before doing any work (a tampered row must not exhaust memory).
    private const int MaxMemoryKiB = 1 << 20;   // 1 GiB
    private const int MaxIterations = 10;
    private const int MaxParallelism = 8;

    private static readonly PasswordHasher<object> Legacy = new();

    public PasswordCheck Verify(string storedHash, string password)
    {
        try
        {
            if (TryReadArgon2id(storedHash, out var m, out var t, out var p))
            {
                if (m > MaxMemoryKiB || t > MaxIterations || p > MaxParallelism)
                    return new PasswordCheck(false, false);
                var ok = Argon2.Verify(storedHash, password);
                // Rehash only when the stored cost is below policy; never replace a stronger hash with a weaker one.
                return new PasswordCheck(ok, ok && (m < MemoryKiB || t < Iterations));
            }

            // Legacy: Identity V3 (PBKDF2). Any success means "migrate to Argon2id".
            var legacy = Legacy.VerifyHashedPassword(null!, storedHash, password);
            var succeeded = legacy is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
            return new PasswordCheck(succeeded, succeeded);
        }
        catch (FormatException)
        {
            return new PasswordCheck(false, false);   // malformed stored hash: treat as a failed login
        }
    }

    public string Hash(string password) => Argon2.Hash(
        password,
        timeCost: Iterations,
        memoryCost: MemoryKiB,
        parallelism: Parallelism,
        type: Argon2Type.HybridAddressing);

    /// <summary>Hash in the legacy format; only used to seed the old demo account.</summary>
    public static string HashLegacy(string password) => Legacy.HashPassword(null!, password);

    public static bool IsArgon2id(string storedHash) => storedHash.StartsWith("$argon2id$", StringComparison.Ordinal);

    [GeneratedRegex(@"^\$argon2id\$v=19\$m=(\d{1,9}),t=(\d{1,9}),p=(\d{1,3})\$[A-Za-z0-9+/]+\$[A-Za-z0-9+/]+$")]
    private static partial Regex Argon2idPhc();

    private static bool TryReadArgon2id(string storedHash, out int m, out int t, out int p)
    {
        m = t = p = 0;
        if (!IsArgon2id(storedHash))
            return false;
        var match = Argon2idPhc().Match(storedHash);
        if (!match.Success)
            throw new FormatException("Malformed Argon2id hash.");
        m = int.Parse(match.Groups[1].Value);
        t = int.Parse(match.Groups[2].Value);
        p = int.Parse(match.Groups[3].Value);
        return true;
    }

    /// <summary>A label that is safe to show on screen: algorithm and parameters, never the hash itself.</summary>
    public static string Describe(string storedHash)
    {
        try
        {
            if (TryReadArgon2id(storedHash, out var m, out var t, out var p))
                return $"argon2id (m={m},t={t},p={p})";

            var bytes = Convert.FromBase64String(storedHash);
            if (bytes.Length > 13 && bytes[0] == 0x01)
            {
                var prf = ReadUInt32BigEndian(bytes, 1) switch { 0 => "SHA1", 1 => "SHA256", 2 => "SHA512", var x => $"prf{x}" };
                return $"pbkdf2 (HMAC-{prf}, {ReadUInt32BigEndian(bytes, 5)} iterations)";
            }
        }
        catch (FormatException) { }
        return "unknown";
    }

    private static uint ReadUInt32BigEndian(byte[] b, int i) =>
        (uint)(b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3]);
}
