using PuppeteerSharp;
using System.IO.Compression;

namespace LoadTest.Helpers;

public static class ResponseExtensions
{
    /// <summary>
    /// Checks if a media type or Content-Type header is HTML or XHTML.
    /// </summary>
    public static bool IsHtmlContentType(string? contentType)
    {
        var mediaType = contentType?.Split(';')[0].Trim();

        return string.Equals(mediaType, "text/html", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(mediaType, "application/xhtml+xml", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Read content as a string, decompressing it first if needed. The server compresses content if a custom Accept-Encoding header asks for it.
    /// </summary>
    public static async Task<string> ReadDecodedStringAsync(this HttpContent content, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentEncoding.Count == 0)
        {
            return await content.ReadAsStringAsync(cancellationToken);
        }

        using var decoded = new ByteArrayContent(await content.ReadDecodedBytesAsync(cancellationToken));
        decoded.Headers.ContentType = content.Headers.ContentType;

        return await decoded.ReadAsStringAsync(cancellationToken);
    }

    /// <summary>
    /// Read content as bytes, decompressing it first if needed.
    /// </summary>
    public static async Task<byte[]> ReadDecodedBytesAsync(this HttpContent content, CancellationToken cancellationToken)
    {
        var bytes = await content.ReadAsByteArrayAsync(cancellationToken);

        // Encodings are listed in the order they were applied.
        foreach (var encoding in content.Headers.ContentEncoding.Reverse())
        {
            // Such as the response to a HEAD request.
            if (bytes.Length == 0)
            {
                break;
            }

            bytes = await DecompressAsync(bytes, encoding, cancellationToken);
        }

        return bytes;
    }

    private static async Task<byte[]> DecompressAsync(byte[] bytes, string encoding, CancellationToken cancellationToken)
    {
        await using var compressed = new MemoryStream(bytes);

        await using Stream decompressor = encoding.ToLowerInvariant() switch
        {
            "gzip" or "x-gzip" => new GZipStream(compressed, CompressionMode.Decompress),
            "deflate" => new ZLibStream(compressed, CompressionMode.Decompress),
            "br" => new BrotliStream(compressed, CompressionMode.Decompress),
            "zstd" or "compress" or "x-compress" or "dcb" or "dcz" => throw new InvalidDataException($"Content encoding '{encoding}' isn't supported."),
            // Some servers send values that aren't encodings, such as UTF-8. Browsers ignore them.
            _ => compressed,
        };

        await using var result = new MemoryStream();
        await decompressor.CopyToAsync(result, cancellationToken);

        return result.ToArray();
    }

    public static void EnsureSuccessStatusCode(this IResponse response)
    {
        // Mimic HttpResponseMessage.EnsureSuccessStatusCode()
        if ((int)response.Status is not (>= 200 and <= 299))
        {
            throw new HttpRequestException($"Response status code does not indicate success: {(int)response.Status} ({response.Status}).");
        }
    }

    public static bool IsSuccessStatusCode(this IResponse response)
    {
        // Mimic HttpResponseMessage.EnsureSuccessStatusCode()
        return (int)response.Status is >= 200 and <= 299;
    }

    public static bool IsSuccessStatusCode(this HttpResponseMessage response)
    {
        // Mimic HttpResponseMessage.EnsureSuccessStatusCode()
        return (int)response.StatusCode is >= 200 and <= 299;
    }
}
