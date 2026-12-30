namespace LoadTest.Test;

using LoadTest.Helpers;

public class UriHelpersTests
{
    [Theory]
    // Add root slash
    [InlineData("https://example.com", "https://example.com/")]
    // Relative Protocol
    [InlineData("//example.com", "https://example.com/")]
    // Https upgrade
    [InlineData("http://example.com/", "https://example.com/")]
    // Lowercase domain
    [InlineData("https://EXAMPLE.com/", "https://example.com/")]
    // Lowercase path
    [InlineData("https://example.com/TEST/TEST/", "https://example.com/test/test")]
    // Relative URL
    [InlineData("/", "https://example.com/")]
    [InlineData("/TEST/TEST/", "https://example.com/test/test")]
    // Special characters are not encoded
    [InlineData("/TE-&= ST", "https://example.com/te-&= st")]
    // Fragments and queries are removed
    [InlineData("/TEST/?q=test#something", "https://example.com/test")]
    [InlineData("/TEST/#something", "https://example.com/test")]
    [InlineData("/TEST/?q=test", "https://example.com/test")]
    // Empty returns null
    [InlineData("", null)]
    // External domain
    [InlineData("notexample.com", "https://notexample.com/")]
    public void GetNormalizedUri_protocol_domain_and_path(string url, string expectedNormalizedUrl)
    {
        Assert.Equal(expectedNormalizedUrl, url.GetNormalizedUri("EXAMPLE.com", [], null)?.ToString());
    }

    [Theory]
    // Default ports are removed
    [InlineData("https://example.com:443/page", "https://example.com/page")]
    [InlineData("http://example.com:80/page", "https://example.com/page")]
    // Custom ports are kept
    [InlineData("https://example.com:8080/page", "https://example.com:8080/page")]
    // Surrounding whitespace is trimmed
    [InlineData("  https://example.com/page  ", "https://example.com/page")]
    // Leading tilde is dropped
    [InlineData("~/page", "https://example.com/page")]
    public void GetNormalizedUri_ports_whitespace_and_tilde(string url, string expectedNormalizedUrl)
    {
        Assert.Equal(expectedNormalizedUrl, url.GetNormalizedUri("example.com", [], null)?.ToString());
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("https://exa mple.com/")]
    [InlineData("https://")]
    [InlineData("http://")]
    public void GetNormalizedUri_returns_null_for_unparseable_urls(string url)
    {
        Assert.Null(url.GetNormalizedUri("example.com", [], null, quiet: true));
    }

    [Fact]
    public void GetNormalizedUri_relative_url_with_invalid_foundAt_returns_null()
    {
        Assert.Null("/page".GetNormalizedUri("example.com", [], "not a url", quiet: true));
    }

    [Theory]
    [InlineData("example.com", "https://example.com/TEST/TEST/", "https://example.com/test/test")]
    [InlineData("example.com", "https://exam.ple/TEST/TEST/", "https://example.com/test/test")]
    [InlineData("example.com", "https://www.example.com/TEST/TEST/", "https://example.com/test/test")]
    [InlineData("example.com", "http://www.example.com", "https://example.com/")]
    [InlineData("example.com", "//www.example.com", "https://example.com/")]
    [InlineData("example.com", "/", "https://example.com/")]
    public void GetNormalizedUri_bare_primary_domain_with_equivalents(string primaryDomain, string url, string expectedNormalizedUrl)
    {
        var equivalents = new string[] { "www.example.com", "exam.ple" };

        Assert.Equal(expectedNormalizedUrl, url.GetNormalizedUri(primaryDomain, equivalents, null)?.ToString());
    }

    [Theory]
    [InlineData("www.example.com", "https://www.example.com/TEST/TEST/", "https://www.example.com/test/test")]
    [InlineData("www.example.com", "https://exam.ple/TEST/TEST/", "https://www.example.com/test/test")]
    [InlineData("www.example.com", "https://example.com/TEST/TEST/", "https://www.example.com/test/test")]
    [InlineData("www.example.com", "http://example.com", "https://www.example.com/")]
    [InlineData("www.example.com", "//example.com", "https://www.example.com/")]
    [InlineData("www.example.com", "/", "https://www.example.com/")]
    [InlineData("www.example.com", "notexample.com", "https://notexample.com/")]
    public void GetNormalizedUri_www_primary_domain_with_equivalents(string primaryDomain, string url, string expectedNormalizedUrl)
    {
        var equivalents = new string[] { "example.com", "exam.ple" };

        Assert.Equal(expectedNormalizedUrl, url.GetNormalizedUri(primaryDomain, equivalents, null)?.ToString());
    }

    [Theory]
    // A port in the primary domain is used
    [InlineData("localhost:5111", "www.example.com", "https://www.example.com/a", "https://localhost:5111/a")]
    // The original port is kept if neither has one
    [InlineData("example.com", "localhost", "https://localhost:5111/a", "https://example.com:5111/a")]
    // A port in the equivalent is replaced, and has to match
    [InlineData("example.com", "localhost:5111", "https://localhost:5111/a", "https://example.com/a")]
    [InlineData("example.com", "localhost:5111", "https://localhost:9999/a", "https://localhost:9999/a")]
    // Schemes and whitespace are ignored
    [InlineData("https://localhost:5111", "https://www.example.com", "https://www.example.com/a", "https://localhost:5111/a")]
    [InlineData(" example.com ", " www.example.com ", "https://www.example.com/a", "https://example.com/a")]
    [InlineData("https://example.com", "www.example.com", "/a", "https://example.com/a")]
    // Without a primary domain there is nothing to rewrite to
    [InlineData(null, "localhost", "https://localhost/a", null)]
    public void GetNormalizedUri_equivalents_with_ports(string primaryDomain, string equivalent, string url, string expectedNormalizedUrl)
    {
        Assert.Equal(expectedNormalizedUrl, url.GetNormalizedUri(primaryDomain, [equivalent], null)?.ToString());
    }

    [Theory]
    [InlineData("https://example.com/CAF\u00c9")]
    [InlineData("https://example.com/caf\u00e9")]
    [InlineData("https://example.com/CAF%C3%89")]
    [InlineData("https://example.com/caf%c3%a9")]
    public void GetNormalizedUri_ignores_case_and_encoding_of_non_ascii_characters(string url)
    {
        Assert.Equal("https://example.com/caf\u00e9", url.GetNormalizedUri(null, null, null)?.ToString());
    }

    [Theory]
    [InlineData("https://example.com/a%2Fb%3Fc%23d%25e%20f", "https://example.com/a%2fb%3fc%23d%25e%20f")]
    [InlineData("https://example.com/a%20", "https://example.com/a%20")]
    public void GetNormalizedUri_keeps_reserved_characters_encoded(string url, string expectedNormalizedUrl)
    {
        Assert.Equal(expectedNormalizedUrl, url.GetNormalizedUri(null, null, null)?.AbsoluteUri, ignoreCase: true);
    }

    [Theory]
    [InlineData("example.com", true)]
    [InlineData("example.com:80", true)]
    [InlineData("example.com:443", true)]
    [InlineData("https://example.com/", true)]
    [InlineData("example.com:8080", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsOnDomain_ignores_default_ports_and_schemes(string domain, bool expected)
    {
        Assert.Equal(expected, new Uri("https://example.com/a").IsOnDomain(domain));
    }

    [Theory]
    [InlineData("https://example.com/sitemap.xml", "example.com")]
    [InlineData("http://localhost:5111", "localhost:5111")]
    [InlineData("./urls.txt", null)]
    [InlineData("C:/urls.txt", null)]
    [InlineData("/urls.txt", null)]
    [InlineData("", null)]
    public void GetDomain_is_null_unless_the_path_is_a_url(string path, string expectedDomain)
    {
        Assert.Equal(expectedDomain, UriHelpers.GetDomain(path));
    }

    [Theory]
    [InlineData("www.example.com", "/TEST/TEST/", null, "https://www.example.com/test/test")]
    [InlineData("www.example.com", "~/TEST/TEST/", null, "https://www.example.com/test/test")]
    [InlineData("www.example.com", "/TEST/TEST/", "https://sample.com", "https://sample.com/test/test")]
    [InlineData("www.example.com", "~/TEST/TEST/", "https://sample.com", "https://sample.com/test/test")]
    [InlineData(null, "~/TEST/TEST/", null, null)]
    public void GetNormalizedUri_relative_domain_resolution(string primaryDomain, string url, string foundAt, string expectedNormalizedUrl)
    {
        var equivalents = new string[] { "example.com", "exam.ple" };

        Assert.Equal(expectedNormalizedUrl, url.GetNormalizedUri(primaryDomain, equivalents, foundAt)?.ToString());
    }
}
