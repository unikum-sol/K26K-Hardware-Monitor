// K26K Hardware Monitor - the update window (menu Help, Update).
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
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using LibreHardwareMonitor.Windows.Forms.UI.Themes;
using LibreHardwareMonitor.Windows.Forms.Utilities;

namespace LibreHardwareMonitor.Windows.Forms.UI;

/// <summary>Shows the installed and the latest version, installs a new one on a click and sets the search interval.</summary>
internal sealed class UpdateForm : Form
{
    private static readonly (string Text, int Hours)[] Intervals =
    {
        ("Never", 0),
        ("Every hour", 1),
        ("Every 6 hours", 6),
        ("Every 12 hours", 12),
        ("Every day", 24),
        ("Every week", 7 * 24),
        ("Every 30 days", 30 * 24)
    };

    private readonly MainForm _main;
    private readonly Label _latest = NewLabel("");
    private readonly Label _lastSearch = NewLabel("");
    private readonly Label _status = NewLabel("");
    private readonly LinkLabel _news = new() { AutoSize = true, Text = "What's new", Margin = new Padding(12, 5, 3, 5), Visible = false };
    private readonly ProgressStrip _progress = new() { Dock = DockStyle.Fill, Height = 6, Margin = new Padding(3, 4, 3, 12) };
    private readonly Button _search = NewButton("Search now");
    private readonly Button _install = NewButton("Update now");
    private readonly Button _close = NewButton("Close");

    private ReleaseInfo _release;
    private CancellationTokenSource _download;
    private bool _unpacking;

    /// <param name="message">Shown instead of the search result when the window opens, null: the result.</param>
    public UpdateForm(MainForm main, string message)
    {
        _main = main;
        Text = "Update";
        Font = SystemFonts.MessageBoxFont;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Icon = EmbeddedResources.GetIcon("icon.ico");
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        _status.MinimumSize = new Size(400, 34); // two lines, so the window keeps its size
        _status.MaximumSize = new Size(400, 0);
        _status.Margin = new Padding(3, 8, 3, 0);

        var interval = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160, AccessibleName = "Search automatically" };
        if (Theme.Current.WindowTitlebarFallbackToImmersiveDarkMode)
            interval.FlatStyle = FlatStyle.Flat; // Windows draws its own one bright
        interval.Items.AddRange(Intervals.Select(x => (object)x.Text).ToArray());
        int chosen = Array.FindIndex(Intervals, x => x.Hours == main.SearchIntervalHours);
        if (chosen < 0) // a value from the settings file
            chosen = interval.Items.Add("Every " + main.SearchIntervalHours + " hours");
        interval.SelectedIndex = chosen;
        interval.SelectedIndexChanged += delegate
        {
            if (interval.SelectedIndex < Intervals.Length)
                main.SearchIntervalHours = Intervals[interval.SelectedIndex].Hours;
        };

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 14, 0, 0) };
        buttons.Controls.AddRange(new Control[] { _close, _install, _search });

        var latest = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
        latest.Controls.AddRange(new Control[] { _latest, _news });

        var table = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Padding = new Padding(12) };
        AddRow(table, NewLabel("Installed version"), NewLabel(ReleaseSource.InstalledVersion.ToString()));
        AddRow(table, NewLabel("Latest version"), latest);
        AddRow(table, _status);
        AddRow(table, _progress);
        AddRow(table, NewLabel("Search automatically"), interval);
        AddRow(table, NewLabel("Last search"), _lastSearch);
        AddRow(table, buttons);
        Controls.Add(table);

        _news.LinkClicked += delegate { OpenPage(); };
        _search.Click += delegate { Search(null); };
        _install.Click += delegate { Install(); };
        _close.Click += delegate { Close(); };
        CancelButton = _close;
        FormClosing += (_, e) =>
        {
            if (_unpacking && e.CloseReason == CloseReason.UserClosing)
                e.Cancel = true; // takes a second or two
            else
                _download?.Cancel();
        };
        Load += delegate { Search(message); };

        ShowLastSearch();
        Theme.Current.Apply(this);
    }

    // only what is possible right now; the focus goes to Close, in the interval the mouse wheel would change it
    private void ShowActions(bool search, bool install)
    {
        ActiveControl = _close;
        _search.Visible = search;
        _install.Visible = install;
    }

    private async void Search(string message)
    {
        ShowActions(false, false);
        _status.Text = message ?? "Searching for the latest release ...";
        bool install = false;
        try
        {
            _release = await _main.SearchAsync();
            if (IsDisposed)
                return;

            _latest.Text = _release.Version + ", " + _release.Published.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            _news.Visible = true;
            bool newer = _release.Version > ReleaseSource.InstalledVersion;
            install = newer && _release.PackageUrl != null;
            if (message == null)
            {
                _status.Text = !newer ? "The latest version is installed."
                             : _release.PackageUrl == null ? "Version " + _release.Version + " is available, but without a package for " + ReleaseSource.Variant + "."
                             : "Version " + _release.Version + " is available (" + (_release.PackageSize / 1048576d).ToString("0.0", CultureInfo.InvariantCulture) + " MB). " +
                               "The program closes for the update and starts again, settings and history stay.";
            }
        }
        catch (Exception e)
        {
            if (IsDisposed)
                return;
            _status.Text = message ?? "No usable answer from GitHub. " + e.GetBaseException().Message;
        }

        ShowActions(true, install);
        ShowLastSearch();
    }

    private async void Install()
    {
        ShowActions(false, false);
        _close.Text = "Cancel";
        _download = new CancellationTokenSource();
        CancellationToken cancel = _download.Token;
        try
        {
            string version = _release.Version.ToString();
            _status.Text = "Downloading version " + version + " ...";
            var percent = new Progress<int>(x => _progress.Percent = x);
            byte[] package = await Task.Run(() => ReleaseSource.DownloadAsync(_release, percent, cancel));
            cancel.ThrowIfCancellationRequested(); // canceled with the last piece of the download

            _unpacking = true;
            _close.Text = "Please wait";
            _status.Text = "The SHA-256 checksum is the one on GitHub. Unpacking and comparing the files ...";
            UpdateInstaller update = await Task.Run(() => UpdateInstaller.Prepare(package, _release.Version));

            _status.Text = "All " + update.FileCount + " files match the package. The program closes now and version " + version + " starts.";
            _status.Refresh();
            _main.CloseForUpdate(update);
        }
        catch (Exception e)
        {
            if (IsDisposed || cancel.IsCancellationRequested)
                return;
            _unpacking = false;
            _progress.Percent = 0;
            _status.Text = "Nothing was changed. " + e.GetBaseException().Message;
            _close.Text = "Close";
            ShowActions(true, true);
        }
    }

    private void OpenPage()
    {
        try
        {
            Process.Start(new ProcessStartInfo(_release.PageUrl) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // no browser
        }
    }

    private void ShowLastSearch()
    {
        _lastSearch.Text = _main.LastSearch?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "Never";
    }

    private static Label NewLabel(string text) => new() { AutoSize = true, Text = text, Margin = new Padding(3, 5, 3, 5), UseMnemonic = false };

    private static Button NewButton(string text) => new() { AutoSize = true, MinimumSize = new Size(92, 27), Text = text };

    private static void AddRow(TableLayoutPanel table, params Control[] controls)
    {
        int row = table.RowCount++;
        for (int i = 0; i < controls.Length; i++)
            table.Controls.Add(controls[i], i, row);
        if (controls.Length == 1)
            table.SetColumnSpan(controls[0], table.ColumnCount);
    }

    // a progress bar in the colors of the theme
    private sealed class ProgressStrip : Control
    {
        private int _percent;

        public ProgressStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AccessibleRole = AccessibleRole.ProgressBar;
        }

        public int Percent
        {
            get => _percent;
            set
            {
                _percent = value;
                AccessibleName = value + " %";
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using var track = new SolidBrush(Theme.Current.StrongLineColor);
            using var bar = new SolidBrush(Theme.Current.HyperlinkColor);
            e.Graphics.FillRectangle(track, ClientRectangle);
            e.Graphics.FillRectangle(bar, 0, 0, Width * _percent / 100, Height);
        }
    }
}
