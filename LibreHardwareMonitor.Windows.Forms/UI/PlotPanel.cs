// This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
// If a copy of the MPL was not distributed with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
// Copyright (C) LibreHardwareMonitor and Contributors.
// Partial Copyright (C) Michael Möller <mmoeller@openhardwaremonitor.org> and Contributors.
// All Rights Reserved.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.Windows.Forms.Utilities;
using OxyPlot;
using OxyPlot.Annotations;
using OxyPlot.Axes;
using OxyPlot.Legends;
using OxyPlot.WindowsForms;
using OxyPlot.Series;
using LibreHardwareMonitor.Windows.Forms.UI.Themes;

namespace LibreHardwareMonitor.Windows.Forms.UI;

public class PlotPanel : UserControl
{
    private readonly PersistentSettings _settings;
    private readonly UnitManager _unitManager;
    private readonly PlotView _plot;
    private readonly PlotModel _model;
    private readonly TimeSpanAxis _timeAxis = new TimeSpanAxis();
    private readonly SortedDictionary<SensorType, WholeStepAxis> _axes = new SortedDictionary<SensorType, WholeStepAxis>();
    private readonly Dictionary<SensorType, LineAnnotation> _annotations = new Dictionary<SensorType, LineAnnotation>();

    // K26K: value axes the user zoomed or panned. Only their ranges are saved; all others autoscale.
    private readonly HashSet<SensorType> _userZoomedAxes = new HashSet<SensorType>();

    // K26K: legend and horizontal axis heads ("TEMPERATURE // °C") used by the Sci-Fi design
    private Legend _legend;
    private IPlotLegend _legendBelow; // a legend control of the design instead
    private readonly Dictionary<SensorType, AxisHead> _axisHeads = new Dictionary<SensorType, AxisHead>();

    // K26K: sensor behind every series (legend values) and the marker at its newest value
    private readonly Dictionary<LineSeries, ISensor> _seriesSensors = new Dictionary<LineSeries, ISensor>();
    private readonly Dictionary<LineSeries, PointAnnotation> _endMarkers = new Dictionary<LineSeries, PointAnnotation>();
    private double _strokeThickness = 1;
    private OxyThickness _padding;
    private bool _headsFit = true;
    private readonly CurveVeil _veil = new CurveVeil();
    private readonly EmptyHint _emptyHint = new EmptyHint();

    /// <summary>Time between two readings of the sensors.</summary>
    public Func<int> UpdateIntervalMs { get; set; }

    private bool AxisHeadsActive => Theme.Current.PlotAxisHeads && StackedAxes;

    // K26K: limits that keep every axis range finite. Infinite ranges made GDI+ throw an OverflowException.
    private const double AxisLimit = 1e15;

    // K26K: version 2 only saves ranges of axes the user zoomed. Older versions saved every range,
    // which froze the axes and stored -Infinity for hidden ones, so those values are ignored once.
    private const int RangesVersion = 2;
    private UserOption _stackedAxes;
    private UserOption _showAxesLabels;
    private UserOption _timeAxisEnableZoom;
    private UserOption _yAxesEnableZoom;
    private DateTime _now;
    private float _dpiX;
    private float _dpiY;
    private double _dpiXScale = 1;
    private double _dpiYScale = 1;
    private Point _rightClickEnter;
    private bool _cancelContextMenu = false;

    public PlotPanel(PersistentSettings settings, UnitManager unitManager)
    {
        _settings = settings;
        _unitManager = unitManager;

        SetDpi();
        _model = CreatePlotModel();
        _padding = _model.Padding;

        _plot = new PlotView { Dock = DockStyle.Fill, Model = _model, BackColor = Color.Black, ContextMenuStrip = CreateMenu() };
        _plot.MouseDown += (sender, e) =>
        {
            if (e.Button == MouseButtons.Right)
            {
                _rightClickEnter = e.Location;
            }
        };
        _plot.MouseMove += (sender, e) =>
        {
            if (e.Button == MouseButtons.Right)
            {
                if (!_cancelContextMenu && e.Location.DistanceTo(_rightClickEnter) > 10.0f)
                {
                    _cancelContextMenu = true;
                }
            }
        };

        UpdateAxesPosition();
        // the room for the heads is a number of pixels, so its part of the height changes with the window
        _plot.Resize += (sender, e) =>
        {
            if (Theme.Current.PlotHeadRoom.Other > 0)
                UpdateAxesPosition();
        };

        SuspendLayout();
        Controls.Add(_plot);
        ResumeLayout(true);
        _plot.ShowTracker(new TrackerHitResult());
        _plot.HideTracker();
        foreach (Control plotControl in _plot.Controls)
        {
            plotControl.BackColor = Theme.Current.PlotBackgroundColor;
            plotControl.ForeColor = Theme.Current.PlotTextColor;
        }
        ApplyTheme();
    }

    public void ApplyTheme()
    {
        _model.Background = Theme.Current.PlotBackgroundColor.ToOxyColor();
        // K26K: designs can use their own plot font (OxyPlot's default is Segoe UI).
        _model.DefaultFont = Theme.Current.PlotFontFamily ?? "Segoe UI";
        _model.DefaultFontSize = double.IsNaN(Theme.Current.PlotFontSize) ? 12 : Theme.Current.PlotFontSize;
        _model.PlotAreaBorderColor = Theme.Current.PlotBorderColor.ToOxyColor();
        _model.PlotAreaBorderThickness = new OxyThickness(Theme.Current.PlotFrame ? 1 : 0);
        foreach (Axis axis in _model.Axes)
        {
            axis.AxislineColor = Theme.Current.PlotBorderColor.ToOxyColor();
            axis.MajorGridlineColor = Theme.Current.PlotGridMajorColor.ToOxyColor();
            axis.MinorGridlineColor = Theme.Current.PlotGridMinorColor.ToOxyColor();
            axis.TextColor = Theme.Current.PlotTextColor.ToOxyColor();
            axis.TitleColor = Theme.Current.PlotTextColor.ToOxyColor();
            axis.MinorTicklineColor = Theme.Current.PlotFrame ? Theme.Current.PlotBorderColor.ToOxyColor() : OxyColors.Transparent;
            axis.TicklineColor = Theme.Current.PlotFrame ? Theme.Current.PlotBorderColor.ToOxyColor() : OxyColors.Transparent;
        }
        // without a frame every axis area stands alone: the lines of the time axis end with it
        _timeAxis.CropGridlines = !Theme.Current.PlotFrame;
        _timeAxis.MajorGridlineColor = Theme.Current.PlotTimeGridColor.ToOxyColor();
        ApplyAxisTitles();
        _model.TitleColor = Theme.Current.PlotTextColor.ToOxyColor();
        _timeAxis.StringFormat = Theme.Current.PlotTimeFormat ?? "h:mm";
        _timeAxis.LabelFormatter = Theme.Current.PlotTimeLabel(0, 1, 60) == null ? null : TimeLabel;
        // the first head stands directly below the title of the design
        _model.Padding = Theme.Current.PlotHeadRoom.Other > 0 ? new OxyThickness(_padding.Left, 0, _padding.Right, _padding.Bottom) : _padding;
        _model.Annotations.Remove(_veil);
        if (Theme.Current.PlotCurveVeil > 0)
            _model.Annotations.Insert(0, _veil);
        _model.Annotations.Remove(_emptyHint);
        if (Theme.Current.PaintsPlotHint)
            _model.Annotations.Add(_emptyHint);
        foreach (LineAnnotation annotation in _model.Annotations.Select(x => x as LineAnnotation).Where(x => x != null))
        {
            annotation.Color = Theme.Current.PlotDashedSeparators ? Theme.Current.PlotGridMajorColor.ToOxyColor() : Theme.Current.PlotBorderColor.ToOxyColor();
            annotation.LineStyle = Theme.Current.PlotDashedSeparators ? LineStyle.Dash : LineStyle.Solid;
            annotation.StrokeThickness = Theme.Current.PlotDashedSeparators || !Theme.Current.PlotFrame ? 1 : 2;
        }

        // K26K: legend (which curve is which sensor) for designs that want one
        SetLegendBelow(Theme.Current.CreatePlotLegend());
        if (Theme.Current.PlotShowLegend && _legendBelow == null)
        {
            // below the plot, so it never covers a curve
            // (the model already has a legend, invisible in Classic; it is configured here)
            if (_legend == null)
            {
                _legend = _model.Legends.OfType<Legend>().FirstOrDefault();
                if (_legend == null)
                {
                    _legend = new Legend();
                    _model.Legends.Add(_legend);
                }
                // one entry per line in axis order; more than four entries continue in a second column
                _legend.LegendPosition = LegendPosition.BottomLeft;
                _legend.LegendPlacement = LegendPlacement.Outside;
                _legend.LegendOrientation = LegendOrientation.Vertical;
                _legend.LegendMaxHeight = 4 * 19 * _dpiYScale + 14 * _dpiYScale;
                _legend.LegendLineSpacing = 3 * _dpiYScale;
                _legend.LegendItemAlignment = OxyPlot.HorizontalAlignment.Left;
                _legend.LegendSymbolLength = 22 * _dpiXScale;
                _legend.LegendFontSize = 12;
                _legend.LegendPadding = 6 * _dpiXScale;
                _legend.LegendItemSpacing = 18 * _dpiXScale;
                _legend.LegendColumnSpacing = 18 * _dpiXScale;
                _legend.LegendMargin = 6 * _dpiXScale;
            }
            _legend.LegendBackground = Theme.Current.PlotLegendBackgroundColor.ToOxyColor();
            _legend.LegendBorder = Theme.Current.PlotLegendBorder ? OxyColor.FromAColor(110, Theme.Current.HyperlinkColor.ToOxyColor()) : OxyColors.Undefined;
            _legend.LegendTextColor = Theme.Current.ForegroundColor.ToOxyColor();
            _model.IsLegendVisible = true;
        }
        else
        {
            _model.IsLegendVisible = false;
        }
        ApplySeriesStyle();
        UpdateAxisHeads();
    }

    /// <summary>No sensor is plotted.</summary>
    public bool IsEmpty => _seriesSensors.Count == 0;

    /// <summary>The menu of the plot.</summary>
    public ContextMenuStrip Menu => _plot.ContextMenuStrip;

    // an empty plot says nothing about time
    private string TimeLabel(double seconds) => IsEmpty ? "" : Theme.Current.PlotTimeLabel(seconds, _timeAxis.ActualMajorStep, VisibleTimeSpanSeconds);

    private void SetLegendBelow(IPlotLegend legend)
    {
        if (_legendBelow != null)
        {
            Controls.Remove(_legendBelow.Control);
            _legendBelow.Control.Dispose();
        }
        _legendBelow = legend;
        if (legend == null)
            return;
        legend.Control.ContextMenuStrip = _plot.ContextMenuStrip;
        Controls.Add(legend.Control);
    }

    // Rotated axis titles, unless the design shows horizontal heads (only possible with stacked axes).
    private void ApplyAxisTitles()
    {
        foreach (KeyValuePair<SensorType, WholeStepAxis> pair in _axes)
        {
            LinearAxis axis = pair.Value;
            axis.MinimumRange = Theme.Current.PlotMinimumSpans ? MinimumSpan(pair.Key) : 0;
            // a little room above the highest value, so a curve at 100 % is not hidden by the separator
            axis.MaximumPadding = Theme.Current.PlotMinimumSpans ? 0.05 : 0.01;
            if (string.IsNullOrEmpty(axis.Key))
                continue;
            axis.Title = AxisHeadsActive ? null : Theme.Current.PlotUppercaseTitles ? axis.Key.ToUpperInvariant() : axis.Key;
            // with horizontal heads the rotated title (including the unit) is not drawn at all
            axis.TitleFormatString = AxisHeadsActive ? " " : "{0} [{1}]";
        }
    }

    // Smallest span an autoscaled axis shows, so a 0.4 K wobble does not fill the whole height.
    private double MinimumSpan(SensorType type) => type switch
    {
        SensorType.Temperature => _unitManager.TemperatureUnit == TemperatureUnit.Fahrenheit ? 18 : 10,
        SensorType.Load or SensorType.Control or SensorType.Level or SensorType.Humidity => 10,
        SensorType.Power => 10,
        SensorType.Clock => 200,
        SensorType.Fan => 300,
        SensorType.Voltage => 0.2,
        SensorType.Current => 1,
        SensorType.Flow => 50,
        SensorType.Data => 1,
        _ => 0
    };

    // K26K: line width, line style per series of one axis, legend titles and end markers.
    private void ApplySeriesStyle()
    {
        var perAxis = new Dictionary<string, int>();
        LineStyle[] styles = { LineStyle.Solid, LineStyle.Dash, LineStyle.Dot, LineStyle.DashDot, LineStyle.LongDash };
        foreach (LineSeries series in _model.Series.OfType<LineSeries>())
        {
            series.StrokeThickness = Math.Max(_strokeThickness, Theme.Current.PlotMinStrokeThickness);
            perAxis.TryGetValue(series.YAxisKey ?? "", out int index);
            perAxis[series.YAxisKey ?? ""] = index + 1;
            series.LineStyle = Theme.Current.PlotVaryLineStyles ? styles[index % styles.Length] : LineStyle.Automatic;
        }
        UpdateSeriesTitles();
        UpdateEndMarkers();
    }

    private static string TypeTag(SensorType type) => type switch
    {
        SensorType.Temperature => "TEMP",
        SensorType.Voltage => "VOLT",
        SensorType.Control => "CTRL",
        SensorType.Throughput => "RATE",
        _ => type.ToString().ToUpperInvariant()
    };

    // Classic: "hardware sensor". With a legend: "RTX 2070 SUPER GPU CORE // TEMP  42.0 °C".
    private void UpdateSeriesTitles()
    {
        if (_legendBelow != null)
        {
            ShowLegendBelow();
            return;
        }
        foreach (KeyValuePair<LineSeries, ISensor> pair in _seriesSensors)
        {
            ISensor sensor = pair.Value;
            if (!Theme.Current.PlotShowLegend)
            {
                pair.Key.Title = sensor.Hardware.Name + " " + sensor.Name;
                continue;
            }

            // "Total Memory" + "Memory" is shown once
            string hardware = Telemetry.SystemMetrics.ShortHardwareName(sensor.Hardware.Name, 16);
            string name = hardware.EndsWith(sensor.Name, StringComparison.OrdinalIgnoreCase) ? hardware : hardware + " " + sensor.Name;
            string value = LastValue(sensor);
            pair.Key.Title = name.ToUpperInvariant() + " // " + TypeTag(sensor.SensorType) + (value.Length > 0 ? "  " + value : "");
        }
    }

    private void ShowLegendBelow()
    {
        var entries = new List<PlotLegendEntry>();
        foreach (KeyValuePair<LineSeries, ISensor> pair in _seriesSensors.OrderByDescending(x => _axes.TryGetValue(x.Value.SensorType, out WholeStepAxis axis) ? axis.StartPosition : 0))
        {
            ISensor sensor = pair.Value;
            entries.Add(new PlotLegendEntry
            {
                Color = pair.Key.Color.ToColor(),
                Hardware = Telemetry.SystemMetrics.ShortHardwareName(sensor.Hardware.Name, 24),
                Sensor = sensor.Name,
                Value = LastValue(sensor)
            });
        }
        _legendBelow.Show(entries);
    }

    // the newest value of a curve with its unit, "" while there is none
    private string LastValue(ISensor sensor)
    {
        DataPoint? last = LastPoint(sensor);
        if (!last.HasValue || double.IsNaN(last.Value.Y))
            return "";
        string unit = _axes.TryGetValue(sensor.SensorType, out WholeStepAxis axis) ? axis.Unit : "";
        string format = Math.Abs(last.Value.Y) >= 100 ? "0" : Theme.Current.PlotToNow && sensor.SensorType is SensorType.Voltage or SensorType.Current ? "0.000" : "0.0";
        return last.Value.Y.ToString(format) + (string.IsNullOrEmpty(unit) ? "" : " " + unit);
    }

    // A dot on the newest value of every curve, so the current reading is easy to find.
    private void UpdateEndMarkers()
    {
        foreach (KeyValuePair<LineSeries, PointAnnotation> pair in _endMarkers.ToList())
        {
            if (!Theme.Current.PlotEndMarkers || !_seriesSensors.ContainsKey(pair.Key))
            {
                _model.Annotations.Remove(pair.Value);
                _endMarkers.Remove(pair.Key);
            }
        }
        if (!Theme.Current.PlotEndMarkers)
            return;

        foreach (KeyValuePair<LineSeries, ISensor> pair in _seriesSensors)
        {
            DataPoint? last = LastPoint(pair.Value);
            if (!_endMarkers.TryGetValue(pair.Key, out PointAnnotation marker))
            {
                marker = new EndMarker { Shape = MarkerType.Circle, Size = 3.5, StrokeThickness = 1.5, Layer = AnnotationLayer.AboveSeries };
                _endMarkers[pair.Key] = marker;
                _model.Annotations.Add(marker);
            }
            marker.YAxisKey = pair.Key.YAxisKey;
            marker.Fill = pair.Key.Color;
            marker.Stroke = Theme.Current.PlotBackgroundColor.ToOxyColor();
            marker.StrokeThickness = Theme.Current.PlotCurveLight ? 0 : 1.5;
            bool visible = last.HasValue && !double.IsNaN(last.Value.Y);
            marker.X = visible ? last.Value.X : double.NaN;
            marker.Y = visible ? last.Value.Y : double.NaN;
            marker.Size = visible ? 3.5 : 0;
        }
    }

    // The points of a curve; if the design wants it, the last one is the current value at "now".
    private IEnumerable<DataPoint> CurvePoints(ISensor sensor)
    {
        if (!Theme.Current.PlotToNow || !sensor.Value.HasValue)
        {
            foreach (SensorValue value in sensor.Values)
                yield return ToDataPoint(sensor.SensorType, value);
            yield break;
        }

        // a recorded value is the mean of four readings and belongs in the middle of their time
        double middle = 1.5 * (UpdateIntervalMs?.Invoke() ?? 1000) / 1000;
        foreach (SensorValue value in sensor.Values)
        {
            DataPoint point = ToDataPoint(sensor.SensorType, value);
            yield return new DataPoint(point.X + middle, point.Y);
        }
        yield return ToDataPoint(sensor.SensorType, new SensorValue(sensor.Value.Value, _now));
    }

    private DataPoint? LastPoint(ISensor sensor)
    {
        if (Theme.Current.PlotToNow && sensor.Value.HasValue)
            return ToDataPoint(sensor.SensorType, new SensorValue(sensor.Value.Value, _now));

        SensorValue[] values;
        try
        {
            values = sensor.Values.ToArray();
        }
        catch (InvalidOperationException)
        {
            // the history changed while it was copied; the next update shows the value
            return null;
        }
        if (values.Length == 0)
            return null;
        return ToDataPoint(sensor.SensorType, values[values.Length - 1]);
    }

    private DataPoint ToDataPoint(SensorType type, SensorValue value)
    {
        float displayedValue;

        if (type == SensorType.Temperature && _unitManager.TemperatureUnit == TemperatureUnit.Fahrenheit)
        {
            displayedValue = UnitManager.CelsiusToFahrenheit(value.Value).Value;
        }
        else if (type == SensorType.Data)
        {
            displayedValue = UnitManager.BytesToGigaBytes(value.Value).Value;
        }
        else
        {
            displayedValue = value.Value;
        }

        // K26K: an infinite value would stretch the axis to infinity; draw it as a gap instead.
        if (float.IsInfinity(displayedValue))
            displayedValue = float.NaN;

        return new DataPoint((_now - value.Time).TotalSeconds, displayedValue);
    }

    public void SetCurrentSettings()
    {
        // K26K: save a value axis range only when the user zoomed or panned that axis;
        // otherwise remove it, so the axis autoscales again on the next start.
        foreach (KeyValuePair<SensorType, WholeStepAxis> pair in _axes)
        {
            LinearAxis axis = pair.Value;
            if (_userZoomedAxes.Contains(pair.Key) && axis.IsAxisVisible && IsValidRange(axis.ActualMinimum, axis.ActualMaximum))
            {
                _settings.SetValue("plotPanel.Min" + axis.Key, (float)axis.ActualMinimum);
                _settings.SetValue("plotPanel.Max" + axis.Key, (float)axis.ActualMaximum);
            }
            else
            {
                _settings.Remove("plotPanel.Min" + axis.Key);
                _settings.Remove("plotPanel.Max" + axis.Key);
            }
        }

        _settings.SetValue("plotPanel.RangesVersion", RangesVersion);

        if (IsValidRange(_timeAxis.ActualMinimum, _timeAxis.ActualMaximum))
        {
            _settings.SetValue("plotPanel.MinTimeSpan", (float)_timeAxis.ActualMinimum);
            _settings.SetValue("plotPanel.MaxTimeSpan", (float)_timeAxis.ActualMaximum);
        }
    }

    // K26K: a range OxyPlot and GDI+ can draw.
    private static bool IsValidRange(double min, double max)
    {
        return !double.IsNaN(min) && !double.IsNaN(max) &&
               !double.IsInfinity(min) && !double.IsInfinity(max) &&
               min < max && Math.Abs(min) < AxisLimit && Math.Abs(max) < AxisLimit;
    }

    // K26K: puts axes whose range became invalid back to autoscaling before they are drawn.
    private void ResetInvalidAxes()
    {
        foreach (KeyValuePair<SensorType, WholeStepAxis> pair in _axes)
        {
            LinearAxis axis = pair.Value;
            if (axis.IsAxisVisible && !IsValidRange(axis.ActualMinimum, axis.ActualMaximum))
            {
                axis.Reset();
                _userZoomedAxes.Remove(pair.Key);
            }
        }

        if (!IsValidRange(_timeAxis.ActualMinimum, _timeAxis.ActualMaximum))
            _timeAxis.Reset();
    }

    private ContextMenuStrip CreateMenu()
    {
        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Renderer = new ThemedToolStripRenderer();
        menu.Opening += (sender, e) =>
        {
            if (_cancelContextMenu)
            {
                e.Cancel = true;
                _cancelContextMenu = false;
            }
        };

        ToolStripMenuItem stackedAxesMenuItem = new ToolStripMenuItem("Stacked Axes");
        _stackedAxes = new UserOption("stackedAxes", true, stackedAxesMenuItem, _settings);
        _stackedAxes.Changed += (sender, e) =>
        {
            UpdateAxesPosition();
            InvalidatePlot();
        };
        menu.Items.Add(stackedAxesMenuItem);

        ToolStripMenuItem showAxesLabelsMenuItem = new ToolStripMenuItem("Show Axes Labels");
        _showAxesLabels = new UserOption("showAxesLabels", true, showAxesLabelsMenuItem, _settings);
        _showAxesLabels.Changed += (sender, e) =>
        {
            if (_showAxesLabels.Value)
                _model.PlotMargins = new OxyThickness(double.NaN);
            else
                _model.PlotMargins = new OxyThickness(0);
        };
        menu.Items.Add(showAxesLabelsMenuItem);

        ToolStripMenuItem timeAxisMenuItem = new ToolStripMenuItem("Time Axis");
        ToolStripMenuItem[] timeAxisMenuItems =
        { new ToolStripMenuItem("Enable Zoom"),
            new ToolStripMenuItem("Auto", null, (s, e) => { TimeAxisZoom(0, double.NaN); }),
            new ToolStripMenuItem("5 min", null, (s, e) => { TimeAxisZoom(0, 5 * 60); }),
            new ToolStripMenuItem("10 min", null, (s, e) => { TimeAxisZoom(0, 10 * 60); }),
            new ToolStripMenuItem("20 min", null, (s, e) => { TimeAxisZoom(0, 20 * 60); }),
            new ToolStripMenuItem("30 min", null, (s, e) => { TimeAxisZoom(0, 30 * 60); }),
            new ToolStripMenuItem("45 min", null, (s, e) => { TimeAxisZoom(0, 45 * 60); }),
            new ToolStripMenuItem("1 h", null, (s, e) => { TimeAxisZoom(0, 60 * 60); }),
            new ToolStripMenuItem("1.5 h", null, (s, e) => { TimeAxisZoom(0, 1.5 * 60 * 60); }),
            new ToolStripMenuItem("2 h", null, (s, e) => { TimeAxisZoom(0, 2 * 60 * 60); }),
            new ToolStripMenuItem("3 h", null, (s, e) => { TimeAxisZoom(0, 3 * 60 * 60); }),
            new ToolStripMenuItem("6 h", null, (s, e) => { TimeAxisZoom(0, 6 * 60 * 60); }),
            new ToolStripMenuItem("12 h", null, (s, e) => { TimeAxisZoom(0, 12 * 60 * 60); }),
            new ToolStripMenuItem("24 h", null, (s, e) => { TimeAxisZoom(0, 24 * 60 * 60); }) };

        foreach (ToolStripItem mi in timeAxisMenuItems)
            timeAxisMenuItem.DropDownItems.Add(mi);
        menu.Items.Add(timeAxisMenuItem);

        _timeAxisEnableZoom = new UserOption("timeAxisEnableZoom", true, timeAxisMenuItems[0], _settings);
        _timeAxisEnableZoom.Changed += (sender, e) =>
        {
            _timeAxis.IsZoomEnabled = _timeAxisEnableZoom.Value;
        };

        ToolStripMenuItem yAxesMenuItem = new ToolStripMenuItem("Value Axes");
        ToolStripMenuItem[] yAxesMenuItems =
        { new ToolStripMenuItem("Enable Zoom"),
            new ToolStripMenuItem("Autoscale All", null, (s, e) => { AutoscaleAllYAxes(); }) };

        foreach (ToolStripItem mi in yAxesMenuItems)
            yAxesMenuItem.DropDownItems.Add(mi);
        menu.Items.Add(yAxesMenuItem);

        _yAxesEnableZoom = new UserOption("yAxesEnableZoom", true, yAxesMenuItems[0], _settings);
        _yAxesEnableZoom.Changed += (sender, e) => UpdateAxesInteraction();

        return menu;
    }

    private PlotModel CreatePlotModel()
    {
        _timeAxis.Position = AxisPosition.Bottom;
        _timeAxis.MajorGridlineStyle = LineStyle.Solid;
        _timeAxis.MajorGridlineThickness = 1;
        _timeAxis.MajorGridlineColor = OxyColor.FromRgb(192, 192, 192);
        _timeAxis.MinorGridlineStyle = LineStyle.Solid;
        _timeAxis.MinorGridlineThickness = 1;
        _timeAxis.MinorGridlineColor = OxyColor.FromRgb(232, 232, 232);
        _timeAxis.StartPosition = 1;
        _timeAxis.EndPosition = 0;
        _timeAxis.MinimumPadding = 0;
        _timeAxis.MaximumPadding = 0;
        _timeAxis.AbsoluteMinimum = 0;
        _timeAxis.Minimum = 0;
        _timeAxis.AbsoluteMaximum = 24 * 60 * 60;
        _timeAxis.Zoom(
                       _settings.GetValue("plotPanel.MinTimeSpan", 0.0f),
                       _settings.GetValue("plotPanel.MaxTimeSpan", 10.0f * 60));
        _timeAxis.StringFormat = "h:mm";

        var units = new Dictionary<SensorType, string>
        {
            { SensorType.Voltage, "V" },
            { SensorType.Current, "A" },
            { SensorType.Clock, "MHz" },
            { SensorType.Temperature, "°C" },
            { SensorType.Load, "%" },
            { SensorType.Fan, "RPM" },
            { SensorType.Flow, "L/h" },
            { SensorType.Control, "%" },
            { SensorType.Level, "%" },
            { SensorType.Factor, "1" },
            { SensorType.Power, "W" },
            { SensorType.Data, "GB" },
            { SensorType.Frequency, "Hz" },
            { SensorType.Energy, "mWh" },
            { SensorType.Noise, "dBA" },
            { SensorType.Conductivity, "µS/cm" },
            { SensorType.Humidity, "%" }
        };

        foreach (SensorType type in Enum.GetValues(typeof(SensorType)))
        {
            string typeName = type.ToString();
            var axis = new WholeStepAxis
            {
                Percent = type is SensorType.Load or SensorType.Control or SensorType.Level or SensorType.Humidity,
                View = () => ValuesInView(typeName),
                Position = AxisPosition.Left,
                MajorGridlineStyle = LineStyle.Solid,
                MajorGridlineThickness = 1,
                MajorGridlineColor = _timeAxis.MajorGridlineColor,
                MinorGridlineStyle = LineStyle.Solid,
                MinorGridlineThickness = 1,
                MinorGridlineColor = _timeAxis.MinorGridlineColor,
                AxislineStyle = LineStyle.Solid,
                Title = typeName,
                Key = typeName,
                AbsoluteMinimum = -AxisLimit,
                AbsoluteMaximum = AxisLimit,
            };

            var annotation = new LineAnnotation
            {
                Type = LineAnnotationType.Horizontal,
                ClipByXAxis = false,
                ClipByYAxis = false,
                LineStyle = LineStyle.Solid,
                Color = Theme.Current.PlotBorderColor.ToOxyColor(),
                YAxisKey = typeName,
                StrokeThickness = 2,
            };

#pragma warning disable CS0618 //obsolete warning

            axis.AxisChanged += (sender, args) =>
            {
                annotation.Y = axis.ActualMinimum;

                // K26K: remember whether the user zoomed or panned this axis, or put it back to autoscaling.
                if (args.ChangeType == AxisChangeTypes.Reset)
                {
                    _userZoomedAxes.Remove(type);
                }
                else
                {
                    _userZoomedAxes.Add(type);
                    axis.MajorStep = double.NaN;
                }
            };
            axis.TransformChanged += (sender, args) => annotation.Y = axis.ActualMinimum;

#pragma warning restore CS0618 //obsolete warning

            // K26K: ranges saved by older versions froze the axes, so they are only used from version 2 on.
            if (_settings.GetValue("plotPanel.RangesVersion", 0) >= RangesVersion)
            {
                float min = _settings.GetValue("plotPanel.Min" + axis.Key, float.NaN);
                float max = _settings.GetValue("plotPanel.Max" + axis.Key, float.NaN);

                // Skip unset and broken ranges (e.g. Infinity saved after zooming out too far), as OxyPlot can't draw them.
                if (IsValidRange(min, max))
                    axis.Zoom(min, max);
            }

            if (units.ContainsKey(type))
                axis.Unit = units[type];

            _axes.Add(type, axis);
            _annotations.Add(type, annotation);
        }

        var model = new ScaledPlotModel(_dpiXScale, _dpiYScale);
        model.Axes.Add(_timeAxis);
        foreach (LinearAxis axis in _axes.Values)
            model.Axes.Add(axis);
        model.IsLegendVisible = false;

        return model;
    }

    private void SetDpi()
    {
        // https://msdn.microsoft.com/en-us/library/windows/desktop/dn469266(v=vs.85).aspx
        const int defaultDpi = 96;
        Graphics g = CreateGraphics();

        try
        {
            _dpiX = g.DpiX;
            _dpiY = g.DpiY;
        }
        finally
        {
            g.Dispose();
        }

        if (_dpiX > 0)
            _dpiXScale = _dpiX / defaultDpi;
        if (_dpiY > 0)
            _dpiYScale = _dpiY / defaultDpi;
    }

    public void SetSensors(List<ISensor> sensors, IDictionary<ISensor, Color> colors, double strokeThickness)
    {
        _model.Series.Clear();
        _seriesSensors.Clear();
        _strokeThickness = strokeThickness;
        var types = new HashSet<SensorType>();

        // with a legend the series are grouped by axis, so the legend reads axis by axis
        IEnumerable<ISensor> ordered = Theme.Current.PlotShowLegend ? sensors.OrderBy(s => s.SensorType) : sensors;
        var curves = new List<(SeamedLineSeries Series, double Range)>();
        foreach (ISensor sensor in ordered)
        {
            var series = new SeamedLineSeries
            {
                ItemsSource = CurvePoints(sensor),
                Color = colors[sensor].ToOxyColor(),
                StrokeThickness = strokeThickness,
                YAxisKey = _axes[sensor.SensorType].Key,
                Title = sensor.Hardware.Name + " " + sensor.Name
            };

            curves.Add((series, Theme.Current.PlotCurveVeil > 0 ? RangeInView(sensor) : 0));
            _seriesSensors[series] = sensor;

            types.Add(sensor.SensorType);
        }
        // the curves that move least lie below the others, where their seam hides nothing
        foreach ((SeamedLineSeries series, _) in curves.OrderBy(c => c.Range))
            _model.Series.Add(series);
        ApplySeriesStyle();

        foreach (KeyValuePair<SensorType, WholeStepAxis> pair in _axes.Reverse())
        {
            LinearAxis axis = pair.Value;
            SensorType type = pair.Key;
            axis.IsAxisVisible = types.Contains(type);
        }

        // K26K: a hint while nothing is plotted (only designs that define one)
        _model.Title = sensors.Count == 0 && !Theme.Current.PaintsPlotHint ? Theme.Current.PlotEmptyHint : null;
        _model.TitleFontSize = 12;
        _model.TitleFontWeight = OxyPlot.FontWeights.Normal;

        UpdateAxesInteraction();
        UpdateAxesPosition();
        InvalidatePlot();
    }

    // How far a sensor went up and down in the time that is in view.
    private double RangeInView(ISensor sensor)
    {
        double span = VisibleTimeSpanSeconds, low = double.MaxValue, high = double.MinValue;
        DateTime from = double.IsNaN(span) ? DateTime.MinValue : DateTime.UtcNow.AddSeconds(-span);
        foreach (SensorValue value in sensor.Values)
        {
            if (value.Time < from || float.IsNaN(value.Value) || float.IsInfinity(value.Value))
                continue;
            low = Math.Min(low, value.Value);
            high = Math.Max(high, value.Value);
        }
        return Math.Max(0, high - low);
    }

    // The values that the curves of an axis take in the time that is in view.
    private (double Low, double High, double From, double To) ValuesInView(string axisKey)
    {
        double from = _timeAxis.ActualMinimum, to = _timeAxis.ActualMaximum, low = double.PositiveInfinity, high = double.NegativeInfinity;
        foreach (SeamedLineSeries series in _model.Series.OfType<SeamedLineSeries>())
        {
            if (series.YAxisKey == axisKey)
                series.Include(from, to, ref low, ref high);
        }
        return (low, high, from, to);
    }

    // K26K: hidden axes have no height on screen. Zooming or panning them divided by zero and set
    // their range to -Infinity, which crashed the plot as soon as such an axis became visible.
    // So only visible axes can be zoomed or panned.
    private void UpdateAxesInteraction()
    {
        foreach (LinearAxis axis in _axes.Values)
        {
            axis.IsZoomEnabled = axis.IsAxisVisible && (_yAxesEnableZoom?.Value ?? true);
            axis.IsPanEnabled = axis.IsAxisVisible;
        }
    }

    // K26K: read by the web interface to mirror the desktop plot.
    public bool StackedAxes => _stackedAxes?.Value ?? true;

    // K26K: true while the visible time reaches up to now
    public bool ShowsNewestValues => _timeAxis.ActualMinimum <= VisibleTimeSpanSeconds * 0.02;

    // K26K: visible time span of the plot in seconds (NaN while the plot has not been drawn yet).
    public double VisibleTimeSpanSeconds => _timeAxis.ActualMaximum - Math.Max(0, _timeAxis.ActualMinimum);

    public void UpdateStrokeThickness(double strokeThickness)
    {
        _strokeThickness = strokeThickness;
        foreach (LineSeries series in _model.Series)
        {
            series.StrokeThickness = Math.Max(strokeThickness, Theme.Current.PlotMinStrokeThickness);
        }
        InvalidatePlot();
    }

    // K26K: designs can lay every curve on soft light and on a seam in the color of the ground, so crossing curves run over and under each other.
    private sealed class SeamedLineSeries : LineSeries
    {
        private readonly List<IList<ScreenPoint>> _drawn = new List<IList<ScreenPoint>>();

        public override void Render(IRenderContext rc)
        {
            _drawn.Clear();
            base.Render(rc);
        }

        protected override void RenderLine(IRenderContext rc, IList<ScreenPoint> pointsToRender)
        {
            Theme theme = Theme.Current;
            bool begins = false;
            if (theme.PlotSmoothCurves)
            {
                pointsToRender = Smooth(pointsToRender);
                // a recording that begins within the view fades in
                begins = pointsToRender.Count > 1 && pointsToRender[0].X > PlotModel.PlotArea.Left + 1;
            }
            if (begins)
                RenderBegin(rc, theme, pointsToRender);
            if (pointsToRender.Count > 1)
                RenderBelow(rc, theme, pointsToRender, 1);
            base.RenderLine(rc, pointsToRender);
            if (begins)
            {
                rc.PopClip();
                pointsToRender = Rest(pointsToRender, pointsToRender[0].X + FadeIn);
            }
            if (theme.PlotCurveVeil > 0 && pointsToRender.Count > 1)
                _drawn.Add(pointsToRender.ToArray());
        }

        // the soft light and the seam
        private void RenderBelow(IRenderContext rc, Theme theme, IList<ScreenPoint> points, double opacity)
        {
            if (theme.PlotCurveLight)
            {
                rc.DrawLine(points, OxyColor.FromAColor((byte)(20 * opacity), ActualColor), StrokeThickness + 6, EdgeRenderingMode, null, LineJoin.Round);
                rc.DrawLine(points, OxyColor.FromAColor((byte)(38 * opacity), ActualColor), StrokeThickness + 2, EdgeRenderingMode, null, LineJoin.Round);
            }
            double seam = theme.PlotCurveSeam;
            if (seam > 0)
                rc.DrawLine(points, OxyColor.FromAColor((byte)(255 * theme.PlotCurveSeamOpacity * opacity), theme.PlotBackgroundColor.ToOxyColor()), StrokeThickness + 2 * seam, EdgeRenderingMode, null, LineJoin);
        }

        // pixels on which a recording fades in
        private const int FadeIn = 12;

        // Draws the first pixels of a line, one column after the other and each of them a little stronger. Afterwards only the rest of the
        // line can be drawn; the caller takes the clip away again.
        private void RenderBegin(IRenderContext rc, Theme theme, IList<ScreenPoint> points)
        {
            OxyRect area = GetClippingRect();
            double from = Math.Floor(points[0].X);
            IList<ScreenPoint> piece = points.TakeWhile((p, i) => i == 0 || points[i - 1].X <= from + FadeIn + 1).ToList();
            for (int i = 0; i < FadeIn; i++)
            {
                double opacity = (i + 0.5) / FadeIn;
                rc.PushClip(new OxyRect(from + i, area.Top, 1, area.Height));
                RenderBelow(rc, theme, piece, opacity);
                rc.DrawLine(piece, OxyColor.FromAColor((byte)(255 * opacity), ActualColor), StrokeThickness, EdgeRenderingMode, null, LineJoin);
                rc.PopClip();
            }
            rc.PushClip(new OxyRect(from + FadeIn, area.Top, Math.Max(0, area.Right + 8 - from - FadeIn), area.Height));
        }

        // the part of a line behind this place
        private static IList<ScreenPoint> Rest(IList<ScreenPoint> points, double x)
        {
            int next = 1;
            while (next < points.Count && points[next].X <= x)
                next++;
            if (next == points.Count)
                return new ScreenPoint[0];
            ScreenPoint a = points[next - 1], b = points[next];
            return points.Skip(next).Prepend(new ScreenPoint(x, a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X))).ToList();
        }

        // A monotone cubic curve through all points (after Fritsch and Butland): between two of them it never leaves their values.
        private static IList<ScreenPoint> Smooth(IList<ScreenPoint> points)
        {
            const double Step = 4;
            int n = points.Count;
            if (n < 3)
                return points;
            double[] width = new double[n - 1], slope = new double[n - 1], tangent = new double[n];
            for (int i = 0; i < n - 1; i++)
            {
                width[i] = points[i + 1].X - points[i].X;
                if (width[i] < 0)
                    return points;
                slope[i] = width[i] > 0 ? (points[i + 1].Y - points[i].Y) / width[i] : 0;
            }
            // points that stand close together need no curve between them
            if (width.Max() <= Step)
                return points;
            tangent[0] = slope[0];
            tangent[n - 1] = slope[n - 2];
            for (int i = 1; i < n - 1; i++)
            {
                double before = 2 * width[i] + width[i - 1], after = width[i] + 2 * width[i - 1];
                tangent[i] = slope[i - 1] * slope[i] <= 0 ? 0 : (before + after) / (before / slope[i - 1] + after / slope[i]);
            }

            var curve = new List<ScreenPoint>(4 * n) { points[0] };
            for (int i = 0; i < n - 1; i++)
            {
                int steps = Math.Min(16, (int)Math.Ceiling(width[i] / Step));
                for (int j = 1; j < steps; j++)
                {
                    double s = j / (double)steps, t = 1 - s;
                    curve.Add(new ScreenPoint(points[i].X + s * width[i],
                                              (1 + 2 * s) * t * t * points[i].Y + s * s * (3 - 2 * s) * points[i + 1].Y + s * t * width[i] * (t * tangent[i] - s * tangent[i + 1])));
                }
                curve.Add(points[i + 1]);
            }
            return curve;
        }

        /// <summary>Draws the same lines once more, faintly.</summary>
        public void RenderAgain(IRenderContext rc, double opacity)
        {
            rc.PushClip(GetClippingRect());
            foreach (IList<ScreenPoint> line in _drawn)
                rc.DrawLine(line, OxyColor.FromAColor((byte)(255 * opacity), ActualColor), StrokeThickness, EdgeRenderingMode, null, LineJoin);
            rc.PopClip();
        }

        // a curve on the very first or last grid line is drawn as a whole
        public override OxyRect GetClippingRect()
        {
            OxyRect rect = base.GetClippingRect();
            return Theme.Current.PlotWholeSteps ? new OxyRect(rect.Left, rect.Top - 4, rect.Width, rect.Height + 8) : rect;
        }

        /// <summary>Widens a range so that it holds everything the curve shows between two points in time.</summary>
        public void Include(double from, double to, ref double low, ref double high)
        {
            DataPoint before = DataPoint.Undefined;
            foreach (DataPoint point in ActualPoints)
            {
                if (!point.IsDefined())
                {
                    before = point;
                    continue;
                }
                if (point.X >= from && point.X <= to)
                {
                    low = Math.Min(low, point.Y);
                    high = Math.Max(high, point.Y);
                }
                // the curve also crosses the edges of the view
                if (before.IsDefined() && before.X != point.X)
                {
                    IncludeEdge(before, point, from, ref low, ref high);
                    IncludeEdge(before, point, to, ref low, ref high);
                }
                before = point;
            }
        }

        private static void IncludeEdge(DataPoint a, DataPoint b, double x, ref double low, ref double high)
        {
            if ((a.X - x) * (b.X - x) >= 0)
                return;
            double y = a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X);
            low = Math.Min(low, y);
            high = Math.Max(high, y);
        }
    }

    // Every curve once more, faintly and above all others: where curves lie on each other the covered one still shows.
    private sealed class CurveVeil : Annotation
    {
        public CurveVeil()
        {
            Layer = AnnotationLayer.AboveSeries;
        }

        public override void Render(IRenderContext rc)
        {
            foreach (SeamedLineSeries series in PlotModel.Series.OfType<SeamedLineSeries>())
                series.RenderAgain(rc, Theme.Current.PlotCurveVeil);
        }

        public override OxyRect GetClippingRect() => OxyRect.Everything;
    }

    // What the design shows while no sensor is plotted.
    private sealed class EmptyHint : Annotation
    {
        public override void Render(IRenderContext rc)
        {
            if (PlotModel.Series.Count == 0)
                Theme.Current.PaintPlotHint(rc, PlotModel.PlotArea);
        }

        public override OxyRect GetClippingRect() => OxyRect.Everything;
    }

    private void UpdateAxesPosition()
    {
        if (_stackedAxes.Value)
        {
            int count = _axes.Values.Count(axis => axis.IsAxisVisible);
            double start = 0.0;
            bool room = Theme.Current.PlotHeadRoom.Other > 0;
            (double height, double gaps, double area) = room ? FitHeads(count) : default;
            int above = count;
            foreach (KeyValuePair<SensorType, WholeStepAxis> pair in _axes.Reverse())
            {
                WholeStepAxis axis = pair.Value;
                axis.StartPosition = start;
                double delta = axis.IsAxisVisible ? 1.0 / count : 0;
                start += delta;
                axis.EndPosition = start;
                // K26K: designs can leave a gap between stacked axes so their labels do not touch
                // (the gap sits above every axis, where its head is drawn)
                double gap = Theme.Current.PlotStackGap;
                if (axis.IsAxisVisible && gap > 0 && delta > gap * 2)
                    axis.EndPosition -= gap;
                if (axis.IsAxisVisible && room)
                {
                    axis.EndPosition = axis.StartPosition + height / area;
                    start = --above == 0 ? 1 : axis.EndPosition + gaps / area;
                    axis.Height = height;
                    axis.TextColor = _headsFit ? Theme.Current.PlotTextColor.ToOxyColor() : OxyColors.Transparent;
                }
                axis.PositionTier = 0;
                axis.MajorGridlineStyle = LineStyle.Solid;
                axis.MinorGridlineStyle = LineStyle.Solid;
                LineAnnotation annotation = _annotations[pair.Key];
                annotation.Y = axis.ActualMinimum;
                // (above the first head there is no line, also not the one of a hidden axis)
                bool line = axis.IsAxisVisible || !room;
                if (!line)
                    _model.Annotations.Remove(annotation);
                else if (!_model.Annotations.Contains(annotation))
                    _model.Annotations.Add(annotation);
            }
        }
        else
        {
            int tier = 0;

            foreach (KeyValuePair<SensorType, WholeStepAxis> pair in _axes.Reverse())
            {
                LinearAxis axis = pair.Value;

                if (axis.IsAxisVisible)
                {
                    axis.StartPosition = 0;
                    axis.EndPosition = 1;
                    axis.PositionTier = tier;
                    tier++;
                }
                else
                {
                    axis.StartPosition = 0;
                    axis.EndPosition = 0;
                    axis.PositionTier = 0;
                }
                axis.MajorGridlineStyle = LineStyle.None;
                axis.MinorGridlineStyle = LineStyle.None;
                LineAnnotation annotation = _annotations[pair.Key];
                if (_model.Annotations.Contains(annotation)) 
                    _model.Annotations.Remove(_annotations[pair.Key]);
            }
        }
    }

    // Every head has the same room, the axes share the rest evenly: height of every axis, of every gap and of all together in pixels at 96 DPI.
    private (double Axis, double Gap, double Area) FitHeads(int count)
    {
        // (the labels below the curves take as much room as in the last picture)
        double below = _model.ActualPlotMargins.Bottom > 0 ? _model.ActualPlotMargins.Bottom : 24 * _dpiYScale;
        double area = Math.Max(40, ((_plot?.ClientSize.Height ?? 0) - _model.Padding.Top - _model.Padding.Bottom - below) / _dpiYScale);
        count = Math.Max(1, count);

        // with many axes the heads move closer, but never onto the curves above them
        (double first, double gap) = Theme.Current.PlotHeadRoom;
        double less = Math.Min(1, 0.3 * area / (first + (count - 1) * gap));
        first = Math.Max(first * less, 19);
        gap = Math.Max(gap * less, 25);
        double axis = (area - first - (count - 1) * gap) / count;
        _headsFit = axis >= 16;
        if (!_headsFit)
        {
            // too low for them: the curves get their room
            gap = Math.Min(8, 0.4 * area / count);
            axis = (area - 4 - (count - 1) * gap) / count;
        }
        return (axis, gap, area);
    }

    public void InvalidatePlot()
    {
        _now = DateTime.UtcNow;

        if (_axes != null)
        {
            if (Theme.Current.PlotHeadRoom.Other > 0)
                UpdateAxesPosition();
            foreach (KeyValuePair<SensorType, WholeStepAxis> pair in _axes)
            {
                WholeStepAxis axis = pair.Value;
                SensorType type = pair.Key;
                if (type == SensorType.Temperature)
                    axis.Unit = _unitManager.TemperatureUnit == TemperatureUnit.Celsius ? "°C" : "°F";
                    
                if (!_stackedAxes.Value) 
                    continue;

                var annotation = _annotations[pair.Key];
                annotation.Y = axis.ActualMaximum;
            }

            ResetInvalidAxes();
            ApplyAxisTitles();
            UpdateAxisHeads();
            UpdateSeriesTitles();
            UpdateEndMarkers();
        }

        _plot?.InvalidatePlot(true);
    }

    // Without a frame around the plot the marker of a value at the very edge is drawn as a whole.
    private sealed class EndMarker : PointAnnotation
    {
        private const double LightRadius = 11;

        public override void Render(IRenderContext rc)
        {
            if (Theme.Current.PlotCurveLight && Size > 0 && !double.IsNaN(X) && !double.IsNaN(Y))
            {
                // discs that lie on each other: the light rises softly towards the middle
                double x = XAxis.Transform(X), y = YAxis.Transform(Y), before = 0;
                for (double r = LightRadius; r >= 2; r--)
                {
                    double light = 0.62 * Math.Pow(1 - (r - 0.5) / LightRadius, 1.7);
                    rc.DrawEllipse(new OxyRect(x - r, y - r, 2 * r, 2 * r), OxyColor.FromAColor((byte)Math.Round(255 * (light - before) / (1 - before)), Fill), OxyColors.Undefined, 0, EdgeRenderingMode);
                    before = light;
                }
            }
            base.Render(rc);
        }

        public override OxyRect GetClippingRect()
        {
            double room = Theme.Current.PlotFrame ? 0 : Theme.Current.PlotCurveLight ? LightRadius : Size + StrokeThickness;
            return base.GetClippingRect().Inflate(room, room);
        }
    }

    // The head stays at the top of its axis, also in the moment the axis changes its range.
    private sealed class AxisHead : TextAnnotation
    {
        /// <summary>Drawn behind the text in its own color; null for none.</summary>
        public string Unit { get; set; }
        public OxyColor UnitColor { get; set; }

        public override void Render(IRenderContext rc)
        {
            if (!double.IsNaN(XAxis.ActualMaximum) && !double.IsNaN(YAxis.ActualMaximum))
                TextPosition = new DataPoint(XAxis.ActualMaximum, YAxis.ActualMaximum);
            base.Render(rc);
            if (string.IsNullOrEmpty(Unit))
                return;
            double x = XAxis.Transform(TextPosition.X) + Offset.X + TextWidth(rc, Text + " .") - TextWidth(rc, ".");
            rc.DrawText(new ScreenPoint(x, YAxis.Transform(TextPosition.Y) + Offset.Y), Unit, UnitColor, ActualFont, ActualFontSize, ActualFontWeight, 0,
                        OxyPlot.HorizontalAlignment.Left, OxyPlot.VerticalAlignment.Bottom);
        }

        // (a space at the end of a text has no width of its own)
        private double TextWidth(IRenderContext rc, string text) => rc.MeasureText(text, ActualFont, ActualFontSize, ActualFontWeight).Width;
    }

    // A head at the top left of every visible axis area; the time axis runs right to left, so its maximum is the left edge.
    private void UpdateAxisHeads()
    {
        foreach (KeyValuePair<SensorType, WholeStepAxis> pair in _axes)
        {
            LinearAxis axis = pair.Value;
            bool show = AxisHeadsActive && _headsFit && axis.IsAxisVisible && !double.IsNaN(axis.ActualMaximum) && !double.IsNaN(_timeAxis.ActualMaximum);
            _axisHeads.TryGetValue(pair.Key, out AxisHead head);
            if (!show)
            {
                if (head != null && _model.Annotations.Contains(head))
                    _model.Annotations.Remove(head);
                continue;
            }

            if (head == null)
            {
                head = new AxisHead
                {
                    YAxisKey = axis.Key,
                    TextHorizontalAlignment = OxyPlot.HorizontalAlignment.Left,
                    // sits in the gap above the axis, on the dashed separator, not on a grid line
                    TextVerticalAlignment = OxyPlot.VerticalAlignment.Bottom,
                    Stroke = OxyColors.Transparent,
                    FontWeight = FontWeights.Bold,
                    FontSize = 12,
                    Padding = new OxyThickness(6, 2, 6, 3),
                    ClipByYAxis = false,
                    Layer = AnnotationLayer.AboveSeries
                };
                _axisHeads[pair.Key] = head;
            }

            if (!_model.Annotations.Contains(head))
                _model.Annotations.Add(head);
            head.Text = Theme.Current.PlotAxisHead(axis.Key, axis.Unit);
            head.TextColor = Theme.Current.PlotHeadColor.ToOxyColor();
            head.Unit = Theme.Current.PlotAxisUnit(axis.Unit);
            head.UnitColor = Theme.Current.PlotTextColor.ToOxyColor();
            // with a room of its own the head stands free above its axis
            bool free = Theme.Current.PlotHeadRoom.Other > 0;
            head.Offset = new ScreenVector(0, free ? -6 * _dpiYScale : 0);
            head.Background = free ? OxyColors.Undefined : OxyColor.FromAColor(200, Theme.Current.PlotBackgroundColor.ToOxyColor());
            head.TextPosition = new DataPoint(_timeAxis.ActualMaximum, axis.ActualMaximum);
        }
    }

    public void TimeAxisZoom(double min, double max)
    {
        bool timeAxisIsZoomEnabled = _timeAxis.IsZoomEnabled;

        _timeAxis.IsZoomEnabled = true;
        _timeAxis.Zoom(min, max);
        InvalidatePlot();
        _timeAxis.IsZoomEnabled = timeAxisIsZoomEnabled;
    }

    public void AutoscaleAllYAxes()
    {
        // K26K: Zoom() is ignored while "Enable Zoom" is off, so "Autoscale All" did nothing then.
        // Reset() always returns an axis to autoscaling.
        foreach (LinearAxis axis in _axes.Values)
            axis.Reset();

        _userZoomedAxes.Clear();
        InvalidatePlot();
    }
}
