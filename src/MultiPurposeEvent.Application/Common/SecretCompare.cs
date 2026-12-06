using System.Security.Cryptography;
using System.Text;

namespace MultiPurposeEvent.Application.Common;

public static class SecretCompare
{
    /// <summary>Constant-time comparison. Fails closed when nothing is provided or nothing is configured.</summary>
    public static bool Matches(string? provided, IEnumerable<string?> expected)
    {
        if (string.IsNullOrEmpty(provided)) return false;
        var p = Encoding.UTF8.GetBytes(provided);
        var ok = false;
        foreach (var e in expected.Where(e => !string.IsNullOrEmpty(e)))
            ok |= CryptographicOperations.FixedTimeEquals(p, Encoding.UTF8.GetBytes(e!));
        return ok;
    }
}
