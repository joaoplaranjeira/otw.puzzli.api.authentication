using System.Security.Claims;

namespace Application.Security;

public sealed class UserScope(ClaimsPrincipal principal)
{
    public bool Global => principal.Identity?.IsAuthenticated == true &&
        principal.FindFirst("isGlobalAdministrator")?.Value == "true";
    public Guid CompanyId => Guid.TryParse(principal.FindFirst("companyId")?.Value, out var company) ? company : Guid.Empty;
    public bool Allows(Guid company, string? profile) => Global ||
        (principal.Identity?.IsAuthenticated == true && CompanyId != Guid.Empty &&
         company == CompanyId && profile?.Trim() != "Administrador Sistema");
    public bool CanGrant(IEnumerable<string> permissions) =>
        Global || permissions.All(p => principal.HasClaim("permissions", p.Trim()));
}
