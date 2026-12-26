// K26K Hardware Monitor - the shapes of the Braid design for the GDI+ drawn parts (tree, menu, splitter).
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
using System.Drawing;
using System.Drawing.Drawing2D;
using LibreHardwareMonitor.Windows.Forms.UI.Themes;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>Threads, beads, twisted lines and soft light for GDI+; <see cref="BraidDraw"/> is the counterpart for Skia.</summary>
public static class BraidGdi
{
    /// <summary>A shape with fully rounded ends.</summary>
    public static GraphicsPath Pill(RectangleF r)
    {
        var path = new GraphicsPath();
        float d = Math.Max(1, Math.Min(r.Height, r.Width));
        path.AddArc(r.Left, r.Top, d, d, 90, 180);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 180);
        path.CloseFigure();
        return path;
    }

    /// <summary>A horizontal thread that fades out at both ends.</summary>
    public static void Thread(Graphics g, float x0, float x1, float y, Color color, float width)
    {
        if (x1 - x0 < 4)
            return;
        using var brush = new LinearGradientBrush(new PointF(x0 - 1, 0), new PointF(x1 + 1, 0), color, color)
        {
            InterpolationColors = new ColorBlend
            {
                Colors = new[] { Color.FromArgb(0, color), color, color, Color.FromArgb(0, color) },
                Positions = new[] { 0f, 0.25f, 0.75f, 1f }
            }
        };
        using var pen = new Pen(brush, width);
        g.DrawLine(pen, x0, y, x1, y);
    }

    /// <summary>A soft round light; there is none while "Glow Effects" is off.</summary>
    public static void Glow(Graphics g, PointF center, float radius, Color color, float strength)
    {
        if (strength <= 0 || radius <= 1 || !BraidTheme.Glow)
            return;
        using var path = new GraphicsPath();
        path.AddEllipse(center.X - radius, center.Y - radius, 2 * radius, 2 * radius);
        using var brush = new PathGradientBrush(path)
        {
            CenterPoint = center,
            InterpolationColors = new ColorBlend
            {
                // from the rim to the middle
                Colors = new[] { Color.FromArgb(0, color), Color.FromArgb((int)(34 * strength), color), Color.FromArgb((int)(150 * strength), color) },
                Positions = new[] { 0f, 0.45f, 1f }
            }
        };
        g.FillPath(brush, path);
    }

    /// <summary>A meter: a thread, lit up to the value, with a bead at its end.</summary>
    public static void Bead(Graphics g, float x0, float x1, float y, double fraction, Color color, Color track, float k)
    {
        fraction = Math.Max(0, Math.Min(1, fraction));
        float x = (float)(x0 + (x1 - x0) * fraction);
        using (var pen = new Pen(track, Math.Max(1, k)))
            g.DrawLine(pen, x0, y, x1, y);
        if (x - x0 >= 2)
        {
            using var brush = new LinearGradientBrush(new PointF(x0 - 1, 0), new PointF(x + 1, 0), BraidColors.Mix(BraidColors.Background, color, 0.35), color);
            using var pen = new Pen(brush, 1.8f * k);
            g.DrawLine(pen, x0, y, x, y);
        }
        // at rest the lamp is faint
        double lamp = BraidMath.Lamp(fraction);
        Glow(g, new PointF(x, y), 6 * k, color, (float)(0.9 * lamp));
        float r = 2.3f * k;
        using var core = new SolidBrush(BraidColors.Mix(BraidColors.Background, BraidColors.Mix(color, Color.White, 0.35), lamp));
        g.FillEllipse(core, x - r, y - r, 2 * r, 2 * r);
    }

    /// <summary>Threads that run around each other along a line; the colors change along the way.</summary>
    /// <param name="turn">Length of one full turn in pixels.</param>
    public static void Twist(Graphics g, PointF a, PointF b, float amplitude, float turn, Color[] colors, float width, float strength, int threads = 3)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y;
        float length = (float)Math.Sqrt(dx * dx + dy * dy);
        if (length < 8)
            return;
        dx /= length;
        dy /= length;

        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int n = Math.Max(2, (int)(length / 4) + 1);
        var points = new PointF[n];
        for (int j = 0; j < threads; j++)
        {
            for (int i = 0; i < n; i++)
            {
                float s = length * i / (n - 1);
                float offset = amplitude * (float)Math.Sin(s / turn * 2 * Math.PI + j * 2 * Math.PI / threads);
                points[i] = new PointF(a.X + dx * s - dy * offset, a.Y + dy * s + dx * offset);
            }
            // opaque colors mixed with the background: crossings stay calm
            float level = strength * (j == 0 ? 1f : 0.62f);
            using LinearGradientBrush brush = Along(a, b, colors, level);
            using var pen = new Pen(brush, width) { LineJoin = LineJoin.Round };
            g.DrawLines(pen, points);
        }
        g.SmoothingMode = old;
    }

    private static LinearGradientBrush Along(PointF a, PointF b, Color[] colors, float level)
    {
        var from = new PointF(a.X == b.X ? a.X : a.X - 1, a.Y == b.Y ? a.Y : a.Y - 1);
        var to = new PointF(a.X == b.X ? b.X : b.X + 1, a.Y == b.Y ? b.Y : b.Y + 1);
        var blend = new ColorBlend { Colors = new Color[colors.Length], Positions = new float[colors.Length] };
        for (int i = 0; i < colors.Length; i++)
        {
            blend.Colors[i] = BraidColors.Mix(BraidColors.Background, colors[i], level);
            blend.Positions[i] = i / (float)(colors.Length - 1);
        }
        return new LinearGradientBrush(from, to, blend.Colors[0], blend.Colors[colors.Length - 1]) { InterpolationColors = blend };
    }
}
