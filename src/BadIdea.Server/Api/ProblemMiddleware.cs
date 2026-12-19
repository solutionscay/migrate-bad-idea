using BadIdea.Contracts;
using Microsoft.AspNetCore.Diagnostics;

namespace BadIdea.Server.Api;

/// <summary>
/// Gives each refusal and each error as application/problem+json (RFC 9457) with a code and a text for the user.
/// The text of an exception goes to the log only: a response never contains text of the database or of the program.
/// </summary>
public sealed class ProblemMiddleware(RequestDelegate next, ILogger<ProblemMiddleware> log)
{
    public const string ContentType = "application/problem+json";

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception exception) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
        {
            var refusal = exception as RefusedException
                ?? Refusals.FromDatabase(exception, "this record")
                ?? (exception is BadHttpRequestException
                    ? Refusals.BadRequest("The request is not valid. Check the values and try again.")
                    : null);
            if (refusal is null)
            {
                log.LogError(exception, "{Method} {Path}: error.", context.Request.Method, context.Request.Path);
                refusal = new RefusedException(StatusCodes.Status500InternalServerError, ErrorCodes.ServerError,
                    "The server could not complete the request. Try again. If it happens again, tell the person who runs the server.");
            }
            else
            {
                log.LogInformation("{Method} {Path}: refused, {Code}.", context.Request.Method, context.Request.Path, refusal.Code);
            }
            context.Response.Clear();
            await WriteAsync(context, refusal);
        }
    }

    /// <summary>A 404 or 405 of the routing has no body. It gets one, so that each refusal has a code and a text.</summary>
    public static Task WriteStatusAsync(StatusCodeContext status)
    {
        var context = status.HttpContext;
        var refusal = context.Response.StatusCode switch
        {
            StatusCodes.Status404NotFound => Refusals.NotFound("This address does not exist on the server."),
            StatusCodes.Status405MethodNotAllowed => new RefusedException(StatusCodes.Status405MethodNotAllowed, ErrorCodes.BadRequest,
                "This address does not accept this kind of request."),
            _ => null,
        };
        return refusal is null ? Task.CompletedTask : WriteAsync(context, refusal);
    }

    public static Task WriteAsync(HttpContext context, RefusedException refusal)
    {
        context.Response.StatusCode = refusal.Status;
        var problem = new ApiProblem<object>($"urn:badidea:problem:{refusal.Code}", Title(refusal.Status), refusal.Status,
            refusal.Code, refusal.Detail, refusal.Errors, refusal.Current);
        return context.Response.WriteAsJsonAsync(problem, ApiJson.Options, ContentType);
    }

    private static string Title(int status) => status switch
    {
        400 => "The request is not valid.",
        404 => "Not found.",
        405 => "The request is not valid.",
        409 => "The server refused the request.",
        422 => "A value is not valid.",
        _ => "The server could not complete the request.",
    };
}
