// K26K Hardware Monitor - a value axis that ends on its grid lines.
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
using LibreHardwareMonitor.Windows.Forms.UI.Themes;
using OxyPlot.Axes;

namespace LibreHardwareMonitor.Windows.Forms.UI;

/// <summary>
/// A value axis that begins and ends on a grid line and follows what is in view. It grows at once and shrinks only after a
/// while, so the curves do not move up and down with every reading; percentages always show 0 to 100.
/// This holds for designs with <see cref="Theme.PlotWholeSteps"/>. In the others, and while the user has zoomed it, it is a
/// plain linear axis.
/// </summary>
internal sealed class WholeStepAxis : LinearAxis
{
    // pixels between two grid lines at 96 DPI: never less than the first number, best the second one
    private const double SmallestStep = 19, GoodStep = 48;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);
    private static readonly double[] Steps = { 1, 2, 2.5, 5 };

    private double _low = double.NaN, _high, _from, _to, _height;
    private string _format = "0";
    private DateTime _smallerSince = DateTime.MaxValue;

    /// <summary>Loads and everything else that is a part of a whole.</summary>
    public bool Percent { get; set; }

    /// <summary>Height of the axis in pixels at 96 DPI.</summary>
    public double Height { get; set; } = 240;

    /// <summary>Lowest and highest value of the curves in view (low above high when there are none), and the part of time that is in view.</summary>
    public Func<(double Low, double High, double From, double To)> View { get; set; }

    public override void Reset()
    {
        _low = double.NaN;
        base.Reset();
    }

    protected override double CalculateActualMaximum()
    {
        if (Theme.Current.PlotWholeSteps && View != null && Fit())
            return _high;
        _low = double.NaN;
        MajorStep = double.NaN;
        return base.CalculateActualMaximum();
    }

    // all labels with the same number of decimals
    protected override string FormatValueOverride(double x) => double.IsNaN(_low) ? base.FormatValueOverride(x) : x.ToString(_format);

    // (the maximum is worked out first)
    protected override double CalculateActualMinimum() => double.IsNaN(_low) ? base.CalculateActualMinimum() : _low;

    private bool Fit()
    {
        (double low, double high, double from, double to) = View();
        if (low > high)
            return false;

        // another part of time or another height is a new picture, there the range may change at once
        double span = 0.05 * (to - from);
        bool same = !double.IsNaN(_low) && Math.Abs(from - _from) <= span && Math.Abs(to - _to) <= span && Math.Abs(Height - _height) < 8;
        (double bottom, double top, double step) = Choose(low, high);
        if (same && bottom >= _low && top <= _high)
        {
            if (top - bottom > 0.999 * (_high - _low))
            {
                _smallerSince = DateTime.MaxValue;
                return true;
            }
            if (_smallerSince == DateTime.MaxValue)
                _smallerSince = DateTime.UtcNow;
            if (DateTime.UtcNow - _smallerSince < Patience)
                return true;
        }
        else if (!same)
        {
            (_from, _to, _height) = (from, to, Height);
        }
        (_low, _high, MajorStep) = (bottom, top, step);
        _format = "0";
        for (int digits = 1; digits <= 6 && Math.Abs(step - Math.Round(step)) > 1e-9; digits++, step *= 10)
            _format = "0." + new string('0', digits);
        _smallerSince = DateTime.MaxValue;
        return true;
    }

    /// <summary>
    /// The range around these values that ends on grid lines: the curves use much of the height, and the lines have room between them.
    /// </summary>
    private (double Low, double High, double Step) Choose(double low, double high)
    {
        if (Percent)
        {
            low = 0;
            high = high <= 100.5 ? 100 : Math.Ceiling(high / 10) * 10;
        }
        // a wobble of a few tenths does not fill the whole height
        double span = Math.Max(Math.Max(MinimumRange, high - low), Math.Abs(high) * 1e-6 + 1e-6), more = (span - (high - low)) / 2;
        bool positive = low >= 0;
        low -= more;
        high += more;
        if (positive && low < 0)
        {
            high -= low;
            low = 0;
        }

        double unit = Math.Pow(10, Math.Floor(Math.Log10(span)) - 1), best = double.MaxValue;
        (double Low, double High, double Step) choice = (low, high, span);
        for (int i = 0; i < 3 * Steps.Length; i++)
        {
            double nice = Steps[i % Steps.Length], step = unit * nice * Math.Pow(10, i / Steps.Length);
            double bottom = Math.Floor(low / step + 1e-6) * step, top = Math.Ceiling(high / step - 1e-6) * step;
            if (top <= bottom)
                top = bottom + step;
            double pixels = Math.Max(Height, SmallestStep) * step / (top - bottom);
            if (pixels < SmallestStep - 0.01)
                continue;
            // what counts against a step: unused height, too many or too few lines, none in the middle, and labels that read less easily
            double against = 1 - span / (top - bottom) + (pixels < GoodStep ? 0.45 : 0.25) * Math.Abs(Math.Log(pixels / GoodStep, 2)) +
                             (top - bottom < 1.5 * step ? 0.45 : 0) + (nice != 2.5 ? 0 : step >= 10 ? 0.04 : 0.12);
            if (against < best - 1e-9)
                (best, choice) = (against, (bottom, top, step));
        }
        return choice;
    }
}
