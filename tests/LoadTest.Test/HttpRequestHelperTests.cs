namespace LoadTest.Test;

using LoadTest.Helpers;

public class HttpRequestHelperTests
{
    private static HttpRequestMessage NewRequest() => new(HttpMethod.Get, "https://example.com/");

    [Fact]
    public void ApplyHeaders_sets_user_agent_and_custom_headers()
    {
        using var request = NewRequest();

        HttpRequestHelper.ApplyHeaders(request, ["X-Test: 1", "Accept-Language:  fr "], "MyAgent/1.0");

        Assert.Equal("MyAgent/1.0", request.Headers.UserAgent.ToString());
        Assert.Equal(["1"], request.Headers.GetValues("X-Test"));
        Assert.Equal(["fr"], request.Headers.GetValues("Accept-Language"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ApplyHeaders_skips_blank_user_agent(string userAgent)
    {
        using var request = NewRequest();

        HttpRequestHelper.ApplyHeaders(request, null, userAgent);

        Assert.Empty(request.Headers.UserAgent);
    }

    [Fact]
    public void ApplyHeaders_accepts_null_custom_headers()
    {
        using var request = NewRequest();

        HttpRequestHelper.ApplyHeaders(request, null, null);

        Assert.Empty(request.Headers);
    }

    [Fact]
    public void ApplyHeaders_skips_headers_without_a_name()
    {
        using var request = NewRequest();

        HttpRequestHelper.ApplyHeaders(request, ["no-separator", ": no-name", "X-Test: 1"], null);

        Assert.Equal(["X-Test"], request.Headers.Select(x => x.Key));
    }

    [Fact]
    public void ApplyHeaders_splits_on_first_colon_only()
    {
        using var request = NewRequest();

        HttpRequestHelper.ApplyHeaders(request, ["Authorization: Bearer a:b:c"], null);

        Assert.Equal(["Bearer a:b:c"], request.Headers.GetValues("Authorization"));
    }

    [Fact]
    public void ApplyHeaders_does_not_validate_header_values()
    {
        using var request = NewRequest();

        HttpRequestHelper.ApplyHeaders(request, ["X-Custom: value with (odd) chars;"], "bad (agent");

        Assert.Equal(["bad (agent"], request.Headers.GetValues("User-Agent"));
        Assert.Equal(["value with (odd) chars;"], request.Headers.GetValues("X-Custom"));
    }

    [Theory]
    [InlineData("https://example.com/page", true)]
    [InlineData("https://www.example.com/page", true)]
    [InlineData("https://other.com/page", false)]
    [InlineData("https://example.com.other.com/page", false)]
    // Another port is another site
    [InlineData("https://example.com:8443/page", false)]
    // Not encrypted
    [InlineData("http://example.com/page", false)]
    [InlineData("http://www.example.com/page", false)]
    public void GetHeadersFor_only_includes_secrets_for_the_site_and_trusted_domains(string target, bool isTrusted)
    {
        var headers = HttpRequestHelper.GetHeadersFor(["X-Api-Key: a:b", "user-agent: Test", "no-separator"], new("https://example.com/"), new(target), [null, "", "www.example.com"]);

        KeyValuePair<string, string>[] expected = isTrusted ? [new("X-Api-Key", "a:b"), new("user-agent", "Test")] : [new("user-agent", "Test")];
        Assert.Equal(expected, headers);
    }

    [Theory]
    // The requested site is always trusted
    [InlineData("https://example.com:8443/", "https://example.com:8443/page", "example.com", true)]
    [InlineData("https://example.com/", "https://example.com:8443/page", "example.com", false)]
    [InlineData("https://example.com/", "https://example.com:8443/page", "example.com:443", false)]
    [InlineData("https://example.com/", "https://example.com:8443/page", "example.com:8443", true)]
    [InlineData("https://example.com/", "https://example.com:9443/page", "example.com:8443", false)]
    [InlineData("https://example.com:8443/", "https://example.com/page", "example.com", true)]
    public void GetHeadersFor_only_trusts_other_ports_if_the_domain_includes_them(string requested, string target, string trustedDomain, bool isTrusted)
    {
        var headers = HttpRequestHelper.GetHeadersFor(["Authorization: secret"], new(requested), new(target), [trustedDomain]);

        Assert.Equal(isTrusted, headers.Count == 1);
    }

    [Fact]
    public void GetHeadersFor_accepts_null()
    {
        Assert.Empty(HttpRequestHelper.GetHeadersFor(null, new("https://example.com/"), new("https://example.com/"), null));
    }
}
