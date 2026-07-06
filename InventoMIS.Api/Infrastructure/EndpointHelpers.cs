using System.Security.Claims;
using FluentValidation;
using FluentValidation.Results;
using InventoMIS.Core.Common;

namespace InventoMIS.Api.Infrastructure;

public static class EndpointHelpers
{
    /// <summary>Authenticated user's integer id (Identity stores it in NameIdentifier).</summary>
    public static int GetUserId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new InvalidOperationException("Authenticated user has no integer id claim.");

    /// <summary>
    /// Server-side validation is mandatory (project constraint); returns a 400 result or null.
    /// Named distinctly from FluentValidation's own ValidateAsync, which would otherwise
    /// shadow this extension.
    /// </summary>
    public static async Task<IResult?> CheckAsync<T>(
        this IValidator<T> validator, T model, CancellationToken ct = default)
    {
        ValidationResult result = await validator.ValidateAsync(model, ct);
        return result.IsValid
            ? null
            : Results.ValidationProblem(result.ToDictionary());
    }
}

/// <summary>Translates domain-rule violations into 422s instead of 500s, app-wide.</summary>
public class DomainRuleExceptionHandler : Microsoft.AspNetCore.Diagnostics.IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not DomainRuleException domainException)
            return false;

        httpContext.Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        await httpContext.Response.WriteAsJsonAsync(new
        {
            title = "Business rule violation",
            detail = domainException.Message,
            status = StatusCodes.Status422UnprocessableEntity,
        }, cancellationToken);
        return true;
    }
}
