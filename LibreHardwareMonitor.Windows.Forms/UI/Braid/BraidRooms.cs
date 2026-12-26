// K26K Hardware Monitor - keeps units in their place in the Braid design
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

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// The room for numbers that change with every reading: as wide as the widest one of the last readings, so that the unit behind a number
/// does not move each time. In a moving picture a room grows and closes softly.
/// </summary>
internal sealed class BraidRooms
{
    private const int Readings = 4;
    private const double Seconds = 0.09;

    private readonly float[,] _room;
    private readonly float[] _now, _rest;
    private int _at;
    private bool _moves;

    public BraidRooms(int cells)
    {
        _room = new float[cells, Readings];
        _now = new float[cells];
        _rest = new float[cells];
    }

    /// <summary>A new reading has arrived.</summary>
    public void Next()
    {
        int next = (_at + 1) % Readings;
        for (int i = 0; i < _rest.Length; i++)
        {
            // wider numbers that it only passed on its way need no room any more
            _room[i, _at] = Math.Min(_room[i, _at], _rest[i]);
            _room[i, next] = 0;
        }
        _at = next;
    }

    /// <summary>Time passes: every room comes closer to the size it needs.</summary>
    /// <param name="dt">Seconds since the last frame; with a negative number every room has its size at once.</param>
    public void Step(double dt)
    {
        _moves = dt >= 0;
        for (int i = 0; _moves && i < _now.Length; i++)
        {
            float need = Need(i);
            _now[i] = Math.Abs(need - _now[i]) < 0.003f ? need : need + (_now[i] - need) * (float)Math.Exp(-dt / Seconds);
        }
    }

    /// <summary>The room for the number that stands in this cell now.</summary>
    /// <param name="goal">The number it is counting to.</param>
    public float Of(int cell, string number, float size, string goal = null)
    {
        float width = BraidDraw.Room(number, 100) / 100;
        _rest[cell] = goal == null ? width : BraidDraw.Room(goal, 100) / 100;
        _room[cell, _at] = Math.Max(_room[cell, _at], Math.Max(width, _rest[cell]));
        _now[cell] = _moves && _now[cell] > 0 ? Math.Max(width, _now[cell]) : Need(cell);
        return _now[cell] * size;
    }

    private float Need(int cell)
    {
        float most = 0;
        for (int i = 0; i < Readings; i++)
            most = Math.Max(most, _room[cell, i]);
        return most;
    }
}
