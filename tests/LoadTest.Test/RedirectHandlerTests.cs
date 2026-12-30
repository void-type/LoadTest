namespace LoadTest.Test;

using LoadTest.Helpers;
using System.Net;

public class RedirectHandlerTests
{
    private readonly FakeHttpMessageHandler _handler = new();

    private async Task<HttpResponseMessage> SendAsync(string url, HttpMethod method = null, string[] trustedDomains = null)
    {
        using var client = new HttpClient(new RedirectHandler { InnerHandler = _handler });
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, url);
        HttpRequestHelper.ApplyHeaders(request, ["X-Api-Key: secret", "Accept-Language: fr"], "Agent", trustedDomains);

        return await client.SendAsync(request);
    }

    [Theory]
    [InlineData("/new", "https://example.com/new", true)]
    [InlineData("https://other.com/new", "https://other.com/new", false)]
    [InlineData("https://www.example.com/new", "https://www.example.com/new", true)]
    [InlineData("https://www.example.com:6002/new", "https://www.example.com:6002/new", false)]
    [InlineData("https://example.com:6002/new", "https://example.com:6002/new", false)]
    public async Task Custom_headers_are_not_sent_to_other_sites(string location, string expectedUrl, bool isKeySent)
    {
        _handler.AddRedirect("https://example.com/old", location).Add(expectedUrl, "hi");

        using var response = await SendAsync("https://example.com/old", trustedDomains: ["example.com", "www.example.com"]);

        Assert.Equal("hi", await response.Content.ReadAsStringAsync());
        Assert.Equal(2, _handler.Requests.Count);
        Assert.Equal("secret", _handler.Requests[0].Headers["X-Api-Key"]);

        var redirected = _handler.Requests[1];
        Assert.Equal(expectedUrl, redirected.Url);
        Assert.Equal(isKeySent, redirected.Headers.ContainsKey("X-Api-Key"));
        Assert.Equal("fr", redirected.Headers["Accept-Language"]);
        Assert.Equal("Agent", redirected.Headers["User-Agent"]);
    }

    [Fact]
    public async Task Custom_headers_are_sent_again_when_redirected_back()
    {
        _handler.AddRedirect("https://example.com/a", "https://other.com/b").AddRedirect("https://other.com/b", "https://example.com/c").Add("https://example.com/c", "hi");

        using var response = await SendAsync("https://example.com/a");

        Assert.Equal([true, false, true], _handler.Requests.Select(x => x.Headers.ContainsKey("X-Api-Key")));
    }

    [Theory]
    [InlineData("http://example.com/new")]
    [InlineData("ftp://example.com/new")]
    public async Task Does_not_follow_redirects_away_from_https(string location)
    {
        _handler.AddRedirect("https://example.com/old", location);

        using var response = await SendAsync("https://example.com/old");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Single(_handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently, "POST", "GET")]
    [InlineData(HttpStatusCode.Found, "PUT", "PUT")]
    [InlineData(HttpStatusCode.SeeOther, "PUT", "GET")]
    [InlineData(HttpStatusCode.SeeOther, "HEAD", "HEAD")]
    [InlineData(HttpStatusCode.TemporaryRedirect, "POST", "POST")]
    [InlineData(HttpStatusCode.PermanentRedirect, "POST", "POST")]
    public async Task Changes_the_method_when_needed(HttpStatusCode statusCode, string method, string expectedMethod)
    {
        _handler.AddRedirect("https://example.com/old", "/new", statusCode).Add("https://example.com/new", "hi");

        using var response = await SendAsync("https://example.com/old", new(method));

        Assert.Equal([method, expectedMethod], _handler.Requests.Select(x => x.Method));
    }

    [Fact]
    public async Task Stops_following_a_redirect_loop()
    {
        _handler.AddRedirect("https://example.com/loop", "/loop");

        using var response = await SendAsync("https://example.com/loop");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal(51, _handler.Requests.Count);
    }
}
