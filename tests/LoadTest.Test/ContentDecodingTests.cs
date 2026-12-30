namespace LoadTest.Test;

using LoadTest.Helpers;
using System.IO.Compression;
using System.Text;

public class ContentDecodingTests
{
    private static async Task<HttpContent> CompressAsync(string text, string encoding, Encoding charset)
    {
        var bytes = charset.GetBytes(text);
        using var result = new MemoryStream();

        await using (Stream stream = encoding switch
        {
            "gzip" => new GZipStream(result, CompressionMode.Compress, leaveOpen: true),
            "deflate" => new ZLibStream(result, CompressionMode.Compress, leaveOpen: true),
            "br" => new BrotliStream(result, CompressionMode.Compress, leaveOpen: true),
            _ => throw new ArgumentOutOfRangeException(nameof(encoding)),
        })
        {
            await stream.WriteAsync(bytes);
        }

        var content = new ByteArrayContent(result.ToArray());
        content.Headers.ContentEncoding.Add(encoding);
        content.Headers.TryAddWithoutValidation("Content-Type", $"text/html; charset={charset.WebName}");
        return content;
    }

    [Theory]
    [InlineData("gzip")]
    [InlineData("deflate")]
    [InlineData("br")]
    public async Task Decompresses_and_uses_the_charset(string encoding)
    {
        using var content = await CompressAsync("<p>café</p>", encoding, Encoding.Latin1);

        Assert.Equal("<p>café</p>", await content.ReadDecodedStringAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Reads_uncompressed_and_empty_content()
    {
        using var plain = new StringContent("hi");
        using var empty = new ByteArrayContent([]);
        empty.Headers.ContentEncoding.Add("br");

        Assert.Equal("hi", await plain.ReadDecodedStringAsync(CancellationToken.None));
        Assert.Equal("", await empty.ReadDecodedStringAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("UTF-8")]
    [InlineData("identity")]
    [InlineData("none")]
    public async Task Ignores_values_that_are_not_encodings(string encoding)
    {
        using var content = new StringContent("<p>café</p>");
        content.Headers.ContentEncoding.Add(encoding);

        Assert.Equal("<p>café</p>", await content.ReadDecodedStringAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("zstd")]
    [InlineData("ZSTD")]
    [InlineData("compress")]
    [InlineData("x-compress")]
    [InlineData("dcb")]
    [InlineData("dcz")]
    public async Task Unsupported_encoding_throws(string encoding)
    {
        using var content = new StringContent("hi");
        content.Headers.ContentEncoding.Add(encoding);

        await Assert.ThrowsAsync<InvalidDataException>(() => content.ReadDecodedStringAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("text/html", true)]
    [InlineData("Text/HTML; charset=utf-8", true)]
    [InlineData("application/xhtml+xml", true)]
    [InlineData("text/plain", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Recognizes_html_content_types(string contentType, bool expected)
    {
        Assert.Equal(expected, ResponseExtensions.IsHtmlContentType(contentType));
    }
}
