using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace InternetData.AspNetCore.Tests;

/// <summary>
/// A transport that answers every lookup from one body and records what it was asked about, so
/// "never touched the network" is asserted rather than assumed.
/// </summary>
internal sealed class StubHandler : HttpMessageHandler
{
    private readonly string body;
    private readonly int status;
    private readonly List<string> asked = new();
    private readonly List<string> queries = new();
    private readonly IReadOnlyDictionary<string, string> headers;

    internal StubHandler(string body, int status = 200, IReadOnlyDictionary<string, string>? headers = null)
    {
        this.body = body;
        this.status = status;
        this.headers = headers ?? new Dictionary<string, string>();
    }

    /// <summary>The query of each request, as sent, in arrival order.</summary>
    internal IReadOnlyList<string> Queries
    {
        get
        {
            lock (asked)
            {
                return queries.ToArray();
            }
        }
    }

    /// <summary>Every address this handler was asked about, in arrival order.</summary>
    internal IReadOnlyList<string> Asked
    {
        get
        {
            lock (asked)
            {
                return asked.ToArray();
            }
        }
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var ip = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath.TrimStart('/'));
        lock (asked)
        {
            asked.Add(ip);
            queries.Add(request.RequestUri.Query);
        }
        var answer = new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(
                body.Replace("$IP", ip, StringComparison.Ordinal), Encoding.UTF8,
                "application/json"),
            RequestMessage = request,
        };
        foreach (var (name, value) in headers)
        {
            answer.Headers.TryAddWithoutValidation(name, value);
        }
        return Task.FromResult(answer);
    }
}

internal static class Stub
{
    /// <summary>A client whose every answer is <paramref name="body"/>.</summary>
    internal static (InternetDataClient Client, StubHandler Handler) Serving(
        string body, int status = 200, IReadOnlyDictionary<string, string>? headers = null)
    {
        var handler = new StubHandler(body, status, headers);
        var client = new InternetDataClient(new InternetDataClientOptions
        {
            CacheEnabled = false,
            Retries = 0,
            HttpClient = new HttpClient(handler),
        });
        return (client, handler);
    }

    /// <summary>
    /// The corpus's free answer for whichever address is asked about, with VPN IP's flag, the
    /// country and any other members a test names.
    /// </summary>
    /// <remarks>
    /// A served answer needs every member the spec requires, so a test's own members go over this
    /// one rather than standing alone. <paramref name="extra"/> is more members, written as they
    /// would follow another in the JSON object.
    /// </remarks>
    internal static string Lookup(bool? isVpn = null, string extra = "", string? country = null)
    {
        var answer = FreeAnswer();
        answer["ip"] = "$IP";
        if (isVpn is { } flag)
        {
            answer["is_vpn"] = flag;
        }
        if (country is not null)
        {
            answer["location"]!["country"] = country;
        }
        if (extra.Length > 0)
        {
            foreach (var (name, value) in JsonNode.Parse("{" + extra.TrimStart(',') + "}")!.AsObject())
            {
                answer[name] = value?.DeepClone();
            }
        }
        return answer.ToJsonString();
    }

    private static JsonObject FreeAnswer()
    {
        foreach (var c in Corpus.Data.GetProperty("lookup").EnumerateArray())
        {
            if (c.GetProperty("name").GetString() == "free-answer")
            {
                return JsonNode.Parse(c.GetProperty("body").GetRawText())!.AsObject();
            }
        }
        throw new InvalidOperationException("the corpus has no free-answer lookup case");
    }
}
