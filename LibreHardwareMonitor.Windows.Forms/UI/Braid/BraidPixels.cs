// K26K Hardware Monitor - light that is added directly to the pixels of a picture.
// Copyright (C) 2026 K26K Hardware Monitor contributors
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU Affero General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU Affero General Public License for more details.
//
// You should have received a copy of the GNU Affero General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.

using System;
using System.Runtime.CompilerServices;
#if NET
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
#endif
using SkiaSharp;
using static LibreHardwareMonitor.Windows.Forms.UI.Braid.BraidMath;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// Adds light to a picture of 32 bit pixels (blue first, opaque). Skia draws shapes quickly, but a bundle of a hundred hairs
/// is much cheaper point by point. All coordinates are pixels of the picture; nothing here allocates memory.
/// </summary>
internal sealed unsafe class BraidPixels
{
    internal const uint RedBlue = 0x00FF00FF;
    private const int FallSteps = 1024;

    // brightness of a point of light over the squared distance (0 = middle, FallSteps = rim):
    // a round glow, and a small hot core in a wide faint halo
    private static readonly byte[] GlowFall = Fall(GlowCurve);
    private static readonly byte[] StarFall = Fall(r => 0.72 * Math.Exp(-r * r * 42) + 0.28 * Math.Exp(-r * 4.2) * (1 - r));

    public uint* First { get; private set; }

    /// <summary>Pixels from one row to the next.</summary>
    public int Stride { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }

    /// <summary>The part that takes light; Right and Bottom do not belong to it.</summary>
    public int Left { get; private set; }
    public int Top { get; private set; }
    public int Right { get; private set; }
    public int Bottom { get; private set; }

    /// <summary>From now on light falls only into this part. Whatever is drawn anew for every frame has to stay inside what is copied for it.</summary>
    public void Limit(SKRectI part)
    {
        Left = Math.Max(0, part.Left);
        Top = Math.Max(0, part.Top);
        Right = Math.Max(Left, Math.Min(Width, part.Right));
        Bottom = Math.Max(Top, Math.Min(Height, part.Bottom));
    }

    public void Attach(IntPtr pixels, int rowBytes, int width, int height)
    {
        First = (uint*)pixels;
        Stride = rowBytes / 4;
        Width = Right = width;
        Height = Bottom = height;
        Left = Top = 0;
    }

    public void Attach(SKBitmap bitmap) => Attach(bitmap.GetPixels(), bitmap.RowBytes, bitmap.Width, bitmap.Height);

    private static byte[] Fall(Func<double, double> curve)
    {
        var table = new byte[FallSteps + 1];
        for (int i = 0; i < FallSteps; i++)
            table[i] = (byte)Clamp(curve(Math.Sqrt(i / (double)FallSteps)) * 255 + 0.5, 0, 255);
        return table;
    }

    private static double GlowCurve(double r) =>
        r <= 0.18 ? Lerp(1, 0.52, r / 0.18)
        : r <= 0.42 ? Lerp(0.52, 0.17, (r - 0.18) / 0.24)
        : r <= 0.7 ? Lerp(0.17, 0.04, (r - 0.42) / 0.28)
        : Lerp(0.04, 0, (r - 0.7) / 0.3);

    /// <summary>One row of a soft round light, for pictures that are drawn row by row.</summary>
    /// <param name="line">The first pixel of the row.</param>
    public static void GlowRow(uint* line, int width, int row, double x, double y, double radius, SKColor color, double strength)
    {
        double dy = row - y, rest = radius * radius - dy * dy;
        if (rest <= 0 || strength <= 0.004)
            return;
        fixed (byte* table = GlowFall)
            LightRow(line, table, 0, width, x, dy * dy, Math.Sqrt(rest), radius, (uint)(color.Red << 16 | color.Blue), color.Green, (uint)(Clamp(strength, 0, 1) * 256));
    }

    /// <summary>One row of a small bright point with a faint halo.</summary>
    public static void StarRow(uint* line, int width, int row, double x, double y, double radius, SKColor color, double strength)
    {
        double dy = row - y, rest = radius * radius - dy * dy;
        if (rest <= 0 || strength <= 0.004)
            return;
        fixed (byte* table = StarFall)
            LightRow(line, table, 0, width, x, dy * dy, Math.Sqrt(rest), radius, (uint)(color.Red << 16 | color.Blue), color.Green, (uint)(Clamp(strength, 0, 1) * 256));
    }

    /// <summary>A soft round light.</summary>
    public void Glow(double x, double y, double radius, SKColor color, double strength) => Light(GlowFall, x, y, radius, color, strength);

    /// <summary>A small bright point with a faint halo.</summary>
    public void Star(double x, double y, double radius, SKColor color, double strength) => Light(StarFall, x, y, radius, color, strength);

    [MethodImpl(Hot)]
    private void Light(byte[] fall, double x, double y, double radius, SKColor color, double strength)
    {
        if (strength <= 0.004 || radius <= 0.3)
            return;
        uint amount = (uint)(Clamp(strength, 0, 1) * 256), redBlue = (uint)(color.Red << 16 | color.Blue), green = color.Green;
        int top = Math.Max(Top, (int)Math.Ceiling(y - radius)), bottom = Math.Min(Bottom - 1, (int)Math.Floor(y + radius));
        fixed (byte* table = fall)
        {
            for (int row = top; row <= bottom; row++)
            {
                double dy = row - y;
                LightRow(First + (long)row * Stride, table, Left, Right, x, dy * dy, Math.Sqrt(Math.Max(0, radius * radius - dy * dy)), radius, redBlue, green, amount);
            }
        }
    }

    [MethodImpl(Hot)]
    private static void LightRow(uint* line, byte* table, int from, int to, double x, double squared, double half, double radius, uint redBlue, uint green, uint amount)
    {
        int left = Math.Max(from, (int)Math.Ceiling(x - half)), right = Math.Min(to - 1, (int)Math.Floor(x + half));
        float perPixel = (float)(FallSteps / (radius * radius)), dx = (float)(left - x), rest = (float)squared * perPixel;
        uint* pixel = line + left;
        for (int column = left; column <= right; column++, pixel++, dx++)
        {
            int distance = (int)(dx * dx * perPixel + rest);
            uint light = table[distance > FallSteps ? FallSteps : distance] * amount >> 8;
            if (light > 0)
                Add(pixel, (redBlue * light >> 8) & RedBlue, green * light >> 8);
        }
    }

    /// <summary>One point of a fine thread: its light falls on the four pixels around it.</summary>
    /// <param name="redBlue">Red and blue of the color (0x00RR00BB).</param>
    /// <param name="light">Strength, 256 = full.</param>
    [MethodImpl(Hot)]
    public void Drop(float x, float y, uint redBlue, uint green, float light)
    {
        int fx = (int)(x * 256), fy = (int)(y * 256), column = fx >> 8, row = fy >> 8;
        if ((uint)(column - Left) >= (uint)(Right - Left - 1) || (uint)(row - Top) >= (uint)(Bottom - Top - 1))
            return;
        uint all = light >= 256 ? 256u : (uint)light, right = all * (uint)(fx & 255) >> 8, left = all - right, below = (uint)(fy & 255);
        uint leftBelow = left * below >> 8, rightBelow = right * below >> 8;
        uint* pixel = First + (long)row * Stride + column;
        AddPair(pixel, left - leftBelow, right - rightBelow, redBlue, green);
        AddPair(pixel + Stride, leftBelow, rightBelow, redBlue, green);
    }

    /// <summary>Adds a color to two neighbors, each with its own share of 256. The same as <see cref="Add"/>, but both at once; less than 4 is not seen.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddPair(uint* pixel, uint left, uint right, uint redBlue, uint green)
    {
        const ulong RedBlues = 0x00FF00FF00FF00FF, Greens = 0x000000FF000000FF;
        // no jumps here: whether a share is that small changes from point to point
        uint here = (uint)((int)(3 - left) >> 31), beside = (uint)((int)(3 - right) >> 31);
        left &= here;
        right &= beside;
        // read and written one by one: the next point of the thread begins at one of them
        ulong shares = left | (ulong)right << 32, old = pixel[0] | (ulong)pixel[1] << 32;
        ulong first = (redBlue * shares >> 8 & RedBlues) + (old & RedBlues), second = (green * shares >> 8 & Greens) + (old >> 8 & Greens);
        ulong over = first & 0x0100010001000100, more = second & 0x0000010000000100;
        first = (first | over - (over >> 8)) & RedBlues;
        second = (second | more - (more >> 8)) & Greens;
        old = old & 0xFF000000FF000000 | first | second << 8;
        pixel[0] = (uint)old | here & 0xFF000000;
        pixel[1] = (uint)(old >> 32) | beside & 0xFF000000;
    }

    /// <summary>Adds a color to the pixels of a row, each with its own share of 256; several at once if the processor can do it, with the same result.</summary>
    [MethodImpl(Hot)]
    internal static void AddRow(uint* pixels, int* shares, int count, uint redBlue, uint green)
    {
        int x = 0;
#if NET
        if (Avx2.IsSupported)
        {
            Vector256<int> two = Vector256.Create((int)redBlue), one = Vector256.Create((int)green);
            for (; x <= count - Vector256<int>.Count; x += Vector256<int>.Count)
            {
                Vector256<int> share = Vector256.Load(shares + x);
                if (share == Vector256<int>.Zero)
                    continue;
                Vector256<int> more = (two * share >>> 8 & Vector256.Create((int)RedBlue)) | (one * share & Vector256.Create(0xFF00));
                Vector256<int> full = Vector256.GreaterThan(share, Vector256<int>.Zero) & Vector256.Create(unchecked((int)0xFF000000));
                (Avx2.AddSaturate(Vector256.Load((byte*)(pixels + x)), more.AsByte()).AsInt32() | full).Store((int*)pixels + x);
            }
        }
#endif
        for (; x < count; x++)
        {
            uint share = (uint)shares[x];
            if (share > 0)
                Add(pixels + x, (redBlue * share >> 8) & RedBlue, green * share >> 8);
        }
    }

    /// <summary>A fine thread of light in any direction, about one pixel wide, through the points from .. from + count - 1.</summary>
    [MethodImpl(Hot)]
    public void Thread(double[] xs, double[] ys, int from, int count, SKColor color, double strength)
    {
        uint redBlue = (uint)(color.Red << 16 | color.Blue), green = color.Green;
        float light = (float)(strength * 256);
        double left = 0;
        for (int i = from; i + 1 < from + count; i++)
        {
            double dx = xs[i + 1] - xs[i], dy = ys[i + 1] - ys[i], length = Math.Sqrt(dx * dx + dy * dy);
            if (length < 1e-6)
                continue;
            dx /= length;
            dy /= length;
            double at = left;
            for (; at < length; at++)
                Drop((float)(xs[i] + dx * at), (float)(ys[i] + dy * at), redBlue, green, light);
            left = at - length;
        }
    }

    /// <summary>Takes a part of a picture of the same size.</summary>
    [MethodImpl(Hot)]
    public void Copy(BraidPixels from, SKRectI part)
    {
        int left = Math.Max(0, part.Left), top = Math.Max(0, part.Top), right = Math.Min(Width, part.Right), bottom = Math.Min(Height, part.Bottom);
        long bytes = (right - left) * 4L;
        for (int row = top; row < bottom && bytes > 0; row++)
            Buffer.MemoryCopy(from.First + (long)row * from.Stride + left, First + (long)row * Stride + left, bytes, bytes);
    }

    /// <summary>Goes towards the dark ground color.</summary>
    /// <param name="share">0 = nothing changes, 256 = only the ground color is left.</param>
    internal static void Darken(uint* pixel, uint share)
    {
        const uint DeepRedBlue = 0x000C0016, DeepGreen = 0x06;
        uint keep = 256 - share;
        *pixel = 0xFF000000 | ((*pixel & RedBlue) * keep + DeepRedBlue * share >> 8) & RedBlue | ((*pixel >> 8 & 0xFF) * keep + DeepGreen * share >> 8) << 8;
    }

    /// <summary>Adds red and blue in one step and green in another; each of them stops at 255.</summary>
    internal static void Add(uint* pixel, uint redBlue, uint green)
    {
        uint old = *pixel;
        redBlue += old & RedBlue;
        green += (old >> 8) & 0xFF;
        uint over = redBlue & 0x01000100;
        redBlue = (redBlue | (over - (over >> 8))) & RedBlue;
        if (green > 255)
            green = 255;
        *pixel = 0xFF000000 | redBlue | green << 8;
    }
}
