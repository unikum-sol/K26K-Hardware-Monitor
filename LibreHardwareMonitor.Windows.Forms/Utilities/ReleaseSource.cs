// K26K Hardware Monitor - the latest release on GitHub and its package (menu Help, Update).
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
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LibreHardwareMonitor.Windows.Forms.Utilities;

/// <summary>A release on GitHub with the package for this variant of the program.</summary>
public sealed class ReleaseInfo
{
    public Version Version { get; set; }

    public DateTime Published { get; set; }

    public string PageUrl { get; set; }

    /// <summary>Null when the release has no package for this variant.</summary>
    public string PackageUrl { get; set; }

    public int PackageSize { get; set; }

    /// <summary>The SHA-256 checksum GitHub shows for the package, null when there is none.</summary>
    public string Sha256 { get; set; }
}

/// <summary>
/// Asks GitHub for the latest release and downloads its package. The requests carry nothing but the name and the version
/// of the program.
/// </summary>
public static class ReleaseSource
{
    private const string Repository = "unikum-sol/K26K-Hardware-Monitor";
    private const string LatestRelease = "https://api.github.com/repos/" + Repository + "/releases/latest";
    private const string Pages = "https://github.com/" + Repository + "/releases/tag/";
    private const string Downloads = "https://github.com/" + Repository + "/releases/download/";

    // a download that gets no data for this long has ended
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(60);

    public static Version InstalledVersion { get; } = ParseVersion(Application.ProductVersion);

    /// <summary>The packages are named after the framework and the processor, e.g. "...-net10.0-windows-x64.zip".</summary>
    public static string Variant { get; } =
        typeof(ReleaseSource).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(x => x.Key == "Variant").Value +
        "-" + RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();

    /// <summary>"v1.9" and "1.9.0+3f2a1b" are both version 1.9.0.</summary>
    public static Version ParseVersion(string text)
    {
        Version version = Version.Parse(text.TrimStart('v', 'V').Split('+', '-')[0]);
        return new Version(version.Major, version.Minor, Math.Max(version.Build, 0));
    }

    public static string Sha256(byte[] data)
    {
        using SHA256 sha256 = SHA256.Create();
        return BitConverter.ToString(sha256.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
    }

    public static async Task<ReleaseInfo> FindLatestAsync()
    {
        using HttpClient client = CreateClient();
        using HttpResponseMessage response = await client.GetAsync(LatestRelease).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return Read(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Variant);
    }

    /// <summary>The answer of GitHub: drafts and prereleases are never the latest release.</summary>
    public static ReleaseInfo Read(string json, string variant)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        string tag = root.GetProperty("tag_name").GetString();
        var release = new ReleaseInfo
        {
            Version = ParseVersion(tag),
            Published = root.GetProperty("published_at").GetDateTime(),
            PageUrl = Pages + Uri.EscapeDataString(tag)
        };

        foreach (JsonElement asset in root.GetProperty("assets").EnumerateArray())
        {
            string url = asset.GetProperty("browser_download_url").GetString();
            if (!asset.GetProperty("name").GetString().EndsWith("-" + variant + ".zip", StringComparison.OrdinalIgnoreCase) ||
                !url.StartsWith(Downloads, StringComparison.Ordinal))
                continue;

            release.PackageUrl = url;
            release.PackageSize = asset.GetProperty("size").GetInt32();
            const string algorithm = "sha256:";
            string digest = asset.TryGetProperty("digest", out JsonElement value) ? value.GetString() : null;
            if (digest != null && digest.StartsWith(algorithm, StringComparison.OrdinalIgnoreCase))
                release.Sha256 = digest.Substring(algorithm.Length).ToLowerInvariant();
            break;
        }

        return release;
    }

    /// <summary>
    /// The package in memory, so nothing can change it after the comparison: it is only returned when its SHA-256
    /// checksum is the one GitHub shows.
    /// </summary>
    public static async Task<byte[]> DownloadAsync(ReleaseInfo release, IProgress<int> percent, CancellationToken cancel)
    {
        if (string.IsNullOrEmpty(release.Sha256))
            throw new InvalidDataException("GitHub shows no checksum for the package, so it is not installed.");

        using HttpClient client = CreateClient();
        using HttpResponseMessage response = await client.GetAsync(release.PackageUrl, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);

        var package = new byte[release.PackageSize];
        int length = 0;
        while (length < package.Length)
        {
            Task<int> read = stream.ReadAsync(package, length, Math.Min(1 << 16, package.Length - length), cancel);
            if (await Task.WhenAny(read, Task.Delay(LongestPause, cancel)).ConfigureAwait(false) != read)
            {
                cancel.ThrowIfCancellationRequested();
                throw new TimeoutException("The download got no more data.");
            }

            int count = await read.ConfigureAwait(false);
            if (count == 0)
                throw new InvalidDataException("The download ended too early.");

            length += count;
            percent.Report((int)(100L * length / package.Length));
        }

        if (Sha256(package) != release.Sha256)
            throw new InvalidDataException("The SHA-256 checksum of the download is not the one on GitHub, so it is not installed.");

        return package;
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("K26KHardwareMonitor/" + InstalledVersion);
        return client;
    }
}
