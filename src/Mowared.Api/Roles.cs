using Microsoft.AspNetCore.Authorization;
using Mowared.Domain;

namespace Mowared.Api;

public static class Roles
{
    /// <summary>People who may see prices.</summary>
    public static void Buyers(AuthorizationPolicyBuilder policy) =>
        policy.RequireRole(nameof(UserRole.ProcurementOfficer), nameof(UserRole.Manager));

    public static void Managers(AuthorizationPolicyBuilder policy) => policy.RequireRole(nameof(UserRole.Manager));
}
