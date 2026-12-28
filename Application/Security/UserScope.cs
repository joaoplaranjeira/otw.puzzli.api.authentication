using System.Security.Claims;

namespace Application.Security;

public sealed class UserScope(ClaimsPrincipal principal)
{
    public long ActorId => long.TryParse(principal.FindFirst(ClaimTypes.NameIdentifier)?.Value ??
        principal.FindFirst("sub")?.Value, out var id) ? id : 0;
    public bool IsCurrent(Domain.Entities.User actor, IEnumerable<string> permissions) =>
        actor.IsActive && actor.CompanyId == CompanyId && Global == (actor.Profile == "Administrador Sistema") &&
        string.Equals(actor.Email, principal.FindFirst(ClaimTypes.Email)?.Value ?? principal.FindFirst("email")?.Value,
            StringComparison.OrdinalIgnoreCase) &&
        principal.FindAll("permissions").Select(c => c.Value).ToHashSet().SetEquals(permissions);
    public bool Matches(Domain.Entities.User actor, IEnumerable<string> permissions, string required) =>
        IsCurrent(actor, permissions) && principal.HasClaim("permissions", required);
    public bool Global => principal.Identity?.IsAuthenticated == true &&
        principal.FindFirst("isGlobalAdministrator")?.Value == "true";
    public Guid CompanyId => Guid.TryParse(principal.FindFirst("companyId")?.Value, out var company) ? company : Guid.Empty;
    public bool Allows(Guid company, string? profile) => Global ||
        (principal.Identity?.IsAuthenticated == true && CompanyId != Guid.Empty &&
         company == CompanyId && profile?.Trim() != "Administrador Sistema");
    public bool CanGrant(IEnumerable<string> permissions) =>
        Global || permissions.All(p => principal.HasClaim("permissions", p.Trim()));
}
