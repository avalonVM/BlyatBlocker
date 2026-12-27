---
<h2 align="center">.:[ Community | Support ]:.</h2>
<p align="center">
  <a href="https://discord.com/invite/U7AuQhu">
    <img src="https://img.shields.io/badge/Discord-Join-5865F2?style=for-the-badge&logo=discord&logoColor=white" />
  </a>
  <a href="https://ko-fi.com/goldkingz">
    <img src="https://img.shields.io/badge/Ko--fi-Support-FF5E5B?style=for-the-badge&logo=kofi&logoColor=white" />
  </a>
</p>

---

<h2 align="center">.:[ Languages ]:.</h2>
<p align="center">
  <img src="https://img.shields.io/badge/English-4C8EDA?style=for-the-badge" />
  <img src="https://img.shields.io/badge/%EF%BA%8D%EF%BB%9F%EF%BB%8C%EF%BA%AE%EF%BA%91%EF%BB%B4%EF%BA%94-3BA55D?style=for-the-badge" />
  <img src="https://img.shields.io/badge/%D0%A0%D1%83%D1%81%D1%81%D0%BA%D0%B8%D0%B9-ED4245?style=for-the-badge" />
  <img src="https://img.shields.io/badge/Deutsch-FAA61A?style=for-the-badge" />
  <img src="https://img.shields.io/badge/Portugu%C3%AAs-9B59B6?style=for-the-badge" />
  <img src="https://img.shields.io/badge/%E4%B8%AD%E6%96%87-E67E22?style=for-the-badge" />
</p>
<p align="center"><i>Change In ⚙ Settings → Language</i></p>

---

# BlyatBlocker (1.0.2)

BlyatBlocker manages Windows Firewall rules for the relay IPs in Valve's CS2 SDR feed. Program selection controls which processes those rules affect. It does not discover other games' servers or block an application's entire internet access.

## Using BlyatBlocker

1. Start **BlyatBlocker.exe** with administrator rights.
2. Open **Programs** and choose **System-wide** (default), **CS2 only**, or **Custom**. CS2 only uses the full path of a running cs2.exe or one you locate yourself. Custom accepts multiple local EXEs. Filter running programs by name or path, select entries and click **Add**, or select files in the Windows file picker. Protected processes may be unavailable.
3. Choose **Use selection**, review the scope above the map, select regions and click **Apply**. The program and region selections are saved together. A missing target never falls back to system-wide blocking.
4. Green dots indicate allowed regions, red crosses indicate configured blocks, and blue rings indicate pending changes. An exclamation mark indicates inconsistent rules or an inactive firewall. A question mark indicates an unreadable state. This checks rule configuration, not actual game traffic.
5. Turn off the master switch to remove managed rules while keeping the saved selection. Use **Allow all → Apply** to clear the saved blocks.

Under **Settings → Appearance**, choose **System** (default), **Light**, or **Dark**.

## Profiles, regions and measurements

- **Profiles** saves the current selection, program paths, favorites, exclusions and ping policy. Select a saved profile to load, rename, duplicate, delete or overwrite it with the current draft. The starred default is previewed at startup after recovery. Loading a profile (including from the tray) does not write firewall rules. Review the draft and click **Apply**. JSON exports contain local program paths.
- **Table** shares the map selection. Use Ctrl or Shift for multiple rows. Filter by state or continent, sort columns and toggle favorites or exclusions on selected rows. **Continents** sets whole groups. Country codes take priority over coordinate estimates. **Invert** affects all regions.
- **Ping selection** uses the last completed ICMP measurements. The cutoff applies before the optional top 3/5/10 limit. Pinned favorites can exceed both limits. Explicit exclusions win. Timeouts keep the existing selection unless you choose to block them. Changes require **Apply**.
- Each round probes a relay four times, falling back to another address only after complete loss. Ping is the mean of replies. Jitter is the average absolute difference between successive replies. Loss is the fraction of unanswered probes. The chart keeps 20 rounds in memory. ICMP filtering can affect these estimates. Automatic refresh runs every 30 seconds when idle and never changes the selection.
- **Diagnostics** compares the last saved configuration with Windows Firewall and can repair it independently of pending changes. The relay timestamp records the last successful fetch in this session.
- Use the notification area menu to show the window, switch the blocker, preview profiles, measure ping, open diagnostics or exit. Settings can enable Windows notifications, minimizing to the tray, starting hidden and an elevated sign-in task for the current user. These options are off by default. Disable the sign-in task before moving or deleting the executable.

## Map and review

Double-click a region to focus it, right-click for favorites and selection, or drag to pan. Zoom controls include a reset button. Map boundaries use local Natural Earth 1:50m Admin 0 data. Choose a starting point in Settings → Map by clicking on the map or requesting a one-time IP estimate from ipapi.co. No origin is selected by default.

The status bar counts observed rules separately from the draft. Review compares the draft with a fresh firewall snapshot. Discard restores the saved selection and scope. The log expands on errors. Network preferences control the refresh interval, sample count and timeout. Resetting preferences keeps saved profiles and firewall rules.

## Recovery

The original settings folder `%LocalAppData%/CS2RegionPicker/` is retained for upgrades. During reconciliation, legacy CS2RegionPicker rules are replaced with readable names such as BlyatBlocker - ATL - TCP IN. Additional rules with the same label receive a numeric suffix. Settings and relay data are written via temporary files with a backup. Startup compares saved intent with the current TCP and UDP rules in both directions. An interrupted change is retried when the saved targets and relay data are available. The map can use the last valid relay list offline.

## Release signing

Automatic installation requires a trusted RSA public key in `ReleaseKey.pem` at build time. Keep the private key outside this project. Publish `BlyatBlocker.exe` and its binary detached signature `BlyatBlocker.exe.sig` using RSA-PSS with SHA-256 and a 32-byte salt. The executable's file version must increase. Configure the GitHub release repository in `Updater.cs` before distribution. Without the embedded key, the app only checks for updates.

## Q & A
 
Have a question — VAC safety, undoing the block, antivirus firewalls, matchmaking
not finding a server?
 
👉 **[Browse the Q&A Discussions](../../discussions/categories/q-a)**
 
---
## 📜 Changelog

<details>
<summary><b>📋 View Version History</b> (Click to expand 🔽)</summary>

### [1.0.2]
- Added Master ON/OFF Toggle
- Added German Language
- Added Portuguese Language
- Added Chinese Language
- Take Care Of Fast Close Before Action Finishes — Recovers It On Next Open
- Fixed Current Allowed Regions Showing All Regions After Restart
- Fixed Firewall Error When No Rules Exist

### [1.0.1]
- Added Check For Updates In About
- Region Positions Now Come Directly From Valve's SDR Data, Always Physically Correct (Fix Guam Location)
- Flags Are Detected Automatically From Real Coordinates, Future Servers Get Located And Flagged Without Updates
- Added Complete Flag Pack (251 Countries And Territories), Unknown Regions Show A Placeholder Instead Of A Blank
- Reworked Map Marks
- Added Animated Connection Lines To Allowed Regions (Green = Applied, Blue = Pending), No Line For Blocked
- Marks Keep The Same Size At Every Zoom Level
- Regions At The Same Location No Longer Overlap, They Spread Apart Automatically
- Current Allowed Regions Box Can Be Moved And Resized, Double-Click The Header To Reset, Position Is Remembered, Defaults To Bottom-Left
- Added Russian Language
- Faster Apply, Instant Mark All / UnMark All, Smoother Window Resizing
- Code Cleanup And Optimizations

### [1.0.0]
- Initial Release

</details>
