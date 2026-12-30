// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Globalization;
using System.Text;

namespace DotShell.Archive.Web.Warc;

public sealed class WarcLocatedRecord
{
    public required WarcRecord Record { get; init; }

    public required long Offset { get; init; }

    public required long Length { get; init; }
}

public static class WarcReader
{
    public static IReadOnlyList<WarcLocatedRecord> ReadFile(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        bool gzip = path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) || GzipMember.IsGzipMagic(data, 0);
        return gzip ? ReadGzipMembers(data) : ReadPlain(data);
    }

    public static WarcRecord ReadAtOffset(string path, long offset)
    {
        byte[] data = File.ReadAllBytes(path);
        if (offset < 0 || offset >= data.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        if (GzipMember.IsGzipMagic(data, (int)offset) || path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
        {
            int length = GzipMember.MeasureMember(data, (int)offset);
            byte[] uncompressed = GzipMember.Decompress(data, (int)offset, length);
            return ParseRecords(uncompressed, 0).First().Record;
        }

        return ParseRecords(data, (int)offset).First().Record;
    }

    public static IReadOnlyList<WarcLocatedRecord> ReadPlain(byte[] data) => ParseRecords(data, 0);

    public static IReadOnlyList<WarcLocatedRecord> ReadGzipMembers(byte[] data)
    {
        var records = new List<WarcLocatedRecord>();
        foreach ((int offset, int length, byte[] uncompressed) in GzipMember.ReadMembers(data))
        {
            WarcLocatedRecord parsed = ParseRecords(uncompressed, 0).First();
            records.Add(new WarcLocatedRecord
            {
                Record = parsed.Record,
                Offset = offset,
                Length = length,
            });
        }

        return records;
    }

    public static List<WarcLocatedRecord> ParseRecords(byte[] data, int start)
    {
        var records = new List<WarcLocatedRecord>();
        int position = start;
        while (position < data.Length)
        {
            while (position < data.Length && (data[position] == (byte)'\r' || data[position] == (byte)'\n'))
            {
                position++;
            }

            if (position >= data.Length)
            {
                break;
            }

            int recordStart = position;
            int headerEnd = IndexOf(data, "\r\n\r\n"u8, position);
            if (headerEnd < 0)
            {
                throw new InvalidDataException($"WARC header terminator missing at offset {position}.");
            }

            string headerText = Encoding.ASCII.GetString(data, position, headerEnd - position);
            var record = new WarcRecord();
            string[] lines = headerText.Split("\r\n");
            if (lines.Length == 0 || !lines[0].StartsWith("WARC/", StringComparison.Ordinal))
            {
                throw new InvalidDataException($"Expected WARC version line at offset {position}.");
            }

            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon <= 0)
                {
                    continue;
                }

                record.Headers[lines[i][..colon].Trim()] = lines[i][(colon + 1)..].Trim();
            }

            int contentLength = record.ContentLength;
            int blockStart = headerEnd + 4;
            if (blockStart + contentLength > data.Length)
            {
                throw new InvalidDataException($"WARC Content-Length overruns the file at offset {recordStart}.");
            }

            record.Block = data[blockStart..(blockStart + contentLength)];
            int recordEnd = blockStart + contentLength;
            if (recordEnd + 4 <= data.Length
                && data[recordEnd] == 13 && data[recordEnd + 1] == 10
                && data[recordEnd + 2] == 13 && data[recordEnd + 3] == 10)
            {
                recordEnd += 4;
            }

            records.Add(new WarcLocatedRecord
            {
                Record = record,
                Offset = recordStart,
                Length = recordEnd - recordStart,
            });
            position = recordEnd;
        }

        return records;
    }

    private static int IndexOf(byte[] data, ReadOnlySpan<byte> needle, int start)
    {
        for (int i = start; i + needle.Length <= data.Length; i++)
        {
            bool match = true;
            for (int j = 0; j < needle.Length; j++)
            {
                if (data[i + j] != needle[j])
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                return i;
            }
        }

        return -1;
    }
}
