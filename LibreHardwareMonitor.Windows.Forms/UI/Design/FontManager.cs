// K26K Hardware Monitor - embedded fonts for the Sci-Fi and Fancy designs.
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
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace LibreHardwareMonitor.Windows.Forms.UI.Design;

/// <summary>
/// Loads JetBrains Mono (SIL Open Font License, see Resources/Fonts/OFL.txt), Antonio (the lettering of the
/// Bridge design, SIL Open Font License, see Resources/Fonts/Antonio-OFL.txt) and Sora (the headings of the
/// Braid design, SIL Open Font License, see Resources/Fonts/Sora-OFL.txt) from the embedded resources.
/// GDI+ uses a PrivateFontCollection, GDI (TextRenderer, used by the tree) needs AddFontMemResourceEx,
/// and Skia gets typefaces from the same bytes.
/// </summary>
public static class FontManager
{
    public const string FamilyName = "JetBrains Mono";
    public const string BridgeFamilyName = "Antonio";
    public const string BraidFamilyName = "Sora";

    /// <summary>Skia weights of the Bridge lettering, for <see cref="Typeface"/>.</summary>
    public const string BridgeRegular = "Antonio-Regular", BridgeSemiBold = "Antonio-SemiBold", BridgeBold = "Antonio-Bold";

    /// <summary>Skia weights of the Braid headings, for <see cref="Typeface"/>.</summary>
    public const string BraidRegular = "Sora-Regular", BraidSemiBold = "Sora-SemiBold";

    private const string ResourcePrefix = "LibreHardwareMonitor.Windows.Forms.Resources.Fonts.";

    private static readonly object Sync = new();
    private static readonly Dictionary<string, byte[]> Bytes = new();
    private static readonly Dictionary<string, SKTypeface> Typefaces = new();
    // One collection per file: GDI+ keeps the families of memory fonts apart only if every collection holds a single
    // one. The families are read once and kept for the whole run.
    private static readonly List<PrivateFontCollection> Collections = new();
    private static readonly Dictionary<(string Name, bool Bold), FontFamily> Families = new();
    private static bool _loaded;

    /// <summary>Regular, Medium or Bold (JetBrains Mono), or one of the Bridge (Antonio) or Braid (Sora) weights.</summary>
    public static SKTypeface Typeface(string weight = "Regular")
    {
        EnsureLoaded();
        lock (Sync)
        {
            if (Typefaces.TryGetValue(weight, out SKTypeface typeface))
                return typeface;

            bool bridge = weight.StartsWith(BridgeFamilyName, StringComparison.Ordinal);
            bool braid = weight.StartsWith(BraidFamilyName, StringComparison.Ordinal);
            typeface = Bytes.TryGetValue(weight, out byte[] data)
                ? SKTypeface.FromStream(new MemoryStream(data))
                : bridge
                    ? SKTypeface.FromFamilyName("Bahnschrift", weight == BridgeRegular ? SKFontStyleWeight.Normal : SKFontStyleWeight.Bold, SKFontStyleWidth.Condensed, SKFontStyleSlant.Upright)
                    : braid
                        ? SKTypeface.FromFamilyName("Segoe UI", weight == BraidRegular ? SKFontStyleWeight.Normal : SKFontStyleWeight.SemiBold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
                        : SKTypeface.FromFamilyName("Consolas");

            Typefaces[weight] = typeface;
            return typeface;
        }
    }

    /// <summary>A GDI+ font of the embedded family; falls back to Consolas if the font could not be loaded.</summary>
    public static Font CreateFont(float sizeInPoints, FontStyle style = FontStyle.Regular)
    {
        return CreateFont(FamilyName, "Consolas", sizeInPoints, style);
    }

    /// <summary>A GDI+ font of the Bridge lettering (Antonio); falls back to Bahnschrift.</summary>
    public static Font CreateBridgeFont(float sizeInPoints, FontStyle style = FontStyle.Regular)
    {
        return CreateFont(BridgeFamilyName, "Bahnschrift", sizeInPoints, style);
    }

    /// <summary>A GDI+ font of the Braid headings (Sora, the weight is part of the family name); falls back to Segoe UI.</summary>
    public static Font CreateBraidFont(float sizeInPoints, bool semiBold = false)
    {
        return CreateFont(semiBold ? BraidFamilyName + " SemiBold" : BraidFamilyName, "Segoe UI", sizeInPoints, FontStyle.Regular);
    }

    private static Font CreateFont(string name, string fallback, float sizeInPoints, FontStyle style)
    {
        EnsureLoaded();
        // a family without a bold file of its own gets its bold style from the regular one
        if (!Families.TryGetValue((name, (style & FontStyle.Bold) != 0), out FontFamily family) && !Families.TryGetValue((name, false), out family))
            family = new FontFamily(fallback);
        return new Font(family, sizeInPoints, style, GraphicsUnit.Point);
    }

    private static void EnsureLoaded()
    {
        lock (Sync)
        {
            if (_loaded)
                return;

            _loaded = true;
            Assembly assembly = typeof(FontManager).Assembly;

            foreach (string weight in new[] { "Regular", "Medium", "Bold", BridgeRegular, BridgeSemiBold, BridgeBold, BraidRegular, BraidSemiBold })
            {
                // the weights of JetBrains Mono go by their plain name, all others carry the family in front
                string file = weight.IndexOf('-') >= 0 ? weight : "JetBrainsMono-" + weight;
                using Stream stream = assembly.GetManifestResourceStream(ResourcePrefix + file + ".ttf");
                if (stream == null)
                    continue;

                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                byte[] data = ms.ToArray();
                Bytes[weight] = data;

                // The memory must stay valid for the lifetime of the process.
                IntPtr memory = Marshal.AllocCoTaskMem(data.Length);
                Marshal.Copy(data, 0, memory, data.Length);

                try
                {
                    var collection = new PrivateFontCollection();
                    collection.AddMemoryFont(memory, data.Length);
                    Collections.Add(collection);
                    FontFamily family = collection.Families[0];
                    Families[(family.Name, weight is "Bold" or BridgeBold)] = family;
                    uint count = 0;
                    AddFontMemResourceEx(memory, (uint)data.Length, IntPtr.Zero, ref count);
                }
                catch
                {
                    // Font loading is optional; the designs fall back to Consolas.
                }
            }
        }
    }

    [DllImport("gdi32.dll")]
    private static extern IntPtr AddFontMemResourceEx(IntPtr pbFont, uint cbFont, IntPtr pdv, [In] ref uint pcFonts);
}
