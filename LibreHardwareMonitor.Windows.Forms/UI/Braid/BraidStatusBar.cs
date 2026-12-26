// K26K Hardware Monitor - status strip of the Braid main window.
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
using System.Globalization;
using System.Windows.Forms;
using LibreHardwareMonitor.Windows.Forms.Telemetry;
using LibreHardwareMonitor.Windows.Forms.UI.SciFi;
using LibreHardwareMonitor.Windows.Forms.UI.Themes;
using SkiaSharp;
using static LibreHardwareMonitor.Windows.Forms.UI.Braid.BraidDraw;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>Bottom strip of the Braid main window: session, headroom, interval, energy, web server and what the colors mean.</summary>
public sealed class BraidStatusBar : SkiaView
{
    public const int LogicalHeight = 32;

    private DashboardModel _model = new();

    public BraidStatusBar()
    {
        Dock = DockStyle.Bottom;
        Height = (int)(LogicalHeight * UiScale);
    }

    public DashboardModel Model
    {
        get => _model;
        set
        {
            _model = value ?? new DashboardModel();
            Invalidate();
        }
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Height = (int)(LogicalHeight * UiScale);
    }

    protected override void Render(SKCanvas c, int width, int height, float k)
    {
        GlowEnabled = BraidTheme.Glow;
        Draw(c, width, height, k, _model);
    }

    public static void Draw(SKCanvas c, int width, int height, float k, DashboardModel m)
    {
        c.Clear(Bg);
        CultureInfo culture = CultureInfo.CurrentCulture;
        float y = height / 2f + 4 * k;

        // from the right: the name of the computer, then the meaning of the colors
        float right = width - 18 * k;
        string machine = string.IsNullOrEmpty(m.Machine) ? "LOCAL" : m.Machine;
        Label(c, machine, right, y, 12 * k, Dim, Value, SKTextAlign.Right, 0.8f * k);
        right -= Measure(machine, 12 * k, Value, 0.8f * k) + 34 * k;

        // amber is a high load or a warm part, red is always heat
        var legend = new (string Of, string Label, SKColor Color)[] { ("LOAD", "NEARLY FULL", Warm), ("HEAT", "WARM", Warm), ("", "▲ HOT", Hot) };
        float legendWidth = 0;
        foreach (var item in legend)
            legendWidth += (item.Of == "" ? 0 : Measure(item.Of, 12 * k, Value, 0.9f * k) + 12 * k) + 25 * k + Measure(item.Label, 12 * k) + 18 * k;

        float web = m.WebServerOnline ? 1 : 0.5f;
        ThermalEntry nearest = m.Thermals.Count > 0 ? m.Thermals[0] : null;
        double reserve = nearest == null ? 0 : (nearest.Limit - nearest.Temp) * (m.Fahrenheit ? 1.8 : 1);
        string part = nearest == null ? "" : BraidFacts.ShortPart(nearest.Name), degrees = m.Fahrenheit ? " °F " : " K ";
        // another part can be the nearest one in the next reading: its name has room already, so nothing behind it moves
        string widest = part;
        foreach (ThermalEntry t in m.Thermals)
        {
            string other = BraidFacts.ShortPart(t.Name);
            if (other.Length > widest.Length)
                widest = other;
        }
        var items = new (string Name, string Value, string Room, SKColor Color)[]
        {
            ("SESSION", Fui.Duration(m.SessionSeconds), "", Ink),
            ("HEADROOM", nearest == null ? "n/a" : Whole(reserve, culture) + degrees + part, nearest == null ? "" : "00" + degrees + widest,
             nearest == null ? Dim : HeatColor(SystemMetrics.HeatShare(nearest.Temp, nearest.Limit), Ink)),
            ("INTERVAL", (m.UpdateIntervalMs / 1000.0).ToString("0.##", culture) + " s", "", Ink),
            ("ENERGY", (m.OtherPowerEstimated ? "≈ " : "") + m.SessionEnergyWh.ToString("0.0", culture) + " Wh", "", Ink),
            ("WEB", m.WebServerOnline ? Address(m.WebServer) : "off", "", web < 1 ? Dim : Ink)
        };
        float x = 18 * k;
        foreach (var item in items)
        {
            float w = Measure(item.Name, 12 * k, Value, 0.9f * k) + 8 * k + Measure(item.Value, 12.5f * k, ValueMedium);
            if (x + w > right)
                return;
            x = Label(c, item.Name, x, y, 12 * k, Dim, Value, spacing: 0.9f * k) + 8 * k;
            float end = Label(c, item.Value, x, y, 12.5f * k, item.Color, ValueMedium);
            x = Math.Max(end, x + Measure(item.Room, 12.5f * k, ValueMedium)) + 28 * k;
        }

        if (right - legendWidth < x)
            return;
        x = right - legendWidth;
        foreach (var item in legend)
        {
            if (item.Of != "")
                x = Label(c, item.Of, x, y, 12 * k, Dim, Value, spacing: 0.9f * k) + 12 * k;
            using (SKPaint pen = Fui.Stroke(item.Color, 2 * k))
            {
                pen.StrokeCap = SKStrokeCap.Round;
                c.DrawLine(x, y - 4 * k, x + 16 * k, y - 4 * k, pen);
            }
            Glow(c, x + 16 * k, y - 4 * k, 9 * k, item.Color, 0.7f);
            x = Label(c, item.Label, x + 25 * k, y, 12 * k, Dim, Value) + 18 * k;
        }
    }

    private static string Address(string url)
    {
        const string http = "http://";
        return url.StartsWith(http, StringComparison.OrdinalIgnoreCase) ? url.Substring(http.Length) : url;
    }
}
