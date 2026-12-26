# Design council: Braid and Braid Fancy

The desktop app gets a fourth design next to Classic, Sci-Fi and Bridge:

- **Braid**: the calm main window in deep violet. The sensors hang on threads in the color of their device, twisted
  threads of light take the place of frames and bars, and nothing moves by itself.
- **Braid Fancy**: the Fancy dashboard with the same data and functions, drawn as strands of light: the devices flow as
  six strands into a braided ring with the stress index, and a plait shows where the electric power goes.

Style reference: the FUI scene "The Braid" (uispace.org).

## Copyright and originality

The reference says "free for personal use". Only its mood and its principle of movement were taken as ideas: a slow flow,
events that are read by a light running along a strand and not by speed, busy strands that swing together.

- No code, shader, picture, shape, text, sign or name of the scene is used. Shapes, colors, texts and the assignment to
  the sensor data were drawn and written for this project.
- Lettering: [Sora](https://github.com/sora-xor/sora-font) (SIL Open Font License 1.1) for headings and large numbers,
  JetBrains Mono for values and labels.
- All code lives in its own files (`UI/Braid/`, `UI/Themes/BraidTheme.cs`, `UI/MainForm.Braid.cs`).

## What the picture says

Every movement in Braid Fancy stands for something that was measured.

| Part | What it shows |
| --- | --- |
| Six strands on the left | CPU, GPU, memory, fans, drives and network. Width, brightness and flow follow the load; the network uses a logarithmic scale from 1 KB/s to 125 MB/s |
| Strands that run together | A device at 70 % or more swings over to the most loaded device and leaves again below 60 % |
| Light on a strand | The load of this device rose clearly more than it usually wavers. The light runs to the ring in about a second; when it arrives, the index changes |
| Braided ring | The stress index. Its four sections are as long as their weight (load 0.40, heat 0.35, fans 0.10, memory 0.15), and each is lit up to its value |
| Hairs around the ring | The index of the last five minutes, each hair in the color of its state |
| Plait on the right | CPU, GPU and the rest: the width of a strand is its power in watts |
| Net at the top | One small ring per CPU thread |
| Amber thread | Grows from the ring to the thermal headroom as soon as the state is above NOMINAL |
| Cord at the bottom | The states since the program was started |

Amber means warm or high load, red means hot, and nothing else uses these two colors.

## Council

Five specialists judge the same pictures every round and give one mark per view. The process ends when **every member
gives at least 9/10 for both views**. A sixth specialist works on the processor load only, has no mark to give and may not
change the look: every frame before and after a change has to be identical pixel by pixel.

| Member | Focus |
| --- | --- |
| Art director | Overall impression, composition, typography, color |
| Interface specialist | Main window: tree, header, plot, menu, selection, display scaling, small and wide windows |
| Light and material artist | Light and depth, the material of strands, ring and water |
| Data specialist | Truth of every number, word, color and width, the same meaning in both views |
| Motion designer | Movement, order and timing of the events, calm |
| Performance specialist (no mark) | Processor load with an unchanged picture |

All members are Claude Opus 5.6 with extra high effort. Two decisions of the owner applied to everyone: the ring in the
middle and the small rings of the net are made of light like the strands and fluctuate a little, and the curves in the plot
of the main window keep all colors, freely chosen ones too.

Before the first round the specialists worked out studies of their field (light of a strand, ring and water, the order of the events,
the meaning of every value). These studies became the first complete version.

## How the pictures are made

- `fancy-*`: rendered with `K26KHardwareMonitor.exe --render-snapshot ... --view braid-fancy` from the scenarios in
  [sample-data](../sample-data) (idle, load, hot, a laptop without graphics card and fan sensor, 64 threads). `capture.ps1 -Round N` draws them
  without administrator rights, together with the bars of the main window (`braid-header`, `braid-status`).
- `normal-*`: the main window of the running program with a simulated computer (90 sensors, a load jump 18 s after the
  start). The simulation replaces the hardware layer in a test build and is not part of the repository.
- For the movement the members played the dashboard in steps of 0.1 s: the opening, a load jump and the way back.
- Every round had about 30 pictures and three film strips. The folders `round-01` to `round-03` keep four of them: dashboard at
  rest, under load and hot, main window under load. `final` holds the same pictures of the finished design and a film strip
  of the load jump until the busy strands run together (one picture every 0.4 s).

---

## Round 1: first complete version

Pictures: [idle](round-01/fancy-idle.jpg), [load](round-01/fancy-load.jpg), [hot](round-01/fancy-hot.jpg),
[main window](round-01/normal-load.jpg)

| | Art | Interface | Light | Data | Motion |
| --- | :-: | :-: | :-: | :-: | :-: |
| Braid Fancy | 8.5 | 8.5 | 8.5 | 8 | 8 |
| Braid | 8 | 7.5 | 8 | 7.5 | 8 |

**Shared criticism, Braid Fancy**

1. A load jump arrived in pieces: thermals, headroom and the reason changed at once, the light on the strand came seconds later, and the
   index stood at 85 in the calm color for a moment.
2. The rest strand did not follow its heading "strand width = watts": 84 W were a few loose dashes, weaker than 27 W of the CPU.
3. The curves for activity and power were almost white, so CPU and GPU could not be told apart by color.
4. A white patch where several strands run together, and strands that turned white after a jump.
5. Calm heat in the pink of the GPU, although the heat came from the CPU.
6. Fans without a control sensor: the share of the fastest speed so far looked like a load of 97 %.
7. Scales that needed a word: watts ended at 301 W, the logarithmic network scale was not named, "6 at 70 % or more" counted rings that were
   not amber.
8. The meters looked like metal chains, the only part that still looked solid; the water stood still.

**Shared criticism, main window**

1. The curves of the plot ended two to three seconds before the right edge, and the legend showed the last recorded value while the tree showed the
   current one.
2. The axes changed their range often, the time labels were hard to read, the titles of the axes stood far from their axes.
3. Red for high load below a calm state: red should belong to heat only.
4. Three different kinds of meters in the header; the network looked full at 10 KB/s.
5. No guidance between name and value in a wide tree; the tree ended abruptly at its lower edge.
6. Curves covered each other, and the plot was the only large area without light.
7. The small stress ring looked like a chain of hard links, the lines behind the device names like bars.
8. The state gave no reason, and "428 LIVE" counted sensors without a reading.

**Not changed, with reason**

- The colors of the curves: decision of the owner.
- The rows of the tree start directly below their heading, so that SENSORS and PLOT share one line (the wish was to split the remaining height).
- The line that explains the ring stays and leaves by itself 12 s after the opening (one member wanted it gone, another longer).
- The thresholds for lights: measured on a running computer they are lively and never nervous.

**Changes for round 2**

- Load jump: the strand with the greatest rise lights first; number, word, ring section and color of the index change together when the light
  arrives; headroom and thermals glide. State and reason follow one rule: up after 2 readings or at once when it is clear, down after 5.
- Strands keep their color after a jump and where they run together. The rest strand is one closed cord with soft waves.
- Activity curves in the full color of their device with the names at the line ends; the layers of the power chart carry their watts at the edge.
- An own color for calm heat. Fans without a control sensor show their speed and never lead the reason. `3 AT 85 % OR MORE` counts what is amber.
- Watt scale 300 or 600 W, the network says `log scale`, the headroom belongs to the part that is hottest for its own limit.
- Meters are threads of light with a star; the water moves slowly; both lights melt into a star when the ring closes.
- Main window: the curves reach the right edge with the current value and the legend shows the same value; the load axis stays at 0 to 100, the
  other axes grow in whole steps at once and shrink after 60 s; short time labels that end with `now`.
- A soft light in the color of each curve, a thin seam where curves cross, a star at the end. The colors themselves are unchanged.
- Guide threads from name to value, longer meters in a wide tree, a hovered row, a soft lower edge, twisted threads behind the device names.
- Header: a stress ring of light with the reason beside it, the network as a bead on the logarithmic scale of Braid Fancy. High load is amber from
  85 % on and never red. `90 OF 91 LIVE` counts what has a reading. The status bar names the headroom.

## Round 2: one light, one time

Pictures: [idle](round-02/fancy-idle.jpg), [load](round-02/fancy-load.jpg), [hot](round-02/fancy-hot.jpg),
[main window](round-02/normal-load.jpg)

| | Art | Interface | Light | Data | Motion |
| --- | :-: | :-: | :-: | :-: | :-: |
| Braid Fancy | 9 | 9 | 8.5 | 8.5 | 8.5 |
| Braid | 8.5 | 8.5 | 9 | 9 | 9 |

**Shared criticism, Braid Fancy**

1. About 45 single pixels of another color (cyan, yellow, green) in loaded rings of the net.
2. Threads turned amber late: a ring at 94 to 100 % stayed violet for five seconds while the heading already counted it.
3. After the load the index stood at 31 for three more seconds, in amber and with the words HIGH LOAD.
4. In windows below 1600 pixels the names at the ends of the activity curves were cut and the charts said no unit.
5. Fine dark dots along the chart lines.
6. `-3 K, BELOW ITS LIMIT` for a part above its limit is a double negative.
7. The name beside LOAD changed 0.7 s before its number, and at rest it swapped between CPU and GPU.

**Shared criticism, main window**

1. Curves with corners, the only sharp shape in a view of soft threads.
2. The legend ended in the middle of the plot width.
3. Units stood far behind a single digit in the header.
4. Check marks and arrows of the menus had hard edges and did not grow with the display scaling.
5. An empty plot showed time labels without an axis; a recording that had just begun started with a blunt cut.
6. Amber came at 84 to 86 % in one place and at 90 % in another.

**Changes for round 3**

- A loaded ring keeps to its own color in every pixel. Threads of the net fade out behind its line.
- One rule for amber everywhere: after two readings of 85 % or more or one of 95, back after two below 80 or one below 60. The heading counts
  exactly the rings that are amber and says `3 NEARLY FULL`.
- The state falls after two readings when the index is at 45 or less and the heat below 60, otherwise after five.
- Names change together with their numbers, and only when the other device leads by 3 points for two readings or by 15 at once. Units keep the room of
  the widest number of the last readings, so nothing moves while a number counts.
- Small windows: room for the names at the curve ends, units in the title where the axis has none. 70 pictures in ten window sizes were searched for
  texts that are cut or lie over another: none.
- `3 K` in red with `ABOVE ITS LIMIT OF 75 °C`. DRIVES shows the drive that is hottest for its own limit.
- The water moves by at most half a step of 255 per picture. Hairs keep their width where a bundle runs steeply.
- Main window: soft curves through the same points without overshoot, a beginning that fades in, a legend across the whole width, units behind their numbers,
  own check marks and arrows in soft lines, an empty plot with nothing but its name and a hint.

## Round 3: all members give 9

Pictures: [idle](round-03/fancy-idle.jpg), [load](round-03/fancy-load.jpg), [hot](round-03/fancy-hot.jpg),
[main window](round-03/normal-load.jpg)

| | Art | Interface | Light | Data | Motion |
| --- | :-: | :-: | :-: | :-: | :-: |
| Braid Fancy | 9 | 9 | 9 | 9 | 9 |
| Braid | 9 | 9 | 9 | 9 | 9 |

All points of round 2 were confirmed as solved. Measured by the members: no pixel of another color in the net, neighboring rows of the water differ by
0.21 of 255 at most, amber threads at 7.2 s instead of 12.3 s of the film, NOMINAL at 15.3 s instead of 18.1 s, and complete calm once the values rest.

The art director closed with: "Please do not add more light or more ornament: the balance is right as it is."

**Small wishes that did not change a mark, built in afterwards**

- Less white where the strands meet before the ring: hairs on a steep way share their light over more rows.
- The strands of the plait end softly. Strands that ran together part again as soon as the leading device has been calm for two seconds.
- A number that changes while its light still rests is taken over silently, so no light comes without a cause.
- The room of a unit opens ahead of a rising number and closes softly after a falling one. The status bar keeps room for the longest name.
- The reason under the ring uses the numbers beside the ring at the same moment. `WORST 3 K OVER, 23:40` where a limit was passed.
- Even gaps between NOW, MAX and LIMIT, names below loaded rings a little lower in small windows.
- Main window: names in a narrow tree use the free room up to the first number and are shortened in the middle (`System...#1`), the box for a new name
  has the look of the tree, a recording fades in in one stroke, the legend says `LOAD NEARLY FULL`.

**Left as it is**

- A single digit beside LOAD stays centered in the room for two digits, so the name beside it stands still.
- The axis titles and the hint in the plot use a font of Windows: OxyPlot draws with GDI+, which cannot use the embedded fonts.
- The rows of the tree start directly below their heading, so that SENSORS and PLOT share one line.

## Last look at the finished design

Pictures: [idle](final/fancy-idle.jpg), [load](final/fancy-load.jpg), [hot](final/fancy-hot.jpg),
[main window](final/normal-load.jpg), [load jump as film strip](final/film-jump.jpg)

The finished design, with the wishes above built in, was shown to every member once more.

| | Art | Interface | Light | Data | Motion |
| --- | :-: | :-: | :-: | :-: | :-: |
| Braid Fancy | 9 | 9 | 9 | 9 | 9 |
| Braid | 9 | 9 | 9 | 9 | 9 |

Three last hints were built in afterwards:

- The threads of the net are faint behind the names of the rings, which counts in small windows.
- The room of a unit follows the last reading, so the W stands close to its number again right after the opening.
- A watt number that only follows the end of a load changes without a light of its own.

The main window was looked at with freely chosen dark colors as well: the name of such a sensor is lighter in the tree so that it can
be read (contrast 4.5 to 1), its dot and its curve keep the chosen color.

## Processor load with an unchanged picture

The performance specialist worked in the background the whole time. Every step was compared with the version before it:
opening, load jump and way back in seven window sizes, 2912 frames, all identical pixel by pixel.

| Drawing one frame | First version | Finished design |
| --- | :-: | :-: |
| 1600x900, at rest / under load (.NET 10) | 4.1 / 5.3 ms | 3.4 / 4.3 ms |
| 2560x1440, at rest / under load (.NET 10) | 8.6 / 11.1 ms | 6.8 / 8.5 ms |
| 1600x900, at rest / under load (.NET Framework) | 4.7 / 5.8 ms | 4.8 / 6.2 ms |

The finished design draws more than the first version (moving lamps over the water, hairs that share their light on steep
ways), so the saving is larger than the table says. .NET Framework cannot calculate several hairs at once.

The running program with a window of 1600x900, share of one processor core, all three designs at the same time so that they had
the same conditions:

| | Braid | Sci-Fi, Fancy | Bridge, Bridge Fancy |
| --- | :-: | :-: | :-: |
| Dashboard, .NET 10 | 21 % | 34 % | 33 % |
| Dashboard, .NET Framework | 22 % | 32 % | 32 % |
| Main window, .NET 10 | 10 % | 8 % | 7 % |
| Main window, .NET Framework | 6 % | 6 % | 5 % |

**Where the time was saved**

- Eight hairs or pixels are calculated at once where the processor can do it, with the same result as one by one.
- The hairs of a strand and of the ring are laid into a straight band first; the band is bent and colored afterwards.
- A row of the water is drawn again only when its light has moved on.
- The drawing loops are compiled at full speed from the first picture on, so the opening needs as much as the opening of the other
  dashboards.

**Left out**

- Copying only the changed parts of the window: it saved 1 to 2 % of a frame, and the other designs share this code. Many small
  parts cost more than the whole window at once.
