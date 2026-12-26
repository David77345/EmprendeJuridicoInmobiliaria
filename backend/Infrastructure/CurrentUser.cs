using System.Security.Claims;

namespace Emprendemos.Infrastructure;

public sealed class CurrentUser(IHttpContextAccessor contextAccessor)
{
    private ClaimsPrincipal? Principal => contextAccessor.HttpContext?.User;
    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;
    public Guid? UserId => Guid.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    public string? Username => Principal?.Identity?.Name;
    public string? AccountType => Principal?.FindFirstValue("account_type");
    public string? IpAddress => contextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
    public string CorrelationId => contextAccessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
}
