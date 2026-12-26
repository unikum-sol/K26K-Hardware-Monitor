// K26K Hardware Monitor - lays the hairs of the Braid design into a band of light.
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
using System.Runtime.CompilerServices;
#if NET
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
#endif

namespace LibreHardwareMonitor.Windows.Forms.UI.Braid;

/// <summary>
/// Eight pairs of neighboring columns as the hairs need them. Widths with 8 bits after the point, light 256 = full. Heights have 19 bits
/// after the point (<see cref="BraidLay.Point"/>): "Fray" is how far the frayed end spreads, "Rest" the height of each column that is
/// the same for all hairs. "Band" is the begin of the first column in the band, in bytes, "More" how many rows a hair takes there besides
/// the first one, 256 = one row; "Grow" is how much wider the bundle is in the second column than in the first one.
/// </summary>
internal unsafe struct BraidPairs
{
    public const int Count = 8;

    public fixed int At[Count], Light[Count], HalfWidth[Count], Loose[Count], Fray[Count], Rest0[Count], Rest1[Count], Band[Count], More[Count], Grow[Count];
}

/// <summary>What all pairs of one hair have in common.</summary>
internal unsafe struct BraidLine
{
    /// <summary>The cells of the hair and where it begins in them, see <see cref="BraidHairs.Hair"/>.</summary>
    public int* Cells;
    public int Shift;
    /// <summary>Brightness, 256 = full; share of the frayed end, 256 = all; whether the hair leaves the bundle now and then.</summary>
    public int Bright, Fray;
    public bool Free;
    /// <summary>The middle of the bundle and the height that no hair may reach, both with 19 bits after the point.</summary>
    public int Middle, Room;
    /// <summary>From the first column of a pair to the second one in the band, in bytes; 0 = both columns share the first one.</summary>
    public int Second;
}

/// <summary>
/// Lays one hair into a band of light. This is the innermost loop of all bundles: some hundred thousand times per frame a hair gives
/// its light to the two rows it lies between (or three, if it is thicker). The band is kept column by column, so these rows lie side by
/// side. Processors with AVX2 do eight pairs at once, the plain loop gives exactly the same.
/// </summary>
internal static unsafe class BraidLay
{
    /// <summary>Bits after the point of a height.</summary>
    internal const int Point = 19;
    // the part of a height below a whole row, in 256 steps
    private const int Part = 0xFF << Point - 8;

    /// <summary>Lays a hair along the pairs from .. to - 1.</summary>
    /// <param name="band">The sums of light, 32 bits for every place.</param>
    public static void Along(byte* band, BraidPairs* pairs, int from, int to, in BraidLine line)
    {
        if (from >= to)
            return;
#if NET
        if (Avx2.IsSupported)
        {
            Eightfold(band, pairs, from, to, line);
            return;
        }
#endif
        Plain(band, pairs, from, to, line);
    }

    [MethodImpl(BraidMath.Hot)]
    private static void Plain(byte* band, BraidPairs* pairs, int from, int to, in BraidLine line)
    {
        const int Next = BraidPairs.Count;
        int* cells = line.Cells, pair = (int*)(pairs + from / Next) + from % Next;
        int shift = line.Shift, bright = line.Bright, middle = line.Middle, fray = line.Fray, loose = line.Free ? -1 : 0, second = line.Second;
        uint room = (uint)line.Room;
        for (int i = from; i < to; pair++)
        {
            // the fields of a pair lie eight numbers apart
            int cell = cells[(pair[0] + shift) & BraidHairs.Mask], light = (pair[Next] * (cell & 255) >> 8) * bright >> 8;
            if (light != 0)
            {
                int offset = middle + pair[2 * Next] * (cell >> 20) + (pair[3 * Next] * (cell << 12 >> 20) & loose) + pair[4 * Next] * fray;
                int turn = second == 0 ? 0 : pair[9 * Next] * (cell >> 20) >> 1, height = offset - turn + pair[5 * Next];
                byte* column = band + pair[7 * Next];
                int more = pair[8 * Next];
                if ((uint)height < room)
                {
                    Put(column, height, light, more);
                    height = offset + turn + pair[6 * Next];
                    if (second != 0 && (uint)height < room)
                        Put(column + second, height, light, more);
                }
            }
            if (++i % Next == 0)
                pair += sizeof(BraidPairs) / sizeof(int) - Next;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Put(byte* column, int height, int light, int more)
    {
        column += (height >> Point) * sizeof(uint);
        if (more == 0)
        {
            long below = (uint)(light * (height & Part)) >> Point;
            *(long*)column += light - below + (below << 32);
            return;
        }
        // what is more than a whole row goes to the third one; without a jump, because nobody can foresee it
        int part = (height & Part) >> Point - 8, over = part + more - 256, whole = over >> 31;
        long above = light - (light * part >> 8), at = light * (256 + (over & whole)) >> 8;
        *(long*)column += above + (at << 32);
        *(ushort*)(column + 2 * sizeof(uint)) += (ushort)(light * (over & ~whole) >> 8);
    }

#if NET
    [MethodImpl(BraidMath.Hot)]
    private static void Eightfold(byte* band, BraidPairs* pairs, int from, int to, in BraidLine line)
    {
        const int Count = BraidPairs.Count;
        int* places = stackalloc int[Count];
        long* sums = stackalloc long[Count];
        Vector256<int> bright = Vector256.Create(line.Bright), shift = Vector256.Create(line.Shift), middle = Vector256.Create(line.Middle), fray = Vector256.Create(line.Fray);
        Vector256<int> loose = Vector256.Create(line.Free ? -1 : 0), numbers = Vector256.Create(0, 1, 2, 3, 4, 5, 6, 7);
        for (int first = from & -Count; first < to; first += Count)
        {
            BraidPairs* pair = pairs + first / Count;
            Vector256<int> cell = Avx2.GatherVector256(line.Cells, Vector256.Load(pair->At) + shift & Vector256.Create(BraidHairs.Mask), sizeof(int));
            Vector256<int> light = (Vector256.Load(pair->Light) * (cell & Vector256.Create(255)) >> 8) * bright >> 8;
            Vector256<int> offset = middle + Vector256.Load(pair->HalfWidth) * (cell >> 20) + (Vector256.Load(pair->Loose) * (cell << 12 >> 20) & loose) + Vector256.Load(pair->Fray) * fray;
            // pairs before the begin and after the end of the hair get no light
            if (first < from || first + Count > to)
            {
                Vector256<int> number = numbers + Vector256.Create(first);
                light &= Vector256.GreaterThanOrEqual(number, Vector256.Create(from)) & Vector256.LessThan(number, Vector256.Create(to));
            }

            Vector256<int> more = Vector256.Load(pair->More);
            Vector256<int> turn = line.Second == 0 ? Vector256<int>.Zero : Vector256.Load(pair->Grow) * (cell >> 20) >> 1;
            bool thin = more == Vector256<int>.Zero;
            Vector256<int> height = offset - turn + Vector256.Load(pair->Rest0), inside = Vector256.LessThan(height.AsUInt32(), Vector256.Create((uint)line.Room)).AsInt32();
            light &= inside;
            Add(band, Vector256.Load(pair->Band), height, inside, light, more, thin, places, sums);
            if (line.Second == 0)
                continue;
            height = offset + turn + Vector256.Load(pair->Rest1);
            inside = Vector256.LessThan(height.AsUInt32(), Vector256.Create((uint)line.Room)).AsInt32();
            Add(band + line.Second, Vector256.Load(pair->Band), height, inside, light & inside, more, thin, places, sums);
        }
    }

    /// <summary>Adds the light of eight columns. A height outside of the band has no light and goes to the first place.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Add(byte* band, Vector256<int> columns, Vector256<int> height, Vector256<int> inside, Vector256<int> light, Vector256<int> more, bool thin, int* places, long* sums)
    {
        Vector256<int> part = height & Vector256.Create(Part), upper, lower;
        (columns + (height >> Point << 2) & inside).Store(places);
        if (thin)
        {
            lower = light * part >>> Point;
            upper = light - lower;
        }
        else
        {
            part >>= Point - 8;
            Vector256<int> rest = part + more;
            upper = light - (light * part >> 8);
            lower = light * Vector256.Min(rest, Vector256.Create(256)) >> 8;
            Vector256<int> third = light * Vector256.Max(rest - Vector256.Create(256), Vector256<int>.Zero) >> 8;
            // the three rows of every column side by side, two columns in each vector: 0 and 4, 1 and 5, 2 and 6, 3 and 7
            Vector256<long> two = Avx2.UnpackLow(upper, lower).AsInt64(), one = Avx2.UnpackLow(third, Vector256<int>.Zero).AsInt64();
            Add(band, places, Avx2.UnpackLow(two, one));
            Add(band, places + 1, Avx2.UnpackHigh(two, one));
            two = Avx2.UnpackHigh(upper, lower).AsInt64();
            one = Avx2.UnpackHigh(third, Vector256<int>.Zero).AsInt64();
            Add(band, places + 2, Avx2.UnpackLow(two, one));
            Add(band, places + 3, Avx2.UnpackHigh(two, one));
            return;
        }
        // upper and lower row of every column side by side; the order of the columns is 0, 1, 4, 5, 2, 3, 6, 7
        Avx2.UnpackLow(upper, lower).AsInt64().Store(sums);
        Avx2.UnpackHigh(upper, lower).AsInt64().Store(sums + 4);
        *(long*)(band + places[0]) += sums[0];
        *(long*)(band + places[1]) += sums[1];
        *(long*)(band + places[2]) += sums[4];
        *(long*)(band + places[3]) += sums[5];
        *(long*)(band + places[4]) += sums[2];
        *(long*)(band + places[5]) += sums[3];
        *(long*)(band + places[6]) += sums[6];
        *(long*)(band + places[7]) += sums[7];
    }

    /// <summary>Adds the rows of two columns that are four apart.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Add(byte* band, int* places, Vector256<long> rows)
    {
        long* first = (long*)(band + places[0]), second = (long*)(band + places[4]);
        (Vector128.Load(first) + rows.GetLower()).Store(first);
        (Vector128.Load(second) + rows.GetUpper()).Store(second);
    }
#endif
}
