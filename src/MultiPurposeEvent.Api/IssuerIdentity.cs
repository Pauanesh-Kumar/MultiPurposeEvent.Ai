using System.Globalization;
using System.Security.Claims;

namespace MultiPurposeEvent.Api;

internal static class IssuerIdentity
{
    public static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId)
    {
        userId = default;
        var claims = principal.FindAll("UserId").ToArray();
        if (principal.Identity?.IsAuthenticated != true || claims.Length != 1 ||
            !int.TryParse(claims[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var externalId) || externalId <= 0)
            return false;

        // The fixed prefix reserves a disjoint namespace for the issuer's positive integer IDs.
        userId = Guid.ParseExact($"b3c4d5e6-71fa-8a11-bc00-{externalId:x12}", "D");
        return true;
    }

    public static bool IsAdmin(ClaimsPrincipal principal)
    {
        var claims = principal.FindAll("IsAdmin").ToArray();
        return claims.Length == 1 && string.Equals(claims[0].Value, "True", StringComparison.OrdinalIgnoreCase);
    }
}
