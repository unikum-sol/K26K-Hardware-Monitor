// K26K Hardware Monitor - legend below the plot of the Braid design.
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
using System.Windows.Forms;
using LibreHardwareMonitor.Windows.Forms.UI.SciFi;
using LibreHardwareMonitor.Windows.Forms.UI.Themes;
using SkiaSharp;
using static LibreHardwareMonitor.Windows.Forms.UI.Braid.BraidDraw;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// The curves in columns: a piece of the thread in the color of the curve, the sensor, its device and the current value.
/// The height follows the number of curves; when there are too many, the last cell says how many more there are.
/// </summary>
public sealed class BraidPlotLegend : SkiaView, IPlotLegend
{
    private const int RowHeight = 20, SmallestColumn = 286, LargestColumn = 520, MostRows = 6, ColumnGap = 26, Above = 6, Below = 8;

    private IReadOnlyList<PlotLegendEntry> _entries = Array.Empty<PlotLegendEntry>();

    public BraidPlotLegend()
    {
        Dock = DockStyle.Bottom;
        Height = 0;
    }

    public Control Control => this;

    public void Show(IReadOnlyList<PlotLegendEntry> entries)
    {
        _entries = entries;
        FitHeight();
        Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        FitHeight();
    }

    private void FitHeight()
    {
        int rows = Rows(_entries.Count, Columns(ClientSize.Width, UiScale));
        int height = rows == 0 ? 0 : (int)Math.Round((rows * RowHeight + Above + Below) * UiScale);
        if (Height != height)
            Height = height;
    }

    private static int Columns(int width, float k) => Math.Max(1, (int)((width / k + ColumnGap) / (SmallestColumn + ColumnGap)));

    private static int Rows(int count, int columns) => Math.Min(MostRows, (count + columns - 1) / columns);

    protected override void Render(SKCanvas c, int width, int height, float k)
    {
        c.Clear(Bg);
        int columns = Columns(width, k), rows = Rows(_entries.Count, columns);
        if (rows == 0)
            return;

        // the columns that are used share the width; the edges stand below the title of the plot
        columns = Math.Min(columns, (_entries.Count + rows - 1) / rows);
        float left = 6 * k, room = Math.Min(LargestColumn * k, (width - 2 * left - (columns - 1) * ColumnGap * k) / columns);
        int cells = columns * rows, shown = _entries.Count <= cells ? _entries.Count : cells - 1;
        for (int i = 0; i < Math.Min(cells, _entries.Count); i++)
        {
            float x = left + i / rows * (room + ColumnGap * k), y = (Above + i % rows * RowHeight + RowHeight / 2f) * k, baseline = y + 4.2f * k;
            if (i >= shown)
            {
                Label(c, "+ " + (_entries.Count - shown) + " MORE", x + 32 * k, baseline, 12 * k, Dim);
                break;
            }

            PlotLegendEntry entry = _entries[i];
            var color = new SKColor(entry.Color.R, entry.Color.G, entry.Color.B);
            using (SKPaint thread = Fui.Stroke(color, 2 * k))
            {
                thread.StrokeCap = SKStrokeCap.Round;
                c.DrawLine(x + 1 * k, y, x + 21 * k, y, thread);
            }
            using (SKPaint bead = Fui.Fill(color))
                c.DrawCircle(x + 21 * k, y, 3 * k, bead);

            float right = x + room;
            if (entry.Value.Length > 0)
            {
                Label(c, entry.Value, right, baseline, 12 * k, Ink, ValueBold, SKTextAlign.Right);
                right -= Measure(entry.Value, 12 * k, ValueBold) + 12 * k;
            }
            float text = Label(c, Cut(entry.Sensor, right - x - 32 * k, 12 * k), x + 32 * k, baseline, 12 * k, Ink) + 9 * k;
            if (right - text > 40 * k)
                Label(c, Cut(entry.Hardware, right - text, 12 * k), text, baseline, 12 * k, Dim);
        }
    }

    private static string Cut(string text, float width, float size)
    {
        if (Measure(text, size) <= width)
            return text;
        int length = text.Length;
        while (length > 1 && Measure(text.Substring(0, length).TrimEnd() + "\u2026", size) > width)
            length--;
        return text.Substring(0, length).TrimEnd() + "\u2026";
    }
}
