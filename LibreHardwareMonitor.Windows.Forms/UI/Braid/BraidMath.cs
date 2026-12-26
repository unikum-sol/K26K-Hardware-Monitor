// K26K Hardware Monitor - small functions for the light of the Braid design.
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

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>Curves and limits that the animated parts of the Braid design share.</summary>
internal static class BraidMath
{
    // for the loops over many pixels: .NET compiles them at full speed at once and not only after some pictures
#if NET
    internal const MethodImplOptions Hot = MethodImplOptions.AggressiveOptimization;
#else
    internal const MethodImplOptions Hot = 0;
#endif

    public const double Tau = 2 * Math.PI;

    /// <summary>From 0 at <paramref name="from"/> to 1 at <paramref name="to"/>, with a soft start and a soft end.</summary>
    public static double Soft(double from, double to, double x)
    {
        double t = Clamp((x - from) / (to - from), 0, 1);
        return t * t * t * (t * (6 * t - 15) + 10);
    }

    public static double Lerp(double a, double b, double t) => a + (b - a) * t;

    public static double Clamp(double v, double low, double high) => v < low ? low : v > high ? high : v;

    public static double Square(double v) => v * v;

    /// <summary>From this load on a device or a thread counts as busy; its meter is amber then.</summary>
    public const int FullLoad = 85;

    /// <summary>True when the load that is shown as a whole number counts as busy.</summary>
    public static bool IsFull(double load) => Math.Round(load) >= FullLoad;

    /// <summary>The same with a hold: once busy it stays so until the load falls below 80 %, so a color does not change with every reading around the limit.</summary>
    public static bool IsFull(double load, bool before) => IsFull(load) || before && load >= FullLoad - 5;

    /// <summary>How bright the lamp at the end of a meter is: 0.35 at rest, 1 from 30 % on.</summary>
    public static double Lamp(double fraction) => 0.35 + 0.65 * Soft(0, 0.3, fraction);

    /// <summary>The part after the point, 0 to 1, also for negative numbers.</summary>
    public static double Fraction(double v) => v - Math.Floor(v);

    /// <summary>A light hill around 0 that is one unit wide.</summary>
    public static double Hill(double v) => Math.Exp(-v * v);

    public static SKColor Mix(SKColor a, SKColor b, double t)
    {
        t = Clamp(t, 0, 1);
        return new SKColor((byte)(a.Red + (b.Red - a.Red) * t), (byte)(a.Green + (b.Green - a.Green) * t), (byte)(a.Blue + (b.Blue - a.Blue) * t));
    }

    /// <summary>An irregular pattern without visible rows that never changes, 0..1: it hides the steps of dark gradients.</summary>
    public static float Grain(int x, int y) => Grains[(y & 127) << 7 | (x & 127)];

    private static readonly float[] Grains = MakeGrain();

    /// <summary>The same pattern in 65536 steps, 128 rows of 128 places: for sums with 16 bits after the point.</summary>
    internal static readonly ushort[] GrainBits = Array.ConvertAll(Grains, g => (ushort)(g * 65535));

    /// <summary>The same pattern with 12 bits after the point, as whole numbers.</summary>
    internal static readonly float[] Grain12 = Array.ConvertAll(GrainBits, g => (float)(g >> 4));

    private static float[] MakeGrain()
    {
        var grain = new float[128 * 128];
        for (int i = 0; i < grain.Length; i++)
        {
            double v = 0.06711056 * (i & 127) + 0.00583715 * (i >> 7);
            v = 52.9829189 * (v - Math.Floor(v));
            grain[i] = (float)(v - Math.Floor(v));
        }
        return grain;
    }

    private const int SineSteps = 4096;
    private static readonly float[] Sines = MakeSines();

    private static float[] MakeSines()
    {
        var table = new float[SineSteps];
        for (int i = 0; i < SineSteps; i++)
            table[i] = (float)Math.Sin(i * Tau / SineSteps);
        return table;
    }

    /// <summary>A fast sine, exact enough for a tenth of a pixel.</summary>
    public static float Sin(double angle) => Sines[(int)Math.Floor(angle * (SineSteps / Tau)) & (SineSteps - 1)];

    public static float Cos(double angle) => Sin(angle + Tau / 4);
}
