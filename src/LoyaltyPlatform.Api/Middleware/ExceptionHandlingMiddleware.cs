using System.Text.Json;
using LoyaltyPlatform.Application.Models;
using LoyaltyPlatform.Domain.Common;

namespace LoyaltyPlatform.Api.Middleware;

/// <summary>
/// One place that turns exceptions into problem responses. Domain rules map to 400/403/404/409;
/// a wallet that is not configured maps to 501 with an explanation, never a fake success.
/// </summary>
public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private readonly bool _exposeDetails;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger,
        IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
        // Full detail in Development and Testing only; production responses stay opaque.
        _exposeDetails = environment.IsDevelopment() || environment.IsEnvironment("Testing");
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (DomainException ex)
        {
            await WriteAsync(context, MapStatus(ex.Code), ex.Code, ex.Message);
        }
        catch (WalletNotConfiguredException ex)
        {
            await WriteAsync(context, StatusCodes.Status501NotImplemented, "wallet_not_configured", ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            await WriteAsync(context, StatusCodes.Status403Forbidden, "forbidden", ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error on {Method} {Path}", context.Request.Method, context.Request.Path);
            await WriteAsync(context, StatusCodes.Status500InternalServerError, "internal_error",
                _exposeDetails
                    ? $"{ex.GetType().Name}: {ex.Message} | inner: {ex.InnerException?.Message}"
                    : "Something went wrong. The error has been logged.");
        }
    }

    private static int MapStatus(string code) => code switch
    {
        "not_found" => StatusCodes.Status404NotFound,
        "forbidden" => StatusCodes.Status403Forbidden,
        "card_inactive" => StatusCodes.Status409Conflict,
        "already_reversed" => StatusCodes.Status409Conflict,
        "not_reversible" => StatusCodes.Status409Conflict,
        "concurrency_conflict" => StatusCodes.Status409Conflict,
        "daily_limit_reached" => StatusCodes.Status409Conflict,
        "insufficient_balance" => StatusCodes.Status409Conflict,
        "insufficient_points" => StatusCodes.Status409Conflict,
        "insufficient_stamps" => StatusCodes.Status409Conflict,
        "reward_out_of_stock" => StatusCodes.Status409Conflict,
        "reward_limit_reached" => StatusCodes.Status409Conflict,
        "reward_inactive" => StatusCodes.Status409Conflict,
        "reward_expired" => StatusCodes.Status409Conflict,
        "reward_not_started" => StatusCodes.Status409Conflict,
        "reward_mispriced" => StatusCodes.Status409Conflict,
        "email_taken" => StatusCodes.Status409Conflict,
        "slug_taken" => StatusCodes.Status409Conflict,
        "phone_taken" => StatusCodes.Status409Conflict,
        "branch_code_taken" => StatusCodes.Status409Conflict,
        "employee_code_taken" => StatusCodes.Status409Conflict,
        "program_name_taken" => StatusCodes.Status409Conflict,
        "rule_code_taken" => StatusCodes.Status409Conflict,
        "invalid_qr" => StatusCodes.Status400BadRequest,
        "duplicate_scan" => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest
    };

    private static async Task WriteAsync(HttpContext context, int status, string code, string message)
    {
        if (context.Response.HasStarted)
            return;

        context.Response.Clear();
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";

        var payload = JsonSerializer.Serialize(new
        {
            type = $"https://httpstatuses.io/{status}",
            title = code,
            status,
            detail = message,
            traceId = context.TraceIdentifier
        });

        await context.Response.WriteAsync(payload);
    }
}
