![KRAB-9000](https://rjoande.github.io/headers/krab.jpg)

[![CKAN](https://img.shields.io/badge/CKAN-indexed-3fa34d?labelColor=1b2130)](https://github.com/KSP-CKAN/CKAN-meta/tree/master/KRAB)
[![Version](https://img.shields.io/github/v/release/Rjoande/KRAB?include_prereleases&label=version&labelColor=1b2130&color=f2a541)](https://github.com/Rjoande/KRAB/releases)

A Kerbal Space Program mod that extends the Breaking Ground KAL-1000 controller with a full node-graph mixer: blend player input, autopilot commands and live vessel telemetry — through sources, combinators, filters, curves and logic gates — into whatever a servo, engine, or control surface should be doing right now.

Where the KAL-1000 plays back a hand-authored sequence, the KRAB-9000 *listens* continuously, every frame, and reacts.

## What it does

- **A real node graph, not a timeline.** Wire sources into operators into outputs, nest operators inside each other's ports, reuse a signal in more than one place (fan-out).
- **Sources**: raw player stick input, the vessel's post-autopilot effective command, live vessel telemetry (speed, altitude, dynamic pressure, g-force, angular rates, attitude relative to the local horizon, mass, ...), action group state, a live numeric/on-off field read from any specific part (Part Field — the same "click a part in the scene" gesture as an output's target), and 4 assignable input slots bindable to Action Groups like the KAL's own axis groups.
- **Math**: weighted sum (with an optional min/max clamp, editable without touching a save file), product, divide, min, max, power, logarithm (natural or any base), absolute value, and the trigonometric functions (Sin/Cos/Tan/Asin/Acos/Atan/Atan2). Never NaN or infinity: a divisor closer to zero than 0.000001 is held at ±0.000001, and the other undefined cases (log of zero, a negative base to a fractional power...) output 0.
- **Filters**: Remap (linear, or with a dedicated point-and-drag response curve editor), Gated Blend, Derivative, Integrator (with a resettable accumulator and the same optional clamp, for building PI/PID regulators directly in the graph), Rate Limit (slew), Hold (sample-and-track or latch).
- **Logic**: Comparator with hysteresis and the logic gates (AND/OR/NOT/XOR).
- **Outputs**: drive any part's axis field directly (servo angle, RCS thrust percentage, reaction wheel authority, ...) or fire a part action on a signal edge.
- **Axis promotion**: RCS thrust percentage and reaction wheel authority limiter become assignable Axis Group fields, just like a KAL's own targets — so KRAB (and KAL) can drive them directly.
- **A dedicated editor window**, built entirely in code (no external UI assets): tree view with live per-node telemetry, a single picker with collapsible families for every source and operator, operators changeable in place from their name (extra terms freeze until you switch back), new terms that start at a neutral value (1 under a Product or a divisor), reused signals shown as a single ↗ row that tells you where they are defined, a vertically resizable layout, undo/redo, a VAB/SPH condition simulator (drive the graph with sliders before you ever launch), copy/paste of a whole input combination between outputs, hover tooltips, and English/Italian localization. It stays on screen while the game is paused, behind the pause menu.

## Requirements

- Kerbal Space Program 1.12.5
- **Breaking Ground** DLC (hard dependency — KRAB extends the KAL-1000)
- [Harmony 2](https://github.com/KSPModdingLibs/HarmonyKSP) (used for the axis promoter)
- [ModuleManager](https://github.com/sarbian/ModuleManager)

### Optional

- [LoadingTipsPlus](https://github.com/JPLRepo/LoadingTipsPlus) — if it's installed, KRAB adds a handful of its own tips to the loading screen rotation (they're added to the existing pool, never replacing anyone else's). Without it, KRAB's tip file simply sits there unread: nothing else about the mod changes.
- [MFD Extension](https://github.com/Rjoande/MFD-Extension) — if it and Avionics Systems (MAS) are both installed, KRAB registers a bay on the shared IVA monitor. Preliminary: today it's a hello-world page proving the integration end-to-end, not yet real KRAB telemetry. Without MFD Extension, nothing changes.
- [KRILL](https://github.com/Rjoande/KRILL) — if it's installed, its extended action groups (11+) and virtual axes (5+) become available as graph sources, picked right inside the ACTION GROUP and PLAYER AXES families. Groups need KRILL v0.2+, axes v0.3.0+. Without KRILL, those picker entries simply don't appear.

## Installation

Via CKAN: install **KRAB-9000** and the dependencies come along.

Manually: download the latest release zip and copy its `GameData/KRAB` folder into your `GameData`, so you end up with `GameData/KRAB/...`. Make sure Breaking Ground, Harmony, and ModuleManager are installed alongside it.

## Known limitations

- Curve editing has no manual tangent handles — tangents are auto-smoothed on every edit. Covers shaping a response curve without the complexity of a full keyframe/tangent editor.
- One editor window open at a time.

## Sending logs and screenshots

If a bug is hard to describe, files help more than words. Zip them and upload the archive here — no account needed:

**https://www.dropbox.com/request/3yix5g4b6kxagxwebn10**

Name the zip `KRAB_<issue number or forum nick>.zip` (for example `KRAB_issue12.zip` or `KRAB_forum-Jebediah.zip`) and mention it in your issue or forum post.

Useful files, in order of importance:

- `KSP.log`, in the KSP folder;
- `Player.log`:
  - Windows: `%USERPROFILE%\AppData\LocalLow\Squad\Kerbal Space Program\Player.log`
  - Linux: `~/.config/unity3d/Squad/Kerbal Space Program/Player.log`
  - macOS: `~/Library/Logs/Unity/Player.log`
- the `.craft` file of the vessel (`saves/<name>/Ships/VAB/` or `Ships/SPH/`): the whole KRAB graph is stored in it, so it is often the most useful file of all;
- screenshots (F1, saved in `Screenshots/`), ideally with the KRAB editor window open on the graph that misbehaves;
- the save (`saves/<name>/persistent.sfs`), if the bug only shows up in flight with a specific vessel or situation;
- `GameData/ModuleManager.ConfigCache`, when the problem involves the part itself, the RCS/reaction wheel axis promotion or another mod's patches.

Please reproduce the problem in a fresh game session first, then quit KSP before zipping, so the logs are complete.

**Privacy.** Logs contain the paths of your KSP install, which on Windows usually include your user name. Edit them out if you prefer; it does not affect the diagnosis. Dropbox asks for a name and an email before uploading: a nickname is fine. Files are deleted once the issue is closed.

## License

| Material | License | Author |
|---|---|---|
| Code, configs and localization | [MIT](LICENSE) | Rjoande |
| Editor icons | [CC BY-SA 4.0](GameData/KRAB/Textures/LICENSE.txt) | Rjoande |
| Logos and promotional images (repository only) | [CC BY-SA 4.0](docs/LICENSE.txt) | Rjoande |
| Part textures (repaint of the KAL-1000 ones from Breaking Ground) | [CC BY-NC-ND 4.0](GameData/KRAB/Parts/LICENSE.txt) | Rjoande |

Kerbal Space Program, the Kerbals and all related characters, names, marks and settings belong to their respective owners. They appear here as fan content and are not covered by this license. This project is not affiliated with or endorsed by the owners of Kerbal Space Program.

## Credits

Author: Rjoande. Built with the help of Claude Code.

The KRAB-9000 uses the stock KAL-1000 model, loaded from the Breaking Ground DLC and not included here, with a custom retexture.
