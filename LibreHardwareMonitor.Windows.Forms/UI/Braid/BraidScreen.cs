// K26K Hardware Monitor - the still picture of the Braid dashboard: texts over light.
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
using System.Runtime.CompilerServices;
using SkiaSharp;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// What a part of the dashboard shows, as a list of texts and shapes. The list is made again whenever values move, but drawn only
/// if something in it is different from what already stands there.
/// </summary>
internal sealed class BraidSheet
{
    private struct Item : IEquatable<Item>
    {
        public string Text, Weight;
        public float X, Y, Size, Spacing;
        public SKColor Color;
        public SKTextAlign Align;
        public bool Rim, Cells;
        public long Key;
        public Action<SKCanvas> Shape;

        public bool Equals(Item o) => Text == o.Text && Weight == o.Weight && X == o.X && Y == o.Y && Size == o.Size && Spacing == o.Spacing && Color == o.Color
                                   && Align == o.Align && Rim == o.Rim && Cells == o.Cells && Key == o.Key;
    }

    private List<Item> _items = new(), _drawn = new();

    /// <summary>A new list; the old one is what stands on the screen.</summary>
    public void Begin() => _items.Clear();

    /// <summary>Forgets what stands on the screen.</summary>
    public void Forget() => _drawn.Clear();

    /// <summary>A text. Returns the place after it.</summary>
    /// <param name="rim">A soft dark rim for texts over light.</param>
    public float Text(string text, float x, float y, float size, SKColor color, string weight = BraidDraw.Value, SKTextAlign align = SKTextAlign.Left, float spacing = 0, bool rim = false)
    {
        if (string.IsNullOrEmpty(text))
            return x;
        _items.Add(new Item { Text = text, X = x, Y = y, Size = size, Color = color, Weight = weight, Align = align, Spacing = spacing, Rim = rim });
        return align == SKTextAlign.Left ? x + BraidDraw.Measure(text, size, weight, spacing) : x;
    }

    /// <summary>Digits that all take the same room, right aligned. Returns the left edge.</summary>
    public float Digits(string text, float right, float y, float size, SKColor color, string weight = BraidDraw.Head)
    {
        _items.Add(new Item { Text = text, X = right, Y = y, Size = size, Color = color, Weight = weight, Cells = true });
        return right - BraidDraw.DigitsWidth(text, size, weight);
    }

    /// <summary>A shape. It is drawn again when <paramref name="key"/> or the color changes.</summary>
    public void Shape(long key, SKColor color, Action<SKCanvas> draw) => _items.Add(new Item { Key = key, Color = color, Shape = draw });

    /// <summary>One number for everything a shape depends on.</summary>
    public static long Key(params double[] values)
    {
        long key = 17;
        foreach (double v in values)
            key = unchecked(key * 1099511628211L ^ BitConverter.DoubleToInt64Bits(v));
        return key;
    }

    /// <summary>True if the new list differs from what stands on the screen; it counts as drawn afterwards.</summary>
    public bool Accept()
    {
        bool same = _items.Count == _drawn.Count;
        for (int i = 0; same && i < _items.Count; i++)
            same = _items[i].Equals(_drawn[i]);
        (_items, _drawn) = (_drawn, _items);
        return !same;
    }

    public void Draw(SKCanvas c)
    {
        foreach (Item item in _drawn)
        {
            if (item.Shape != null)
                item.Shape(c);
            else if (item.Cells)
                BraidDraw.Digits(c, item.Text, item.X, item.Y, item.Size, item.Color, item.Weight);
            else
                BraidDraw.Label(c, item.Text, item.X, item.Y, item.Size, item.Color, item.Weight, item.Align, item.Spacing, item.Rim);
        }
    }
}

/// <summary>A part of the dashboard with texts. The areas of two parts never cover each other.</summary>
internal sealed class BraidPart
{
    public BraidPart(SKRectI area, int zone, double delay, Action<BraidSheet> build)
    {
        Area = area;
        Zone = zone;
        Delay = delay;
        Build = build;
    }

    /// <summary>Its place in pixels.</summary>
    public SKRectI Area { get; set; }
    /// <summary>When it appears at the start: see <see cref="BraidAct.Zone"/>.</summary>
    public int Zone { get; }
    /// <summary>How much later than the first ones it goes to new values, in seconds: the change runs through the picture.</summary>
    public double Delay { get; }
    public Action<BraidSheet> Build { get; }
    public BraidSheet Sheet { get; } = new();
    /// <summary>It shows the last reading, nothing is on its way.</summary>
    public bool Settled { get; set; }
    /// <summary>How much of it is seen, 256 = all.</summary>
    public int Share { get; set; } = 256;
}

/// <summary>
/// The still picture: the light at the bottom, the texts on their own layer above it, and both together. If only the light or only
/// a text changes, the other one has not to be drawn again.
/// </summary>
internal sealed unsafe class BraidScreen : IDisposable
{
    private readonly SKBitmap _light, _text, _still;
    private readonly SKCanvas _canvas;
    private readonly BraidPixels _lightPixels = new(), _textPixels = new();
    private readonly double _scale;
    private BraidPart[] _parts = Array.Empty<BraidPart>();

    public BraidScreen(BraidLayout layout)
    {
        _scale = layout.Scale;
        _light = New(layout, SKAlphaType.Opaque);
        _still = New(layout, SKAlphaType.Opaque);
        _text = New(layout, SKAlphaType.Premul);
        _text.Erase(SKColors.Transparent);
        _canvas = new SKCanvas(_text);
        _lightPixels.Attach(_light);
        _textPixels.Attach(_text);
        Still.Attach(_still);
    }

    private static SKBitmap New(BraidLayout layout, SKAlphaType alpha) => new(new SKImageInfo(layout.PixelWidth, layout.PixelHeight, SKColorType.Bgra8888, alpha));

    /// <summary>Takes the light.</summary>
    public SKBitmap Light => _light;

    /// <summary>Light and texts together.</summary>
    public BraidPixels Still { get; } = new();

    public void Use(BraidPart[] parts) => _parts = parts;

    /// <summary>Puts the texts over a row whose light has changed. Several rows may be done at the same time.</summary>
    public void Compose(int row)
    {
        uint* light = _lightPixels.First + (long)row * _lightPixels.Stride, still = Still.First + (long)row * Still.Stride;
        long bytes = Still.Width * 4L;
        Buffer.MemoryCopy(light, still, bytes, bytes);
        uint* text = _textPixels.First + (long)row * _textPixels.Stride;
        foreach (BraidPart part in _parts)
        {
            if (row >= part.Area.Top && row < part.Area.Bottom && part.Share > 0)
                Cover(still + part.Area.Left, text + part.Area.Left, part.Area.Width, (uint)part.Share);
        }
    }

    /// <summary>Draws the texts of a part.</summary>
    public void Draw(BraidPart part)
    {
        _canvas.Save();
        _canvas.ClipRect(part.Area);
        _canvas.Clear(SKColors.Transparent);
        _canvas.Scale((float)_scale);
        part.Sheet.Draw(_canvas);
        _canvas.Restore();
        _canvas.Flush();
        Compose(part);
    }

    /// <summary>Puts the texts of one part over the light.</summary>
    public void Compose(BraidPart part)
    {
        SKRectI area = part.Area;
        long bytes = area.Width * 4L;
        for (int row = area.Top; row < area.Bottom; row++)
        {
            uint* still = Still.First + (long)row * Still.Stride + area.Left;
            Buffer.MemoryCopy(_lightPixels.First + (long)row * _lightPixels.Stride + area.Left, still, bytes, bytes);
            if (part.Share > 0)
                Cover(still, _textPixels.First + (long)row * _textPixels.Stride + area.Left, area.Width, (uint)part.Share);
        }
    }

    [MethodImpl(BraidMath.Hot)]
    private static void Cover(uint* still, uint* text, int count, uint share)
    {
        const uint RedBlue = BraidPixels.RedBlue;
        for (int x = 0; x < count; x++)
        {
            uint over = text[x];
            if (over == 0)
                continue;
            if (share < 256)
                over = (over & RedBlue) * share >> 8 & RedBlue | (over >> 8 & RedBlue) * share & ~RedBlue;
            uint alpha = over >> 24, keep = 256 - alpha - (alpha >> 7), below = still[x];
            still[x] = 0xFF000000 | (over & 0xFFFFFF) + ((below & RedBlue) * keep >> 8 & RedBlue) + ((below & 0xFF00) * keep >> 8 & 0xFF00);
        }
    }

    public void Dispose()
    {
        _canvas.Dispose();
        _text.Dispose();
        _light.Dispose();
        _still.Dispose();
    }
}
