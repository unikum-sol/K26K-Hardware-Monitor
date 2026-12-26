// K26K Hardware Monitor - the Braid dashboard.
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
using LibreHardwareMonitor.Windows.Forms.Telemetry;
using LibreHardwareMonitor.Windows.Forms.UI.Fancy;
using SkiaSharp;
using static LibreHardwareMonitor.Windows.Forms.UI.Braid.BraidMath;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// The Braid dashboard. The devices are strands of light that run to a braided ring, the stress index; the plait that leaves it is
/// the energy they take. It keeps its own still picture (light with texts over it, renewed little by little) and adds the moving
/// light to every frame.
/// </summary>
public sealed class BraidFancyRenderer : IDashboardRenderer
{
    /// <summary>The Braid renderer for the dashboard host.</summary>
    public static readonly IDashboardRenderer Instance = new BraidFancyRenderer();

    // numbers glide to a new reading in this time, one part after the other
    private const double GlideSeconds = 0.6;
    // how long the rule of the ring stands below it after the opening
    private const double ExplainSeconds = 21;
    // a window has to keep its size that long before the picture is made anew; until then the old one is stretched
    private const double SizeSeconds = 0.15;
    // longest way of the background to a new light in a frame, of 255: nobody sees it change
    private const double CalmStep = 0.5, StartStep = 90;

    private BraidChoreography _play;
    private DashboardModel _model;
    private BraidFacts _facts;
    private double _sinceOpen = double.PositiveInfinity, _last;
    private int _slot;

    private BraidLayout _layout;
    private BraidScreen _screen;
    private BraidGround _ground;
    private BraidSea _sea;
    private BraidNet _net;
    private BraidAura _aura;
    private BraidSpots _spots;
    private BraidStage _stage;
    private BraidCurves _curves;
    private BraidFancyTexts _texts;
    private readonly BraidPixels _picture = new();
    private SKBitmap _own;
    private SKRectI _moving, _amber;
    private (int Width, int Height) _wished;
    private double _wishedAt;
    private int _threads;
    private bool _glow = true;
    private long _look;

    // values that follow their goal softly: the color of the state, of the heat, of every strand, and the light of the background
    private double _alarm, _limit;
    // the heat of the ring has the color of the number beside it, the headroom that of its own number: 0 calm, 1 warm, 2 hot
    private double _heat, _reserveHeat;
    private int _heatLevel, _reserveLevel;
    private readonly double[] _warmth = new double[BraidAct.Strands], _lamp = new double[BraidAct.Strands];
    private double _powerLamp;
    // watts of a cord with full width: 300, and twice as much as soon as one part has needed more
    private double _wattTop = 300, _wattScale = 300;

    public bool KeepsPicture => true;

    public SKRect MotionArea(int width, int height)
    {
        BraidLayout l = Fits(width, height) ? _layout : new BraidLayout(width, height);
        SKRectI r = MovingArea(l);
        return new SKRect(r.Left, r.Top, r.Right, r.Bottom);
    }

    // the net of threads and the stage below it
    private static SKRectI MovingArea(BraidLayout l) => l.Pixels(new SKRect(0, 96, l.Width, Math.Max(l.Lane(5) + 46, l.RingY + 246)));

    private bool Fits(int width, int height) => _layout != null && _layout.PixelWidth == width && _layout.PixelHeight == height;

    /// <summary>Gives the pictures back; they are made anew with the next frame.</summary>
    public void Release()
    {
        _screen?.Dispose();
        _own?.Dispose();
        _screen = null;
        _own = null;
        _layout = null;
        _ground = null;
        _sea = null;
        _net = null;
        _aura = null;
        _spots = null;
        _stage = null;
        _curves = null;
        _texts = null;
    }

    private void Build(int width, int height, int threads)
    {
        Release();
        _threads = threads;
        _layout = new BraidLayout(width, height);
        _screen = new BraidScreen(_layout);
        _sea = new BraidSea(_layout);
        _net = new BraidNet(_layout, threads);
        _aura = new BraidAura(_layout);
        _spots = new BraidSpots(_layout, 10);
        _ground = new BraidGround(_screen.Light, _screen.Compose, _sea, _net, _aura, _spots);
        _stage = new BraidStage(_layout, _net);
        _curves = new BraidCurves(_layout);
        _texts = new BraidFancyTexts(_layout, _net) { Busy = new bool[_net.Count] };
        _screen.Use(_texts.Parts);
        _moving = MovingArea(_layout);
        _amber = _layout.Pixels(_stage.AmberArea);
    }

    public SKRect Render(SKCanvas c, int width, int height, float dpiScale, DashboardModel m, double t, FancyOptions o)
    {
        bool still = o.ReducedMotion, first = _play == null, opened = first || o.SinceOpen < _sinceOpen;
        double dt = Clamp(t - _last, 0, 0.25);
        _last = t;
        _sinceOpen = o.SinceOpen;

        if (opened)
        {
            // a picture that is asked for later than the start shows everything in its place
            double start = first ? t - Math.Max(0, o.SinceOpen) : t;
            _play ??= new BraidChoreography();
            if (!still && o.SinceOpen < BraidChoreography.StartSeconds)
                _play.Open(start);
            _play.Set(m, start);
        }
        bool arrived = !ReferenceEquals(m, _model);
        if (arrived)
        {
            _model = m;
            _facts = new BraidFacts(m);
            _play.Set(m, t);
            _texts?.Rooms.Next();
            _slot++;
            foreach (double watts in _facts.Watts)
            {
                while (watts > _wattTop)
                    _wattTop *= 2;
            }
        }

        if (_wished != (width, height))
        {
            _wished = (width, height);
            _wishedAt = t;
        }
        bool stretched = _layout != null && !Fits(width, height) && !still && t - _wishedAt < SizeSeconds;
        bool made = _layout == null || !stretched && !Fits(width, height) || _threads != m.CoreLoads.Length;
        if (made)
            Build(width, height, m.CoreLoads.Length);

        BraidAct a = still ? _play.Still(t) : _play.At(t);
        o.Regions.Clear();
        bool relit = made || _glow != o.Glow;
        _glow = o.Glow;
        BraidDraw.GlowEnabled = o.Glow;
        Follow(a, still || made || opened ? -1 : dt);
        Light(a, still || relit, Region);
        Write(a, o, dpiScale, made, arrived || opened, relit, still || made || opened ? -1 : dt, Region);
        Frame(c, width, height, a, o, stretched, still || made ? -1 : dt);

        // what the frame says about itself
        float wider = stretched ? width / (float)_layout.PixelWidth : 1, higher = stretched ? height / (float)_layout.PixelHeight : 1;
        o.TopStripHeight = 58 * (float)_layout.Scale * higher;
        o.CaptionRects = stretched ? Array.ConvertAll(_texts.Buttons, b => (b.Kind, Stretch(b.Rect))) : _texts.Buttons;
        if (a.Amber > 0 || a.Lit[BraidAct.Num.Headroom] > 0)
            Region(_amber);
        Region(_curves.Area);
        if (stretched || made)
        {
            o.Regions.Clear();
            Region(new SKRectI(0, 0, width, height));
        }
        return Stretch(_texts.Exit);

        SKRect Stretch(SKRect r) => new(r.Left * wider, r.Top * higher, r.Right * wider, r.Bottom * higher);
        // it has changed, so the next frame has to show it
        void Region(SKRectI r) => o.Regions.Add(new FancyRegion(new SKRect(r.Left, r.Top, r.Right, r.Bottom), 0, double.MaxValue));
    }

    // ---------- values that follow softly ----------

    private static void Ease(ref double value, double goal, double dt, double seconds) =>
        value = dt < 0 || Math.Abs(goal - value) < 0.001 ? goal : value + (goal - value) * (1 - Math.Exp(-dt / seconds));

    /// <summary>Colors and lamps go to their goals.</summary>
    /// <param name="dt">Seconds since the last frame; a negative number takes the goals at once.</param>
    private void Follow(BraidAct a, double dt)
    {
        Ease(ref _alarm, a.State > 0 ? 1 : 0, dt, 0.25);
        Ease(ref _limit, a.State > 1 ? 1 : 0, dt, 0.25);

        Warm(ref _heatLevel, ref _heat, a.Shares[0] / 100, dt, 0.25);
        Warm(ref _reserveLevel, ref _reserveHeat, _model.StressHeat / 100, dt, 0.6);

        double power = 0;
        for (int i = 0; i < BraidAct.Strands; i++)
        {
            // a strand becomes amber little by little on its way to the limit
            double share = _facts.Heat(i);
            Ease(ref _warmth[i], Clamp((share - 0.5) / (SystemMetrics.HotShare - 0.5), 0, 1) + Clamp((share - SystemMetrics.HotShare) / 0.1, 0, 1), dt, 1);
            Ease(ref _lamp[i], a.Load[i] / 100, dt, 2.5);
        }
        foreach (double watts in a.Watts)
            power += watts;
        Ease(ref _powerLamp, power, dt, 2.5);
        Ease(ref _wattScale, _wattTop, dt, 1);
    }

    /// <summary>Calm, warm or hot, and its color on the way there; to leave a level the heat has to fall a little below it.</summary>
    private static void Warm(ref int level, ref double shown, double heat, double dt, double seconds)
    {
        int now = heat >= SystemMetrics.HotShare ? 2 : heat >= SystemMetrics.WarmShare ? 1 : 0;
        if (now > level || dt < 0 || heat < (level == 2 ? SystemMetrics.HotShare : SystemMetrics.WarmShare) - 0.02)
            level = now;
        Ease(ref shown, level, dt, seconds);
    }

    private static SKColor Heated(SKColor calm, SKColor warm, SKColor hot, double heat) => Mix(Mix(calm, warm, Math.Min(1, heat)), hot, Math.Max(0, heat - 1));

    private SKColor StateColor(double steps)
    {
        double alarm = Math.Round(_alarm * steps) / steps, limit = Math.Round(_limit * steps) / steps;
        return Mix(Mix(BraidDraw.Mint, BraidDraw.Warm, alarm), BraidDraw.Hot, limit);
    }

    // ---------- the background ----------

    /// <summary>The background answers to load, heat and power: slowly, so it is never seen changing.</summary>
    private void Light(BraidAct a, bool atOnce, Action<SKRectI> region)
    {
        bool start = a.Dark > 0 || a.NetOpen < 1 || a.Ring < 1 || a.Plait < 1;
        foreach (double grown in a.Grow)
            start |= grown < 1;
        if (atOnce || start)
        {
            Aim(a);
            _ground.Finish(atOnce ? 1000 : StartStep);
        }
        else
        {
            if (_ground.Begins)
                Aim(a);
            _ground.Next(CalmStep);
        }
        region(new SKRectI(0, 0, _layout.PixelWidth, _layout.PixelHeight));
    }

    private void Aim(BraidAct a)
    {
        BraidLayout l = _layout;
        float ringX = l.RingX, ringY = l.RingY, meet = l.Meet, column = l.Column, tray = l.Tray;
        SKColor state = StateColor(255), white = BraidDraw.White;
        double stress = a.RingStress / 100, met = Soft(0.8, 1, Mean(a.Grow));

        // strands, ring and plait are lamps over the water; their light breathes very slowly, so the water is never quite still
        _sea.Dark(74, 52, 134, 1 - a.Dark);
        for (int i = 0; i < BraidAct.Strands; i++)
        {
            double strength = (0.10 + 0.50 * _lamp[i]) * a.Here[i];
            SKColor color = Mix(BraidDraw.Devices[i], BraidMaterial.Deep[i], 0.45);
            for (int s = 0; s < 6; s++)
            {
                double u = 0.05 + s * 0.16, y = l.Lane(i);
                if (a.Pull[i] > 0)
                    y = Lerp(y, l.Lane(a.LeadLane) + BraidBundle.Offset(a.Side[i]), a.Pull[i] * BraidBundle.Shape(u, Math.Abs(i - a.LeadLane)));
                y = Lerp(y, ringY, Soft(0.34, 1, u));
                // strands that run together light the water like one, so it keeps its color below them
                double breath = (1 + 0.30 * Math.Sin(a.Time * 0.27 + i * 1.9 - s * 0.8)) * (i == a.Lead ? 1 : 1 - 0.8 * a.Pull[i] * Soft(0.1, 0.4, u));
                _sea.Lamp(Lerp(BraidLayout.Root, meet, u), y, 100, 60, color, strength * breath * (1 - 0.7 * Soft(0.5, 1, u)) * (1 - Soft(a.Grow[i] - 0.1, a.Grow[i] + 0.05, u)));
            }
        }
        _sea.Lamp(ringX, ringY, 330, 290, Mix(Mix(BraidDraw.Memory, BraidDraw.Warm, _alarm), BraidDraw.Hot, _limit), (0.20 + 0.35 * stress) * (1 + 0.16 * Math.Sin(a.Time * 0.21)) * a.Ring);
        _sea.Lamp(meet - 30, ringY, 150, 130, BraidMaterial.Deep[0], 0.40 * met);
        _sea.Lamp(l.ForkEnd - 170, ringY, 260, 130, BraidMaterial.Deep[1], (0.10 + 0.4 * Math.Min(1, _powerLamp / 600)) * a.Plait);
        // three faint lights wander through the net
        for (int w = 0; w < 3; w++)
        {
            double x = 0.5 + 0.44 * Math.Sin(a.Time * (0.050 + 0.013 * w) + w * 2.1), y = 0.45 + 0.35 * Math.Sin(a.Time * (0.071 - 0.012 * w) + w * 1.3);
            _sea.Lamp(l.Width * x, l.Height * y, 300, 210, BraidMaterial.Deep[w], 0.20 * (1 - a.Dark));
        }
        // places of rest behind the texts
        _sea.Lamp(150, ringY, 220, 330 * l.LaneStep / 85, white, -0.16);
        _sea.Lamp(column + 160, ringY, 190, 330 * l.LaneStep / 85, white, -0.16);
        _sea.Lamp(l.Width / 2, tray + 82, 1100 * l.Width / 1920, 110, white, -0.13);
        _sea.Lamp(ringX, ringY, 105, 105, white, -0.20);

        SKColor heat = Heated(BraidDraw.Calm, BraidDraw.Warm, BraidDraw.Hot, _heat), heatDeep = Heated(BraidMaterial.DeepCalm, BraidMaterial.DeepWarm, BraidMaterial.DeepHot, _heat);
        double glow = _glow ? 1 : 0;
        _net.Aim(a, a.NetOpen);
        _aura.Aim(a, heat, heatDeep, glow);

        for (int i = 0; i < BraidAct.Strands; i++)
            _spots.Set(i, BraidLayout.Root + 4, l.Lane(i), 34, BraidDraw.Devices[i], glow * (0.20 + 0.16 * _lamp[i]) * a.Here[i] * Soft(0, 0.1, a.Grow[i]));
        _spots.Set(6, meet + 6, ringY, 92, Mix(BraidMaterial.Deep[0], BraidDraw.Cpu, 0.4), glow * 0.36 * met);
        _spots.Set(7, l.Leave + 2, ringY, 60, Mix(BraidMaterial.Deep[1], BraidDraw.Gpu, 0.4), glow * 0.28 * Soft(0, 0.15, a.Plait));
        _spots.Set(8, ringX, ringY, 150, state, glow * 0.16 * a.Show[BraidAct.Zone.Index]);
        _spots.Set(9, column + 36, tray + 48, 90, Heated(BraidDraw.Warm, BraidDraw.Warm, BraidDraw.Hot, _reserveHeat), glow * 0.2 * Math.Min(1, _reserveHeat) * a.Show[BraidAct.Zone.Tray]);
    }

    private static double Mean(double[] values)
    {
        double sum = 0;
        foreach (double v in values)
            sum += v;
        return sum / values.Length;
    }

    // ---------- the texts ----------

    private readonly Dictionary<double, (DashboardModel Values, BraidFacts Facts, double Way)> _ways = new();

    /// <summary>Draws the parts whose numbers are on their way, and those that show something new.</summary>
    private void Write(BraidAct a, FancyOptions o, float dpiScale, bool made, bool arrived, bool relit, double dt, Action<SKRectI> region)
    {
        BraidFancyTexts texts = _texts;
        texts.Rooms.Step(dt);
        texts.Goal = _model;
        texts.GoalFacts = _facts;
        texts.Options = o;
        texts.ButtonScale = Math.Max(1, dpiScale);
        texts.State = a.State;
        texts.StateColor = StateColor(12);
        texts.Lead = a.Lead;
        texts.IndexShown = a.Index;
        texts.Shares = a.Shares;
        texts.LoadOfGpu = a.LoadOfGpu;
        texts.HeatOf = a.HeatOf;
        texts.BusyThreads = a.BusyThreads;
        texts.MemoryFull = a.MemoryFull;
        texts.Reason = a.Reason;
        texts.WattTop = _wattTop;
        // the rule of the ring leaves after a while, in small steps
        texts.Explained = Math.Round(12 * Clamp((ExplainSeconds - o.SinceOpen) / 1.2, 0, 1)) / 12;
        double interval = Math.Max(0.1, _model.UpdateIntervalMs / 1000.0);
        texts.Silent = o.Previous != null && !o.ReducedMotion && o.SinceUpdate > Math.Max(3 * interval, 2) + 1 ? (int)o.SinceUpdate : 0;
        long look = BraidSheet.Key(o.ExitHover ? 1 : 0, o.CaptionButtons ? 1 : 0, o.CaptionMaximize ? 1 : 0, o.Maximized ? 1 : 0, o.WindowActive ? 1 : 0,
                                   o.CaptionHover == null ? -1 : (int)o.CaptionHover.Value, o.CaptionPressed ? 1 : 0, o.ReducedMotion ? 1 : 0, a.State, (uint)texts.StateColor, a.Lead, texts.Silent, _wattTop, texts.Explained, a.Reason, a.LoadOfGpu ? 1 : 0, a.HeatOf.GetHashCode(), a.BusyThreads, a.MemoryFull ? 1 : 0);
        for (int i = 0; i < BraidAct.Strands; i++)
        {
            texts.Joined[i] = a.Join[i] > 0.5;
            look = look * 2 + (texts.Joined[i] ? 1 : 0);
        }
        for (int i = 0; i < texts.Busy.Length; i++)
        {
            texts.Busy[i] = _net.Of(a.CoreWarm, i) > 0.5;
            look = look * 3 + (texts.Busy[i] ? 1 : 0);
        }

        bool all = arrived || made || relit || look != _look;
        _look = look;
        _ways.Clear();
        foreach (BraidPart part in texts.Parts)
        {
            if (all)
                part.Settled = false;
            if (relit)
                part.Sheet.Forget();
            double shown = a.Show[part.Zone], up = a.CountUp[part.Zone];
            int share = (int)(256 * shown + 0.5);
            bool faded = share != part.Share;
            part.Share = share;
            bool counting = part.Zone == BraidAct.Zone.Index && a.Counting;
            if ((!part.Settled || counting) && share > 0)
            {
                (DashboardModel values, BraidFacts facts, double way) = Way(part.Delay, o);
                texts.Values = values;
                texts.Facts = facts;
                texts.Words = way < 0.5 && o.Previous != null ? o.Previous : _model;
                texts.Reserve = Reserve(o.Previous, _model, way);
                texts.Up = up;
                part.Settled = way >= 1 && up >= 1 && !counting;
                part.Sheet.Begin();
                part.Build(part.Sheet);
                if (part.Sheet.Accept())
                {
                    _screen.Draw(part);
                    region(part.Area);
                    continue;
                }
            }
            if (faded)
            {
                _screen.Compose(part);
                region(part.Area);
            }
        }
    }

    private static (double, double) Reserve(DashboardModel before, DashboardModel now, double way)
    {
        if (now.Thermals.Count == 0)
            return (double.NaN, 0);
        ThermalEntry to = now.Thermals[0], from = way >= 1 || before == null || before.Thermals.Count == 0 ? to : before.Thermals[0];
        return (Lerp(from.Limit - from.Temp, to.Limit - to.Temp, way), Lerp(SystemMetrics.HeatShare(from.Temp, from.Limit), SystemMetrics.HeatShare(to.Temp, to.Limit), way));
    }

    /// <summary>The values of the parts that start with this delay: between the last reading and the new one.</summary>
    private (DashboardModel Values, BraidFacts Facts, double Way) Way(double delay, FancyOptions o)
    {
        if (_ways.TryGetValue(delay, out var known))
            return known;
        // shorter intervals get shorter ways, so all of them end before the next reading
        double length = Clamp(_model.UpdateIntervalMs / 1000.0, 0.25, 1);
        double way = o.Previous == null || o.ReducedMotion ? 1 : Soft(delay * length, (delay + GlideSeconds) * length, o.SinceUpdate);
        DashboardModel values = way >= 1 ? _model : FancyTween.Blend(o.Previous, _model, _ => way);
        if (way < 1)
            values.Thermals = Glide(o.Previous.Thermals, _model.Thermals, way);
        return _ways[delay] = (values, way >= 1 ? _facts : new BraidFacts(values), way);
    }

    /// <summary>Every part starts at its own last temperature, also when another one has become the hottest.</summary>
    private static List<ThermalEntry> Glide(List<ThermalEntry> before, List<ThermalEntry> now, double way)
    {
        var all = new List<ThermalEntry>(now.Count);
        foreach (ThermalEntry t in now)
        {
            ThermalEntry old = before.Find(b => b.Id == t.Id && b.Name == t.Name);
            all.Add(new ThermalEntry { Id = t.Id, Name = t.Name, Limit = t.Limit, Max = t.Max, Temp = old == null ? t.Temp : Lerp(old.Temp, t.Temp, way) });
        }
        return all;
    }

    // ---------- one frame ----------

    private static bool Meets(SKRectI a, SKRectI b) => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

    /// <summary>The still picture with all moving light over it, straight into the pixels of the window.</summary>
    private void Frame(SKCanvas c, int width, int height, BraidAct a, FancyOptions o, bool stretched, double dt)
    {
        var everything = new SKRectI(0, 0, _layout.PixelWidth, _layout.PixelHeight);
        SKRectI need = everything, moving = _moving;
        if (!stretched && c.GetDeviceClipBounds(out SKRectI clip))
            need = clip;
        bool reserve = a.Amber > 0 || a.Lit[BraidAct.Num.Headroom] > 0;
        if (reserve)
            moving = SKRectI.Union(moving, _amber);
        // light is added, so a place is always taken from the still picture as a whole before
        bool stage = Meets(need, moving), curves = Meets(need, _curves.Area);
        if (stage)
            need = SKRectI.Union(need, moving);
        if (curves)
            need = SKRectI.Union(need, _curves.Area);

        SKSurface surface = stretched ? null : c.Surface;
        using SKPixmap pixels = surface?.PeekPixels();
        bool direct = pixels != null && pixels.Width == _layout.PixelWidth && pixels.Height == _layout.PixelHeight && pixels.ColorType == SKColorType.Bgra8888;
        if (direct)
        {
            _picture.Attach(pixels.GetPixels(), pixels.RowBytes, pixels.Width, pixels.Height);
        }
        else
        {
            _own ??= new SKBitmap(new SKImageInfo(_layout.PixelWidth, _layout.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Opaque));
            _picture.Attach(_own);
            need = everything;
        }

        _picture.Copy(_screen.Still, need);
        // how far the time has gone on to the next reading
        double scroll = o.Previous == null || o.ReducedMotion ? 1 : Math.Min(1, o.SinceUpdate / Math.Max(0.1, o.ScrollPeriod));
        SKColor heat = Heated(BraidDraw.Calm, BraidDraw.Warm, BraidDraw.Hot, _heat);
        if (stage)
        {
            _picture.Limit(moving);
            _stage.Glow = _glow;
            _stage.Slot = _slot;
            _stage.WattScale = _wattScale;
            _stage.Grown = scroll;
            SKColor state = StateColor(255);
            _stage.Draw(_picture, a, _facts, heat, Heated(BraidMaterial.DeepCalm, BraidMaterial.DeepWarm, BraidMaterial.DeepHot, _heat), state, _warmth);
            _stage.DrawLit(_picture, a, state, heat);
            _stage.DrawAmber(_picture, a);
            _stage.DrawReserve(_picture, a, _reserveLevel == 0 ? BraidDraw.Mint : Heated(BraidDraw.Calm, BraidDraw.Warm, BraidDraw.Hot, _reserveHeat));
        }
        if (curves)
        {
            _picture.Limit(_curves.Area);
            _texts.Words = _model;
            _curves.Draw(_picture, o.ReducedMotion ? null : o.Previous, _model, scroll, _texts.ActivityTop, _texts.PowerTop, dt, a.Show[BraidAct.Zone.Tray], _glow);
        }
        if (direct)
            return;
        using SKImage image = SKImage.FromPixels(new SKImageInfo(_own.Width, _own.Height, SKColorType.Bgra8888, SKAlphaType.Opaque), _own.GetPixels(), _own.RowBytes);
        c.DrawImage(image, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear));
    }
}
