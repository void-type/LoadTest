namespace LoadTest.Test;

using LoadTest.Helpers;
using LoadTest.Models;

public class ResultExtensionsTests
{
    [Fact]
    public void Result_counts_are_derived_from_page_results()
    {
        var result = new PageArchiveResult
        {
            PageResults =
            [
                new PageArchivePageResult(new Uri("https://a.com/1")),
                new PageArchivePageResult(new Uri("https://a.com/2")) { IsRetrieveError = true },
                new PageArchivePageResult(new Uri("https://a.com/3")) { IsScanError = true },
                new PageArchivePageResult(new Uri("https://a.com/4")) { IsError = true },
                new PageArchivePageResult(new Uri("https://a.com/5")) { IsError = true, IsRetrieveError = true },
            ],
        };

        Assert.Equal(5, result.RequestCount);
        Assert.Equal(2, result.RetrieveErrorCount);
        Assert.Equal(1, result.ScanErrorCount);
        Assert.Equal(2, result.OtherErrorCount);
    }

    [Theory]
    [InlineData(199, false)]
    [InlineData(200, true)]
    [InlineData(204, true)]
    [InlineData(299, true)]
    [InlineData(300, false)]
    [InlineData(404, false)]
    [InlineData(500, false)]
    public void IsSuccessStatusCode_covers_only_2xx(int statusCode, bool expected)
    {
        using var response = new HttpResponseMessage((System.Net.HttpStatusCode)statusCode);

        // Called statically because HttpResponseMessage's own instance property would win otherwise.
        Assert.Equal(expected, ResponseExtensions.IsSuccessStatusCode(response));
    }
}
