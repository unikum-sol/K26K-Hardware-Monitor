// K26K Hardware Monitor - everything that moves in the Braid dashboard.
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
using SkiaSharp;
using static LibreHardwareMonitor.Windows.Forms.UI.Braid.BraidMath;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// The stage: six strands run to the ring, the plait leaves it, light travels on them. All of it is light added directly to the
/// pixels of a frame. When and how much something moves is decided by <see cref="BraidChoreography"/>, here it gets its form.
/// </summary>
internal sealed class BraidStage
{
    private const int Strands = BraidAct.Strands, Plies = BraidAct.Plies, StrandPoints = 80, PlyPoints = 90;
    // how far a strand frays out at the device, and how far it runs into the light of the ring
    private const double Before = 14, Into = 46;
    private const int WarmSteps = 16;

    private readonly BraidLayout _layout;
    private readonly double _scale, _fine;
    private readonly BraidCourse _course;
    private readonly BraidCourse[] _plyCourses = new BraidCourse[Plies];
    private readonly BraidLoom _loom;
    private readonly BraidLoom[] _plyLooms = new BraidLoom[Plies];
    private readonly BraidCourse.Point[] _points = new BraidCourse.Point[PlyPoints];
    private readonly BraidRingLight _ring;
    private readonly BraidNet _net;

    // light of the strands: most hairs, and the others in the color of a neighbor or, when the device is warm, in amber
    private static readonly int[] Neighbor = { 1, 0, 0, 5, 2, 4 };
    private static readonly BraidTone[] Tones = new BraidTone[Strands], OutTones = new BraidTone[Plies];
    private static readonly BraidTone[][] SecondTones = new BraidTone[Strands][];
    private static readonly SKColor[] OutColors = { BraidDraw.Cpu, BraidDraw.Gpu, BraidDraw.Other };

    private struct Mote
    {
        public int Strand;
        public double Place, Side, Light, Rank;
    }

    private static readonly Mote[] Motes = MakeMotes();

    public BraidStage(BraidLayout layout, BraidNet net)
    {
        _layout = layout;
        _net = net;
        _scale = layout.Scale;
        // in a small window the hairs lie closer together, so each of them gives less light
        _fine = Math.Min(1, 0.3 + 0.7 * _scale);
        _course = new BraidCourse(layout.PixelWidth);
        _loom = new BraidLoom((int)((layout.Meet - BraidLayout.Root + Before + Into) * _scale) + 4, _scale);
        for (int j = 0; j < Plies; j++)
        {
            _plyCourses[j] = new BraidCourse(layout.PixelWidth);
            _plyLooms[j] = new BraidLoom((int)((layout.ForkEnd - layout.Leave + 48) * _scale) + 4, _scale);
        }
        _ring = new BraidRingLight(_scale, layout.RingX, layout.RingY);
        PlanAmber();
    }

    /// <summary>Soft light around the threads; without it all lines and shapes stay.</summary>
    public bool Glow { get; set; } = true;

    private static Mote[] MakeMotes()
    {
        const int PerStrand = 25;
        var random = new Random(3);
        var motes = new Mote[Strands * PerStrand];
        for (int m = 0; m < motes.Length; m++)
        {
            motes[m] = new Mote
            {
                Strand = m % Strands,
                Place = random.NextDouble(),
                Side = random.NextDouble() * 1.7 - 0.85,
                Light = 0.35 + 0.65 * random.NextDouble(),
                Rank = m / Strands / (double)PerStrand
            };
        }
        return motes;
    }

    /// <summary>The value of a table at a place from 0 to 1.</summary>
    private static double At(double[] table, double place)
    {
        double at = Clamp(place, 0, 1) * (table.Length - 1);
        int i = Math.Min(table.Length - 2, (int)at);
        return table[i] + (table[i + 1] - table[i]) * (at - i);
    }

    // ---------- the course of strands and plait ----------

    private double Along(double u) => Lerp(BraidLayout.Root, _layout.Meet, u);

    /// <summary>Half the width of a strand by its load.</summary>
    private static double HalfOf(BraidAct a, int i) => (4.5 + 14.5 * a.Load[i] / 100) * (0.4 + 0.6 * a.Here[i]);

    /// <summary>Middle and half width of a strand; <paramref name="u"/> runs from the device (0) to the ring (1).</summary>
    public double Strand(BraidAct a, int i, double u, out double half)
    {
        double t = a.Time, x = Along(u), y = _layout.Lane(i), pull = a.Pull[i];
        // strong devices run over to the strongest one
        if (pull > 0)
            y = Lerp(y, _layout.Lane(a.LeadLane) + BraidBundle.Offset(a.Side[i]), pull * BraidBundle.Shape(u, Math.Abs(i - a.LeadLane)));
        // a device at rest lets its strand hang loosely in slow waves
        double loose = 0.5 + 1.1 * a.Slack[i], begin = Soft(0, 0.16, u);
        y += 3 * loose * Sin(t * 0.09 + i * 2.1) * (1 - Soft(0.4, 1, u)) * begin
           + 5.5 * loose * Sin(x * 0.0135 - t * 0.27 + i * 1.3) * begin * (1 - Soft(0.62, 1, u));
        // all of them run together in front of the ring
        double near = Soft(0.34, 1, u);
        y += 17 * Sin(near * 7.2 - t * 0.16 + i * 1.05) * Math.Sin(Math.PI * near) * (1 - 0.6 * pull) * (1 - 0.4 * a.Tight);
        y = Lerp(y, _layout.RingY + (i - 2.5) * 2.4, near);
        half = HalfOf(a, i) * (1 + 0.42 * At(a.Trace[i], u) * (1 - Soft(0.6, 0.95, u))) * (0.1 + 0.9 * Soft(0, 0.1, u))
             * Lerp(1, 0.3, Soft(0.55, 1, u)) * (1 - 0.18 * a.Tight * Soft(0.4, 0.9, u));
        return y;
    }

    /// <summary>Watts of a cord with full width: the same at rest and under load.</summary>
    public double WattScale { get; set; } = 300;

    /// <summary>Half the width of a cord of the plait.</summary>
    private double HalfOfWatts(double watts) => 1.5 + 20.5 * Math.Min(1, watts / WattScale);

    private double Turn(int j, double x, double t) => (x - _layout.Leave) * 0.047 - t * 0.5 + j * Tau / Plies;

    /// <summary>Middle and half width of a cord of the plait at x: first around each other, then each to its own number.</summary>
    private double Ply(BraidAct a, int j, double x, out double half)
    {
        float leave = _layout.Leave, end = _layout.ForkEnd;
        double watts = HalfOfWatts(a.Watts[j]), apart = Soft(leave + (end - leave) * 0.42, end, x);
        double y = _layout.RingY + 27 * Soft(leave - 10, leave + 60, x) * (1 - apart) * Math.Sin(Turn(j, x, a.Time));
        half = Lerp(0.5 * watts + 1.6, watts, Soft(leave, end - 180, x)) * (1 - 0.6 * Soft(end - 34, end, x));
        return Lerp(y, _layout.RingY + (j - 1) * BraidLayout.Fork, apart);
    }

    // ---------- one frame ----------

    /// <summary>Draws everything that moves.</summary>
    /// <param name="heat">Color of the heat, for the ring.</param>
    /// <param name="warmth">Per device: 0 = calm, 1 = warm, 2 = hot.</param>
    public void Draw(BraidPixels picture, BraidAct a, BraidFacts facts, SKColor heat, SKColor heatDeep, SKColor state, double[] warmth)
    {
        for (int i = Strands - 1; i >= 0; i--)
        {
            if (i != a.Lead)
                DrawStrand(picture, a, i, warmth[i]);
        }
        if (a.Lead >= 0)
            DrawStrand(picture, a, a.Lead, warmth[a.Lead]);

        double met = Soft(0.8, 1, Average(a.Grow));
        if (a.Ring > 0)
        {
            if (facts.Model.StressHistory.Length > 0)
                _ring.History(picture, facts.Model.StressHistory, facts.Model.StateHistory, Slot, Grown, a);
            _ring.SetHeat(heat, heatDeep);
            _ring.Draw(picture, a, (0.56 + 0.12 * a.Breath + 0.3 * a.Knot + 0.8 * a.Tight) * met, 0.36 * Soft(0, 0.15, a.Plait));
        }
        _net.Rings(picture, a, Glow);
        if (a.Plait > 0)
            DrawPlait(picture, a, facts);
        DrawPoints(picture, a, facts);
        DrawEnds(picture, a, state, met);
    }

    /// <summary>Place of the newest reading on the round of the last minutes, and how far its hair has grown.</summary>
    public int Slot { get; set; }
    public double Grown { get; set; } = 1;

    private static double Average(double[] values)
    {
        double sum = 0;
        foreach (double v in values)
            sum += v;
        return sum / values.Length;
    }

    /// <summary>One device: a bundle of light hairs from its frayed begin to the ring, where it runs out into the light of the braid.</summary>
    private void DrawStrand(BraidPixels picture, BraidAct a, int i, double warmth)
    {
        double here = a.Here[i], load = a.Load[i] / 100, meet = _layout.Meet, from = BraidLayout.Root - Before, to = meet + Into, span = meet - BraidLayout.Root;
        if (here < 0.02 || a.Grow[i] <= 0)
            return;
        // where strands lie on each other, each of them gives a little less light
        double dense = a.Lead < 0 ? 0 : i == a.Lead ? Most(a.Join) : a.Pull[i], grown = a.Grow[i] * 1.12;
        for (int k = 0; k < StrandPoints; k++)
        {
            double x = Lerp(from, to, k / (StrandPoints - 1.0)), u = Clamp((x - BraidLayout.Root) / span, 0, 1), trace = At(a.Trace[i], u);
            double y = Strand(a, i, u, out double half), root = 1 - Soft(0, 0.13, (x - from) / span), run = a.Run[i] < 0 ? 0 : 1.5 * Hill((u - a.Run[i]) * 7);
            foreach ((int device, double place, double light) in a.Pulses)
            {
                double way = u - place;
                if (device == i)
                    run += 1.2 * light * Hill(way * (way > 0 ? 16 : 7));
            }
            // more than usual brings only a little more light, or a strand would turn white after a jump
            double shine = (0.80 + 0.45 * load) * (1 + (trace > 0 ? 0.35 : 0.95) * trace) * Lerp(1, 0.62, Soft(0.25, 0.6, u) * dense) + run + 0.5 * a.Flare[i] * (1 - 0.6 * u) + 0.4 * a.Tight * Soft(0.5, 1, u);
            _points[k] = new BraidCourse.Point
            {
                X = x,
                Y = y,
                HalfWidth = half,
                Loose = 22 * Soft(0.03, 0.22, u) * (1 - Soft(0.55, 0.90, u)),
                Fray = 14 * root * root + 9 * Square(Soft(meet - 14, to, x)),
                Light = shine * Lerp(1, 0.25 - 0.12 * load, Soft(0.60, 1, u)) * Math.Pow(1 - Soft(meet - 26, to, x), 1.6) * (1 - Soft(grown - 0.12, grown, u)) * Soft(from - 3, from + 20, x) * here
            };
        }
        _course.Fill(_points, StrandPoints, _scale, a.Scroll[i]);
        _loom.Lay(_course, BraidMaterial.Veil, 1, 0.85 * _fine, a.Scroll[i], _scale);
        _loom.Lay(_course, BraidMaterial.Strand, 0.36 + 0.64 * load, _fine, a.Scroll[i], _scale);
        _loom.Develop(picture, _course, Tones[i] ??= new BraidTone(BraidMaterial.Deep[i], BraidDraw.Devices[i], 1.6), SecondTone(i, warmth), 150);
    }

    private static double Most(double[] values)
    {
        double most = 0;
        foreach (double v in values)
            most = Math.Max(most, v);
        return most;
    }

    private static BraidTone SecondTone(int i, double warmth)
    {
        int step = (int)Math.Round(Clamp(warmth, 0, 2) * WarmSteps);
        BraidTone[] tones = SecondTones[i] ??= new BraidTone[2 * WarmSteps + 1];
        if (tones[step] != null)
            return tones[step];
        int n = Neighbor[i];
        double warm = Math.Min(1, step / (double)WarmSteps), hot = Math.Max(0, step / (double)WarmSteps - 1);
        SKColor deep = Mix(Mix(BraidMaterial.Deep[i], BraidMaterial.Deep[n], 0.6), Mix(BraidMaterial.DeepWarm, BraidMaterial.DeepHot, hot), warm);
        SKColor body = Mix(Mix(BraidDraw.Devices[i], BraidDraw.Devices[n], 0.6), Mix(BraidDraw.Warm, BraidDraw.Hot, hot), warm);
        return tones[step] = new BraidTone(deep, body, 1.6 + 1.0 * warm);
    }

    private readonly double[] _depth = new double[Plies];
    private readonly int[] _order = new int[Plies];

    /// <summary>The energy: three cords twisted around each other, then one way for each part. An estimated part comes in waves of light.</summary>
    private void DrawPlait(BraidPixels picture, BraidAct a, BraidFacts facts)
    {
        double leave = _layout.Leave, end = _layout.ForkEnd, from = leave - 40, to = end + 8, grown = a.Plait * 1.1;
        bool estimated = facts.Model.OtherPowerEstimated;
        for (int j = 0; j < Plies; j++)
        {
            bool waves = j == 2 && estimated;
            for (int k = 0; k < PlyPoints; k++)
            {
                double x = Lerp(from, to, k / (PlyPoints - 1.0)), way = Clamp((x - leave) / (end - leave), 0, 1), trace = At(a.OutTrace[j], way), y = Ply(a, j, x, out double half);
                double last = Soft(end - 46, end + 4, x), born = 1 - Soft(from, leave + 34, x), piece = 1, run = 0;
                if (waves)
                {
                    double f = Fraction((x - a.OutScroll) / 86);
                    piece = 0.48 + 0.52 * Soft(0, 0.36, f) * (1 - Soft(0.52, 0.94, f));
                }
                if (a.Watt >= 0)
                {
                    double behind = way - a.Watt;
                    run = 0.75 * a.WattLight * Hill(behind * (behind > 0 ? 14 : 6));
                }
                _points[k] = new BraidCourse.Point
                {
                    X = x,
                    Y = y,
                    HalfWidth = half * (0.70 + 0.30 * piece) * (1 + 0.25 * trace),
                    Loose = 9 * born + 11 * Soft(leave + 230, leave + 310, x) * (1 - Soft(end - 90, end - 20, x)),
                    Fray = 9 * last * last + 13 * born * born,
                    Light = ((waves ? 1.4 * piece : 1) * Clamp(0.36 + half * 0.075, 0, 1.2) * (1 + 0.6 * trace) + run)
                          * Soft(from, leave + 30, x) * (1 - Soft(end - 10, to, x)) * (1 - Soft(grown - 0.1, grown, (x - from) / (to - from)))
                };
            }
            _plyCourses[j].Fill(_points, PlyPoints, _scale, a.OutScroll);
            // a part without a sensor has no cord
            if (facts.HasWatts(j))
                _plyLooms[j].Lay(_plyCourses[j], BraidMaterial.Ply, 0.55 + 0.45 * Math.Min(1, a.Watts[j] / 250), _fine, a.OutScroll, _scale);
        }

        // cords cross each other: piece by piece the one at the back comes first
        int all = _plyCourses[0].Count, step = Math.Max(3, (int)(5 * _scale));
        for (int c = 0; c < all; c += step)
        {
            double x = (_plyCourses[0].Left + 2 * c + step) / _scale;
            for (int j = 0; j < Plies; j++)
            {
                _order[j] = j;
                _depth[j] = Math.Cos(Turn(j, x, a.Time));
            }
            Array.Sort(_depth, _order);
            foreach (int j in _order)
            {
                BraidTone tone = OutTones[j] ??= new BraidTone(j == 2 ? BraidMaterial.DeepOther : BraidMaterial.Deep[j], OutColors[j], 1.9);
                if (facts.HasWatts(j))
                    _plyLooms[j].Develop(picture, _plyCourses[j], tone, tone, 200, c, c + step);
            }
        }
    }

    // ---------- light on its way ----------

    private void Soft0(BraidPixels picture, double x, double y, double radius, SKColor color, double strength)
    {
        if (Glow)
            picture.Glow(x * _scale, y * _scale, radius * _scale, color, strength);
    }

    private void Spark(BraidPixels picture, double x, double y, double radius, SKColor color, double strength) =>
        picture.Star(x * _scale, y * _scale, Math.Max(2.2, radius * _scale), color, strength);

    /// <summary>Points of light that flow with the hairs, and everything that an event sends along a strand.</summary>
    private void DrawPoints(BraidPixels picture, BraidAct a, BraidFacts facts)
    {
        double root = BraidLayout.Root, meet = _layout.Meet, leave = _layout.Leave, end = _layout.ForkEnd;
        foreach (Mote mote in Motes)
        {
            int i = mote.Strand, j = i % Plies;
            // the more load, the more points
            double on = Soft(mote.Rank, mote.Rank + 0.12, a.Density[i] * 1.12) * a.Here[i];
            if (on <= 0)
                continue;
            double x = Lerp(root, end, Fraction(mote.Place + a.Scroll[i] * 1.25 / (end - root))), y, half;
            if (x > meet && x < leave)
                continue;
            if (x <= meet)
            {
                double u = (x - root) / (meet - root);
                on *= (1 - Soft(a.Grow[i] - 0.05, a.Grow[i], u * 0.999)) * Soft(0.02, 0.10, u) * (1 - Soft(0.9, 1, u)) * (1 + 0.6 * At(a.Trace[i], u));
                if (on < 0.02)
                    continue;
                y = Strand(a, i, u, out half);
                half += 6 * Soft(0.1, 0.3, u) * (1 - Soft(0.55, 0.9, u));
                Spark(picture, x, y + half * mote.Side, 5.5 + 3 * mote.Light, Mix(BraidDraw.Devices[i], BraidDraw.White, 0.45), 0.9 * mote.Light * on);
            }
            else if (facts.HasWatts(j))
            {
                on *= (1 - Soft(a.Plait - 0.05, a.Plait, (x - leave) / (end - leave) * 0.999)) * (1 - Soft(end - 40, end, x)) * Soft(leave, leave + 30, x);
                y = Ply(a, j, x, out half);
                Spark(picture, x, y + half * mote.Side, 5.5 + 3 * mote.Light, BraidDraw.White, 0.9 * mote.Light * on);
            }
        }

        // a jump of the load
        foreach ((int i, double place, double light) in a.Pulses)
        {
            for (int k = 0; k < 7; k++)
            {
                double u = place - k * 0.012;
                if (u is < 0 or > 1)
                    continue;
                double y = Strand(a, i, u, out _), size = 0.62 + 0.38 * light;
                Soft0(picture, Along(u), y, (58 - k * 6) * size, BraidDraw.Devices[i], 0.45 * light / (k + 1));
                if (k == 0)
                    Spark(picture, Along(u), y, 26 * size, BraidDraw.White, light);
            }
        }
        for (int i = 0; i < Strands; i++)
        {
            // a strand touches the bundle
            if (a.Bloom[i] > 0)
            {
                double u = BraidBundle.Touch(Math.Abs(i - a.LeadLane)), y = Strand(a, i, u, out _);
                Soft0(picture, Along(u), y, 150, BraidDraw.Devices[i], 0.5 * a.Bloom[i]);
                Spark(picture, Along(u), y, 60, BraidDraw.White, 0.7 * a.Bloom[i]);
            }
            // the light of a strand that runs over
            if (a.Run[i] is >= 0 and <= 1)
            {
                double y = Strand(a, i, a.Run[i], out _), fade = Soft(0, 0.06, a.Run[i]) * (1 - Soft(0.92, 1, a.Run[i]));
                Soft0(picture, Along(a.Run[i]), y, 52, BraidDraw.Devices[i], 0.6 * fade);
            }
            // the tip of a strand that grows
            if (a.Grow[i] is > 0.01 and < 1 && a.Here[i] > 0.5)
            {
                double u = Math.Min(1, a.Grow[i] * 1.02), y = Strand(a, i, u, out _), fade = 1 - Soft(0.9, 1, a.Grow[i]);
                Soft0(picture, Along(u), y, 40, BraidDraw.Devices[i], 0.6 * fade);
                Spark(picture, Along(u), y, 22, BraidDraw.White, 0.95 * fade);
            }
        }

        // a full watt hour runs over the plait, on every cord as bright as its share
        if (a.Watt >= 0)
        {
            double most = Math.Max(1, Most(a.Watts)), x = Lerp(leave, end - 10, a.Watt);
            for (int j = 0; j < Plies; j++)
            {
                double light = Math.Sqrt(a.Watts[j] / most) * a.WattLight, y = Ply(a, j, x, out _);
                Soft0(picture, x, y, 26 + 34 * light, OutColors[j], 0.6 * light);
                Spark(picture, x, y, 8 + 14 * light, BraidDraw.White, light);
            }
        }
    }

    /// <summary>Light at the places where strands begin, meet and leave, as far as it changes.</summary>
    private void DrawEnds(BraidPixels picture, BraidAct a, SKColor state, double met)
    {
        double meet = _layout.Meet, ringX = _layout.RingX, ringY = _layout.RingY;
        SKColor light = Mix(BraidMaterial.Deep[0], BraidDraw.Cpu, 0.4);
        for (int i = 0; i < Strands; i++)
        {
            if (a.Flare[i] > 0)
                Soft0(picture, BraidLayout.Root + 4, _layout.Lane(i), 34 + 30 * a.Flare[i], BraidDraw.Devices[i], 0.4 * a.Flare[i]);
        }
        Soft0(picture, meet + 6, ringY, 84 + 14 * a.Breath + 46 * a.Knot + 130 * a.Tight, light, (0.14 * a.Breath + 0.34 * a.Knot + 0.45 * a.Tight) * met);
        Spark(picture, meet + 10, ringY, 28 + 4 * a.Breath + 14 * a.Knot + 28 * a.Tight, BraidDraw.White, (0.38 + 0.12 * a.Breath + 0.35 * a.Knot + 0.4 * a.Tight) * met);
        if (a.RingFlash > 0)
            Soft0(picture, ringX, ringY, 330, state, 0.24 * a.RingFlash);
        // where they meet both lights become one star
        if (a.RingMet > 0)
        {
            double angle = BraidSway.Entry + Math.PI, x = ringX + BraidSway.Radius * Math.Sin(angle), y = ringY - BraidSway.Radius * Math.Cos(angle);
            Soft0(picture, x, y, 80, BraidDraw.Cpu, 0.5 * a.RingMet);
            Spark(picture, x, y, 40, BraidDraw.White, a.RingMet);
        }
        // both ends of the ring while it closes
        if (a.Ring is > 0.01 and < 1)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                double angle = BraidSway.Entry + side * Math.PI * a.Ring, x = ringX + BraidSway.Radius * Math.Sin(angle), y = ringY - BraidSway.Radius * Math.Cos(angle);
                double born = Soft(0.01, 0.10, a.Ring) * (1 - 0.5 * a.RingMet);
                Soft0(picture, x, y, 52, BraidDraw.Cpu, 0.6 * born);
                Spark(picture, x, y, 26, BraidDraw.White, born);
            }
        }
    }

    /// <summary>Numbers that light up: a soft light behind them in the color of their device.</summary>
    public void DrawLit(BraidPixels picture, BraidAct a, SKColor state, SKColor heat)
    {
        float x = _layout.RingX, y = _layout.RingY, column = _layout.Column;
        for (int i = 0; i < Strands; i++)
            Lit(BraidAct.Num.Device + i, 256, _layout.Lane(i), 66, BraidDraw.Devices[i]);
        Lit(BraidAct.Num.Stress, x, y, 128, state);
        Lit(BraidAct.Num.Power, column + 76, _layout.Lane(0), 96, BraidDraw.Other);
        for (int j = 0; j < Plies; j++)
            Lit(BraidAct.Num.CpuWatt + j, column + 46, y + (j - 1) * BraidLayout.Fork - 5, 70, OutColors[j]);
        Lit(BraidAct.Num.WattHours, column + 66, _layout.Lane(5) - 16, 80, BraidDraw.Other);
        Lit(BraidAct.Num.Heat, x + 192, y - 170, 58, heat);
        Lit(BraidAct.Num.Fans, x + 163, y + 188, 58, BraidDraw.Fans);
        Lit(BraidAct.Num.Memory, x - 192, y + 170, 58, BraidDraw.Memory);
        Lit(BraidAct.Num.Load, x - 192, y - 170, 58, BraidDraw.Cpu);

        void Lit(int number, double px, double py, double radius, SKColor color)
        {
            if (a.Lit[number] > 0)
                Soft0(picture, px, py, radius, color, 0.42 * a.Lit[number]);
        }
    }

    /// <summary>The reserve lights up; it stands in the lower row, where the amber thread ends.</summary>
    public void DrawReserve(BraidPixels picture, BraidAct a, SKColor color)
    {
        if (a.Lit[BraidAct.Num.Headroom] > 0)
            Soft0(picture, _layout.Column + 30, _layout.Tray + 46, 74, color, 0.42 * a.Lit[BraidAct.Num.Headroom]);
    }

    // ---------- the amber thread: from the ring to the reserve that gets smaller ----------

    private const int AmberPoints = 150;
    private readonly double[] _amberX = new double[AmberPoints], _amberY = new double[AmberPoints], _acrossX = new double[AmberPoints], _acrossY = new double[AmberPoints];
    private readonly double[] _threadX = new double[AmberPoints], _threadY = new double[AmberPoints];

    /// <summary>The part of the window the amber thread runs through, in design units.</summary>
    public SKRect AmberArea { get; private set; }

    /// <summary>The course of the amber thread: points at equal distances, and the direction across it.</summary>
    private void PlanAmber()
    {
        double x = _layout.RingX, y = _layout.RingY, column = _layout.Column, tray = _layout.Tray;
        double[] bow =
        {
            x + 30, y + 191, x + 48, y + 222, x + 130, y + 224, x + 230, y + 222,
            x + 400, y + 218, column - 108, _layout.Floor - 74, column - 84, _layout.Floor + 6,
            column - 70, tray + 20, column - 56, tray + 46, column - 16, tray + 47
        };
        const int Steps = 100;
        double[] xs = new double[3 * Steps + 1], ys = new double[3 * Steps + 1], way = new double[3 * Steps + 1];
        for (int i = 0; i < xs.Length; i++)
        {
            int part = Math.Min(2, i / Steps), at = part * 6;
            double f = i / (double)Steps - part, g = 1 - f;
            double Curve(int d) => g * g * g * bow[at + d] + 3 * g * g * f * bow[at + 2 + d] + 3 * g * f * f * bow[at + 4 + d] + f * f * f * bow[at + 6 + d];
            xs[i] = Curve(0);
            ys[i] = Curve(1);
            if (i > 0)
                way[i] = way[i - 1] + Math.Sqrt(Square(xs[i] - xs[i - 1]) + Square(ys[i] - ys[i - 1]));
        }
        for (int i = 0, j = 0; i < AmberPoints; i++)
        {
            double at = way[way.Length - 1] * i / (AmberPoints - 1);
            while (j < way.Length - 2 && way[j + 1] < at)
                j++;
            double length = way[j + 1] - way[j], f = (at - way[j]) / length;
            _amberX[i] = Lerp(xs[j], xs[j + 1], f);
            _amberY[i] = Lerp(ys[j], ys[j + 1], f);
            _acrossX[i] = -(ys[j + 1] - ys[j]) / length;
            _acrossY[i] = (xs[j + 1] - xs[j]) / length;
        }
        AmberArea = new SKRect((float)x, (float)(y + 160), (float)column + 120, (float)tray + 100);
    }

    /// <summary>Three fine threads around each other in soft light, a spark at the end and one on its way.</summary>
    public void DrawAmber(BraidPixels picture, BraidAct a)
    {
        if (a.Amber <= 0)
            return;
        SKColor color = Mix(BraidDraw.Warm, BraidDraw.Hot, a.AmberHot), pale = Mix(color, BraidDraw.White, 0.4);
        int count = Math.Max(2, (int)(AmberPoints * Math.Min(1, a.Amber)));
        double t = a.Time;
        for (int i = 0; i < count; i += 4)
            Soft0(picture, _amberX[i], _amberY[i], 13, color, 0.11);
        for (int j = 0; j < 3; j++)
        {
            for (int i = 0; i < count; i++)
            {
                double u = i / (AmberPoints - 1.0), belly = Math.Sin(Math.PI * u);
                double aside = 3.4 * Math.Pow(Math.Max(0, belly), 0.6) * Sin(u * 46 - t * 1.1 + j * Tau / 3) + 2.4 * Sin(u * 13 - t * 0.5) * belly;
                _threadX[i] = (_amberX[i] + _acrossX[i] * aside) * _scale;
                _threadY[i] = (_amberY[i] + _acrossY[i] * aside) * _scale;
            }
            picture.Thread(_threadX, _threadY, 0, count, j == 1 ? pale : color, j == 1 ? 0.62 : 0.46);
        }
        Spark(picture, _amberX[count - 1], _amberY[count - 1], 18 + 16 * a.AmberTip, Mix(color, BraidDraw.White, a.AmberTip), 0.95 * Soft(0.004, 0.05, a.Amber));
        if (a.AmberRun < 0)
            return;
        double place = Clamp(a.AmberRun, 0, 1) * (AmberPoints - 1), fade = Soft(0, 0.08, a.AmberRun) * (1 - Soft(0.9, 1, a.AmberRun));
        int m = Math.Min(AmberPoints - 2, (int)place);
        if (m + 1 < count)
            Spark(picture, Lerp(_amberX[m], _amberX[m + 1], place - m), Lerp(_amberY[m], _amberY[m + 1], place - m), 16, BraidDraw.White, 0.9 * fade);
    }
}
