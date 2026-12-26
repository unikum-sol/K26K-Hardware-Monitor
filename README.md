# K26K Hardware Monitor

K26K Hardware Monitor is an extended version of [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor).
It adds a **new web interface optimized for smartphones**: all sensors and charts can be viewed in the browser
of a phone, tablet or another PC, with the same settings you configured in the desktop app.
The desktop app itself comes with new designs: **Sci-Fi**, **Bridge** and **Braid**, each with an animated **Fancy** dashboard.

## What's new?

- **Desktop designs** under **View → Design** (the choice is remembered):
  - **Sci-Fi** (default): HUD header with live values and system state, status strip, framed sensor grid with
    device and group heads, segmented meters (orange from 70 %, pink from 90 %) and colored values (load orange
    from 80 %, pink with ▲ from 95 %), plot with legend, axis heads, line styles per curve and calm axis scaling.
    All functions of the classic window (rename, hide, plot, pen color, context menus, gadget, tray, web server)
    stay the same.
  - **Fancy Mode** (**F11**, the FANCY button or the menu; **Esc** returns): an animated dashboard inside the main
    window with computed metrics: system stress (0 to 100, with its composition and weights), thermal headroom,
    energy distribution (estimates marked as such), session energy, core matrix, activity and power history.
    New values glide in one after another instead of all changing in the same frame, and the charts scroll
    continuously; the update interval from the options stays as it is.
    Options: **Reduced Motion** (follows the Windows animation setting), **Glow Effects**, **Fancy Mode in Fullscreen**.
  - **Bridge**: a console look of flat color bars with rounded elbows, pill buttons and condensed lettering on
    black. Header with live values, state and FANCY pill, sensor grid and plot in elbow frames, a status strip of
    color blocks. All functions of the classic window stay the same, as in Sci-Fi.
  - **Bridge Fancy** (F11, the FANCY pill or the menu while Bridge is active; **Esc** returns): the Fancy dashboard
    with the same data and functions in the Bridge look: a stress field (the index on a perspective floor with
    a scale, a tilted orbit per stress part whose radius is its value, a marker circling on it and streams that
    flow into the core with the part's share), a block per device, system flow (load as fill, share of the power
    as track thickness), core matrix, thermals, activity, telemetry, energy distribution, thermal headroom and
    power history. It needs about as much CPU as Fancy.
  - **Braid** (new): a calm look of fine threads of light on deep violet, without frames, boxes or permanent movement.
    The sensors hang on a tree of threads in the color of their device. The header shows the live values and a small
    braided ring with the system stress and the reason for its state. The plot draws soft curves in the colors you
    choose, on scales in whole steps that follow the visible time, with the current value at the right end. Amber means
    warm or nearly full, red with ▲ means hot. All functions of the classic window stay the same, as in Sci-Fi.
  - **Braid Fancy** (new; F11, the FANCY button or the menu while Braid is active; **Esc** returns): the Fancy dashboard
    with the same data and functions, drawn as strands of light. CPU, GPU, memory, fans, drives and network flow as six
    strands into a braided ring, the stress index. More load makes a strand wider and faster, and from 70 % on it swings
    over to the most loaded device. A light runs along a strand when its load rises clearly. A plait shows how the power
    splits between CPU, GPU and the rest, a net of small rings the load of every CPU thread, and from High Load on an
    amber thread leads to the thermal headroom. Below are the temperatures with their limits, five minutes of activity
    and power, and a cord with the states since the start. It needs less CPU than Fancy.
  - Sci-Fi, Bridge, Braid and the dashboards have no Windows title bar: minimize, maximize and close are drawn in the
    design (in the windows at the right of the menu row, in the dashboards in their top strip). The menu row, the header
    and the top strip move the window (drag, double click to maximize, snap), the window edges resize it.
  - Memory in the headers, in the dashboards and in the stress index is the physical memory of the PC.
  - **Classic**: the familiar LibreHardwareMonitor look with the Light/Dark/Black/Auto themes. With Windows
    high contrast, the first start uses Classic.

  <p>
    <img src="docs/images/desktop-scifi.png" alt="Sci-Fi design under load: HUD header with live values, sensor grid with segmented meters and plot with legend" width="800">
  </p>
  <p>
    <img src="docs/images/desktop-fancy.png" alt="Fancy dashboard: orbital view with system stress in the center, hardware tiles, core matrix, telemetry, energy distribution and power history" width="800">
  </p>
  <p>
    <img src="docs/images/desktop-bridge.png" alt="Bridge design under load: elbow frames, colored pill menu, sensor grid with rounded meters and plot" width="800">
  </p>
  <p>
    <img src="docs/images/desktop-bridge-fancy.png" alt="Bridge Fancy dashboard: device blocks in the left arm, stress field with orbits and a scale, system flow, core matrix, thermals, telemetry and power history" width="800">
  </p>
  <p>
    <img src="docs/images/desktop-braid.png" alt="Braid design under load: sensors on a tree of fine threads, header with live values and a braided stress ring in amber, plot with soft curves" width="800">
  </p>
  <p>
    <img src="docs/images/desktop-braid-fancy.jpg" alt="Braid Fancy dashboard under load: six strands of light run from the devices into a braided ring with the stress index, a plait shows the power, a net of small rings the CPU threads" width="800">
  </p>

  <sub>The windows with a simulated PC under load, the dashboards with a sample load scenario. How the designs were reviewed is
  documented in
  [docs/desktop-design-council](docs/desktop-design-council/README.md), for Bridge in
  [docs/desktop-design-council/bridge](docs/desktop-design-council/bridge/README.md) and for Braid in
  [docs/desktop-design-council/braid](docs/desktop-design-council/braid/README.md).</sub>


- **24 hours of history for every sensor**, kept after a restart (**Options → Keep History After Restart**, on by
  default): every sensor records the last 24 hours, and they survive closing the program and restarting Windows.
  They are saved on exit, at Windows shutdown and every 10 minutes into `K26KHardwareMonitor.history` next to the
  program, exactly as recorded (nothing is averaged). Switched off, the recording starts empty after each start and
  the file is deleted. The plot, the web interface and its charts show the restored
  history; the short Fancy and Sci-Fi charts start fresh.

- **Changed settings are saved while the program runs**: the curve selection, names, design, window size and all other
  settings go into `K26KHardwareMonitor.config` every 10 minutes when something changed, on exit and at Windows shutdown.

- **Updates from within the program** (**Help → Update**): the window shows the installed version and the latest one
  from the [releases](https://github.com/unikum-sol/K26K-Hardware-Monitor/releases) of this repository, a click installs it.
  - Searches by itself every hour to every 30 days (every day by default) or never. A new version is announced by a
    notice at the icon in the tray, or by the window when Windows shows no notices, and only installed after a click
  - Compares the SHA-256 checksum of the download with the one on GitHub, then every single file with the package, before
    and after the exchange. Only a package that matches is installed
  - The program closes and starts again; settings, history and your own files in the program folder stay as they are
  - The last version comes back when the new one does not start
  - A search sends only the name and the version of the program to GitHub

- **Mobile web interface** at `http://<PC-IP>:<port>/` (default port 8085)
  - One card per hardware item with its key values in the header, sensor groups, large readable values and load bars
  - Quick-jump bar (CPU, GPU, storage, network …) for systems with many devices
  - **History card** with exactly the curves selected for the plot in the desktop app
  - Tap a sensor to open **its own chart**; tap or drag inside a chart to read the values at that moment
  - Charts 280 px high (the history chart without "Stacked Axes" 440 px), with a y axis that follows the data
  - Chart time span from 1 min to 24 h, or the same as the desktop plot. The charts show the values as recorded,
    nothing is averaged, one value per pixel: spans with more values than the charts have pixels are greyed out.
    The limit follows the display, so it differs in portrait and landscape and on a monitor (with 1 s updates a
    sensor records one value every 4 s: a phone shows 30 minutes to 1 hour, a 1920 px wide window 1 hour)
  - Search/filter, expand/collapse, can be added to the home screen as an app
  - English and German interface, switchable in the view menu; English by default, the choice is remembered in the browser
  - Light and dark mode derived from the desktop theme, WCAG-oriented contrast, line styles in addition to colors

  <p>
    <img src="docs/images/webui-mobile-dark.png" alt="Web interface on a phone in dark mode: history card with power and temperature charts" width="260">
    &nbsp;
    <img src="docs/images/webui-mobile-light.png" alt="Web interface on a phone in light mode: CPU card with temperatures and load bars" width="260">
  </p>
  <p>
    <img src="docs/images/webui-desktop-dark.png" alt="Web interface in a desktop browser in dark mode: history card with the charts of half an hour" width="800">
  </p>

  <sub>Screenshots with a simulated PC: phone in dark and light mode, desktop browser in dark mode.</sub>

- **Mirrored desktop settings** (live, no reload needed):
  - Theme (Light/Dark/Black/Auto) including the plot color palette
  - Hidden sensors and "Show Hidden Sensors"
  - Renamed sensors and hardware
  - Value/Min/Max columns
  - Plot on/off, selected plot sensors and their colors, "Stacked Axes", visible time span, line thickness
  - Temperature unit °C/°F
  - Expanded state of hardware and sensor groups
  - Update interval
- **New JSON API** (read-only):
  - `GET /api/state`: sensor tree, current values and mirrored settings
  - `GET /api/history?ids=<id1>,<id2>&span=<seconds>`: value history of the span as recorded, starting with the last
    value before it (at most 25000 values per sensor)
- The previous web page is still available as `classic.html`; `data.json`, `/Sensor` and `/metrics` work as before.

## Usage

1. Start K26K Hardware Monitor **as administrator** (like LibreHardwareMonitor).
2. Under **Options → Remote Web Server → Interface/Port**, select the PC's IP address in your local network (not `127.0.0.1`) and set the port.
3. Enable **Options → Remote Web Server → Run**.
4. Allow the port (default 8085, TCP) in the Windows firewall for private networks, e.g. in an administrator PowerShell:
   ```powershell
   New-NetFirewallRule -DisplayName "K26K Hardware Monitor" -Direction Inbound -Protocol TCP -LocalPort 8085 -Action Allow -Profile Private
   ```
5. Open `http://<PC-IP>:8085/` on your smartphone.

To take over all settings of an installed LibreHardwareMonitor, use the [Libre Settings Importer](Libre-Settings-Importer/README.md).

Optionally, set a user name and password under **Options → Remote Web Server → Authentication**.
Note: the connection is unencrypted HTTP and only meant for your own network.

## Building

Requires the .NET SDK version the project files target (currently .NET 11, see `.github/workflows`).

```powershell
dotnet build LibreHardwareMonitor.Windows.Forms\LibreHardwareMonitor.Windows.Forms.csproj -c Release -p:Platform=x64
```

The new web interface lives in `LibreHardwareMonitor.Windows.Forms/Resources/Web/` (`index.html`, `app.js`, `app.css`),
the API in `LibreHardwareMonitor.Windows.Forms/Utilities/WebApi.cs`.
How the design was reviewed and refined is documented in [docs/design-council](docs/design-council/README.md).
The desktop designs live in `UI/SciFi/`, `UI/Fancy/`, `UI/Bridge/`, `UI/Braid/` and `Telemetry/`; their review is documented in
[docs/desktop-design-council](docs/desktop-design-council/README.md).

## Pulling in updates from LibreHardwareMonitor

This repository is a fork. Changes from the original project can be merged like this:

```powershell
git fetch upstream
git merge upstream/master
```

## License

- K26K Hardware Monitor as a whole is distributed under the **GNU Affero General Public License v3.0**, see [LICENSE](LICENSE).
- The LibreHardwareMonitor code is licensed under the **Mozilla Public License 2.0**, see [LICENSE-MPL-2.0](LICENSE-MPL-2.0).
  The MPL notices in those files are kept; section 3.3 of the MPL 2.0 allows distributing them as part of a
  larger work under the (A)GPL.
- New K26K files (`WebApi.cs`, `Resources/Web/index.html`, `app.js`, `app.css`, `manifest.webmanifest`, `icon.svg`,
  the desktop designs in `UI/SciFi/`, `UI/Fancy/`, `UI/Bridge/`, `UI/Braid/`, `UI/Themes/SciFiTheme.cs`,
  `UI/Themes/BridgeTheme.cs`, `UI/Themes/BraidTheme.cs`, `UI/Themes/IPlotLegend.cs`, `UI/WholeStepAxis.cs`,
  `UI/MainForm.Design.cs`, `UI/MainForm.Bridge.cs`, `UI/MainForm.Braid.cs` and `Telemetry/`)
  are licensed under AGPL-3.0-or-later.
- The desktop designs use [SkiaSharp](https://github.com/mono/SkiaSharp) (MIT) and the embedded fonts
  [JetBrains Mono](https://github.com/JetBrains/JetBrainsMono), [Antonio](https://github.com/googlefonts/antonioFont)
  and [Sora](https://github.com/sora-xor/sora-font) (all SIL Open Font License 1.1).
- The Bridge design is an original work: its layout, shapes, colors and texts were drawn for this project. It is
  not affiliated with or endorsed by any film or television production and uses none of their artwork, logos,
  names or fonts.
- The Braid design is an original work as well. Only its mood and its principle of movement follow the scene
  "The Braid" (uispace.org); shapes, colors, texts and code were made for this project.
- Further third-party notices: [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

The web interface links to the source code (AGPL section 13).

---

## Original LibreHardwareMonitor README
[![GitHub license](https://img.shields.io/github/license/LibreHardwareMonitor/LibreHardwareMonitor?label=License)](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/master/LICENSE)

[![NuGet](https://img.shields.io/nuget/v/LibreHardwareMonitorLib?label=NuGet&logo=nuget&logoColor=white)](https://www.nuget.org/packages/LibreHardwareMonitorLib/)
[![NuGet (Prerelases)](https://img.shields.io/nuget/vpre/LibreHardwareMonitorLib?label=NuGet-Prerelease&logo=nuget&logoColor=white)](https://www.nuget.org/packages/LibreHardwareMonitorLib/)
[![Downloads](https://img.shields.io/nuget/dt/LibreHardwareMonitorLib?label=Downloads&logo=nuget&logoColor=white)](https://www.nuget.org/packages/LibreHardwareMonitorLib/)

Libre Hardware Monitor is free software that can monitor the temperature sensors, fan speeds, voltages, load and clock speeds of your computer. 

## What's included?
| Name| Build Status |
| --- | --- |
| **LibreHardwareMonitorLib** <br /> Library that allows you to use all features in your own application | [![Build status](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/actions/workflows/master.yml/badge.svg)](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/actions) |
| **LibreHardwareMonitor.Windows.Forms** <br /> Windows Forms based application that presents all data in a graphical interface | [![Build status](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/actions/workflows/master.yml/badge.svg)](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/actions) |
| **LibreHardwareMonitor.Avalonia** <br /> Avalonia based application that presents all data in a graphical interface <br/> _In development, not recommended yet_ | [![Build status](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/actions/workflows/master.yml/badge.svg)](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/actions) |

## What can it do?
You can read information from devices such as:
- Motherboards
- Intel and AMD processors
- NVIDIA, AMD and Intel graphics cards
- HDD, SSD and NVMe hard drives
- Network cards

## Where can I download it?
You can download the latest release [here](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases).

### Nightly builds
If you have a **GitHub** account, you can download nightly builds [here](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/actions).

Otherwise, you can download the *latest* nightly build
[here (Windows.Forms)](https://nightly.link/LibreHardwareMonitor/LibreHardwareMonitor/workflows/master/master/LibreHardwareMonitor.Windows.Forms.zip)
or [here (Avalonia)](https://nightly.link/LibreHardwareMonitor/LibreHardwareMonitor/workflows/master/master/LibreHardwareMonitor.Avalonia%20%28win-x64%29.zip).

## How can I help improve it?
The LibreHardwareMonitor team welcomes feedback and contributions!<br/>
You can check if it works properly on your motherboard. For many manufacturers, the way of reading data differs a bit, so if you notice any inaccuracies, please send us a pull request. If you have any suggestions or improvements, don't hesitate to create an issue.

### Which .NET versions are supported?

| Target | Library | Windows.Forms | Avalonia |
| --- | --- | --- | --- |
| .NET Framework 4.7.2 | ✅ | ✅ | ❌ |
| .NET Framework 4.8.1 | ✅ | ✅ | ❌ |
| .NET Standard 2.0 | ✅ | ✅ | ❌ |
| .NET 10 | ✅ | ✅ | ✅ |
| .NET 11 | ✅ | ❌ | ❌ |

## Developer information
**Integrate the library in own application**
1. Add the [LibreHardwareMonitorLib](https://www.nuget.org/packages/LibreHardwareMonitorLib/) NuGet package to your application.
2. Use the sample code below.

**Sample code**
```c#
Computer computer = new Computer
{
    IsCpuEnabled = true,
    IsGpuEnabled = true,
    IsMemoryEnabled = true,
    IsMotherboardEnabled = true,
    IsControllerEnabled = true,
    IsNetworkEnabled = true,
    IsStorageEnabled = true,
    IsPowerMonitorEnabled = true,
};

computer.Open();
computer.Accept(new UpdateVisitor());

foreach (IHardware hardware in computer.Hardware)
{
    Console.WriteLine("Hardware: {0}", hardware.Name);
    
    foreach (IHardware subhardware in hardware.SubHardware)
    {
        Console.WriteLine("\tSubhardware: {0}", subhardware.Name);
        
        foreach (ISensor sensor in subhardware.Sensors)
            Console.WriteLine("\t\tSensor: {0}, value: {1}", sensor.Name, sensor.Value);
    }

    foreach (ISensor sensor in hardware.Sensors)
        Console.WriteLine("\tSensor: {0}, value: {1}", sensor.Name, sensor.Value);
}

computer.Close();

public class UpdateVisitor : IVisitor
{
    public void VisitComputer(IComputer computer) => computer.Traverse(this);

    public void VisitHardware(IHardware hardware)
    {
        hardware.Update();
        foreach (IHardware subHardware in hardware.SubHardware)
            subHardware.Accept(this);
    }

    public void VisitSensor(ISensor sensor) { }

    public void VisitParameter(IParameter parameter) { }
}
```

**Administrator rights**

Some sensors require administrator privileges to access the data. Restart your IDE with admin privileges, or add an [app.manifest](https://learn.microsoft.com/en-us/windows/win32/sbscs/application-manifests) file to your project with requestedExecutionLevel on requireAdministrator.

## Warning

We're **not affiliated** with `librehardwaremonitor.com`.<br>
For your safety, please avoid using that site.

## Acknowledgements

Many thanks to all contributors listed below, and to JetBrains for providing tooling.

<a href="https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/graphs/contributors">
  <img src="https://contrib.rocks/image?repo=LibreHardwareMonitor/LibreHardwareMonitor" />
</a>

## License
LibreHardwareMonitor is free and open source software licensed under MPL 2.0. Some parts of LibreHardwareMonitor are licensed under different terms, see [THIRD-PARTY-LICENSES](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/master/THIRD-PARTY-NOTICES.txt).
