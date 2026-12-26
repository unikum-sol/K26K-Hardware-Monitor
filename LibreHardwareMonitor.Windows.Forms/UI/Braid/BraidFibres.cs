// K26K Hardware Monitor - strands of light made of single hairs.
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
using SkiaSharp;
using static LibreHardwareMonitor.Windows.Forms.UI.Braid.BraidMath;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// The course of a bundle of hairs in one picture. It is worked out for pairs of pixel columns: middle, half width, room for the
/// loose hairs, light, and the place in the hair table, which moves on with the flow.
/// </summary>
internal sealed class BraidCourse
{
    /// <summary>One point of the course in design units. Light is 1 for a normal strand and may be more.</summary>
    public struct Point
    {
        public double X, Y, HalfWidth, Loose, Fray, Light;
    }

    /// <summary>Where a pair lies in the picture: the row of the middle of both columns, and how many rows the hairs can reach from there.</summary>
    internal struct Place
    {
        public int Row0, Row1, Reach;
        /// <summary>Both columns get the same light.</summary>
        public bool Level;
    }

    internal readonly Place[] Places;
    // level pairs and steep ones apart: a hair does the same for all pairs of a list
    internal readonly BraidPairs[] Level, Steep;
    /// <summary>How many level pairs lie before a pair; the others before it are steep.</summary>
    internal readonly int[] LevelBefore;
    private readonly int _width;
    private double[] _shine = new double[128], _steep = new double[128];

    public BraidCourse(int pictureWidth)
    {
        _width = pictureWidth & ~1;
        int pairs = pictureWidth / 2 + 1;
        Places = new Place[pairs];
        Level = new BraidPairs[pairs / BraidPairs.Count + 1];
        Steep = new BraidPairs[Level.Length];
        LevelBefore = new int[pairs + 1];
    }

    /// <summary>First column of pixels.</summary>
    internal int Left { get; private set; }
    internal int Count { get; private set; }

    /// <summary>Works out the pairs of columns between the points.</summary>
    /// <param name="scale">Pixels per design unit.</param>
    /// <param name="flow">How far the light has flowed, in design units.</param>
    [MethodImpl(Hot)]
    public unsafe void Fill(Point[] points, int count, double scale, double flow)
    {
        if (_shine.Length < count)
        {
            _shine = new double[count];
            _steep = new double[count];
        }
        for (int i = 0; i < count; i++)
        {
            Point before = points[Math.Max(0, i - 1)], after = points[Math.Min(count - 1, i + 1)];
            double rise = (after.Y - before.Y) / (after.X - before.X);
            _shine[i] = Sheen(rise);
            _steep[i] = Math.Sqrt(1 + rise * rise);
        }
        // the shine comes and goes softly along the strand
        for (int pass = 0; pass < 6; pass++)
        {
            double last = _shine[0];
            for (int i = 1; i < count - 1; i++)
            {
                double now = _shine[i];
                _shine[i] = 0.25 * last + 0.5 * now + 0.25 * _shine[i + 1];
                last = now;
            }
        }

        const double Unit = 65536;
        Left = Math.Max(0, (int)Math.Ceiling(points[0].X * scale) + 1 & ~1);
        int end = Math.Min(_width, (int)Math.Ceiling(points[count - 1].X * scale)) & ~1, s = 0;
        Count = Math.Max(0, (end - Left) / 2);
        double way = 0, thickness = 1 + BraidLoom.Thicker(scale);
        int level = 0, band = 2 * BraidLoom.Rows(scale) * sizeof(uint);
        bool thick = BraidLoom.IsThick(scale);
        for (int c = 0; c < Count; c++)
        {
            double x = (Left + 2 * c + 0.5) / scale;
            while (s < count - 2 && points[s + 1].X <= x)
            {
                way += Distance(points[s], points[s + 1]);
                s++;
            }
            Point a = points[s], b = points[s + 1];
            double dx = b.X - a.X, dy = b.Y - a.Y, length = Distance(a, b), f = (x - a.X) / dx;
            // the hairs are moved up and down only, so a steep strand gets more height to keep its width; it grows from column to column
            double wide = Lerp(_steep[s], _steep[s + 1], f), steep = scale * wide, slope = dy / dx * 0.5 / scale, y = a.Y + dy * f;
            double half = Lerp(a.HalfWidth, b.HalfWidth, f) * steep * BraidHairs.Range, loose = Lerp(a.Loose, b.Loose, f) * steep * BraidHairs.Range, fray = Lerp(a.Fray, b.Fray, f) * steep;
            double grow = (b.HalfWidth * _steep[s + 1] - a.HalfWidth * _steep[s]) / dx * BraidHairs.Range;
            // for the same reason a hair takes more rows of a column where it runs steeply; they share its light
            double more = thickness * wide - 1, dim = 1 / wide;
            int rows = more < 0.06 ? 0 : (int)(256 * Math.Min(1, more)), up = rows << BraidLay.Point - 9;
            int middle0 = (int)((y - slope) * scale * Unit), middle1 = (int)((y + slope) * scale * Unit);

            ref Place place = ref Places[c];
            place.Row0 = middle0 >> 16;
            place.Row1 = middle1 >> 16;
            place.Reach = (int)(half + loose + fray) + 4;
            place.Level = !thick && Math.Abs(dy / dx) <= 0.2 && place.Row0 == place.Row1;
            LevelBefore[c] = level;
            int at = place.Level ? level++ : c - level, i = at % BraidPairs.Count;
            ref BraidPairs pairs = ref (place.Level ? Level : Steep)[at / BraidPairs.Count];
            pairs.HalfWidth[i] = (int)(half * 256);
            pairs.Loose[i] = (int)(loose * 256);
            pairs.Fray[i] = (int)(fray * 256) << BraidLay.Point - 16;
            pairs.Light[i] = (int)(Clamp(Lerp(a.Light, b.Light, f) * Lerp(_shine[s], _shine[s + 1], f) * dim, 0, 6) * 256);
            pairs.At[i] = (int)Math.Floor(way + length * f - flow);
            pairs.Rest0[i] = ((middle0 & 0xFFFF) << BraidLay.Point - 16) - up;
            pairs.Rest1[i] = ((middle1 & 0xFFFF) << BraidLay.Point - 16) - up;
            pairs.Band[i] = c * band;
            pairs.More[i] = rows;
            pairs.Grow[i] = (int)(grow * 256);
        }
        LevelBefore[Count] = level;
    }

    private static double Distance(Point a, Point b)
    {
        double x = b.X - a.X, y = b.Y - a.Y;
        return Math.Sqrt(x * x + y * y);
    }

    /// <summary>Silk shines where it lies at a certain angle to the light: soft bands over the slope.</summary>
    private static double Sheen(double slope)
    {
        double level = (slope + 0.012) / 0.05, steep = (Math.Abs(slope) - 0.85) / 0.28;
        return 0.66 + 0.7 * Math.Exp(-level * level) + 0.4 * Math.Exp(-steep * steep);
    }
}

/// <summary>
/// The hairs of a bundle, worked out once and laid along any course afterwards. Two thirds of them lie in locks that turn slowly
/// around each other, the others go their own way through the bundle, and a few leave it for a while. Hairs at the back of the
/// turn are darker, so the bundle looks round.
/// </summary>
internal sealed class BraidHairs
{
    /// <summary>Length of the table in design units; it repeats without a seam.</summary>
    internal const int Length = 2048, Mask = Length - 1;
    /// <summary>Greatest distance from the middle in the table, in half widths.</summary>
    internal const double Range = 1.25;

    internal sealed class Hair
    {
        /// <summary>Per place: distance from the middle (12 bits), way out of the bundle (12 bits), light (8 bits).</summary>
        public int[] Cells;
        /// <summary>Begin in the table; how much later the hair begins and how much earlier it ends than the bundle.</summary>
        public int Shift, Lead, Tail;
        /// <summary>1 = drawn with the second color of the strand.</summary>
        public int Tint;
        /// <summary>The hair leaves the bundle now and then.</summary>
        public bool Free;
        public double Speed, Fray, Bright;
    }

    internal readonly Hair[] All;

    /// <param name="turns">How often the locks turn around each other on the length of the table.</param>
    /// <param name="open">Share of the hairs that belong to no lock.</param>
    /// <param name="loose">Share of the hairs that leave the bundle now and then.</param>
    /// <param name="fray">How unequal the ends are, in design units.</param>
    public BraidHairs(int count, int locks, int turns, double open, double loose, int fray, int seed)
    {
        var random = new Random(seed);
        All = new Hair[count];
        double[] lockPhase = new double[locks], lockRadius = new double[locks], lockSpeed = new double[locks];
        int[] lockTurns = new int[locks];
        for (int l = 0; l < locks; l++)
        {
            lockPhase[l] = Tau * (l + 0.35 * random.NextDouble()) / locks;
            lockRadius[l] = 0.40 + 0.3 * random.NextDouble();
            lockTurns[l] = turns + (l % 3 == 2 ? 1 : 0);
            lockSpeed[l] = 0.86 + 0.28 * random.NextDouble();
        }
        double belly1 = random.NextDouble() * Tau, belly2 = random.NextDouble() * Tau;

        for (int i = 0; i < count; i++)
        {
            int l = i % locks;
            bool own = random.NextDouble() < open, free = random.NextDouble() < loose;
            double radius = own ? 0.25 + 0.7 * random.NextDouble() : lockRadius[l], phase = own ? random.NextDouble() * Tau : lockPhase[l];
            double inLock = own ? 0.05 : 0.10 + 0.22 * random.NextDouble(), curl = own ? 0.03 + 0.08 * random.NextDouble() : 0.02 + 0.04 * random.NextDouble();
            double p1 = random.NextDouble() * Tau, p2 = random.NextDouble() * Tau, p3 = random.NextDouble() * Tau, p4 = random.NextDouble() * Tau;
            double side = random.NextDouble() < 0.5 ? -1 : 1, far = 0.3 + 0.7 * random.NextDouble();
            int turn = own ? random.Next(1, 4) : lockTurns[l], k1 = random.Next(3, 8), k2 = own ? random.Next(5, 12) : random.Next(11, 24), k3 = random.Next(2, 6), k4 = random.Next(1, 4);
            var hair = new Hair
            {
                Free = free,
                Cells = new int[Length],
                Shift = own ? random.Next(Length) : l * 211 % Length,
                Speed = own ? 0.8 + 0.4 * random.NextDouble() : lockSpeed[l],
                Fray = random.NextDouble() * 2 - 1,
                Lead = (int)(fray * random.NextDouble() * random.NextDouble()),
                Tail = (int)(fray * random.NextDouble() * random.NextDouble()),
                Tint = random.NextDouble() < 0.28 ? 1 : 0
            };
            // a few hairs are clearly brighter than the others
            hair.Bright = random.NextDouble() < 0.09 ? 0.85 : 0.15 + 0.36 * random.NextDouble() * random.NextDouble() + 0.08 * random.NextDouble();

            for (int x = 0; x < Length; x++)
            {
                double s = Tau * x / Length, a = turn * s + phase, b = k1 * s + p1;
                double belly = 0.86 + 0.14 * Math.Sin(3 * s + belly1) + 0.08 * Math.Sin(7 * s + belly2);
                double depth = radius * Math.Cos(a) + inLock * Math.Cos(b), offset = belly * (radius * Math.Sin(a) + inLock * Math.Sin(b)) + curl * Math.Sin(k2 * s + p2);
                double front = Clamp((depth + 0.95) / 1.9, 0, 1), glint = 0.66 + 0.34 * Math.Sin(k3 * s + p3), away = 0;
                if (free)
                {
                    double e = Math.Max(0, Math.Sin(k4 * s + p4));
                    away = side * far * e * e * e * (1 + 0.25 * Math.Sin(k1 * s + p2));
                }
                int light = (int)Clamp(255 * glint * (0.25 + 0.75 * front * front), 0, 255);
                hair.Cells[x] = Twelve(offset) << 20 | (Twelve(away) & 0xFFF) << 8 | light;
            }
            All[i] = hair;
        }
    }

    private static int Twelve(double v) => (int)(Clamp(v / Range, -1, 1) * 2047);
}

/// <summary>
/// How collected light turns into color, like on a film: little light gives the deep hue, more light the color of the device,
/// and very much light runs into white.
/// </summary>
internal sealed class BraidTone
{
    internal const int Steps = 2048, Shift = 2;
    /// <summary>The color for every amount of light: blue, red and green with 16 bits for each of them.</summary>
    internal readonly ulong[] Colors = new ulong[Steps];

    public BraidTone(SKColor deep, SKColor body, double gain, double white = 0.8)
    {
        for (int i = 0; i < Steps; i++)
        {
            double light = (i << Shift) / 256.0 * gain, cover = 1 - Math.Exp(-light * 1.25), hue = Clamp((cover - 0.12) / 0.62, 0, 1);
            double burn = white * Math.Pow(1 - Math.Exp(-light * 0.42), 2.2);
            hue = hue * hue * (3 - 2 * hue);
            Colors[i] = Channel(deep.Green, body.Green, hue, cover, burn) << 32 | Channel(deep.Red, body.Red, hue, cover, burn) << 16 | Channel(deep.Blue, body.Blue, hue, cover, burn);
        }
    }

    private static ulong Channel(byte deep, byte body, double hue, double cover, double burn)
    {
        double c = Lerp(deep, body, hue);
        return (ulong)Clamp(cover * (c + (255 - c) * burn), 0, 255);
    }
}

/// <summary>
/// Collects the light of all hairs of one bundle in a narrow band that follows its course, and turns the band into colors of
/// the picture afterwards. Two sums per place: plain hairs in the lower 16 bits, hairs of the second color in the upper ones.
/// The band is kept column by column, so the two rows that a hair touches lie side by side and are written in one step.
/// </summary>
internal sealed unsafe class BraidLoom
{
    // rows of the band above its middle, all of them, and the pairs of columns
    private readonly int _middle, _rows, _pairs;
    private readonly uint[] _light;

    /// <param name="width">The longest bundle in pixels.</param>
    /// <param name="scale">Pixels per design unit.</param>
    public BraidLoom(int width, double scale)
    {
        _rows = Rows(scale);
        _middle = _rows / 2;
        _pairs = ((width + 17 & ~15) + 16) / 2;
        _light = new uint[_pairs * 2 * _rows];
    }

    /// <summary>Rows of the band. Two columns of this height belong to every pair; level pairs use only the first one.</summary>
    internal static int Rows(double scale) => 2 * (int)(88 * Math.Max(1, scale / 1.2));

    /// <summary>On large windows a hair is thicker than one pixel, then every column gets its own light.</summary>
    internal static bool IsThick(double scale) => scale > 1.01;

    /// <summary>How many pixels a hair is thicker than one pixel.</summary>
    internal static double Thicker(double scale) => IsThick(scale) ? Math.Min(scale, 2) - 1 : 0;

    /// <summary>Lays the hairs along the course.</summary>
    /// <param name="share">Share of the hairs that is there, 0..1; the next ones come in softly.</param>
    /// <param name="strength">Brightness of all of them.</param>
    /// <param name="flow">The same as for the course: hairs with their own speed move against it.</param>
    /// <param name="scale">Pixels per design unit; the same as for the course.</param>
    [MethodImpl(Hot)]
    public void Lay(BraidCourse course, BraidHairs hairs, double share, double strength, double flow, double scale)
    {
        if (course.Count > _pairs)
            return;
        double there = share * hairs.All.Length;
        bool thick = IsThick(scale);
        int[] before = course.LevelBefore;
        var line = new BraidLine { Middle = _middle << BraidLay.Point, Room = _rows - 4 << BraidLay.Point };
        fixed (uint* light = _light)
        fixed (BraidPairs* level = course.Level, steep = course.Steep)
        {
            for (int i = 0; i < hairs.All.Length; i++)
            {
                double seen = Clamp((there - i) / 5, 0, 1);
                if (seen <= 0)
                    break;
                BraidHairs.Hair hair = hairs.All[i];
                int from = Math.Min(course.Count, (int)(hair.Lead * scale / 2)), to = course.Count - (int)(hair.Tail * scale / 2);
                line.Bright = (int)(256 * hair.Bright * strength * seen);
                if (line.Bright <= 0 || from >= to)
                    continue;
                line.Shift = hair.Shift - (int)((hair.Speed - 1) * flow);
                line.Fray = (int)(hair.Fray * 256);
                line.Free = hair.Free || thick;
                // the second color adds to the upper half of the sums
                byte* band = (byte*)light + 2 * hair.Tint;
                fixed (int* cells = hair.Cells)
                {
                    line.Cells = cells;
                    line.Second = 0;
                    BraidLay.Along(band, level, before[from], before[to], line);
                    line.Second = _rows * sizeof(uint);
                    BraidLay.Along(band, steep, from - before[from], to - before[to], line);
                }
            }
        }
    }

    private const ulong Channels = 0x00FF00FF00FF00FF, Overs = 0x0100010001000100, Twice = 0x0000000100000001;

    /// <summary>Turns the collected light into colors and empties the band.</summary>
    /// <param name="plain">Tone of most hairs.</param>
    /// <param name="second">Tone of the hairs with the second color.</param>
    /// <param name="cover">How much a dense place hides what lies behind it: 0 = nothing, 256 = a lot.</param>
    /// <param name="from">First pair of columns.</param>
    /// <param name="to">End of the pairs of columns.</param>
    [MethodImpl(Hot)]
    public void Develop(BraidPixels picture, BraidCourse course, BraidTone plain, BraidTone second, int cover, int from = 0, int to = int.MaxValue)
    {
        if (course.Count > _pairs)
            return;
        to = Math.Min(to, course.Count);
        fixed (uint* light = _light)
        fixed (ulong* plainColors = plain.Colors, secondColors = second.Colors)
        fixed (BraidCourse.Place* places = course.Places)
        {
            for (int c = from; c < to; c++)
            {
                BraidCourse.Place* place = places + c;
                uint* cells = light + 2 * c * _rows + _middle, pixel = picture.First + course.Left + 2 * c;
                int reach = Math.Min(place->Reach, _middle - 3);
                if (place->Level)
                {
                    DevelopPair(picture, cells, pixel, place->Row0, reach, plainColors, secondColors, (uint)cover);
                }
                else
                {
                    DevelopColumn(picture, cells, pixel, place->Row0, reach, plainColors, secondColors, (uint)cover);
                    DevelopColumn(picture, cells + _rows, pixel + 1, place->Row1, reach, plainColors, secondColors, (uint)cover);
                }
            }
        }
    }

    /// <summary>The color of a sum of light. "keep" is how much stays of what lies behind it, 256 = all.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Color(uint sums, ulong* plain, ulong* second, uint cover, out uint keep)
    {
        uint i = Math.Min((sums & 0xFFFF) >> BraidTone.Shift, BraidTone.Steps - 1), j = Math.Min(sums >> 16 + BraidTone.Shift, BraidTone.Steps - 1);
        keep = (i + j) * cover >> 8;
        keep = keep > 240 ? 16 : 256 - keep;
        return plain[i] + second[j];
    }

    /// <summary>Every channel that has gone over 255 stops there. The channels lie 16 bits apart and are smaller than 1024.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Stop(ulong channels)
    {
        ulong over = (channels | channels >> 1) & Overs;
        return (channels | over - (over >> 8)) & Channels;
    }

    [MethodImpl(Hot)]
    private static void DevelopPair(BraidPixels picture, uint* cells, uint* column, int middle, int reach, ulong* plain, ulong* second, uint cover)
    {
        int stride = picture.Stride, top = picture.Top, height = picture.Bottom - top;
        for (int row = -reach; row <= reach; row++)
        {
            uint sums = cells[row];
            if (sums == 0)
                continue;
            cells[row] = 0;
            int y = middle + row;
            if ((uint)(y - top) >= (uint)height)
                continue;
            ulong color = Color(sums, plain, second, cover, out uint keep);
            ulong* both = (ulong*)(column + (long)y * stride);
            ulong redBlue = (*both & Channels) * keep >> 8 & Channels, green = (*both >> 8 & Channels) * keep >> 8 & 0x000000FF000000FF;
            redBlue = Stop(redBlue + (uint)color * Twice);
            green = Stop(green + (color >> 32) * Twice);
            *both = 0xFF000000FF000000 | redBlue | green << 8;
        }
    }

    [MethodImpl(Hot)]
    private static void DevelopColumn(BraidPixels picture, uint* cells, uint* column, int middle, int reach, ulong* plain, ulong* second, uint cover)
    {
        int stride = picture.Stride, top = picture.Top, height = picture.Bottom - top;
        for (int row = -reach; row <= reach; row++)
        {
            uint sums = cells[row];
            if (sums == 0)
                continue;
            cells[row] = 0;
            int y = middle + row;
            if ((uint)(y - top) >= (uint)height)
                continue;
            ulong color = Color(sums, plain, second, cover, out uint keep);
            uint* pixel = column + (long)y * stride;
            ulong old = *pixel & 0xFF00FF | (ulong)(*pixel & 0xFF00) << 24;
            color = Stop((old * keep >> 8 & Channels) + color);
            *pixel = 0xFF000000 | (uint)color | (uint)(color >> 24);
        }
    }
}
