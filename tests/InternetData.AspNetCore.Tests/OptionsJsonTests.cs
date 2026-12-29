using System.Text.Json;

using Xunit;

namespace InternetData.AspNetCore.Tests;

/// <summary>Options written as JSON, say to a log or a diagnostics page, never hold a secret.</summary>
public class OptionsJsonTests
{
    private const string Key = "idat_5ec2e7";
    private const string BaseUrl = "https://alice:5ec2e7@proxy.example.test";

    [Fact]
    public void SerializingTheOptionsLeavesTheKeyAndTheLoginOut()
    {
        var json = JsonSerializer.Serialize(new InternetDataOptions { ApiKey = Key, BaseUrl = BaseUrl });

        Assert.DoesNotContain("5ec2e7", json, StringComparison.Ordinal);
        Assert.Contains("\"https://proxy.example.test\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void WhatIsWrittenInJsonIsStillRead()
    {
        var options = JsonSerializer.Deserialize<InternetDataOptions>(
            $$"""{"ApiKey":"{{Key}}","BaseUrl":"{{BaseUrl}}"}""")!;

        Assert.Equal(Key, options.ApiKey);
        Assert.Equal(BaseUrl, options.BaseUrl);
    }
}
