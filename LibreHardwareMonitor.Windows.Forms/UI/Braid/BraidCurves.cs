// K26K Hardware Monitor - the curves of the last minutes in the Braid dashboard.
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
using LibreHardwareMonitor.Windows.Forms.Telemetry;
using SkiaSharp;
using static LibreHardwareMonitor.Windows.Forms.UI.Braid.BraidMath;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// The curves of the lower row, made of light: fine threads hang down from a bright line. They are drawn anew for every frame, so
/// they flow evenly while the readings arrive once per interval.
/// </summary>
internal sealed unsafe class BraidCurves
{
    private readonly BraidLayout _layout;
    private readonly double _scale;
    private readonly double[] _x, _y, _middle, _low;
    private double _activityTop = double.NaN, _powerTop = double.NaN;

    public BraidCurves(BraidLayout layout)
    {
        _layout = layout;
        _scale = layout.Scale;
        int width = (int)(Math.Max(layout.Activity.Width, layout.Power.Width) * _scale) + 2;
        _x = new double[width];
        _y = new double[width];
        _middle = new double[width];
        _low = new double[width];
        SKRect area = SKRect.Union(layout.Activity, layout.Power);
        area.Inflate(16, 14);
        Area = layout.Pixels(area);
    }

    /// <summary>The part of the window they need.</summary>
    public SKRectI Area { get; }

    /// <summary>A history that slides to the left by one reading during an interval.</summary>
    private readonly struct Flow
    {
        private readonly double[] _values;
        private readonly double _before, _shift, _length;

        public Flow(double[] previous, double[] next, double scroll)
        {
            int n = next.Length;
            _values = next;
            _length = Math.Max(0, n - 1);
            _shift = 0;
            _before = n > 0 ? next[0] : 0;
            if (previous == null || scroll >= 1 || previous.Length < 2 || n < 2)
                return;
            if (n == previous.Length + 1 && next[0].Equals(previous[0]))
            {
                // still filling up: the distances get smaller while the new reading comes in
                _length = n - 2 + scroll;
            }
            else if (n == previous.Length && next[0].Equals(previous[1]) && next[n - 2].Equals(previous[n - 1]))
            {
                _shift = 1 - scroll;
                _before = previous[0];
            }
        }

        public bool Empty => _values.Length < 2;

        /// <summary>The value at a place from 0 (oldest) to 1 (now).</summary>
        public double At(double place)
        {
            double i = place * _length - _shift;
            if (i < 0)
                return Real(Lerp(_before, _values[0], i + 1));
            int k = Math.Min((int)i, _values.Length - 2);
            return Real(Lerp(_values[k], _values[k + 1], Math.Min(1, i - k)));
        }

        private static double Real(double v) => double.IsNaN(v) ? 0 : v;
    }

    /// <summary>Draws both curves.</summary>
    /// <param name="previous">The model before this one, or null.</param>
    /// <param name="scroll">0 = the reading has just arrived, 1 = the next one is due.</param>
    /// <param name="dt">Seconds since the last frame, or a negative number to take the scales at once.</param>
    /// <param name="seen">0 = invisible, 1 = there.</param>
    public void Draw(BraidPixels picture, DashboardModel previous, DashboardModel next, double scroll, double activityTop, double powerTop, double dt, double seen, bool glow)
    {
        _activityTop = Follow(_activityTop, activityTop, dt);
        _powerTop = Follow(_powerTop, powerTop, dt);
        if (seen <= 0.01)
            return;
        if (next.GpuName != "")
            Activity(new Flow(previous?.GpuHistory, next.GpuHistory, scroll), BraidDraw.GpuLine, BraidMaterial.Deep[BraidFacts.Gpu]);
        Activity(new Flow(previous?.CpuHistory, next.CpuHistory, scroll), BraidDraw.CpuLine, BraidMaterial.Deep[BraidFacts.Cpu]);
        Power();

        void Activity(Flow flow, SKColor color, SKColor deep)
        {
            if (flow.Empty)
                return;
            SKRect r = _layout.Activity;
            int count = Places(r);
            for (int i = 0; i < count; i++)
            {
                _y[i] = Height(r, flow.At(i / (count - 1.0)) / _activityTop);
                _low[i] = r.Bottom * _scale;
            }
            Hang(picture, r, _y, _low, count, color, 0.24 * seen, 0.05 * seen);
            Line(picture, _y, count, color, deep, seen, glow);
            End(picture, count, color, seen, glow);
        }

        // the parts lie on each other: the rest at the bottom, then CPU and graphics card, the line on top is the sum
        void Power()
        {
            var sum = new Flow(previous?.PowerHistory, next.PowerHistory, scroll);
            if (sum.Empty)
                return;
            var cpu = new Flow(previous?.CpuPowerHistory, next.CpuPowerHistory, scroll);
            var gpu = new Flow(previous?.GpuPowerHistory, next.GpuPowerHistory, scroll);
            SKRect r = _layout.Power;
            int count = Places(r);
            for (int i = 0; i < count; i++)
            {
                double place = i / (count - 1.0), all = sum.At(place), g = gpu.Empty ? 0 : gpu.At(place), c = cpu.Empty ? 0 : cpu.At(place);
                _y[i] = Height(r, all / _powerTop);
                _middle[i] = Height(r, (all - g) / _powerTop);
                _low[i] = Height(r, Math.Max(0, all - g - c) / _powerTop);
            }
            Hang(picture, r, _y, _middle, count, BraidDraw.GpuLine, 0.60 * seen, 0.25 * seen);
            Hang(picture, r, _middle, _low, count, BraidDraw.CpuLine, 0.60 * seen, 0.25 * seen);
            Line(picture, _middle, count, BraidDraw.CpuLine, BraidDraw.CpuLine, 0.70 * seen, false);
            for (int i = 0; i < count; i++)
                _middle[i] = r.Bottom * _scale;
            Hang(picture, r, _low, _middle, count, BraidDraw.Other, 0.50 * seen, 0.20 * seen);
            Line(picture, _low, count, BraidDraw.Other, BraidDraw.Other, 0.70 * seen, false);
            SKColor bright = Mix(BraidDraw.Ink, BraidDraw.Other, 0.35);
            Line(picture, _y, count, bright, BraidMaterial.DeepOther, seen, glow);
            End(picture, count, bright, seen, glow);
        }
    }

    // the scale glides to a new end
    private static double Follow(double now, double goal, double dt)
    {
        if (double.IsNaN(now) || dt < 0)
            return goal;
        now += (goal - now) * (1 - Math.Exp(-dt / 0.3));
        return Math.Abs(goal - now) < goal * 0.001 ? goal : now;
    }

    private int Places(SKRect r)
    {
        int count = Math.Min(_x.Length, (int)(r.Width * _scale));
        for (int i = 0; i < count; i++)
            _x[i] = r.Left * _scale + i * r.Width * _scale / (count - 1);
        return count;
    }

    private double Height(SKRect r, double share) => (r.Bottom - r.Height * Clamp(share, 0, 1.05)) * _scale;

    /// <summary>Fine threads between two lines; each of them gets fainter on its way down.</summary>
    [MethodImpl(Hot)]
    private void Hang(BraidPixels picture, SKRect r, double[] top, double[] low, int count, SKColor color, double above, double below)
    {
        int step = Math.Max(2, (int)Math.Round(3.2 * _scale)), first = (int)(r.Left * _scale);
        uint redBlue = (uint)(color.Red << 16 | color.Blue), green = color.Green;
        for (int i = step / 2; i < count; i += step)
        {
            int x = first + i, start = (int)top[i] + 1, end = (int)low[i], from = Math.Max(picture.Top, start), to = Math.Min(picture.Bottom, end);
            if (x < picture.Left || x >= picture.Right || from >= to)
                continue;
            // in steps of 1/65536 of full light
            int fall = (int)((above - below) * 65536) / Math.Max(1, end - start), light = (int)(above * 65536) - fall * (from - start);
            uint* pixel = picture.First + (long)from * picture.Stride + x;
            for (int y = from; y < to; y++, pixel += picture.Stride, light -= fall)
            {
                uint share = (uint)light >> 8;
                BraidPixels.Add(pixel, redBlue * share >> 8 & BraidPixels.RedBlue, green * share >> 8);
            }
        }
    }

    /// <summary>A line in its own color with a deeper soft light around it; the past is a little darker than the present.</summary>
    [MethodImpl(Hot)]
    private void Line(BraidPixels picture, double[] y, int count, SKColor color, SKColor around, double strength, bool glow)
    {
        if (glow)
            Shine(picture, y, count, around, strength);
        const int Pieces = 12;
        for (int k = 0; k < Pieces; k++)
        {
            int from = k * (count - 1) / Pieces, to = (k + 1) * (count - 1) / Pieces;
            double age = (k + 0.5) / Pieces, light = strength * Lerp(0.60, 0.88, age);
            picture.Thread(_x, y, from, to - from + 1, color, light);
            // half a pixel lower the same once more: a line of about one and a half pixels
            for (int i = from; i <= to; i++)
                y[i] += 0.5 * _scale;
            picture.Thread(_x, y, from, to - from + 1, color, light * 0.42);
            for (int i = from; i <= to; i++)
                y[i] -= 0.5 * _scale;
        }
    }

    [MethodImpl(Hot)]
    private void Shine(BraidPixels picture, double[] y, int count, SKColor color, double strength)
    {
        int reach = (int)Math.Ceiling(5 * _scale), first = (int)_x[0];
        uint redBlue = (uint)(color.Red << 16 | color.Blue), green = color.Green;
        uint* fall = stackalloc uint[reach + 1];
        for (int d = 0; d <= reach; d++)
            fall[d] = (uint)(256 * strength * (0.10 * Soft(5 * _scale + 1, 2.5 * _scale, d) + 0.24 * Soft(2.6 * _scale + 1, 0.8 * _scale, d)));
        for (int i = 0; i < count; i++)
        {
            int x = first + i;
            if (x < picture.Left || x >= picture.Right)
                continue;
            // on a steep way the light covers all of it
            double high = Math.Min(y[i], Math.Min(y[Math.Max(0, i - 1)], y[Math.Min(count - 1, i + 1)])), low = Math.Max(y[i], Math.Max(y[Math.Max(0, i - 1)], y[Math.Min(count - 1, i + 1)]));
            int from = Math.Max(picture.Top, (int)high - reach), to = Math.Min(picture.Bottom - 1, (int)low + reach);
            uint* pixel = picture.First + (long)from * picture.Stride + x;
            for (int row = from; row <= to; row++, pixel += picture.Stride)
            {
                int away = row < high ? (int)(high - row) : row > low ? (int)(row - low) : 0;
                // the line itself keeps its color: the light has the part of a pixel that the line leaves free
                uint light = away > 0 ? fall[Math.Min(reach, away)] : (uint)(fall[1] * Math.Min(1, Math.Abs(row - y[i])));
                BraidPixels.Add(pixel, redBlue * light >> 8 & BraidPixels.RedBlue, green * light >> 8);
            }
        }
    }

    /// <summary>The newest value is a small light.</summary>
    private void End(BraidPixels picture, int count, SKColor color, double strength, bool glow)
    {
        double x = _x[count - 1], y = _y[count - 1];
        if (glow)
            picture.Glow(x, y, 14 * _scale, color, 0.6 * strength);
        picture.Star(x, y, Math.Max(5, 9 * _scale), Mix(color, BraidDraw.White, 0.5), strength);
        picture.Star(x, y, Math.Max(4, 7 * _scale), BraidDraw.White, 0.7 * strength);
    }
}
