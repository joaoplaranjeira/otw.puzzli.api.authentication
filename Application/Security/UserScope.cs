using System.Security.Claims;

namespace Application.Security;

public sealed class UserScope(ClaimsPrincipal principal)
{
    public long ActorId => long.TryParse(principal.FindFirst(ClaimTypes.NameIdentifier)?.Value ??
        principal.FindFirst("sub")?.Value, out var id) ? id : 0;
    public bool Matches(Domain.Entities.User actor, IEnumerable<string> permissions, string required) =>
        actor.IsActive && actor.CompanyId == CompanyId && Global == (actor.Profile == "Administrador Sistema") &&
        permissions.Contains(required) && principal.HasClaim("permissions", required) &&
        principal.FindAll("permissions").All(c => permissions.Contains(c.Value));
    public bool Global => principal.Identity?.IsAuthenticated == true &&
        principal.FindFirst("isGlobalAdministrator")?.Value == "true";
    public Guid CompanyId => Guid.TryParse(principal.FindFirst("companyId")?.Value, out var company) ? company : Guid.Empty;
    public bool Allows(Guid company, string? profile) => Global ||
        (principal.Identity?.IsAuthenticated == true && CompanyId != Guid.Empty &&
         company == CompanyId && profile?.Trim() != "Administrador Sistema");
    public bool CanGrant(IEnumerable<string> permissions) =>
        Global || permissions.All(p => principal.HasClaim("permissions", p.Trim()));
}
