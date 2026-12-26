// K26K Hardware Monitor - colors, lettering and shapes of the Braid design for Skia.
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
using System.Collections.Generic;
using System.Globalization;
using LibreHardwareMonitor.Windows.Forms.Telemetry;
using LibreHardwareMonitor.Windows.Forms.UI.Design;
using LibreHardwareMonitor.Windows.Forms.UI.SciFi;
using LibreHardwareMonitor.Windows.Forms.UI.Themes;
using SkiaSharp;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// The parts every Skia-drawn piece of the Braid design is made of: the palette, lettering with a dark halo,
/// soft light, threads that run around each other and meters with a bead at their end.
/// </summary>
public static class BraidDraw
{
    public static readonly SKColor Bg = Of(BraidColors.Background);
    public static readonly SKColor Deep = Of(BraidColors.Deep);
    public static readonly SKColor Raised = Of(BraidColors.Raised);
    public static readonly SKColor Ink = Of(BraidColors.Text);
    public static readonly SKColor Dim = Of(BraidColors.Dim);
    public static readonly SKColor Faint = Of(BraidColors.Faint);
    public static readonly SKColor Thread = Of(BraidColors.Thread);
    public static readonly SKColor Mint = Of(BraidColors.Mint);
    public static readonly SKColor Warm = Of(BraidColors.Warm);
    public static readonly SKColor Hot = Of(BraidColors.Hot);
    public static readonly SKColor White = Fui.Hex("#FFF8FF");
    public static readonly SKColor Cpu = Of(BraidColors.Cpu);
    public static readonly SKColor Gpu = Of(BraidColors.Gpu);
    public static readonly SKColor Memory = Of(BraidColors.Memory);
    public static readonly SKColor Fans = Of(BraidColors.Fans);
    public static readonly SKColor Drives = Of(BraidColors.Drives);
    public static readonly SKColor Network = Of(BraidColors.Network);
    public static readonly SKColor Other = Of(BraidColors.Other);
    /// <summary>Heat while it is calm: a skin tone that belongs to no device.</summary>
    public static readonly SKColor Calm = Fui.Hex("#F2D8C4");
    /// <summary>Processor and graphics card as curves: stronger, because a line is thin.</summary>
    public static readonly SKColor CpuLine = Fui.Hex("#C78CFF"), GpuLine = Fui.Hex("#FF7FB0");

    /// <summary>The device colors in the order of the strands.</summary>
    public static readonly SKColor[] Devices = { Cpu, Gpu, Memory, Fans, Drives, Network };

    /// <summary>Headings and large numbers (Sora), values and labels (JetBrains Mono).</summary>
    public const string Head = FontManager.BraidSemiBold, HeadLight = FontManager.BraidRegular;
    public const string Value = "Regular", ValueMedium = "Medium", ValueBold = "Bold";

    public static readonly CaptionPalette Caption = new()
    {
        Glyph = Dim,
        GlyphInactive = Faint,
        Accent = Mint,
        Alarm = Hot,
        Background = Bg,
        Rule = Thread,
        Threads = true
    };

    private static SKColor Of(System.Drawing.Color c) => new(c.R, c.G, c.B);

    /// <summary>The room for a number: nearly as wide as the number itself, but the same for 23 and 58, so what follows it stands still while it counts.</summary>
    public static float Room(string number, float size)
    {
        float width = 0;
        foreach (char ch in number)
            width += ch == '1' ? size * 0.47f : ch is >= '0' and <= '9' ? size * 0.665f : Measure(ch.ToString(), size, Head);
        return width;
    }

    /// <summary>The room for any number with as many digits as this one: what depends on it does not change from reading to reading.</summary>
    /// <param name="digits">Room for so many digits at least.</param>
    public static float Widest(string number, float size, int digits = 1) => Room(number.Replace('1', '0').PadLeft(digits, '0'), size);

    /// <summary>A whole number; a zero has no sign.</summary>
    public static string Whole(double value, CultureInfo culture)
    {
        string text = value.ToString("0", culture);
        return text == "-0" ? "0" : text;
    }

    /// <summary>Color of a temperature by its share of the way to the limit of the part: amber from 60 %, red from 85 %.</summary>
    public static SKColor HeatColor(double share, SKColor calm) =>
        share >= SystemMetrics.HotShare ? Hot : share >= SystemMetrics.WarmShare ? Warm : calm;

    public static SKColor StateColor(string state) => state == "THERMAL" ? Hot : state == "LOAD" ? Warm : Mint;

    // ---------- lettering ----------

    private static readonly Dictionary<(string, char), bool> Glyphs = new();
    private static readonly Dictionary<float, SKMaskFilter> Halos = new();

    // Sora has no arrows and only a few signs: such characters come from the mono font of the same size
    private static bool HasGlyph(string weight, char ch)
    {
        if (ch < 0x7F || weight is Value or ValueMedium or ValueBold)
            return true;
        if (!Glyphs.TryGetValue((weight, ch), out bool has))
            Glyphs[(weight, ch)] = has = FontManager.Typeface(weight).GetGlyph(ch) != 0;
        return has;
    }

    private static string WeightOf(string weight, char ch) => HasGlyph(weight, ch) ? weight : weight == HeadLight ? Value : ValueBold;

    public static float Measure(string text, float size, string weight = Value, float spacing = 0)
    {
        if (string.IsNullOrEmpty(text))
            return 0;
        float width = spacing * (text.Length - 1);
        for (int i = 0; i < text.Length;)
        {
            int end = RunEnd(text, i, weight, out string w);
            width += Fui.Font(size, w).MeasureText(text.Substring(i, end - i));
            i = end;
        }
        return width;
    }

    // the end of the run of characters that come from the same font
    private static int RunEnd(string text, int start, string weight, out string runWeight)
    {
        runWeight = WeightOf(weight, text[start]);
        int end = start + 1;
        while (end < text.Length && WeightOf(weight, text[end]) == runWeight)
            end++;
        return end;
    }

    /// <summary>
    /// Draws a text and returns the x position after it. <paramref name="halo"/> puts a soft dark rim around the letters,
    /// so they stay readable on threads and light.
    /// </summary>
    public static float Label(SKCanvas c, string text, float x, float y, float size, SKColor color, string weight = Value,
                              SKTextAlign align = SKTextAlign.Left, float spacing = 0, bool halo = false)
    {
        if (string.IsNullOrEmpty(text))
            return x;
        float width = Measure(text, size, weight, spacing);
        if (align == SKTextAlign.Center)
            x -= width / 2;
        else if (align == SKTextAlign.Right)
            x -= width;

        if (halo)
        {
            using var rim = new SKPaint
            {
                Color = Deep.WithAlpha(0.85f),
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = size * 0.28f,
                StrokeJoin = SKStrokeJoin.Round,
                MaskFilter = Halo(size * 0.16f)
            };
            Run(c, text, x, y, size, weight, spacing, rim);
        }
        using SKPaint fill = Fui.Fill(color);
        Run(c, text, x, y, size, weight, spacing, fill);
        return x + width;
    }

    /// <summary>
    /// A text of digits that all take the same room, right aligned: nothing moves sideways while it counts.
    /// Returns its left edge.
    /// </summary>
    public static float Digits(SKCanvas c, string text, float right, float y, float size, SKColor color, string weight = Head, bool halo = false)
    {
        float cell = DigitWidth(size, weight), x = right - DigitsWidth(text, size, weight), left = x;
        foreach (char ch in text)
        {
            string s = ch.ToString();
            float width = ch is >= '0' and <= '9' ? cell : ch == ':' ? cell * 0.5f : Measure(s, size, weight);
            Label(c, s, x + width / 2, y, size, color, weight, SKTextAlign.Center, halo: halo);
            x += width;
        }
        return left;
    }

    public static float DigitsWidth(string text, float size, string weight = Head)
    {
        float cell = DigitWidth(size, weight), width = 0;
        foreach (char ch in text)
            width += ch is >= '0' and <= '9' ? cell : ch == ':' ? cell * 0.5f : Measure(ch.ToString(), size, weight);
        return width;
    }

    private static readonly Dictionary<(string, float), float> DigitWidths = new();

    private static float DigitWidth(float size, string weight)
    {
        if (!DigitWidths.TryGetValue((weight, size), out float width))
        {
            for (char d = '0'; d <= '9'; d++)
                width = Math.Max(width, Measure(d.ToString(), size, weight));
            DigitWidths[(weight, size)] = width;
        }
        return width;
    }

    private static SKMaskFilter Halo(float sigma)
    {
        sigma = (float)Math.Max(0.3, Math.Round(sigma * 4) / 4);
        if (!Halos.TryGetValue(sigma, out SKMaskFilter filter))
            Halos[sigma] = filter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, sigma);
        return filter;
    }

    private static void Run(SKCanvas c, string text, float x, float y, float size, string weight, float spacing, SKPaint paint)
    {
        for (int i = 0; i < text.Length;)
        {
            int end = spacing == 0 ? RunEnd(text, i, weight, out string w) : i + 1;
            w = WeightOf(weight, text[i]);
            string run = text.Substring(i, end - i);
            SKFont font = Fui.Font(size, w);
            c.DrawText(run, x, y, SKTextAlign.Left, font, paint);
            x += font.MeasureText(run) + spacing;
            i = end;
        }
    }

    // ---------- light ----------

    private static readonly Dictionary<uint, SKImage> Lights = new();
    private static readonly SKPaint Add = new() { BlendMode = SKBlendMode.Plus };
    private static readonly SKSamplingOptions Linear = new(SKFilterMode.Linear);

    /// <summary>Soft light around threads and beads; off with "Glow Effects" (all drawing happens on the UI thread).</summary>
    public static bool GlowEnabled { get; set; } = true;

    /// <summary>A soft round light, added to what is already there.</summary>
    public static void Glow(SKCanvas c, float x, float y, float radius, SKColor color, float strength)
    {
        if (!GlowEnabled || strength <= 0.004f || radius <= 0)
            return;
        Add.Color = SKColors.White.WithAlpha(Math.Min(1, strength));
        c.DrawImage(LightSprite(color), new SKRect(x - radius, y - radius, x + radius, y + radius), Linear, Add);
    }

    private static SKImage LightSprite(SKColor color)
    {
        uint key = (uint)color;
        if (Lights.TryGetValue(key, out SKImage image))
            return image;
        const int size = 128;
        using SKSurface surface = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        surface.Canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint
        {
            Shader = SKShader.CreateRadialGradient(new SKPoint(size / 2f, size / 2f), size / 2f,
                                                   new[] { color.WithAlpha(1f), color.WithAlpha(0.52f), color.WithAlpha(0.17f), color.WithAlpha(0.04f), color.WithAlpha(0f) },
                                                   new[] { 0f, 0.18f, 0.42f, 0.7f, 1f }, SKShaderTileMode.Clamp)
        };
        surface.Canvas.DrawRect(0, 0, size, size, paint);
        return Lights[key] = surface.Snapshot();
    }

    // ---------- threads ----------

    /// <summary>Threads that run around each other along a line; the colors change along the way.</summary>
    /// <param name="turn">Length of one full turn.</param>
    public static void Twist(SKCanvas c, SKPoint a, SKPoint b, float amplitude, float turn, SKColor[] colors, float width, float strength, int threads = 3)
    {
        float length = SKPoint.Distance(a, b);
        if (length < 4)
            return;
        float dx = (b.X - a.X) / length, dy = (b.Y - a.Y) / length;
        using SKShader shader = SKShader.CreateLinearGradient(a, b, colors, SKShaderTileMode.Clamp);
        for (int j = 0; j < threads; j++)
        {
            using var path = new SKPath();
            float step = Math.Max(1.5f, amplitude * 0.9f);
            for (float s = 0; s <= length; s += step)
            {
                float offset = amplitude * (float)Math.Sin(s / turn * 2 * Math.PI + j * 2 * Math.PI / threads);
                float x = a.X + dx * s - dy * offset, y = a.Y + dy * s + dx * offset;
                if (s == 0)
                    path.MoveTo(x, y);
                else
                    path.LineTo(x, y);
            }
            using var paint = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                StrokeWidth = width,
                IsAntialias = true,
                Shader = shader,
                Color = SKColors.White.WithAlpha(strength * (j == 0 ? 1f : 0.62f))
            };
            c.DrawPath(path, paint);
        }
    }

    /// <summary>
    /// Threads of light around each other along the outline of a shape (the FANCY button): every thread is a few
    /// fine fibres that spread between the crossings, and light adds up where threads meet.
    /// </summary>
    /// <param name="lit">0 = calm, 1 = as bright as it gets.</param>
    public static void TwistAlong(SKCanvas c, SKPath outline, float amplitude, int turns, SKColor[] colors, float k, float lit)
    {
        using var measure = new SKPathMeasure(outline, true);
        float length = measure.Length;
        int n = turns * 16;
        for (int j = 0; j < colors.Length; j++)
        {
            for (int fibre = -1; fibre <= 1; fibre++)
            {
                using var path = new SKPath();
                for (int i = 0; i < n; i++)
                {
                    measure.GetPositionAndTangent(length * i / n, out SKPoint p, out SKPoint d);
                    double phase = i / (double)n * 2 * Math.PI;
                    float offset = amplitude * (1 + 0.28f * fibre) * (float)Math.Sin(phase * turns + j * 2 * Math.PI / colors.Length + fibre * 0.16)
                                 + 0.5f * k * fibre * (float)Math.Sin(phase * 3 + j * 1.7);
                    float x = p.X - d.Y * offset, y = p.Y + d.X * offset;
                    if (i == 0)
                        path.MoveTo(x, y);
                    else
                        path.LineTo(x, y);
                }
                path.Close();
                DrawFibre(c, path, colors[j], fibre, k, lit);
            }
        }
    }

    // one fibre of a thread of light: the middle one is the brightest and has a soft light around it
    private static void DrawFibre(SKCanvas c, SKPath path, SKColor light, int fibre, float k, float lit)
    {
        using var pen = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            IsAntialias = true,
            StrokeJoin = SKStrokeJoin.Round,
            BlendMode = SKBlendMode.Screen
        };
        if (fibre == 0 && GlowEnabled)
        {
            pen.StrokeWidth = 4 * k;
            pen.MaskFilter = Halo(2.4f * k);
            pen.Color = light.WithAlpha(0.07f + 0.10f * lit);
            c.DrawPath(path, pen);
            pen.MaskFilter = null;
        }
        pen.StrokeWidth = (fibre == 0 ? 0.9f : 0.7f) * k;
        pen.Color = light.WithAlpha(fibre == 0 ? 0.48f + 0.26f * lit : 0.18f + 0.12f * lit);
        c.DrawPath(path, pen);
    }

    /// <summary>A thread in several colors: what a sum is made of. An estimated part is faint and dashed.</summary>
    public static void Split(SKCanvas c, float x0, float x1, float y, (double Part, SKColor Color, bool Estimated)[] parts, float k)
    {
        double sum = 0;
        foreach (var part in parts)
            sum += Math.Max(0, part.Part);
        if (sum <= 0)
        {
            using SKPaint track = Fui.Stroke(Thread, 1.2f * k);
            c.DrawLine(x0, y, x1, y, track);
            return;
        }
        float x = x0;
        foreach (var part in parts)
        {
            float end = x + (x1 - x0) * (float)(Math.Max(0, part.Part) / sum);
            if (end - x > 0.5f)
            {
                using SKPaint pen = Fui.Stroke(part.Estimated ? part.Color.WithAlpha(0.45f) : part.Color, 2 * k);
                using SKPathEffect dashes = part.Estimated ? SKPathEffect.CreateDash(new[] { 9 * k, 3 * k }, 0) : null;
                pen.PathEffect = dashes;
                c.DrawLine(x, y, Math.Max(x + 0.5f, end - 1.5f * k), y, pen);
            }
            x = end;
        }
    }

    /// <summary>The sign of the design: three short threads that cross each other.</summary>
    public static void Mark(SKCanvas c, float x, float y, float width, float height, float stroke)
    {
        SKColor[] colors = { Network, Cpu, Gpu };
        for (int j = 0; j < 3; j++)
        {
            using var path = new SKPath();
            const int n = 40;
            for (int i = 0; i <= n; i++)
            {
                float u = i / (float)n;
                // the threads meet at both ends
                float room = (float)Math.Sin(Math.PI * Math.Min(1, Math.Min(u, 1 - u) * 5) / 2);
                float py = y + height * room * (float)Math.Sin(u * 2 * Math.PI * 1.5 + j * 2 * Math.PI / 3);
                if (i == 0)
                    path.MoveTo(x + u * width, py);
                else
                    path.LineTo(x + u * width, py);
            }
            using SKPaint pen = Fui.Stroke(colors[j], stroke);
            pen.StrokeCap = SKStrokeCap.Round;
            c.DrawPath(path, pen);
        }
    }

    /// <summary>A meter: a thread, lit up to the value, with a bead at its end.</summary>
    public static void Bead(SKCanvas c, float x0, float x1, float y, double fraction, SKColor color, float k)
    {
        if (double.IsNaN(fraction))
            fraction = 0;
        float x = x0 + (x1 - x0) * (float)Math.Max(0, Math.Min(1, fraction));
        using (SKPaint track = Fui.Stroke(Thread, 1.2f * k))
        {
            track.StrokeCap = SKStrokeCap.Round;
            c.DrawLine(x0, y, x1, y, track);
        }
        if (x - x0 > 0.5f)
        {
            using var lit = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 2 * k,
                IsAntialias = true,
                StrokeCap = SKStrokeCap.Round,
                Shader = SKShader.CreateLinearGradient(new SKPoint(x0, 0), new SKPoint(x, 0), new[] { color.WithAlpha(0.35f), color }, SKShaderTileMode.Clamp)
            };
            c.DrawLine(x0, y, x, y, lit);
        }
        // at rest the lamp is faint
        float lamp = (float)BraidMath.Lamp(fraction);
        Glow(c, x, y, 10 * k, color, 0.75f * lamp);
        using SKPaint core = Fui.Fill(Fui.Mix(Bg, Fui.Mix(color, White, 0.4f), lamp));
        c.DrawCircle(x, y, 2.6f * k, core);
    }
}
