// K26K Hardware Monitor - what moves in the Braid dashboard at one moment.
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

using System.Collections.Generic;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>The state of the animation at one moment. Lengths are in design pixels (1920x1080).</summary>
internal sealed class BraidAct
{
    public const int Strands = 6, Plies = 3, Points = 96, RingLights = 4;

    // ---- the start (all of them are at their end value afterwards) ----
    /// <summary>Darkness over the whole picture, 1 = black.</summary>
    public double Dark;
    /// <summary>All texts together; <see cref="Show"/> has the same per zone.</summary>
    public double Text = 1;
    /// <summary>Visibility and count-up of the numbers per zone: <see cref="Zone"/>.</summary>
    public readonly double[] Show = Filled(Zone.Count, 1), CountUp = Filled(Zone.Count, 1);
    /// <summary>How far the core net is open, from the left (0) to the right (1).</summary>
    public double NetOpen = 1;
    /// <summary>How far strand i has grown towards the ring.</summary>
    public readonly double[] Grow = Filled(Strands, 1);
    /// <summary>How far the ring is closed. It starts at the meeting point on the left; both ends run to the right.</summary>
    public double Ring = 1;
    /// <summary>The star where both ends of the ring meet.</summary>
    public double RingMet;
    /// <summary>How far the plait has grown.</summary>
    public double Plait = 1;

    // ---- the strands ----
    /// <summary>Running time of the picture for all slow waves. Stands nearly still when no values arrive, never jumps.</summary>
    public double Time;
    /// <summary>1 = there, about a third = device without a reading, 0 = no such device.</summary>
    public readonly double[] Here = Filled(Strands, 1);
    /// <summary>Load 0..100 for width and brightness. Always on its way, so the picture has no rhythm of one second.</summary>
    public readonly double[] Load = new double[Strands];
    /// <summary>Way of the light along the strand in pixels.</summary>
    public readonly double[] Scroll = new double[Strands];
    /// <summary>Share of the light points that are visible, 0..1.</summary>
    public readonly double[] Density = Filled(Strands, 1);
    /// <summary>1 = hangs loosely in big slow waves, 0 = pulled tight by the load.</summary>
    public readonly double[] Slack = Filled(Strands, 0.5);
    /// <summary>The last readings, carried along by the light: [strand][0 = device .. Points-1 = ring],
    /// about -0.35 (less than usual) to 1 (far more than usual).</summary>
    public readonly double[][] Trace = Table(Strands, Points);

    // ---- light on its way ----
    /// <summary>Lights on the strands: strand, way 0..1, strength 0..1.</summary>
    public readonly List<(int D, double U, double A)> Pulses = new(16);
    /// <summary>The device end of strand i flares up.</summary>
    public readonly double[] Flare = new double[Strands];
    /// <summary>The meeting point answers to every light that arrives.</summary>
    public double Knot;
    /// <summary>The section of the ring that the device counts for answers when the light comes by: 0 heat, 1 fans, 2 memory, 3 load.</summary>
    public readonly double[] Quarter = new double[4];

    // ---- the rings of light: see BraidSway and BraidRingForm ----
    /// <summary>The parts of the index 0..100 in the order heat, fans, memory, load. They glide: the lit length of every section.</summary>
    public readonly double[] Part = new double[4];
    /// <summary>The index 0..100, very calm: for the swing and the brightness of the ring.</summary>
    public double RingStress;
    /// <summary>The index and its parts as numbers. They count when the light that caused the change reaches the ring; the parts have the order of <see cref="Part"/>.</summary>
    public double Index;
    public readonly double[] Shares = new double[4];
    /// <summary>One of these numbers is on its way, or waits for its light.</summary>
    public bool Counting;
    /// <summary>Whose load and whose heat the numbers of these parts are; the names change with their numbers.</summary>
    public bool LoadOfGpu;
    public string HeatOf = "";
    /// <summary>What sets the index: see <see cref="BraidVerdict"/>.</summary>
    public int Reason = -1;
    /// <summary>Way of the light points along the cords of the ring in pixels.</summary>
    public double RingScroll;
    /// <summary>Lights that run once around the ring from the meeting point, clockwise: way 0..1 and strength (0 = none).</summary>
    public readonly double[] RingRun = new double[RingLights], RingRunLight = new double[RingLights];
    /// <summary>Load 0..100 per thread: glides, for the lit part of the small rings.</summary>
    public double[] CoreLoad = new double[0];
    /// <summary>Load 0..100 per thread, calmer: for the size, the swing and the brightness of the small rings, so that they do not pump every second.</summary>
    public double[] CoreCalm = new double[0];
    /// <summary>How amber the ring of a thread is, 0..1: it follows the number that stands in the ring.</summary>
    public double[] CoreWarm = new double[0];
    /// <summary>How many threads count as busy, and whether the memory does.</summary>
    public int BusyThreads;
    public bool MemoryFull;

    // ---- folds ----
    /// <summary>The strongest device of the bundle or -1.</summary>
    public int Lead = -1;
    /// <summary>How far strand i has run over to the leader (the leader itself: 0).</summary>
    public readonly double[] Join = new double[Strands];
    /// <summary>The same with the leader at 1. Together with <see cref="LeadLane"/> and <see cref="Side"/> a change of the leader is one smooth movement.</summary>
    public readonly double[] Pull = new double[Strands];
    /// <summary>The lane of the bundle, 0..5, between two lanes while the leader changes.</summary>
    public double LeadLane;
    /// <summary>Place of strand i in the bundle: 0 = the leader, 1 = the first below, -1 = the first above, and between them while moving.</summary>
    public readonly double[] Side = new double[Strands];
    /// <summary>The light of a fold on its way over strand i, -1 = none.</summary>
    public readonly double[] Run = Filled(Strands, -1);
    /// <summary>Light at the place where strand i touches the bundle.</summary>
    public readonly double[] Bloom = new double[Strands];

    // ---- the state ----
    /// <summary>The state as the picture shows it: 0 nominal, 1 high load, 2 thermal limit. Calmer than the model at the threshold.</summary>
    public int State;
    /// <summary>The ring pulls the strands tight and flashes.</summary>
    public double Tight, RingFlash;
    /// <summary>The amber thread: -1 = none, else 0..1. <see cref="AmberTip"/> is the light at its growing end,
    /// <see cref="AmberHot"/> its way from amber to red, <see cref="AmberRun"/> the place of the light on it (-1 = none, only on the grown thread).</summary>
    public double Amber = -1, AmberTip, AmberHot, AmberRun = -1;

    // ---- the other parts ----
    /// <summary>Total power as brightness of the plait, 0..1 (1 = 500 W and more). In idle it is low, so that the light of a watt hour shines.</summary>
    public double OutLoad = 0.3;
    /// <summary>Watts of the three cords of the plait: CPU, graphics card, rest. They glide, 0 = no reading.</summary>
    public readonly double[] Watts = new double[Plies];
    /// <summary>Way of the light along the plait in pixels, and the last power readings on the way: [cpu, gpu, rest][ring .. end].</summary>
    public double OutScroll;
    public readonly double[][] OutTrace = Table(Plies, Points);
    /// <summary>The light for the next full watt hour on its way over the plait: 0..1, -1 = none.</summary>
    public double Watt = -1, WattLight;
    /// <summary>Slow breath of the meeting point, 0..1: one breath = 100 turns of the fans.</summary>
    public double Breath = 0.5;
    /// <summary>One value per thread: its knot lights up.</summary>
    public double[] Core = new double[0];
    /// <summary>Numbers that light up: <see cref="Num"/>.</summary>
    public readonly double[] Lit = new double[Num.Count];

    /// <summary>Parts of the dashboard that appear one after the other. Device stands for six: 2 to 7.</summary>
    public static class Zone
    {
        public const int Top = 0, Net = 1, Device = 2, Index = 8, Energy = 9, Tray = 10, Count = 11;
    }

    /// <summary>Numbers that can light up. Device stands for six: 0 to 5.</summary>
    public static class Num
    {
        public const int Device = 0, Stress = 6, Power = 7, CpuWatt = 8, GpuWatt = 9, RestWatt = 10, Headroom = 11, WattHours = 12, Heat = 13, Fans = 14, Memory = 15, Load = 16, Count = 17;
    }

    private static double[] Filled(int n, double v)
    {
        var a = new double[n];
        for (int i = 0; i < n; i++)
            a[i] = v;
        return a;
    }

    private static double[][] Table(int n, int m)
    {
        var a = new double[n][];
        for (int i = 0; i < n; i++)
            a[i] = new double[m];
        return a;
    }
}
