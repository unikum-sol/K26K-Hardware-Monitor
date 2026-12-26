// K26K Hardware Monitor - the still background of the Braid design: a net of light on dark water.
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
using LibreHardwareMonitor.Windows.Forms.UI.SciFi;
using SkiaSharp;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// Lines of light like at the bottom of clear water: the borders between warped cells. They are calculated once
/// per size at a quarter of the resolution and enlarged softly.
/// </summary>
public static class BraidWater
{
    private const int Cells = 23;

    /// <summary>The net alone, on a transparent ground.</summary>
    /// <param name="cell">Size of a cell in pixels.</param>
    public static SKImage Net(int width, int height, float cell, SKColor color, float strength, int seed = 5)
    {
        int w = Math.Max(2, width / 4), h = Math.Max(2, height / 4);
        cell /= 4;
        var random = new Random(seed);
        var px = new double[Cells, Cells];
        var py = new double[Cells, Cells];
        for (int i = 0; i < Cells; i++)
        {
            for (int j = 0; j < Cells; j++)
            {
                px[i, j] = random.NextDouble();
                py[i, j] = random.NextDouble();
            }
        }

        using var bitmap = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                // the plane is bent by a few slow waves, so the cells look like moving water
                double a = x / cell, b = y / cell;
                double u = a + 0.55 * Math.Sin(b * 1.10) + 0.30 * Math.Sin(b * 2.55 + a * 0.74);
                double v = b / 0.74 + 0.50 * Math.Sin(a * 0.85) + 0.25 * Math.Sin(a * 2.09 - b * 1.35);
                double edge = Math.Exp(-Border(px, py, u, v) * 7.5);
                double level = (0.10 + 0.90 * edge) * (0.55 + 0.45 * Math.Sin(a * 0.38 + 1.3) * Math.Sin(b * 0.62 + 0.4));
                bitmap.SetPixel(x, y, color.WithAlpha((float)Math.Max(0, Math.Min(1, level * strength))));
            }
        }

        using SKImage small = SKImage.FromBitmap(bitmap);
        using SKSurface surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        surface.Canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(2.2f, 2.2f) };
        surface.Canvas.DrawImage(small, new SKRect(0, 0, width, height), new SKSamplingOptions(SKCubicResampler.CatmullRom), paint);
        return surface.Snapshot();
    }

    // distance between the nearest and the second nearest point: 0 on the border between two cells
    private static double Border(double[,] px, double[,] py, double u, double v)
    {
        int cu = (int)Math.Floor(u), cv = (int)Math.Floor(v);
        double first = 9, second = 9;
        for (int a = -1; a <= 1; a++)
        {
            for (int b = -1; b <= 1; b++)
            {
                int m = ((cu + a) % Cells + Cells) % Cells, n = ((cv + b) % Cells + Cells) % Cells;
                double dx = cu + a + px[m, n] - u, dy = cv + b + py[m, n] - v;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d < first)
                {
                    second = first;
                    first = d;
                }
                else if (d < second)
                    second = d;
            }
        }
        return second - first;
    }
}
