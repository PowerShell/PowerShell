// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using System.Security.Cryptography;
using System.Text;

namespace DotShell.Archive.Runtime;

public static class Sha256Digest
{
    public static string Hex(ReadOnlySpan<byte> data)
    {
        return Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    }

    public static string Hex(byte[] data) => Hex(data.AsSpan());

    public static string HexFile(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    public static string WarcDigest(ReadOnlySpan<byte> data) => "sha256:" + Hex(data);

    public static string WarcDigest(byte[] data) => WarcDigest(data.AsSpan());

    public static bool EqualsDigest(string? recorded, string computedHex)
    {
        if (string.IsNullOrWhiteSpace(recorded))
        {
            return false;
        }

        string value = recorded.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
            ? recorded["sha256:".Length..]
            : recorded;
        return string.Equals(value, computedHex, StringComparison.OrdinalIgnoreCase);
    }

    public static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);
}
