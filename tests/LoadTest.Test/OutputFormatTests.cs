namespace LoadTest.Test;

using LoadTest.Helpers;
using System.Globalization;
using System.Net;

public sealed class OutputFormatTests : IDisposable
{
    private readonly CultureInfo _originalCulture = CultureInfo.CurrentCulture;

    public OutputFormatTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _originalCulture;
    }

    [Theory]
    [InlineData(0, "0 passes")]
    [InlineData(1, "1 pass")]
    [InlineData(2, "2 passes")]
    public void Count_matches_noun(long count, string expected)
    {
        Assert.Equal(expected, OutputFormat.Count(count, "pass", "passes"));
    }

    [Theory]
    [InlineData(1, 3, "33.33%")]
    [InlineData(0, 0, "0.00%")]
    public void Percent_handles_zero_total(long count, long total, string expected)
    {
        Assert.Equal(expected, OutputFormat.Percent(count, total));
    }

    [Theory]
    [InlineData(0, "0.0s")]
    [InlineData(25.1053337, "25.1s")]
    [InlineData(59.96, "1m 0s")]
    [InlineData(125.4, "2m 5s")]
    [InlineData(3599.7, "1h 0m 0s")]
    [InlineData(93725, "26h 2m 5s")]
    public void Duration_is_short(double seconds, string expected)
    {
        Assert.Equal(expected, OutputFormat.Duration(TimeSpan.FromSeconds(seconds)));
    }

    [Theory]
    [InlineData(404, "404 NotFound")]
    [InlineData(499, "499")]
    public void Status_code_has_number_and_name(int statusCode, string expected)
    {
        Assert.Equal(expected, OutputFormat.StatusCode((HttpStatusCode)statusCode));
    }

    [Fact]
    public void Request_error_uses_message_without_a_response()
    {
        Assert.Equal("Refused", OutputFormat.RequestError(new HttpRequestException("Refused")));
        Assert.Equal("Status Code: 404 NotFound", OutputFormat.RequestError(new HttpRequestException("Failed", null, HttpStatusCode.NotFound)));
    }
}
