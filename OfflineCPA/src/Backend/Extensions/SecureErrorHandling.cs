using Application.Support;
using Application.Uploads;
using Microsoft.AspNetCore.Diagnostics;

namespace Backend.Extensions;

/// <summary>
/// One place, every route: with the books locked, any route that needs the
/// database answers the same 400 the upload route returns, instead of a
/// generic 500. Every other exception stays exactly as it was.
/// </summary>
public sealed class VaultLockedExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not VaultLockedException)
        {
            return false;
        }

        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new { error = exception.Message }, cancellationToken);
        return true;
    }
}

/// <summary>
/// Remembers each unexpected error for the support file, then lets the next handler answer it.
/// A locked vault is a normal state, not an error, so it is skipped.
/// </summary>
public sealed class ErrorJournalHandler : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not VaultLockedException)
        {
            context.RequestServices.GetService<ErrorJournal>()?.Record(exception, DateTime.UtcNow);
        }

        return ValueTask.FromResult(false);
    }
}

public static class SecureErrorHandling
{
    public static IServiceCollection AddSecureErrorHandling(this IServiceCollection services)
    {
        services.AddProblemDetails();
        services.AddExceptionHandler<ErrorJournalHandler>();
        services.AddExceptionHandler<VaultLockedExceptionHandler>();
        return services;
    }

    public static WebApplication UseSecureErrorHandling(this WebApplication app)
    {
        app.UseExceptionHandler();
        return app;
    }
}
