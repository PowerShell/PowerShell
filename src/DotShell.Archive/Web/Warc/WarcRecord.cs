// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Globalization;
using System.Text;
using DotShell.Archive.Runtime;

namespace DotShell.Archive.Web.Warc;

public sealed class WarcRecord
{
    public const string Version = "WARC/1.1";

    public Dictionary<string, string> Headers { get; } = new(StringComparer.OrdinalIgnoreCase);

    public byte[] Block { get; set; } = Array.Empty<byte>();

    public string Type => GetHeader("WARC-Type") ?? string.Empty;

    public string? TargetUri => GetHeader("WARC-Target-URI");

    public string? RecordId => GetHeader("WARC-Record-ID");

    public string? PayloadDigest => GetHeader("WARC-Payload-Digest");

    public string? BlockDigest => GetHeader("WARC-Block-Digest");

    public string? ContentType => GetHeader("Content-Type");

    public DateTimeOffset? Date
    {
        get
        {
            string? value = GetHeader("WARC-Date");
            return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset parsed)
                ? parsed
                : null;
        }
    }

    public int ContentLength
    {
        get
        {
            string? value = GetHeader("Content-Length");
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int length) ? length : Block.Length;
        }
    }

    public string? GetHeader(string name) => Headers.TryGetValue(name, out string? value) ? value : null;

    public byte[] GetPayload()
    {
        if (Type is "request" or "response")
        {
            int separator = IndexOfHeaderBodySeparator(Block);
            return separator >= 0 ? Block[(separator + 4)..] : Array.Empty<byte>();
        }

        return Block;
    }

    public int? GetHttpStatus()
    {
        if (!string.Equals(Type, "response", StringComparison.OrdinalIgnoreCase) || Block.Length == 0)
        {
            return null;
        }

        string text = Encoding.ASCII.GetString(Block, 0, Math.Min(Block.Length, 64));
        string[] parts = text.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && int.TryParse(parts[1], out int status) ? status : null;
    }

    public string? GetHttpContentType()
    {
        if (Type is not ("request" or "response"))
        {
            return ContentType;
        }

        int separator = IndexOfHeaderBodySeparator(Block);
        string headerText = Encoding.ASCII.GetString(Block, 0, separator >= 0 ? separator : Block.Length);
        foreach (string line in headerText.Split("\r\n"))
        {
            int colon = line.IndexOf(':');
            if (colon > 0 && line[..colon].Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
            {
                return line[(colon + 1)..].Trim();
            }
        }

        return ContentType;
    }

    public byte[] Serialize()
    {
        var builder = new StringBuilder();
        builder.Append(Version).Append("\r\n");
        foreach (KeyValuePair<string, string> header in Headers)
        {
            builder.Append(header.Key).Append(": ").Append(header.Value).Append("\r\n");
        }

        builder.Append("\r\n");
        byte[] headerBytes = Encoding.ASCII.GetBytes(builder.ToString());
        byte[] trailer = "\r\n\r\n"u8.ToArray();
        var output = new byte[headerBytes.Length + Block.Length + trailer.Length];
        Buffer.BlockCopy(headerBytes, 0, output, 0, headerBytes.Length);
        Buffer.BlockCopy(Block, 0, output, headerBytes.Length, Block.Length);
        Buffer.BlockCopy(trailer, 0, output, headerBytes.Length + Block.Length, trailer.Length);
        return output;
    }

    public static WarcRecord Create(
        string type,
        byte[] block,
        string? targetUri = null,
        string? contentType = null,
        string? payloadDigest = null,
        IReadOnlyDictionary<string, string>? extraHeaders = null,
        DateTimeOffset? date = null)
    {
        var record = new WarcRecord { Block = block };
        record.Headers["WARC-Type"] = type;
        record.Headers["WARC-Date"] = (date ?? DateTimeOffset.UtcNow).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        record.Headers["WARC-Record-ID"] = "<urn:uuid:" + Guid.NewGuid().ToString() + ">";
        record.Headers["Content-Length"] = block.Length.ToString(CultureInfo.InvariantCulture);
        record.Headers["WARC-Block-Digest"] = Sha256Digest.WarcDigest(block);
        if (!string.IsNullOrEmpty(contentType))
        {
            record.Headers["Content-Type"] = contentType;
        }

        if (!string.IsNullOrEmpty(targetUri))
        {
            record.Headers["WARC-Target-URI"] = targetUri;
        }

        if (!string.IsNullOrEmpty(payloadDigest))
        {
            record.Headers["WARC-Payload-Digest"] = payloadDigest;
        }

        if (extraHeaders is not null)
        {
            foreach (KeyValuePair<string, string> pair in extraHeaders)
            {
                record.Headers[pair.Key] = pair.Value;
            }
        }

        return record;
    }

    internal static int IndexOfHeaderBodySeparator(byte[] block)
    {
        for (int i = 0; i + 3 < block.Length; i++)
        {
            if (block[i] == 13 && block[i + 1] == 10 && block[i + 2] == 13 && block[i + 3] == 10)
            {
                return i;
            }
        }

        return -1;
    }
}
