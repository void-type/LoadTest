namespace LoadTest.Test;

using LoadTest.Models;
using System.ComponentModel.DataAnnotations;

public class OptionsTests
{
    [Fact]
    public void Primary_domain_defaults_to_the_domain_of_the_path()
    {
        const string path = "https://localhost:5111/sitemap.xml";

        Assert.Equal("localhost:5111", new LoadTestOptions { SitemapUrl = path }.PrimaryDomain);
        Assert.Equal("localhost:5111", new SaveUrlsOptions { SitemapUrl = path }.PrimaryDomain);
        Assert.Equal("localhost:5111", new PageArchiveOptions { SitemapUrl = path }.PrimaryDomain);
        Assert.Equal("localhost:5111", new WarmOptions { SitemapUrl = path }.PrimaryDomain);
        Assert.Equal("example.com", new WarmOptions { SitemapUrl = path, PrimaryDomain = "example.com" }.PrimaryDomain);
        Assert.Equal("localhost:5111", new WarmOptions { SitemapUrl = path, PrimaryDomain = "" }.PrimaryDomain);
        Assert.Null(new WarmOptions { SitemapUrl = "./urls.txt" }.PrimaryDomain);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void At_least_one_thread_is_required(int threadCount, bool isValid)
    {
        Assert.All<object>(
            [
                new LoadTestOptions { ThreadCount = threadCount },
                new PageArchiveOptions { ThreadCount = threadCount },
                new WarmOptions { ThreadCount = threadCount },
            ],
            x => Assert.Equal(isValid, Validator.TryValidateObject(x, new(x), null, validateAllProperties: true)));
    }
}
