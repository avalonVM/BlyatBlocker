# BlyatBlocker

Choose which Valve relay regions your PC can reach. BlyatBlocker lets you compare latency, select regions on a map, and apply your selection through Windows Firewall.

A relay is a stop along the route to a game server. Blocking a relay limits the routes available to matchmaking. It doesn't guarantee a particular server location or determine who joins your match.

![Region map showing five selected cities and two changes waiting to be applied](docs/screenshots/region-map.png)

*These screenshots show the Windows app with simulated relay measurements and firewall rules.*

## Quick start

You'll need 64-bit Windows, administrator access, and an internet connection to load the first relay list. If you're starting from the source code, [build the app](#build-from-source) first.

To allow only Frankfurt and Amsterdam for Counter-Strike 2:

1. Run `BlyatBlocker.exe` and approve the Windows administrator prompt.
2. Open **Programs → CS2 only**. Select the running `cs2.exe` or click **Browse EXE files…** to locate it. Click **Use selection**.
3. Click **Block all**, then select Frankfurt and Amsterdam on the map. You can also search by city, country code, or relay code.
4. Open **Review changes** to check the affected programs, regions, and firewall rules.
5. Click **Apply** and wait for confirmation in **Activity**.

**Closing the app leaves the rules in place.** To pause blocking, turn off the switch in the top-right corner. Turning it back on restores your last applied selection. To clear all saved blocks, choose **Allow all → Apply**.

## Choose which programs are affected

| Mode | Where the rules apply |
| --- | --- |
| **System-wide** (default) | Every program on this PC that connects to the selected relay addresses |
| **CS2 only** | The specific copy of `cs2.exe` you select |
| **Custom** | One or more executables, selected from the running programs list or the Windows file picker |

All three modes use Valve's CS2 relay list. Adding another program changes which executable the rules cover. It doesn't add that program's own servers or block its entire internet connection. If you move an executable, select its new path under **Programs**.

## Read the map and table

The **Selection** panel shows what you want to allow. The status bar counts what's currently allowed or blocked. In the example above, seven regions are still allowed. Seattle and Mumbai are marked for blocking, so **Apply (2)** will leave the five cities shown in the panel.

![Table showing Seattle and Mumbai as pending, with ping, jitter, loss, and recent history for each region](docs/screenshots/region-table.png)

| Marker | Meaning |
| --- | --- |
| Green dot | No BlyatBlocker rule blocks this region. |
| Red cross | The expected block rules are present. |
| Blue ring | Your selection differs from the current rules. |
| Exclamation mark | A rule is incomplete or inconsistent, or Windows Firewall is inactive. |
| Question mark | BlyatBlocker couldn't read the rule state. |

Double-click a region to zoom in. Right-click to mark a favorite. In **Table**, hold **Ctrl** or **Shift** to select multiple rows. Use **Continents** to change a whole group or **Discard** to undo pending changes.

## Select regions by ping

Click **Refresh ping** and wait for the results. Open **Ping selection** to set a maximum latency and optionally keep only the fastest 3, 5, or 10 regions below that limit.

- **Always allow favorites** can include extra regions, even if they exceed the limit.
- **Excluded** regions stay out of the suggestion, even if they're favorites.
- Regions that don't reply keep their previous selection unless you choose **Block regions without replies**.

Click **Preview selection** to inspect the result before applying it. Periodic measurements update the numbers without changing firewall rules.

The table reports average response time, jitter between consecutive replies, and the percentage of unanswered probes. These are ICMP measurements. A relay may ignore probes while still carrying game traffic, and your in-game latency may differ.

## Profiles and preferences

Use **Profiles** to save regions, program paths, favorites, exclusions, and ping preferences together. Loading a profile previews its selection. A starred default profile opens as a preview at startup. Click **Apply** to commit the changes. If you transfer a JSON profile to another PC, check the executable paths before applying it.

![Map settings with manual location selection, optional IP estimation, and zoom controls](docs/screenshots/map-settings.png)

- **General** controls language, startup, and tray behavior. The interface supports English, German, Arabic, Russian, Portuguese, and Chinese.
- **Appearance** follows the Windows app theme by default. You can also choose Light or Dark.
- **Map** lets you pick an origin for the connection lines. **Estimate via IP** requests a one-time location estimate from `ipapi.co` using your public IP. The origin only affects the display.
- **Network** controls the refresh interval, timeout, and number of probes.

## Troubleshooting

**The firewall status shows an error.** Open **Diagnostics → Check again**. **Repair** compares the current rules with the last saved configuration and fixes differences without applying your pending edits. Diagnostics checks rule configuration, not live game traffic.

**The relay list won't load.** After the first successful download, BlyatBlocker can use its cached list. Open **Activity** to see whether the app is using cached data.

**Old rules still start with `CS2RegionPicker_`.** The next rule sync replaces these names with labels such as `BlyatBlocker - ATL - TCP IN`. A number distinguishes rules that would otherwise share a name.

**I want to remove the app.** Turn off the main switch and wait for **Activity** to confirm that the rules were removed. Disable sign-in launch if enabled, quit the app, and remove its program folder. Settings, profiles, and cached data are stored separately in `%LocalAppData%\CS2RegionPicker\` for compatibility with earlier versions.

## Build from source

On Windows x64, install a .NET SDK that supports .NET 8 and WPF. Run this command from the repository root:

```powershell
dotnet publish CS2RegionPicker.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o release/BlyatBlocker
```

The output is `release\BlyatBlocker\BlyatBlocker.exe`. This build requires the .NET 8 Desktop Runtime for Windows x64. To bundle the runtime, change `--self-contained false` to `--self-contained true`.

<details>
<summary>Development tests and release signing</summary>

The test project uses simulated firewall rules and saves WPF previews to the specified folder.

```powershell
dotnet run --project Tests/BlyatBlocker.Tests.csproj -c Release -- "$env:TEMP\BlyatReview"
```

Automatic installation requires a trusted RSA public key in `ReleaseKey.pem` at build time. Keep the private key outside this repository. Publish a higher file version of `BlyatBlocker.exe` alongside its detached binary signature, `BlyatBlocker.exe.sig`, using RSA-PSS with SHA-256 and a 32-byte salt. Without the embedded public key, the app only checks for updates.

</details>

## License and credits

- [Project license](LICENSE)
- [Chakra Petch font license](Fonts/OFL.txt)
- [Natural Earth](https://www.naturalearthdata.com/) · Public domain country boundaries, 1:50m scale
