// K26K Hardware Monitor - what the readings add up to over the whole session.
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

namespace LibreHardwareMonitor.Windows.Forms.Telemetry;

/// <summary>
/// Energy per part, the highest temperature of every part, the closest call and the course of the stress index,
/// from the readings that are there anyway. The course is kept in a constant number of time slots: when all are used,
/// two neighbors become one, so a session of any length needs the same memory.
/// </summary>
internal sealed class SessionLog
{
    private const int Slots = 720;

    private readonly double[] _stress = new double[Slots];
    private readonly int[] _states = new int[Slots];
    private readonly Dictionary<string, double> _hottest = new();
    private readonly SessionSummary _sum = new();
    private double _slotSeconds = 2, _closest = double.NaN;
    private int _count;

    /// <summary>Adds one reading and returns the summary of the session up to now.</summary>
    /// <param name="seconds">Since the start of the session.</param>
    /// <param name="elapsed">Seconds this reading stands for.</param>
    /// <param name="settled">False for the first readings, which are not used for peaks.</param>
    public SessionSummary Add(DashboardModel m, List<(string Name, double Temp, double Limit, string Id)> thermal, double seconds, double elapsed, bool settled)
    {
        if (_sum.Since.Length == 0)
            _sum.Since = m.Clock.Length >= 5 ? m.Clock.Substring(0, 5) : m.Clock;
        _sum.CpuWh += Real(m.CpuPower) * elapsed / 3600;
        _sum.GpuWh += Real(m.GpuPower) * elapsed / 3600;
        _sum.OtherWh += Real(m.OtherPower) * elapsed / 3600;

        if (settled)
        {
            foreach ((string name, double temp, double limit, string id) in thermal)
            {
                _hottest[id] = _hottest.TryGetValue(id, out double old) ? Math.Max(old, temp) : temp;
                double share = SystemMetrics.HeatShare(temp, limit);
                if (!(share <= _closest))
                {
                    _closest = share;
                    _sum.LowestHeadroom = limit - temp;
                    _sum.LowestHeadroomName = name;
                    _sum.LowestHeadroomAt = m.Clock.Length >= 5 ? m.Clock.Substring(0, 5) : m.Clock;
                }
            }
            if (m.State != "NOMINAL")
                _sum.StressedSeconds += elapsed;
            AddToSlot(seconds, m.Stress, m.State == "THERMAL" ? 3 : m.State == "LOAD" ? 2 : 1);
        }
        foreach (ThermalEntry entry in m.Thermals)
            entry.Max = _hottest.TryGetValue(entry.Id, out double max) ? max : double.NaN;

        var stress = new double[_count];
        var states = new int[_count];
        Array.Copy(_stress, stress, _count);
        Array.Copy(_states, states, _count);
        return new SessionSummary
        {
            Since = _sum.Since,
            CpuWh = _sum.CpuWh,
            GpuWh = _sum.GpuWh,
            OtherWh = _sum.OtherWh,
            StressedSeconds = _sum.StressedSeconds,
            LowestHeadroom = _sum.LowestHeadroom,
            LowestHeadroomName = _sum.LowestHeadroomName,
            LowestHeadroomAt = _sum.LowestHeadroomAt,
            Stress = stress,
            States = states,
            SlotSeconds = _slotSeconds
        };
    }

    private void AddToSlot(double seconds, double stress, int state)
    {
        while ((int)(seconds / _slotSeconds) >= Slots)
            Halve();
        int slot = (int)(seconds / _slotSeconds);
        _count = Math.Max(_count, slot + 1);
        _stress[slot] = Math.Max(_stress[slot], stress);
        _states[slot] = Math.Max(_states[slot], state);
    }

    private void Halve()
    {
        for (int i = 0; i < Slots; i++)
        {
            bool pair = 2 * i + 1 < Slots;
            _stress[i] = pair ? Math.Max(_stress[2 * i], _stress[2 * i + 1]) : 0;
            _states[i] = pair ? Math.Max(_states[2 * i], _states[2 * i + 1]) : 0;
        }
        _slotSeconds *= 2;
        _count = (_count + 1) / 2;
    }

    private static double Real(double v) => double.IsNaN(v) ? 0 : v;
}
