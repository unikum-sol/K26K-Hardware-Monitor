// K26K Hardware Monitor - looks for new releases in the chosen interval and installs them (menu Help, Update).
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
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;
using LibreHardwareMonitor.Windows.Forms.Utilities;

namespace LibreHardwareMonitor.Windows.Forms.UI;

public sealed partial class MainForm
{
    private const string SearchIntervalKey = "update.searchIntervalHours";
    private const string LastSearchKey = "update.lastSearch";

    private ToolStripMenuItem _updateItem;
    private UpdateForm _updateForm;
    private DateTime _nextSearchCheck = DateTime.UtcNow.AddMinutes(1); // after the start: the network may not be there yet
    private bool _updateCleanedUp;
    private Version _announced;
    private DateTime _announcedAt;

    /// <summary>Hours between two searches, 0: only when the update window is opened.</summary>
    internal int SearchIntervalHours
    {
        get => _settings.GetValue(SearchIntervalKey, 24);
        set
        {
            _settings.SetValue(SearchIntervalKey, value);
            _nextSearchCheck = DateTime.UtcNow;
        }
    }

    /// <summary>The last time GitHub answered (UTC).</summary>
    internal DateTime? LastSearch =>
        DateTime.TryParse(_settings.GetValue(LastSearchKey, ""), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime time) ? time : null;

    private void InitializeUpdate()
    {
        _updateItem = new ToolStripMenuItem("Update");
        _updateItem.Click += delegate { ShowUpdateWindow(null); };
        helpMenuItem.DropDownItems.Insert(0, _updateItem);

        // started by an update: the window shows how it went, as soon as the first values are there
        string[] args = Environment.GetCommandLineArgs();
        int undone = Array.IndexOf(args, UpdateInstaller.UpdateUndone);
        string result = Array.IndexOf(args, UpdateInstaller.UpdatedFrom) >= 0
            ? "Version " + ReleaseSource.InstalledVersion + " is installed, all files match the package."
            : undone >= 0 && undone + 1 < args.Length
                ? "The new version was not installed, version " + ReleaseSource.InstalledVersion + " runs again. " + args[undone + 1]
                : null;

        backgroundUpdater.RunWorkerCompleted += delegate
        {
            if (result != null)
            {
                string message = result;
                result = null;
                BeginInvoke(new Action(() => ShowUpdateWindow(message)));
            }

            SearchForUpdate();
        };
    }

    // after a sensor update, on the UI thread
    private async void SearchForUpdate()
    {
        DateTime now = DateTime.UtcNow;
        if (now < _nextSearchCheck || _historySavedOnExit)
            return;
        _nextSearchCheck = now.AddMinutes(1);

        if (!_updateCleanedUp && _updateForm == null) // the window may be unpacking right now
            _updateCleanedUp = UpdateInstaller.CleanUp();

        int hours = SearchIntervalHours;
        if (hours <= 0 || (LastSearch is DateTime last && (now - last).Duration() < TimeSpan.FromHours(hours)))
            return;
        _nextSearchCheck = now.AddHours(1); // when GitHub does not answer

        try
        {
            ReleaseInfo release = await SearchAsync();
            if (release.Version <= ReleaseSource.InstalledVersion || _updateForm != null)
                return;

            // also with a search every hour the same version is announced once a day at most
            if (release.Version != _announced || now - _announcedAt > TimeSpan.FromHours(23))
            {
                _announced = release.Version;
                _announcedAt = now;
                if (!_systemTray.ShowNotice("Version " + release.Version + " is available. Click here to update.", () => ShowUpdateWindow(null)))
                    ShowUpdateWindow(null);
            }
        }
        catch (Exception)
        {
            // no answer, e.g. without a network
        }
    }

    /// <summary>Asks GitHub for the latest release, the menu then shows a new version.</summary>
    internal async Task<ReleaseInfo> SearchAsync()
    {
        ReleaseInfo release = await Task.Run(ReleaseSource.FindLatestAsync);
        _settings.SetValue(LastSearchKey, DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
        _updateItem.Text = release.Version > ReleaseSource.InstalledVersion ? "Update (" + release.Version + " available)" : "Update";
        return release;
    }

    /// <summary>Saves everything and closes the program, then the prepared version takes its place (Program.cs).</summary>
    internal void CloseForUpdate(UpdateInstaller update)
    {
        UpdateInstaller.AtExit = update;
        CloseApplication();
    }

    /// <param name="message">Shown instead of the search result, null: the result.</param>
    private void ShowUpdateWindow(string message)
    {
        if (_updateForm != null)
        {
            _updateForm.Activate();
            return;
        }

        // also while the program stays in the tray
        bool open = Visible && WindowState != FormWindowState.Minimized;
        using (_updateForm = new UpdateForm(this, message))
        {
            _updateForm.StartPosition = open ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
            _updateForm.ShowInTaskbar = !open;
            _updateForm.ShowDialog(open ? this : null);
        }
        _updateForm = null;
    }
}
