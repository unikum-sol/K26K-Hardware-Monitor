// K26K Hardware Monitor - one reading as the Braid dashboard shows it.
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

/// <summary>One reading in the order of the strands: CPU, graphics card, memory, fans, drives, network.</summary>
internal sealed class BraidFacts
{
    public const int Cpu = 0, Gpu = 1, Memory = 2, Fans = 3, Drives = 4, Network = 5;
    private static readonly string[] Kinds = { "cpu", "gpu", "ram", "fans", "disk", "net" };

    public BraidFacts(DashboardModel model)
    {
        Model = model;
        for (int i = 0; i < Kinds.Length; i++)
        {
            HardwareTile tile = model.Tiles.Find(t => t.Kind == Kinds[i]);
            Load[i] = tile?.Load ?? (i == Fans && model.FanCount > 0 ? model.FanEffort : double.NaN);
            Temp[i] = tile?.Temp ?? double.NaN;
            Limit[i] = tile?.TempLimit ?? 90;
            Here[i] = tile != null || i == Fans && model.FanCount > 0;
        }
        // every drive has its own limit: the one that is hottest for its limit speaks for all, as in the list of the temperatures
        ThermalEntry drive = model.Thermals.Find(t => IsDrive(t.Name));
        if (drive != null)
        {
            Temp[Drives] = drive.Temp;
            Limit[Drives] = drive.Limit;
        }
        // the graphics card counts only if there is one; the rest is worked out or measured, so it is always there
        Watts[0] = model.CpuPower;
        Watts[1] = model.GpuPower;
        Watts[2] = model.OtherPower;
    }

    public DashboardModel Model { get; }

    /// <summary>The effort of the fans is only compared with the fastest speed so far, so it is no load.</summary>
    public bool FansCompared => !Model.FanEffortMeasured && Model.FanCount > 0;

    /// <summary>The device exists; its load may still be unknown.</summary>
    public bool[] Here { get; } = new bool[6];
    public double[] Load { get; } = new double[6];
    public double[] Temp { get; } = new double[6];
    public double[] Limit { get; } = new double[6];
    /// <summary>CPU, graphics card, rest; NaN without a sensor.</summary>
    public double[] Watts { get; } = new double[3];

    /// <summary>How far the temperature of a device is on its way to its limit, 0 to 1 and more. Fans carry the temperature of the board, which says nothing about them.</summary>
    public double Heat(int i) => i == Fans ? 0 : SystemMetrics.HeatShare(Temp[i], Limit[i]);

    public bool HasLoad(int i) => !double.IsNaN(Load[i]);

    public bool HasWatts(int j) => !double.IsNaN(Watts[j]);

    /// <summary>The name of a part in few letters: the name of a drive is long and stands in the list of the temperatures.</summary>
    public static string ShortPart(string name) => IsDrive(name) ? "DRIVE" : name;

    private static bool IsDrive(string name) => name.StartsWith("Drive ", StringComparison.Ordinal);
}

/// <summary>
/// Busy or not, for a thread whose load jumps up and down: one high reading is not enough for the color, and a single lower one
/// does not take it away.
/// </summary>
internal struct BraidHold
{
    private int _full, _below;

    public bool On { get; private set; }

    public void Begin(double load) => On = BraidMath.IsFull(load);

    /// <summary>Takes a reading. Call it once for each of them.</summary>
    public void Read(double load)
    {
        bool full = BraidMath.IsFull(load);
        _full = full ? _full + 1 : 0;
        // over after two readings clearly below the limit, or four just below it
        _below = full ? 0 : _below + (load < BraidMath.FullLoad - 5 ? 2 : 1);
        On = On ? _below < 4 && load >= 60 : _full >= 2 || load >= 95;
    }
}

/// <summary>
/// What this design says about the readings: the state of the system, and what sets the index. A change has to hold for some
/// readings unless it is clear, which keeps the picture calm around a limit. The header and the Fancy view follow the same rule.
/// </summary>
internal sealed class BraidVerdict
{
    /// <summary>The reasons: a part that counts most, load or heat alone (the floor of the index), the limit of a part.</summary>
    public const int MostlyLoad = 0, MostlyHeat = 1, MostlyMemory = 2, MostlyFans = 3, ByLoad = 4, ByHeat = 5, AtLimit = 6;

    // so many readings in a row until the state rises, falls, and until another reason counts
    private const int UpAfter = 2, DownAfter = 5, ReasonAfter = 3;
    // index, heat, and lead of a part in points of the index from which a change is clear at once
    private const double ClearIndex = 65, ClearHeat = 90, ClearLead = 5;
    // below these the way down is as clear as the way up
    private const double CalmIndex = 45, CalmHeat = 60;

    // the name beside the load changes when the other device leads by so many points twice in a row, or at once when it is far ahead
    private const double LeadBy = 3, LeadFar = 15;

    private int _way, _count, _next, _reasonNext = -1, _reasonCount, _ahead;

    /// <summary>0 nominal, 1 high load, 2 thermal limit; -1 before the first reading.</summary>
    public int State { get; private set; } = -1;

    public int Reason { get; private set; } = -1;

    /// <summary>The graphics card sets the load of the index, not the processor.</summary>
    public bool LoadOfGpu { get; private set; }

    /// <summary>Takes a reading. Call it once for each of them.</summary>
    public void Read(DashboardModel m)
    {
        int before = State;
        ReadLead(m);
        ReadState(m);
        ReadReason(m, State != before);
    }

    private void ReadLead(DashboardModel m)
    {
        double cpu = double.IsNaN(m.CpuLoad) ? 0 : m.CpuLoad, gpu = double.IsNaN(m.GpuLoad) ? 0 : m.GpuLoad, lead = LoadOfGpu ? cpu - gpu : gpu - cpu;
        _ahead = lead >= LeadBy ? _ahead + 1 : 0;
        if (State < 0 ? lead <= 0 : _ahead < UpAfter && lead < LeadFar)
            return;
        LoadOfGpu = !LoadOfGpu;
        _ahead = 0;
    }

    private void ReadState(DashboardModel m)
    {
        int state = m.State == "THERMAL" ? 2 : m.State == "LOAD" ? 1 : 0, way = State < 0 ? 0 : state.CompareTo(State);
        // of several readings on the same side the smallest change counts
        _next = way != _way ? state : way > 0 ? Math.Min(_next, state) : Math.Max(_next, state);
        _count = way != _way ? 1 : _count + 1;
        _way = way;
        int clear = state == 2 && m.StressHeat >= ClearHeat ? 2 : state > 0 && m.Stress >= ClearIndex ? 1 : 0;
        if (way == 0)
            State = state;
        else if (_count >= (way > 0 || m.Stress <= CalmIndex && !(m.StressHeat >= CalmHeat) ? UpAfter : DownAfter))
            State = _next;
        else if (clear > State)
            State = clear;
        else
            return;
        _way = _count = 0;
    }

    private void ReadReason(DashboardModel m, bool newState)
    {
        double[] points = { StressWeights.Load * m.StressLoad, StressWeights.Heat * m.StressHeat, StressWeights.Memory * m.StressMemory, StressWeights.Fans * m.StressFans };
        int most = 0;
        for (int i = 1; i < points.Length; i++)
        {
            if (points[i] > points[most])
                most = i;
        }
        bool floor = StressWeights.Floor * Math.Max(m.StressLoad, m.StressHeat) > points[0] + points[1] + points[2] + points[3];
        int reason = State == 2 && m.Thermals.Count > 0 ? AtLimit : !floor ? most : m.StressHeat >= m.StressLoad ? ByHeat : ByLoad;
        _reasonCount = reason == _reasonNext ? _reasonCount + 1 : 1;
        _reasonNext = reason;
        if (Reason < 0 || newState || reason == AtLimit || _reasonCount >= ReasonAfter || points[Part(reason)] - points[Part(Reason)] >= ClearLead)
            Reason = reason;
    }

    /// <summary>The part of the index a reason is about: 0 load, 1 heat, 2 memory, 3 fans.</summary>
    public static int Part(int reason) => reason switch { ByLoad => 0, ByHeat or AtLimit => 1, _ => reason };
}
