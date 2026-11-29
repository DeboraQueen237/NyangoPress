using System.Security.Claims;
using NyangoPress.Application.Inventory;

namespace NyangoPress.Api.Endpoints.Inventory;

/// <summary>Lit l'identifiant de l'utilisateur connecté dans le jeton JWT (claim NameIdentifier ou « sub »).</summary>
public sealed class HttpOperatorContext(IHttpContextAccessor accessor) : IOperatorContext
{
    public Guid? UserId
    {
        get
        {
            var user = accessor.HttpContext?.User;
            var raw = user?.FindFirstValue(ClaimTypes.NameIdentifier) ?? user?.FindFirstValue("sub");
            return Guid.TryParse(raw, out var id) ? id : null;
        }
    }
}
