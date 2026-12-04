namespace ServiceLib.Models.Dto;

/// <summary>
/// Text returned by a download together with the response headers that accompanied it.
/// </summary>
public sealed class DownloadStringResult(string content, IReadOnlyDictionary<string, string> headers)
{
    public string Content { get; } = content;

    public IReadOnlyDictionary<string, string> Headers { get; } = headers;

    public string? GetHeaderValue(string name)
    {
        return Headers.TryGetValue(name, out var value) ? value : null;
    }

    /// <summary>
    /// The most text a download may return, after decompression. A subscription with thousands of
    /// servers is a few megabytes; anything far beyond is refused before it fills the memory.
    /// </summary>
    public const long MaxContentBytes = 16L * 1024 * 1024;

    public static async Task<DownloadStringResult> FromHttpResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken = default)
    {
        var content = await ReadCappedAsync(response.Content, cancellationToken);
        var headers = response.Headers
            .Concat(response.Content.Headers)
            .GroupBy(header => header.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => string.Join(",", group.SelectMany(header => header.Value)),
                StringComparer.OrdinalIgnoreCase);

        return new DownloadStringResult(content, headers);
    }

    /// <summary>
    /// The body as text, read as a stream and refused once it passes <paramref name="maxBytes"/>,
    /// whatever the server claims in Content-Length.
    /// </summary>
    public static async Task<string> ReadCappedAsync(HttpContent content, CancellationToken cancellationToken = default,
        long maxBytes = MaxContentBytes)
    {
        if (content.Headers.ContentLength > maxBytes)
        {
            throw new InvalidDataException($"The response is larger than {maxBytes} bytes.");
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        var data = await ReadCappedAsync(stream, maxBytes, cancellationToken);
        var charset = content.Headers.ContentType?.CharSet?.Trim('"');
        Encoding encoding;
        try
        {
            encoding = charset.IsNullOrEmpty() ? Encoding.UTF8 : Encoding.GetEncoding(charset!);
        }
        catch (ArgumentException)
        {
            encoding = Encoding.UTF8;
        }
        return Decode(data, encoding);
    }

    /// <summary>The bytes of <paramref name="stream"/>, or an error once there are more than <paramref name="maxBytes"/>.</summary>
    public static async Task<byte[]> ReadCappedAsync(Stream stream, long maxBytes, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                throw new InvalidDataException($"The response is larger than {maxBytes} bytes.");
            }
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    /// <summary>Text of <paramref name="data"/>; a byte order mark wins over the declared charset.</summary>
    public static string Decode(byte[] data, Encoding encoding)
    {
        using var reader = new StreamReader(new MemoryStream(data), encoding, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }
}
