// K26K Hardware Monitor - the Braid design of the main window: a tree of light threads, header and status strip.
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
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Aga.Controls.Tree;
using Aga.Controls.Tree.NodeControls;
using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.Windows.Forms.Telemetry;
using LibreHardwareMonitor.Windows.Forms.UI.Braid;
using LibreHardwareMonitor.Windows.Forms.UI.Design;
using LibreHardwareMonitor.Windows.Forms.UI.SciFi;
using LibreHardwareMonitor.Windows.Forms.UI.Themes;

namespace LibreHardwareMonitor.Windows.Forms.UI;

public sealed partial class MainForm
{
    private BraidHeader _braidHeader;
    private BraidStatusBar _braidStatus;
    private Font _braidTreeFont;
    private Font _braidMenuFont;
    private Font _braidValueFont;
    private Font _braidGroupFont;
    private Font _braidDeviceFont;
    private Font _braidSmallFont;
    private string _braidPlotTitle = "", _braidAxesTitle = "";
    private int _treeColumnReserve;
    private readonly int[] _columnScale = new int[4];
    private bool _scalingColumns;
    private readonly Dictionary<ToolStripItem, Padding> _menuMargins = new();
    // the row under the pointer
    private TreeNodeAdv _braidHover;

    private static readonly MeterPalette BraidMeters = new()
    {
        Warm = BraidColors.Warm,
        Off = BraidColors.Thread,
        Threads = true
    };

    private static readonly IconTint BraidIcons = new() { Color = BraidColors.Other, OffsetR = 0.05f, OffsetG = 0.04f, OffsetB = 0.07f };

    private Font BraidTreeFont => _braidTreeFont ??= FontManager.CreateFont(9.75f);
    private Font BraidMenuFont => _braidMenuFont ??= FontManager.CreateBraidFont(8.75f, true);
    private Font BraidValueFont => _braidValueFont ??= FontManager.CreateFont(9.75f, FontStyle.Bold);
    private Font BraidGroupFont => _braidGroupFont ??= FontManager.CreateBraidFont(10.5f);
    private Font BraidDeviceFont => _braidDeviceFont ??= FontManager.CreateBraidFont(11f, true);
    private Font BraidSmallFont => _braidSmallFont ??= FontManager.CreateFont(9f);

    // no frames: the content keeps a small distance to the edges, the plot has room for its title
    private Padding BraidTreePadding => Scale(new Padding(10, 6, 14, 6));
    private Padding BraidPlotPadding => Scale(new Padding(10, 32, 12, 4));

    private void InitializeBraid()
    {
        nodeTextBoxText.DrawText += BraidTree_DrawText;
        nodeTextBoxValue.DrawText += BraidTree_DrawText;
        nodeTextBoxMin.DrawText += BraidTree_DrawText;
        nodeTextBoxMax.DrawText += BraidTree_DrawText;
        nodeImage.IsVisibleValueNeeded += (_, e) =>
        {
            // the threads take the place of the icons
            if (_design == UiDesign.Braid)
                e.Value = false;
        };
        treeView.RowDraw += BraidTree_RowDraw;
        treeView.ControlAdded += BraidTree_ControlAdded;
        treeView.MouseMove += (_, e) => HoverBraidRow(e.Location);
        treeView.MouseLeave += delegate { HoverBraidRow(null); };
        // the rows move below the resting pointer
        treeView.Scroll += delegate { HoverBraidRow(_braidHover == null ? null : treeView.PointToClient(Cursor.Position)); };
        splitContainer.Panel2.Paint += BraidPlotPanel_Paint;
        // the items of this menu are new every time
        treeContextMenu.Opening += delegate { PadMenus(); };
    }

    // The box for a new name has the colors and the letters of the tree, and stands where the name stood.
    private void BraidTree_ControlAdded(object sender, ControlEventArgs e)
    {
        TreeNodeAdv edited = treeView.CurrentNode;
        if (_design != UiDesign.Braid || !(e.Control is TextBox box) || !(edited?.Tag is Node node))
            return;
        box.BorderStyle = BorderStyle.None;
        box.BackColor = BraidColors.Thread;
        box.ForeColor = BraidColors.Text;
        box.Font = BraidNameFont(node);
        // the tree puts the box to the upper edge of the row and into the first column, again after every letter
        bool moves = false;
        void Place()
        {
            if (moves)
                return;
            moves = true;
            var row = new BraidRow(treeView, Rectangle.Empty, DeviceDpi / 96f);
            int left = box.Left + (int)Math.Round(3 * row.K), end = (int)BraidNameEnd(row, edited) - treeView.OffsetX;
            box.Bounds = new Rectangle(left, box.Top + (treeView.RowHeight - box.Height) / 2, Math.Max(end, box.Right) - left, box.Height);
            moves = false;
        }
        box.LocationChanged += delegate { Place(); };
        Place();
    }

    // Marks the row at this place. Only the row that was marked before and the new one are drawn again.
    private void HoverBraidRow(Point? at)
    {
        int head = treeView.ColumnHeaderHeight;
        bool inside = _design == UiDesign.Braid && at.HasValue && treeView.ClientRectangle.Contains(at.Value) && at.Value.Y >= head;
        TreeNodeAdv node = inside ? treeView.GetNodeAt(at.Value) : null;
        if (node == _braidHover)
            return;
        TreeNodeAdv before = _braidHover;
        _braidHover = node;
        for (int y = head; y < treeView.ClientSize.Height; y += treeView.RowHeight)
        {
            TreeNodeAdv row = treeView.GetNodeAt(new Point(0, y));
            if (row == null)
                break;
            if (row == before || row == node)
                treeView.Invalidate(new Rectangle(0, y, treeView.ClientSize.Width, treeView.RowHeight));
        }
    }

    /// <summary>What the tree itself draws: Braid replaces the dotted lines by threads and aligns the numbers to the right.</summary>
    private void ApplyTreeLayout()
    {
        bool braid = _design == UiDesign.Braid;
        treeView.ShowLines = !braid;
        HorizontalAlignment numbers = braid ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        nodeTextBoxValue.TextAlign = numbers;
        nodeTextBoxMin.TextAlign = numbers;
        nodeTextBoxMax.TextAlign = numbers;
        splitContainer.SplitterWidth = braid ? (int)Math.Round(11 * DeviceDpi / 96f) : _classicSplitterWidth;
        PadMenus();
        // right aligned numbers end before the scroll bar
        _treeColumnReserve = braid ? (int)Math.Round(16 * DeviceDpi / 96f) : 0;
        ScaleNumberColumns(braid ? DeviceDpi / 96f : 1);
    }

    // The lists of the menus keep a small distance to their frame: some room above the first item and below the last one.
    private void PadMenus()
    {
        foreach (KeyValuePair<ToolStripItem, Padding> pair in _menuMargins)
            pair.Key.Margin = pair.Value;
        _menuMargins.Clear();
        _plotPanel.Menu.Font = _design == UiDesign.Braid ? BraidMenuFont : null;
        if (_design != UiDesign.Braid)
            return;
        foreach (ToolStripItem item in mainMenu.Items)
            PadMenu((item as ToolStripDropDownItem)?.DropDownItems);
        PadMenu(_plotPanel.Menu.Items);
        PadMenu(treeContextMenu.Items);
    }

    private void PadMenu(ToolStripItemCollection items)
    {
        if (items == null || items.Count == 0)
            return;
        int room = (int)Math.Round(3 * DeviceDpi / 96f);
        ToolStripItem first = items[0], last = items[items.Count - 1];
        _menuMargins[first] = first.Margin;
        _menuMargins[last] = last.Margin;
        first.Margin += new Padding(0, room, 0, 0);
        last.Margin += new Padding(0, 0, 0, room);
        foreach (ToolStripItem item in items)
            PadMenu((item as ToolStripDropDownItem)?.DropDownItems);
    }

    // What the display scaling adds to the columns with the numbers; the settings keep the widths without it.
    private void ScaleNumberColumns(float k)
    {
        _scalingColumns = true;
        for (int i = 1; i < treeView.Columns.Count; i++)
        {
            TreeColumn column = treeView.Columns[i];
            int width = column.Width - _columnScale[i];
            _columnScale[i] = (int)Math.Round((width - (i == 1 && _valueColumnWidened ? MeterRoom : 0)) * (k - 1));
            column.Width = width + _columnScale[i];
        }
        _scalingColumns = false;
    }

    /// <summary>In a narrow tree the names keep their room and the meters give way; in a wide one the meters are longer.</summary>
    private void FitMeters()
    {
        if (_design != UiDesign.Braid)
            return;
        float k = DeviceDpi / 96f, room = treeView.Columns[0].Width + (_valueColumnWidened ? MeterRoom : 0);
        SetMeterWidth((int)Math.Round((room >= 700 * k ? 120 : SciFiBarControl.DefaultWidth) * k));
        ShowMeters(room - MeterRoom >= 210 * k);
    }

    /// <summary>"Glow Effects" and "Reduced Motion" also apply to the normal view of Braid.</summary>
    private void ApplyBraidOptions()
    {
        BraidTheme.Glow = _fancyGlowItem.Checked;
        if (_braidHeader != null)
            _braidHeader.Still = _reducedMotionItem.Checked;
        if (_design != UiDesign.Braid)
            return;
        _braidHeader?.Invalidate();
        _braidStatus?.Invalidate();
        treeView.Invalidate();
        _plotPanel.InvalidatePlot();
    }

    private void CreateBraidChrome()
    {
        if (_braidHeader != null)
            return;
        // the picture of the Fancy view is worked out while the window opens
        BraidMaterial.Prepare();
        _braidHeader = new BraidHeader { Still = _reducedMotionItem.Checked };
        _braidHeader.FancyRequested += delegate { EnterFancy(); };
        _braidStatus = new BraidStatusBar();
        AttachFrameHitTests(_braidHeader, _braidHeader.IsOnButton, _braidStatus);
    }

    // ---------- tree ----------

    private static bool IsDead(ISensor sensor)
    {
        // a sensor that never reported anything (e.g. no driver access) or has no number to show (e.g. the load of a line that is not connected)
        float? v = sensor.Value;
        return !v.HasValue || float.IsNaN(v.Value) || v.Value == 0 && (sensor.Max ?? 0) == 0;
    }

    /// <summary>The value of a sensor as the tree shows it: the sign says hot also without the color.</summary>
    private static string BraidValue(SensorNode node) =>
        IsDead(node.Sensor) ? "n/a" : SystemMetrics.HeatShare(node.Sensor) >= SystemMetrics.HotShare ? "▲ " + node.Value : node.Value;

    /// <summary>The name of a sensor in the plot has the color of its curve, light enough to be read; null for all others.</summary>
    private Color? CurveNameColor(ISensor sensor) =>
        plotMenuItem.Checked && _sensorPlotColors != null && _sensorPlotColors.TryGetValue(sensor, out Color curve) ? BraidColors.Readable(curve) : null;

    private void BraidTree_DrawText(object sender, DrawEventArgs e)
    {
        if (_design != UiDesign.Braid || !(e.Node.Tag is Node node) || !node.IsVisible)
            return;

        if (sender == nodeTextBoxText && NeedsMoreRoom(e.Node, node))
            e.Text = "";
        if (node is SensorNode sensorNode)
        {
            ISensor sensor = sensorNode.Sensor;
            bool dead = IsDead(sensor);
            if (sender == nodeTextBoxValue)
            {
                // numbers stay in the color of the text, only temperatures on the way to the limit of their part stand out
                double heat = SystemMetrics.HeatShare(sensor);
                bool hot = heat >= SystemMetrics.HotShare;
                e.TextColor = dead ? BraidColors.Faint : hot ? BraidColors.Hot : heat >= SystemMetrics.WarmShare ? BraidColors.Warm : BraidColors.Text;
                e.Font = dead ? BraidTreeFont : BraidValueFont;
                e.Text = BraidValue(sensorNode);
            }
            else if (sender == nodeTextBoxMin || sender == nodeTextBoxMax)
            {
                e.TextColor = dead ? BraidColors.Faint : BraidColors.Dim;
                if (dead)
                    e.Text = "-";
            }
            else if (sender == nodeTextBoxText)
            {
                if (dead)
                    e.TextColor = BraidColors.Dim;
                else if (CurveNameColor(sensor) is { } name)
                    e.TextColor = name;
            }
            return;
        }

        if (sender != nodeTextBoxText)
            return;
        if (node is HardwareNode hardware)
        {
            e.TextColor = BraidColors.ForHardware(hardware.Hardware.HardwareType);
            e.Font = BraidDeviceFont;
        }
        else if (node is TypeNode)
        {
            e.TextColor = BraidColors.Text;
            e.Font = BraidGroupFont;
        }
        else
        {
            e.Font = BraidDeviceFont;
        }
    }

    // The threads of the tree: they leave the computer, every device continues one in its own color, its groups branch off,
    // the sensors hang at the ends. Rows are painted one by one, so each row draws the pieces that pass through it.
    private void BraidTree_RowDraw(object sender, TreeViewRowDrawEventArgs e)
    {
        if (_design != UiDesign.Braid)
            return;

        Graphics g = e.Graphics;
        if (!g.IsVisible(new Rectangle(treeView.OffsetX, e.RowRect.Top, treeView.ClientSize.Width, e.RowRect.Height)))
            return;
        var row = new BraidRow(treeView, e.RowRect, DeviceDpi / 96f);
        Color color = BraidColorOf(e.Node);
        BraidTheme.RowColor = e.Node.Level <= 1 ? BraidColors.Dim : color;
        if (e.Node.Tag is SensorNode sensorNode && _sensorPlotColors != null && _sensorPlotColors.TryGetValue(sensorNode.Sensor, out Color curve))
            BraidTheme.RowCurveColor = curve;

        // (no Graphics.Save here: texts would count the offset of the row twice)
        SmoothingMode smoothing = g.SmoothingMode;
        PixelOffsetMode offset = g.PixelOffsetMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        if (e.Node.Tag is HardwareNode device)
            DrawBraidDevice(g, row, e.Node, device, color);
        bool selected = e.Context.DrawSelection != DrawSelectionMode.None, hover = e.Node == _braidHover && !selected;
        if (selected)
            DrawBraidSelection(g, row, e.Node, e.Context.DrawSelection == DrawSelectionMode.Active);
        else if (hover)
            DrawBraidPill(g, row, e.Node, 46, 46);
        DrawBraidThreads(g, row, e.Node, IsLastInView(g, e.RowRect) && HasRowBelow(e.Node));
        DrawBraidName(g, row, e.Node);
        if (e.Node.Tag is TypeNode group)
            DrawBraidCount(g, row, e.Node, group, color);
        else if (e.Node.Tag is SensorNode sensor)
            DrawBraidLeader(g, row, e.Node, sensor, hover || selected);
        g.SmoothingMode = smoothing;
        g.PixelOffsetMode = offset;
    }

    /// <summary>The geometry of one row, in the coordinates of the tree.</summary>
    private readonly struct BraidRow
    {
        private readonly TreeViewAdv _tree;

        public BraidRow(TreeViewAdv tree, Rectangle rect, float k)
        {
            _tree = tree;
            K = k;
            Top = rect.Top;
            Bottom = rect.Bottom;
            // the middle of a pixel, where fine threads are sharp; expander, plot mark and meter stand on the same line
            Middle = rect.Top + rect.Height / 2 + 0.5f;
            Right = tree.OffsetX + tree.ClientSize.Width - 14 * k;
        }

        public float K { get; }
        public float Top { get; }
        public float Middle { get; }
        public float Bottom { get; }
        public float Right { get; }

        /// <summary>The column of the expander of a level; the thread of its children runs down there.</summary>
        public float Column(int level) => (level - 1) * _tree.GetScaledSize(_tree.Indent, false) + 7 + 5.5f;

        /// <summary>Where the plot mark or the text begins.</summary>
        public float Content(int level) => (level - 1) * _tree.GetScaledSize(_tree.Indent, false) + 7 + _tree.GetScaledSize(16, false);
    }

    private static Color BraidColorOf(TreeNodeAdv node)
    {
        for (TreeNodeAdv n = node; n != null; n = n.Parent)
        {
            if (n.Tag is HardwareNode hardware)
                return BraidColors.ForHardware(hardware.Hardware.HardwareType);
        }
        return BraidColors.Other;
    }

    // the threads below a node: strong below a device, fine below a group
    private static (Color Color, float Width) BraidThreadBelow(TreeNodeAdv parent) => parent.Tag switch
    {
        HardwareNode => (BraidColors.Mix(BraidColors.Background, BraidColorOf(parent), 0.78), 1.6f),
        TypeNode => (BraidColors.Mix(BraidColors.Background, BraidColorOf(parent), 0.42), 1.2f),
        _ => (BraidColors.Mix(BraidColors.Background, BraidColors.Other, 0.5), 1.2f)
    };

    // no whole row has room below this one
    private bool IsLastInView(Graphics g, Rectangle row)
    {
        using Matrix place = g.Transform;
        return row.Bottom + place.OffsetY + row.Height > treeView.ClientSize.Height + 1;
    }

    private static bool HasRowBelow(TreeNodeAdv node)
    {
        if (node.IsExpanded && node.Children.Count > 0)
            return true;
        for (TreeNodeAdv n = node; n.Parent != null; n = n.Parent)
        {
            if (n.NextNode != null)
                return true;
        }
        return false;
    }

    // a thread on its way down to the next row; it fades where the view ends before the tree does
    private static void DrawBraidThreadDown(Graphics g, BraidRow row, Color color, float width, float x, float from, bool fades)
    {
        float full = fades ? Math.Max(from, row.Middle) : row.Bottom;
        using (var pen = new Pen(color, width))
            g.DrawLine(pen, x, from, x, full);
        if (!fades)
            return;
        using var brush = new LinearGradientBrush(new PointF(0, full - 1), new PointF(0, row.Bottom + 1), color, BraidColors.Background);
        using var end = new Pen(brush, width);
        g.DrawLine(end, x, full, x, row.Bottom);
    }

    private void DrawBraidThreads(Graphics g, BraidRow row, TreeNodeAdv node, bool fades)
    {
        // a thread starts below the expander of an open node
        float k = row.K;
        if (node.IsExpanded && node.Children.Count > 0)
        {
            (Color color, float width) = BraidThreadBelow(node);
            DrawBraidThreadDown(g, row, color, width * k, row.Column(node.Level), row.Middle + 8 * k, fades);
        }

        for (TreeNodeAdv n = node; n.Parent != null && n.Level > 1; n = n.Parent)
        {
            float x = row.Column(n.Level - 1);
            (Color color, float width) = BraidThreadBelow(n.Parent);
            using var pen = new Pen(color, width * k) { EndCap = LineCap.Round };
            if (n == node)
            {
                // the branch to this row, with a soft bend; it ends at the expander, at the plot mark or with a small knot before the name
                bool mark = node.Tag is SensorNode && nodeCheckBox.IsVisible(node), knot = !node.CanExpand && !mark;
                float end = knot ? row.Content(node.Level) - 4 * k : mark ? row.Content(node.Level) + 2 * k : row.Column(node.Level) - 8 * k;
                float bend = Math.Min(11 * k, end - x);
                using var branch = new GraphicsPath();
                branch.AddLine(x, row.Top, x, row.Middle - bend);
                branch.AddBezier(x, row.Middle - bend, x, row.Middle - bend * 0.3f, x + bend * 0.3f, row.Middle, x + bend, row.Middle);
                branch.AddLine(x + bend, row.Middle, end, row.Middle);
                g.DrawPath(pen, branch);
                if (n.NextNode != null)
                    DrawBraidThreadDown(g, row, color, width * k, x, row.Middle - bend, fades);
                if (knot)
                {
                    using var fill = new SolidBrush(color);
                    g.FillEllipse(fill, end - 1.8f * k, row.Middle - 1.8f * k, 3.6f * k, 3.6f * k);
                }
            }
            else if (n.NextNode != null)
            {
                DrawBraidThreadDown(g, row, color, width * k, x, row.Top, fades);
            }
        }
    }

    private Font BraidNameFont(Node node) => node is SensorNode ? BraidTreeFont : node is TypeNode ? BraidGroupFont : BraidDeviceFont;

    // where the name of a row begins: behind the expander, and behind the mark of the plot
    private float BraidNameLeft(BraidRow row, TreeNodeAdv node) =>
        row.Content(node.Level) + (nodeCheckBox.IsVisible(node) ? treeView.GetScaledSize(NodeCheckBox.ImageSize, false) + nodeCheckBox.LeftMargin : 0) + nodeTextBoxText.LeftMargin;

    // the name is longer than its column
    private bool NeedsMoreRoom(TreeNodeAdv node, Node named) =>
        BraidNameLeft(new BraidRow(treeView, Rectangle.Empty, DeviceDpi / 96f), node) + TextRenderer.MeasureText(named.Text, BraidNameFont(named)).Width > treeView.Columns[0].Width;

    // Where the name of a row has to end: before the meter, before the first number, before the count of a device.
    private float BraidNameEnd(BraidRow row, TreeNodeAdv node)
    {
        const TextFormatFlags flags = TextFormatFlags.NoPadding;
        float k = row.K;
        if (node.Tag is HardwareNode device)
            return row.Right - (CountSensors(device) > 0 ? TextRenderer.MeasureText(CountText(device), BraidSmallFont, Size.Empty, flags).Width + 21 * k : 0);
        if (!(node.Tag is SensorNode sensor))
            return row.Right - 40 * k;
        float left = treeView.Columns[0].Width;
        if (treeView.Columns[1].IsVisible && SciFiBarControl.Active && SciFiBarControl.IsPercent(sensor.Sensor.SensorType))
            return left - 4 * k;
        string[] numbers = { BraidValue(sensor), sensor.Min, sensor.Max };
        for (int i = 0; i < numbers.Length; i++)
        {
            TreeColumn column = treeView.Columns[i + 1];
            if (!column.IsVisible)
                continue;
            // the highest value so far has the most digits
            int number = Math.Max(TextRenderer.MeasureText(numbers[i], BraidValueFont, Size.Empty, flags).Width, TextRenderer.MeasureText(sensor.Max, BraidValueFont, Size.Empty, flags).Width);
            return left + column.Width - number - 15 * k;
        }
        return row.Right;
    }

    // A name that is too long for its column goes on up to the first number. If that is not enough it loses letters before its last
    // word, because the end often tells two parts of the same kind apart.
    private static string FitName(string text, Font font, float room)
    {
        bool Fits(string s) => TextRenderer.MeasureText(s, font, Size.Empty, TextFormatFlags.NoPadding).Width <= room;
        if (Fits(text))
            return text;
        int word = text.Length - text.LastIndexOf(' ') - 1, end = word < text.Length && word <= 4 ? word : 0;
        for (int length = text.Length - end - 1; length > 0; length--)
        {
            string shorter = text.Substring(0, length).TrimEnd() + "\u2026" + text.Substring(text.Length - end);
            if (Fits(shorter))
                return shorter;
        }
        return "\u2026";
    }

    private void DrawBraidName(Graphics g, BraidRow row, TreeNodeAdv node)
    {
        if (!(node.Tag is Node named) || !named.IsVisible || !NeedsMoreRoom(node, named) || (treeView.CurrentEditorOwner == nodeTextBoxText && node == treeView.CurrentNode))
            return;
        Font font = BraidNameFont(named);
        Color color = named is HardwareNode or TypeNode ? named is TypeNode ? BraidColors.Text : BraidColorOf(node) : treeView.ForeColor;
        if (named is SensorNode sensor)
        {
            if (IsDead(sensor.Sensor))
                color = BraidColors.Dim;
            else if (CurveNameColor(sensor.Sensor) is { } name)
                color = name;
        }
        // the same place as the tree itself would give it
        float left = BraidNameLeft(row, node), k = row.K;
        string text = FitName(named.Text, font, BraidNameEnd(row, node) - left - 3 * k);
        Size size = TextRenderer.MeasureText(text, font);
        int height = (int)(row.Bottom - row.Top);
        TextRenderer.DrawText(g, text, font, new Rectangle((int)left, (int)row.Top + (height - size.Height) / 2, size.Width, size.Height), color, RowTextFlags);
    }

    private string CountText(HardwareNode device) => CountSensors(device).ToString(CultureInfo.InvariantCulture) + " CH";

    // In a wide tree a fine thread leads from every name to the meter or to the value of the same row.
    private void DrawBraidLeader(Graphics g, BraidRow row, TreeNodeAdv node, SensorNode sensor, bool touched)
    {
        float k = row.K;
        const TextFormatFlags flags = TextFormatFlags.NoPadding;
        TreeColumn names = treeView.Columns[0], values = treeView.Columns[1];
        if (!values.IsVisible || names.Width < 340 * k)
            return;
        float mark = nodeCheckBox.IsVisible(node) ? treeView.GetScaledSize(NodeCheckBox.ImageSize, false) + nodeCheckBox.LeftMargin : 0;
        float from = row.Content(node.Level) + mark + nodeTextBoxText.LeftMargin + 3 * k + TextRenderer.MeasureText(sensor.Text, BraidTreeFont, Size.Empty, flags).Width + 14 * k;
        // the meter begins 6 px, the number ends 6 px within its column
        float to = names.Width - 8 * k;
        if (!SciFiBarControl.Active || !SciFiBarControl.IsPercent(sensor.Sensor.SensorType))
            to = names.Width + values.Width - TextRenderer.MeasureText(BraidValue(sensor), BraidValueFont, Size.Empty, flags).Width - 20 * k;
        if (to - from < 24 * k)
            return;
        using var pen = new Pen(touched ? BraidColors.Thread : BraidColors.Mix(BraidColors.Background, BraidColors.Thread, 0.45), Math.Max(1, (float)Math.Floor(k)));
        g.DrawLine(pen, from, row.Middle, to, row.Middle);
    }

    // A device: its name continues as two threads up to the number of its sensors.
    private void DrawBraidDevice(Graphics g, BraidRow row, TreeNodeAdv node, HardwareNode device, Color color)
    {
        float k = row.K;
        float left = row.Content(node.Level) - 5 * k, right = row.Right;
        if (right - left < 40 * k)
            return;

        int channels = CountSensors(device);
        string count = channels > 0 ? CountText(device) : "";
        Size size = TextRenderer.MeasureText(count, BraidSmallFont, Size.Empty, TextFormatFlags.NoPadding);
        float countLeft = right - 7 * k - size.Width;
        if (channels > 0)
        {
            TextRenderer.DrawText(g, count, BraidSmallFont, Rectangle.Round(new RectangleF(countLeft - 2, row.Top, size.Width + 4, row.Bottom - row.Top)), color,
                                  TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | RowTextFlags);
        }

        // the threads begin behind the name
        float place = BraidNameLeft(row, node) + 3 * k;
        string shown = FitName(device.Text, BraidDeviceFont, BraidNameEnd(row, node) - place);
        float from = place + TextRenderer.MeasureText(shown, BraidDeviceFont, Size.Empty, TextFormatFlags.NoPadding).Width + 12 * k, to = (channels > 0 ? countLeft : right) - 16 * k;
        if (to - from >= 20 * k)
            BraidGdi.Twist(g, new PointF(from, row.Middle), new PointF(to, row.Middle), 1.6f * k, 46 * k, new[] { color, BraidColors.Background }, k, 0.55f, 2);
    }

    private static void DrawBraidSelection(Graphics g, BraidRow row, TreeNodeAdv node, bool active) =>
        DrawBraidPill(g, row, node, active ? 168 : 104, active ? 78 : 46);

    // the soft light behind a row, from its name to the end of the tree
    private static void DrawBraidPill(Graphics g, BraidRow row, TreeNodeAdv node, int left0, int right0)
    {
        float k = row.K;
        float left = row.Content(node.Level) - 7 * k, right = row.Right;
        if (right - left < 20 * k)
            return;
        using GraphicsPath path = BraidGdi.Pill(new RectangleF(left, row.Top + 1.5f * k, right - left, row.Bottom - row.Top - 3 * k));
        using var fill = new LinearGradientBrush(new PointF(left - 1, 0), new PointF(right + 1, 0), Color.FromArgb(left0, BraidColors.Thread), Color.FromArgb(right0, BraidColors.Thread));
        g.FillPath(fill, path);
    }

    // the number of sensors behind the name of a group
    private void DrawBraidCount(Graphics g, BraidRow row, TreeNodeAdv node, TypeNode group, Color color)
    {
        int count = group.Nodes.Count(n => n.IsVisible);
        float name = row.Content(node.Level) + 6 * row.K + TextRenderer.MeasureText(group.Text, BraidGroupFont, Size.Empty, TextFormatFlags.NoPadding).Width;
        // the small digits stand on the line of the name
        var place = new RectangleF(name + 10 * row.K, row.Top + 2 * row.K, 60 * row.K, row.Bottom - row.Top);
        if (place.Left > row.Right - 30 * row.K)
            return;
        TextRenderer.DrawText(g, count.ToString(CultureInfo.InvariantCulture), BraidSmallFont, Rectangle.Round(place), BraidColors.Mix(BraidColors.Background, color, 0.85),
                              TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | RowTextFlags);
    }

    // ---------- title of the plot ----------

    private static int CountLive(IHardware[] hardware)
    {
        int live = 0;
        foreach (IHardware h in hardware)
            live += h.Sensors.Count(s => !IsDead(s)) + CountLive(h.SubHardware);
        return live;
    }

    private void UpdateBraidTitles(DashboardModel model)
    {
        BraidTheme.SensorCount = model.SensorCount;
        BraidTheme.LiveCount = CountLive(_computer.Hardware.ToArray());
        string title = PlotTitle(), axes = _plotPanel.IsEmpty ? "" : _plotPanel.StackedAxes ? "STACKED AXES" : "OVERLAID AXES";
        if (title == _braidPlotTitle && axes == _braidAxesTitle)
            return;
        _braidPlotTitle = title;
        _braidAxesTitle = axes;
        splitContainer.Panel2.Invalidate(new Rectangle(0, 0, splitContainer.Panel2.Width, splitContainer.Panel2.Padding.Top));
    }

    /// <summary>What part of time the plot shows, "LAST 60 S" while it reaches up to now, or nothing while it is empty.</summary>
    private string PlotTitle()
    {
        double seconds = _plotPanel.VisibleTimeSpanSeconds;
        if (_plotPanel.IsEmpty || double.IsNaN(seconds) || seconds < 1)
            return "";
        string span = seconds < 100 ? Math.Round(seconds).ToString(CultureInfo.CurrentCulture) + " S"
                    : seconds < 5700 ? (seconds / 60).ToString("0.#", CultureInfo.CurrentCulture) + " MIN"
                    : (seconds / 3600).ToString("0.#", CultureInfo.CurrentCulture) + " H";
        return (_plotPanel.ShowsNewestValues ? "LAST " : "") + span;
    }

    private void BraidPlotPanel_Paint(object sender, PaintEventArgs e)
    {
        if (_design != UiDesign.Braid || !(sender is Panel panel) || panel.Controls.Count == 0)
            return;

        float k = DeviceDpi / 96f;
        var line = new Rectangle((int)(16 * k), (int)(6 * k), panel.ClientSize.Width - (int)(34 * k), (int)(20 * k));
        int used = BraidTheme.DrawTitle(e.Graphics, line, "PLOT", _braidPlotTitle);
        int right = TextRenderer.MeasureText(_braidAxesTitle, BraidSmallFont, Size.Empty, TextFormatFlags.NoPadding).Width;
        if (used + right + 24 * k < line.Width)
            TextRenderer.DrawText(e.Graphics, _braidAxesTitle, BraidSmallFont, line, BraidColors.Dim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}
