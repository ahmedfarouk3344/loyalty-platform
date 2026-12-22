using LoyaltyPlatform.Application.Abstractions;

namespace LoyaltyPlatform.Api.Middleware;

/// <summary>
/// Resolves the tenant for the request from the validated JWT's tenant_id claim.
///
/// This is the only place a tenant is established for an authenticated request. A tenant id in a
/// header, query string or body is ignored on purpose: if it were trusted, one business could read
/// another's customers by changing one character in a request.
/// </summary>
public sealed class TenantResolutionMiddleware
{
    private readonly RequestDelegate _next;

    public TenantResolutionMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, ITenantContext tenantContext)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var claim = context.User.FindFirst("tenant_id")?.Value;
            if (Guid.TryParse(claim, out var tenantId) && tenantId != Guid.Empty)
                tenantContext.Resolve(tenantId, null);
        }

        await _next(context);
    }
}
