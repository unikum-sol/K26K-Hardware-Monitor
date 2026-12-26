// K26K Hardware Monitor - the net of processor threads at the top of the Braid dashboard.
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
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using SkiaSharp;
using static LibreHardwareMonitor.Windows.Forms.UI.Braid.BraidMath;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// The net at the top: threads of light hang across the window, sag towards the middle and fray out into the stage. Every thread of
/// the processor is a small ring of light in it. The net belongs to the still picture, the rings are drawn anew for every frame:
/// a few threads that swing around each other, lit up to the load.
/// </summary>
internal sealed unsafe class BraidNet : BraidLayer
{
    private const int MostRings = 64;
    private static readonly SKColor Hair = BraidMaterial.Hex(0x8A72D6), Dust = BraidMaterial.Hex(0xCDBBFF);

    private readonly BraidLayout _layout;
    private readonly double _scale;
    private readonly int _threads, _group, _perRow, _width;
    private readonly float _distance, _cell, _first, _hang, _bottom, _foot;
    private readonly float[] _x, _y;

    /// <param name="threads">Number of threads of the processor.</param>
    public BraidNet(BraidLayout layout, int threads)
    {
        _layout = layout;
        _scale = layout.Scale;
        _width = layout.PixelWidth;
        _threads = threads;
        // more than 64 threads share the rings
        _group = Math.Max(1, (threads + MostRings - 1) / MostRings);
        Count = (threads + _group - 1) / _group;
        Rows = Count <= 16 ? 1 : Count <= 32 ? 2 : 4;
        _perRow = Math.Max(1, (Count + Rows - 1) / Rows);
        Size = Rows == 1 ? 1 : Rows == 2 ? 0.66f : 0.42f;

        // the size of a mesh, the first line of rings, how much the lines sag, and how far the net hangs down
        float wide = layout.Width - 2 * BraidLayout.Left;
        _distance = wide / (Count == 0 ? 12 : Rows == 1 ? _perRow : _perRow + 0.5f);
        _cell = Rows == 1 ? 124 : 132f / Rows;
        _first = Rows == 1 ? 160 : 108 + _cell / 2;
        _hang = Rows == 1 ? 1 : Rows == 2 ? 0.6f : 0.36f;
        _bottom = Rows == 1 ? 1.72f : Rows + 0.6f;
        _foot = 100 + _cell * _bottom + 34;

        _x = new float[Count];
        _y = new float[Count];
        for (int i = 0; i < Count; i++)
        {
            int row = i / _perRow;
            _x[i] = BraidLayout.Left + _distance * (i % _perRow + 0.5f + row % 2 * 0.5f);
            _y[i] = Height(_x[i], row + 0.5f);
        }

        Top = Math.Max(0, (int)(96 * _scale));
        Bottom = Math.Min(layout.PixelHeight, (int)((_foot + 8) * _scale));
        MakeHollow();
        MakeWeb();
        MakeLight();
        MakeRing();
    }

    /// <summary>Number of rings and in how many rows they hang; 1 = full size.</summary>
    public int Count { get; }
    public int Rows { get; }
    public float Size { get; }

    /// <summary>Middle of a ring in design units.</summary>
    public SKPoint this[int i] => new(_x[i], _y[i]);

    /// <summary>
    /// How far below the middle of a ring its name stands: the top of the letters keeps its distance to a loaded ring, also where small letters
    /// are drawn larger. Only a net with one row has names.
    /// </summary>
    public float NameAt => 54 + 0.9f * (_layout.Letter(12) - 12);

    /// <summary>Radius of a ring by its calm load.</summary>
    public float Radius(double calm) => Size * (float)(22.5 + 13 * Math.Sqrt(Clamp(calm, 0, 100) / 100));

    /// <summary>The largest value of the threads that share a ring.</summary>
    public double Of(double[] values, int ring)
    {
        double most = 0;
        for (int i = ring * _group, end = Math.Min(values.Length, i + _group); i < end; i++)
            most = Math.Max(most, values[i]);
        return most;
    }

    /// <summary>The part of the window in which the rings move, in design units.</summary>
    public SKRect Area
    {
        get
        {
            float low = 0, high = float.MaxValue;
            foreach (float y in _y)
            {
                low = Math.Max(low, y);
                high = Math.Min(high, y);
            }
            float reach = 60 * Size;
            return Count == 0 ? SKRect.Empty : new SKRect(0, high - reach, _layout.Width, low + reach);
        }
    }

    // a line of the net hangs through, most of all in the middle; "line" counts the rows of rings
    private float Height(float x, float line)
    {
        float half = _layout.Width / 2, d = (x - half) / half;
        return _first + (line - 0.5f) * _cell + 34 * (1 - d * d) * _hang * (Rows == 1 ? 0.62f + 0.38f * line : 1);
    }

    /// <summary>How much of the net is seen at a place: it begins below the title and lives on into the stage only in the middle.</summary>
    private double Seen(float x, float y)
    {
        double f = (y - 100) / (_foot - 100), light;
        if (f is <= 0 or >= 1)
            return 0;
        light = f < 0.24 ? f / 0.24 * 0.95 : f < 0.55 ? 0.95 - 0.25 * (f - 0.24) / 0.31 : 0.7 * (1 - (f - 0.55) / 0.45);
        double beside = Math.Max(1 - Clamp((x - 330) / 310, 0, 1), 1 - Clamp((_layout.Column - 10 - x) / 310, 0, 1));
        return light * (1 - beside * Clamp((y - 228) / 38, 0, 1));
    }

    /// <summary>0 inside a ring, 1 where the net is free. Threads that would touch a name are faint behind its letters.</summary>
    private double Free(float x, float y)
    {
        double free = 1, letter = _layout.Letter(12);
        for (int i = 0; i < Count; i++)
        {
            double dx = x - _x[i], dy = y - _y[i];
            if (Math.Abs(dx) < 60 * Size && Math.Abs(dy) < 60 * Size)
                free = Math.Min(free, Soft(25 * Size, 37 * Size, Math.Sqrt(dx * dx + dy * dy)));
            if (Rows > 1)
                continue;
            // half the width of two or three letters and half their height, with a little space around them
            double across = dx / (letter * (i < 9 ? 0.72 : 1.03)), down = (dy - NameAt + 0.365 * letter) / (letter * 0.515);
            free = Math.Min(free, 0.3 + 0.7 * Soft(1, 1.4, Math.Sqrt(across * across + down * down)));
        }
        return free;
    }

    // ---------- the still part ----------

    private byte[] _hollow;
    private int _hollowSize;

    /// <summary>A dark hollow for the number in a ring, the same for all of them.</summary>
    private void MakeHollow()
    {
        double radius = 32 * Size * _scale, soft = 14 * Size * _scale;
        _hollowSize = (int)(2 * (radius + soft)) + 2;
        _hollow = new byte[_hollowSize * _hollowSize];
        for (int i = 0; i < _hollow.Length; i++)
        {
            double dx = i % _hollowSize - _hollowSize / 2, dy = i / _hollowSize - _hollowSize / 2;
            _hollow[i] = (byte)(256 * 0.66 * Soft(radius + soft, radius - soft, Math.Sqrt(dx * dx + dy * dy)));
        }
    }

    private struct Star
    {
        public double X, Y, Radius, Light;
    }

    private byte[] _web;
    // within this distance a thread fades out behind the line of a ring, in pixels; and where that begins for every ring
    private double _soften;
    private float[] _inside;
    // how far the rings have grown or shrunk up to now, in half pixels
    private double _insideWay;
    private readonly List<Star> _stars = new();

    /// <summary>The threads of the net: each of them is two hairs around each other. Only their brightness is kept, the color comes from the rings nearby.</summary>
    private void MakeWeb()
    {
        const int Points = 34;
        int high = Bottom - Top;
        using var picture = new SKBitmap(new SKImageInfo(_width, high + 2, SKColorType.Bgra8888, SKAlphaType.Premul));
        picture.Erase(SKColors.Black);
        var light = new BraidPixels();
        light.Attach(picture);
        double[] xs = new double[Points + 1], ys = new double[Points + 1];
        // a narrow net has more threads, each of them is fainter
        double dense = Rows == 1 ? 1 : Rows == 2 ? 0.8 : 0.45;
        int line = 0;
        for (int direction = -1; direction <= 1; direction += 2)
        {
            for (float start = BraidLayout.Left - 6 * _distance; start < _layout.Width + 6 * _distance; start += _distance / 2, line++)
            {
                for (int hair = 0; hair < 2; hair++)
                {
                    for (int i = 0; i <= Points; i++)
                    {
                        float f = -0.12f + i / (float)Points * (_bottom + 0.12f), x = start + direction * (f - 0.5f) * _distance;
                        double slack = Math.Sin(f * Tau * 2), aside = 1.4 * Size * Math.Sin(f * 9 + line * 1.7 + hair * Math.PI);
                        xs[i] = (x + aside) * _scale;
                        ys[i] = (Height(x, f) + 3.2 * Size * slack * slack - direction * aside * 0.6) * _scale - Top;
                    }
                    for (int i = 0; i < Points; i++)
                    {
                        float x = (float)((xs[i] + xs[i + 1]) / 2 / _scale), y = (float)(((ys[i] + ys[i + 1]) / 2 + Top) / _scale);
                        if (x < -20 || x > _layout.Width + 20)
                            continue;
                        double seen = Seen(x, y);
                        if (seen > 0.01)
                            light.Thread(xs, ys, i, 2, SKColors.White, seen * Free(x, y) * dense * (hair == 0 ? 1 : 0.52));
                    }
                }
            }
        }
        _soften = 3 * Size * _scale;
        _inside = new float[Count];
        _web = new byte[_width * high];
        for (int row = 0; row < high; row++)
            for (int x = 0; x < _width; x++)
                _web[row * _width + x] = (byte)light.First[(long)row * light.Stride + x];

        for (int j = 0; j <= (int)(_bottom * 4); j++)
        {
            for (float start = -_distance; start < _layout.Width + _distance; start += _distance / 2)
            {
                float f = j / 4f, x = BraidLayout.Left + start + j % 2 * _distance / 4, y = Height(x, f);
                double seen = Seen(x, y) * Free(x, y) * dense;
                if (seen > 0.02)
                    _stars.Add(new Star { X = x * _scale, Y = y * _scale, Radius = 5 * _scale * (0.5 + 0.5 * Size), Light = 0.68 * seen });
            }
        }
    }

    // the light of the rings on the net, on a grid: red, green, blue
    private float _step;
    private int _gridWide, _gridHigh;
    private float[] _warm, _tint;
    // the light of every ring on the places around it: from the first place to the last one, row by row
    private (int Left, int Top, int Right, int Bottom, float[] Light)[] _fall;
    private BraidGlide _light;

    private void MakeLight()
    {
        _step = 12 * Size;
        _gridWide = (int)(_layout.Width / _step) + 2;
        _gridHigh = (int)((Bottom - Top) / _scale / _step) + 3;
        _light = new BraidGlide(_gridHigh, _gridWide * 3, 7);
        _warm = new float[_gridWide * _gridHigh];
        _tint = new float[_gridWide * _gridHigh * 3];
        // how the light of a ring fades with the distance, in quarter steps of the grid
        const int Reach = 10;
        var falloff = new float[Reach * 4 * 2];
        for (int i = 0; i < falloff.Length; i++)
            falloff[i] = (float)Hill((i * _step / 4 - 29 * Size) / (46 * Size));
        float top = (float)(Top / _scale);
        _fall = new (int, int, int, int, float[])[Count];
        for (int i = 0; i < Count; i++)
        {
            float cx = _x[i] / _step, cy = (_y[i] - top) / _step;
            int left = Math.Max(0, (int)(cx - Reach)), right = Math.Min(_gridWide - 1, (int)(cx + Reach));
            int first = Math.Max(0, (int)(cy - Reach)), last = Math.Min(_gridHigh - 1, (int)(cy + Reach));
            var light = new float[Math.Max(0, right - left + 1) * Math.Max(0, last - first + 1)];
            for (int y = first, k = 0; y <= last; y++)
            {
                for (int x = left; x <= right; x++, k++)
                {
                    float dx = x - cx, dy = y - cy;
                    int far = (int)(4 * Math.Sqrt(dx * dx + dy * dy));
                    light[k] = far < falloff.Length ? falloff[far] : 0;
                }
            }
            _fall[i] = (left, first, right, last, light);
        }
    }

    /// <summary>The rings light the net around them.</summary>
    /// <param name="open">How far the net is open, from the left (0) to the right (1).</param>
    [MethodImpl(Hot)]
    public void Aim(BraidAct a, double open)
    {
        Array.Clear(_warm, 0, _warm.Length);
        Array.Clear(_tint, 0, _tint.Length);
        double most = 0;
        for (int i = 0; i < Count; i++)
        {
            double calm = Of(a.CoreCalm, i);
            float inside = (float)((Radius(calm) - 2) * _scale);
            most = Math.Max(most, Math.Abs(inside - _inside[i]));
            _inside[i] = inside;
            float strength = (float)Math.Pow(Clamp(calm, 0, 100) / 100, 1.2);
            if (strength < 0.004f)
                continue;
            SKColor color = Mix(BraidDraw.Cpu, BraidDraw.Warm, Of(a.CoreWarm, i));
            float red = color.Red, green = color.Green, blue = color.Blue;
            (int left, int top, int right, int bottom, float[] fall) = _fall[i];
            for (int y = top, k = 0; y <= bottom; y++)
            {
                for (int x = left, at = y * _gridWide + left; x <= right; x++, at++, k++)
                {
                    float light = strength * fall[k];
                    _warm[at] += light;
                    _tint[3 * at] += light * red;
                    _tint[3 * at + 1] += light * green;
                    _tint[3 * at + 2] += light * blue;
                }
            }
        }
        _insideWay += 2 * most;
        float[] goal = _light.Goal;
        for (int at = 0; at < _warm.Length; at++)
        {
            float warm = _warm[at], share = Math.Min(1, 1.4f * warm), bright = 0.44f + 0.62f * Math.Min(1, warm);
            if (open < 1)
                bright *= (float)Soft(at % _gridWide * _step / _layout.Width * 1.2 - 0.2, at % _gridWide * _step / _layout.Width * 1.2, open * 1.2);
            float own = (1 - share) * bright, theirs = warm > 0 ? share * bright / warm : 0;
            // a channel is full at 255
            goal[3 * at] = Math.Min(255, own * Hair.Red + theirs * _tint[3 * at]);
            goal[3 * at + 1] = Math.Min(255, own * Hair.Green + theirs * _tint[3 * at + 1]);
            goal[3 * at + 2] = Math.Min(255, own * Hair.Blue + theirs * _tint[3 * at + 2]);
        }
    }

    public override void Follow(double step) => _light.Follow(step);

    public override double Way(int row)
    {
        double place = (row - Top) / _scale / _step;
        int above = Math.Min(_gridHigh - 2, (int)place);
        return Lerp(_light.Ways[above], _light.Ways[above + 1], place - above) + _insideWay;
    }

    [MethodImpl(Hot)]
    public override void Draw(int row, uint* line)
    {
        // the dark places of the rings
        for (int i = 0; i < Count; i++)
        {
            int left = (int)(_x[i] * _scale) - _hollowSize / 2, inside = row - (int)(_y[i] * _scale) + _hollowSize / 2;
            if ((uint)inside >= (uint)_hollowSize)
                continue;
            fixed (byte* hollow = &_hollow[inside * _hollowSize])
            {
                for (int x = Math.Max(0, -left), end = Math.Min(_hollowSize, _width - left); x < end; x++)
                {
                    if (hollow[x] > 0)
                        BraidPixels.Darken(line + left + x, hollow[x]);
                }
            }
        }

        // the threads in the light of the rings
        double place = (row - Top) / _scale / _step;
        int above = Math.Min(_gridHigh - 2, (int)place), wide = _gridWide * 3;
        float down = (float)(place - above), perPixel = (float)(1 / _scale / _step);
        // a busy ring is wide: the threads end at its line and do not reach into it; several rows are drawn at the same time, so each has its own threads
        byte* web = stackalloc byte[_width];
        fixed (byte* all = &_web[(row - Top) * _width])
            Buffer.MemoryCopy(all, web, _width, _width);
        for (int i = 0; i < Count; i++)
        {
            double high = row - _y[i] * _scale, radius = _inside[i], half = radius * radius - high * high;
            if (half <= 0)
                continue;
            half = Math.Sqrt(half);
            double middle = _x[i] * _scale;
            for (int x = Math.Max(0, (int)(middle - half)), end = Math.Min(_width - 1, (int)(middle + half) + 1); x <= end; x++)
            {
                if (web[x] == 0)
                    continue;
                double aside = x - middle, deep = radius - Math.Sqrt(aside * aside + high * high);
                if (deep > 0)
                    web[x] = (byte)(web[x] * Math.Max(0, 1 - deep / _soften));
            }
        }
        fixed (float* first = &_light.Now[above * wide])
        {
            for (int x = 0; x < _width; x++)
            {
                if (web[x] == 0)
                    continue;
                Light(first, x * perPixel, down, wide, out float red, out float green, out float blue);
                uint share = web[x];
                BraidPixels.Add(line + x, ((uint)red << 16 | (uint)blue) * share >> 8 & BraidPixels.RedBlue, (uint)green * share >> 8);
            }
            foreach (Star star in _stars)
            {
                double dy = row - star.Y;
                if (dy >= star.Radius || dy <= -star.Radius)
                    continue;
                Light(first, (float)star.X * perPixel, down, wide, out float red, out float green, out float blue);
                // dust is paler than the threads and much brighter
                float bright = Math.Min(1, (red + green + blue) / 200);
                var color = new SKColor((byte)Math.Min(255, 0.5f * Dust.Red * bright + red), (byte)Math.Min(255, 0.5f * Dust.Green * bright + green), (byte)Math.Min(255, 0.5f * Dust.Blue * bright + blue));
                BraidPixels.StarRow(line, _width, row, star.X, star.Y, star.Radius, color, star.Light);
            }
        }
    }

    private static void Light(float* first, float place, float down, int wide, out float red, out float green, out float blue)
    {
        int i = (int)place;
        float f = place - i, a = (1 - f) * (1 - down), b = f * (1 - down), c = (1 - f) * down, d = f * down;
        float* p = first + 3 * i, q = p + wide;
        red = p[0] * a + p[3] * b + q[0] * c + q[3] * d;
        green = p[1] * a + p[4] * b + q[1] * c + q[4] * d;
        blue = p[2] * a + p[5] * b + q[2] * c + q[5] * d;
    }

    // ---------- the moving part ----------

    private BraidKnotForm _form;
    private float[] _px, _py, _light1;
    private uint[] _redBlue, _green;
    private float[] _sin, _cos, _sin5, _cos5;
    // around every ring: angle (0 to 255, clockwise from the top) and distance in quarters of a pixel, for the soft light behind it
    private byte[] _around;
    private ushort[] _far;
    // the part of this square that lies in each of 32 directions
    private const int Directions = 32;
    private readonly SKRectI[] _direction = new SKRectI[Directions];
    private int _haloSize;
    private readonly byte[] _lit = new byte[256];
    private readonly byte[] _soft = new byte[1024];

    private void MakeRing()
    {
        int points = Rows == 1 ? 72 : Rows == 2 ? 54 : 36;
        _form = new BraidKnotForm(Rows == 4 ? 2 : 3, Rows == 2 ? 3 : 4, points);
        _px = new float[points + 1];
        _py = new float[points + 1];
        _light1 = new float[points + 1];
        _redBlue = new uint[points + 1];
        _green = new uint[points + 1];
        _sin = new float[points + 1];
        _cos = new float[points + 1];
        _sin5 = new float[points + 1];
        _cos5 = new float[points + 1];
        for (int k = 0; k <= points; k++)
        {
            double angle = k * Tau / points;
            _sin[k] = (float)Math.Sin(angle);
            _cos[k] = (float)Math.Cos(angle);
            _sin5[k] = (float)Math.Sin(5 * angle);
            _cos5[k] = (float)Math.Cos(5 * angle);
        }
        _haloSize = (int)(2 * 58 * Size * _scale) + 2;
        _around = new byte[_haloSize * _haloSize];
        _far = new ushort[_haloSize * _haloSize];
        for (int i = 0; i < _around.Length; i++)
        {
            int x = i % _haloSize, row = i / _haloSize;
            double dx = x - _haloSize / 2 + 0.001, dy = row - _haloSize / 2;
            _around[i] = (byte)(int)(Fraction(Math.Atan2(dx, -dy) / Tau) * 256);
            _far[i] = (ushort)(4 * Math.Sqrt(dx * dx + dy * dy));
            ref SKRectI part = ref _direction[_around[i] * Directions / 256];
            var pixel = new SKRectI(x, row, x + 1, row + 1);
            part = part.IsEmpty ? pixel : SKRectI.Union(part, pixel);
        }
    }

    /// <summary>All small rings of one frame.</summary>
    public void Rings(BraidPixels picture, BraidAct a, bool glow)
    {
        for (int i = 0; i < Count; i++)
        {
            double seen = a.NetOpen >= 1 ? 1 : Soft(_x[i] / _layout.Width - 0.12, _x[i] / _layout.Width + 0.02, a.NetOpen * 1.1);
            if (seen <= 0)
                continue;
            double calm = Of(a.CoreCalm, i), lit = Math.Max(0.004, Clamp(Of(a.CoreLoad, i), 0, 100) / 100), warm = Of(a.CoreWarm, i), flash = Of(a.Core, i);
            SKColor color = Mix(BraidDraw.Cpu, BraidDraw.Warm, warm), deep = Mix(BraidMaterial.Deep[BraidFacts.Cpu], BraidMaterial.DeepWarm, warm);
            float radius = Radius(calm);
            if (glow)
                Halo(picture, i, radius, lit, Mix(color, deep, 0.5), seen * (0.12 + 0.14 * lit + 0.5 * flash));
            Ring(picture, i, radius, calm, lit, color, seen * (1 + 0.8 * flash), a.Time);
            double end = lit * Tau;
            picture.Star((_x[i] + radius * Math.Sin(end)) * _scale, (_y[i] - radius * Math.Cos(end)) * _scale, (6 + 3 * lit) * (0.4 + 0.6 * Size) * _scale, color, 0.95 * seen);
        }
    }

    /// <summary>The threads of a ring: closed lines that swing around its middle radius, with a fainter hair beside each of them.</summary>
    [MethodImpl(Hot)]
    private void Ring(BraidPixels picture, int index, float radius, double calm, double lit, SKColor color, double seen, double t)
    {
        double swing = (Rows == 1 ? 3.6 : Rows == 2 ? 2.7 : 1.5) / radius, seed = index * 2.399;
        _form.Fill(index, t, calm, swing);
        SKColor unlit = BraidMaterial.Unlit;
        uint litRedBlue = (uint)(color.Red << 16 | color.Blue), darkRedBlue = (uint)(unlit.Red << 16 | unlit.Blue);
        int points = _form.Points;
        for (int k = 0; k <= points; k++)
        {
            double f = k / (double)points;
            uint on = (uint)(256 * Clamp((lit - f) * 40 + 0.5, 0, 1) * Clamp(f * 60, 0, 1));
            _redBlue[k] = (darkRedBlue * (256 - on) >> 8 & BraidPixels.RedBlue) + (litRedBlue * on >> 8 & BraidPixels.RedBlue);
            _green[k] = unlit.Green * (256 - on) + color.Green * on >> 8;
            _light1[k] = (float)(256 * 0.94 * seen * Lerp(0.40, 1.08, on / 256.0));
        }
        for (int thread = 0; thread < _form.Threads; thread++)
        {
            double[] course = _form.Radius[thread], shine = _form.Light[thread], front = _form.Front[thread];
            float place = (float)(0.47 * t + seed + thread * 2.7), stray = (float)((1.5 + 0.9 + 0.7 * Sin(0.19 * t + seed * 3 + thread * 4.1)) * Size), sin = Sin(place), cos = Cos(place);
            for (int hair = 0; hair < (Rows == 1 ? 2 : 1); hair++)
            {
                for (int k = 0; k <= points; k++)
                {
                    float r = radius * (float)course[k] + (hair == 0 ? 0 : stray * (_sin5[k] * cos + _cos5[k] * sin));
                    _px[k] = (float)((_x[index] + r * _sin[k]) * _scale);
                    _py[k] = (float)((_y[index] - r * _cos[k]) * _scale);
                }
                float left = 0;
                for (int k = 0; k < points; k++)
                {
                    float dx = _px[k + 1] - _px[k], dy = _py[k + 1] - _py[k], length = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (length < 1e-4f)
                        continue;
                    dx /= length;
                    dy /= length;
                    float share = hair == 0 ? 1 : 0.42f, light = _light1[k] * (float)(shine[k] * (0.62 + 0.38 * front[k])) * share;
                    float grow = (_light1[k + 1] * (float)(shine[k + 1] * (0.62 + 0.38 * front[k + 1])) * share - light) / length, at = left;
                    for (; at < length; at++)
                        picture.Drop(_px[k] + dx * at, _py[k] + dy * at, _redBlue[k], _green[k], light + grow * at);
                    left = at - length;
                }
            }
        }
    }

    /// <summary>Soft light behind the lit part of a ring.</summary>
    [MethodImpl(Hot)]
    private void Halo(BraidPixels picture, int index, float radius, double lit, SKColor color, double strength)
    {
        double wide = (8.5 + 6 * lit) * Size * _scale * 4, middle = radius * _scale * 4, over = 0.06;
        for (int i = 0; i < 256; i++)
        {
            // the light reaches a little over both ends of the lit part
            double angle = i / 256.0, before = angle > 0.5 + lit / 2 ? 1 - angle : 0, behind = before > 0 ? 0 : Math.Max(0, angle - lit);
            _lit[i] = (byte)(255 * (lit > 0.97 ? 1 : Hill((before + behind) / over)));
        }
        int reach = Math.Min(_soft.Length - 1, (int)(middle + 2.2 * wide));
        for (int i = 0; i <= reach; i++)
            _soft[i] = (byte)(255 * Hill((i - middle) / wide));
        uint amount = (uint)(256 * Clamp(strength, 0, 1)), redBlue = (uint)(color.Red << 16 | color.Blue), green = color.Green;
        int left = (int)(_x[index] * _scale) - _haloSize / 2, top = (int)(_y[index] * _scale) - _haloSize / 2;
        int* lights = stackalloc int[_haloSize];
        fixed (byte* around = _around, soft = _soft, bright = _lit)
        fixed (ushort* far = _far)
        {
            // a ring with little load is dark almost everywhere: only the part with light in it
            SKRectI part = default;
            for (int i = 0; i < Directions; i++)
            {
                if (*(ulong*)(bright + 256 / Directions * i) != 0)
                    part = part.IsEmpty ? _direction[i] : SKRectI.Union(part, _direction[i]);
            }
            int from = Math.Max(part.Left, -left), count = Math.Min(part.Right, picture.Width - left) - from;
            for (int row = Math.Max(part.Top, picture.Top - top), end = Math.Min(part.Bottom, picture.Bottom - top); row < end; row++)
            {
                byte* angle = around + row * _haloSize + from;
                ushort* distance = far + row * _haloSize + from;
                for (int i = 0; i < count; i++)
                {
                    int light = distance[i] > reach ? 0 : (int)((uint)(bright[angle[i]] * soft[distance[i]]) * amount >> 16);
                    lights[i] = light > 1 ? light : 0;
                }
                BraidPixels.AddRow(picture.First + (long)(top + row) * picture.Stride + left + from, lights, count, redBlue, green);
            }
        }
    }
}
