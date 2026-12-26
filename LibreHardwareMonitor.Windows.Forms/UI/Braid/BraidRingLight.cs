// K26K Hardware Monitor - the ring of light in the middle of the Braid dashboard.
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
/// The ring: a closed braid of three strands that are bundles of light like all others. The hairs are collected in a band of angle and
/// radius, as if the ring was laid out straight, then the band is bent into the circle and turned into color. Over and under are told
/// by brightness only. How the ring sways is decided by <see cref="BraidRingForm"/>.
/// </summary>
internal sealed unsafe class BraidRingLight
{
    // half the thickness of a strand, and the range of radius the hairs can reach
    private const double Cord = 8.5, Inner = 122, Outer = 222;
    private const int Turns = 3;

    private readonly double _scale, _x, _y;
    // columns of the band around the ring, rows from the inside to the outside, and the places of a column; the band is kept column by column
    private readonly int _columns, _rows, _high;
    private readonly uint[] _band;
    // the pairs of columns of all three turns, and how many there are
    private readonly BraidPairs[] _pairs;
    private readonly int _count;
    private readonly double[] _radius, _width, _light, _loose;
    private readonly BraidRingForm _form;

    // for every pixel of the picture its place in the band: row and column, and how far it lies between them
    private readonly int _left, _top;
    private readonly int[] _place, _start;
    private readonly uint[] _between;

    // section of every column, the neighbor section and how much of it shines over
    private readonly byte[] _section, _neighbor, _over;
    private readonly BraidTone[] _tones = new BraidTone[4];
    private SKColor _heat;
    private readonly ulong[] _film = new ulong[4 * BraidTone.Steps];

    public BraidRingLight(double scale, double x, double y)
    {
        _scale = scale;
        _x = x * scale;
        _y = y * scale;
        _columns = (int)(Tau * 178 * scale) / 8 * 8;
        _rows = (int)((Outer - Inner) * scale) + 2;
        _high = _rows + 1;
        _band = new uint[(_columns + 2) * _high];
        _count = _columns / 2 * Turns;
        _pairs = new BraidPairs[(_count + BraidPairs.Count - 1) / BraidPairs.Count];
        for (int i = 0; i < _count; i++)
            _pairs[i / BraidPairs.Count].Band[i % BraidPairs.Count] = i % (_columns / 2) * 2 * _high * sizeof(uint);
        _form = new BraidRingForm(_columns / 8);
        int points = Turns * _form.Points + 1;
        _radius = new double[points];
        _width = new double[points];
        _light = new double[points];
        _loose = new double[points];

        double outer = (Outer - 2) * scale, inner = (Inner + 1) * scale;
        _left = (int)(_x - outer);
        _top = (int)(_y - outer);
        int size = (int)(2 * outer) + 2, count = 0;
        _start = new int[size + 1];
        for (int pass = 0; pass < 2; pass++)
        {
            if (pass == 1)
            {
                _place = new int[count];
                _between = new uint[count];
                count = 0;
            }
            for (int row = 0; row < size; row++)
            {
                _start[row] = count;
                for (int column = 0; column < size; column++)
                {
                    double dx = column + _left + 0.5 - _x, dy = row + _top + 0.5 - _y, distance = Math.Sqrt(dx * dx + dy * dy);
                    if (distance < inner || distance >= outer)
                        continue;
                    if (pass == 1)
                    {
                        double u = Fraction(Math.Atan2(dx, -dy) / Tau) * _columns, v = distance - Inner * scale;
                        int c = Math.Min(_columns - 1, (int)u), r = (int)v;
                        _place[count] = r << 16 | c;
                        _between[count] = (uint)(column << 10) | (uint)((u - c) * 16) << 5 | (uint)((v - r) * 16);
                    }
                    count++;
                }
            }
        }
        _start[size] = count;

        _section = new byte[_columns + 1];
        _neighbor = new byte[_columns + 1];
        _over = new byte[_columns + 1];
        for (int c = 0; c <= _columns; c++)
        {
            int section = BraidSway.RingSection(c * Tau / _columns, out double into, out double length);
            double near = length - into;
            const double Blend = 0.075;
            _section[c] = (byte)section;
            _neighbor[c] = (byte)(into < Blend ? (section + 3) % 4 : (section + 1) % 4);
            _over[c] = (byte)(127 * Soft(Blend, 0, Math.Min(into, near)));
        }
    }

    /// <summary>The colors of the four sections: heat changes its color with the temperature.</summary>
    public void SetHeat(SKColor heat, SKColor deep)
    {
        if (_tones[0] != null && heat == _heat)
            return;
        _heat = heat;
        _tones[0] = new BraidTone(deep, heat, 2.1, 0.72);
        _tones[1] ??= new BraidTone(BraidMaterial.Deep[BraidFacts.Fans], BraidDraw.Fans, 2.1, 0.72);
        _tones[2] ??= new BraidTone(BraidMaterial.Deep[BraidFacts.Memory], BraidDraw.Memory, 2.1, 0.72);
        _tones[3] ??= new BraidTone(BraidMaterial.Deep[BraidFacts.Cpu], BraidDraw.Cpu, 2.1, 0.72);
        for (int i = 0; i < _film.Length; i++)
        {
            _film[i] = _tones[i / BraidTone.Steps].Colors[i % BraidTone.Steps];
        }
    }

    /// <summary>Draws the ring.</summary>
    /// <param name="enter">Light where the strands arrive.</param>
    /// <param name="leave">Light where the plait begins.</param>
    [MethodImpl(Hot)]
    public void Draw(BraidPixels picture, BraidAct a, double enter, double leave)
    {
        if (_left < picture.Left || _top < picture.Top || _left + _start.Length > picture.Right || _top + _start.Length > picture.Bottom)
            return;
        _form.Fill(a);
        int points = _form.Points, last = Turns * points;
        double t = a.Time;
        for (int i = 0; i <= last; i++)
        {
            int at = i % last, k = i % points;
            double turn = k / (double)points, along = i * Tau / last, lit = _form.Lit[k], under = 0.26 + 0.74 * Soft(-0.95, 0.35, _form.Depth[at]);
            double arrive = Around(turn - 0.75) / (0.020 + 0.018 * lit), go = Around(turn - 0.25) / (0.018 + 0.016 * lit), near = 0.35 + 0.65 * under;
            double answer = a.Quarter[_form.Section[k]] * (0.22 + 0.45 * lit) + 0.9 * a.RingFlash * (0.5 + 1.1 * lit) + _form.Pulse[at] * (0.85 + 0.55 * lit);
            _radius[i] = (_form.Radius[at] - Inner) * _scale;
            _width[i] = Cord * _form.Width[at] * (1 - 0.2 * a.Tight) * (0.9 + 0.1 * lit);
            _loose[i] = 1 + 0.4 * Math.Sin(6 * along - 0.27 * t);
            _light[i] = ((Lerp(0.36, 1, lit) * _form.Light[at] + answer) * under + (enter * Hill(arrive) + leave * Hill(go)) * near) * _form.Seen[k];
        }

        double scroll = a.RingScroll;
        for (int i = 0; i < _count; i++)
        {
            double place = (i + 0.5) / _count * last;
            int k = (int)place, n = i % BraidPairs.Count;
            double f = place - k, radius = Lerp(_radius[k], _radius[k + 1], f), slope = (_radius[k + 1] - _radius[k]) * last / _count * 0.25;
            double width = Lerp(_width[k], _width[k + 1], f) * Math.Sqrt(1 + slope * slope * 4) * _scale * BraidHairs.Range;
            ref BraidPairs pairs = ref _pairs[i / BraidPairs.Count];
            pairs.Rest0[n] = (int)((radius - slope) * 65536) << BraidLay.Point - 16;
            pairs.Rest1[n] = (int)((radius + slope) * 65536) << BraidLay.Point - 16;
            pairs.HalfWidth[n] = (int)(width * 256);
            pairs.Loose[n] = (int)(Lerp(_loose[k], _loose[k + 1], f) * 17 * _scale * 256);
            pairs.Light[n] = (int)(Clamp(Lerp(_light[k], _light[k + 1], f), 0, 5) * 256);
            // the table goes round twice on the closed way of three turns, so there is no seam
            pairs.At[n] = (int)Math.Floor(2 * BraidHairs.Length * (i + 0.5) / _count - scroll);
        }

        Array.Clear(_band, 0, _band.Length);
        var line = new BraidLine { Room = _rows - 2 << BraidLay.Point, Second = _high * sizeof(uint) };
        fixed (uint* band = _band)
        fixed (BraidPairs* pairs = _pairs)
        {
            foreach (BraidHairs.Hair hair in BraidMaterial.Ring.All)
            {
                line.Bright = (int)(256 * hair.Bright * (0.3 + 0.7 * _scale));
                line.Shift = hair.Shift - (int)((hair.Speed - 1) * scroll);
                line.Free = hair.Free;
                fixed (int* cells = hair.Cells)
                {
                    line.Cells = cells;
                    BraidLay.Along((byte*)band, pairs, 0, _count, line);
                }
            }
        }
        // the round closes
        Array.Copy(_band, 0, _band, _columns * _high, _high);
        Bend(picture);
    }

    // the shortest way around, -0.5 to 0.5 turns
    private static double Around(double turns) => turns - Math.Floor(turns + 0.5);

    /// <summary>Bends the band into the circle and turns its light into color.</summary>
    [MethodImpl(Hot)]
    private void Bend(BraidPixels picture)
    {
        const ulong Channels = 0x00FF00FF00FF00FF;
        int high = _high, size = _start.Length - 1;
        fixed (uint* band = _band, between = _between)
        fixed (int* place = _place)
        fixed (byte* section = _section, neighbor = _neighbor, over = _over)
        fixed (ulong* film = _film)
        {
            for (int row = 0; row < size; row++)
            {
                uint* pixel = picture.First + (long)(row + _top) * picture.Stride + _left;
                for (int i = _start[row], end = _start[row + 1]; i < end; i++)
                {
                    int at = place[i], column = at & 0xFFFF;
                    // two rows of this column and of the next one
                    uint* cell = band + column * high + (at >> 16);
                    ulong here = *(ulong*)cell, next = *(ulong*)(cell + high);
                    if ((here | next) == 0)
                        continue;
                    uint b = between[i], fu = b >> 5 & 31, fv = b & 31;
                    here = here * (16 - fu) + next * fu;
                    uint light = ((uint)here * (16 - fv) + (uint)(here >> 32) * fv) >> (8 + BraidTone.Shift);
                    if (light == 0)
                        continue;
                    if (light >= BraidTone.Steps)
                        light = BraidTone.Steps - 1;
                    ulong color = film[section[column] * BraidTone.Steps + light];
                    uint share = over[column];
                    if (share > 0)
                        color = ((color & Channels) * (256 - share) >> 8 & Channels) + ((film[neighbor[column] * BraidTone.Steps + light] & Channels) * share >> 8 & Channels);
                    BraidPixels.Add(pixel + (b >> 10), (uint)color & BraidPixels.RedBlue, (uint)(color >> 32));
                }
            }
        }
    }

    // ---------- the last minutes as fine hairs around the ring ----------

    /// <summary>Places on the round: one per reading, once around in 300 readings.</summary>
    public const int Places = 300;

    /// <summary>
    /// The stress index of the last readings: one fine hair each, long hairs were hard moments, old ones are fainter. A reading keeps
    /// its place until the next round reaches it, so nothing jumps: only the newest hair grows, and a light walks along with it.
    /// </summary>
    /// <param name="values">Oldest first.</param>
    /// <param name="states">The state of the system at the same readings.</param>
    /// <param name="slot">Place of the newest reading, 0 = top, clockwise.</param>
    /// <param name="grown">How far the newest hair has grown, 0 to 1.</param>
    [MethodImpl(Hot)]
    public void History(BraidPixels picture, double[] values, double[] states, int slot, double grown, BraidAct a)
    {
        int count = Math.Min(Places, values.Length);
        bool half = _scale < 0.8;
        double t = a.Time, tipX = 0, tipY = 0;
        for (int i = count - 1; i >= 0; i--)
        {
            int place = ((slot - i) % Places + Places) % Places;
            // in a small window every second hair is enough
            if (half && (place & 1) == 1 && i > 1)
                continue;
            double value = values[values.Length - 1 - i], age = (i + grown - 1) / Places, angle = (place + 0.5) / Places * Tau;
            // strands and plait have their places free
            double seen = BraidSway.RingSeen(angle, a.Ring) * Soft(0.075, 0.14, Math.Abs(Math.Abs(angle - Math.PI) - Math.PI / 2));
            if (double.IsNaN(value) || seen < 0.02)
                continue;
            double state = states.Length == values.Length ? states[values.Length - 1 - i] : 0;
            if (i == 0)
                value *= grown;
            double length = (4 + 23 * Clamp(value, 0, 100) / 100) * _scale, light = (0.10 + 0.40 * Math.Pow(Clamp(1 - age, 0, 1), 2.2)) * Clamp((1 - age) * 40, 0, 1) * seen;
            if (i == 0)
                light *= grown;
            SKColor color = Mix(state > 1 ? BraidDraw.Hot : state > 0 ? BraidDraw.Warm : BraidDraw.Mint, BraidMaterial.Unlit, state > 0 ? 0.2 * age : Clamp(0.15 + age * 1.6, 0, 0.9));
            uint redBlue = (uint)(color.Red << 16 | color.Blue), green = color.Green;

            // all of them sway a little in the same slow water
            double wave = Math.Sin(3 * angle - 0.41 * t) + 0.7 * Math.Sin(5 * angle + 0.57 * t + 2);
            double lean = 0.24 + 0.16 * wave, from = (200 + 1.8 * Math.Sin(4 * angle - 0.31 * t + 0.6)) * _scale;
            float ax = (float)Math.Sin(angle), ay = -(float)Math.Cos(angle), x = (float)(_x + ax * from), y = (float)(_y + ay * from);
            float bend = (float)(lean / length), strong = (float)(light * 256), all = (float)length;
            for (int s = 0, steps = Math.Max(2, (int)length); s <= steps; s++)
            {
                float aside = bend * s * s;
                picture.Drop(x + ax * s - ay * aside, y + ay * s + ax * aside, redBlue, green, strong * (1 - 0.75f * s / all));
            }

            // the light goes from the end of the last hair to the end of the newest one
            double endX = x + ax * length - ay * lean * length, endY = y + ay * length + ax * lean * length;
            if (i == 1)
            {
                tipX = endX;
                tipY = endY;
            }
            else if (i == 0)
                picture.Star(count > 1 ? Lerp(tipX, endX, grown) : endX, count > 1 ? Lerp(tipY, endY, grown) : endY, 9 * _scale, color, 0.95 * seen);
        }
    }
}
