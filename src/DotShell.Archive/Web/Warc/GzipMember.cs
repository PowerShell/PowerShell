// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.IO.Compression;

namespace DotShell.Archive.Web.Warc;

internal static class GzipMember
{
    public static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            gzip.Write(data, 0, data.Length);
        }

        return output.ToArray();
    }

    public static byte[] Decompress(byte[] data, int offset, int length)
    {
        using var input = new MemoryStream(data, offset, length, writable: false);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        gzip.CopyTo(output);
        return output.ToArray();
    }

    public static bool IsGzipMagic(byte[] data, int offset)
    {
        return offset + 1 < data.Length && data[offset] == 0x1f && data[offset + 1] == 0x8b;
    }

    /// <summary>
    /// Finds the compressed length of one gzip member starting at <paramref name="offset"/>.
    /// </summary>
    public static int MeasureMember(byte[] data, int offset)
    {
        if (!IsGzipMagic(data, offset))
        {
            throw new InvalidDataException($"Missing gzip member magic at offset {offset}.");
        }

        int position = offset + 10;
        if (position > data.Length)
        {
            throw new InvalidDataException("Truncated gzip header.");
        }

        byte flags = data[offset + 3];
        if ((flags & 0x04) != 0)
        {
            if (position + 1 >= data.Length)
            {
                throw new InvalidDataException("Truncated gzip extra field.");
            }

            int extraLength = data[position] | (data[position + 1] << 8);
            position += 2 + extraLength;
        }

        if ((flags & 0x08) != 0)
        {
            position = SkipZeroTerminated(data, position);
        }

        if ((flags & 0x10) != 0)
        {
            position = SkipZeroTerminated(data, position);
        }

        if ((flags & 0x02) != 0)
        {
            position += 2;
        }

        if (position >= data.Length)
        {
            throw new InvalidDataException("Truncated gzip member.");
        }

        byte[] uncompressed;
        using (var slice = new MemoryStream(data, position, data.Length - position, writable: false))
        using (var deflate = new DeflateStream(slice, CompressionMode.Decompress))
        using (var output = new MemoryStream())
        {
            deflate.CopyTo(output);
            uncompressed = output.ToArray();
        }

        uint crc = Crc32(uncompressed);
        uint size = (uint)uncompressed.Length;
        for (int footer = position; footer + 8 <= data.Length; footer++)
        {
            if (BitConverter.ToUInt32(data, footer) != crc || BitConverter.ToUInt32(data, footer + 4) != size)
            {
                continue;
            }

            int memberLength = footer + 8 - offset;
            try
            {
                byte[] roundTrip = Decompress(data, offset, memberLength);
                if (roundTrip.AsSpan().SequenceEqual(uncompressed))
                {
                    return memberLength;
                }
            }
            catch (InvalidDataException)
            {
                // CRC/ISIZE can appear inside compressed bytes; keep scanning.
            }
        }

        throw new InvalidDataException($"Unable to locate gzip member boundary at offset {offset}.");
    }

    public static IEnumerable<(int Offset, int Length, byte[] Uncompressed)> ReadMembers(byte[] data)
    {
        int offset = 0;
        while (offset < data.Length)
        {
            while (offset < data.Length && data[offset] == 0)
            {
                offset++;
            }

            if (offset >= data.Length)
            {
                yield break;
            }

            int length = MeasureMember(data, offset);
            yield return (offset, length, Decompress(data, offset, length));
            offset += length;
        }
    }

    private static int SkipZeroTerminated(byte[] data, int position)
    {
        while (position < data.Length && data[position] != 0)
        {
            position++;
        }

        return position < data.Length ? position + 1 : position;
    }

    private static uint Crc32(byte[] data)
    {
        uint crc = 0xffffffff;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int i = 0; i < 8; i++)
            {
                uint mask = (uint)-(int)(crc & 1);
                crc = (crc >> 1) ^ (0xedb88320 & mask);
            }
        }

        return ~crc;
    }
}
