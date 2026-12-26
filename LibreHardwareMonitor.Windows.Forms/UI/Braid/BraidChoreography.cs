// K26K Hardware Monitor - decides from the values what moves in the Braid dashboard.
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
using LibreHardwareMonitor.Windows.Forms.Telemetry;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>Turns the stream of values into movement. All rules and numbers are at the top.</summary>
internal sealed class BraidChoreography
{
    // ---------------------------------------------------------------- the rules ----------------------------------------
    private const int S = BraidAct.Strands, Cpu = 0, Gpu = 1, Ram = 2, Fans = 3, Disk = 4, Net = 5;

    /// <summary>Decisions are taken on this even beat, so the number of pictures does not matter.</summary>
    private const double Beat = 0.125;
    /// <summary>Length of the start.</summary>
    public const double StartSeconds = 2.6;

    // -- when is a rise worth a light --
    // the smallest rise per strand (points of load) and the usual unrest that is assumed at least
    private static readonly double[] MinRise = { 2.0, 3.0, 0.5, 3.0, 4.0, 11.0 }, MinUnrest = { 0.7, 1.0, 0.12, 0.8, 1.2, 3.5 };
    // a rise of this size gets the full light
    private static readonly double[] FullRise = { 50, 50, 10, 35, 60, 75 };
    // a rise has to be this many times the usual unrest; every light shown lately (all strands / the same strand) asks for more
    private const double NeedCalm = 1.8, NeedPerLight = 0.55, NeedPerOwn = 0.8;
    // the longer nothing happened, the smaller a change may be: from HungerFrom to HungerTo seconds down to these shares
    private const double HungerFrom = 8, HungerTo = 18, HungerNeed = 0.55, HungerRise = 0.5;
    // how fast lights shown are forgotten
    private const double ForgetLight = 25, ForgetOwn = 40;
    // the light of the smallest event, and a light that does not wait for the one of a watt hour
    private const double SmallLight = 0.34, StrongLight = 0.55;
    // shortest distance between two lights, between two on the same strand (longer after every light there), between two watt hours,
    // longest wait of a light for its turn
    private const double LightGap = 0.9, StrandGap = 3.0, WattGap = 6, MaxWait = 1.6;

    // -- one light: every light in the picture comes in 0.25 s and is gone after 1.2 s --
    private const double FlareRise = 0.25, FlareFall = 0.75, PulseDelay = 0.12, PulseTravel = 1.0, AnswerFall = 0.95;
    // then once around the ring. Only what counts for the index runs around: drives and network end at the meeting point
    private const double RingTravel = 1.2;
    private static readonly double[] RingShare = { 1, 1, 1, 1, 0, 0 };

    // -- threads --
    private const double MinThread = 14, FullThread = 90, ThreadNeed = 2.2, ThreadPerLight = 0.6, ForgetThread = 20, ThreadGap = 1.5, ThreadRest = 5;

    // -- numbers: smallest change that counts, as value and as share, and the rest after a light --
    private const double NumberRest = 8, NumberLate = 1, NumberWait = 1.5, NumberFollow = 4, ForgetNumber = 60, MinStress = 5, MinWatt = 10, ShareWatt = 0.08, MinPart = 6;

    // -- folds --
    // memory and fans follow a cause, so they never lead; the network has a logarithmic scale and is high quickly
    private static readonly double[] JoinAt = { 70, 70, 70, 70, 70, 90 }, LeaveAt = { 60, 60, 60, 60, 60, 80 };
    private static readonly bool[] MayLead = { true, true, false, false, true, true };
    private const double JoinHold = 2, LeaveHold = 5, MinStay = 10, MinAway = 8, FoldGap = 1.2;
    // when the leader falls clearly below, the load is over and the bundle opens soon
    private const double OverAt = 40, OverHold = 2, OverStay = 4;
    private const double LeaderAhead = 10, LeaderHold = 8, LeaderRest = 20;
    private const double SwingIn = 1.5, SwingOut = 1.9, SwingLane = 0.12, LeaderSwing = 2.4;

    // -- the state: see BraidVerdict --
    private const double AmberGrow = 1.8, AmberBack = 2.6, AmberDelay = 0.35;

    // -- the numbers of the ring --
    // a change of the index from this size on waits for its light; then number, section, color, word and reason change together
    private const double WaitFrom = 5, CountSeconds = 0.6, CountDelay = 0.1;
    // while the numbers count the lit length of the ring follows as quickly as they do
    private const double PartQuick = 0.17;

    // -- the flow in pixels per second: from no load to full load; the root makes 1 to 5 % visible --
    private const double FlowLow = 13, FlowHigh = 50, OutLow = 16, OutHigh = 50, OutFullWatt = 500;
    // memory is held, it does not flow: its strand always has the slowest speed
    private static readonly double[] FlowShare = { 1, 1, 0, 0.85, 1, 0.8 };
    private const double FlowEase = 1.6;
    // light points on the cords of the ring, by the index
    private const double RingLow = 8, RingHigh = 26;
    // no new values for so many intervals (at least so many seconds): everything that flows runs out and stands still
    private const double StaleIntervals = 3, StaleSeconds = 2;
    // how the lit length of the ring, of the small rings and their calm size follow the values (two soft steps of this length)
    private const double PartEase = 0.7, CoreEase = 0.2, CoreCalmEase = 1.8, CoreWarmEase = 0.12, StressEase = 2.5;
    // width and brightness follow the load in two soft steps of this length
    private const double BodyEase = 0.7;
    private const double TraceEase = 0.4;
    // the fine life of a strand: the smallest unrest that still becomes light and shade, in points of load. Graphics card and
    // fans show their power (watt) and their speed (turns per minute) as well, when the load itself does not move
    private static readonly double[] FineLoad = { 0.35, 0.4, 0.012, 0.3, 0.35, 1.5 };
    private const double FineGpuWatt = 0.08, FineRpm = 4, FineShare = 0.55;
    private const double StrandLength = 480, PlaitLength = 440;

    // -------------------------------------------------------------- small parts ----------------------------------------

    /// <summary>Soft start and soft end between a and b.</summary>
    private static double Soft(double a, double b, double x)
    {
        double t = (x - a) / (b - a);
        return t <= 0 ? 0 : t >= 1 ? 1 : t * t * t * (t * (6 * t - 15) + 10);
    }

    private static double Bound(double v, double low, double high) => v < low ? low : v > high ? high : v;
    private static bool Has(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    private static double Part(double dt, double length) => 1 - Math.Exp(-dt / length);

    /// <summary>Two low passes in a row: no corner, no jump. Exact for every step length.</summary>
    private struct Glide
    {
        private double _x;
        public double Now, To;
        public void Jump(double v) { _x = Now = To = v; }
        public void Move(double dt, double ease)
        {
            double e = Math.Exp(-dt / ease), d = _x - To;
            Now = To + (Now - To + d * dt / ease) * e;
            _x = To + d * e;
        }
    }

    /// <summary>A speed that follows its goal softly, and the way it has made. Exact for every step length.</summary>
    private struct Flow
    {
        public double Speed, To, Way;
        public void Move(double dt, double ease)
        {
            double e = Math.Exp(-dt / ease);
            Way += To * dt + (Speed - To) * ease * (1 - e);
            Speed = To + (Speed - To) * e;
        }
    }

    /// <summary>A movement from one place to another with soft ends.</summary>
    private struct Swing
    {
        private double _from, _at, _length;
        public double To;
        public void Jump(double v) { _from = To = v; _length = 0; }
        public void Start(double to, double at, double length, double from) { _from = from; To = to; _at = at; _length = length; }
        public double At(double t) => _length <= 0 || t >= _at + _length ? To : _from + (To - _from) * Soft(_at, _at + _length, t);
        public double End => _at + _length;
    }

    /// <summary>Light that comes quickly and goes slowly. It is ordered ahead of time (when a light sets out, its answer is known),
    /// so up to four may be waiting or fading at once.</summary>
    private struct Spark
    {
        private double _a, _b, _c, _d, _sa, _sb, _sc, _sd;
        public void Start(double at, double strength)
        {
            _d = _c; _sd = _sc;
            _c = _b; _sc = _sb;
            _b = _a; _sb = _sa;
            _a = at; _sa = strength;
        }
        public void Clear() { _sa = _sb = _sc = _sd = 0; }
        public double At(double t, double rise, double fall) => Math.Max(
            Math.Max(One(t - _a, _sa, rise, fall), One(t - _b, _sb, rise, fall)),
            Math.Max(One(t - _c, _sc, rise, fall), One(t - _d, _sd, rise, fall)));
        private static double One(double x, double s, double rise, double fall) => s <= 0 || x <= 0 || x >= rise + fall ? 0 : s * Soft(0, rise, x) * (1 - Soft(rise, rise + fall, x));
    }

    /// <summary>What is usual for one value at the moment.</summary>
    private struct Habit
    {
        /// <summary>Level: where the value comes from, falls quickly and rises slowly. Usual: long mean. Unrest: usual size of the steps.</summary>
        public double Level, Usual, Unrest;
        public bool Known;
        private double _fine;
        public void Begin(double v, double unrest) { Level = Usual = v; if (Unrest <= 0) Unrest = unrest; Known = true; }

        /// <summary>Light (more than usual) and shade (less than usual) of a value, measured by its own fine unrest.</summary>
        public double Shade(double v, double dt, double least)
        {
            double off = v - Usual, size = Math.Min(Math.Abs(off), 4 * _fine + least);
            double over = off / (1.6 * _fine + 1.5 * least);
            _fine += (size - _fine) * Part(dt, size > _fine ? 20 : 60);
            return over > 0 ? over / (0.7 + over) : Math.Max(-0.35, 0.4 * over);
        }

        public void Learn(double v, double dt, double least)
        {
            double step = Math.Min(Math.Abs(v - Level), 3 * Unrest + least);
            Unrest += (step - Unrest) * Part(dt, step > Unrest ? 14 : 70);
            Unrest = Math.Max(Unrest, least);
            Level += (v - Level) * Part(dt, v > Level ? 10 : 3);
            // after a load the calm is quickly the usual state again, so idle does not stay dark
            Usual += (v - Usual) * Part(dt, v > Usual ? 45 : 15);
        }
    }

    /// <summary>The last readings, tied to the way of the light: a reading travels down the strand with the fibres.</summary>
    private sealed class Track
    {
        private const int Room = 256;
        private const double Step = 4;
        private readonly double[] _way = new double[Room], _level = new double[Room];
        private int _last = -1, _count;

        public void Mark(double way, double level)
        {
            if (_count > 0 && way - _way[_last] < Step)
                return;
            _last = (_last + 1) % Room;
            _way[_last] = way;
            _level[_last] = level;
            if (_count < Room)
                _count++;
        }

        public void Read(double way, double level, double length, double[] into, double scale)
        {
            double newerWay = way, newer = level;
            int left = _count, at = _last;
            for (int k = 0; k < into.Length; k++)
            {
                double w = way - length * k / (into.Length - 1);
                while (left > 0 && _way[at] > w)
                {
                    newerWay = _way[at];
                    newer = _level[at];
                    at = at == 0 ? Room - 1 : at - 1;
                    left--;
                }
                if (left == 0)
                {
                    into[k] = _count == 0 ? 0 : scale * newer;
                    continue;
                }
                double span = newerWay - _way[at];
                into[k] = scale * (span <= 0 ? newer : _level[at] + (newer - _level[at]) * (w - _way[at]) / span);
            }
        }
    }

    // ------------------------------------------------------------------ state ------------------------------------------

    private readonly BraidAct _act = new(), _still = new();

    // time: _t runs inside, never backwards and without long gaps; _shift leads back to the time of the caller
    private double _t, _outer = double.NaN, _shift, _setAt = double.NaN, _interval = 1;
    private long _beats;
    private DashboardModel _model;
    private bool _new;

    private double _openAt = double.NaN, _quietUntil;
    private readonly int[] _order = new int[S];

    // strands
    private readonly double[] _load = new double[S], _watt = new double[BraidAct.Plies];
    private readonly bool[] _there = new bool[S], _reads = new bool[S];
    private readonly Glide[] _body = new Glide[S], _here = new Glide[S], _level = new Glide[S], _wattLevel = new Glide[BraidAct.Plies], _wattBody = new Glide[BraidAct.Plies];
    private readonly Flow[] _flow = new Flow[S];
    private readonly Habit[] _habit = new Habit[S], _wattHabit = new Habit[BraidAct.Plies];
    private Habit _gpuWatt, _rpm;
    private readonly Track[] _track = new Track[S], _wattTrack = new Track[BraidAct.Plies];
    private Flow _time, _out, _breath, _amberRun, _ringFlow;
    private Glide _power, _stressCalm;
    private readonly Glide[] _part = new Glide[4];
    private readonly double[] _partGoal = new double[4];
    private readonly Swing[] _count = new Swing[5];
    // the last light to the ring arrives; the ring waits until; it follows quickly until
    private double _answer = -99, _wait = -99, _quick = -99;
    private bool _counts;
    private readonly BraidVerdict _verdict = new();
    private int _reason = -1;
    // whose load and whose heat the index counts: known with the reading, shown when half of the way is counted
    private bool _loadOfGpu, _nextOfGpu;
    private string _heatOf = "", _nextHeat = "";
    private double _nameAt = -99;
    private Glide[] _core = new Glide[0], _coreCalm = new Glide[0], _coreWarm = new Glide[0];
    private BraidHold[] _coreHold = new BraidHold[0];
    private bool _memoryFull;

    // lights
    private struct Wish { public bool On; public double At, Rise, Times, Light; }
    private readonly Wish[] _wish = new Wish[S];
    private struct Runner { public int D; public double At, Light; }
    private readonly Runner[] _runner = new Runner[12];
    private int _nextRunner;
    private double _shown, _lastStrand = -99, _lastLight = -99;
    private readonly double[] _ringAt = new double[BraidAct.RingLights], _ringLight = new double[BraidAct.RingLights];
    private int _nextRing;
    private readonly double[] _own = new double[S], _lastOwn = new double[S];
    private readonly Spark[] _flare = new Spark[S], _quarter = new Spark[4], _lit = new Spark[BraidAct.Num.Count];
    private Spark _knot, _ringSpark;
    private double _heatPart, _heatAt = -99, _loadPart;

    // watt hours
    private double _energy = double.NaN, _unit = 1, _wattAt = -99, _wattLight, _wattWish = double.NaN, _wattWishLight;

    // threads
    private Habit[] _threadHabit = new Habit[0];
    private double[] _threadRise = new double[0], _threadLast = new double[0];
    private Spark[] _thread = new Spark[0];
    private double _threadShown, _lastThread = -99;
    private int _bestThread = -1;
    private double _bestTimes;

    // numbers: stress, power, headroom, cpu watt, gpu watt, rest watt
    private readonly double[] _number = new double[6], _said = new double[6], _saidAt = new double[6], _numberUnrest = new double[6], _saidOften = new double[6];
    // when nothing was left to say about a number for the last time, and until when it only follows another one
    private readonly double[] _allSaid = new double[6], _follows = new double[6];
    private double _wattChange, _heatOften;
    // a fold and a change of the state are told to the end before numbers and heat light up
    private double _listen;
    private const double Tale = 2.4;
    private static readonly int[] NumberId = { BraidAct.Num.Stress, BraidAct.Num.Power, BraidAct.Num.Headroom, BraidAct.Num.CpuWatt, BraidAct.Num.GpuWatt, BraidAct.Num.RestWatt };
    // the light walks through the picture in the order of cause and effect: index, power, heat
    private static readonly double[] NumberDelay = { 0.95, 1.35, 1.75, 1.5, 1.5, 1.5 };

    // folds
    private readonly double[] _high = new double[S], _low = new double[S], _changed = new double[S], _foldAt = new double[S];
    private readonly bool[] _in = new bool[S];
    private readonly Swing[] _pull = new Swing[S], _side = new Swing[S];
    private Swing _lane;
    private int _lead = -1;
    private double _leadFlip = -99, _rivalSince = double.NaN, _leadChanged = -99, _stage;
    private int _rival = -1, _leadBefore = -1;

    // state
    private int _state;
    private double _tightAt = -99, _tightLight;
    private Swing _amber, _hot;
    private double _amberFrom;

    public BraidChoreography()
    {
        for (int i = 0; i < S; i++)
        {
            _track[i] = new Track();
            _order[i] = i;
            _lastOwn[i] = _foldAt[i] = _changed[i] = -99;
            _high[i] = _low[i] = double.NaN;
        }
        for (int i = 0; i < BraidAct.Plies; i++)
            _wattTrack[i] = new Track();
        for (int i = 0; i < 6; i++)
        {
            _said[i] = double.NaN;
            _saidAt[i] = -99;
        }
        _amber.Jump(0);
        _hot.Jump(0);
        _time.Speed = _time.To = 1;
    }

    // ---------------------------------------------------------------- the time -----------------------------------------

    /// <summary>
    /// Brings the inner time to <paramref name="now"/>. A clock that goes back counts as standing still. After a pause (PC
    /// asleep, window hidden, clock jumped ahead) the picture goes on where it was, and what changed meanwhile comes without lights.
    /// </summary>
    private void Go(double now)
    {
        if (!Has(now))
            now = Has(_outer) ? _outer : 0;
        if (!Has(_outer))
        {
            _outer = now;
            _shift = now;
            return;
        }

        double step = now - _outer;
        _outer = now;
        if (step <= 0)
        {
            _shift = now - _t;
            return;
        }
        if (step > Math.Max(5, 3 * _interval))
        {
            Settle();
            step = Beat;
        }
        double end = _t + step;
        while ((_beats + 1) * Beat <= end)
        {
            Move((_beats + 1) * Beat - _t);
            _beats++;
            _t = _beats * Beat;
            _shift = now - end;
            Decide();
        }
        Move(end - _t);
        _t = end;
        _shift = now - _t;
    }

    private void Move(double dt)
    {
        if (dt <= 0)
            return;
        for (int i = 0; i < S; i++)
        {
            _body[i].Move(dt, BodyEase);
            _here[i].Move(dt, 0.4);
            _level[i].Move(dt, TraceEase);
            _flow[i].Move(dt, FlowEase);
        }
        for (int j = 0; j < BraidAct.Plies; j++)
        {
            _wattLevel[j].Move(dt, TraceEase);
            _wattBody[j].Move(dt, BodyEase);
        }
        _power.Move(dt, BodyEase);
        _time.Move(dt, 2);
        _out.Move(dt, FlowEase);
        _breath.Move(dt, 3);
        _amberRun.Move(dt, 2);
        _ringFlow.Move(dt, FlowEase);
        _stressCalm.Move(dt, StressEase);
        for (int q = 0; q < 4; q++)
            _part[q].Move(dt, _t < _quick ? PartQuick : PartEase);
        for (int k = 0; k < _core.Length; k++)
        {
            _core[k].Move(dt, CoreEase);
            _coreCalm[k].Move(dt, CoreCalmEase);
            _coreWarm[k].Move(dt, CoreWarmEase);
        }
    }

    /// <summary>After a pause: all lights are over, everything learned stays, the next values arrive quietly.</summary>
    private void Settle()
    {
        _new = false;
        _quietUntil = _t + 3;
        _nextRunner = 0;
        for (int i = 0; i < _runner.Length; i++)
            _runner[i].Light = 0;
        for (int k = 0; k < BraidAct.RingLights; k++)
            _ringLight[k] = 0;
        for (int i = 0; i < S; i++)
        {
            _wish[i].On = false;
            _habit[i].Known = false;
            _flare[i].Clear();
            _foldAt[i] = -99;
            _pull[i].Jump(_pull[i].To);
            _side[i].Jump(_side[i].To);
        }
        for (int i = 0; i < 4; i++)
            _quarter[i].Clear();
        for (int i = 0; i < _lit.Length; i++)
            _lit[i].Clear();
        for (int i = 0; i < _thread.Length; i++)
        {
            _thread[i].Clear();
            _threadHabit[i].Known = false;
        }
        for (int i = 0; i < 6; i++)
            _said[i] = double.NaN;
        for (int j = 0; j < BraidAct.Plies; j++)
            _wattHabit[j].Known = false;
        _gpuWatt.Known = _rpm.Known = false;
        _knot.Clear();
        _ringSpark.Clear();
        _tightLight = 0;
        _answer = _wait = _quick = -99;
        _lane.Jump(_lane.To);
        _amber.Jump(_amber.To);
        _hot.Jump(_hot.To);
        _wattWish = double.NaN;
        _wattAt = -99;
        _energy = double.NaN;
        _setAt = _model == null ? double.NaN : _t;
        _bestThread = -1;
        if (Has(_openAt) && _t - _openAt < StartSeconds)
            _openAt = _t - StartSeconds;
    }

    // --------------------------------------------------------------- new values ----------------------------------------

    /// <summary>Plays the start. Call it when the dashboard becomes visible.</summary>
    public void Open(double now)
    {
        Go(now);
        Settle();
        for (int i = 0; i < S; i++)
            _here[i].Jump(_here[i].To);
        _openAt = _model == null ? double.PositiveInfinity : _t;
        _quietUntil = _t + StartSeconds + 0.6;
        _stage = _quietUntil;
        Arrange();
    }

    /// <summary>Takes a new model. The same object again is no new reading.</summary>
    public void Set(DashboardModel m, double now)
    {
        Go(now);
        if (m == null || ReferenceEquals(m, _model))
            return;

        _interval = Bound(m.UpdateIntervalMs / 1000.0, 0.1, 600);
        double dt = Has(_setAt) ? Bound(_t - _setAt, 0.01, 600) : _interval;
        // with a long interval "usual" needs a few readings as well
        double learn = Math.Min(dt, Math.Max(1, dt / 4));
        _setAt = _t;
        bool first = _model == null;
        _model = m;
        _new = true;

        Strands(m, learn);
        Threads(m, learn);
        Power(m, learn);
        Numbers(m);
        Index(m, first);
        Pace(m);

        if (first)
        {
            for (int i = 0; i < S; i++)
            {
                _body[i].Jump(_reads[i] ? _load[i] : 0);
                _here[i].Jump(_here[i].To);
                _flow[i].Speed = _flow[i].To;
            }
            _power.Jump(_power.To);
            for (int j = 0; j < BraidAct.Plies; j++)
                _wattBody[j].Jump(_wattBody[j].To);
            _out.Speed = _out.To;
            _breath.Speed = _breath.To;
            _ringFlow.Speed = _ringFlow.To;
            _stressCalm.Jump(_stressCalm.To);
            for (int q = 0; q < 4; q++)
            {
                _part[q].Jump(_partGoal[q]);
                _count[q].Jump(_partGoal[q]);
            }
            _count[4].Jump(_stressCalm.To);
            _counts = false;
            _reason = _verdict.Reason;
            _loadOfGpu = _nextOfGpu;
            _heatOf = _nextHeat;
            _amberRun.Speed = _amberRun.To;
            _quietUntil = Math.Max(_quietUntil, _t + 2.5);
            InPlace();
            if (double.IsPositiveInfinity(_openAt))
            {
                _openAt = _t;
                _quietUntil = _stage = _t + StartSeconds + 0.6;
            }
            Arrange();
        }
    }

    private void Strands(DashboardModel m, double learn)
    {
        for (int i = 0; i < S; i++)
        {
            _there[i] = false;
            _load[i] = double.NaN;
        }
        if (m.Tiles != null)
        {
            for (int k = 0; k < m.Tiles.Count; k++)
            {
                HardwareTile tile = m.Tiles[k];
                int i = tile == null ? -1 : Lane(tile.Kind);
                if (i < 0)
                    continue;
                _there[i] = true;
                _load[i] = tile.Load;
            }
        }
        // fans that no board reports, for example those of a graphics card
        if (!_there[Fans] && m.FanCount > 0)
        {
            _there[Fans] = true;
            _load[Fans] = m.FanEffort;
        }
        // a speed that is only compared with the fastest one so far is no load: the strand keeps a usual width
        if (!m.FanEffortMeasured && Has(_load[Fans]))
            _load[Fans] = 30;

        for (int i = 0; i < S; i++)
        {
            double v = _load[i];
            _reads[i] = _there[i] && Has(v);
            _here[i].To = _reads[i] ? 1 : _there[i] ? 0.35 : 0;
            if (!_reads[i])
            {
                _load[i] = 0;
                _body[i].To = 0;
                _level[i].To = 0;
                _habit[i].Known = false;
                _wish[i].On = false;
                continue;
            }

            _load[i] = v = Bound(v, 0, 100);
            _body[i].To = v;
            if (!_habit[i].Known)
            {
                _habit[i].Begin(v, 2 * MinUnrest[i]);
                continue;
            }

            double rise = v - _habit[i].Level, times = rise / _habit[i].Unrest;
            double light = Brightness(rise / FullRise[i]);
            // a further rise within the wait replaces the first one
            if (rise >= MinRise[i] * HungerRise && (!_wish[i].On || light >= _wish[i].Light))
            {
                _wish[i].At = _wish[i].On ? _wish[i].At : _t;
                _wish[i].On = true;
                _wish[i].Times = times;
                _wish[i].Rise = rise;
                _wish[i].Light = light;
            }

            double shade = _habit[i].Shade(v, learn, FineLoad[i]);
            if (i == Gpu)
                shade = Finer(shade, ref _gpuWatt, m.GpuPower, learn, FineGpuWatt);
            else if (i == Fans)
                shade = Finer(shade, ref _rpm, m.FanAvgRpm, learn, FineRpm);
            _level[i].To = shade;
            _habit[i].Learn(v, learn, MinUnrest[i]);
        }
    }

    /// <summary>The second, finer value of a device speaks softly, and only when it says more than the load.</summary>
    private static double Finer(double shade, ref Habit habit, double v, double dt, double least)
    {
        if (!Has(v))
        {
            habit.Known = false;
            return shade;
        }
        if (!habit.Known)
        {
            habit.Begin(v, least);
            return shade;
        }
        double fine = FineShare * habit.Shade(v, dt, least);
        habit.Learn(v, dt, least);
        return Math.Abs(fine) > Math.Abs(shade) ? fine : shade;
    }

    /// <summary>Small events stay visible, big ones are clearly brighter.</summary>
    private static double Brightness(double share) => SmallLight + (1 - SmallLight) * Math.Pow(Bound(share, 0, 1), 0.7);

    private static int Lane(string kind)
    {
        switch (kind)
        {
            case "cpu": return Cpu;
            case "gpu": return Gpu;
            case "ram": return Ram;
            case "fans": return Fans;
            case "disk": return Disk;
            case "net": return Net;
            default: return -1;
        }
    }

    private void Threads(DashboardModel m, double learn)
    {
        double[] v = m.CoreLoads;
        int n = v == null ? 0 : v.Length;
        if (n != _thread.Length)
        {
            _thread = new Spark[n];
            _threadHabit = new Habit[n];
            _threadRise = new double[n];
            _threadLast = new double[n];
            for (int i = 0; i < n; i++)
                _threadLast[i] = -99;
            _core = new Glide[n];
            _coreCalm = new Glide[n];
            _coreWarm = new Glide[n];
            _coreHold = new BraidHold[n];
            for (int i = 0; i < n; i++)
            {
                _core[i].Jump(Has(v[i]) ? Bound(v[i], 0, 100) : 0);
                _coreCalm[i].Jump(_core[i].To);
                _coreHold[i].Begin(_core[i].To);
                _coreWarm[i].Jump(_coreHold[i].On ? 1 : 0);
            }
            foreach (BraidAct a in new[] { _act, _still })
            {
                a.Core = new double[n];
                a.CoreLoad = new double[n];
                a.CoreCalm = new double[n];
                a.CoreWarm = new double[n];
            }
        }
        _bestThread = -1;
        _bestTimes = 0;
        for (int i = 0; i < n; i++)
        {
            _threadRise[i] = 0;
            _core[i].To = _coreCalm[i].To = Has(v[i]) ? Bound(v[i], 0, 100) : 0;
            _coreHold[i].Read(_core[i].To);
            _coreWarm[i].To = _coreHold[i].On ? 1 : 0;
            if (!Has(v[i]))
            {
                _threadHabit[i].Known = false;
                continue;
            }
            if (!_threadHabit[i].Known)
            {
                _threadHabit[i].Begin(v[i], 5);
                continue;
            }
            double rise = v[i] - _threadHabit[i].Level, times = rise / _threadHabit[i].Unrest;
            _threadRise[i] = rise;
            // only the one that stands out most competes, so 6 and 64 threads give the same number of lights
            if (rise >= MinThread && times * (0.5 + rise / 100) > _bestTimes && _t - _threadLast[i] >= ThreadRest)
            {
                _bestTimes = times * (0.5 + rise / 100);
                _bestThread = i;
            }
            _threadHabit[i].Learn(v[i], learn, 3);
        }
    }

    private void Power(DashboardModel m, double learn)
    {
        for (int j = 0; j < BraidAct.Plies; j++)
        {
            double w = j == 0 ? m.CpuPower : j == 1 ? m.GpuPower : m.OtherPower;
            _wattBody[j].To = _watt[j] = w = Has(w) ? Math.Max(0, w) : 0;
            if (!_wattHabit[j].Known)
            {
                _wattHabit[j].Begin(w, 1);
                continue;
            }
            _wattLevel[j].To = _wattHabit[j].Shade(w, learn, 0.1 + 0.004 * _wattHabit[j].Usual);
            _wattHabit[j].Learn(w, learn, 0.4);
        }

        // one light for every full watt hour; the unit fits to the power, so that one comes every 8 to 55 seconds
        double total = Has(m.TotalPower) ? m.TotalPower : 0, e = m.SessionEnergyWh;
        if (total > 1)
        {
            double pause = _unit * 3600 / total;
            if (pause < 8 && _unit < 500)
                _unit = NextUnit(_unit, true);
            else if (pause > 55 && _unit > 0.05)
                _unit = NextUnit(_unit, false);
        }
        if (!Has(e))
        {
            _energy = double.NaN;
            return;
        }
        if (Has(_energy) && e > _energy)
        {
            double before = Math.Floor(_energy / _unit + 1e-9), after = Math.Floor(e / _unit + 1e-9);
            if (after > before)
            {
                _wattWish = _t;
                // every tenth one is brighter
                _wattWishLight = Math.Floor(after / 10) > Math.Floor(before / 10) ? 1 : 0.7;
            }
        }
        _energy = e;
    }

    private static double NextUnit(double u, bool up)
    {
        // 0.05 0.1 0.2 0.5 1 2 5 10 ...
        double ten = Math.Pow(10, Math.Floor(Math.Log10(u) + 1e-9)), lead = Math.Round(u / ten);
        return up ? (lead < 2 ? 2 : lead < 5 ? 5 : 10) * ten : lead > 2 ? 2 * ten : lead > 1 ? ten : 0.5 * ten;
    }

    private void Numbers(DashboardModel m)
    {
        double ease = Part(Math.Min(_interval, 60), 1.5);
        for (int k = 0; k < 6; k++)
        {
            double v = k == 0 ? m.Stress : k == 1 ? m.TotalPower : k == 2 ? m.ThermalHeadroom : k == 3 ? m.CpuPower : k == 4 ? m.GpuPower : m.OtherPowerEstimated ? double.NaN : m.OtherPower;
            if (!Has(v))
            {
                _said[k] = double.NaN;
                continue;
            }
            if (!Has(_said[k]))
            {
                _said[k] = _number[k] = v;
                continue;
            }
            double step = Math.Abs(v - _number[k]);
            _numberUnrest[k] += (Math.Min(step, 3 * _numberUnrest[k] + 1) - _numberUnrest[k]) * Part(_interval, step > _numberUnrest[k] ? 14 : 70);
            _number[k] += (v - _number[k]) * ease;
        }
    }

    private static double Percent(double v) => Has(v) ? Bound(v, 0, 100) : 0;

    private void Index(DashboardModel m, bool first)
    {
        _partGoal[0] = Percent(m.StressHeat);
        _partGoal[1] = Percent(m.StressFans);
        _partGoal[2] = Percent(m.StressMemory);
        _partGoal[3] = Percent(m.StressLoad);
        _stressCalm.To = Percent(m.Stress);
        _nextHeat = m.Thermals == null || m.Thermals.Count == 0 ? "" : BraidFacts.ShortPart(m.Thermals[0].Name);
        _counts = true;
        _loadPart = _partGoal[3];
        double heat = _partGoal[0], rest = NumberRest * (1 + _heatOften) - (_t - _heatAt);
        if (first || _t < _quietUntil || rest > NumberLate)
            _heatPart = heat;
        else if (Math.Abs(heat - _heatPart) >= MinPart && _t >= _listen && rest <= 0)
        {
            _heatAt = _t;
            _heatOften += 1;
            _quarter[0].Start(_t + 0.3, heat > _heatPart ? 0.7 : 0.35);
            _lit[BraidAct.Num.Heat].Start(_t + 0.3, heat > _heatPart ? 0.7 : 0.4);
            _heatPart = heat;
        }

        _verdict.Read(m);
        _nextOfGpu = _verdict.LoadOfGpu;
        _memoryFull = BraidMath.IsFull(m.MemoryLoad, _memoryFull);
    }

    /// <summary>The numbers of the ring set out: at once, or when the light that is on its way to the ring arrives there.</summary>
    private void Count()
    {
        double index = _count[4].At(_t);
        // only a new reading can begin to wait, and never twice in a row: the first light of a chain is the one that counts
        if (_new && _t > _wait + 1 && _answer > _t + CountDelay && (_stressCalm.To >= index + WaitFrom || _verdict.State > _state))
            _wait = _answer - 0.12;
        if (_t < _wait)
            return;
        _reason = _verdict.Reason;
        if (!_counts)
            return;
        _counts = false;
        double pace = Bound(_interval, 0.25, 1);
        if (Math.Abs(_stressCalm.To - index) >= WaitFrom)
            _quick = _t + 1.2 * pace;
        for (int q = 0; q < 5; q++)
        {
            double goal = q == 4 ? _stressCalm.To : _partGoal[q];
            if (q < 4)
                _part[q].To = goal;
            if (goal != _count[q].To)
                _count[q].Start(goal, _t, CountSeconds * pace, _count[q].At(_t));
        }
        _nameAt = _t + CountSeconds * pace / 2;
    }

    /// <summary>The goals of everything that flows.</summary>
    private void Pace(DashboardModel m)
    {
        for (int i = 0; i < S; i++)
            _flow[i].To = _reads[i] ? FlowLow + (FlowHigh - FlowLow) * FlowShare[i] * Math.Sqrt(_load[i] / 100) : 0;
        double total = Has(m.TotalPower) ? Math.Max(0, m.TotalPower) : 0, stress = Has(m.Stress) ? Bound(m.Stress / 100, 0, 1) : 0;
        _power.To = Math.Min(1, total / OutFullWatt);
        _out.To = OutLow + (OutHigh - OutLow) * Math.Sqrt(Math.Min(1, total / OutFullWatt));
        // one breath = 100 turns of the average fan; without fans one breath = 800 watt seconds
        double breath = Has(m.FanAvgRpm) && m.FanAvgRpm > 0 ? m.FanAvgRpm / 6000 : total / 800;
        _breath.To = Bound(breath, 0.09, 0.33);
        _ringFlow.To = RingLow + (RingHigh - RingLow) * Math.Sqrt(stress);
        _amberRun.To = 0.12 + 0.12 * Bound(Has(m.ThermalRatio) ? m.ThermalRatio : 0, 0, 1);
    }

    /// <summary>The strands start in the order of their load, the strongest first.</summary>
    private void Arrange()
    {
        for (int i = 0; i < S; i++)
            _order[i] = 0;
        for (int i = 0; i < S; i++)
            for (int k = 0; k < S; k++)
                if (_load[k] > _load[i] || (_load[k] == _load[i] && k < i))
                    _order[i]++;
    }

    /// <summary>Folds and state of the present values at once, without a movement.</summary>
    private void InPlace()
    {
        _state = _verdict.State;
        _amber.Jump(_state > 0 ? 1 : 0);
        _hot.Jump(_state > 1 ? 1 : 0);
        int busy = 0, top = -1;
        for (int i = 0; i < S; i++)
        {
            _in[i] = _reads[i] && _load[i] >= JoinAt[i];
            if (!_in[i])
                continue;
            busy++;
            if (MayLead[i] && (top < 0 || _load[i] > _load[top]))
                top = i;
        }
        if (busy < 2 || top < 0)
        {
            for (int i = 0; i < S; i++)
                _in[i] = false;
            _lead = _leadBefore = -1;
        }
        else
        {
            _lead = _leadBefore = top;
            _lane.Jump(top);
        }
        for (int i = 0; i < S; i++)
        {
            _pull[i].Jump(_in[i] ? 1 : 0);
            _side[i].Jump(_in[i] ? Rank(i, _lead) : 0);
        }
    }

    // --------------------------------------------------------------- decisions -----------------------------------------

    private void Decide()
    {
        _shown *= Math.Exp(-Beat / ForgetLight);
        _threadShown *= Math.Exp(-Beat / ForgetThread);
        double fade = Math.Exp(-Beat / ForgetNumber);
        for (int k = 0; k < 6; k++)
            _saidOften[k] *= fade;
        _heatOften *= fade;
        for (int i = 0; i < S; i++)
        {
            _own[i] *= Math.Exp(-Beat / ForgetOwn);
            _track[i].Mark(_flow[i].Way, _level[i].Now);
        }
        for (int j = 0; j < BraidAct.Plies; j++)
            _wattTrack[j].Mark(_out.Way, _wattLevel[j].Now);
        if (_model == null)
            return;

        // no new values: the flow runs out softly and stands still until they come again
        bool fresh = Has(_setAt) && _t - _setAt <= Math.Max(StaleSeconds, StaleIntervals * _interval) + Beat;
        _time.To = fresh ? 1 : 0;
        if (!fresh)
        {
            for (int i = 0; i < S; i++)
                _flow[i].To = 0;
            _out.To = _breath.To = _amberRun.To = _ringFlow.To = 0;
        }

        bool starting = Has(_openAt) && _t - _openAt < StartSeconds;
        // the light on the amber thread sets out from the ring when the thread has arrived
        if (_amber.To <= 0 || _t < _amber.End || starting)
            _amberFrom = _amberRun.Way;
        if (!starting)
            Folds();
        if (_t >= _quietUntil)
        {
            Lights();
            if (_new && _t >= _listen)
                NumberLights();
        }
        else
        {
            for (int k = 0; k < 6; k++)
                if (Has(_said[k]))
                    _said[k] = _number[k];
            for (int i = 0; i < S; i++)
                _wish[i].On = false;
            _wattWish = double.NaN;
        }
        Count();
        if (!starting)
            State();
        _new = false;
    }

    private void Lights()
    {
        // the watt hour waits longer than the others, because it is a count
        if (Has(_wattWish) && _t - _wattWish > 6)
            _wattWish = double.NaN;
        double hunger = Soft(HungerFrom, HungerTo, _t - _lastLight), least = 1 - (1 - HungerRise) * hunger, ask = 1 - (1 - HungerNeed) * hunger;
        int best = -1;
        for (int i = 0; i < S; i++)
        {
            if (!_wish[i].On)
                continue;
            if (_t - _wish[i].At > MaxWait)
            {
                _wish[i].On = false;
                continue;
            }
            if (_t - _lastOwn[i] < StrandGap * (1 + _own[i]) || _wish[i].Rise < MinRise[i] * least || _wish[i].Times < (NeedCalm + NeedPerLight * _shown + NeedPerOwn * _own[i]) * ask)
                continue;
            if (best < 0 || _wish[i].Light * _wish[i].Rise > _wish[best].Light * _wish[best].Rise)
                best = i;
        }
        // the cause goes before the count: a light on the plait does not hold back a strong one on a strand
        if (best >= 0)
        {
            if (_t >= _stage && _t - _lastStrand >= LightGap && (_t - _lastLight >= LightGap || _wish[best].Light >= StrongLight))
                Launch(best);
        }
        else if (Has(_wattWish) && _t >= _stage && _t - _lastLight >= LightGap && _t - _wattAt >= WattGap)
        {
            _wattAt = _t;
            _wattLight = _wattWishLight;
            _wattWish = double.NaN;
            _lastLight = _t;
            _shown += 0.4;
            _lit[BraidAct.Num.WattHours].Start(_t + 1.35, 0.35 + 0.65 * _wattLight);
        }

        if (_new && _bestThread >= 0 && _t - _lastThread >= ThreadGap && _bestTimes >= ThreadNeed + ThreadPerLight * _threadShown)
            LightThread(_bestThread, _t);
    }

    private void Launch(int i)
    {
        double light = _wish[i].Light, at = _t;
        _wish[i].On = false;
        _lastLight = _lastStrand = _lastOwn[i] = _t;
        _shown += 1;
        _own[i] += 1;
        if (i == Cpu)
        {
            // cause first: up to three threads that rose most light up, then the strand
            for (int n = 0; n < 3; n++)
            {
                int top = -1;
                for (int k = 0; k < _thread.Length; k++)
                    if (_threadRise[k] >= 8 && _t - _threadLast[k] > 1 && (top < 0 || _threadRise[k] > _threadRise[top]))
                        top = k;
                if (top < 0)
                    break;
                LightThread(top, _t + 0.06 * n);
                at = _t + 0.18;
            }
        }
        _flare[i].Start(at, light);
        _lit[BraidAct.Num.Device + i].Start(at, 0.35 + 0.65 * light);
        _runner[_nextRunner].D = i;
        _runner[_nextRunner].At = at + PulseDelay;
        _runner[_nextRunner].Light = light;
        _nextRunner = (_nextRunner + 1) % _runner.Length;
        Arrive(i, at + PulseDelay + PulseTravel, light);
        // from here on the new level counts, so that only a further rise is new
        _habit[i].Level = Math.Max(_habit[i].Level, _load[i]);
    }

    /// <summary>The meeting point always answers. What counts for the index runs on into the ring, once around it, and its section
    /// lights up when the light comes by.</summary>
    private void Arrive(int i, double at, double light)
    {
        _knot.Start(at - 0.12, light);
        if (RingShare[i] <= 0)
            return;
        _answer = Math.Max(_answer, at);
        _ringAt[_nextRing] = at;
        _ringLight[_nextRing] = light * RingShare[i];
        _nextRing = (_nextRing + 1) % BraidAct.RingLights;
        _ringSpark.Start(at, 0.14 * light);
        int q = i == Ram ? 2 : i == Fans ? 1 : _load[i] >= _loadPart - 0.5 ? 3 : -1;
        if (q < 0)
            return;
        // the light comes into the ring in the middle of the load, so that section answers at once
        double by = at + (q == 3 ? 0 : RingTravel * BraidSway.RunTo(q, _partGoal[q]));
        _quarter[q].Start(by, light);
        _lit[q == 2 ? BraidAct.Num.Memory : q == 1 ? BraidAct.Num.Fans : BraidAct.Num.Load].Start(by + 0.2, 0.7 * light);
    }

    private void LightThread(int k, double at)
    {
        double light = Brightness(_threadRise[k] / FullThread);
        _thread[k].Start(at, light);
        _threadLast[k] = _t;
        _lastThread = _t;
        _threadShown += 1;
        _threadHabit[k].Level = Math.Max(_threadHabit[k].Level, _threadHabit[k].Level + _threadRise[k]);
        _threadRise[k] = 0;
        if (k == _bestThread)
            _bestThread = -1;
    }

    private void NumberLights()
    {
        _wattChange = 0;
        for (int k = 3; k < 6; k++)
            if (Has(_said[k]))
                _wattChange = Math.Max(_wattChange, Math.Abs(_number[k] - _said[k]));
        for (int k = 0; k < 6; k++)
        {
            if (!Has(_said[k]))
                continue;
            // a number that lit up often lately rests longer; a change in that time is over before it could light up, and stays silent
            double rest = NumberRest * (1 + _saidOften[k]) - (_t - _saidAt[k]);
            if (rest > 0 || _t < _follows[k])
            {
                if (rest > NumberLate || _t < _follows[k])
                {
                    _said[k] = _number[k];
                    _allSaid[k] = _t;
                }
                continue;
            }
            double least = k == 0 ? MinStress : k == 2 ? 4 : Math.Max(MinWatt, ShareWatt * (k == 1 ? 1 : 1.5) * _said[k]);
            double change = Math.Abs(_number[k] - _said[k]), need = Math.Max(least, 2.2 * _numberUnrest[k]);
            if (change < need)
            {
                // a change that does not stand out from the unrest of its number soon stays silent as well
                if (change < least)
                    _allSaid[k] = _t;
                else if (_t - _allSaid[k] > NumberWait)
                    _said[k] = _number[k];
                continue;
            }
            _said[k] = _number[k];
            _allSaid[k] = _t;
            // of the shares of the power only the one that caused the change lights up, the others go along in silence
            if (k >= 3 && change < 0.6 * _wattChange)
            {
                _follows[k] = _t + NumberFollow;
                continue;
            }
            _saidAt[k] = _t;
            _saidOften[k] += 1;
            double light = Bound(0.45 + 0.55 * (change / need - 1) / 3, 0.45, 1);
            _lit[NumberId[k]].Start(_t + NumberDelay[k], light);
        }
    }

    private void State()
    {
        int next = _verdict.State;
        if (next == _state)
            return;

        bool quiet = _t < _quietUntil;
        if (next > _state)
        {
            // a light that is on its way arrives first, then the ring tightens and its numbers count
            if (!quiet && (_t < _wait || _t < _stage && _stage < _t + 1.3))
                return;
            if (!quiet)
            {
                _tightAt = _t;
                _tightLight = next == 2 ? 1 : 0.8;
                _stage = _t + 1.4;
                _listen = _t + Tale;
                _lit[BraidAct.Num.Stress].Start(_t + 0.1, 1);
                _lit[BraidAct.Num.Headroom].Start(_t + AmberDelay + AmberGrow, 1);
                _said[0] = _number[0];
                _saidAt[0] = _saidAt[2] = _t;
            }
            double grown = _amber.At(_t);
            if (_amber.To < 1)
                _amber.Start(1, _t + AmberDelay, AmberGrow * (1 - 0.7 * grown), grown);
        }
        else
        {
            if (next == 0)
                _amber.Start(0, _t, AmberBack, _amber.At(_t));
        }
        double hot = next == 2 ? 1 : 0;
        if (hot != _hot.To)
            _hot.Start(hot, _t + 0.2, 1.4, _hot.At(_t));
        _state = next;
    }

    // ----------------------------------------------------------------- folds -------------------------------------------

    /// <summary>Place in the bundle: the nearest lane is the innermost one, so strands of the bundle never cross.</summary>
    private int Rank(int i, int lead)
    {
        if (lead < 0 || i == lead)
            return 0;
        int side = i > lead ? 1 : -1, rank = 0;
        for (int k = lead + side; k != i + side; k += side)
            if (_in[k])
                rank++;
        return side * rank;
    }

    private void Folds()
    {
        bool parting = false;
        for (int i = 0; i < S; i++)
        {
            double v = _reads[i] ? _body[i].Now : 0;
            if (v >= JoinAt[i]) { if (!Has(_high[i])) _high[i] = _t; } else _high[i] = double.NaN;
            if (v < LeaveAt[i]) { if (!Has(_low[i])) _low[i] = _t; } else _low[i] = double.NaN;
            parting |= _in[i] && Leaves(i);
        }
        // as soon as one leaves, the others that have become calm do not count any more: a bundle that ends opens in one movement
        int busy = 0;
        bool leader = false;
        for (int i = 0; i < S; i++)
        {
            if (!(_in[i] ? !parting || !Has(_low[i]) && !Leaves(i) : Joins(i)))
                continue;
            busy++;
            leader |= MayLead[i];
        }
        // memory and fans alone are no bundle
        if (!leader)
            busy = 0;

        // first those that leave: quietly, no light
        if (_lead >= 0)
        {
            if (busy < 2)
            {
                bool moved = false;
                for (int i = 0; i < S; i++)
                {
                    if (!_in[i])
                        continue;
                    if (i != _lead)
                    {
                        if (_pull[i].End > _t)
                            return;
                        moved = true;
                    }
                }
                if (_lane.End > _t)
                    return;
                for (int i = 0; i < S; i++)
                    if (_in[i])
                        Release(i);
                _lead = -1;
                if (moved)
                    _stage = Math.Max(_stage, _t + 1);
                return;
            }
            for (int i = 0; i < S; i++)
            {
                if (!_in[i] || !Leaves(i) || _pull[i].End > _t || _lane.End > _t)
                    continue;
                if (i == _lead)
                {
                    // the leader stays where it is, the others move on to the next strongest that may lead
                    int heir = Strongest(i);
                    if (heir < 0)
                        continue;
                    Release(i);
                    Follow(heir);
                }
                else
                {
                    Release(i);
                    Sort(SwingOut);
                }
                return;
            }
            Rival();
        }

        // then one new device at a time, the strongest first
        if (busy < 2 || _t < _stage || _lane.End > _t)
            return;
        if (_lead < 0)
        {
            for (int i = 0; i < S; i++)
                if (_pull[i].End > _t)
                    return;
            int top = -1;
            for (int i = 0; i < S; i++)
                if (MayLead[i] && Joins(i) && (top < 0 || _body[i].Now > _body[top].Now))
                    top = i;
            if (top < 0)
                return;
            _lead = _leadBefore = top;
            _in[top] = true;
            _changed[top] = _t;
            _lane.Jump(top);
            _side[top].Jump(0);
            _pull[top].Jump(1);
        }
        int next = -1;
        for (int i = 0; i < S; i++)
            if (!_in[i] && Joins(i) && _pull[i].End <= _t && (next < 0 || _body[i].Now > _body[next].Now))
                next = i;
        if (next < 0)
            return;

        bool quiet = _t < _quietUntil;
        _in[next] = true;
        _changed[next] = _t;
        _side[next].Jump(Rank(next, _lead));
        _pull[next].Start(1, _t + 0.12, SwingIn + SwingLane * (Math.Abs(next - _lead) - 1), 0);
        Sort(SwingIn);
        _stage = _t + FoldGap;
        if (!quiet)
        {
            _foldAt[next] = _t;
            _listen = _t + Tale;
            _lastLight = _lastStrand = _lastOwn[next] = _t;
            _shown += 1;
            _lit[BraidAct.Num.Device + next].Start(_t, 1);
            Arrive(next, _t + FoldRun + PulseTravel, 0.8);
        }
    }

    // the light of a fold leaves when the strand is half on its way and reaches the bundle together with it
    private const double FoldRun = 0.55;

    private bool Joins(int i) => _reads[i] && Has(_high[i]) && _t - _high[i] >= JoinHold && _t - _changed[i] >= MinAway;

    private bool Leaves(int i)
    {
        bool over = _lead >= 0 && (!_reads[_lead] || _body[_lead].Now < OverAt);
        // two readings at least
        double hold = over ? Math.Min(LeaveHold, Math.Max(OverHold, 2 * _interval)) : LeaveHold, stay = over ? OverStay : MinStay;
        return !_reads[i] || (Has(_low[i]) && _t - _low[i] >= hold && _t - _changed[i] >= stay);
    }

    private void Release(int i)
    {
        _in[i] = false;
        _changed[i] = _t;
        // the leader lies in its own lane: nothing moves when it is released
        if (i == _lead)
        {
            _pull[i].Jump(0);
            return;
        }
        _pull[i].Start(0, _t, SwingOut + SwingLane * (Math.Abs(i - _lane.To) - 1), _pull[i].At(_t));
    }

    private int Strongest(int except)
    {
        int top = -1;
        for (int i = 0; i < S; i++)
            if (_in[i] && MayLead[i] && i != except && (top < 0 || _body[i].Now > _body[top].Now))
                top = i;
        return top;
    }

    private void Sort(double length)
    {
        for (int i = 0; i < S; i++)
        {
            if (!_in[i])
                continue;
            int rank = Rank(i, _lead);
            if (_side[i].To != rank)
                _side[i].Start(rank, _t, length, _side[i].At(_t));
        }
    }

    /// <summary>The bundle moves to another leader: one slow movement of all, no light.</summary>
    private void Follow(int next)
    {
        if (next < 0)
        {
            _lead = -1;
            return;
        }
        _leadBefore = _lead;
        _lead = next;
        _leadChanged = _t;
        _leadFlip = _t + LeaderSwing / 2;
        _lane.Start(next, _t, LeaderSwing, _lane.At(_t));
        Sort(LeaderSwing);
        _stage = Math.Max(_stage, _t + LeaderSwing);
        _rival = -1;
    }

    private void Rival()
    {
        int top = Strongest(-1);
        if (top < 0 || top == _lead || _body[top].Now < _body[_lead].Now + LeaderAhead)
        {
            _rival = -1;
            return;
        }
        if (top != _rival)
        {
            _rival = top;
            _rivalSince = _t;
        }
        if (_t - _rivalSince < LeaderHold || _t - _leadChanged < LeaderRest || _t < _stage || _lane.End > _t)
            return;
        for (int i = 0; i < S; i++)
            if (_pull[i].End > _t || _side[i].End > _t)
                return;
        Follow(top);
    }

    // -------------------------------------------------------------- one picture ----------------------------------------

    /// <summary>The state of the animation at <paramref name="now"/>. The object is always the same one, filled anew.</summary>
    public BraidAct At(double now)
    {
        Go(now);
        BraidAct a = _act;
        double t = _t;

        Opening(a, t);
        a.Time = _time.Way;
        a.Pulses.Clear();
        for (int i = 0; i < S; i++)
        {
            double load = _body[i].Now, root = Math.Sqrt(Bound(load / 100, 0, 1));
            a.Here[i] = _here[i].Now;
            a.Load[i] = load;
            a.Scroll[i] = _flow[i].Way;
            a.Density[i] = (0.22 + 0.78 * root) * a.Here[i];
            a.Slack[i] = 1 - 0.75 * root;
            // a bright strand has less room for more light
            _track[i].Read(_flow[i].Way, _level[i].Now, StrandLength, a.Trace[i], 1 - 0.65 * Bound(load / 100, 0, 1));

            a.Pull[i] = _pull[i].At(t);
            a.Side[i] = _side[i].At(t);
            double s = t - _foldAt[i];
            a.Flare[i] = Math.Max(0.55 * _flare[i].At(t, FlareRise, FlareFall), 0.9 * Hump(s, 0, 0.25, 0.4, 1.2));
            a.Run[i] = s > FoldRun && s < FoldRun + PulseTravel ? Way((s - FoldRun) / PulseTravel) : -1;
            // a strand from far away touches the bundle further on, so its light comes there later
            double later = s < 4 ? 0.08 * Math.Max(0, Math.Abs(i - _lane.To) - 1) : 0;
            a.Bloom[i] = Hump(s, 0.95 + later, 1.25 + later, 1.35 + later, 2.15 + later);
        }
        a.Lead = _lead < 0 ? AnyPull(t) : t < _leadFlip ? _leadBefore : _lead;
        a.LeadLane = _lane.At(t);
        for (int i = 0; i < S; i++)
            a.Join[i] = i == a.Lead ? 0 : a.Pull[i];

        for (int k = 0; k < _runner.Length; k++)
        {
            double x = (t - _runner[k].At) / PulseTravel;
            if (_runner[k].Light > 0 && x > 0 && x < 1)
                a.Pulses.Add((_runner[k].D, Way(x), _runner[k].Light * Soft(0, 0.12, x) * (1 - 0.35 * Soft(0.85, 1, x))));
        }
        a.Knot = _knot.At(t, FlareRise, 0.8);
        for (int q = 0; q < 4; q++)
        {
            a.Quarter[q] = _quarter[q].At(t, FlareRise, AnswerFall);
            a.Part[q] = _part[q].Now;
            a.Shares[q] = _count[q].At(t);
        }
        a.Index = _count[4].At(t);
        if (!_counts && t >= _nameAt)
        {
            _loadOfGpu = _nextOfGpu;
            _heatOf = _nextHeat;
        }
        a.LoadOfGpu = _loadOfGpu;
        a.HeatOf = _heatOf;
        a.BusyThreads = 0;
        a.MemoryFull = _memoryFull;
        a.Counting = _counts || t < _count[4].End || t < _count[0].End || t < _count[1].End || t < _count[2].End || t < _count[3].End;
        a.Reason = _reason;
        a.RingStress = _stressCalm.Now;
        a.RingScroll = _ringFlow.Way;
        for (int k = 0; k < BraidAct.RingLights; k++)
        {
            double x = (t - _ringAt[k]) / RingTravel;
            bool on = _ringLight[k] > 0 && x > 0 && x < 1;
            a.RingRun[k] = on ? BraidSway.RunWay(x) : 0;
            // it comes in softly and gives its light to the ring on the way
            a.RingRunLight[k] = on ? _ringLight[k] * Soft(0, 0.2, x) * (1 - 0.35 * x) * (1 - Soft(0.8, 1, x)) : 0;
        }

        double x0 = t - _tightAt, tight = _tightLight * Soft(0, 0.3, x0) * (1 - Soft(0.35, 1.7, x0));
        double opened = Has(_openAt) ? t - _openAt : 99, close = 0.55 * Soft(2.0, 2.2, opened) * (1 - Soft(2.25, 3.1, opened));
        a.Tight = Math.Max(Math.Max(tight, close), _ringSpark.At(t, FlareRise, 0.9));
        a.RingFlash = Math.Max(tight, close);
        a.State = _state;

        double amber = _amber.At(t);
        // during the start the thread comes last
        if (opened < StartSeconds + 1)
            amber = Math.Min(amber, Soft(2.0, 2.0 + 1.5, opened));
        a.Amber = amber <= 0.001 ? -1 : amber;
        a.AmberTip = _amber.To > 0 ? 1 - Soft(0.97, 1, amber) : 0.35;
        a.AmberHot = _hot.At(t);
        double run = _amberRun.Way - _amberFrom;
        a.AmberRun = _amber.To > 0 && amber >= 1 && run > 0 ? run - Math.Floor(run) : -1;

        a.OutLoad = _power.Now;
        a.OutScroll = _out.Way;
        for (int j = 0; j < BraidAct.Plies; j++)
        {
            _wattTrack[j].Read(_out.Way, _wattLevel[j].Now, PlaitLength, a.OutTrace[j], 1);
            a.Watts[j] = _wattBody[j].Now;
        }
        double w = (t - _wattAt) / 1.35;
        a.Watt = w > 0 && w < 1 ? w * (0.75 + 0.25 * w) : -1;
        a.WattLight = a.Watt < 0 ? 0 : _wattLight * Soft(0, 0.1, w) * (1 - 0.3 * Soft(0.9, 1, w));
        a.Breath = 0.5 - 0.5 * Math.Cos(2 * Math.PI * (_breath.Way - Math.Floor(_breath.Way)));

        for (int k = 0; k < _thread.Length; k++)
        {
            a.Core[k] = _thread[k].At(t, FlareRise, 0.9);
            a.CoreLoad[k] = _core[k].Now;
            a.CoreCalm[k] = _coreCalm[k].Now;
            a.CoreWarm[k] = _coreWarm[k].Now;
            if (a.CoreWarm[k] > 0.5)
                a.BusyThreads++;
        }
        for (int k = 0; k < BraidAct.Num.Count; k++)
            a.Lit[k] = _lit[k].At(t, FlareRise, AnswerFall);
        return a;
    }

    /// <summary>The way of a light over a strand: it becomes faster towards the ring.</summary>
    private static double Way(double x) => x * (0.62 + 0.38 * x);
    private static double Hump(double x, double a, double b, double c, double d) => Soft(a, b, x) * (1 - Soft(c, d, x));

    /// <summary>While the last strands swing back there is still a bundle to swing back from.</summary>
    private int AnyPull(double t)
    {
        for (int i = 0; i < S; i++)
            if (_pull[i].At(t) > 0)
                return (int)_lane.To;
        return -1;
    }

    /// <summary>
    /// The start: the strands set out one after the other, the strongest device first. When the first ones reach the meeting
    /// point the ring braids itself around in both directions; where the ends meet on the right it flashes and the plait grows out.
    /// Every number counts up while its own part grows.
    /// </summary>
    private void Opening(BraidAct a, double t)
    {
        double x = double.IsNaN(_openAt) ? 99 : t - _openAt;
        if (double.IsPositiveInfinity(_openAt) || _model == null)
            x = 0;
        a.Dark = 1 - Soft(0, 0.45, x);
        a.Text = Soft(0.3, 1.9, x);
        a.NetOpen = Soft(0.25, 1.7, x);
        a.Show[BraidAct.Zone.Top] = Soft(0.1, 0.8, x);
        a.Show[BraidAct.Zone.Net] = Soft(0.2, 0.9, x);
        a.CountUp[BraidAct.Zone.Net] = Soft(0.5, 1.8, x);
        for (int i = 0; i < S; i++)
        {
            double at = 0.12 + 0.09 * _order[i];
            a.Show[BraidAct.Zone.Device + i] = Soft(at, at + 0.5, x);
            a.CountUp[BraidAct.Zone.Device + i] = Soft(at + 0.2, at + 1.35, x);
            double g = (x - at) / 1.4;
            a.Grow[i] = g <= 0 ? 0 : g >= 1 ? 1 : 0.5 * (Soft(0, 1, g) + g * g * (3 - 2 * g));
        }
        double r = Bound((x - 1.3) / 0.8, 0, 1);
        a.Ring = r * r * (3 - 2 * r);
        a.RingMet = Soft(1.92, 2.1, x) * (1 - Soft(2.1, 2.45, x));
        a.Show[BraidAct.Zone.Index] = Soft(1.2, 1.7, x);
        a.CountUp[BraidAct.Zone.Index] = Soft(1.35, 2.25, x);
        double p = Bound((x - 2.0) / 0.6, 0, 1);
        a.Plait = p * (2 - p);
        a.Show[BraidAct.Zone.Energy] = Soft(1.8, 2.3, x);
        a.CountUp[BraidAct.Zone.Energy] = Soft(1.95, 2.6, x);
        a.Show[BraidAct.Zone.Tray] = Soft(0.9, 1.6, x);
        a.CountUp[BraidAct.Zone.Tray] = Soft(1.0, 2.2, x);
    }

    // -------------------------------------------------------------- Reduced Motion -------------------------------------

    /// <summary>
    /// The settled picture for the present values: folds in place, amber thread there or not, no light on its way.
    /// It keeps the calm of the thresholds: call <see cref="Set"/> for every model as usual.
    /// </summary>
    public BraidAct Still(double now)
    {
        Go(now);
        BraidAct a = _still;
        for (int i = 0; i < S; i++)
        {
            double root = Math.Sqrt(Bound(_load[i] / 100, 0, 1));
            a.Here[i] = _here[i].To;
            a.Load[i] = _load[i];
            // every strand gets its own cut of the fibres
            a.Scroll[i] = 137 * i;
            a.Density[i] = (0.22 + 0.78 * root) * a.Here[i];
            a.Slack[i] = 1 - 0.75 * root;
            a.Pull[i] = _pull[i].To;
            a.Side[i] = _side[i].To;
            a.Join[i] = i == _lead ? 0 : _pull[i].To;
        }
        a.Lead = _lead;
        a.LeadLane = _lane.To;
        a.State = _state;
        a.Amber = _amber.To > 0 ? 1 : -1;
        a.AmberHot = _hot.To;
        a.AmberRun = -1;
        a.OutLoad = _power.To;
        for (int j = 0; j < BraidAct.Plies; j++)
            a.Watts[j] = _wattBody[j].To;
        a.Time = BraidSway.Pose;
        for (int q = 0; q < 4; q++)
            a.Part[q] = a.Shares[q] = _partGoal[q];
        a.Index = a.RingStress = _stressCalm.To;
        a.LoadOfGpu = _nextOfGpu;
        a.HeatOf = _nextHeat;
        a.BusyThreads = 0;
        a.MemoryFull = _memoryFull;
        a.Reason = _verdict.Reason;
        for (int k = 0; k < _core.Length; k++)
        {
            a.CoreLoad[k] = a.CoreCalm[k] = _core[k].To;
            a.CoreWarm[k] = _coreWarm[k].To;
            if (a.CoreWarm[k] > 0.5)
                a.BusyThreads++;
        }
        return a;
    }

    /// <summary>The settled picture for one model without a history, for example for a screenshot.</summary>
    public static BraidAct Settled(DashboardModel m)
    {
        var c = new BraidChoreography();
        c.Set(m, 0);
        return c.Still(0);
    }
}
