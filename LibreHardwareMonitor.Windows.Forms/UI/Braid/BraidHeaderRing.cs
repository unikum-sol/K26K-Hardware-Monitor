// K26K Hardware Monitor - the ring of light around the stress index in the header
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
/// The stress index in the header as a ring of light like those of the net in the Fancy view: fine threads that swing around each
/// other, lit clockwise from the top up to the value. It stands still and is worked out only when the value changes.
/// </summary>
internal static unsafe class BraidHeaderRing
{
    private const int Points = 96;
    // half the side of the picture, and the middle radius of the threads
    private const float Reach = 44, Radius = 25;

    private static readonly BraidKnotForm Form = new(3, 4, Points);
    private static readonly SKPaint Plus = new() { BlendMode = SKBlendMode.Plus };
    private static SKBitmap _picture;
    private static (int Size, int Value, uint Color, bool Glow) _shown;

    public static void Draw(SKCanvas c, float x, float y, float k, double fraction, SKColor color, SKColor deep)
    {
        int size = (int)Math.Ceiling(2 * Reach * k), value = double.IsNaN(fraction) ? 0 : (int)Math.Round(Clamp(fraction, 0, 1) * 200);
        var wanted = (size, value, (uint)color, BraidDraw.GlowEnabled);
        if (_picture == null || _shown != wanted)
        {
            if (_picture == null || _picture.Width != size)
            {
                _picture?.Dispose();
                _picture = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
            }
            _picture.Erase(SKColors.Black);
            var light = new BraidPixels();
            light.Attach(_picture);
            Paint(light, size / 2.0, k, Math.Max(0.004, value / 200.0), color, deep);
            _picture.NotifyPixelsChanged();
            _shown = wanted;
        }
        c.DrawBitmap(_picture, (float)Math.Round(x - size / 2f), (float)Math.Round(y - size / 2f), Plus);
    }

    private static void Paint(BraidPixels picture, double middle, float k, double lit, SKColor color, SKColor deep)
    {
        if (BraidDraw.GlowEnabled)
            Halo(picture, middle, k, lit, Mix(color, deep, 0.5));

        SKColor unlit = BraidMaterial.Unlit;
        double[] xs = new double[Points + 1], ys = new double[Points + 1];
        Form.Fill(5, 3.7, 60, 2.9 / Radius);
        for (int thread = 0; thread < Form.Threads; thread++)
        {
            for (int hair = 0; hair < 2; hair++)
            {
                for (int i = 0; i <= Points; i++)
                {
                    double angle = i * Tau / Points, r = (Radius * Form.Radius[thread][i] + hair * 1.7 * Math.Sin(5 * angle + thread * 2.7)) * k;
                    xs[i] = middle + r * Math.Sin(angle);
                    ys[i] = middle - r * Math.Cos(angle);
                }
                for (int i = 0; i < Points; i++)
                {
                    double f = (i + 0.5) / Points, on = Clamp((lit - f) * 40 + 0.5, 0, 1) * Clamp(f * 60, 0, 1);
                    double strength = 0.94 * Lerp(0.40, 1.08, on) * Form.Light[thread][i] * (0.62 + 0.38 * Form.Front[thread][i]) * (hair == 0 ? 1 : 0.42);
                    picture.Thread(xs, ys, i, 2, Mix(unlit, color, on), strength);
                }
            }
        }
        double end = lit * Tau;
        picture.Star(middle + Radius * k * Math.Sin(end), middle - Radius * k * Math.Cos(end), (5.5 + 2.5 * lit) * k, color, 0.95);
    }

    /// <summary>Soft light behind the lit part; it runs out a little beyond both of its ends.</summary>
    private static void Halo(BraidPixels picture, double middle, float k, double lit, SKColor color, double strength = 0.24)
    {
        double wide = (7 + 4 * lit) * k;
        for (int y = 0; y < picture.Height; y++)
        {
            for (int x = 0; x < picture.Width; x++)
            {
                double dx = x - middle + 0.001, dy = y - middle, away = (Math.Sqrt(dx * dx + dy * dy) - Radius * k) / wide;
                if (away is > 2.2 or < -2.2)
                    continue;
                double angle = Fraction(Math.Atan2(dx, -dy) / Tau), before = angle > 0.5 + lit / 2 ? 1 - angle : 0, behind = before > 0 ? 0 : Math.Max(0, angle - lit);
                double light = strength * (0.5 + 0.5 * lit) * (lit > 0.97 ? 1 : Hill((before + behind) / 0.06)) * Hill(away);
                if (light > 0.004)
                    BraidPixels.Add(picture.First + (long)y * picture.Stride + x, (uint)(color.Red * light) << 16 | (uint)(color.Blue * light), (uint)(color.Green * light));
            }
        }
    }
}
