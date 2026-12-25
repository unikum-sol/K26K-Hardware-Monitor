// K26K Hardware Monitor - puts a new version in the place of the installed one (menu Help, Update).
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
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LibreHardwareMonitor.Windows.Forms.Utilities;

/// <summary>
/// While the program still runs, <see cref="Prepare"/> unpacks the new files into a folder next to it. When everything is
/// saved and closed, <see cref="Install"/> lets old and new files change places by renaming them (Windows allows that for
/// files in use) and starts the new version. Whatever happens on the way, a complete version runs at the end.
/// Files that are not in the package stay as they are.
/// </summary>
public sealed class UpdateInstaller
{
    /// <summary>Start arguments of the version that runs after an update, followed by the last version or by the reason.</summary>
    public const string UpdatedFrom = "--updated-from";
    public const string UpdateUndone = "--update-undone";

    // the last version watches the start of the new one for this long
    private const int WatchMilliseconds = 30000;

    private static readonly string Executable = Application.ExecutablePath;
    private static readonly string ProgramFolder = Path.GetDirectoryName(Executable);
    private static readonly string WorkFolder = Path.ChangeExtension(Executable, ".update");
    private static readonly string NewFolder = Path.Combine(WorkFolder, "new");
    private static readonly string PreviousFolder = Path.Combine(WorkFolder, "previous");

    private readonly List<(string Name, string Sha256)> _files = new();
    private readonly List<(string From, string To)> _moved = new();

    private UpdateInstaller()
    { }

    /// <summary>The update that is installed when the program ends, null: none.</summary>
    public static UpdateInstaller AtExit { get; set; }

    public int FileCount => _files.Count;

    /// <summary>Unpacks the package and compares every file with it. Nothing of the installed version changes here.</summary>
    public static UpdateInstaller Prepare(byte[] package, Version version)
    {
        if (!CleanUp())
            throw new IOException("The last update is still at work. Please try again in a minute.");

        var installer = new UpdateInstaller();
        try
        {
            installer.Unpack(package);
            installer.Compare(NewFolder);

            string executable = Path.Combine(NewFolder, Path.GetFileName(Executable));
            if (!File.Exists(executable) || ReleaseSource.ParseVersion(FileVersionInfo.GetVersionInfo(executable).ProductVersion) != version)
                throw new InvalidDataException("The package does not contain " + Path.GetFileName(Executable) + " " + version + ".");
        }
        catch
        {
            CleanUp();
            throw;
        }

        return installer;
    }

    /// <summary>At the very end of the program, when everything is saved and closed.</summary>
    public void Install()
    {
        if (WindowsShutsDown)
            return;

        string reason;
        try
        {
            Exchange();
            Compare(ProgramFolder);
            using Process started = Start(UpdatedFrom, ReleaseSource.InstalledVersion.ToString());
            if (!started.WaitForExit(WatchMilliseconds) || started.ExitCode == 0 || WindowsShutsDown)
                return;

            reason = "It did not start.";
        }
        catch (Exception e)
        {
            reason = e.Message;
        }

        Undo();
        Start(UpdateUndone, reason).Dispose();
    }

    /// <summary>Removes what is left of an update. False while the replaced version is still running.</summary>
    public static bool CleanUp()
    {
        try
        {
            string previous = Path.Combine(PreviousFolder, Path.GetFileName(Executable));
            if (File.Exists(previous))
                File.Delete(previous); // not possible as long as it runs, and then it may still need the other files
            if (Directory.Exists(WorkFolder))
            {
                foreach (string file in Directory.GetFiles(WorkFolder, "*", SearchOption.AllDirectories))
                    File.SetAttributes(file, FileAttributes.Normal); // a write-protected file cannot be deleted
                Directory.Delete(WorkFolder, true);
            }
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void Unpack(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package, false), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            // depending on the tool that packed them, the names have slashes or backslashes
            string name = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
            if (name.EndsWith(Path.DirectorySeparatorChar.ToString()) || IsUserFile(name))
                continue;

            string file = Path.GetFullPath(Path.Combine(NewFolder, name));
            if (!file.StartsWith(NewFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The package contains a file outside of the program folder.");

            using var content = new MemoryStream();
            using (Stream stream = entry.Open())
                stream.CopyTo(content);
            byte[] data = content.ToArray();

            Directory.CreateDirectory(Path.GetDirectoryName(file));
            using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(data, 0, data.Length);
                stream.Flush(true);
            }

            _files.Add((name, ReleaseSource.Sha256(data)));
        }
    }

    // settings and history belong to the user, no package ever replaces them
    private static bool IsUserFile(string name)
    {
        return name.Equals(Path.GetFileName(Path.ChangeExtension(Executable, ".config")), StringComparison.OrdinalIgnoreCase) ||
               name.Equals(Path.GetFileName(Path.ChangeExtension(Executable, ".history")), StringComparison.OrdinalIgnoreCase);
    }

    private void Compare(string folder)
    {
        foreach ((string name, string sha256) in _files)
        {
            if (ReleaseSource.Sha256(File.ReadAllBytes(Path.Combine(folder, name))) != sha256)
                throw new InvalidDataException(name + " does not match the package.");
        }
    }

    private void Exchange()
    {
        foreach ((string name, _) in _files)
        {
            string file = Path.Combine(ProgramFolder, name);
            if (File.Exists(file))
                Move(file, Path.Combine(PreviousFolder, name));
            Move(Path.Combine(NewFolder, name), file);
        }
    }

    private void Undo()
    {
        for (int i = _moved.Count - 1; i >= 0; i--)
        {
            try
            {
                Rename(_moved[i].To, _moved[i].From);
            }
            catch (Exception)
            {
                // go on, every file that is back counts
            }
        }
    }

    private void Move(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to));
        Rename(from, to);
        _moved.Add((from, to));
    }

    private static void Rename(string from, string to)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(from, to);
                return;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                if (attempt == 20)
                    throw new IOException(Path.GetFileName(to) + ": " + e.Message, e);
                Thread.Sleep(250); // e.g. a virus scanner reads the file right now
            }
        }
    }

    // the started version gets the same rights as this one, Windows does not ask again
    private static Process Start(string argument, string value)
    {
        return Process.Start(new ProcessStartInfo(Executable, argument + " \"" + value.Replace('"', '\'').TrimEnd('\\') + "\"")
        {
            UseShellExecute = false,
            WorkingDirectory = ProgramFolder
        });
    }

    private static bool WindowsShutsDown => GetSystemMetrics(SM_SHUTTINGDOWN) != 0;

    private const int SM_SHUTTINGDOWN = 0x2000;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
