using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace TarnishedTool.Utilities;

// Stores a gold path as a short text token inside lines.json. Positions are kept to the
// centimetre and every value is written as the difference from the previous vertex, as
// variable-length integers, so a typical vertex takes a few bytes.
public static class GoldPathCodec
{
    private const string Prefix = "GP1:";
    private const int MaxVertices = 100000;

    public static string Encode(IReadOnlyList<PathSample> path)
    {
        if (path == null || path.Count < 2) return null;

        using var stream = new MemoryStream();
        WriteVarint(stream, (ulong)path.Count);
        uint time = 0, frame = 0;
        long x = 0, y = 0, z = 0;
        foreach (var sample in path)
        {
            long cx = Centimetres(sample.World.X), cy = Centimetres(sample.World.Y), cz = Centimetres(sample.World.Z);
            WriteVarint(stream, sample.TimeMs - time);
            WriteSigned(stream, (long)sample.Frame - frame);
            WriteSigned(stream, cx - x);
            WriteSigned(stream, cy - y);
            WriteSigned(stream, cz - z);
            time = sample.TimeMs;
            frame = sample.Frame;
            x = cx; y = cy; z = cz;
        }
        return Prefix + Convert.ToBase64String(stream.ToArray());
    }

    // Null when the token is missing or unreadable.
    public static IReadOnlyList<PathSample> Decode(string token)
    {
        if (string.IsNullOrEmpty(token) || !token.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        try
        {
            using var stream = new MemoryStream(Convert.FromBase64String(token.Substring(Prefix.Length)));
            ulong count = ReadVarint(stream);
            if (count < 2 || count > MaxVertices) return null;

            var path = new List<PathSample>((int)count);
            uint time = 0, frame = 0;
            long x = 0, y = 0, z = 0;
            for (ulong i = 0; i < count; i++)
            {
                time = checked(time + (uint)ReadVarint(stream));
                frame = (uint)(frame + ReadSigned(stream));
                x += ReadSigned(stream);
                y += ReadSigned(stream);
                z += ReadSigned(stream);
                path.Add(new PathSample(time, frame, new Vector3(x / 100f, y / 100f, z / 100f)));
            }
            return path;
        }
        catch
        {
            return null;
        }
    }

    private static long Centimetres(float metres) => (long)Math.Round(metres * 100.0);

    private static void WriteSigned(Stream s, long value) => WriteVarint(s, (ulong)((value << 1) ^ (value >> 63)));

    private static long ReadSigned(Stream s)
    {
        ulong v = ReadVarint(s);
        return (long)(v >> 1) ^ -(long)(v & 1);
    }

    private static void WriteVarint(Stream s, ulong value)
    {
        while (value >= 0x80)
        {
            s.WriteByte((byte)(value | 0x80));
            value >>= 7;
        }
        s.WriteByte((byte)value);
    }

    private static ulong ReadVarint(Stream s)
    {
        ulong result = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            int b = s.ReadByte();
            if (b < 0) throw new EndOfStreamException();
            result |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80) return result;
        }
        throw new InvalidDataException();
    }
}
