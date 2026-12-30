namespace LoadTest.Test;

using LoadTest.Helpers;
using LoadTest.Models;
using LoadTest.Services;
using System.Net;

public sealed class LoadTesterMissTests : IDisposable
{
    private readonly string _urlsPath = Path.GetTempFileName();
    private readonly FakeHttpMessageHandler _handler = new();

    public void Dispose() => File.Delete(_urlsPath);

    private async Task<LoadTestThreadMetrics> RunAsync(int chanceOf404 = 0)
    {
        await File.WriteAllLinesAsync(_urlsPath, ["https://example.com/a"]);
        var httpClient = _handler.CreateClient();
        var options = new LoadTestOptions { SitemapUrl = _urlsPath, ThreadCount = 1, SecondsToRun = 0, ChanceOf404 = chanceOf404 };

        return await new LoadTester(httpClient, new UrlsRetriever(httpClient)).RunLoadTestAsync(options, CancellationToken.None, new RunController());
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, 0)]
    [InlineData(HttpStatusCode.NotFound, 1)]
    [InlineData(HttpStatusCode.Forbidden, 1)]
    [InlineData(HttpStatusCode.InternalServerError, 1)]
    public async Task Unsuccessful_responses_are_unintended_misses(HttpStatusCode statusCode, int expectedMisses)
    {
        _handler.Add("https://example.com/a", statusCode);

        Assert.Equal(expectedMisses, (await RunAsync()).MissedRequestCount);
    }

    [Fact]
    public async Task Forced_404_is_not_an_unintended_miss()
    {
        var metrics = await RunAsync(chanceOf404: 100);

        Assert.Equal(0, metrics.MissedRequestCount);
        Assert.Equal(1, metrics.IntentionalMissCount);
        Assert.NotEqual("https://example.com/a", Assert.Single(_handler.Requests).Url);
    }

    [Fact]
    public async Task Server_error_is_an_unintended_miss_even_when_forcing_404()
    {
        _handler.OnRequest = x => _handler.Add(x.Url, HttpStatusCode.InternalServerError);

        Assert.Equal(1, (await RunAsync(chanceOf404: 100)).MissedRequestCount);
    }
}
