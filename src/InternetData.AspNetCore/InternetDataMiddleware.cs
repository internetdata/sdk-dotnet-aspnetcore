using System;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using InternetData.Middleware;

namespace InternetData.AspNetCore;

/// <summary>How the ASP.NET Core middleware behaves.</summary>
/// <remarks>
/// Everything <see cref="MiddlewareOptions{TRequest}"/> has, plus how a blocked request is
/// answered. <see cref="MiddlewareOptions{TRequest}.AllowBots"/> sends each request's own
/// <c>User-Agent</c> header with its lookup. Errors (a spent quota, a refused API key) and warnings (a
/// lookup that could not get through among them) go to the app's <c>ILogger</c>, unless
/// <see cref="MiddlewareOptions{TRequest}.OnError"/> and <see cref="MiddlewareOptions{TRequest}.OnWarn"/>
/// say where they go.
/// </remarks>
public sealed class InternetDataOptions : MiddlewareOptions<HttpContext>
{
    /// <summary>
    /// Answers a request the condition matched. Defaults to <c>403</c> with a JSON body; the
    /// endpoint never runs either way.
    /// </summary>
    [JsonIgnore]
    public Func<HttpContext, Lookup, Task>? OnBlocked { get; set; }
}

/// <summary>
/// Looks up the visitor behind each request and optionally refuses it.
/// </summary>
/// <remarks>
/// Without a <c>BlockCondition</c> this only enriches: the answer lands on
/// <c>HttpContext.Items</c>, read with <see cref="HttpContextExtensions.GetInternetData"/>, and
/// what it means is your endpoint's decision.
/// </remarks>
public sealed class InternetDataMiddleware
{
    /// <summary>The <c>HttpContext.Items</c> key the answer is stored under.</summary>
    public const string ItemKey = "internetdata";

    // Written as text: a trimmed app turns reflection serialization off, and this body never varies.
    private const string Refusal = """{"error":"access denied"}""";

    private readonly RequestDelegate next;
    private readonly Core<HttpContext> core;
    private readonly Func<HttpContext, Lookup, Task> onBlocked;

    /// <summary>Built by <c>UseInternetData</c>, which refuses a misconfigured condition here.</summary>
    /// <param name="next">The rest of the pipeline.</param>
    /// <param name="options">How the middleware behaves.</param>
    /// <param name="logger">
    /// Where errors are logged when <c>OnError</c> is not set, and warnings when <c>OnWarn</c> is not: the
    /// app's own logger, resolved from its services.
    /// </param>
    public InternetDataMiddleware(
        RequestDelegate next, InternetDataOptions options, ILogger<InternetDataMiddleware>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.OnError is null && logger is not null)
        {
            options.OnError = message => logger.LogError("internetdata: {Message}", message);
        }
        if (options.OnWarn is null && logger is not null)
        {
            options.OnWarn = message => logger.LogWarning("internetdata: {Message}", message);
        }
        this.next = next;
        this.core = new Core<HttpContext>(options, IpSelectors.Default);
        this.onBlocked = options.OnBlocked ?? RefuseAsync;
    }

    /// <summary>Looks up one request's visitor, attaches the answer, and refuses or passes it on.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        // RequestAborted, so a visitor who hangs up does not hold a lookup open behind them. The
        // request's own User-Agent goes to the core, which sends it only with AllowBots on.
        Lookup? found = await core.EvaluateAsync(
                context, context.Request.Headers.UserAgent.ToString(), context.RequestAborted)
            .ConfigureAwait(false);
        if (found is null)
        {
            await next(context).ConfigureAwait(false);
            return;
        }
        context.Items[ItemKey] = found;
        if (found.Blocked)
        {
            await onBlocked(context, found).ConfigureAwait(false);
            return;
        }
        await next(context).ConfigureAwait(false);
    }

    private static Task RefuseAsync(HttpContext context, Lookup lookup)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/json";
        return context.Response.WriteAsync(Refusal);
    }
}
