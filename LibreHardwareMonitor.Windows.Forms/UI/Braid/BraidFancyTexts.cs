// K26K Hardware Monitor - words, numbers and meters of the Braid dashboard.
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
using System.Linq;
using LibreHardwareMonitor.Windows.Forms.Telemetry;
using LibreHardwareMonitor.Windows.Forms.UI.Fancy;
using LibreHardwareMonitor.Windows.Forms.UI.SciFi;
using SkiaSharp;
using static LibreHardwareMonitor.Windows.Forms.UI.Braid.BraidDraw;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// Everything in the Braid dashboard that can be read: headings, numbers, meters and the last line. Each part is a list of texts
/// and shapes for the values it gets, <see cref="BraidScreen"/> draws those that have changed.
/// </summary>
internal sealed class BraidFancyTexts
{
    // the type scale: labels, names, parts, devices and sums, the index
    private const float Label = 13, Note = 12, Name = 20, PartSize = 28, SumSize = 40, IndexSize = 124;
    private static readonly string[] Heads = { "CPU", "GPU", "MEMORY", "FANS", "DRIVES", "NETWORK" };
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private readonly BraidLayout _l;
    private readonly BraidNet _net;
    private readonly List<BraidPart> _parts = new();
    // the small sizes as they are drawn: never too small to read
    private readonly float _label, _note, _line;

    // the cells of Rooms: the sum, its three parts, the energy, the distance to the limit, the four parts of the index
    private const int SumRoom = 0, PowerRoom = 1, EnergyRoom = 4, DistanceRoom = 5, IndexRoom = 6;

    public BraidFancyTexts(BraidLayout layout, BraidNet net)
    {
        _l = layout;
        _net = net;
        _label = layout.Letter(Label);
        _note = layout.Letter(Note);
        _line = Math.Max(19, _label * 1.32f);
        Arrange();
        Divide();
        Parts = _parts.ToArray();
    }

    public BraidPart[] Parts { get; }

    /// <summary>Keeps what stands behind a number in its place.</summary>
    public BraidRooms Rooms { get; } = new(10);

    // ---------- what the parts show ----------

    /// <summary>The values on their way to the new reading, and the same in the order of the strands.</summary>
    public DashboardModel Values { get; set; } = new();
    public BraidFacts Facts { get; set; }
    /// <summary>The new reading they are on their way to.</summary>
    public DashboardModel Goal { get; set; } = new();
    public BraidFacts GoalFacts { get; set; }
    /// <summary>The reading whose words are shown: the old one in the first half of the way.</summary>
    public DashboardModel Words { get; set; } = new();
    /// <summary>How far the numbers have counted up at the start.</summary>
    public double Up { get; set; } = 1;
    public FancyOptions Options { get; set; }
    /// <summary>Size of the window buttons compared with their size at 96 DPI.</summary>
    public float ButtonScale { get; set; } = 1;
    /// <summary>The state in the picture, and its color.</summary>
    public int State { get; set; }
    public SKColor StateColor { get; set; } = Mint;
    /// <summary>The numbers of the ring and the reason, see <see cref="BraidAct"/>.</summary>
    public double IndexShown { get; set; }
    public double[] Shares { get; set; } = new double[4];
    public int Reason { get; set; } = -1;
    /// <summary>The memory counts as busy.</summary>
    public bool MemoryFull { get; set; }
    /// <summary>Whose load and whose heat the numbers of the index are.</summary>
    public bool LoadOfGpu { get; set; }
    public string HeatOf { get; set; } = "";
    /// <summary>The distance to the nearest limit, and how much of the way there is done. It glides also when another part has become the nearest.</summary>
    public (double Kelvin, double Heat) Reserve { get; set; }
    /// <summary>The strongest device of the bundle or -1, and who has joined it.</summary>
    public int Lead { get; set; } = -1;
    public bool[] Joined { get; } = new bool[BraidAct.Strands];
    /// <summary>Watts of a cord with full width.</summary>
    public double WattTop { get; set; } = 300;
    /// <summary>1 = the rule of the ring is written below it, 0 = only the reason stands there.</summary>
    public double Explained { get; set; } = 1;
    /// <summary>Rings that are shown in amber, and how many threads of the processor count as busy.</summary>
    public bool[] Busy { get; set; } = Array.Empty<bool>();
    public int BusyThreads { get; set; }
    /// <summary>Seconds without a new reading, 0 = readings arrive as usual.</summary>
    public int Silent { get; set; }

    /// <summary>Areas for the mouse, in pixels.</summary>
    public (WindowButton Kind, SKRect Rect)[] Buttons { get; private set; } = Array.Empty<(WindowButton, SKRect)>();
    public SKRect Exit { get; private set; }

    /// <summary>Upper ends of the scales of the two curves.</summary>
    public double ActivityTop => Scale(Math.Max(Highest(Words.CpuHistory), Highest(Words.GpuHistory)), 10, 25, 50, 100);
    public double PowerTop => Scale(Highest(Words.PowerHistory), 25, 50, 100, 150, 200, 300, 400, 500, 750, 1000, 1500, 2000);

    private static double Highest(double[] values) => values.Length == 0 ? 0 : values.Max();

    private static double Scale(double highest, params double[] ends)
    {
        foreach (double end in ends)
        {
            if (highest <= end)
                return end;
        }
        return Math.Ceiling(highest / 1000) * 1000;
    }

    // ---------- the parts and their places ----------

    private void Add(float left, float top, float right, float bottom, int zone, double delay, Action<BraidSheet> build) =>
        _parts.Add(new BraidPart(_l.Pixels(new SKRect(left, top, right, bottom)), zone, delay, build));

    private void Arrange()
    {
        BraidLayout l = _l;
        float ringX = l.RingX, ringY = l.RingY, column = l.Column, tray = l.Tray, wide = l.Width;
        Add(0, 0, wide, 58, BraidAct.Zone.Top, 0, TopStrip);
        Add(0, 62, wide, 95, BraidAct.Zone.Net, 0, NetTitle);
        if (_net.Rows < 4)
        {
            float reach = 23 * _net.Size;
            for (int i = 0; i < _net.Count; i++)
            {
                int ring = i;
                SKPoint at = _net[i];
                Add(at.X - reach, at.Y - 14 * _net.Size, at.X + reach, at.Y + 13 * _net.Size, BraidAct.Zone.Net, 0, s => RingLoad(s, ring));
                if (_net.Rows == 1)
                    Add(at.X - 26, at.Y + 41, at.X + 26, at.Y + _net.NameAt + 5, BraidAct.Zone.Net, 0, s => RingName(s, ring));
            }
        }

        Add(0, 268, l.RingX - 60, 298, BraidAct.Zone.Device, 0, DevicesTitle);
        // below the network one more line says how its strand is scaled, if there is room for it
        float extra = NoteLine;
        bool explained = l.Floor - extra >= 16;
        for (int i = 0; i < BraidAct.Strands; i++)
        {
            int device = i;
            float y = l.Lane(i), half = l.LaneStep / 2, below = i < 5 ? y + half - 1 : explained ? extra - _note * 0.8f - 2 : l.Floor - 7;
            double delay = i / 2 * 0.05;
            Add(0, y - Math.Min(half, 34), NamesEnd, Math.Min(below, y + 40), BraidAct.Zone.Device + i, delay, s => DeviceName(s, device));
            // the unit of a number without % stands below it
            Add(NamesEnd + 1, y - 24, BraidLayout.Root, Math.Min(i < 5 ? y + l.LaneStep - 25 : below, y + Math.Max(38, 23 + 1.15f * _note)), BraidAct.Zone.Device + i, delay, s => DeviceLoad(s, device));
        }
        if (explained)
            Add(0, extra - _note * 0.8f - 1, l.RingX - 300, extra + 6, BraidAct.Zone.Device + 5, 0, NetworkNote);

        // the four parts of the index around the ring, the index in it, the reason below it
        float under = Math.Max(10, PartGap / 2 - 2 + 0.22f * _note);
        Add(ringX - 380, ringY - 194, ringX - 160, ringY - 160 + under, BraidAct.Zone.Index, 0.1, s => IndexPart(s, 3));
        Add(ringX + 160, ringY - 194, ringX + 380, ringY - 160 + under, BraidAct.Zone.Index, 0.1, s => IndexPart(s, 0));
        Add(ringX - 380, ringY + 144, ringX - 160, ringY + 180 + under, BraidAct.Zone.Index, 0.1, s => IndexPart(s, 2));
        Add(ringX + 131, ringY + 164, ringX + 380, ringY + 198 + under, BraidAct.Zone.Index, 0.1, s => IndexPart(s, 1));
        Add(ringX - 100, ringY - 86, ringX + 100, ringY - 61, BraidAct.Zone.Index, 0, s => s.Text("STRESS", ringX + 1.5f, ringY - 68, l.Letter(15), Dim, ValueMedium, SKTextAlign.Center, 3));
        Add(ringX - 124, ringY - 60, ringX + 124, ringY + 54, BraidAct.Zone.Index, 0.1, Index);
        Add(ringX - 118, ringY + 60, ringX + 118, ringY + 88, BraidAct.Zone.Index, 0.1, StateName);
        Add(ringX - 300, l.Floor - 52, ringX + 300, l.Floor - 7, BraidAct.Zone.Index, 0.1, ReasonLines);

        Add(column - 6, 268, wide, 298, BraidAct.Zone.Energy, 0, s => Title(s, "ENERGY", WattTop > 300 ? "FULL WIDTH = " + WattTop.ToString("0", Culture) + " W" : "STRAND WIDTH = WATTS", column, 288, l.Right));
        Add(column - 6, l.Lane(0) - 30, wide, l.Lane(0) + 42, BraidAct.Zone.Energy, 0.15, Total);
        for (int j = 0; j < BraidAct.Plies; j++)
        {
            int ply = j;
            float y = ringY + (j - 1) * BraidLayout.Fork;
            Add(column - 6, y - 24, wide, y + 50, BraidAct.Zone.Energy, 0.15, s => PowerOf(s, ply));
        }
        Add(column - 6, l.Lane(5) - 34, wide, l.Lane(5) + 48, BraidAct.Zone.Energy, 0.15, SessionEnergy);

        Add(0, l.Floor - 6, wide, l.Floor + 6, BraidAct.Zone.Tray, 0, FloorLine);
        float next = l.ActivityLeft - 14;
        Add(0, tray - 20, next, tray + 10, BraidAct.Zone.Tray, 0, ThermalsTitle);
        for (int k = 0; k < 4; k++)
        {
            int row = k;
            float y = ThermalRow(k);
            Add(0, y - 15, next, y + 15, BraidAct.Zone.Tray, 0.1, s => Thermal(s, row));
        }
        Add(next + 1, tray - 20, l.PowerLeft - 15, tray + 10, BraidAct.Zone.Tray, 0, s => Title(s, "ACTIVITY", Measured("%", ActivityTop) + Window, l.ActivityLeft, tray, l.Activity.Right));
        Add(next + 1, tray + 12, l.Activity.Right + 3, l.Activity.Bottom + 12, BraidAct.Zone.Tray, 0, s => Grid(s, l.Activity, ActivityTop, "%"));
        Add(l.Activity.Right + 4, tray + 12, l.PowerLeft - 17, l.Activity.Bottom + 12, BraidAct.Zone.Tray, 0.1, ActivityNames);
        Add(l.PowerLeft - 14, tray - 20, column - 7, tray + 10, BraidAct.Zone.Tray, 0, s => Title(s, "POWER", Measured("W", PowerTop) + Window, l.PowerLeft, tray, column - 20));
        Add(l.PowerLeft - 16, tray + 12, l.Power.Right + 3, l.Power.Bottom + 12, BraidAct.Zone.Tray, 0, s => Grid(s, l.Power, PowerTop, "W"));
        Add(l.Power.Right + 4, tray + 12, column - 7, l.Power.Bottom + 12, BraidAct.Zone.Tray, 0.1, PowerNames);
        Add(column - 6, tray - 20, wide, tray + 10, BraidAct.Zone.Tray, 0, s => Title(s, "HEADROOM", "HOTTEST FOR ITS LIMIT", column, tray, l.Right));
        Add(column - 6, tray + 14, wide, l.Base - 24, BraidAct.Zone.Tray, 0.1, Headroom);
        Add(0, l.Base - 20, wide, l.Height, BraidAct.Zone.Tray, 0, LastLine);
    }

    // where the soft edges of two neighbors meet they are divided in the middle, so no part clears what another one has drawn
    private void Divide()
    {
        for (int i = 0; i < _parts.Count; i++)
        {
            for (int j = i + 1; j < _parts.Count; j++)
            {
                SKRectI a = _parts[i].Area, b = _parts[j].Area;
                int left = Math.Max(a.Left, b.Left), right = Math.Min(a.Right, b.Right), top = Math.Max(a.Top, b.Top), bottom = Math.Min(a.Bottom, b.Bottom);
                if (left >= right || top >= bottom)
                    continue;
                if (right - left < bottom - top)
                {
                    if (a.Left <= b.Left)
                        a.Right = b.Left = (left + right) / 2;
                    else
                        b.Right = a.Left = (left + right) / 2;
                }
                else if (a.Top <= b.Top)
                    a.Bottom = b.Top = (top + bottom) / 2;
                else
                    b.Bottom = a.Top = (top + bottom) / 2;
                _parts[i].Area = a;
                _parts[j].Area = b;
            }
        }
    }

    // where the names of the devices end and their big numbers begin
    private const float NamesEnd = 211;

    private float ThermalRow(int row) => _l.Tray + 35 + row * Math.Min(38, (_l.Base - 41 - _l.Tray - 35) / 3.05f);

    // ---------- numbers and small helpers ----------

    private static CultureInfo Culture => CultureInfo.CurrentCulture;

    /// <summary>A value, counting up at the start.</summary>
    private string N(double v, string format = "0") => double.IsNaN(v) ? "n/a" : (v * Up).ToString(format, Culture);

    private bool Fahrenheit => Words.Fahrenheit;
    private string Degree => Fahrenheit ? "°F" : "°C";
    private double InUnit(double celsius) => Fahrenheit ? celsius * 1.8 + 32 : celsius;
    private string Temperature(double celsius) => double.IsNaN(celsius) ? "n/a" : N(InUnit(celsius)) + " " + Degree;
    private string LimitOf(double celsius) => InUnit(celsius).ToString("0", Culture);
    /// <summary>A distance between two temperatures.</summary>
    private string Distance(double kelvin) => N(Fahrenheit ? kelvin * 1.8 : kelvin);
    private string DistanceUnit => Fahrenheit ? "°F" : "K";

    private static double Real(double v) => double.IsNaN(v) ? 0 : v;

    private void Rate(double bytes, out string value, out string unit)
    {
        string text = double.IsNaN(bytes) ? "n/a" : SystemMetrics.Rate(bytes * Up);
        int gap = text.LastIndexOf(' ');
        value = gap < 0 ? text : text.Substring(0, gap);
        unit = gap < 0 ? "" : text.Substring(gap + 1);
    }

    private string Rate(double bytes) => double.IsNaN(bytes) ? "n/a" : SystemMetrics.Rate(bytes * Up);

    /// <summary>The first of the texts that fits, the last one is cut if it has to be.</summary>
    private static string Fit(float room, float size, string weight, params string[] texts)
    {
        foreach (string text in texts)
        {
            if (Measure(text, size, weight) <= room)
                return text;
        }
        string last = texts[texts.Length - 1];
        while (last.Length > 1 && Measure(last + "…", size, weight) > room)
            last = last.Substring(0, last.Length - 1).TrimEnd();
        return last + "…";
    }

    /// <summary>A heading: the first word in mint, then what it shows; at the right a summary. What has no room is left out.</summary>
    private void Title(BraidSheet s, string head, string about, float x, float y, float right, string summary = null)
    {
        float end = s.Text(head, x, y, _l.Letter(14), Mint, ValueBold, spacing: 1.8f);
        if (summary != null)
        {
            float width = Measure(summary, _label, Value, 0.6f);
            if (end + 24 + width <= right)
            {
                s.Text(summary, right, y, _label, Dim, Value, SKTextAlign.Right, 0.6f);
                right -= width + 24;
            }
        }
        if (about != null && end + 16 + Measure(about, _label, Value, 1) <= right)
            s.Text(about, end + 16, y, _label, Dim, Value, spacing: 1);
    }

    /// <summary>A number with a sign before and a unit behind it, left aligned. Returns the end.</summary>
    /// <param name="room">The cell of <see cref="Rooms"/> for this number.</param>
    /// <param name="goal">The number it is counting to.</param>
    private float Amount(BraidSheet s, int room, string sign, string number, string goal, string unit, float x, float y, float size, SKColor color)
    {
        if (sign.Length > 0)
            x = s.Text(sign, x, y, size, color, Head) + size * 0.14f;
        s.Text(number, x, y, size, color, Head);
        x += Rooms.Of(room, number, size, goal);
        return unit.Length == 0 ? x : s.Text(unit, x + size * 0.2f, y, size, color, Head);
    }

    private static string SystemName(string name)
    {
        foreach (string maker in new[] { "NVIDIA GeForce ", "NVIDIA ", "AMD Radeon ", "AMD ", "Intel(R) Core(TM) ", "Intel(R) ", "Intel " })
        {
            if (name.StartsWith(maker, StringComparison.OrdinalIgnoreCase))
                return name.Substring(maker.Length);
        }
        return name;
    }

    /// <summary>The model without its family: "Threadripper PRO 7995WX" for a "Ryzen Threadripper PRO 7995WX".</summary>
    private static string Model(string name)
    {
        name = SystemName(name);
        int family = name.IndexOf(' ');
        return family > 0 && family < name.Length - 6 ? name.Substring(family + 1) : name;
    }

    /// <summary>A drive without the words that many of them share, so two models stay different in a short name.</summary>
    private static string PartName(string name)
    {
        if (name.StartsWith("Drive ", StringComparison.Ordinal))
            name = name.Substring(6);
        foreach (string maker in new[] { "Samsung ", "SSD ", "WDC ", "WD ", "Western Digital ", "Seagate ", "TOSHIBA ", "KINGSTON ", "Crucial ", "SanDisk ", "INTEL ", "HGST ", "Hitachi " })
        {
            if (name.StartsWith(maker, StringComparison.OrdinalIgnoreCase) && name.Length - maker.Length >= 6)
                name = name.Substring(maker.Length);
        }
        return name;
    }

    private static string Span(double seconds) =>
        seconds < 90 ? seconds.ToString("0", Culture) + " s" : seconds < 5400 ? (seconds / 60).ToString("0", Culture) + " min" : (seconds / 3600).ToString("0.0", Culture) + " h";

    // ---------- the first line ----------

    private void TopStrip(BraidSheet s)
    {
        s.Shape(1, Ink, c => Mark(c, 40, 25, 42, 7.5f, 2.1f));
        float x = s.Text("K26K", 98, 32, Name, Ink, Head, spacing: 2) + 12;
        x = s.Text("BRAID", x, 32, Name, Mint, HeadLight, spacing: 3) + 44;

        float right = WindowButtons(s);
        right = s.Digits(Words.Clock, right, 32, Name, Ink) - 16;
        s.Text(Words.Date, right, 31, _label, Dim, Value, SKTextAlign.Right);
        right -= Measure(Words.Date, _label) + 34;

        var items = new (string Name, string Value, SKColor Color)[]
        {
            ("NODE", Words.Machine, Ink), ("SESSION", Fui.Duration(Words.SessionSeconds), Ink), ("SENSORS", Words.SensorCount.ToString(Culture), Ink),
            ("WEB", Words.WebServerOnline ? Words.WebServer.Replace("http://", "") : "OFF", Words.WebServerOnline ? Ink : Dim)
        };
        foreach (var item in items)
        {
            if (string.IsNullOrEmpty(item.Value))
                continue;
            if (x + Measure(item.Name, _label, Value, 1.2f) + 9 + Measure(item.Value, _label, ValueMedium) > right)
                break;
            x = s.Text(item.Name, x, 31, _label, Dim, Value, spacing: 1.2f) + 9;
            x = s.Text(item.Value, x, 31, _label, item.Color, ValueMedium) + 34;
        }
    }

    /// <summary>The own window buttons. Returns the right edge of what stands before them.</summary>
    private float WindowButtons(BraidSheet s)
    {
        if (!Options.CaptionButtons)
        {
            Buttons = Array.Empty<(WindowButton, SKRect)>();
            return _l.Right;
        }
        WindowButton[] kinds = Options.CaptionMaximize
            ? new[] { WindowButton.Close, WindowButton.Maximize, WindowButton.Minimize }
            : new[] { WindowButton.Close, WindowButton.Minimize };
        float scale = (float)_l.Scale, k = Math.Max(1, ButtonScale / scale), wide = 48 * k, high = Math.Min(50, 36 * k), right = _l.Width - 27;
        var rects = new (WindowButton, SKRect)[kinds.Length];
        for (int i = 0; i < kinds.Length; i++, right -= wide)
        {
            WindowButton kind = kinds[i];
            var area = new SKRect(right - wide, 26 - high / 2, right, 26 + high / 2);
            bool hot = Options.CaptionHover == kind, pressed = hot && Options.CaptionPressed, active = Options.WindowActive, maximized = Options.Maximized;
            s.Shape(BraidSheet.Key((int)kind, hot ? 1 : 0, pressed ? 1 : 0, active ? 1 : 0, maximized ? 1 : 0, area.Left, k), Ink,
                    c => CaptionChrome.Draw(c, area, kind, maximized, hot, pressed, active, Caption, k));
            rects[i] = (kind, new SKRect(area.Left * scale, area.Top * scale, area.Right * scale, area.Bottom * scale));
        }
        Buttons = rects;
        return right - 37;
    }

    // ---------- the net of threads ----------

    private void NetTitle(BraidSheet s)
    {
        double[] loads = Words.CoreLoads;
        if (loads.Length == 0)
        {
            Title(s, "CORE NET", "n/a, THIS CPU HAS NO LOAD SENSOR PER THREAD", BraidLayout.Left, 88, _l.Right);
            return;
        }
        int peak = Array.IndexOf(loads, loads.Max());
        // the highest thread has the room of its longest name, so the words before it stand still
        string highest = "PEAK C" + (peak + 1) + " " + loads[peak].ToString("0", Culture) + " %", longest = "PEAK C" + loads.Length + " 100 %";
        string summary = loads.Length + " THREADS   " + (BusyThreads > 0 ? BusyThreads + " NEARLY FULL   " : "") + highest.PadLeft(longest.Length);
        // a processor with very many threads shows several of them in one ring
        int together = (loads.Length + _net.Count - 1) / Math.Max(1, _net.Count);
        Title(s, "CORE NET", together > 1 ? "LOAD PER " + together + " THREADS" : "LOAD PER THREAD", BraidLayout.Left, 88, _l.Right, summary);
    }

    private void RingLoad(BraidSheet s, int ring)
    {
        double load = _net.Of(Values.CoreLoads, ring);
        string text = N(load);
        SKPoint at = _net[ring];
        // threads at rest stay in the background
        double shown = Math.Min(12, Math.Round(load * Up));
        s.Text(text, at.X, at.Y + 7.2f * _net.Size, _net.Rows == 1 ? Name : 14.4f, Fui.Mix(Dim, Ink, (float)BraidMath.Soft(0, 12, shown)), Head, SKTextAlign.Center);
    }

    private void RingName(BraidSheet s, int ring)
    {
        bool busy = ring < Busy.Length && Busy[ring];
        s.Text("C" + (ring + 1).ToString(Invariant), _net[ring].X, _net[ring].Y + _net.NameAt, _note, busy ? Warm : Dim, busy ? ValueMedium : Value, SKTextAlign.Center, 0.6f);
    }

    // ---------- the devices ----------

    private void DevicesTitle(BraidSheet s) =>
        Title(s, "DEVICES", Lead >= 0 && Joined.Any(j => j) ? "STRAND WIDTH = LOAD, FROM 70 % THEY RUN TOGETHER" : "STRAND WIDTH = LOAD", BraidLayout.Left, 288, _l.RingX - 80);

    private const float NameRoom = NamesEnd - BraidLayout.Left - 4;

    private void DeviceName(BraidSheet s, int i)
    {
        DashboardModel m = Values;
        bool reads = Facts.HasLoad(i);
        // two lines: what it is, and its most important values; the second may be missing. Its longest form decides if there is room for it
        string about, first = "", second = "", longest = "";
        switch (i)
        {
            case BraidFacts.Cpu:
                about = m.CpuName == "" ? "no sensor" : Fit(NameRoom, _label, Value, SystemName(m.CpuName), Model(m.CpuName));
                first = Temperature(m.CpuTemp);
                second = double.IsNaN(m.CpuClock) ? "" : N(m.CpuClock / 1000, "0.00") + " GHz";
                break;
            case BraidFacts.Gpu:
                about = m.GpuName == "" ? Fit(NameRoom, _label, Value, "no graphics card", "none") : Fit(NameRoom, _label, Value, SystemName(m.GpuName), Model(m.GpuName));
                first = m.GpuName == "" ? "" : Temperature(m.GpuTemp);
                second = double.IsNaN(m.GpuMemoryLoad) ? "" : "VRAM " + N(m.GpuMemoryLoad) + " %";
                longest = "VRAM 00 %";
                break;
            case BraidFacts.Memory:
                string used = N(m.MemoryUsedGb, "0.0") + " of " + m.MemoryTotalGb.ToString("0", Culture) + " GB";
                about = double.IsNaN(m.MemoryUsedGb) ? "no sensor" : Fit(NameRoom, _label, Value, used + " in use", used);
                break;
            case BraidFacts.Fans:
                about = m.FanCount == 0 ? "no fan sensor" : m.FanCount == 1 ? "1 fan" : m.FanCount + " fans";
                first = double.IsNaN(m.FanAvgRpm) ? "" : Facts.FansCompared ? N(m.FanEffort) + " % of the fastest" : N(m.FanAvgRpm) + " RPM";
                break;
            case BraidFacts.Drives:
                about = m.DiskCount == 0 ? "no drive" : m.DiskCount == 1 ? "1 drive" : Fit(NameRoom, _label, Value, "busiest of " + m.DiskCount + " drives", "busiest of " + m.DiskCount, m.DiskCount + " drives");
                first = m.DiskCount == 0 || double.IsNaN(Facts.Temp[i]) ? "" : Temperature(Facts.Temp[i]);
                second = m.DiskCount == 0 ? "" : Rate(m.DiskRead + m.DiskWrite);
                longest = "000,0 MB/s";
                break;
            default:
                about = "↓ " + Rate(m.NetDown);
                first = "↑ " + Rate(m.NetUp);
                break;
        }

        double heat = Facts.Heat(i);
        SKColor warmth = HeatColor(heat, Ink);
        string word = heat >= SystemMetrics.HotShare ? "▲ HOT" : heat >= SystemMetrics.WarmShare ? "WARM" : i == BraidFacts.Memory && MemoryFull ? "NEARLY FULL" : Joined[i] ? "JOINS " + Heads[Math.Max(0, Lead)] : "";
        SKColor wordColor = heat >= SystemMetrics.WarmShare ? warmth : word == "NEARLY FULL" ? Warm : Fui.Mix(Dim, Devices[i], 0.7f);

        float left = BraidLayout.Left, y = _l.Lane(i) + 9, end = left + NameRoom;
        s.Text(Heads[i], left, y - _line, Name, reads ? Devices[i] : Dim, Head, spacing: 1.6f);
        s.Text(about, left, y, _label, i == BraidFacts.Network && reads ? Ink : Dim, i == BraidFacts.Network && reads ? ValueMedium : Value);
        if (first != "")
            left = s.Text(first, left, y + _line, _label, first == "n/a" ? Dim : i == BraidFacts.Network ? Ink : warmth, ValueMedium) + 13;
        // the word is more important than the second value
        float wordWidth = word == "" ? 0 : Measure(word, _label, ValueMedium);
        float secondWidth = Math.Max(Measure(second, _label, ValueMedium), Measure(longest, _label, ValueMedium));
        if (second != "" && left + secondWidth + (word == "" ? 0 : 13 + wordWidth) <= end)
            left = s.Text(second, left, y + _line, _label, Ink, ValueMedium) + 13;
        if (word != "" && left + wordWidth <= end + 2)
            s.Text(word, left, y + _line, _label, wordColor, ValueMedium);
    }

    private void DeviceLoad(BraidSheet s, int i)
    {
        float y = _l.Lane(i) + 14;
        if (!Facts.HasLoad(i))
        {
            s.Text("n/a", 298, y - 6, Name, Dim, HeadLight, SKTextAlign.Right);
            return;
        }
        string number = N(Facts.Load[i]), unit = "%";
        // the scale of the network is logarithmic: the rate says more than a share
        if (i == BraidFacts.Network)
        {
            Rate(Values.NetDown + Values.NetUp, out number, out unit);
        }
        else if (i == BraidFacts.Fans && Facts.FansCompared)
        {
            number = N(Values.FanAvgRpm);
            unit = "RPM";
        }
        float size = SumSize, right = 298;
        while (size > 20 && Widest(number, size) > right - NamesEnd - 3)
            size -= 2;
        s.Text(number, right, y, size, Ink, Head, SKTextAlign.Right);
        if (unit.Length == 1)
            s.Text(unit, right + 5, y, _l.Letter(15), Dim, rim: true);
        else
            s.Text(unit, right, y + 6.6f + _note * 0.92f, _note, Dim, Value, SKTextAlign.Right, rim: true);
    }

    private void NetworkNote(BraidSheet s)
    {
        if (Facts.HasLoad(BraidFacts.Network))
            s.Text("log scale, 1 KB/s to 125 MB/s", BraidLayout.Left, NoteLine, _note, Faint);
    }

    private float NoteLine => _l.Lane(5) + 14.5f + 2 * _line;

    // ---------- the index ----------

    /// <summary>Between the name of a part and its weight.</summary>
    private float PartGap => Math.Max(14.5f, _note * 1.12f);

    /// <summary>A part of the index beside its section of the ring: 0 heat, 1 fans, 2 memory, 3 load.</summary>
    private void IndexPart(BraidSheet s, int part)
    {
        DashboardModel m = Values;
        bool left = part >= 2, below = part is 1 or 2;
        float x = _l.RingX + (left ? -168 : part == 1 ? 139 : 168), y = _l.RingY + (part == 1 ? 198 : below ? 180 : -160);
        (string name, double value, double weight, string source, SKColor color) = part switch
        {
            0 => ("HEAT", m.Thermals.Count == 0 ? double.NaN : Shares[0], StressWeights.Heat, HeatOf, HeatColor(Shares[0] / 100, Calm)),
            1 => ("FANS", double.IsNaN(m.FanEffort) ? double.NaN : Shares[1], StressWeights.Fans, "", Fans),
            2 => ("MEMORY", double.IsNaN(m.MemoryLoad) ? double.NaN : Shares[2], StressWeights.Memory, "", Memory),
            _ => ("LOAD", double.IsNaN(m.CpuLoad) && double.IsNaN(m.GpuLoad) ? double.NaN : Shares[3], StressWeights.Load, LoadOfGpu ? "GPU" : "CPU", Cpu)
        };
        bool counts = !double.IsNaN(value);
        string number = N(value), note = counts ? "×" + weight.ToString("0.00", Culture) : "NOT COUNTED";
        // room for two digits at least: the names stand still while the numbers count
        float width = Math.Max(Widest(number, PartSize, 2), Rooms.Of(IndexRoom + part, number, PartSize)), nameWidth = Measure(name, _label, ValueBold, 0.8f), sourceWidth = source == "" ? 0 : Measure(source, _note) + 7;
        SKTextAlign align = left ? SKTextAlign.Right : SKTextAlign.Left;
        float gap = PartGap, first = y - 3.2f - gap / 2;
        s.Text(number, x, y, PartSize, counts ? Ink : Dim, Head, align);
        x += left ? -width - 11 : width + 11;
        s.Text(source, left ? x : x + nameWidth + 7, first, _note, Ink, Value, align, rim: true);
        s.Text(name, left ? x - sourceWidth : x, first, _label, counts ? color : Dim, ValueBold, align, 0.8f, true);
        s.Text(note, x, first + gap, _note, Dim, Value, align, rim: true);
    }

    private void Index(BraidSheet s)
    {
        s.Text(N(IndexShown), _l.RingX, _l.RingY + 43, IndexSize, StateColor, HeadLight, SKTextAlign.Center);
    }

    private void StateName(BraidSheet s) =>
        s.Text(State == 2 ? "▲ THERMAL LIMIT" : State == 1 ? "HIGH LOAD" : "NOMINAL", _l.RingX + 0.6f, _l.RingY + 79, _l.Letter(15), StateColor, ValueBold, SKTextAlign.Center, 1.4f);

    /// <summary>The part that is hottest for its limit in the reading whose words are shown, with its temperature on the way.</summary>
    private ThermalEntry Hottest
    {
        get
        {
            ThermalEntry named = Words.Thermals.Count == 0 ? null : Words.Thermals[0];
            return named == null ? null : Values.Thermals.Find(t => t.Id == named.Id && t.Name == named.Name) ?? named;
        }
    }

    /// <summary>In words: what sets the index at this moment, and the rule that makes the number.</summary>
    private void ReasonLines(BraidSheet s)
    {
        double heat = Shares[0], work = Shares[3];
        // the same names and numbers as beside the ring, also while they wait for their light
        ThermalEntry hottest = Values.Thermals.Find(t => BraidFacts.ShortPart(t.Name) == HeatOf) ?? Hottest;
        string load = (LoadOfGpu ? "GPU" : "CPU") + " AT " + N(work) + " %", warm = "";
        if (hottest != null)
        {
            double share = 100 * Math.Min(1, SystemMetrics.HeatShare(hottest.Temp, hottest.Limit));
            warm = BraidFacts.ShortPart(hottest.Name) + " AT " + Temperature(share > 0 ? 30 + (hottest.Temp - 30) * heat / share : hottest.Temp);
        }
        string why = Reason switch
        {
            BraidVerdict.AtLimit => hottest == null ? "" : warm + ", LIMIT " + LimitOf(hottest.Limit) + " " + Degree,
            BraidVerdict.ByHeat => "SET BY HEAT, " + warm,
            BraidVerdict.ByLoad => "SET BY LOAD, " + load,
            BraidVerdict.MostlyFans => "MOSTLY FANS, " + N(Shares[1]) + " %" + (Facts.FansCompared ? " OF THE FASTEST SO FAR" : ""),
            BraidVerdict.MostlyMemory => "MOSTLY MEMORY, " + N(Shares[2]) + " % IN USE",
            BraidVerdict.MostlyHeat => "MOSTLY HEAT, " + warm,
            _ => "MOSTLY LOAD, " + load
        };
        bool floor = Reason is BraidVerdict.ByLoad or BraidVerdict.ByHeat || Reason == BraidVerdict.AtLimit && StressWeights.Floor * Math.Max(work, heat) >= IndexShown - 0.5;
        string rule = floor
            ? "INDEX = " + (StressWeights.Floor * 100).ToString("0", Culture) + " % OF " + (heat >= work ? "HEAT " + N(heat) : "LOAD " + N(work))
            : "INDEX = LIT SHARE OF THE RING, HAIRS = LAST 5 MIN";
        // how the ring is read is said at the beginning; the floor of the index is said as long as it applies
        double shown = floor ? 1 : Explained;
        float y = _l.Floor - 35 + 8 * (float)(1 - shown);
        s.Text(why, _l.RingX, y, _label, Ink, ValueMedium, SKTextAlign.Center, 0.6f, true);
        if (shown > 0)
            s.Text(rule, _l.RingX, y + _line - 1, _note, Dim.WithAlpha((float)shown), Value, SKTextAlign.Center, 0.2f, true);
    }

    // ---------- energy ----------

    private string About => Words.OtherPowerEstimated ? "≈" : "";

    private void Total(BraidSheet s)
    {
        float y = _l.Lane(0);
        bool part = !Facts.HasWatts(0) || !Facts.HasWatts(1) && Words.GpuName != "";
        Amount(s, SumRoom, About, N(Values.TotalPower), N(Goal.TotalPower), "W", _l.Column, y + 14, SumSize, Ink);
        s.Text(part ? "KNOWN PART OF THE TOTAL" : Words.OtherPowerEstimated ? "TOTAL, PARTLY ESTIMATED" : "TOTAL, MEASURED", _l.Column, y + 35, _label, Dim, Value, spacing: 0.8f);
    }

    private void PowerOf(BraidSheet s, int j)
    {
        float x = _l.Column, y = _l.RingY + (j - 1) * BraidLayout.Fork;
        bool estimated = j == 2 && Words.OtherPowerEstimated, reads = Facts.HasWatts(j);
        string name = j == 0 ? "CPU PACKAGE" : j == 1 ? "GPU BOARD" : estimated ? "REST, ESTIMATED" : "REST, MEASURED";
        string note = j == 0 ? reads ? "" : "no sensor or no admin rights" : j == 1 ? Words.GpuName == "" ? "no graphics card" : reads ? "" : "no sensor" : "board, memory, drives, fans";
        if (reads)
        {
            double watts = Facts.Watts[j];
            string Number(double w) => N(w, w < 10 ? "0.0" : "0");
            Amount(s, PowerRoom + j, estimated ? "≈" : "", Number(watts), Number(GoalFacts.Watts[j]), "W", x, y + 5, PartSize, Ink);
            double sum = Real(Facts.Watts[0]) + Real(Facts.Watts[1]) + Real(Facts.Watts[2]);
            // shares are shown when all parts of the sum are known
            if (sum > 0 && Facts.HasWatts(0) && (Facts.HasWatts(1) || Words.GpuName == ""))
                s.Text(N(watts / sum * 100) + " %", _l.Right, y + 5, 19, j == 0 ? Cpu : j == 1 ? Gpu : Other, ValueMedium, SKTextAlign.Right);
        }
        else
        {
            s.Text("n/a", x, y + 5, Name, Dim, HeadLight);
        }
        s.Text(name, x, y + 26, _label, Dim, Value, spacing: 0.8f);
        if (note != "" && Measure(note, _note) <= _l.Right - x)
            s.Text(note, x, y + 26 + _line - 1, _note, Faint);
    }

    /// <summary>The energy since the start as one thread: every part has the length of its watt hours.</summary>
    private void SessionEnergy(BraidSheet s)
    {
        SessionSummary e = Words.Session;
        double sum = e.CpuWh + e.GpuWh + e.OtherWh, shown = Values.SessionEnergyWh;
        float x = _l.Column, right = _l.Right, y = _l.Lane(5) - 6;
        string format = shown >= 1000 ? "0" : "0.0", number = N(shown, format);
        float after = Amount(s, EnergyRoom, About, number, null, "Wh", x, y, PartSize, Ink) + 14;
        // the words are chosen for the widest digits, so they stay while the number counts
        after += Math.Max(0, Widest(shown.ToString(format, Culture), PartSize) - Rooms.Of(EnergyRoom, number, PartSize));
        foreach (string when in new[] { "THIS SESSION", "SESSION" })
        {
            if (after + Measure(when, _label, Value, 0.8f) > right)
                continue;
            s.Text(when, right, y, _label, Dim, Value, SKTextAlign.Right, 0.8f);
            break;
        }
        if (sum <= 0)
            return;
        double steps = (right - x) * _l.Scale * 2;
        double cpu = Math.Round(e.CpuWh / sum * steps), gpu = Math.Round(e.GpuWh / sum * steps);
        bool estimated = Words.OtherPowerEstimated;
        s.Shape(BraidSheet.Key(cpu, gpu, estimated ? 1 : 0), Ink, c =>
        {
            float from = x, line = y + 20, end = from + (float)(cpu / steps) * (right - x);
            Rope(c, from, end - 3, line, Cpu, false);
            from = end;
            end = from + (float)(gpu / steps) * (right - x);
            Rope(c, from, end - 3, line, Gpu, false);
            Rope(c, end, right, line, Other, estimated);
        });
        string Of(string name, double wh) => name + " " + wh.ToString(wh < 10 ? "0.0" : "0", Culture);
        s.Text(Of("CPU", e.CpuWh), x, y + 44, _note, Cpu);
        s.Text(Words.GpuName == "" ? "" : Of("GPU", e.GpuWh), (x + right) / 2, y + 44, _note, Gpu, Value, SKTextAlign.Center);
        s.Text(Of("REST", e.OtherWh), right, y + 44, _note, Other, Value, SKTextAlign.Right);
    }

    /// <summary>
    /// Two threads around each other: the pieces that lie in front or those behind. They start and end where the threads cross.
    /// </summary>
    private static void Around(SKPath path, float x0, float x1, float y, float swing, float turn, bool front)
    {
        const int Steps = 16;
        for (int j = 0; j < 2; j++)
        {
            bool drawn = false;
            for (int i = 0; ; i++)
            {
                float x = Math.Min(x1, x0 + i * turn / Steps);
                double phase = (x - x0) / turn * BraidMath.Tau + j * Math.PI, depth = Math.Cos(phase);
                bool seen = front ? depth > -0.001 : depth < 0.001;
                float py = y + swing * (float)Math.Sin(phase);
                if (seen && drawn)
                    path.LineTo(x, py);
                else if (seen)
                    path.MoveTo(x, py);
                drawn = seen;
                if (x >= x1)
                    break;
            }
        }
    }

    /// <summary>Draws the pieces in front bright and those behind dark, each with a second hair beside it.</summary>
    private static void Hairs(SKCanvas c, SKPath front, SKPath behind, SKPaint pen, SKColor color)
    {
        foreach ((SKPath path, float light) in new[] { (behind, 0.42f), (front, 1f) })
        {
            float full = color.Alpha / 255f * light;
            pen.Color = color.WithAlpha(0.42f * full);
            c.Save();
            c.Translate(0.5f, 0.9f);
            c.DrawPath(path, pen);
            c.Restore();
            pen.Color = color.WithAlpha(full);
            c.DrawPath(path, pen);
        }
    }

    private static void Rope(SKCanvas c, float x0, float x1, float y, SKColor color, bool estimated)
    {
        const float Turn = 23;
        float length = x1 - x0;
        if (length < 1)
            return;
        using var pen = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1.2f, IsAntialias = true, StrokeCap = SKStrokeCap.Round };
        using var front = new SKPath();
        using var behind = new SKPath();
        // what is measured is one thread, what is estimated a row of single loops; both end with a whole loop
        int loops = estimated ? Math.Max(1, (int)Math.Round((length + Turn / 4) / (Turn * 0.75f))) : 1, halves = Math.Max(1, (int)Math.Round(length / (Turn / 2)));
        float loop = estimated ? Math.Min(length, Turn / 2) : length, way = loops > 1 ? (length - loop) / (loops - 1) : 0, turn = estimated ? 2 * loop : 2 * length / halves;
        for (int i = 0; i < loops; i++)
        {
            float from = x0 + i * way;
            Around(front, from, from + loop, y, 2.8f, turn, true);
            Around(behind, from, from + loop, y, 2.8f, turn, false);
        }
        Hairs(c, front, behind, pen, color);
    }

    // ---------- the lower row ----------

    private void FloorLine(BraidSheet s)
    {
        float y = _l.Floor;
        s.Shape(2, Ink, c => Twist(c, new SKPoint(BraidLayout.Left, y), new SKPoint(_l.Right, y), 3.2f, 92, Devices, 1.15f, 0.42f));
    }

    private const float GaugeLeft = 188, GaugeRight = 292, NowRight = 334, LimitRight = 432;

    // MAX stands in the middle between its neighbors, with the same gap on both sides
    private float LimitGap(string limit) => (LimitRight - NowRight - Measure("MAX", _note) - Measure(limit, _note)) / 2;
    private string LimitTitle => LimitGap("LIMIT") < 10 ? "LIM" : "LIMIT";
    private float MaxRight => (float)Math.Round(NowRight + LimitGap(LimitTitle) + Measure("MAX", _note));

    private void ThermalsTitle(BraidSheet s)
    {
        float y = _l.Tray;
        Title(s, "THERMALS", LimitOf(30) + " " + Degree + " TO LIMIT", BraidLayout.Left, y, NowRight - Measure("NOW", _note) - 14);
        s.Text("NOW", NowRight, y, _note, Dim, Value, SKTextAlign.Right);
        s.Text("MAX", MaxRight, y, _note, Dim, Value, SKTextAlign.Right);
        s.Text(LimitTitle, LimitRight, y, _note, Dim, Value, SKTextAlign.Right);
    }

    private void Thermal(BraidSheet s, int row)
    {
        float y = ThermalRow(row);
        if (Values.Thermals.Count == 0 && row == 0)
            s.Text("n/a, NO TEMPERATURE SENSOR", BraidLayout.Left, y + 4.5f, _label, Dim);
        if (row >= Values.Thermals.Count)
            return;
        ThermalEntry t = Values.Thermals[row];
        double heat = SystemMetrics.HeatShare(t.Temp, t.Limit), peak = double.IsNaN(t.Max) ? double.NaN : SystemMetrics.HeatShare(t.Max, t.Limit);
        s.Text(Fit(GaugeLeft - BraidLayout.Left - 8, _label, Value, PartName(t.Name)), BraidLayout.Left, y + 4.5f, _label, Ink);
        // three digits need more room
        float end = Math.Min(GaugeRight, NowRight - Measure(Fahrenheit ? "000" : "00", _label, ValueBold) - 16);
        Gauge(s, GaugeLeft, end, y, heat * Up, HeatColor(heat, Mint), peak, HeatColor(peak, Mint), false);
        s.Text(N(InUnit(t.Temp)), NowRight, y + 4.5f, _label, HeatColor(heat, Ink), ValueBold, SKTextAlign.Right);
        s.Text(double.IsNaN(t.Max) ? "" : LimitOf(t.Max), MaxRight, y + 4.5f, _label, HeatColor(peak, Dim), Value, SKTextAlign.Right);
        s.Text(LimitOf(t.Limit), LimitRight, y + 4.5f, _label, Dim, Value, SKTextAlign.Right);
    }

    /// <summary>
    /// A meter: threads around each other, lit up to a point of light at the value. Faint marks stand where warm and hot begin, a fine
    /// line at the highest value of the session, a small circle at the limit.
    /// </summary>
    private void Gauge(BraidSheet s, float x0, float x1, float y, double value, SKColor color, double peak, SKColor peakColor, bool reserve)
    {
        // half a pixel is the smallest step
        double steps = (x1 - x0) * _l.Scale * 2;
        double At(double v) => double.IsNaN(v) ? -1 : Math.Round(Math.Max(0, Math.Min(1, v)) * steps) / steps;
        double v = At(value), p = At(peak);
        s.Shape(BraidSheet.Key(y, v, p, (uint)peakColor), color, c =>
        {
            float X(double share) => x0 + (x1 - x0) * (float)share;
            using var pen = new SKPaint { Style = SKPaintStyle.Stroke, IsAntialias = true, StrokeCap = SKStrokeCap.Round, StrokeWidth = 1.05f };
            using var front = new SKPath();
            using var behind = new SKPath();
            Around(front, x0, x1, y, 1.8f, 17, true);
            Around(behind, x0, x1, y, 1.8f, 17, false);
            Hairs(c, front, behind, pen, Unlit);
            foreach ((double share, SKColor tick) in new[] { (SystemMetrics.WarmShare, Warm), (SystemMetrics.HotShare, Hot) })
            {
                float x = X(reserve ? 1 - share : share);
                pen.Color = tick.WithAlpha(0.42f);
                c.DrawLine(x, y - 3.5f, x, y + 3.5f, pen);
            }
            float at = X(v);
            if (at - x0 > 1)
            {
                using SKShader light = SKShader.CreateLinearGradient(new SKPoint(x0, 0), new SKPoint(at, 0), new[] { color.WithAlpha(0.22f), color }, SKShaderTileMode.Clamp);
                pen.Shader = light;
                if (GlowEnabled)
                {
                    pen.StrokeWidth = 6;
                    pen.Color = SKColors.White.WithAlpha(0.14f);
                    c.DrawLine(x0, y, at, y, pen);
                }
                pen.StrokeWidth = 1.2f;
                front.Reset();
                behind.Reset();
                Around(front, x0, at, y, 1.8f, 17, true);
                Around(behind, x0, at, y, 1.8f, 17, false);
                Hairs(c, front, behind, pen, SKColors.White);
                pen.Shader = null;
            }
            if (p >= 0 && Math.Abs(X(p) - at) > 3)
            {
                pen.StrokeWidth = 1.5f;
                pen.Color = Fui.Mix(peakColor, White, 0.25f).WithAlpha(0.62f);
                c.DrawLine(X(p), y - 5, X(p), y + 5, pen);
            }
            Star(c, at, y, 6.4f, color);
            pen.StrokeWidth = 1.2f;
            pen.Color = Dim.WithAlpha(0.8f);
            c.DrawCircle(reserve ? x0 - 3.4f : x1 + 3.4f, y, 3, pen);
        });
    }

    private static readonly SKColor Unlit = new(0x7A, 0x63, 0xB0);

    /// <summary>A small point of light with a white core.</summary>
    private static void Star(SKCanvas c, float x, float y, float radius, SKColor color)
    {
        Glow(c, x, y, radius * 2.4f, color, 0.5f);
        using var light = new SKPaint
        {
            IsAntialias = true,
            Shader = SKShader.CreateRadialGradient(new SKPoint(x, y), radius, new[] { White, White, color.WithAlpha(0.85f), color.WithAlpha(0.22f), color.WithAlpha(0f) },
                                                   new[] { 0f, 0.20f, 0.42f, 0.66f, 1f }, SKShaderTileMode.Clamp)
        };
        c.DrawCircle(x, y, radius, light);
    }

    /// <summary>How much time the curves show; in the first minute it is said that they are still filling.</summary>
    private string Window
    {
        get
        {
            double seconds = Words.CpuHistory.Length * Words.UpdateIntervalMs / 1000.0;
            return seconds < 60 ? "COLLECTING " + seconds.ToString("0", Culture) + " s" : seconds < 5400 ? (seconds / 60).ToString("0", Culture) + " MIN" : (seconds / 3600).ToString("0.0", Culture) + " H";
        }
    }

    /// <summary>The names stand where the curves end.</summary>
    private void ActivityNames(BraidSheet s)
    {
        SKRect r = _l.Activity;
        float Height(double load) => r.Bottom - r.Height * (float)Math.Min(1, Real(load) * Up / ActivityTop);
        var names = new List<(string, SKColor, float)>();
        if (Words.GpuName != "" && Words.GpuHistory.Length > 1)
            names.Add(("GPU", GpuLine, Height(Values.GpuLoad)));
        if (Words.CpuHistory.Length > 1)
            names.Add(("CPU", CpuLine, Height(Values.CpuLoad)));
        Names(s, r, names);
    }

    /// <summary>Beside every layer its name and its watts.</summary>
    private void PowerNames(BraidSheet s)
    {
        SKRect r = _l.Power;
        if (Words.PowerHistory.Length < 2)
            return;
        double top = PowerTop, below = 0;
        var names = new List<(string, SKColor, float)>();
        foreach ((string name, double watts, SKColor color) in new[] { ("REST", Facts.Watts[2], Other), ("CPU", Facts.Watts[0], CpuLine), ("GPU", Facts.Watts[1], GpuLine) })
        {
            if (double.IsNaN(watts))
                continue;
            names.Add((name + " " + N(watts), color, r.Bottom - r.Height * (float)Math.Min(1, (below + watts / 2) * Up / top)));
            below += watts;
        }
        Names(s, r, names);
    }

    /// <summary>Words at given heights beside a curve; those that would touch move apart.</summary>
    private void Names(BraidSheet s, SKRect r, List<(string Name, SKColor Color, float Y)> names)
    {
        float least = Math.Max(14, _note * 1.16f);
        names.Sort((a, b) => a.Y.CompareTo(b.Y));
        var at = names.Select(n => n.Y).ToArray();
        for (int round = 0; round < 8; round++)
        {
            for (int i = 1; i < at.Length; i++)
            {
                float more = least - (at[i] - at[i - 1]);
                if (more <= 0.01f)
                    continue;
                at[i - 1] -= more / 2;
                at[i] += more / 2;
            }
            // none of them leaves the chart
            for (int i = 0; i < at.Length; i++)
                at[i] = Math.Max(r.Top + i * least, Math.Min(r.Bottom - (at.Length - 1 - i) * least, at[i]));
        }
        for (int i = 0; i < at.Length; i++)
            s.Text(names[i].Name, r.Right + 13, (float)Math.Round(at[i] + 4.5f), _note, names[i].Color, ValueBold);
    }

    // the unit stands behind the highest number of the scale; where it has no room there, the heading says it
    private bool HasUnit(string unit, double top) => Measure(top.ToString("0", Culture) + " " + unit, _note) <= _l.Activity.Left - 9 - _l.ActivityLeft + 12;

    private string Measured(string unit, double top) => HasUnit(unit, top) ? "" : unit + ", ";

    private void Grid(BraidSheet s, SKRect r, double top, string unit)
    {
        s.Shape(3, Thread, c =>
        {
            using SKPaint pen = Fui.Stroke(Thread, 1);
            for (int i = 0; i <= 2; i++)
            {
                float y = r.Bottom - r.Height * i / 2;
                pen.Color = Thread.WithAlpha(i == 0 ? 0.8f : 0.42f);
                c.DrawLine(r.Left, y, r.Right, y, pen);
            }
        });
        s.Text(top.ToString("0", Culture) + (HasUnit(unit, top) ? " " + unit : ""), r.Left - 9, r.Top + 4.5f, _note, Dim, Value, SKTextAlign.Right);
        s.Text((top / 2).ToString("0.#", Culture), r.Left - 9, r.MidY + 4.5f, _note, Dim, Value, SKTextAlign.Right);
        s.Text("0", r.Left - 9, r.Bottom + 4.5f, _note, Dim, Value, SKTextAlign.Right);
    }

    /// <summary>The first part in the list of the temperatures, hottest for its own limit: it also sets the heat of the index and the state.</summary>
    private void Headroom(BraidSheet s)
    {
        float x = _l.Column, right = _l.Right, y = _l.Tray;
        if (Values.Thermals.Count == 0)
        {
            s.Text("n/a", x, y + 61, SumSize, Dim, HeadLight);
            s.Text("NO TEMPERATURE SENSOR", x, y + 92, _label, Dim);
            return;
        }
        // number and meter go on from where they were, also when another part is the hottest now; its name changes on half the way
        ThermalEntry t = Hottest ?? Values.Thermals[0];
        double heat = Reserve.Heat;
        SKColor color = HeatColor(heat, Mint);
        // beyond the limit the number says how far
        bool over = Reserve.Kelvin <= -0.5;
        string distance = Distance(Math.Abs(Reserve.Kelvin)), goal = Goal.Thermals.Count == 0 ? null : Distance(Math.Abs(Goal.Thermals[0].Limit - Goal.Thermals[0].Temp));
        float end = Amount(s, DistanceRoom, "", distance, goal, "", x, y + 61, SumSize, heat < SystemMetrics.WarmShare ? Ink : color);
        s.Text(DistanceUnit, end + 7, y + 61, Name, Dim, HeadLight);
        // the words beside it are chosen for the widest number with two digits, so they do not change while it counts
        float room = right - Math.Max(end, x + Widest(distance, SumSize, 2)) - 7 - Measure(DistanceUnit, Name, HeadLight) - 14;
        string temperature = Temperature(t.Temp), limit = LimitOf(t.Limit) + " " + Degree;
        float size = _l.Letter(15);
        s.Text(Fit(room - Measure(" " + temperature, size, ValueMedium), size, ValueMedium, PartName(t.Name)) + " " + temperature, right, y + 44, size, Ink, ValueMedium, SKTextAlign.Right);
        s.Text(over ? Fit(room, _note, Value, "ABOVE ITS LIMIT OF " + limit, "OVER " + limit) : Fit(room, _note, Value, "BELOW ITS LIMIT OF " + limit, "LIMIT " + limit), right, y + 44 + _line - 1, _note, Dim, Value, SKTextAlign.Right);

        SessionSummary e = Words.Session;
        double least = e.LowestHeadroom;
        ThermalEntry closest = Values.Thermals.Find(z => z.Name == e.LowestHeadroomName) ?? t;
        double lowest = double.IsNaN(least) ? double.NaN : least / Math.Max(1, closest.Limit - 30);
        Gauge(s, x + 7, right, y + 88, (1 - heat) * Up, color, lowest, HeatColor(1 - lowest, Mint), true);
        float last = y + 88 + Math.Max(27, _line + 8);
        if (double.IsNaN(Values.CpuTemp))
            s.Text(Fit(right - x, _note, Value, "CPU TEMPERATURE n/a, NOT COUNTED", "CPU TEMPERATURE n/a"), x, last, _note, Warm);
        else if (!double.IsNaN(least))
        {
            string far = Whole(Math.Abs(Fahrenheit ? least * 1.8 : least), Culture) + " " + DistanceUnit;
            string least1 = (least <= -0.5 ? "WORST " + far + " OVER, " : "LOWEST " + far + " AT ") + e.LowestHeadroomAt;
            s.Text(Fit(right - x, _note, Value, least1 + ", " + PartName(e.LowestHeadroomName), least1), x, last, _note, Dim);
        }
    }

    // ---------- the last line ----------

    private void LastLine(BraidSheet s)
    {
        float y = _l.Base, x = s.Text("STATE", BraidLayout.Left, y, _label, Dim, Value, spacing: 1.2f) + 20;
        var states = new[] { ("NOMINAL", Mint), ("HIGH LOAD", Warm), ("THERMAL LIMIT", Hot) };
        for (int i = 0; i < states.Length; i++)
        {
            (string name, SKColor color) = states[i];
            bool on = i == State;
            float at = x + 4;
            s.Shape(BraidSheet.Key(at, on ? 1 : 0), color, c =>
            {
                if (on)
                {
                    Star(c, at, y - 4.5f, 7, color);
                    return;
                }
                using SKPaint pen = Fui.Stroke(Faint, 1.4f);
                c.DrawCircle(at, y - 4.5f, 4.2f, pen);
            });
            x = s.Text(name, x + 17, y, _label, on ? color : Faint, on ? ValueBold : Value, spacing: 0.8f) + 24;
        }

        // from the right: the way out, the interval
        SKColor exit = Options.ExitHover ? White : Mint;
        float size = _l.Letter(14), right = _l.Right, column = _l.Column, scale = (float)_l.Scale;
        float left = right - Measure("EXIT  ESC", size, ValueBold, 1.4f);
        if (Options.ExitHover)
            s.Shape(4, exit, c => Glow(c, (left + right) / 2, y - 5, 60, Mint, 0.45f));
        s.Text("EXIT  ESC", right, y, size, exit, ValueBold, SKTextAlign.Right, 1.4f);
        Exit = new SKRect((left - 14) * scale, (y - 24) * scale, (right + 14) * scale, _l.PixelHeight);
        if (Silent > 0)
        {
            s.Text(Fit(left - 20 - column, _label, ValueMedium, "NO NEW VALUES FOR " + Silent + " s", "NO VALUES " + Silent + " s"), column, y, _label, Warm, ValueMedium);
        }
        else
        {
            string interval = (Words.UpdateIntervalMs / 1000.0).ToString("0.0#", Culture) + " s";
            float after = column;
            if (column + Measure("INTERVAL", _label, Value, 1.2f) + 10 + Measure(interval, _label, ValueMedium) + 22 <= left)
                after = s.Text("INTERVAL", column, y, _label, Dim, Value, spacing: 1.2f) + 10;
            s.Text(interval, after, y, _label, Ink, ValueMedium);
        }
        float until = column - 34;
        if (Options.ReducedMotion)
        {
            s.Text("REDUCED MOTION", until, y, _note, Faint, Value, SKTextAlign.Right, 0.6f);
            until -= Measure("REDUCED MOTION", _note, Value, 0.6f) + 26;
        }

        // the whole session as one cord
        SessionSummary e = Words.Session;
        if (string.IsNullOrEmpty(e.Since))
            return;
        x += 14;
        string stressed = e.StressedSeconds > 0 ? Span(e.StressedSeconds) + " ABOVE NOMINAL" : "ALL NOMINAL";
        if (x + Measure("SESSION SINCE 00:00 " + stressed, _label, Value, 1) + 120 > until)
            return;
        x = s.Text("SESSION", x, y, _label, Dim, Value, spacing: 1.2f) + 10;
        x = s.Text("SINCE " + e.Since, x, y, _label, Ink, ValueMedium) + 14;
        x = s.Text(stressed, x, y, _label, e.StressedSeconds > 0 ? Warm : Dim) + 20;
        float cord = x;
        long key = BraidSheet.Key(cord, until);
        for (int i = 0; i < e.Stress.Length; i++)
            key = unchecked(key * 31 + (long)Math.Round(e.Stress[i]) * 4 + e.States[i]);
        SKColor state = StateColor;
        s.Shape(key, state, c => Cord(c, e, cord, until, y - 5, state));
    }

    /// <summary>Three threads around each other: as wide as the index was high, in the color of the worst state. No thread = no readings.</summary>
    private static void Cord(SKCanvas c, SessionSummary e, float x0, float x1, float y, SKColor state)
    {
        const float Step = 1.5f;
        int slots = e.Stress.Length, count = (int)((x1 - x0) / Step);
        if (slots < 2 || count < 4)
            return;
        int Slot(double i) => Math.Max(0, Math.Min(slots - 1, (int)Math.Round(i / count * (slots - 1))));
        var wide = new double[count + 1];
        var states = new int[count + 1];
        for (int i = 0; i <= count; i++)
        {
            if (e.States[Slot(i)] == 0)
                continue;
            for (int k = -3; k <= 3; k++)
            {
                int slot = Slot(i + k);
                if (e.States[slot] == 0)
                    continue;
                wide[i] = Math.Max(wide[i], e.Stress[slot] * (1 - 0.1125 * Math.Abs(k)));
                if (Math.Abs(k) <= 1)
                    states[i] = Math.Max(states[i], e.States[slot]);
            }
        }

        SKColor[] calm = { Mint, Memory, Cpu };
        using var pen = new SKPaint { Style = SKPaintStyle.Stroke, IsAntialias = true, StrokeJoin = SKStrokeJoin.Round };
        for (int from = 0; from < count;)
        {
            int to = from;
            while (to < count && states[to + 1] == states[from])
                to++;
            int last = Math.Min(count, to + 1), now = states[from];
            SKColor color = now == 3 ? Hot : Warm;
            if (now == 0)
            {
                pen.Color = Thread.WithAlpha(0.5f);
                pen.StrokeWidth = 1;
                c.DrawLine(x0 + from * Step, y, x0 + last * Step, y, pen);
            }
            // the light around a stressed time follows the cord
            pen.StrokeCap = SKStrokeCap.Round;
            for (int ring = 0; ring < 4 && now > 1 && GlowEnabled; ring++)
            {
                pen.Color = color.WithAlpha(0.045f);
                pen.StrokeWidth = 24 - 5 * ring;
                c.DrawLine(x0 + from * Step, y, x0 + last * Step, y, pen);
            }
            pen.StrokeCap = SKStrokeCap.Butt;
            for (int j = 0; j < 3 && now > 0; j++)
            {
                using var path = new SKPath();
                for (int i = from; i <= last; i++)
                {
                    float x = x0 + i * Step, py = y + (float)((0.8 + 9 * Math.Pow(wide[i] / 100, 1.25)) * Math.Sin(x * 0.155 + j * BraidMath.Tau / 3));
                    if (i == from)
                        path.MoveTo(x, py);
                    else
                        path.LineTo(x, py);
                }
                pen.StrokeWidth = now > 1 ? 1.6f : 1.2f;
                pen.Color = now > 1 ? color : calm[j].WithAlpha(0.66f);
                c.DrawPath(path, pen);
            }
            from = Math.Max(last, from + 1);
        }
        Star(c, x1, y, 6.4f, state);
    }
}
