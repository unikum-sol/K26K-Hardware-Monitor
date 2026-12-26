// K26K Hardware Monitor - the light the Braid dashboard is made of, worked out once.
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
using System.Threading.Tasks;
using SkiaSharp;
using static LibreHardwareMonitor.Windows.Forms.UI.Braid.BraidMath;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// Everything that is worked out once and fits every window: the hairs of strands, plait and ring, and the net of light in the
/// water. That takes a moment, so it begins on other cores as soon as this class is touched.
/// </summary>
internal static class BraidMaterial
{
    private static readonly Task<BraidHairs> StrandWork = Task.Run(() => new BraidHairs(100, 6, 2, 0.36, 0.14, 40, 7));
    private static readonly Task<BraidHairs> VeilWork = Task.Run(() => new BraidHairs(16, 8, 1, 1, 1, 40, 8));
    private static readonly Task<BraidHairs> PlyWork = Task.Run(() => new BraidHairs(60, 4, 5, 0.3, 0.10, 34, 21));
    private static readonly Task<BraidHairs> RingWork = Task.Run(() => new BraidHairs(36, 4, 7, 0.46, 0.34, 0, 61));
    private static readonly Task<float[]> WaterWork = Task.Run(() => BraidWaves.Make());

    /// <summary>The hairs of a device, a few loose ones around it, the hairs of the plait and those of the ring.</summary>
    public static BraidHairs Strand => StrandWork.Result;
    public static BraidHairs Veil => VeilWork.Result;
    public static BraidHairs Ply => PlyWork.Result;
    public static BraidHairs Ring => RingWork.Result;
    /// <summary>Light on the water, <see cref="BraidWaves.Width"/> x <see cref="BraidWaves.Height"/> places.</summary>
    public static float[] Water => WaterWork.Result;

    /// <summary>Begins the work ahead of the first picture: it starts as soon as this class is touched.</summary>
    public static void Prepare() => GC.KeepAlive(WaterWork);

    // ---------- colors ----------

    /// <summary>The hue of a strand where there is little light, in the order of the devices.</summary>
    public static readonly SKColor[] Deep = { Hex(0x8A4DFF), Hex(0xFF4F93), Hex(0x5B5EFF), Hex(0x22CF97), Hex(0x3A86FF), Hex(0x1CC4E4) };
    public static readonly SKColor DeepWarm = Hex(0xE8720C), DeepHot = Hex(0xE02440), DeepOther = Hex(0x6B4FC0), DeepCalm = Hex(0xB8876A), Unlit = Hex(0x8E78E0);

    internal static SKColor Hex(uint rgb) => new(0xFF000000 | rgb);
}

/// <summary>
/// The net of light in the water. Light falls through a surface of waves and gathers in fine lines, near and further down: both
/// are found by sending light through the waves.
/// </summary>
internal static class BraidWaves
{
    /// <summary>The net is worked out in this size and drawn in the size of the window.</summary>
    public const int Width = 960, Height = 540;

    // the waves are kept on a coarse grid that reaches over the edges of the picture
    private const int Cell = 8, Margin = 9, Columns = Width / Cell + 2 * Margin + 2, Rows = Height / Cell + 2 * Margin + 2;

    /// <summary>How much of the light above it every place gives back, about 0.03 to 0.74.</summary>
    public static float[] Make()
    {
        const int Seed = 3;
        float[] near = null, far = null;
        Parallel.Invoke(() => near = Fall(new Random(Seed), 16, 70, 240, 0.66, 1.0), () => far = Fall(new Random(Seed + 1), 18, 40, 120, 0.70, 0.9));
        Soften(far, 1);
        Soften(far, 2);
        Soften(near, 1);
        Soften(near, 1);

        // the near net comes and goes, so the water has places of rest
        var random = new Random(Seed + 2);
        double p1 = random.NextDouble() * 6, p2 = random.NextDouble() * 6;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                double there = 0.5 + 0.5 * Math.Sin(x * 0.0083 + 1.7 * Math.Sin(y * 0.0071 + p1) + p2) * Math.Cos(y * 0.0117 + 0.9 * Math.Sin(x * 0.0059));
                near[y * Width + x] = (float)(0.6 + (near[y * Width + x] - 0.6) * (0.35 + 0.65 * there));
            }
        }
        for (int i = 0; i < 420; i++)
            Dust(near, (1 + random.Next(Height - 2)) * Width + 1 + random.Next(Width - 2), (float)(1.1 + 3.4 * Math.Pow(random.NextDouble(), 5)));

        for (int i = 0; i < near.Length; i++)
            near[i] = (float)(0.030 + 0.306 * Bright(near[i]) + 0.408 * Bright(far[i]));
        return near;
    }

    private static double Bright(float light) => 1 - Math.Exp(-Math.Max(0, light - 0.25) * 0.42);

    private static void Dust(float[] net, int at, float light)
    {
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                net[at + dy * Width + dx] += light * (dx == 0 && dy == 0 ? 1 : dx == 0 || dy == 0 ? 0.5f : 0.27f);
    }

    /// <summary>Sends light through the surface and returns how much of it arrives at every place.</summary>
    /// <param name="shortest">Range of the wave lengths.</param>
    /// <param name="depth">How sharply the waves gather the light, 1 = all lines in focus.</param>
    private static float[] Fall(Random random, int waves, double shortest, double longest, double depth, double zoom)
    {
        var bendX = new float[Columns * Rows];
        var bendY = new float[Columns * Rows];
        for (int i = 0; i < waves; i++)
        {
            double length = shortest * Math.Pow(longest / shortest, random.NextDouble()), angle = random.NextDouble() * Tau, k = Tau / length;
            double kx = Math.Cos(angle) * k, ky = Math.Sin(angle) * k, phase = random.NextDouble() * Tau, bend = depth / (k * Math.Sqrt(waves / 2.0));
            for (int y = 0; y < Rows; y++)
            {
                for (int x = 0; x < Columns; x++)
                {
                    double u = ((x - Margin) * Cell - Width * 0.55) * zoom, v = ((y - Margin) * Cell - Height * 0.5) * zoom * 1.15, s = Math.Cos(kx * u + ky * v + phase);
                    bendX[y * Columns + x] += (float)(bend * Math.Cos(angle) * s);
                    bendY[y * Columns + x] += (float)(bend * Math.Sin(angle) * s);
                }
            }
        }

        var arrived = new float[Width * Height];
        const float Step = 2f / 3, PerRay = Step * Step;
        for (float y = -64; y < Height + 64; y += Step)
        {
            float cy = y / Cell + Margin;
            int j = (int)cy;
            float fy = cy - j;
            for (float x = -64; x < Width + 64; x += Step)
            {
                float cx = x / Cell + Margin;
                int i = (int)cx, at = j * Columns + i;
                float fx = cx - i, w00 = (1 - fx) * (1 - fy), w10 = fx * (1 - fy), w01 = (1 - fx) * fy, w11 = fx * fy;
                float qx = x + bendX[at] * w00 + bendX[at + 1] * w10 + bendX[at + Columns] * w01 + bendX[at + Columns + 1] * w11;
                float qy = y + bendY[at] * w00 + bendY[at + 1] * w10 + bendY[at + Columns] * w01 + bendY[at + Columns + 1] * w11;
                if (qx < 0 || qy < 0 || qx >= Width - 1 || qy >= Height - 1)
                    continue;
                int px = (int)qx, py = (int)qy, to = py * Width + px;
                float ax = qx - px, ay = qy - py;
                arrived[to] += PerRay * (1 - ax) * (1 - ay);
                arrived[to + 1] += PerRay * ax * (1 - ay);
                arrived[to + Width] += PerRay * (1 - ax) * ay;
                arrived[to + Width + 1] += PerRay * ax * ay;
            }
        }
        return arrived;
    }

    // mean over a square, rows first, then columns
    private static void Soften(float[] net, int radius)
    {
        var rows = new float[net.Length];
        float share = 1f / (2 * radius + 1);
        for (int y = 0; y < Height; y++)
        {
            float sum = 0;
            int row = y * Width;
            for (int x = 0; x < radius; x++)
                sum += net[row + x];
            for (int x = 0; x < Width; x++)
            {
                if (x + radius < Width)
                    sum += net[row + x + radius];
                if (x - radius - 1 >= 0)
                    sum -= net[row + x - radius - 1];
                rows[row + x] = sum * share;
            }
        }
        var sums = new float[Width];
        for (int y = 0; y < radius; y++)
            for (int x = 0; x < Width; x++)
                sums[x] += rows[y * Width + x];
        for (int y = 0; y < Height; y++)
        {
            int row = y * Width, next = (y + radius) * Width, last = (y - radius - 1) * Width;
            for (int x = 0; x < Width; x++)
            {
                if (next < rows.Length)
                    sums[x] += rows[next + x];
                if (last >= 0)
                    sums[x] -= rows[last + x];
                net[row + x] = sums[x] * share;
            }
        }
    }

    /// <summary>The four neighbors of a place and their weights (the soft cubic curve of Mitchell and Netravali), to draw the net larger.</summary>
    public static void Neighbors(double place, int count, int[] at, float[] weight, int to)
    {
        int i = (int)Math.Floor(place);
        double f = place - i;
        for (int k = -1; k <= 2; k++)
        {
            double d = Math.Abs(k - f);
            double w = d < 1 ? (7 * d * d * d - 12 * d * d + 16 / 3.0) / 6 : d < 2 ? (-7 / 3.0 * d * d * d + 12 * d * d - 20 * d + 32 / 3.0) / 6 : 0;
            at[to + k + 1] = Math.Max(0, Math.Min(count - 1, i + k));
            weight[to + k + 1] = (float)w;
        }
    }
}
