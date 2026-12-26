// K26K Hardware Monitor - a legend that a design draws itself.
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

using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace LibreHardwareMonitor.Windows.Forms.UI.Themes;

/// <summary>One curve of the plot.</summary>
public sealed class PlotLegendEntry
{
    public Color Color { get; set; }
    public string Hardware { get; set; } = "";
    public string Sensor { get; set; } = "";
    /// <summary>The current value with its unit, empty while there is none.</summary>
    public string Value { get; set; } = "";
}

/// <summary>Stands below the plot and shows which curve belongs to which sensor.</summary>
public interface IPlotLegend
{
    Control Control { get; }

    /// <summary>Called with every update, in the order of the axes.</summary>
    void Show(IReadOnlyList<PlotLegendEntry> entries);
}
