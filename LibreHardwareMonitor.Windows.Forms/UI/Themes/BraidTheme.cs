// K26K Hardware Monitor - Braid theme: threads of light on deep violet, no frames.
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
using System.Globalization;
using System.Windows.Forms;
using Aga.Controls.Tree;
using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.Windows.Forms.UI.Braid;
using LibreHardwareMonitor.Windows.Forms.UI.Design;

namespace LibreHardwareMonitor.Windows.Forms.UI.Themes
{
    /// <summary>The Braid palette, shared by the theme, the tree and the drawn header and status strip.</summary>
    public static class BraidColors
    {
        public static readonly Color Background = ColorTranslator.FromHtml("#130A20");
        public static readonly Color Deep = ColorTranslator.FromHtml("#0C0616");
        public static readonly Color Raised = ColorTranslator.FromHtml("#21143A");
        public static readonly Color Text = ColorTranslator.FromHtml("#EFE6F8");
        public static readonly Color Dim = ColorTranslator.FromHtml("#A899BC");
        public static readonly Color Faint = ColorTranslator.FromHtml("#6F5F86");
        public static readonly Color Thread = ColorTranslator.FromHtml("#4B3A68");
        public static readonly Color Mint = ColorTranslator.FromHtml("#AEF0DA");
        /// <summary>Amber means warm or high load, red means hot. Nothing else is drawn in these two colors.</summary>
        public static readonly Color Warm = ColorTranslator.FromHtml("#FFB84D");
        public static readonly Color Hot = ColorTranslator.FromHtml("#FF7384");

        // one color per device, the same in the tree, the header and the dashboard
        public static readonly Color Cpu = ColorTranslator.FromHtml("#EFC0FF");
        public static readonly Color Gpu = ColorTranslator.FromHtml("#FFB6D0");
        public static readonly Color Memory = ColorTranslator.FromHtml("#C6BCFF");
        public static readonly Color Fans = Mint;
        public static readonly Color Drives = ColorTranslator.FromHtml("#A6CBFB");
        public static readonly Color Network = ColorTranslator.FromHtml("#98E6EC");
        public static readonly Color Other = ColorTranslator.FromHtml("#B9A9D6");

        public static Color ForHardware(HardwareType type) => type switch
        {
            HardwareType.Cpu => Cpu,
            HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => Gpu,
            HardwareType.Memory => Memory,
            HardwareType.Storage => Drives,
            HardwareType.Network => Network,
            HardwareType.Cooler => Fans,
            _ => Other
        };

        /// <summary>The color between two others; opaque, so pieces of a line can meet without a seam.</summary>
        public static Color Mix(Color a, Color b, double t) =>
            Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

        /// <summary>A color for text: a dark one gets as much white as it takes to be read (contrast 4.5 to 1), all others stay.</summary>
        public static Color Readable(Color color)
        {
            Color text = color;
            for (int i = 1; i < 20 && (Luminance(text) + 0.05) / (Luminance(Background) + 0.05) < 4.5; i++)
                text = Mix(color, Color.White, i / 20.0);
            return text;
        }

        private static double Luminance(Color color) =>
            0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

        private static double Linear(byte channel)
        {
            double c = channel / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
    }

    /// <summary>A theme that draws the thin scroll bars of the tree itself.</summary>
    public interface IScrollIndicatorPainter
    {
        /// <param name="thumb">The visible part, empty when everything is visible.</param>
        void PaintScrollIndicator(Graphics g, Rectangle bounds, Rectangle thumb, bool vertical);
    }

    /// <summary>A theme that draws the splitter between the tree and the plot itself.</summary>
    public interface ISplitterPainter
    {
        void PaintSplitter(Graphics g, Rectangle bounds, bool vertical, bool hover);
    }

    /// <summary>
    /// Theme used by the Braid design. Like Sci-Fi and Bridge it is not listed in the Classic theme menu;
    /// the design switch sets it when the Braid design is active.
    /// </summary>
    public class BraidTheme : Theme, IMenuItemPainter, IMenuMarkPainter, IScrollIndicatorPainter, ISplitterPainter
    {
        // The curves use the whole spectrum, like in the other designs; every sensor can also get a color of its own.
        private static readonly Color[] Palette =
        {
            ColorTranslator.FromHtml("#F07178"),
            ColorTranslator.FromHtml("#82AAFF"),
            ColorTranslator.FromHtml("#C3E88D"),
            ColorTranslator.FromHtml("#FFCB6B"),
            ColorTranslator.FromHtml("#14B8A6"),
            ColorTranslator.FromHtml("#89DDF3"),
            ColorTranslator.FromHtml("#FFE082"),
            ColorTranslator.FromHtml("#8C9AE8"),
            ColorTranslator.FromHtml("#C792EA"),
            ColorTranslator.FromHtml("#FF5370"),
            ColorTranslator.FromHtml("#73D1C8"),
            ColorTranslator.FromHtml("#F78C6A")
        };

        private static Font _headerFont;
        private static Font _titleFont;
        private static Font HeaderFont => _headerFont ??= FontManager.CreateFont(8.75f);
        private static Font TitleFont => _titleFont ??= FontManager.CreateFont(9f, FontStyle.Bold);

        public BraidTheme() : base("braid", "Braid") { }

        public override bool ListedInThemeMenu => false;
        // OxyPlot draws with GDI+, which cannot use the embedded fonts; Consolas matches JetBrains Mono best
        public override string PlotFontFamily => "Consolas";
        public override (double First, double Other) PlotHeadRoom => (24, 34);
        public override bool PlotWholeSteps => true;
        public override bool PlotToNow => true;
        public override bool PlotSmoothCurves => true;
        public override string PlotEmptyHint => "CLICK THE RING BESIDE A SENSOR TO PLOT IT";
        public override bool PaintsPlotHint => true;

        // a short braid, and below it what to do
        public override void PaintPlotHint(OxyPlot.IRenderContext rc, OxyPlot.OxyRect area)
        {
            const int width = 132, amplitude = 5, points = 48;
            Color[] colors = { BraidColors.Cpu, BraidColors.Gpu, BraidColors.Network };
            double x = area.Center.X, y = area.Center.Y;
            for (int j = 0; j < colors.Length; j++)
            {
                var line = new OxyPlot.ScreenPoint[points + 1];
                for (int i = 0; i <= points; i++)
                {
                    double u = i / (double)points, room = Math.Sin(Math.PI * u);
                    line[i] = new OxyPlot.ScreenPoint(x + (u - 0.5) * width, y - 22 + amplitude * room * Math.Sin(u * 2 * Math.PI * 2 + j * 2 * Math.PI / 3));
                }
                Color c = colors[j];
                rc.DrawLine(line, OxyPlot.OxyColor.FromArgb(150, c.R, c.G, c.B), 1.3, OxyPlot.EdgeRenderingMode.PreferGeometricAccuracy, null, OxyPlot.LineJoin.Round);
            }
            rc.DrawText(new OxyPlot.ScreenPoint(x, y), PlotEmptyHint, OxyPlot.OxyColor.FromRgb(BraidColors.Dim.R, BraidColors.Dim.G, BraidColors.Dim.B), PlotFontFamily, PlotFontSize, OxyPlot.FontWeights.Normal, 0,
                        OxyPlot.HorizontalAlignment.Center, OxyPlot.VerticalAlignment.Middle);
        }
        public override bool PlotUppercaseTitles => true;
        public override string PlotTimeFormat => "h:mm:ss";
        public override bool PlotAxisHeads => true;
        public override bool PlotShowLegend => true;
        public override IPlotLegend CreatePlotLegend() => new BraidPlotLegend();
        public override double PlotFontSize => 12;
        public override double PlotMinStrokeThickness => 2;
        public override bool PlotEndMarkers => true;
        public override bool PlotMinimumSpans => true;
        public override bool PlotLegendBorder => false;
        public override bool PlotFrame => false;
        public override double PlotCurveSeam => 1;
        public override double PlotCurveSeamOpacity => 0.4;
        public override double PlotCurveVeil => 0.45;
        public override bool PlotCurveLight => Glow;
        public override Color PlotHeadColor => BraidColors.Text;
        public override string PlotAxisHead(string name, string unit) => name.ToUpperInvariant();
        public override string PlotAxisUnit(string unit) => unit;

        public override string PlotTimeLabel(double seconds, double step, double span)
        {
            int s = (int)Math.Round(seconds);
            string Clock(int large, int small) => "-" + large.ToString(CultureInfo.InvariantCulture) + ":" + small.ToString("00", CultureInfo.InvariantCulture);
            return s < 1 ? "now"
                 : span < 100 ? "-" + s.ToString(CultureInfo.InvariantCulture) + " s"
                 : step < 60 ? Clock(s / 60, s % 60)
                 : span < 95 * 60 ? "-" + (s / 60).ToString(CultureInfo.InvariantCulture) + " min"
                 : step >= 3600 ? "-" + (s / 3600).ToString(CultureInfo.InvariantCulture) + " h"
                 : Clock(s / 3600, s / 60 % 60) + " h";
        }

        /// <summary>"Glow Effects" of the design menu: soft light around curves, lamps and the button.</summary>
        public static bool Glow { get; set; } = true;

        /// <summary>Indent of the VALUE header, so it stands above the numbers and not above the meters.</summary>
        public static int ValueHeaderIndent { get; set; }

        /// <summary>Head of the name column: the title of the tree with the number of sensors, and how many of them report values.</summary>
        public static int SensorCount { get; set; }
        public static int LiveCount { get; set; }

        private static string SensorTitle()
        {
            string all = SensorCount.ToString(CultureInfo.InvariantCulture);
            return SensorCount <= 0 ? "" : LiveCount < SensorCount ? LiveCount.ToString(CultureInfo.InvariantCulture) + " OF " + all + " LIVE" : all + " LIVE";
        }

        /// <summary>
        /// Color of the row that is being painted: the tree hands its rows to the design one after the other,
        /// the expander and the plot mark of the same row follow directly.
        /// </summary>
        public static Color RowColor { get; set; } = BraidColors.Other;

        /// <summary>Color of the curve of the row that is being painted.</summary>
        public static Color RowCurveColor { get; set; } = BraidColors.Mint;

        public override Color BackgroundColor => BraidColors.Background;
        public override Color ForegroundColor => BraidColors.Text;
        public override Color HyperlinkColor => BraidColors.Mint;
        public override Color LineColor => BraidColors.Raised;
        public override Color StrongLineColor => BraidColors.Thread;
        public override Color SelectedBackgroundColor => BraidColors.Thread;
        public override Color SelectedForegroundColor => BraidColors.Text;

        public override Color MenuBackgroundColor => BraidColors.Background;
        public override Color MenuBorderColor => BraidColors.Thread;
        public override Color MenuForegroundColor => BraidColors.Text;
        public override Color MenuSelectedBackgroundColor => ColorTranslator.FromHtml("#32224F");
        public override Color MenuSelectedForegroundColor => BraidColors.Text;

        public override Color PlotBackgroundColor => BraidColors.Background;
        public override Color PlotBorderColor => BraidColors.Thread;
        public override Color[] PlotColorPalette => Palette;
        public override Color PlotGridMajorColor => ColorTranslator.FromHtml("#2B1F40");
        public override Color PlotGridMinorColor => Color.Transparent;
        public override Color PlotTimeGridColor => ColorTranslator.FromHtml("#201632");
        public override Color PlotTextColor => BraidColors.Dim;

        public override Color ScrollbarBackground => BraidColors.Background;
        public override Color ScrollbarTrack => BraidColors.Cpu;
        public override int ScrollbarThumbMinLength => 36;

        public override Color SplitterColor => BraidColors.Background;
        public override Color SplitterHoverColor => BraidColors.Raised;

        public override Color TreeBackgroundColor => BraidColors.Background;
        public override Color TreeOutlineColor => BraidColors.Faint;
        public override Color TreeSelectedBackgroundColor => BraidColors.Raised;
        public override Color TreeTextColor => BraidColors.Text;
        public override Color TreeSelectedTextColor => BraidColors.Text;
        public override Color TreeRowSepearatorColor => BraidColors.Background;

        public override Color WindowTitlebarBackgroundColor => BraidColors.Background;
        public override Color WindowTitlebarForegroundColor => BraidColors.Text;
        public override bool WindowTitlebarFallbackToImmersiveDarkMode => true;

        // ---------- menu: plain words; the open or touched one stands on a soft light ----------

        private static bool IsTopLevel(ToolStripItem item) => !item.IsOnDropDown && item.Owner is MenuStrip;

        public bool PaintMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            var bounds = new Rectangle(Point.Empty, e.Item.Size);
            using (var back = new SolidBrush(MenuBackgroundColor))
                g.FillRectangle(back, bounds);

            if (!e.Item.Selected && !e.Item.Pressed || !e.Item.Enabled)
                return true;

            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (IsTopLevel(e.Item))
            {
                // a thread of light under the word
                float k = (e.ToolStrip?.DeviceDpi ?? 96) / 96f;
                float y = bounds.Bottom - 6 * k;
                BraidGdi.Thread(g, bounds.Left + 4 * k, bounds.Right - 4 * k, y, BraidColors.Mint, 1.6f * k);
            }
            else
            {
                using GraphicsPath pill = BraidGdi.Pill(new RectangleF(bounds.Left + 3, bounds.Top + 1, bounds.Width - 6, bounds.Height - 2));
                using var fill = new SolidBrush(MenuSelectedBackgroundColor);
                g.FillPath(fill, pill);
            }
            g.SmoothingMode = old;
            return true;
        }

        public Color? MenuItemTextColor(ToolStripItem item)
        {
            if (!item.Enabled)
                return BraidColors.Faint;
            return IsTopLevel(item) && (item.Selected || item.Pressed) ? BraidColors.Mint : BraidColors.Text;
        }

        public void PaintMenuCheck(Graphics g, Rectangle text, ToolStripItem item)
        {
            float k = (item.Owner?.DeviceDpi ?? 96) / 96f;
            float right = text.Left - 9 * k, y = item.Height / 2f;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(item.Enabled ? BraidColors.Mint : BraidColors.Faint, 1.6f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, new[] { new PointF(right - 8.2f * k, y + 0.2f * k), new PointF(right - 5.4f * k, y + 3 * k), new PointF(right - 0.8f * k, y - 2.8f * k) });
            g.SmoothingMode = old;
        }

        public void PaintMenuArrow(ToolStripArrowRenderEventArgs e)
        {
            float k = (e.Item?.Owner?.DeviceDpi ?? 96) / 96f;
            Rectangle r = e.ArrowRectangle;
            SmoothingMode old = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            DrawChevron(e.Graphics, r.Left + r.Width / 2f, r.Top + r.Height / 2f, 0.9f * k, false, e.Item == null || e.Item.Enabled ? BraidColors.Dim : BraidColors.Faint);
            e.Graphics.SmoothingMode = old;
        }

        // a fine chevron: open it points down, closed to the right
        private static void DrawChevron(Graphics g, float x, float y, float k, bool open, Color color)
        {
            using var pen = new Pen(color, 1.7f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            if (open)
                g.DrawLines(pen, new[] { new PointF(x - 4 * k, y - 2 * k), new PointF(x, y + 2.4f * k), new PointF(x + 4 * k, y - 2 * k) });
            else
                g.DrawLines(pen, new[] { new PointF(x - 2 * k, y - 4 * k), new PointF(x + 2.4f * k, y), new PointF(x - 2 * k, y + 4 * k) });
        }

        /// <summary>A title: one word in mint, and behind it what belongs to it in dim letters if there is room. Returns the width it takes.</summary>
        public static int DrawTitle(Graphics g, Rectangle line, string title, string detail)
        {
            const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, title, TitleFont, line, BraidColors.Mint, flags);
            int width = TextRenderer.MeasureText(title, TitleFont, Size.Empty, TextFormatFlags.NoPadding).Width;
            if (string.IsNullOrEmpty(detail))
                return width;
            int before = width + (int)(10 * g.DpiX / 96), all = before + TextRenderer.MeasureText(detail, HeaderFont, Size.Empty, TextFormatFlags.NoPadding).Width;
            if (all > line.Width)
                return width;
            TextRenderer.DrawText(g, detail, HeaderFont, new Rectangle(line.Left + before, line.Top, line.Width - before, line.Height), BraidColors.Dim, flags);
            return all;
        }

        // ---------- scroll bar and splitter ----------

        public void PaintScrollIndicator(Graphics g, Rectangle bounds, Rectangle thumb, bool vertical)
        {
            using (var back = new SolidBrush(BraidColors.Background))
                g.FillRectangle(back, bounds);
            if (thumb.IsEmpty)
                return;

            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var track = new Pen(BraidColors.Raised, 1.4f))
            using (var lit = new Pen(BraidColors.Dim, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                if (vertical)
                {
                    float x = bounds.Left + bounds.Width / 2f;
                    g.DrawLine(track, x, bounds.Top + 2, x, bounds.Bottom - 2);
                    g.DrawLine(lit, x, thumb.Top + 3, x, Math.Max(thumb.Top + 4, thumb.Bottom - 3));
                }
                else
                {
                    float y = bounds.Top + bounds.Height / 2f;
                    g.DrawLine(track, bounds.Left + 2, y, bounds.Right - 2, y);
                    g.DrawLine(lit, thumb.Left + 3, y, Math.Max(thumb.Left + 4, thumb.Right - 3), y);
                }
            }
            g.SmoothingMode = old;
        }

        public void PaintSplitter(Graphics g, Rectangle bounds, bool vertical, bool hover)
        {
            using (var back = new SolidBrush(BraidColors.Background))
                g.FillRectangle(back, bounds);
            if (bounds.Width < 3 || bounds.Height < 3)
                return;

            // three threads around each other; brighter while the pointer is on them
            float k = g.DpiX / 96f;
            float amplitude = Math.Min(3.2f * k, Math.Min(bounds.Width, bounds.Height) / 2f - 1);
            Color clear = BraidColors.Background;
            Color[] colors = { clear, BraidColors.Cpu, BraidColors.Memory, BraidColors.Network, clear };
            float strength = hover ? 0.95f : 0.42f;
            if (vertical)
            {
                float x = bounds.Left + bounds.Width / 2f;
                BraidGdi.Twist(g, new PointF(x, bounds.Top + 8 * k), new PointF(x, bounds.Bottom - 8 * k), amplitude, 92 * k, colors, 1.1f * k, strength);
            }
            else
            {
                float y = bounds.Top + bounds.Height / 2f;
                BraidGdi.Twist(g, new PointF(bounds.Left + 12 * k, y), new PointF(bounds.Right - 12 * k, y), amplitude, 92 * k, colors, 1.1f * k, strength);
            }
        }

        // ---------- tree ----------

        protected override void InstallTreeRenderers()
        {
            // the chevron has the color of the device
            TreeViewAdv.CustomPlusMinusRenderFunc = (g, rect, isExpanded) =>
            {
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawChevron(g, rect.Left + 5.5f, rect.Top + rect.Height / 2f, Math.Max(1, rect.Width / 16f), isExpanded, RowColor);
                g.SmoothingMode = old;
            };

            // the knot at the end of a thread: a lit bead in the color of its curve while the sensor is plotted
            TreeViewAdv.CustomCheckRenderFunc = (g, rect, isChecked) =>
            {
                float k = Math.Max(1, rect.Width / 13f);
                var center = new PointF(rect.Left + 6 * k, rect.Top + rect.Height / 2f);
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float r = 4.4f * k;
                if (isChecked)
                {
                    BraidGdi.Glow(g, center, 6.5f * k, RowCurveColor, 0.8f);
                    using var fill = new SolidBrush(RowCurveColor);
                    g.FillEllipse(fill, center.X - r, center.Y - r, 2 * r, 2 * r);
                }
                else
                {
                    using var pen = new Pen(BraidColors.Faint, 1.3f * k);
                    g.DrawEllipse(pen, center.X - r, center.Y - r, 2 * r, 2 * r);
                }
                g.SmoothingMode = old;
            };

            TreeViewAdv.CustomColumnBackgroundRenderFunc = (g, rect, isPressed, isHot) =>
            {
                using (var back = new SolidBrush(BraidColors.Background))
                    g.FillRectangle(back, rect);
                if (isHot)
                    BraidGdi.Thread(g, rect.Left + 4, rect.Right - 4, rect.Bottom - 3, BraidColors.Mint, 1.4f);
            };

            TreeViewAdv.CustomColumnTextRenderFunc = (g, rect, font, text) =>
            {
                bool names = string.Equals(text, "Sensor", StringComparison.OrdinalIgnoreCase);
                if (names)
                {
                    DrawTitle(g, new Rectangle(rect.Left + 8, rect.Top, rect.Width - 10, rect.Height), "SENSORS", SensorTitle());
                    return;
                }
                // the number columns are labeled at their right end, above the numbers
                int indent = string.Equals(text, "Value", StringComparison.OrdinalIgnoreCase) ? ValueHeaderIndent : 0;
                var r = new Rectangle(rect.Left + 2 + indent, rect.Top, rect.Width - 8 - indent, rect.Height);
                TextRenderer.DrawText(g, text?.ToUpperInvariant() ?? string.Empty, HeaderFont, r, BraidColors.Dim,
                                      TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            };

            // no lines between the rows and no block behind the selection: the design draws its own light there
            TreeViewAdv.CustomHorizontalLinePen = new Pen(Color.Transparent);
            TreeViewAdv.CustomSelectedRowBrush = new SolidBrush(Color.Transparent);
            TreeViewAdv.CustomSelectedTextColor = BraidColors.Text;
        }
    }
}
