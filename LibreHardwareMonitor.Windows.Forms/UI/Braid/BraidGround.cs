// K26K Hardware Monitor - the still light behind everything in the Braid dashboard.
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
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using SkiaSharp;
using static LibreHardwareMonitor.Windows.Forms.UI.Braid.BraidMath;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// A layer of still light. It knows the light it shows and the light it should show, and goes there in small steps, so the
/// background answers to the values without a visible jump.
/// </summary>
internal abstract unsafe class BraidLayer
{
    /// <summary>The rows it covers; the last one does not belong to it.</summary>
    public int Top { get; protected set; }
    public int Bottom { get; protected set; }

    /// <summary>Goes on towards the light that was asked for.</summary>
    /// <param name="step">The longest step, of 255.</param>
    public abstract void Follow(double step);

    /// <summary>How far the light of a row has gone up to now, in steps that can just be seen. It only grows.</summary>
    public abstract double Way(int row);

    /// <summary>Adds its light to one row of the picture. Several rows are drawn at the same time.</summary>
    public abstract void Draw(int row, uint* line);
}

/// <summary>Values of light on their way to a goal, in lines of the same length.</summary>
internal sealed unsafe class BraidGlide
{
    private readonly int _length;
    private readonly double _visible;

    /// <param name="length">Values in a line.</param>
    /// <param name="visible">A change that can just be seen.</param>
    public BraidGlide(int lines, int length, double visible)
    {
        _length = length;
        _visible = visible;
        Goal = new float[lines * length];
        Now = new float[lines * length];
        Ways = new double[lines];
    }

    public float[] Goal { get; }
    public float[] Now { get; }

    /// <summary>How far the values of every line have gone, see <see cref="BraidLayer.Way"/>.</summary>
    public double[] Ways { get; }

    /// <summary>One step towards the goal.</summary>
    [MethodImpl(Hot)]
    public void Follow(double step)
    {
        int count = Vector<float>.Count;
        Vector<float> longest = new Vector<float>((float)step);
        fixed (float* goal = Goal, now = Now)
        {
            for (int line = 0; line < Ways.Length; line++)
            {
                float most = 0;
                int i = line * _length, end = i + _length;
                Vector<float> far = Vector<float>.Zero;
                for (; i <= end - count; i += count)
                {
                    Vector<float> old = *(Vector<float>*)(now + i), way = Vector.Max(-longest, Vector.Min(longest, *(Vector<float>*)(goal + i) - old));
                    *(Vector<float>*)(now + i) = old + way;
                    far = Vector.Max(far, Vector.Abs(way));
                }
                for (int k = 0; k < count; k++)
                    most = Math.Max(most, far[k]);
                for (; i < end; i++)
                {
                    float way = Math.Max(-(float)step, Math.Min((float)step, goal[i] - now[i]));
                    now[i] += way;
                    most = Math.Max(most, Math.Abs(way));
                }
                Ways[line] += most / _visible;
            }
        }
    }
}

/// <summary>
/// The still picture behind everything that moves. It is painted in eight passes, one per frame, each of them takes every eighth row,
/// so no frame has to wait for it. The light moves on a little in every frame: neighboring rows are never farther apart than a few
/// of these small steps. A row whose light has not changed visibly since it was painted is left as it is.
/// </summary>
internal sealed unsafe class BraidGround
{
    private const int Passes = 8;
    private static readonly int[] Order = { 0, 4, 2, 6, 1, 5, 3, 7 };

    private readonly BraidLayer[] _layers;
    private readonly BraidPixels _picture = new();
    private readonly Action<int> _shown;
    // how far the light of every row had gone when it was painted
    private readonly double[] _painted;
    private int _pass;

    /// <param name="picture">Takes the light.</param>
    /// <param name="layers">From the back to the front; the first one covers everything.</param>
    /// <param name="shown">Called for every painted row, from several threads.</param>
    public BraidGround(SKBitmap picture, Action<int> shown, params BraidLayer[] layers)
    {
        _picture.Attach(picture);
        _layers = layers;
        _shown = shown;
        _painted = new double[picture.Height];
        for (int row = 0; row < _painted.Length; row++)
            _painted[row] = double.NegativeInfinity;
    }

    /// <summary>A new round of passes begins: the time for a new goal.</summary>
    public bool Begins => _pass == 0;

    /// <summary>Moves the light on and paints the next pass.</summary>
    /// <param name="step">The longest way of the light in this frame, of 255.</param>
    public void Next(double step)
    {
        Follow(step);
        Paint(Order[_pass]);
        _pass = (_pass + 1) % Passes;
    }

    /// <summary>Moves the light on and paints all rows at once.</summary>
    public void Finish(double step)
    {
        Follow(step);
        Parallel.For(0, Passes, Paint);
        _pass = 0;
    }

    private void Follow(double step)
    {
        foreach (BraidLayer layer in _layers)
            layer.Follow(step);
    }

    [MethodImpl(Hot)]
    private void Paint(int first)
    {
        for (int row = first; row < _picture.Height; row += Passes)
        {
            double way = 0;
            foreach (BraidLayer layer in _layers)
            {
                if (row >= layer.Top && row < layer.Bottom)
                    way += layer.Way(row);
            }
            if (way - _painted[row] < 1)
                continue;
            _painted[row] = way;
            uint* line = _picture.First + (long)row * _picture.Stride;
            foreach (BraidLayer layer in _layers)
            {
                if (row >= layer.Top && row < layer.Bottom)
                    layer.Draw(row, line);
            }
            _shown(row);
        }
    }
}

/// <summary>
/// The water: a dark ground with a net of light. Strands, ring and plait are lamps over the water, texts get places of rest.
/// </summary>
internal sealed unsafe class BraidSea : BraidLayer
{
    // distance of the lamp values in design units, and of the places in a row between which the light changes evenly
    private const int Cell = 20, Block = 16;
    // three sums in one number: 8 bits, 12 bits after the point and one bit to spare for each color
    internal const int Field = 21;
    internal const ulong Ones = 1UL | 1UL << Field | 1UL << 2 * Field;
    // a full color with 12 bits after the point
    private const int Full = (1 << 20) - 1;

    private readonly int _width, _height, _columns, _rows, _blocks;
    private readonly double _scale;
    // the net per pixel: its share of the light of the lamps, 256 = all
    private readonly ushort[] _net;
    private readonly float[] _edge;
    // where the blocks of a row begin: place in the lamp values, how far it lies between them, and how dark the edge is
    private readonly int[] _cell;
    private readonly float[] _between, _dark;
    private readonly BraidGlide _light;
    private readonly List<Fall> _falls = new();
    private int _lamps;
    // how much of the picture is there, 0 = black, and how far that has gone, see Way
    private float _seen = 1;
    private double _seenWay;

    public BraidSea(BraidLayout layout)
    {
        _width = layout.PixelWidth;
        _height = layout.PixelHeight;
        _scale = layout.Scale;
        _columns = (int)(layout.Width / Cell) + 2;
        _rows = (int)(layout.Height / Cell) + 2;
        _blocks = (_width + Block - 1) / Block;
        _light = new BraidGlide(_rows, _columns * 3, 2.5);
        _net = new ushort[_width * _height];
        _edge = new float[_width];
        Bottom = _height;
        Spread(BraidMaterial.Water);
        _cell = new int[_blocks + 1];
        _between = new float[_blocks + 1];
        _dark = new float[_blocks + 1];
        float perBlock = (float)(Block / _scale / Cell);
        for (int block = 0; block <= _blocks; block++)
        {
            float at = block * perBlock;
            int cell = Math.Min(_columns - 2, (int)at);
            _cell[block] = 3 * cell;
            _between[block] = at - cell;
            _dark[block] = _edge[Math.Min(_width - 1, block * Block)];
        }
    }

    /// <summary>The net in the size of the window, darker towards the edges.</summary>
    private void Spread(float[] water)
    {
        const int Wide = BraidWaves.Width, High = BraidWaves.Height;
        int[] at = new int[4 * _width];
        float[] weight = new float[4 * _width];
        for (int x = 0; x < _width; x++)
        {
            BraidWaves.Neighbors((x + 0.5) * Wide / _width - 0.5, Wide, at, weight, 4 * x);
            double c = x / (_width * 0.5) - 1;
            _edge[x] = (float)(0.55 * c * c);
        }
        Parallel.For(0, _height, () => new float[Wide], (y, _, line) =>
        {
            int[] rows = new int[4];
            float[] share = new float[4];
            BraidWaves.Neighbors((y + 0.5) * High / _height - 0.5, High, rows, share, 0);
            for (int x = 0; x < Wide; x++)
                line[x] = water[rows[0] * Wide + x] * share[0] + water[rows[1] * Wide + x] * share[1] + water[rows[2] * Wide + x] * share[2] + water[rows[3] * Wide + x] * share[3];
            float border = EdgeOf(y);
            for (int x = 0, q = 0; x < _width; x++, q += 4)
            {
                float v = line[at[q]] * weight[q] + line[at[q + 1]] * weight[q + 1] + line[at[q + 2]] * weight[q + 2] + line[at[q + 3]] * weight[q + 3];
                _net[y * _width + x] = (ushort)Clamp(256 * v * Math.Max(0.1f, 1 - border - _edge[x]) + 0.5, 0, 255);
            }
            return line;
        }, _ => { });
    }

    private float EdgeOf(int row) => (float)(0.55 * Math.Pow(Math.Abs(row / (double)_height - 0.5) * 2, 3));

    /// <summary>The light without any lamp.</summary>
    /// <param name="seen">How much of the picture is there, 0 = black.</param>
    public void Dark(double red, double green, double blue, double seen)
    {
        _seenWay += Math.Abs(seen - _seen) / 0.004;
        _seen = (float)seen;
        _lamps = 0;
        float[] goal = _light.Goal;
        for (int i = 0; i < goal.Length; i += 3)
        {
            goal[i] = (float)blue;
            goal[i + 1] = (float)green;
            goal[i + 2] = (float)red;
        }
    }

    /// <summary>
    /// How the light of one lamp spreads over the places around it: a soft hill along the row times one along the column. It is
    /// worked out again only when the lamp has moved.
    /// </summary>
    private sealed class Fall
    {
        private double _x = double.NaN, _y, _radiusX, _radiusY;

        public int Left { get; private set; }
        public int Right { get; private set; }
        public int Top { get; private set; }
        public int Bottom { get; private set; }
        /// <summary>Share of the light per column and per row, beginning with the first one.</summary>
        public double[] Across { get; private set; } = Array.Empty<double>();
        public double[] Down { get; private set; } = Array.Empty<double>();

        public void Place(double x, double y, double radiusX, double radiusY, int columns, int rows)
        {
            if (x == _x && y == _y && radiusX == _radiusX && radiusY == _radiusY)
                return;
            (_x, _y, _radiusX, _radiusY) = (x, y, radiusX, radiusY);
            Left = Math.Max(0, (int)((x - 2.4 * radiusX) / Cell));
            Right = Math.Min(columns - 1, (int)((x + 2.4 * radiusX) / Cell) + 1);
            Top = Math.Max(0, (int)((y - 2.4 * radiusY) / Cell));
            Bottom = Math.Min(rows - 1, (int)((y + 2.4 * radiusY) / Cell) + 1);
            if (Across.Length < columns)
            {
                Across = new double[columns];
                Down = new double[rows];
            }
            for (int i = Left; i <= Right; i++)
                Across[i - Left] = Hill((i * Cell - x) / radiusX);
            for (int j = Top; j <= Bottom; j++)
                Down[j - Top] = Hill((j * Cell - y) / radiusY);
        }
    }

    /// <summary>A lamp over the water. A negative strength takes light away and gives a place of rest.</summary>
    [MethodImpl(Hot)]
    public void Lamp(double x, double y, double radiusX, double radiusY, SKColor color, double strength)
    {
        if (_lamps == _falls.Count)
            _falls.Add(new Fall());
        Fall fall = _falls[_lamps++];
        fall.Place(x, y, radiusX, radiusY, _columns, _rows);
        int count = fall.Right - fall.Left + 1;
        fixed (double* across = fall.Across)
        fixed (float* goal = _light.Goal)
        {
            for (int j = fall.Top; j <= fall.Bottom; j++)
            {
                double light = strength * fall.Down[j - fall.Top], blue = light * color.Blue, green = light * color.Green, red = light * color.Red;
                float* at = goal + (j * _columns + fall.Left) * 3;
                for (int i = 0; i < count; i++, at += 3)
                {
                    double share = across[i];
                    at[0] += (float)(share * blue);
                    at[1] += (float)(share * green);
                    at[2] += (float)(share * red);
                }
            }
        }
    }

    public override void Follow(double step) => _light.Follow(step);

    public override double Way(int row)
    {
        int above = Above(row, out float part);
        return Lerp(_light.Ways[above], _light.Ways[above + 1], part) + _seenWay;
    }

    /// <summary>The line of lamp values above a row, and how far the row lies on the way to the next one.</summary>
    private int Above(int row, out float part)
    {
        double place = row / _scale / Cell;
        int above = Math.Min(_rows - 2, (int)place);
        part = (float)(place - above);
        return above;
    }

    // what a block needs to know: ground and lamp light, each of them in blue, green and red
    private const int Kinds = 6;

    [MethodImpl(Hot)]
    public override void Draw(int row, uint* line)
    {
        double down = row / (double)_height;
        int above = Above(row, out float part), wide = _columns * 3;
        float border = EdgeOf(row), seen = _seen;
        // the lamp values of this row
        float* light = stackalloc float[wide + 1];
        fixed (float* upper = &_light.Now[above * wide])
        {
            for (int i = 0; i < wide; i++)
                light[i] = Math.Max(8, upper[i] * (1 - part) + upper[i + wide] * part) * seen;
        }
        Vector4 color = new Vector4((float)Lerp(38, 18, down) * seen, (float)Lerp(12, 6, down) * seen, (float)Lerp(22, 10, down) * seen, 0) * 4096, most = new Vector4(600);

        // the values where the blocks begin, and how they change from pixel to pixel: whole numbers with 12 bits after the point
        int count = Kinds * _blocks, room = count + 2 * Kinds + Vector<float>.Count;
        float* starts = stackalloc float[room], steps = stackalloc float[room];
        for (int block = 0; block <= _blocks; block++)
        {
            float edge = 1 - border - _dark[block];
            float* p = light + _cell[block], start = starts + Kinds * block;
            Vector4 left = *(Vector4*)p, right = *(Vector4*)(p + 3);
            // brighter places get more light than a pixel can show: the net gives only a part of it back
            *(Vector4*)start = color * (edge < 0.1f ? 0.1f : edge);
            *(Vector4*)(start + 3) = Vector4.Min(left + (right - left) * _between[block], most) * 16;
        }
        for (int i = 0; i < count + Kinds; i += Vector<float>.Count)
            *(Vector<float>*)(starts + i) = Whole(*(Vector<float>*)(starts + i));
        for (int i = 0; i < count; i += Vector<float>.Count)
            *(Vector<float>*)(steps + i) = Whole((*(Vector<float>*)(starts + i + Kinds) - *(Vector<float>*)(starts + i)) * new Vector<float>(1f / Block));

        fixed (ushort* net = &_net[row * _width])
        fixed (float* grain = &Grain12[(row & 127) << 7])
        {
            for (int block = 0, x = 0; block < _blocks; block++, x += Block)
            {
                float* start = starts + Kinds * block, step = steps + Kinds * block;
                if (Fast && x + Block <= _width)
                    PaintBlock(line + x, net + x, grain + (x & 127), start, step);
                else
                    PaintPlain(line + x, net + x, grain + (x & 127), start, step, Math.Min(Block, _width - x));
            }
        }
    }

    private static Vector<float> Whole(Vector<float> v) => Vector.ConvertToSingle(Vector.ConvertToInt32(v));

    // several pixels at once, if the processor has vectors that fit into a block; both ways give the same pixels
    private static readonly bool Fast = Vector.IsHardwareAccelerated && Vector<ushort>.Count <= Block;

    /// <summary>Some pixels of a row, one by one: ground + lamp * net + grain.</summary>
    [MethodImpl(Hot)]
    private static void PaintPlain(uint* line, ushort* net, float* grain, float* start, float* step, int count)
    {
        for (int x = 0; x < count; x++)
        {
            uint pixel = 0xFF000000;
            for (int color = 0; color < 3; color++)
            {
                float sum = start[color] + x * step[color] + grain[x] + (start[color + 3] + x * step[color + 3]) * net[x];
                pixel |= (uint)Math.Min(sum, Full) >> 12 << 8 * color;
            }
            line[x] = pixel;
        }
    }

    // the numbers of the pixels in a block
    private static readonly Vector<float>[] Places = CountUp();

    private static Vector<float>[] CountUp()
    {
        int count = Vector<float>.Count;
        var numbers = new float[Math.Max(Block, count)];
        for (int i = 0; i < numbers.Length; i++)
            numbers[i] = i;
        var places = new Vector<float>[numbers.Length / count];
        for (int i = 0; i < places.Length; i++)
            places[i] = new Vector<float>(numbers, i * count);
        return places;
    }

    /// <summary>The same for a whole block. All numbers are whole and below 2^24, so a float holds them exactly.</summary>
    [MethodImpl(Hot)]
    private static void PaintBlock(uint* line, ushort* net, float* grain, float* start, float* step)
    {
        int count = Vector<float>.Count;
        Vector<float>[] places = Places;
        for (int i = 0; i < places.Length; i += 2)
        {
            int x = i * count;
            Vector.Widen(*(Vector<ushort>*)(net + x), out Vector<uint> first, out Vector<uint> second);
            *(Vector<int>*)(line + x) = Pixels(places[i], first, *(Vector<float>*)(grain + x), start, step);
            *(Vector<int>*)(line + x + count) = Pixels(places[i + 1], second, *(Vector<float>*)(grain + x + count), start, step);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<int> Pixels(Vector<float> place, Vector<uint> net, Vector<float> grain, float* start, float* step)
    {
        // every color comes to its place in the pixel by its factor, and the bits after the point are cut off
        Vector<float> share = Vector.ConvertToSingle(Vector.AsVectorInt32(net));
        Vector<int> blue = Vector.ConvertToInt32(Sum(0, place, share, grain, start, step) * new Vector<float>(1 / 4096f));
        Vector<int> green = Vector.ConvertToInt32(Sum(1, place, share, grain, start, step) * new Vector<float>(1 / 16f)) & new Vector<int>(0xFF00);
        Vector<int> red = Vector.ConvertToInt32(Sum(2, place, share, grain, start, step) * new Vector<float>(16)) & new Vector<int>(0xFF0000);
        return blue | green | red | new Vector<int>(unchecked((int)0xFF000000));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<float> Sum(int color, Vector<float> place, Vector<float> share, Vector<float> grain, float* start, float* step)
    {
        Vector<float> ground = new Vector<float>(start[color]) + place * new Vector<float>(step[color]) + grain;
        Vector<float> lamp = new Vector<float>(start[color + 3]) + place * new Vector<float>(step[color + 3]);
        return Vector.Min(ground + lamp * share, new Vector<float>(Full));
    }

    /// <summary>Three numbers in one; steps may be negative, the sums must not.</summary>
    internal static ulong Pack(int blue, int green, int red) => (ulong)(blue + ((long)green << Field) + ((long)red << 2 * Field));

    /// <summary>The color of three sums with 12 bits after the point.</summary>
    internal static uint Pixel(ulong sum) => 0xFF000000 | (uint)(sum >> 12) & 0xFF | (uint)(sum >> 25) & 0xFF00 | (uint)(sum >> 38) & 0xFF0000;
}

/// <summary>The soft light around the ring, in the colors of its lit sections, and the quiet dark place for the number in its middle.</summary>
internal sealed unsafe class BraidAura : BraidLayer
{
    private const int Degrees = 360, Fine = 1024;
    private const double Outer = 262, Inner = 60, Middle = 116, Soft0 = 36;
    // the light is soft: two by two pixels share it, only the grain is their own
    private readonly int _left, _size, _width;
    private readonly ushort[] _angle;
    private readonly byte[] _strength, _shade;
    private readonly BraidGlide _light = new(1, (Degrees + 1) * 3, 4);
    private readonly ulong[] _colors = new ulong[Fine];
    // how far the light had gone when the colors were made
    private double _way = double.NegativeInfinity;
    // by angle: the section of the ring, its color, and how much it is lit
    private readonly byte[] _section = new byte[Degrees];
    private readonly float[] _blue = new float[Degrees], _green = new float[Degrees], _red = new float[Degrees];
    private readonly double[] _lit = new double[Degrees];

    public BraidAura(BraidLayout layout)
    {
        double scale = layout.Scale, x = layout.RingX * scale, y = layout.RingY * scale, reach = Outer * scale;
        _width = layout.PixelWidth;
        _left = (int)Math.Floor(x - reach);
        Top = (int)Math.Floor(y - reach);
        _size = (int)Math.Ceiling(reach) + 1;
        Bottom = Top + 2 * _size;
        _angle = new ushort[_size * _size];
        _strength = new byte[_size * _size];
        _shade = new byte[_size * _size];
        for (int i = 0; i < Degrees; i++)
            _section[i] = (byte)BraidSway.RingSection(i * Tau / Degrees, out _, out _);
        for (int row = 0; row < _size; row++)
        {
            for (int column = 0; column < _size; column++)
            {
                double dx = _left + 2 * column + 1 - x, dy = Top + 2 * row + 1 - y, distance = Math.Sqrt(dx * dx + dy * dy) / scale;
                double from = distance - BraidSway.Radius;
                int at = row * _size + column;
                _angle[at] = (ushort)((int)(Fraction(Math.Atan2(dx, -dy) / Tau) * Fine) & (Fine - 1));
                if (distance is < Outer and > Inner)
                    _strength[at] = (byte)(255 * (0.60 * Hill(from / 24) + 0.40 * Hill(from / (from < 0 ? 50 : 46))) * Soft(Outer, Outer - 14, distance) * Soft(Inner, Inner + 14, distance));
                _shade[at] = (byte)(256 * 0.55 * Soft(Middle + Soft0, Middle - Soft0, distance));
            }
        }
    }

    /// <summary>Light by angle: how much the ring is lit there, in the color of the section.</summary>
    [MethodImpl(Hot)]
    public void Aim(BraidAct a, SKColor heat, SKColor heatDeep, double strength)
    {
        SKColor[] colors =
        {
            Mix(heat, heatDeep, 0.4), Mix(BraidDraw.Fans, BraidMaterial.Deep[BraidFacts.Fans], 0.4),
            Mix(BraidDraw.Memory, BraidMaterial.Deep[BraidFacts.Memory], 0.4), Mix(BraidDraw.Cpu, BraidMaterial.Deep[BraidFacts.Cpu], 0.4)
        };
        for (int i = 0; i < Degrees; i++)
        {
            double angle = i * Tau / Degrees;
            SKColor color = colors[_section[i]];
            _blue[i] = color.Blue;
            _green[i] = color.Green;
            _red[i] = color.Red;
            _lit[i] = strength * Lerp(0.10, 1, BraidSway.RingLit(angle, a.Part)) * BraidSway.RingSeen(angle, a.Ring);
        }
        float[] goal = _light.Goal;
        Array.Clear(goal, 0, goal.Length);
        for (int j = -14; j <= 14; j++)
        {
            double share = Math.Exp(-j * j / 60.0) / 13.7;
            for (int i = 0, at = (j + Degrees) % Degrees; i < goal.Length; i += 3)
            {
                float l = (float)(share * _lit[at]);
                goal[i] += l * _blue[at];
                goal[i + 1] += l * _green[at];
                goal[i + 2] += l * _red[at];
                if (++at == Degrees)
                    at = 0;
            }
        }
    }

    public override double Way(int row) => _way;

    public override void Follow(double step)
    {
        _light.Follow(step);
        if (_light.Ways[0] - _way < 1)
            return;
        _way = _light.Ways[0];
        // a third of the light at most, with 14 bits after the point together with the strength
        float[] now = _light.Now;
        for (int i = 0; i < Fine; i++)
        {
            double place = i * (double)Degrees / Fine;
            int at = (int)place;
            float f = (float)(place - at);
            _colors[i] = BraidSea.Pack(Part(at * 3), Part(at * 3 + 1), Part(at * 3 + 2));
            int Part(int k) => (int)((now[k] * (1 - f) + now[k + 3] * f) * 0.333f * 16);
        }
    }

    [MethodImpl(Hot)]
    public override void Draw(int row, uint* line)
    {
        int from = (row - Top >> 1) * _size, first = Math.Max(0, -_left + 1 >> 1), last = Math.Min(_size, (_width - _left) / 2);
        fixed (ushort* angle = &_angle[from])
        fixed (byte* strength = &_strength[from], shade = &_shade[from])
        fixed (ulong* colors = _colors)
        fixed (ushort* grain = &GrainBits[(row & 127) << 7])
        {
            for (int i = first; i < last; i++)
            {
                int x = _left + 2 * i;
                if (strength[i] > 1)
                {
                    ulong light = colors[angle[i]] * strength[i];
                    for (int k = x; k < x + 2; k++)
                    {
                        uint add = BraidSea.Pixel(light + (ulong)(grain[k & 127] >> 4) * BraidSea.Ones);
                        BraidPixels.Add(line + k, add & BraidPixels.RedBlue, add >> 8 & 0xFF);
                    }
                }
                if (shade[i] > 0)
                {
                    BraidPixels.Darken(line + x, shade[i]);
                    BraidPixels.Darken(line + x + 1, shade[i]);
                }
            }
        }
    }
}

/// <summary>Soft round lights that stay at their place: where strands begin, meet and leave, and behind a number.</summary>
internal sealed unsafe class BraidSpots : BraidLayer
{
    private struct Spot
    {
        public double X, Y, Radius, Goal, Now, Drawn;
        public SKColor Color, DrawnColor;
    }

    private readonly double _scale;
    private readonly int _width;
    private readonly Spot[] _spots;
    private int _way;

    public BraidSpots(BraidLayout layout, int count)
    {
        _scale = layout.Scale;
        _width = layout.PixelWidth;
        _spots = new Spot[count];
        Top = layout.PixelHeight;
    }

    public void Set(int index, double x, double y, double radius, SKColor color, double strength)
    {
        ref Spot s = ref _spots[index];
        s.X = x * _scale;
        s.Y = y * _scale;
        s.Radius = radius * _scale;
        s.Color = color;
        s.Goal = strength;
        Top = Math.Min(Top, (int)(s.Y - s.Radius));
        Bottom = Math.Max(Bottom, (int)(s.Y + s.Radius) + 2);
    }

    public override double Way(int row) => _way;

    public override void Follow(double step)
    {
        bool changed = false;
        for (int i = 0; i < _spots.Length; i++)
        {
            ref Spot s = ref _spots[i];
            s.Now += Clamp(s.Goal - s.Now, -step / 255, step / 255);
            changed |= Math.Abs(s.Now - s.Drawn) > 0.012 || s.Color != s.DrawnColor && s.Now > 0.01;
        }
        if (!changed)
            return;
        for (int i = 0; i < _spots.Length; i++)
        {
            _spots[i].Drawn = _spots[i].Now;
            _spots[i].DrawnColor = _spots[i].Color;
        }
        _way++;
    }

    [MethodImpl(Hot)]
    public override void Draw(int row, uint* line)
    {
        for (int i = 0; i < _spots.Length; i++)
        {
            ref Spot s = ref _spots[i];
            BraidPixels.GlowRow(line, _width, row, s.X, s.Y, s.Radius, s.DrawnColor, s.Drawn);
        }
    }
}
