// K26K Hardware Monitor - header of the Braid main window.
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

/// <summary>What the header remembers from one reading to the next, so that its colors and units stand still while the values move a little.</summary>
internal sealed class BraidHeaderMemory
{
    private readonly bool[] _full = new bool[3];

    public BraidVerdict Verdict { get; } = new();
    public BraidRooms Rooms { get; } = new(5);

    /// <summary>The state whose color is shown, on its way to the goal: 0 nominal, 1 high load, 2 thermal limit.</summary>
    public float State { get; set; }
    public float Goal => Math.Max(0, Verdict.State);

    /// <summary>Takes a reading. Call it once for each of them.</summary>
    public void Read(DashboardModel m)
    {
        bool first = Verdict.State < 0;
        Verdict.Read(m);
        if (first)
            State = Goal;
        _full[0] = BraidMath.IsFull(m.CpuLoad, _full[0]);
        _full[1] = BraidMath.IsFull(m.GpuLoad, _full[1]);
        _full[2] = BraidMath.IsFull(m.MemoryLoad, _full[2]);
        Rooms.Next();
    }

    /// <summary>The load of a cell counts as busy: processor, graphics card, memory.</summary>
    public bool IsFull(int cell) => _full[cell];
}

/// <summary>
/// Header of the Braid main window: the name, the live values as threads with a bead, the state of the system and the
/// FANCY button. The threads of all devices close it at the bottom.
/// </summary>
public sealed class BraidHeader : SkiaView
{
    public const int LogicalHeight = 84;

    private const int WideCell = 146, NarrowCell = 134;

    private static SKImage _water;
    private static (int Width, int Height) _waterSize;

    private readonly BraidHeaderMemory _memory = new();
    private readonly Timer _fade = new() { Interval = 30 };
    private SKRect _button;
    private bool _hover;
    private float _lit;
    private DashboardModel _model = new();

    public event EventHandler FancyRequested;

    /// <summary>True on the FANCY button; the rest of the header moves the window like a title bar.</summary>
    public bool IsOnButton(System.Drawing.Point p) => _button.Contains(p.X, p.Y);

    public BraidHeader()
    {
        Dock = DockStyle.Top;
        Height = (int)(LogicalHeight * UiScale);
        _fade.Tick += (_, _) => Fade();
    }

    /// <summary>Reduced motion: the button and the color of the state change at once.</summary>
    public bool Still { get; set; }

    // the button lights up and the state takes its new color within a fifth of a second; the clock runs only for that time
    private void Fade()
    {
        float goal = _hover ? 1 : 0, state = _memory.Goal, step = Still ? 2 : 0.16f;
        _lit = Follow(_lit, goal, step);
        _memory.State = Follow(_memory.State, state, step);
        if (_lit == goal && _memory.State == state)
            _fade.Stop();
        Invalidate();
    }

    private static float Follow(float now, float goal, float step) => goal > now ? Math.Min(goal, now + step) : Math.Max(goal, now - step);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _fade.Dispose();
        base.Dispose(disposing);
    }

    public DashboardModel Model
    {
        get => _model;
        set
        {
            _model = value ?? new DashboardModel();
            _memory.Read(_model);
            if (_memory.State != _memory.Goal)
                _fade.Start();
            Invalidate();
        }
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Height = (int)(LogicalHeight * UiScale);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool hover = _button.Contains(e.X, e.Y);
        if (hover != _hover)
        {
            _hover = hover;
            Cursor = hover ? Cursors.Hand : Cursors.Default;
            _fade.Start();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover)
        {
            _hover = false;
            _fade.Start();
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left && _button.Contains(e.X, e.Y))
            FancyRequested?.Invoke(this, EventArgs.Empty);
    }

    protected override void Render(SKCanvas c, int width, int height, float k)
    {
        GlowEnabled = BraidTheme.Glow;
        Draw(c, width, height, k, _model, _memory, _lit, out _button);
    }

    /// <summary>Static so that the snapshot renderer can draw the header without a window.</summary>
    /// <param name="lit">0 = the button is at rest, 1 = the pointer is on it.</param>
    internal static void Draw(SKCanvas c, int width, int height, float k, DashboardModel m, BraidHeaderMemory memory, float lit, out SKRect button)
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        c.Clear(Bg);
        DrawWater(c, width, height, k);

        // ---------- the threads of all devices along the lower edge ----------
        Twist(c, new SKPoint(0, height - 7 * k), new SKPoint(width, height - 7 * k), 3.4f * k, 92 * k, Devices, 1.25f * k, 0.7f);

        // ---------- name ----------
        Mark(c, 18 * k, 30 * k, 44 * k, 8 * k, 2.1f * k);
        float nameX = 74 * k;
        float nameRight = Label(c, "K26K", nameX, 34 * k, 25 * k, Ink, Head, spacing: 2.4f * k);
        nameRight = Math.Max(nameRight, Label(c, "HARDWARE MONITOR", nameX, 52 * k, 12 * k, Dim, Value, spacing: 0.6f * k));

        // ---------- button: the threads of the lower edge, closed into a loop ----------
        button = new SKRect(width - 138 * k, 17 * k, width - 18 * k, 57 * k);
        DrawButton(c, button, k, lit);

        // From the right: clock, state, then as many values as fit. The clock makes room first.
        float left = nameRight + 34 * k, step = WideCell * k;
        float clockWidth = Math.Max(DigitsWidth(m.Clock, 17 * k), Measure(m.Date, 12 * k)) + 36 * k;
        float stateWidth = (25 + 8) * 2 * k + Measure("THERMAL LIMIT", 13 * k, ValueBold, 0.6f * k) + 30 * k;
        float right = button.Left - 36 * k;
        bool clock = right - clockWidth - stateWidth - left >= 3 * step - 30 * k;
        if (clock)
        {
            Digits(c, m.Clock, right, 32 * k, 17 * k, Ink);
            Label(c, m.Date, right, 52 * k, 12 * k, Dim, Value, SKTextAlign.Right);
            right -= clockWidth;
        }
        if (right - stateWidth < left)
            return;
        DrawState(c, right - stateWidth + 33 * k, 38 * k, k, m, memory, stateWidth - 80 * k, culture);
        DrawValues(c, left, right - stateWidth - 6 * k, k, m, memory, culture);
    }

    // The stress index is a ring of the net of the Fancy view, the state stands next to it, and while it is not nominal also the reason.
    private static void DrawState(SKCanvas c, float x, float y, float k, DashboardModel m, BraidHeaderMemory memory, float room, CultureInfo culture)
    {
        int state = memory.Verdict.State;
        float warm = Math.Min(1, memory.State), hot = Math.Max(0, memory.State - 1);
        SKColor color = Fui.Mix(Fui.Mix(Mint, Warm, warm), Hot, hot);
        Glow(c, x, y, 37 * k, color, 0.10f);
        BraidHeaderRing.Draw(c, x, y, k, m.Stress / 100, color,
                             Fui.Mix(Fui.Mix(BraidMaterial.Deep[BraidFacts.Fans], BraidMaterial.DeepWarm, warm), BraidMaterial.DeepHot, hot));
        Label(c, m.Stress.ToString("0", culture), x, y + 6 * k, 17 * k, Ink, Head, SKTextAlign.Center);
        string cause = state <= 0 ? "" : Cause(m, memory.Verdict);
        bool both = cause != "" && Measure("STRESS, " + cause, 12 * k) <= room;
        Label(c, cause == "" ? "STRESS" : both ? "STRESS, " + cause : cause, x + 40 * k, 32 * k, 12 * k, Dim, Value, spacing: cause == "" ? 1.2f * k : 0);
        Label(c, state == 2 ? "THERMAL LIMIT" : state == 1 ? "HIGH LOAD" : "NOMINAL", x + 40 * k, 52 * k, 13 * k, color, ValueBold, spacing: 0.6f * k);
    }

    /// <summary>What sets the index at this moment, "GPU LOAD" or "CPU HEAT".</summary>
    private static string Cause(DashboardModel m, BraidVerdict verdict) => BraidVerdict.Part(verdict.Reason) switch
    {
        1 => (m.Thermals.Count == 0 ? "" : BraidFacts.ShortPart(m.Thermals[0].Name) + " ") + "HEAT",
        2 => "MEMORY",
        3 => "FANS",
        _ => (verdict.LoadOfGpu ? "GPU" : "CPU") + " LOAD"
    };

    private static void DrawWater(SKCanvas c, int width, int height, float k)
    {
        if (_water == null || _waterSize != (width, height))
        {
            _water?.Dispose();
            _water = BraidWater.Net(width, height, 92 * k, new SKColor(104, 78, 158), 0.26f);
            _waterSize = (width, height);
        }
        // fades in below the menu row and out towards the tree, so the three parts are one surface
        c.SaveLayer();
        c.DrawImage(_water, 0, 0);
        using (var mask = new SKPaint
               {
                   BlendMode = SKBlendMode.DstIn,
                   Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, height),
                                                          new[] { SKColors.White.WithAlpha(0f), SKColors.White, SKColors.White, SKColors.White.WithAlpha(0f) },
                                                          new[] { 0f, 0.38f, 0.62f, 1f }, SKShaderTileMode.Clamp)
               })
            c.DrawRect(0, 0, width, height, mask);
        c.Restore();
    }

    private static readonly SKColor NetworkLine = Fui.Hex("#5CCFE0");

    private static void DrawButton(SKCanvas c, SKRect button, float k, float lit)
    {
        Glow(c, button.MidX, button.MidY, 80 * k, Cpu, 0.07f + 0.33f * lit);
        using var outline = new SKPath();
        float radius = button.Height / 2;
        outline.AddRoundRect(button, radius, radius);
        if (lit > 0)
        {
            using SKPaint fill = Fui.Fill(Cpu.WithAlpha(0.14f * lit));
            c.DrawPath(outline, fill);
        }
        TwistAlong(c, outline, 2.6f * k, 9, new[] { Fui.Mix(CpuLine, White, lit), Fui.Mix(GpuLine, Gpu, lit), Fui.Mix(NetworkLine, Network, lit) }, k, lit);
        Label(c, "FANCY", button.MidX + 1 * k, button.MidY + 5.3f * k, 15 * k, Fui.Mix(Ink, White, lit), Head, SKTextAlign.Center, 2.2f * k);
    }

    private static void DrawValues(SKCanvas c, float left, float right, float k, DashboardModel m, BraidHeaderMemory memory, CultureInfo culture)
    {
        string used = double.IsNaN(m.MemoryUsedGb) ? "" : m.MemoryUsedGb.ToString(m.MemoryUsedGb < 99.95 ? "0.0" : "0", culture) + " GB";
        // without the sensor of the processor the sum is only a part of the whole
        string sum = double.IsNaN(m.CpuPower) || double.IsNaN(m.GpuPower) && m.GpuName != "" ? "PART" : m.OtherPowerEstimated ? "EST" : "";
        // both directions together, like the number and the strand of the Fancy view
        SplitUnit(SystemMetrics.Rate(m.NetDown + m.NetUp), out string rates, out string ratesUnit);
        SplitUnit(Fui.Watts(m.TotalPower), out string watts, out string wattsUnit);
        double cpuHeat = SystemMetrics.HeatShare(m.CpuTemp, m.CpuTempLimit), gpuHeat = SystemMetrics.HeatShare(m.GpuTemp, m.GpuTempLimit);
        var cells = new (string Name, string Value, string Unit, string Sub, SKColor Color, SKColor SubColor)[]
        {
            ("CPU", Number(m.CpuLoad, culture), "%", Temperature(m.CpuTemp, m.Fahrenheit, culture), Cpu, double.IsNaN(m.CpuTemp) ? Faint : HeatColor(cpuHeat, Dim)),
            ("GPU", Number(m.GpuLoad, culture), "%", m.GpuName == "" ? "" : Temperature(m.GpuTemp, m.Fahrenheit, culture), Gpu, double.IsNaN(m.GpuTemp) ? Faint : HeatColor(gpuHeat, Dim)),
            ("MEMORY", Number(m.MemoryLoad, culture), "%", used, Memory, Dim),
            ("POWER", watts, wattsUnit, sum, Other, Dim),
            ("NETWORK", rates, ratesUnit, "", Network, Dim)
        };
        // the same scale as the strand of the Fancy view: 1 KB/s to 125 MB/s, logarithmic
        double rate = m.Tiles.Find(t => t.Kind == "net")?.Load ?? 0;

        // the cells move together a little before one is left out from the right
        int count = Math.Min(cells.Length, (int)((right - left) / (NarrowCell * k)));
        float step = count == 0 ? 0 : Math.Min(WideCell * k, (right - left) / count);
        for (int i = 0; i < count; i++)
        {
            var cell = cells[i];
            // the last thread needs no gap behind it and carries the longest words
            float x = left + i * step, end = i == cells.Length - 1 ? Math.Min(right, x + 152 * k) : x + step - 32 * k, y = 61 * k;
            Label(c, cell.Name, x, 20 * k, 12 * k, cell.Color, ValueBold, spacing: 1.2f * k);
            bool reads = cell.Value != "-";
            Label(c, reads ? cell.Value : "n/a", x, 47 * k, (reads ? 25 : 17) * k, reads ? Ink : Dim, reads ? Head : HeadLight);
            float e = Label(c, reads ? cell.Unit : "", x + memory.Rooms.Of(i, cell.Value, 25 * k) + 5 * k, 47 * k, 12 * k, Dim, Value);
            if (e + 7 * k + Measure(cell.Sub, 12 * k) <= end + 1)
                Label(c, cell.Sub, end, 47 * k, 12 * k, cell.SubColor, Value, SKTextAlign.Right);
            switch (cell.Name)
            {
                case "CPU":
                    Bead(c, x, end, y, m.CpuLoad / 100, memory.IsFull(0) ? Warm : Cpu, k);
                    break;
                case "GPU":
                    Bead(c, x, end, y, m.GpuLoad / 100, memory.IsFull(1) ? Warm : Gpu, k);
                    break;
                case "MEMORY":
                    Bead(c, x, end, y, m.MemoryLoad / 100, memory.IsFull(2) ? Warm : Memory, k);
                    break;
                // a sum has no end of its scale: its thread shows what it is made of
                case "POWER":
                    Split(c, x, end, y, new[] { (Real(m.CpuPower), Cpu, false), (Real(m.GpuPower), Gpu, false), (Real(m.OtherPower), Other, m.OtherPowerEstimated) }, k);
                    break;
                default:
                    Bead(c, x, end, y, rate / 100, Network, k);
                    break;
            }
        }
    }

    private static double Real(double v) => double.IsNaN(v) ? 0 : v;

    private static string Number(double v, CultureInfo culture) => double.IsNaN(v) ? "-" : v.ToString("0", culture);

    private static string Temperature(double celsius, bool fahrenheit, CultureInfo culture) =>
        (double.IsNaN(celsius) ? "n/a" : (fahrenheit ? celsius * 1.8 + 32 : celsius).ToString("0", culture)) + (fahrenheit ? " °F" : " °C");

    private static void SplitUnit(string text, out string value, out string unit)
    {
        int i = text.LastIndexOf(' ');
        value = i < 0 ? text : text.Substring(0, i);
        unit = i < 0 ? "" : text.Substring(i + 1);
    }
}
