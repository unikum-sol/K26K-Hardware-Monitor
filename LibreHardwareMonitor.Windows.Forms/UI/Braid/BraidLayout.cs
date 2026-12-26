// K26K Hardware Monitor - where everything stands in the Braid dashboard.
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
using SkiaSharp;

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// Where everything stands in the Braid dashboard, in design units. The design is made for 1920x1080, a larger window shows all of
/// it larger. A wider window gives its room to strands, plait and curves, a higher one to the stage and the row below it.
/// </summary>
internal sealed class BraidLayout
{
    // below this scale small texts would need more room than there is: the strands get shorter instead
    private const double LeastScale = 2 / 3.0;

    /// <summary>Left edge of all texts; begin of the strands.</summary>
    public const float Left = 40, Root = 340;
    /// <summary>From the middle of the ring to the places where the strands meet and where the plait leaves it.</summary>
    public const float RingEdge = 198;
    /// <summary>Distance between the three ends of the plait.</summary>
    public const float Fork = 106;

    public BraidLayout(int width, int height)
    {
        PixelWidth = width;
        PixelHeight = height;
        double scale = Math.Min(width / 1920.0, height / 1080.0);
        if (scale < LeastScale)
            scale = Math.Max(scale, Math.Min(LeastScale, Math.Min(width / 1560.0, height / 980.0)));
        Scale = scale;
        Width = (float)(width / scale);
        Height = (float)(height / scale);

        float wider = Width - 1920, higher = Height - 1080, stage = higher * 0.6f;
        Right = Width - Left;
        RingX = 960 + wider / 2;
        RingY = 552 + stage / 2;
        Meet = RingX - RingEdge;
        Leave = RingX + RingEdge;
        Column = Width - 320;
        ForkEnd = Column - 24;
        LaneStep = Math.Min(118, 85 + stage * (stage < 0 ? 0.16f : 0.1f));
        Floor = 840 + stage;
        Tray = 878 + stage;
        Base = Height - 26;

        // the names behind the left curve need more room when small letters are drawn larger
        float names = Math.Max(60, 13 + 1.8f * Letter(12) + 25);
        float top = Tray + 27, bottom = Base - 45, first = 472, room = Column - 152 - first - names;
        ActivityLeft = first;
        Activity = new SKRect(first + 34, top, first + room / 2, bottom);
        PowerLeft = Activity.Right + names;
        Power = new SKRect(PowerLeft + 34, top, PowerLeft + room / 2, bottom);
    }

    public readonly int PixelWidth, PixelHeight;
    /// <summary>Pixels per design unit.</summary>
    public readonly double Scale;
    /// <summary>Size of the window in design units.</summary>
    public readonly float Width, Height;

    /// <summary>Right edge of all texts, middle of the ring, end of the strands, begin and end of the plait, column of the energy.</summary>
    public readonly float Right, RingX, RingY, Meet, Leave, ForkEnd, Column;
    /// <summary>Distance of the strands, line under the stage, headings of the lower row, last line.</summary>
    public readonly float LaneStep, Floor, Tray, Base;
    /// <summary>The two curves and the left edges of their headings.</summary>
    public readonly SKRect Activity, Power;
    public readonly float ActivityLeft, PowerLeft;

    /// <summary>Height of a strand at its begin.</summary>
    public float Lane(double i) => (float)(RingY + (i - 2.5) * LaneStep);

    /// <summary>A text size that is never smaller than 12 pixels on the screen.</summary>
    public float Letter(float size) => Math.Max(size, (float)(12 / Scale));

    /// <summary>A part of the window in pixels, a little larger than asked for, so soft edges belong to it.</summary>
    public SKRectI Pixels(SKRect r) => new(
        Math.Max(0, (int)Math.Floor(r.Left * Scale) - 1), Math.Max(0, (int)Math.Floor(r.Top * Scale) - 1),
        Math.Min(PixelWidth, (int)Math.Ceiling(r.Right * Scale) + 1), Math.Min(PixelHeight, (int)Math.Ceiling(r.Bottom * Scale) + 1));
}
