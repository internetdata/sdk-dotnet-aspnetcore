# [<img src="https://s3.internetdata.io/internetdata-public/brand/mark.svg" alt="InternetData" height="28"/>](https://internetdata.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) InternetData ASP.NET Core Middleware

[![NuGet](https://img.shields.io/nuget/v/InternetData.AspNetCore.svg)](https://www.nuget.org/packages/InternetData.AspNetCore)
[![license](https://img.shields.io/github/license/internetdata/sdk-dotnet-aspnetcore.svg)](LICENSE)

The official ASP.NET Core middleware for the [InternetData](https://internetdata.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) API.

It looks up the visitor behind each request, where they are, which network they come from and whether it's a VPN, a proxy, Tor or a hosting server, and puts the answer on `HttpContext`. Blocking is opt-in.

MVC, minimal APIs, Razor Pages and Blazor Server all sit on the same pipeline, so this covers all of them.

## Getting Started

```bash
dotnet add package InternetData.AspNetCore
```

Targets `net8.0`, so it loads on .NET 8 and every later runtime.

**Start with a free API key**, no card needed: create one in the [console](https://app.internetdata.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) and pass it in. A free key answers the basics on its organization's quota: the Tor, relay and anycast flags, the hostname, `location` to the country and `asn` without its `type`. Past the quota, each lookup fails (below) until the quota resets. A paid plan answers more, the company and its abuse contact, the VPN and proxy flags, the city, WHOIS, the services and more, at the volume you need ([pricing](https://internetdata.io/pricing?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore)).

```csharp
using InternetData.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

var apiKey = builder.Configuration["INTERNETDATA_API_KEY"];
if (string.IsNullOrWhiteSpace(apiKey))
{
    throw new InvalidOperationException("set INTERNETDATA_API_KEY to your API key");
}
var app = builder.Build();

app.UseInternetData(o => o.ApiKey = apiKey);

app.MapGet("/", (HttpContext context) =>
{
    var found = context.GetInternetData();
    return found?.Result is { } result ? $"Hello, visitor from {result.Location.CountryName}" : "Hello";
});

app.Run();
```

By default nothing is blocked. Every request carries a `Lookup` and your own code decides what it means: a currency to show, a sign-up to review, a page to keep from some countries.

## Blocking

Set a `BlockCondition` and a matching request is answered with `403` and never reaches your endpoints. `Condition` and `Bound` are in `InternetData.Middleware`:

```csharp
using InternetData.Middleware;

app.UseInternetData(o =>
{
    o.ApiKey = apiKey;
    o.BlockCondition = new[]
    {
        new Condition { ["location"] = new Condition { ["country"] = new[] { "CU", "IR", "KP" } } },
    };
});
```

A condition is written in the shape of a result, keyed by the same names the API uses, and only the members you name are considered, so it can refuse on anything in the answer. The country works on every plan, and so does the anycast one of these:

```csharp
// the network's type, on a paid plan
new Condition { ["asn"] = new Condition { ["type"] = "education" } }

// anycast space
new Condition { ["is_anycast"] = true }

// satellite space, or crawlers, monitors and scanners: a list is OR, on a paid plan that includes them
new[] { new Condition { ["is_satellite"] = true }, new Condition { ["is_bot"] = true } }

// an airport, hotel or campus network: `is_place` on a paid plan, `place` on a paid plan that includes it
new[] { new Condition { ["is_place"] = true }, new Condition { ["place"] = new Condition { ["category"] = "airport" } } }

// anonymity: VPN and Tor
new[] { new Condition { ["is_vpn"] = true }, new Condition { ["is_tor"] = true } }

// one provider
new Condition { ["is_vpn"] = true, ["vpn"] = new Condition { ["provider"] = "nordvpn" } }

// a numeric threshold
new Condition { ["dcproxy"] = new Condition { ["hits"] = Bound.Gte(5) } }
```

Values are matched by equality, strings without regard to case. An array means any-of. A member the answer holds as a list, such as `pubproxy.protocols` or the `web` rows, matches when any element does, so `new Condition { ["web"] = new Condition { ["port"] = 443 } }` refuses an address with a web server on 443. `Bound.Gte`, `Gt`, `Lte` and `Lt` compare numbers and chain into a range (`Bound.Gte(5).AndLt(100)`); every bound you give must hold. Members set to `false` or `null` are ignored, and so are such entries of an array, so a condition states the signals you act on; one that constrains nothing would match every request, and is refused when the app starts rather than silently blocking all your traffic. An empty list of conditions is refused too: leave `BlockCondition` unset to let everyone through.

Set the options in code, as above. Binding them from `appsettings.json` with the configuration binder is not supported: it reads a condition's values as text, so a `BlockCondition` bound that way blocks nobody, and it drops a misspelled key without a word. Keep single values such as the API key in configuration and read each one yourself.

Be careful with a rule on residential proxies or hosting: it also refuses people on iCloud Private Relay, Apple's service for iPhone and Mac users, whose addresses are often seen as both. Rather than block on those flags, leave them to your endpoint and test `IsRelay` first:

```csharp
app.MapPost("/signup", (HttpContext context) =>
{
    var result = context.GetInternetData()?.Result;
    if (result is { IsRelay: false } && (result.IsResproxy == true || result.IsHosting == true))
    {
        return Results.Ok("please confirm your email first");
    }
    return Results.Ok("welcome");
});
```

Replace the refusal with `OnBlocked`:

```csharp
o.OnBlocked = (context, lookup) =>
{
    context.Response.StatusCode = StatusCodes.Status451UnavailableForLegalReasons;
    return context.Response.WriteAsync("Not available in your country");
};
```

## Let a verified crawler through

A condition such as `is_bot` refuses Googlebot too. Set `AllowBots` and the middleware sends each request's own `User-Agent` with its lookup when it names a crawler; on a paid plan that includes the verdict, a request whose answer's verdict is `Verified` (the agent's operator vouches for this address) is never refused, whatever the condition matches, and the answer is still attached:

```csharp
app.UseInternetData(o =>
{
    o.ApiKey = apiKey;
    o.BlockCondition = new[] { new Condition { ["is_bot"] = true } };
    o.AllowBots = true;
});
```

The verdict is on the answer as `user_agent` (`lookup.Result.UserAgent`: the agent it names, its kind, and `Verified`, `Spoofed`, `Unverifiable` or `Not_bot`), so with `AllowBots` on a condition can refuse a forged crawler: `new Condition { ["user_agent"] = new Condition { ["verdict"] = "spoofed" } }`. Any other agent, or none, is not sent, since its verdict could only be `Not_bot`. One address is looked up with at most four crawler agents an hour: past those its lookup sends none, and a request passes as a crawler only where the answer's `Bot.Verified` is true. It is off by default, which keeps one cached answer per address rather than one per agent. The verdict needs a paid plan that includes it: a key on any other plan is never answered one, so nothing is let through and `OnMissingField` says so once.

`lookup.AgentWithheld` is `true` where a crawler's agent was not sent: past those four, or because its name came after the 1,024 bytes an agent is cut to. No verdict comes back for such a request, so a condition on the verdict cannot match it. To refuse there a request from an address that is no verified bot's (`Bot` is a paid member too, and on a plan without it this lets every request through), add this after `UseInternetData`:

```csharp
app.Use((context, next) =>
{
    if (context.GetInternetData() is { AgentWithheld: true, Result.Bot: { Verified: not true } })
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }
    return next(context);
});
```

## Where the client address comes from

This is the setting that decides whether any of the above works, and it is the one thing only you can get right.

By default the middleware uses `HttpContext.Connection.RemoteIpAddress`. **That is the socket peer** unless your pipeline has `UseForwardedHeaders`. If your app sits behind nginx, a load balancer, or a CDN, every visitor arrives wearing your proxy's address, and that is the address that gets looked up: every visitor gets your proxy's country and network, and if it is a hosting address, a hosting rule blocks everyone. nginx on the same machine is `127.0.0.1` and a load balancer usually has a private address, which the middleware answers locally without a lookup, as an address with no country, and logs a warning.

Either give ASP.NET Core the topology and let it resolve the address for you:

```csharp
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor,
    KnownProxies = { IPAddress.Parse("10.0.0.1") },
});
app.UseInternetData(/* ... */);   // after it, so the connection address is the visitor's
```

…or name the header your edge writes:

```csharp
o.IpSelector = IpSelectors.Header("CF-Connecting-IP");   // or True-Client-IP
```

That header is read from every connection, whatever your proxy settings, so name it only when your edge is the one way in: let only its published address ranges reach the app, or have your own proxy drop the header from every other connection. Otherwise a visitor who reaches the app directly picks the address that gets looked up.

`IpSelectors.ForwardedFor()` reads the left-most `X-Forwarded-For` entry. Be aware that the left-most entry is whatever the caller sent, because proxies append to that header, so it's only trustworthy when an edge you control overwrites it. If you know how many proxies sit in front, count from the right instead: `IpSelectors.ForwardedFor(1)` is the address your nearest proxy saw.

Anything else, pass your own function. It receives the `HttpContext` and returns an address:

```csharp
o.IpSelector = context => context.Request.Headers["X-Real-IP"].ToString();
```

If the address resolves to a private one, the middleware says so once, as a warning in your app's log (`OnWarn` takes it instead). That is expected on localhost and is the signal to fix your configuration anywhere else.

## When a lookup fails

The request is let through, and the reason is on `Lookup.Error`. Our outage should not become yours, so a network failure, a rate limit or a rejected key all fail open.

```csharp
var found = context.GetInternetData();
if (found?.Error is not null)
{
    logger.LogWarning(found.Error, "internetdata unavailable");
}
```

Set `FailClosed = true` to block instead. Private addresses are answered locally and never fail, so this will not lock you out in development.

**A spent quota is a failed lookup too**: a key past its organization's quota or overage cap. The API refuses it with a `429` and the client raises an `InternetDataException` whose `Kind` is `QuotaExceeded`. The request is let through with no answer attached (`FailClosed` refuses it) and `Lookup.Error` is the exception:

```csharp
if (found?.Error is InternetDataException { Kind: ErrorKind.QuotaExceeded })
{
    // the quota is spent until it resets
}
```

Failed lookups are also written to your app's log, so a site that fails open doesn't go unchecked without you knowing. Each kind of entry comes at most once a minute per middleware, however many requests fail:

- a spent quota, at error level, naming `quota_exceeded`. An answer that carries `cap_reached` set (none does today) raises a `CappedAnswerException<Result>` and is logged the same way.
- an API key that is refused, at error level, naming `unauthorized` or `forbidden`.
- a lookup that couldn't get through, as a warning, naming `network`, `server_error` or `rate_limited`.

A `bad_request` is not logged, since a visitor can cause one. The one exception is a `404`, which the API never answers an address with: it means your `BaseUrl` is wrong and nobody is being checked, and it's logged at error level. `OnError` takes the error entries and `OnWarn` the warnings, in place of the logger. A middleware started with no API key and no client of yours warns once that none is set.

## Cost and latency

Answers are cached per middleware for an hour, so a returning visitor costs nothing, and private addresses never leave the process. A cache miss is one request to our API, bounded at 2500 ms by default and not retried: on a request path, failing open quickly beats holding a visitor while we try again. Both are adjustable, and so is the cache, through a client you build yourself and pass as `Client`.

Mount it on the branch that matters rather than the whole app, or skip what you do not care about:

```csharp
o.Skip = context => context.Request.Path.StartsWithSegments("/healthz");
```

If you already hold an `InternetDataClient`, pass it as `Client` and the middleware will share it rather than building a second cache.

Beyond a few million distinct visitors a day, stop calling the API per request: look addresses up locally in [our databases](https://internetdata.io/databases?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore) instead.

## Absent is not false

The basics leave out `IsVpn`, `IsHosting`, `IsCdn`, the five proxy flags and the bot, carrier, satellite, SSH, SMTP, web, DNS resolver, BitTorrent and place flags, the detail behind them, the address's company and its abuse contact, and the paid members inside `Location` and `Asn`, such as `Location.City` and `Asn.Type`. A field your plan does not include is `null`, which means "not in your plan" rather than "checked, and no": `Result.IsBot`, `Result.Asn.Type`, `Result.Company` and `Result.Abuse` read `null` on an answer without them, never `false`, an empty string or an empty object. A condition on one of them is a plan gap the middleware reports, by the object's name for a member inside `company` or `abuse`, never a `false` it reads.

```csharp
found.Result.IsVpn == true   // when you only want the flag
```

A `BlockCondition` naming a member your plan does not serve, `location.city` in the basics included, can never match, so the middleware warns once instead of failing silently. Set `OnMissingField = MiddlewareOptions<HttpContext>.MissingField.Throw` to make it an error.

## Other Libraries

There are official InternetData client libraries available for many languages including PHP, Python, Go, Java, and Ruby. See our GitHub at https://github.com/internetdata for more.

## About InternetData

Geolocation, anonymity, ownership, network, service and domain data for any IP address, AS or domain, by API or as databases you download.

[<picture><source media="(prefers-color-scheme: dark)" srcset="https://s3.internetdata.io/internetdata-public/brand/logo-dark.svg"><img src="https://s3.internetdata.io/internetdata-public/brand/logo.svg" alt="InternetData" height="40"/></picture>](https://internetdata.io/?utm_source=readme&utm_medium=referral&utm_campaign=sdk-dotnet-aspnetcore)

## License

This project is licensed under the [MIT License](LICENSE).
