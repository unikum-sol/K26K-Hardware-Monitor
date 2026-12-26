// K26K Hardware Monitor - how the threads and rings of the Braid dashboard sway.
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

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>The form of a fold, for strands from x 340 to 762 that run together from 0.34 of their way on. The same formula places the light.</summary>
internal static class BraidBundle
{
    /// <summary>How far a strand has gone over to the lane of the bundle at the place <paramref name="u"/> (0 = device, 1 = ring), times
    /// <see cref="BraidAct.Pull"/>. <paramref name="lanes"/> is the distance to the bundle: strands from far away take a longer way and stay flat.</summary>
    public static double Shape(double u, double lanes)
    {
        double t = (u - 0.03) / (0.33 + 0.12 * lanes);
        return t <= 0 ? 0 : t >= 1 ? 1 : t * t * (3 - 2 * t);
    }

    /// <summary>Distance to the middle of the bundle in design pixels for <see cref="BraidAct.Side"/>.</summary>
    public static double Offset(double side)
    {
        double n = Math.Abs(side);
        return Math.Sign(side) * (Math.Min(n, 1) * 17 + Math.Max(n - 1, 0) * 14.5);
    }

    /// <summary>Where a strand touches the bundle: the place for <see cref="BraidAct.Bloom"/>.</summary>
    public static double Touch(double lanes)
    {
        double n = Math.Max(0, lanes - 1);
        return 0.41 + n * (0.1025 - 0.0085 * n);
    }
}

/// <summary>
/// How the rings of light sway: plain functions of place, time and value, nothing is kept and nothing is allocated.
/// <para>Angles are in radians, 0 = top, clockwise, 0..2 pi. t is <see cref="BraidAct.Time"/>, so the rings come to rest together with the strands.</para>
/// <para>The three cords of the ring are one closed cord of three turns: at the top cord 0 goes on as cord 1, 1 as 2 and 2 as 0.
/// All waves close with it, there is no seam. A thread of a small ring closes in itself, so the number of its turns has to be whole.</para>
/// <para>Every movement is a sum of slow waves. Their periods are chosen so that they do not come together again within an hour. A higher
/// value makes the swing wider and brighter, never the waves faster: a jump of the load can not make the ring nervous.</para>
/// <para><see cref="BraidRingForm"/> and <see cref="BraidKnotForm"/> give the same for all points at once and are about ten times faster.</para>
/// </summary>
internal static class BraidSway
{
    // ---------------------------------------------------------------- the ring -----------------------------------------
    public const int Cords = 3, Bights = 20;
    /// <summary>Middle radius and swing of the cords in design pixels.</summary>
    public const double Radius = 170, Swing = 20;
    /// <summary>The meeting point: left.</summary>
    public const double Entry = 1.5 * Math.PI;
    /// <summary>Begin of the first section, one bight after the top.</summary>
    public const double Turn = Math.PI / 10;
    /// <summary>The moment for Reduced Motion: the crossings lie evenly and the cords swing visibly.</summary>
    public const double Pose = 632;

    private const double Tau = 2 * Math.PI, Edge = 0.07;
    // heat, fans, memory, load: the weights in the index
    private static readonly double[] Share = { 0.35, 0.10, 0.15, 0.40 };

    /// <summary>One wave: size, number of waves on the closed way, seconds for one period (the sign is the direction), phase.</summary>
    internal readonly struct Wave
    {
        public Wave(double size, int waves, double period, double phase) { Size = size; Waves = waves; Speed = 2 * Math.PI / period; Phase = phase; }
        public readonly double Size, Speed, Phase;
        public readonly int Waves;
    }

    // waves on three turns. A number that three does not divide moves the cords against each other, the others bend the ring as a whole
    internal static readonly Wave[] RingOffsets = { new(2.3, 4, -14.1, 0.3), new(1.7, 7, 21.4, 2.1), new(0.8, 11, -8.7, 4.4), new(1.4, 6, 30.2, 1.2) };
    internal static readonly Wave[] RingPhases = { new(0.17, 2, 23.3, 0.9), new(0.12, 5, -16.5, 3.3), new(0.07, 3, -40.9, 5.1) };
    internal static readonly Wave[] RingWidths = { new(0.15, 5, -11.9, 2.7), new(0.10, 8, 18.7, 0.4) };
    internal static readonly Wave[] RingLights = { new(0.17, 4, -10.8, 1.9), new(0.12, 7, -16.9, 5.6), new(0.08, 13, 6.6, 3.8) };

    [MethodImpl(BraidMath.Hot)]
    internal static double Sum(Wave[] waves, double place, double t)
    {
        double sum = 0;
        for (int i = 0; i < waves.Length; i++)
            sum += waves[i].Size * Math.Sin(waves[i].Waves * place + waves[i].Speed * t + waves[i].Phase);
        return sum;
    }

    private static double Bound(double v, double low, double high) => v < low ? low : v > high ? high : v;
    private static double Soft(double a, double b, double x) { double t = Bound((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
    private static double OnCord(int cord, double angle) => (angle + Tau * cord) / 3;

    /// <summary>How far the cords swing at this index: 1 to 1.5. While the ring pulls tight they are nearly still.</summary>
    internal static double RingLife(double stress, double tight) => (1 + 0.5 * Bound(stress / 100, 0, 1)) * (1 - 0.8 * tight);

    /// <summary>What the swaying adds to the radius of a cord, in design pixels.</summary>
    public static double RingOffset(int cord, double angle, double t, double stress, double tight = 0) =>
        RingLife(stress, tight) * Sum(RingOffsets, OnCord(cord, angle), t);

    /// <summary>What the swaying adds to the phase of the braid (radians of its own wave): the crossings drift along the ring and back.</summary>
    public static double RingPhase(int cord, double angle, double t, double stress, double tight = 0) =>
        RingLife(stress, tight) * Sum(RingPhases, OnCord(cord, angle), t);

    /// <summary>Thickness of a cord, around 1.</summary>
    public static double RingWidth(int cord, double angle, double t, double stress) => (1 + 0.12 * Bound(stress / 100, 0, 1)) * (1 + Sum(RingWidths, OnCord(cord, angle), t));

    /// <summary>Brightness of a cord, around 1.</summary>
    public static double RingLight(int cord, double angle, double t, double stress) => (0.92 + 0.22 * Bound(stress / 100, 0, 1)) * (1 + Sum(RingLights, OnCord(cord, angle), t));

    /// <summary>The radius of a cord with everything in it: braid, phase, swaying, and the ring that pulls tight.</summary>
    public static double RingRadius(int cord, double angle, double t, double stress, double tight = 0) =>
        Radius - 5 * tight + (Swing - 3 * tight) * Math.Sin((angle + Tau * cord) * Bights / 3 + RingPhase(cord, angle, t, stress, tight)) + RingOffset(cord, angle, t, stress, tight);

    /// <summary>1 = the cord is on top, -1 = it lies below. The change is soft and happens between two crossings.</summary>
    public static double RingDepth(int cord, double angle, double t, double stress, double tight = 0) =>
        -Math.Sin(2 * ((angle + Tau * cord) * Bights / 3 + RingPhase(cord, angle, t, stress, tight)));

    /// <summary>The section at an angle: 0 heat, 1 fans, 2 memory, 3 load. <paramref name="into"/> is the way from its begin, <paramref name="length"/> its length.</summary>
    public static int RingSection(double angle, out double into, out double length)
    {
        into = angle - Turn;
        into -= Tau * Math.Floor(into / Tau);
        int q = 0;
        while (q < 3 && into >= Share[q] * Tau)
            into -= Share[q++] * Tau;
        length = Share[q] * Tau;
        return q;
    }

    /// <summary>How much the ring is lit at an angle, 0..1, with a soft end. <paramref name="part"/> is <see cref="BraidAct.Part"/>.</summary>
    public static double RingLit(double angle, double[] part)
    {
        int q = RingSection(angle, out double into, out double length);
        double end = Bound(part[q] / 100, 0, 1) * (length + 2 * Edge) - Edge;
        return 1 - Soft(end - Edge, end + Edge, into);
    }

    /// <summary>How much of the ring is already there at an angle. It grows from the meeting point in both directions.</summary>
    public static double RingSeen(double angle, double grown)
    {
        if (grown >= 1)
            return 1;
        double far = Math.Abs(angle - Entry);
        far = Math.Min(far, Tau - far) / Math.PI;
        return 1 - Soft(grown * 1.12 - 0.12, grown * 1.12, far);
    }

    /// <summary>The way of a light around the ring: it comes with the speed of the strand and ends calmly.</summary>
    internal static double RunWay(double x) => x * (0.76 + x * (0.92 - 0.68 * x));

    /// <summary>When (0..1 of the time for one turn) the light comes by the middle of the lit part of a section.</summary>
    internal static double RunTo(int section, double part)
    {
        double at = Turn;
        for (int q = 0; q < section; q++)
            at += Share[q] * Tau;
        at += 0.5 * Bound(part / 100, 0, 1) * Share[section] * Tau - Entry;
        double way = at / Tau - Math.Floor(at / Tau), low = 0, high = 1;
        for (int i = 0; i < 20; i++)
        {
            double middle = 0.5 * (low + high);
            if (RunWay(middle) < way)
                low = middle;
            else
                high = middle;
        }
        return low;
    }

    /// <summary>Light of the load jumps that run around the ring: a short front and a long tail. One cord carries it, the other two shine with it.</summary>
    public static double RingPulse(int cord, double angle, BraidAct a)
    {
        const double Front = 0.10, Tail = 1.75;
        double sum = 0, along = angle - Entry;
        if (along < 0)
            along += Tau;
        // the cord that carries the light at the meeting point has the next number after the top
        int carrier = along < Tau - Entry ? cord : (cord + 2) % 3;
        for (int k = 0; k < BraidAct.RingLights; k++)
        {
            if (a.RingRunLight[k] <= 0)
                continue;
            double behind = a.RingRun[k] * Tau - along;
            if (behind <= -Front || behind >= Tail)
                continue;
            double fall = 1 - behind / Tail, shape = behind < 0 ? Soft(-Front, 0, behind) : fall * fall * fall;
            sum += a.RingRunLight[k] * shape * (carrier == k % 3 ? 1 : 0.42);
        }
        return sum > 1 ? 1 : sum;
    }

    // ------------------------------------------------------------- the small rings -------------------------------------
    /// <summary>Swing of the threads around the middle radius, as part of this radius.</summary>
    public const double KnotSwing = 0.09;

    // waves on one turn, sizes as part of the radius
    internal static readonly Wave[] KnotOffsets = { new(0.036, 2, -7.3, 0), new(0.025, 3, 10.2, 0), new(0.012, 5, -5.8, 0) };
    internal static readonly Wave[] KnotPhases = { new(0.24, 1, 13.0, 0), new(0.15, 3, -10.5, 0) };
    internal static readonly Wave[] KnotWidths = { new(0.18, 2, 8.9, 0) };
    internal static readonly Wave[] KnotLights = { new(0.27, 1, -10.7, 0), new(0.13, 4, 6.3, 0) };

    private static double Fraction(double x) => x - Math.Floor(x);
    /// <summary>Every ring has its own speed (0.86 to 1.14) and every thread its own phase, so no two rings ever move in step.</summary>
    internal static double KnotSpeed(int index) => 0.86 + 0.28 * Fraction((index + 1) * 0.6180339887498949);
    internal static double KnotShift(int index, int thread, int wave) => Tau * Fraction((index + 1) * 0.7548776662466927 + thread * 0.5698402909980532 + wave * 0.3819660112501051);
    /// <summary>How far the threads swing at this load: 1 to 1.3. The ring itself is larger with load, and the swing with it.</summary>
    internal static double KnotLife(double load) => 1 + 0.3 * Bound(load / 100, 0, 1);

    [MethodImpl(BraidMath.Hot)]
    private static double Sum(Wave[] waves, int first, int index, int thread, double angle, double t)
    {
        double sum = 0, time = t * KnotSpeed(index);
        for (int i = 0; i < waves.Length; i++)
            sum += waves[i].Size * Math.Sin(waves[i].Waves * angle + waves[i].Speed * time + KnotShift(index, thread, first + i));
        return sum;
    }

    /// <summary>What the swaying adds to the radius of a thread, as part of the middle radius of the small ring.</summary>
    public static double KnotOffset(int index, int thread, double angle, double t, double load) => KnotLife(load) * Sum(KnotOffsets, 0, index, thread, angle, t);
    /// <summary>What the swaying adds to the phase of the twist, in radians.</summary>
    public static double KnotPhase(int index, int thread, double angle, double t, double load) => KnotLife(load) * Sum(KnotPhases, 3, index, thread, angle, t);
    /// <summary>Thickness of a thread, around 1.</summary>
    public static double KnotWidth(int index, int thread, double angle, double t, double load) => 1 + Sum(KnotWidths, 5, index, thread, angle, t);
    /// <summary>Brightness of a thread, around 1.</summary>
    public static double KnotLight(int index, int thread, double angle, double t, double load) => (0.92 + 0.25 * Bound(load / 100, 0, 1)) * (1 + Sum(KnotLights, 6, index, thread, angle, t));
    /// <summary>The radius of a thread as part of the middle radius, with everything in it.</summary>
    public static double KnotRadius(int index, int thread, double angle, double t, double load, int threads, int turns) =>
        1 + KnotSwing * Math.Sin(turns * angle + Tau * thread / threads + KnotPhase(index, thread, angle, t, load)) + KnotOffset(index, thread, angle, t, load);
    /// <summary>How much a small ring is lit at an angle: from the top clockwise, with a soft end. <paramref name="load"/> is <see cref="BraidAct.CoreLoad"/>.</summary>
    public static double KnotLit(double angle, double load)
    {
        double end = Bound(load / 100, 0, 1) * (Tau + 0.3) - 0.15;
        return 1 - Soft(end - 0.15, end + 0.15, angle);
    }
}

/// <summary>Sums of waves for many places at once: sine and cosine of the places are known, only the time is new.</summary>
internal sealed class BraidWaveSum
{
    private readonly BraidSway.Wave[] _waves;
    private readonly double[][] _sin, _cos;

    public BraidWaveSum(BraidSway.Wave[] waves, int places, double step)
    {
        _waves = waves;
        _sin = new double[waves.Length][];
        _cos = new double[waves.Length][];
        for (int i = 0; i < waves.Length; i++)
        {
            _sin[i] = new double[places];
            _cos[i] = new double[places];
            for (int k = 0; k < places; k++)
            {
                _sin[i][k] = Math.Sin(waves[i].Waves * step * k);
                _cos[i][k] = Math.Cos(waves[i].Waves * step * k);
            }
        }
    }

    /// <summary>into[from + k] = start + size * sum. With <paramref name="index"/> -1 the waves keep their own phase, else they get the one of the small ring.</summary>
    [MethodImpl(BraidMath.Hot)]
    public void Fill(double[] into, int from, double start, double size, double t, int index = -1, int thread = 0, int first = 0)
    {
        for (int i = 0; i < _waves.Length; i++)
        {
            double at = _waves[i].Speed * t + (index < 0 ? _waves[i].Phase : BraidSway.KnotShift(index, thread, first + i));
            double c = size * _waves[i].Size * Math.Cos(at), s = size * _waves[i].Size * Math.Sin(at);
            double[] sin = _sin[i], cos = _cos[i];
            if (i == 0)
                for (int k = 0; k < sin.Length; k++)
                    into[from + k] = start + sin[k] * c + cos[k] * s;
            else
                for (int k = 0; k < sin.Length; k++)
                    into[from + k] += sin[k] * c + cos[k] * s;
        }
    }
}

/// <summary>
/// The whole ring for one picture. Create it once, call <see cref="Fill"/> once per picture, then read the arrays.
/// They hold the closed cord of three turns: cord c, point k is at [c * Points + k], the angle of k is 2 pi * k / Points.
/// </summary>
internal sealed class BraidRingForm
{
    public readonly int Points;
    /// <summary>Radius in design pixels; thickness and brightness around 1; 1 = on top .. -1 = below; light of a load jump 0..1.</summary>
    public readonly double[] Radius, Width, Light, Depth, Pulse;
    /// <summary>Per angle (Points values): how much it is lit, how much is already there, the section.</summary>
    public readonly double[] Lit, Seen;
    public readonly int[] Section;

    private readonly double[] _phase, _sin, _cos;
    private readonly BraidWaveSum _offsets, _phases, _widths, _lights;

    public BraidRingForm(int points = 240)
    {
        Points = points;
        int all = 3 * points;
        Radius = new double[all];
        Width = new double[all];
        Light = new double[all];
        Depth = new double[all];
        Pulse = new double[all];
        _phase = new double[all];
        Lit = new double[points];
        Seen = new double[points];
        Section = new int[points];
        double step = 2 * Math.PI / points / 3;
        _offsets = new BraidWaveSum(BraidSway.RingOffsets, all, step);
        _phases = new BraidWaveSum(BraidSway.RingPhases, all, step);
        _widths = new BraidWaveSum(BraidSway.RingWidths, all, step);
        _lights = new BraidWaveSum(BraidSway.RingLights, all, step);
        _sin = new double[all];
        _cos = new double[all];
        for (int k = 0; k < all; k++)
        {
            _sin[k] = Math.Sin(step * k * BraidSway.Bights);
            _cos[k] = Math.Cos(step * k * BraidSway.Bights);
        }
        for (int k = 0; k < points; k++)
            Section[k] = BraidSway.RingSection(2 * Math.PI * k / points, out _, out _);
    }

    [MethodImpl(BraidMath.Hot)]
    public void Fill(BraidAct a)
    {
        double t = a.Time, life = BraidSway.RingLife(a.RingStress, a.Tight), stress = Math.Max(0, Math.Min(1, a.RingStress / 100)), radius = BraidSway.Radius - 5 * a.Tight, swing = BraidSway.Swing - 3 * a.Tight;
        double wide = 1 + 0.12 * stress, bright = 0.92 + 0.22 * stress;
        _offsets.Fill(Radius, 0, radius, life, t);
        _phases.Fill(_phase, 0, 0, life, t);
        _widths.Fill(Width, 0, wide, wide, t);
        _lights.Fill(Light, 0, bright, bright, t);
        for (int k = 0; k < Radius.Length; k++)
        {
            double sin = Math.Sin(_phase[k]), cos = Math.Cos(_phase[k]), s = _sin[k] * cos + _cos[k] * sin, c = _cos[k] * cos - _sin[k] * sin;
            Radius[k] += swing * s;
            Depth[k] = -2 * s * c;
        }
        bool runs = false;
        for (int k = 0; k < BraidAct.RingLights; k++)
            runs |= a.RingRunLight[k] > 0;
        for (int k = 0; k < Points; k++)
        {
            double angle = 2 * Math.PI * k / Points;
            Lit[k] = BraidSway.RingLit(angle, a.Part);
            Seen[k] = BraidSway.RingSeen(angle, a.Ring);
            for (int c = 0; c < 3; c++)
                Pulse[c * Points + k] = runs ? BraidSway.RingPulse(c, angle, a) : 0;
        }
    }
}

/// <summary>One small ring for one picture. One object serves all of them: Fill, draw, Fill the next.</summary>
internal sealed class BraidKnotForm
{
    public readonly int Points, Threads;
    /// <summary>[thread][point]: radius as part of the middle radius; thickness and brightness around 1; 1 = in front .. -1 = behind. The angle of k is 2 pi * k / Points; the last point is the first again.</summary>
    public readonly double[][] Radius, Width, Light, Front;

    private readonly double[] _phase;
    private readonly double[][] _sin, _cos;
    private readonly BraidWaveSum _offsets, _phases, _widths, _lights;

    public BraidKnotForm(int threads = 2, int turns = 8, int points = 48)
    {
        Points = points;
        Threads = threads;
        double step = 2 * Math.PI / points;
        Radius = new double[threads][];
        Width = new double[threads][];
        Light = new double[threads][];
        Front = new double[threads][];
        _sin = new double[threads][];
        _cos = new double[threads][];
        _phase = new double[points + 1];
        _offsets = new BraidWaveSum(BraidSway.KnotOffsets, points + 1, step);
        _phases = new BraidWaveSum(BraidSway.KnotPhases, points + 1, step);
        _widths = new BraidWaveSum(BraidSway.KnotWidths, points + 1, step);
        _lights = new BraidWaveSum(BraidSway.KnotLights, points + 1, step);
        for (int j = 0; j < threads; j++)
        {
            Radius[j] = new double[points + 1];
            Width[j] = new double[points + 1];
            Light[j] = new double[points + 1];
            Front[j] = new double[points + 1];
            _sin[j] = new double[points + 1];
            _cos[j] = new double[points + 1];
            for (int k = 0; k <= points; k++)
            {
                _sin[j][k] = Math.Sin(turns * step * k + 2 * Math.PI * j / threads);
                _cos[j][k] = Math.Cos(turns * step * k + 2 * Math.PI * j / threads);
            }
        }
    }

    /// <summary>Works out one ring.</summary>
    /// <param name="index">Number of the thread of the processor.</param>
    /// <param name="load">See <see cref="BraidAct.CoreCalm"/>.</param>
    /// <param name="swing">How far the threads swing around the middle radius, as part of it.</param>
    [MethodImpl(BraidMath.Hot)]
    public void Fill(int index, double t, double load, double swing = BraidSway.KnotSwing)
    {
        double time = t * BraidSway.KnotSpeed(index), life = BraidSway.KnotLife(load), bright = 0.92 + 0.25 * Math.Max(0, Math.Min(1, load / 100));
        for (int j = 0; j < Threads; j++)
        {
            _offsets.Fill(Radius[j], 0, 1, life, time, index, j, 0);
            _phases.Fill(_phase, 0, 0, life, time, index, j, 3);
            _widths.Fill(Width[j], 0, 1, 1, time, index, j, 5);
            _lights.Fill(Light[j], 0, bright, bright, time, index, j, 6);
            double[] sin = _sin[j], cos = _cos[j], radius = Radius[j], front = Front[j];
            for (int k = 0; k < radius.Length; k++)
            {
                // the phase stays below 0.6: a few terms of the series are exact to far less than a thousandth of a pixel
                double p = _phase[k], q = p * p, c = 1 - q * (0.5 - q * (1.0 / 24 - q / 720)), s = p * (1 - q * (1.0 / 6 - q * (1.0 / 120 - q / 5040)));
                radius[k] += swing * (sin[k] * c + cos[k] * s);
                front[k] = cos[k] * c - sin[k] * s;
            }
        }
    }
}
