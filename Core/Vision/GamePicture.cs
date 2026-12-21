using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace JinxyMac.Core;

/// <summary>
/// Turning a picture of the game into something worth matching against, and
/// working out where in it to look.
/// </summary>
/// <remarks>
/// The sums only — taking the picture is the platform's job and lives apart from
/// this, because on a Mac it needs the Screen Recording permission and on Windows
/// it needed a DPI-awareness dance. Everything here is arithmetic over bytes, so
/// it is the same on both and can be checked without a screen.
/// </remarks>
public static class GamePicture
{
    /// <summary>
    /// Where to look for ability buttons.
    /// </summary>
    /// <remarks>
    /// They are measured from the bottom and the middle of the game, so drawn
    /// bigger they are also further up and further out: at 150% they had already
    /// gone past the top of a place that did not grow with them.
    /// </remarks>
    public static (int Left, int Top, int Width, int Height) AbilityPlace(
        int width, int height, double size)
    {
        double up = Math.Min(1, 0.35 * Math.Max(1, size));
        double out_ = Math.Min(0.5, 0.35 * Math.Max(1, size / 1.5));

        int left = (int)(width * (0.5 - out_));
        int top = (int)(height * (1 - up));

        return (left, top, width / 2 - left, height * 97 / 100 - top);
    }

    /// <summary>
    /// How white each pixel is, rather than how bright.
    /// </summary>
    /// <remarks>
    /// Prompts are written in white, and health bars are not. Taking the least of
    /// blue, green and red keeps white and drops anything with colour in it,
    /// which is most of what a prompt is drawn over.
    /// </remarks>
    public static GrayImage ToGray(byte[] colour, int width, int height)
    {
        var gray = new byte[width * height];
        FillGray(colour, gray);
        return new GrayImage(width, height, gray);
    }

    /// <summary>
    /// The same, into a buffer that already exists.
    /// </summary>
    /// <remarks>
    /// Drawn over rather than allocated, because this runs on every look and
    /// would otherwise make megabytes a second for the collector to clear up
    /// while a game is trying to use the machine.
    /// </remarks>
    public static void FillGray(byte[] colour, byte[] gray)
    {
        int i = 0;

        if (Vector256.IsHardwareAccelerated)
        {
            // Eight at a time. The least of blue, green and red ends up in the
            // first byte of each. Measured on Windows at 10 ms down to 4.
            ReadOnlySpan<uint> dots = MemoryMarshal.Cast<byte, uint>(colour);

            for (; i <= gray.Length - 8; i += 8)
            {
                Vector256<uint> v = Vector256.Create(dots.Slice(i, 8));

                Vector256<uint> least = Vector256.Min(
                    v.AsByte(),
                    Vector256.Min((v >> 8).AsByte(), (v >> 16).AsByte())).AsUInt32()
                    & Vector256.Create(0xFFu);

                Vector128<ushort> half = Vector128.Narrow(least.GetLower(), least.GetUpper());

                BinaryPrimitives.WriteUInt64LittleEndian(
                    gray.AsSpan(i), Vector128.Narrow(half, half).AsUInt64().ToScalar());
            }
        }

        for (int at = i * 4; i < gray.Length; i++, at += 4)
            gray[i] = Math.Min(colour[at], Math.Min(colour[at + 1], colour[at + 2]));
    }
}
