using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using InternetData.Middleware;

using Xunit;

namespace InternetData.AspNetCore.Tests;

/// <summary>
/// The adapter through a real ASP.NET Core pipeline, plus the shared conformance corpus asserted
/// end to end rather than against the core directly.
/// </summary>
/// <remarks>
/// TestServer leaves <c>Connection.RemoteIpAddress</c> null, because nothing dialled a socket. A
/// terminal middleware sets it, which is also the only honest way to write "the socket peer said
/// X while the header claimed Y" - the case the default selector exists for.
/// </remarks>
public class MiddlewareTests
{
    private const string PublicIp = "45.83.91.1";

    // The README's first condition.
    private static readonly Condition[] Countries =
    {
        new Condition { ["location"] = new Condition { ["country"] = new[] { "CU", "IR", "KP" } } },
    };

    [Fact]
    public async Task EnrichesTheRequestAndLeavesTheDecisionToTheApp()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup(isVpn: true));
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = _ => PublicIp;
        });

        var body = await Json(host, "/");

        Assert.True(body.GetProperty("attached").GetBoolean());
        Assert.Equal("AT", body.GetProperty("country").GetString());
        Assert.True(body.GetProperty("is_vpn").GetBoolean());
        Assert.Equal(PublicIp, body.GetProperty("ip").GetString());
        Assert.Equal(new[] { PublicIp }, handler.Asked);
    }

    // The free answer carries neither company nor abuse: it is attached, each reads null, and a
    // condition on the company is a plan gap that never matches, never an error.
    [Fact]
    public async Task AnAnswerWithoutCompanyOrAbuseIsAttachedAndNeverBlocksOnThem()
    {
        var (client, _) = Stub.Serving(Stub.Lookup());
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[]
            {
                new Condition { ["company"] = new Condition { ["name"] = "Google LLC" } },
            };
        });

        var response = await host.GetTestClient().GetAsync("/");
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.GetProperty("attached").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("company").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("abuse").ValueKind);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("error").ValueKind);
    }

    [Fact]
    public async Task BlocksWhenTheConditionMatchesAndPassesWhenItDoesNot()
    {
        var (iran, _) = Stub.Serving(Stub.Lookup(country: "IR"));
        using var blocking = await Host(o =>
        {
            o.Client = iran;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = Countries;
        });

        var refused = await blocking.GetTestClient().GetAsync("/");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("""{"error":"access denied"}""", await refused.Content.ReadAsStringAsync());

        var (austria, _) = Stub.Serving(Stub.Lookup(country: "AT"));
        using var passing = await Host(o =>
        {
            o.Client = austria;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = Countries;
        });
        Assert.Equal(HttpStatusCode.OK,
            (await passing.GetTestClient().GetAsync("/")).StatusCode);
    }

    // Through 3.0.17 an entry of false was compared with the visitor, so this refused everyone who
    // is not on Tor.
    [Fact]
    public async Task AnAlternativeNamingNothingBlocksNobody()
    {
        var (client, _) = Stub.Serving(Stub.Lookup(isVpn: true));
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[] { new Condition { ["is_tor"] = new[] { true, false } } };
        });

        Assert.Equal(HttpStatusCode.OK, (await host.GetTestClient().GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task AnEmptyConditionListStopsTheAppStarting()
    {
        var refused = await Assert.ThrowsAsync<ArgumentException>(
            () => Host(o => o.BlockCondition = Array.Empty<Condition>()));

        Assert.Contains("empty list", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AConditionReachesTheEvidenceFields()
    {
        var (nord, _) = Stub.Serving(Stub.Lookup(isVpn: true, extra: ""","vpn":{"provider":"nordvpn"}"""));
        using var other = await Host(o =>
        {
            o.Client = nord;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[]
            {
                new Condition { ["vpn"] = new Condition { ["provider"] = "mullvad" } },
            };
        });
        Assert.Equal(HttpStatusCode.OK, (await other.GetTestClient().GetAsync("/")).StatusCode);

        var (mullvad, _) = Stub.Serving(Stub.Lookup(isVpn: true, extra: ""","vpn":{"provider":"MULLVAD"}"""));
        using var cased = await Host(o =>
        {
            o.Client = mullvad;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = new[]
            {
                new Condition { ["vpn"] = new Condition { ["provider"] = "mullvad" } },
            };
        });
        Assert.Equal(HttpStatusCode.Forbidden,
            (await cased.GetTestClient().GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task OnBlockedReplacesTheRefusal()
    {
        var (client, _) = Stub.Serving(Stub.Lookup(country: "IR"));
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = Countries;
            o.OnBlocked = (context, lookup) =>
            {
                context.Response.StatusCode = StatusCodes.Status451UnavailableForLegalReasons;
                return context.Response.WriteAsync(lookup.Result!.Location.Country);
            };
        });

        var answer = await host.GetTestClient().GetAsync("/");
        Assert.Equal(451, (int)answer.StatusCode);
        Assert.Equal("IR", await answer.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SkipLeavesTheRequestUntouched()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup(country: "IR"));
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = Countries;
            o.Skip = context => context.Request.Path.StartsWithSegments("/healthz");
        });

        var body = await Json(host, "/healthz");
        Assert.False(body.GetProperty("attached").GetBoolean());
        Assert.Empty(handler.Asked);
    }

    [Fact]
    public async Task AFailingLookupLetsTheVisitorThrough()
    {
        var (failing, _) = Stub.Serving("""{"error":"boom"}""", 500);
        using var host = await Host(o =>
        {
            o.Client = failing;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = Countries;
        });

        var body = await Json(host, "/");
        Assert.Equal("InternetDataException", body.GetProperty("error").GetString());
    }

    // The API's connection is reset part way through its answer, over a real socket. That is a
    // failed lookup like any other, so the visitor gets the page rather than an error.
    [Fact]
    public async Task AConnectionResetMidAnswerStillServesThePage()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var serving = Task.Run(async () =>
        {
            using var socket = await listener.AcceptSocketAsync();
            await socket.ReceiveAsync(new byte[8192]);
            await socket.SendAsync(Encoding.ASCII.GetBytes(
                "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 100\r\n\r\n{\"ip\":"));
            await Task.Delay(200);
            socket.LingerState = new LingerOption(true, 0);
        });
        using var client = new InternetDataClient(new InternetDataClientOptions
        {
            BaseUrl = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}",
            CacheEnabled = false,
            Retries = 0,
        });
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = _ => PublicIp;
            o.BlockCondition = Countries;
        });

        var body = await Json(host, "/");

        Assert.True(body.GetProperty("attached").GetBoolean());
        Assert.Equal("InternetDataException", body.GetProperty("error").GetString());
        await serving;
    }

    // The corpus's capped case through the pipeline: a capped lookup is a failed one. The request
    // passes with no answer attached (a middleware that failed closed refuses it), and the app's logger
    // hears one error-level entry naming quota_exceeded however many requests fail open.
    [Fact]
    public async Task ACappedLookupFailsOpenWithNoAnswerAndIsLoggedAtErrorLevelOnce()
    {
        var capped = Corpus.Data.GetProperty("middleware").GetProperty("capped");
        var log = capped.GetProperty("expect").GetProperty("log");
        var body = capped.GetProperty("body").GetRawText();
        var ip = capped.GetProperty("body").GetProperty("ip").GetString()!;
        var logs = new CapturedLogs();
        var (client, handler) = Stub.Serving(body);
        using var open = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = _ => ip;
                o.BlockCondition = Countries;
            },
            logs: logs);

        for (var request = 0; request < 5; request++)
        {
            var answer = await open.GetTestClient().GetAsync("/");
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            var json = JsonDocument.Parse(await answer.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal(JsonValueKind.Null, json.GetProperty("country").ValueKind);
            Assert.StartsWith("CappedAnswerException", json.GetProperty("error").GetString(), StringComparison.Ordinal);
        }

        Assert.Equal(5, handler.Asked.Count);
        var entry = Assert.Single(logs.Entries);
        Assert.Equal(Enum.Parse<LogLevel>(log.GetProperty("level").GetString()!, ignoreCase: true), entry.Level);
        Assert.Contains(log.GetProperty("names").GetString()!, entry.Message, StringComparison.Ordinal);

        var (again, _) = Stub.Serving(body);
        using var closed = await Host(
            o =>
            {
                o.Client = again;
                o.IpSelector = _ => ip;
                o.BlockCondition = Countries;
                o.FailClosed = true;
            },
            logs: logs);
        Assert.Equal(HttpStatusCode.Forbidden, (await closed.GetTestClient().GetAsync("/")).StatusCode);
    }

    // OnError says where a capped lookup is logged, in place of the app's logger.
    [Fact]
    public async Task OnErrorTakesTheCappedLookupsLogInPlaceOfTheLogger()
    {
        var capped = Corpus.Data.GetProperty("middleware").GetProperty("capped").GetProperty("body");
        var logs = new CapturedLogs();
        var heard = new List<string>();
        var (client, _) = Stub.Serving(capped.GetRawText());
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = _ => capped.GetProperty("ip").GetString()!;
                o.OnError = heard.Add;
            },
            logs: logs);

        await host.GetTestClient().GetAsync("/");

        Assert.Contains("quota_exceeded", Assert.Single(heard), StringComparison.Ordinal);
        Assert.Empty(logs.Entries);
    }

    // The corpus's spent-quota case through the pipeline: the key's 429 is a failed lookup. The request
    // passes with no answer attached and the error on the lookup (a middleware that failed closed
    // refuses it), and the app's logger hears one error-level entry naming quota_exceeded however many
    // requests fail open.
    [Fact]
    public async Task ASpentQuotaFailsOpenWithNoAnswerAndIsLoggedAtErrorLevelOnce()
    {
        var spent = Corpus.Data.GetProperty("middleware").GetProperty("quotaSpent");
        var log = spent.GetProperty("expect").GetProperty("log");
        var condition = new Condition();
        foreach (var term in spent.GetProperty("condition").EnumerateObject())
        {
            condition[term.Name] = term.Value.GetBoolean();
        }
        var logs = new CapturedLogs();
        var (client, handler) = Stub.Serving(spent.GetProperty("body").GetRawText(), spent.GetProperty("status").GetInt32());
        using var open = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = _ => PublicIp;
                o.BlockCondition = [condition];
            },
            logs: logs);

        for (var request = 0; request < 5; request++)
        {
            var answer = await open.GetTestClient().GetAsync("/");
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            var json = JsonDocument.Parse(await answer.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal(JsonValueKind.Null, json.GetProperty("country").ValueKind);
            Assert.Equal("InternetDataException", json.GetProperty("error").GetString());
        }

        Assert.Equal(5, handler.Asked.Count);
        var entry = Assert.Single(logs.Entries);
        Assert.Equal(Enum.Parse<LogLevel>(log.GetProperty("level").GetString()!, ignoreCase: true), entry.Level);
        Assert.Contains(log.GetProperty("names").GetString()!, entry.Message, StringComparison.Ordinal);

        var (again, _) = Stub.Serving(spent.GetProperty("body").GetRawText(), spent.GetProperty("status").GetInt32());
        using var closed = await Host(
            o =>
            {
                o.Client = again;
                o.IpSelector = _ => PublicIp;
                o.BlockCondition = [condition];
                o.FailClosed = true;
            },
            logs: logs);
        Assert.Equal(HttpStatusCode.Forbidden, (await closed.GetTestClient().GetAsync("/")).StatusCode);
    }

    // OnError says where a spent quota is logged, in place of the app's logger.
    [Fact]
    public async Task OnErrorTakesTheSpentQuotasLogInPlaceOfTheLogger()
    {
        var spent = Corpus.Data.GetProperty("middleware").GetProperty("quotaSpent");
        var logs = new CapturedLogs();
        var heard = new List<string>();
        var (client, _) = Stub.Serving(spent.GetProperty("body").GetRawText(), spent.GetProperty("status").GetInt32());
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = _ => PublicIp;
                o.OnError = heard.Add;
            },
            logs: logs);

        await host.GetTestClient().GetAsync("/");

        Assert.Contains("quota_exceeded", Assert.Single(heard), StringComparison.Ordinal);
        Assert.Empty(logs.Entries);
    }

    public static TheoryData<string> FailedLookups()
    {
        var data = new TheoryData<string>();
        foreach (var c in Corpus.Data.GetProperty("middleware").GetProperty("failedLookups")
                     .GetProperty("cases").EnumerateArray())
        {
            data.Add(c.GetProperty("name").GetString()!);
        }
        return data;
    }

    // Through the pipeline: the request is let through (refused when failing closed), and the app's
    // logger hears of it once however many requests fail, save for a bad request.
    [Theory]
    [MemberData(nameof(FailedLookups))]
    public async Task AFailedLookupIsSaidInTheAppsLog(string name)
    {
        var failed = Corpus.Data.GetProperty("middleware").GetProperty("failedLookups");
        var c = failed.GetProperty("cases").EnumerateArray()
            .Single(one => one.GetProperty("name").GetString() == name);
        var headers = c.GetProperty("headers").EnumerateObject()
            .ToDictionary(h => h.Name, h => h.Value.GetString()!);
        var log = c.GetProperty("log");
        foreach (var failClosed in new[] { false, true })
        {
            var logs = new CapturedLogs();
            var (client, _) = Stub.Serving(
                c.GetProperty("body").GetRawText(), c.GetProperty("status").GetInt32(), headers);
            using var host = await Host(
                o =>
                {
                    o.Client = client;
                    o.IpSelector = _ => PublicIp;
                    o.BlockCondition = Countries;
                    o.FailClosed = failClosed;
                },
                logs: logs);

            for (var request = 0; request < 3; request++)
            {
                var answer = await host.GetTestClient().GetAsync("/");
                Assert.Equal(failClosed ? HttpStatusCode.Forbidden : HttpStatusCode.OK, answer.StatusCode);
            }

            if (log.ValueKind == JsonValueKind.Null)
            {
                Assert.Empty(logs.Entries);
                continue;
            }
            var entry = Assert.Single(logs.Entries);
            Assert.Equal(
                log.GetProperty("level").GetString() == "error" ? LogLevel.Error : LogLevel.Warning, entry.Level);
            Assert.StartsWith(
                $"internetdata: a lookup raised {log.GetProperty("names").GetString()}", entry.Message,
                StringComparison.Ordinal);
        }
    }

    // A BaseUrl that names no lookup API, served over a real socket: every lookup is a 404, the
    // visitor passes unchecked, and the app's log says once to check it, naming neither it, the
    // visitor nor anything the server answered.
    [Fact]
    public async Task AWrongBaseUrlIsSaidInTheAppsLog()
    {
        await using var api = await RecordingApi.StartAsync(_ => """{"error":"no such route"}""", status: 404);
        var logs = new CapturedLogs();
        using var host = await Host(
            o =>
            {
                o.ApiKey = "id_example_key";
                o.BaseUrl = api.BaseUrl + "/elsewhere";
                o.IpSelector = _ => PublicIp;
                o.BlockCondition = Countries;
            },
            logs: logs);

        for (var request = 0; request < 2; request++)
        {
            Assert.Equal(HttpStatusCode.OK, (await host.GetTestClient().GetAsync("/")).StatusCode);
        }

        var entry = Assert.Single(logs.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.StartsWith("internetdata: a lookup raised bad_request", entry.Message, StringComparison.Ordinal);
        Assert.Contains("404", entry.Message, StringComparison.Ordinal);
        Assert.Contains("base URL", entry.Message, StringComparison.Ordinal);
        foreach (var held in new[] { api.BaseUrl, "elsewhere", "no such route", PublicIp })
        {
            Assert.DoesNotContain(held, entry.Message, StringComparison.Ordinal);
        }
        Assert.All(api.Asked, path => Assert.Equal($"/elsewhere/{PublicIp}", path));
    }

    [Fact]
    public async Task AMiddlewareWithNoKeyWarnsOnceInTheAppsLog()
    {
        var noKey = Corpus.Data.GetProperty("middleware").GetProperty("noKey");
        foreach (var key in noKey.GetProperty("keys").EnumerateArray())
        {
            var logs = new CapturedLogs();

            using var host = await Host(o => o.ApiKey = key.GetString(), logs: logs);

            var entry = Assert.Single(logs.Entries);
            Assert.Equal(LogLevel.Warning, entry.Level);
            Assert.Contains(noKey.GetProperty("names").GetString()!, entry.Message, StringComparison.Ordinal);
        }
    }

    // A warning reaches the app's log, as an error does: through 3.0.9 it went to standard error.
    [Fact]
    public async Task AWarningReachesTheAppsLog()
    {
        var logs = new CapturedLogs();
        var (client, _) = Stub.Serving(Stub.Lookup());
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = _ => "10.0.0.1";
            },
            logs: logs);

        await Json(host, "/");

        var entry = Assert.Single(logs.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("is not a public address", entry.Message, StringComparison.Ordinal);
    }

    // OnWarn takes a warning in place of the app's logger.
    [Fact]
    public async Task OnWarnTakesTheWarningsInPlaceOfTheLogger()
    {
        var logs = new CapturedLogs();
        var heard = new List<string>();

        using var host = await Host(o => o.OnWarn = heard.Add, logs: logs);

        Assert.Single(heard);
        Assert.Empty(logs.Entries);
    }

    // The corpus's long agent through the pipeline: cut, sent once, and the request refused.
    [Fact]
    public async Task ALongAgentIsCutAndTheRequestStillRefused()
    {
        var longAgent = Corpus.Data.GetProperty("middleware").GetProperty("longAgent");
        var ip = longAgent.GetProperty("ip").GetString()!;
        var expect = longAgent.GetProperty("expect");
        var agents = longAgent.GetProperty("agents").EnumerateArray()
            .Select(a => (
                Agent: a.GetProperty("prefix").GetString() + string.Concat(Enumerable.Repeat(
                    a.GetProperty("repeat").GetString()!, a.GetProperty("times").GetInt32())),
                SentBytes: a.GetProperty("sentBytes").GetInt32()))
            // Long enough that the lookup's URL could not be built at all.
            .Append((Agent: "bot " + new string('"', 22_000), SentBytes: 1024));
        foreach (var (agent, sentBytes) in agents)
        {
            var (client, handler) = Stub.Serving(Stub.Lookup(isVpn: true));
            using var host = await Host(o =>
            {
                o.Client = client;
                o.IpSelector = _ => ip;
                o.AllowBots = true;
                o.OnWarn = _ => { };
                o.BlockCondition = new[] { new Condition { ["is_vpn"] = true } };
            });
            var request = new HttpRequestMessage(HttpMethod.Get, "/");
            request.Headers.TryAddWithoutValidation("User-Agent", new[] { agent });

            var answer = await host.GetTestClient().SendAsync(request);

            Assert.Equal(expect.GetProperty("blocked").GetBoolean(), answer.StatusCode == HttpStatusCode.Forbidden);
            var query = Assert.Single(handler.Queries);
            var sent = Uri.UnescapeDataString(query.Split("user_agent=")[1]);
            Assert.Equal(sentBytes, System.Text.Encoding.UTF8.GetByteCount(sent));
        }
    }

    // Some proxies write the visitor's address with its port, which is no address.
    [Theory]
    [InlineData("45.83.91.1:51234", "45.83.91.1")]
    [InlineData("[2001:4860:4860::8888]:443", "2001:4860:4860::8888")]
    public async Task AForwardedAddressWithItsPortIsReadWithoutIt(string written, string asked)
    {
        var (client, handler) = Stub.Serving(Stub.Lookup(isVpn: true));
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = IpSelectors.ForwardedFor();
                o.BlockCondition = new[] { new Condition { ["is_vpn"] = true } };
            },
            peer: IPAddress.Parse("10.0.0.7"));
        var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.TryAddWithoutValidation("X-Forwarded-For", written);

        var answer = await host.GetTestClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
        Assert.Equal(new[] { asked }, handler.Asked);
    }

    // UseForwardedHeaders takes the port off itself, so the default selector hands back none.
    [Theory]
    [InlineData("45.83.91.1:51234", "45.83.91.1")]
    [InlineData("[2001:4860:4860::8888]:443", "2001:4860:4860::8888")]
    public async Task TheDefaultSelectorBehindATrustedProxyHandsBackNoPort(string written, string address)
    {
        var (client, handler) = Stub.Serving(Stub.Lookup());
        string? handed = null;
        var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor };
        forwarded.KnownProxies.Add(IPAddress.Parse("10.0.0.7"));
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = context => handed = IpSelectors.Default(context);
            },
            peer: IPAddress.Parse("10.0.0.7"),
            forwarded: forwarded);

        var body = await Json(host, "/", ("X-Forwarded-For", written));

        Assert.Equal(address, handed);
        Assert.Equal(address, body.GetProperty("ip").GetString());
        Assert.Equal(new[] { address }, handler.Asked);
    }

    // The test that matters. Every other assertion here would pass whether or not the selector is
    // right, because a direct connection has nothing to confuse.
    [Fact]
    public async Task AForgedXForwardedForIsIgnoredByDefault()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup());
        using var host = await Host(o => o.Client = client, peer: IPAddress.Parse("10.0.0.7"));

        var body = await Json(host, "/", ("X-Forwarded-For", PublicIp));
        Assert.Equal("10.0.0.7", body.GetProperty("ip").GetString());
        Assert.True(body.GetProperty("is_bogon").GetBoolean());
        Assert.Empty(handler.Asked);

        var (explicitly, explicitHandler) = Stub.Serving(Stub.Lookup());
        using var trusting = await Host(
            o =>
            {
                o.Client = explicitly;
                o.IpSelector = IpSelectors.ForwardedFor();
            },
            peer: IPAddress.Parse("10.0.0.7"));

        var forwarded = await Json(trusting, "/", ("X-Forwarded-For", PublicIp));
        Assert.Equal(PublicIp, forwarded.GetProperty("ip").GetString());
        Assert.Equal(new[] { PublicIp }, explicitHandler.Asked);
    }

    [Fact]
    public async Task DepthCountsTrustedHopsFromTheRight()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup());
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = IpSelectors.ForwardedFor(1);
            },
            peer: IPAddress.Parse("10.0.0.7"));

        await Json(host, "/", ("X-Forwarded-For", $"{PublicIp}, 70.41.3.18, 150.172.238.178"));
        Assert.Equal(new[] { "150.172.238.178" }, handler.Asked);
    }

    // A repeated header is one list (RFC 9110 section 5.3): the visitor's own line stands in front of
    // the proxy's, so the address one hop in from the right is the second line's, a public one so a
    // bogon check cannot answer it without a request.
    [Fact]
    public async Task ARepeatedXForwardedForIsOneListCountedFromTheRight()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup());
        var lines = 0;
        var depthOne = IpSelectors.ForwardedFor(1);
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = context =>
                {
                    lines = context.Request.Headers["X-Forwarded-For"].Count;
                    return depthOne(context);
                };
            },
            peer: IPAddress.Parse("10.0.0.7"));

        await Json(host, "/", ("X-Forwarded-For", "6.6.6.6"), ("X-Forwarded-For", "8.8.4.4"));
        Assert.Equal(2, lines);
        Assert.Equal(new[] { "8.8.4.4" }, handler.Asked);
    }

    [Fact]
    public async Task AHeaderSelectorReadsTheEdgeThatWritesIt()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup());
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.IpSelector = IpSelectors.Header("CF-Connecting-IP");
            },
            peer: IPAddress.Parse("10.0.0.7"));

        await Json(host, "/", ("CF-Connecting-IP", "45.83.91.9"));
        Assert.Equal(new[] { "45.83.91.9" }, handler.Asked);
    }

    // Kestrel hands a dual-stack listener's IPv4 peers over in their mapped form, and the API keys
    // its answers by the dotted form. Without the unmapping this looks up an address that does not
    // route, so every visitor comes back an error and the middleware fails open on all of them.
    [Fact]
    public async Task AnIPv4PeerArrivingMappedIntoIPv6IsLookedUpAsIPv4()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup());
        using var host = await Host(
            o => o.Client = client, peer: IPAddress.Parse("::ffff:45.83.91.1"));

        var body = await Json(host, "/");
        Assert.Equal(PublicIp, body.GetProperty("ip").GetString());
        Assert.Equal(new[] { PublicIp }, handler.Asked);
    }

    [Fact]
    public async Task APrivateClientAddressIsAnsweredLocallyAndNeverBlocks()
    {
        var (client, handler) = Stub.Serving(Stub.Lookup(country: "IR"));
        using var host = await Host(
            o =>
            {
                o.Client = client;
                o.BlockCondition = Countries;
            },
            peer: IPAddress.Loopback);

        var answer = await host.GetTestClient().GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Empty(handler.Asked);
    }

    // Built exactly as the README builds it, the key from configuration and nothing else, set and
    // unset: every other test hands the middleware a client. The loopback peer is a bogon, so the
    // answer is the middleware's own and nothing leaves the machine.
    [Theory]
    [InlineData("id_example_key")]
    [InlineData(null)]
    public async Task TheReadmesSetupStartsAndAttachesAnAnswer(string? key)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["INTERNETDATA_API_KEY"] = key;
        await using var app = builder.Build();
        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Loopback;
            return next();
        });

        app.UseInternetData(o => o.ApiKey = builder.Configuration["INTERNETDATA_API_KEY"]);

        app.MapGet("/", (HttpContext context) =>
        {
            var found = context.GetInternetData();
            return found?.Result?.IsBogon == true ? "bogon" : "nothing attached";
        });
        await app.StartAsync();

        Assert.Equal("bogon", await app.GetTestClient().GetStringAsync("/"));
    }

    // The README's setup again, from a PUBLIC peer with a forged X-Forwarded-For, the lookup
    // answered by a recording API: a middleware that dropped the key, or read the header by
    // default, would pass the test above, since a loopback peer is answered with no request.
    [Theory]
    [InlineData("id_example_key", "Bearer id_example_key")]
    [InlineData(null, null)]
    public async Task TheReadmesKeyReachesTheApiForAPublicPeer(string? key, string? sent)
    {
        await using var api = await RecordingApi.StartAsync();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["INTERNETDATA_API_KEY"] = key;
        await using var app = builder.Build();
        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(PublicIp);
            return next();
        });

        app.UseInternetData(o =>
        {
            o.ApiKey = builder.Configuration["INTERNETDATA_API_KEY"];
            o.BaseUrl = api.BaseUrl;
        });

        app.MapGet("/", (HttpContext context) =>
            context.GetInternetData()?.Result?.Location.Country ?? "nothing attached");
        await app.StartAsync();

        var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.TryAddWithoutValidation("X-Forwarded-For", "1.1.1.1");
        var answer = await app.GetTestClient().SendAsync(request);

        Assert.Equal("AT", await answer.Content.ReadAsStringAsync());
        Assert.Equal(new[] { $"/{PublicIp}" }, api.Asked);
        Assert.Equal(new[] { sent }, api.Authorizations);
    }

    // The README's setup with a condition on the bot flag, which a paid plan answers, from PUBLIC
    // peers whose answers a recording API serves: a crawler's address is refused, and another
    // visitor's answer reaches the app with the flag false.
    [Fact]
    public async Task TheReadmesSetupRefusesABotsAddressFromAPublicPeer()
    {
        const string Crawler = "66.249.66.1";
        await using var api = await RecordingApi.StartAsync(
            ip => Stub.Lookup(extra: ip == Crawler ? "\"is_bot\":true" : "\"is_bot\":false"));
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["INTERNETDATA_API_KEY"] = "id_example_key";
        await using var app = builder.Build();
        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(context.Request.Headers["X-Test-Peer"]!);
            return next();
        });

        app.UseInternetData(o =>
        {
            o.ApiKey = builder.Configuration["INTERNETDATA_API_KEY"];
            o.BaseUrl = api.BaseUrl;
            o.BlockCondition = new[] { new Condition { ["is_bot"] = true } };
        });

        app.MapGet("/", (HttpContext context) => context.GetInternetData()?.Result?.IsBot switch
        {
            true => "bot",
            false => "not a bot",
            null => "nothing attached",
        });
        await app.StartAsync();

        async Task<HttpResponseMessage> From(string peer)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "/");
            request.Headers.TryAddWithoutValidation("X-Test-Peer", peer);
            return await app.GetTestClient().SendAsync(request);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await From(Crawler)).StatusCode);
        var visitor = await From(PublicIp);
        Assert.Equal(HttpStatusCode.OK, visitor.StatusCode);
        Assert.Equal("not a bot", await visitor.Content.ReadAsStringAsync());
        Assert.Equal(new[] { $"/{Crawler}", $"/{PublicIp}" }, api.Asked);
    }

    // The README's setup with a condition on IP Place's flag, on its category and on its point, from
    // PUBLIC peers whose answers a recording API serves: an airport's address is refused, with a point
    // and with the null one the API serves for a place that moves (which never meets a bound, and is
    // reported as missing); another visitor's answer reaches the app with the flag false and an empty
    // place; and a free answer, which lacks both members, blocks nothing and is the plan gap it is.
    [Theory]
    [InlineData("is_place", true, new[] { "is_place" })]
    [InlineData("place.category", true, new[] { "place" })]
    [InlineData("place.latitude", false, new[] { "place.latitude", "place" })]
    public async Task TheReadmesSetupRefusesAPlacesAddressFromAPublicPeer(
        string term, bool refusesNoPoint, string[] reportedMissing)
    {
        const string Airport = "66.249.66.1";
        const string NoPoint = "66.249.66.2";
        const string Free = "8.8.4.4";
        const string Place = "\"category\":\"airport\",\"name\":\"London Heathrow Airport\",\"brand\":\"\","
            + "\"city\":\"London\",\"region\":\"England\",\"country\":\"GB\",\"iata\":\"LHR\","
            + "\"confidence\":\"high\"";
        await using var api = await RecordingApi.StartAsync(ip => ip switch
        {
            Airport => Stub.Lookup(extra: "\"is_place\":true,\"place\":{" + Place
                + ",\"latitude\":51.472,\"longitude\":-0.46145,\"coord_precision\":\"place\"}"),
            NoPoint => Stub.Lookup(extra: "\"is_place\":true,\"place\":{" + Place
                + ",\"latitude\":null,\"longitude\":null,\"coord_precision\":\"\"}"),
            Free => Stub.Lookup(),
            _ => Stub.Lookup(extra: "\"is_place\":false,\"place\":{}"),
        });
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["INTERNETDATA_API_KEY"] = "id_example_key";
        await using var app = builder.Build();
        app.Use((context, next) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(context.Request.Headers["X-Test-Peer"]!);
            return next();
        });

        var warnings = new List<string>();
        app.UseInternetData(o =>
        {
            o.ApiKey = builder.Configuration["INTERNETDATA_API_KEY"];
            o.BaseUrl = api.BaseUrl;
            o.OnWarn = warnings.Add;
            o.BlockCondition = new[]
            {
                term switch
                {
                    "is_place" => new Condition { ["is_place"] = true },
                    "place.category" => new Condition { ["place"] = new Condition { ["category"] = "airport" } },
                    _ => new Condition { ["place"] = new Condition { ["latitude"] = Bound.Gte(50) } },
                },
            };
        });

        app.MapGet("/", (HttpContext context) =>
        {
            var result = context.GetInternetData()?.Result;
            return result is null
                ? "nothing attached"
                : $"{result.IsPlace?.ToString() ?? "null"} {result.Place?.Category ?? "-"}";
        });
        await app.StartAsync();

        async Task<HttpResponseMessage> From(string peer)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "/");
            request.Headers.TryAddWithoutValidation("X-Test-Peer", peer);
            return await app.GetTestClient().SendAsync(request);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await From(Airport)).StatusCode);
        Assert.Equal(refusesNoPoint ? HttpStatusCode.Forbidden : HttpStatusCode.OK, (await From(NoPoint)).StatusCode);
        var visitor = await From(PublicIp);
        Assert.Equal(HttpStatusCode.OK, visitor.StatusCode);
        Assert.Equal("False -", await visitor.Content.ReadAsStringAsync());
        var free = await From(Free);
        Assert.Equal(HttpStatusCode.OK, free.StatusCode);
        Assert.Equal("null -", await free.Content.ReadAsStringAsync());

        Assert.Equal(reportedMissing.Length, warnings.Count);
        foreach (var member in reportedMissing)
        {
            Assert.Contains(warnings, w => w.StartsWith($"BlockCondition names {member}, which", StringComparison.Ordinal));
        }
        Assert.Equal(new[] { $"/{Airport}", $"/{NoPoint}", $"/{PublicIp}", $"/{Free}" }, api.Asked);
    }

    // A header a visitor writes can name a new private address on every request, so the warning is
    // said once for its kind rather than once an address, and names no zone.
    [Fact]
    public async Task ThePrivateAddressWarningIsSaidOnceAndNamesNoZone()
    {
        var corpus = Corpus.Data.GetProperty("middleware").GetProperty("bogonWarning");
        var warned = corpus.GetProperty("warnings").GetInt32();
        var zoned = corpus.GetProperty("zoned");
        var (client, handler) = Stub.Serving(Stub.Lookup());
        var warnings = new List<string>();
        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = IpSelectors.Header("CF-Connecting-IP");
            o.BlockCondition = [new Condition { ["is_hosting"] = true }];
            o.OnWarn = warnings.Add;
        });

        foreach (var ip in corpus.GetProperty("ips").EnumerateArray().Select(e => e.GetString()!))
        {
            var body = await Json(host, "/", ("CF-Connecting-IP", ip));
            Assert.True(body.GetProperty("is_bogon").ValueKind == JsonValueKind.True, ip);
        }

        Assert.Equal(warned, warnings.Count);
        Assert.Empty(handler.Asked);

        // A warning of another kind is still said.
        await Json(host, "/", ("CF-Connecting-IP", PublicIp));
        Assert.Equal(warned + 1, warnings.Count);
        Assert.Contains("is_hosting", warnings[^1]);

        var heard = new List<string>();
        using var fresh = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = IpSelectors.Header("CF-Connecting-IP");
            o.OnWarn = heard.Add;
        });
        var sent = zoned.GetProperty("ip").GetString()!;
        var answered = await Json(fresh, "/", ("CF-Connecting-IP", sent));

        Assert.Equal(sent, answered.GetProperty("ip").GetString());
        var warning = Assert.Single(heard);
        Assert.Contains($"as {zoned.GetProperty("names").GetString()}, which is not a public address", warning);
        Assert.DoesNotContain("forged log text", warning, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001b', warning);
    }

    // The base refuses it when the middleware is built, so an app does not start on a condition that
    // could never block.
    [Fact]
    public async Task ABoundWrittenAsAPlainMapIsRefusedWhenTheAppStarts()
    {
        var bound = new Dictionary<string, object?> { ["gte"] = 5 };
        var error = await Assert.ThrowsAsync<ArgumentException>(() => Host(o =>
            o.BlockCondition = [new Condition { ["asn"] = new Condition { ["asn"] = bound } }]));
        Assert.Contains("asn.asn", error.Message);
    }

    [Theory]
    [InlineData("api.internetdata.io")]
    [InlineData("")]
    public async Task ABaseUrlNoRequestCanBeBuiltFromIsRefusedWhenTheAppStarts(string baseUrl)
    {
        var error = await Assert.ThrowsAsync<ArgumentException>(() => Host(o => o.BaseUrl = baseUrl));
        Assert.Equal("BaseUrl", error.ParamName);
    }

    [Fact]
    public async Task AConditionThatConstrainsNothingIsRefusedWhenTheAppStarts()
    {
        var error = await Assert.ThrowsAsync<ArgumentException>(() => Host(o =>
            o.BlockCondition = new[] { new Condition { ["is_vpn"] = false } }));
        Assert.Contains("constrains nothing", error.Message);
    }

    [Theory]
    [MemberData(nameof(CorpusConditions))]
    public async Task CorpusThroughThePipeline(string name, string why, JsonElement c)
    {
        _ = name;
        var ip = c.TryGetProperty("bogon", out var bogon)
            ? bogon.GetString()!
            : c.GetProperty("body").GetProperty("ip").GetString()!;
        var body = c.TryGetProperty("body", out var served)
            ? served.GetRawText()
            : Stub.Lookup();
        var (client, handler) = Stub.Serving(body);
        var warnings = new List<string>();

        using var host = await Host(o =>
        {
            o.Client = client;
            o.IpSelector = _ => ip;
            o.BlockCondition = Corpus.Conditions(c.GetProperty("condition"));
            o.OnWarn = warnings.Add;
        });

        var answer = await host.GetTestClient().GetAsync("/");
        var expect = c.GetProperty("expect");
        bool blocked = expect.GetProperty("blocked").GetBoolean();
        Assert.Equal(blocked ? HttpStatusCode.Forbidden : HttpStatusCode.OK, answer.StatusCode);

        // A status alone passes a middleware that does nothing for every case that expects no
        // block, so the address it looked up and the answer it attached are checked too.
        Assert.Equal(bogon.ValueKind == JsonValueKind.String ? Array.Empty<string>() : new[] { ip }, handler.Asked);
        if (!blocked)
        {
            var attached = JsonDocument.Parse(await answer.Content.ReadAsStringAsync()).RootElement;
            Assert.True(attached.GetProperty("attached").GetBoolean());
            Assert.Equal(ip, attached.GetProperty("ip").GetString());
        }

        var missing = expect.GetProperty("missing").EnumerateArray().Select(m => m.GetString()!).ToList();
        var reported = warnings.Where(w => w.Contains("does not include", StringComparison.Ordinal)).ToList();
        Assert.Equal(missing.Count == 0 ? 0 : 1, reported.Count);
        foreach (var member in missing)
        {
            Assert.Contains(member, reported[0], StringComparison.Ordinal);
        }
        _ = why;
    }

    public static TheoryData<string, string, JsonElement> CorpusConditions()
    {
        var data = new TheoryData<string, string, JsonElement>();
        foreach (var c in Corpus.Data.GetProperty("middleware").GetProperty("conditions").EnumerateArray())
        {
            data.Add(c.GetProperty("name").GetString()!, c.GetProperty("why").GetString()!, c);
        }
        return data;
    }

    /// <summary>An app whose one endpoint reports back what the middleware attached.</summary>
    private static async Task<IHost> Host(
        Action<InternetDataOptions> configure, IPAddress? peer = null, ILoggerProvider? logs = null,
        ForwardedHeadersOptions? forwarded = null)
    {
        var host = await new HostBuilder()
            .ConfigureLogging(logging =>
            {
                if (logs is not null)
                {
                    logging.AddProvider(logs);
                }
            })
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services => services.AddRouting())
                .Configure(app =>
                {
                    if (peer is not null)
                    {
                        app.Use((context, next) =>
                        {
                            context.Connection.RemoteIpAddress = peer;
                            return next();
                        });
                    }
                    if (forwarded is not null)
                    {
                        app.UseForwardedHeaders(forwarded);
                    }
                    app.UseInternetData(configure);
                    // Serialized and written, rather than WriteAsJsonAsync: System.Text.Json
                    // 10 demands PipeWriter.UnflushedBytes, which ASP.NET Core 8's TestServer
                    // writer does not implement, so every test throws on the `latest` leg of
                    // the matrix while passing on the floor.
                    app.Run(async context =>
                    {
                        Lookup? found = context.GetInternetData();
                        context.Response.ContentType = "application/json";
                        await context.Response.WriteAsync(JsonSerializer.Serialize(new
                        {
                            attached = found is not null,
                            ip = found?.Ip,
                            country = found?.Result?.Location.Country,
                            is_vpn = found?.Result?.IsVpn,
                            is_bogon = found?.Result?.IsBogon,
                            company = found?.Result?.Company?.Name,
                            abuse = found?.Result?.Abuse?.Email,
                            error = found?.Error?.GetType().Name,
                        }));
                    });
                }))
            .StartAsync();
        return host;
    }

    private static async Task<JsonElement> Json(
        IHost host, string path, params (string Name, string Value)[] headers)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }
        var answer = await host.GetTestClient().SendAsync(request);
        return JsonDocument.Parse(await answer.Content.ReadAsStringAsync()).RootElement.Clone();
    }

    /// <summary>What the app logged, by level.</summary>
    private sealed class CapturedLogs : ILoggerProvider
    {
        private readonly List<(LogLevel Level, string Message)> entries = new();

        internal IReadOnlyList<(LogLevel Level, string Message)> Entries
        {
            get
            {
                lock (entries)
                {
                    return entries.ToArray();
                }
            }
        }

        // From a warning up for this middleware's own category; anyone else's from an error.
        public ILogger CreateLogger(string categoryName) => new Capture(
            this,
            categoryName.StartsWith("InternetData.", StringComparison.Ordinal) ? LogLevel.Warning : LogLevel.Error);

        public void Dispose()
        {
        }

        private sealed class Capture(CapturedLogs owner, LogLevel least) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                // The host's own startup lines are not this middleware's.
                if (logLevel < least)
                {
                    return;
                }
                lock (owner.entries)
                {
                    owner.entries.Add((logLevel, formatter(state, exception)));
                }
            }
        }
    }

    /// <summary>
    /// A stand-in API on a real socket, answering every lookup with the free answer, or with
    /// what <c>answer</c> builds for the address, and recording the path and the Authorization
    /// header of each request.
    /// </summary>
    private sealed class RecordingApi : IAsyncDisposable
    {
        private readonly WebApplication app;
        private readonly List<string> asked = new();
        private readonly List<string?> authorizations = new();

        private RecordingApi(WebApplication app) => this.app = app;

        internal string BaseUrl => app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.Single();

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

        internal IReadOnlyList<string?> Authorizations
        {
            get
            {
                lock (asked)
                {
                    return authorizations.ToArray();
                }
            }
        }

        internal static async Task<RecordingApi> StartAsync(Func<string, string>? answer = null, int status = 200)
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            var app = builder.Build();
            var api = new RecordingApi(app);
            app.Run(async context =>
            {
                var path = context.Request.Path.Value!;
                lock (api.asked)
                {
                    api.asked.Add(path);
                    api.authorizations.Add(context.Request.Headers.Authorization.FirstOrDefault());
                }
                context.Response.StatusCode = status;
                context.Response.ContentType = "application/json";
                var ip = path.TrimStart('/');
                await context.Response.WriteAsync(
                    (answer?.Invoke(ip) ?? Stub.Lookup()).Replace("$IP", ip, StringComparison.Ordinal));
            });
            await app.StartAsync();
            return api;
        }

        public ValueTask DisposeAsync() => app.DisposeAsync();
    }
}
