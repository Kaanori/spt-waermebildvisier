# WaermebildVisier (thermal in scope)

**Your thermal goggles now also work through your sights.** With the T-7 (or the [GPNVG-18 Thermal](https://github.com/Kaanori/spt-gpnvg18thermal)) switched on, magnifying scopes show the thermal image too.

## Features

| Feature | What it does |
|---|---|
| **Thermal in the scope** | While the goggles are on, the scope shows thermal with exactly the goggles' values |
| **Scope reticle** | The reticle of the scope stays visible with thermal on |
| **Red dot and holo sights** | The window stays see-through and the dot stays visible with thermal on |
| **Clear image** | The goggles and the scope show a clean thermal image without pixelation, noise or stutter |
| **See-through fences** | Chain-link fences no longer look like solid walls in thermal |
| **Window glass (optional)** | Window panes can be made see-through in thermal - off by default |

Real thermal scopes (FLIR, Echo1) are still handled by the game itself.

## Settings

F12 menu, section **General**:

| Setting | Default | What it does |
|---|---|---|
| **Enabled** | on | Switches the mod on or off |
| **Fix see-through fences in thermal (game shader bug)** | on | See below |
| **See through window glass in thermal** | off | Window panes no longer show as closed surfaces in thermal. Real thermal devices cannot see through glass, so this is off by default. Experimental |
| **Clear thermal image** | on | Clean image without pixelation, noise, glitches, motion blur or low frame rate, in the goggles and in the scope. Takes effect the next time the goggles are switched on |

---

## How this mod was made (AI disclosure)

This mod was **programmed by Claude**, an AI assistant made by Anthropic.
**Kaan was the tester**: Kaan has no programming background, played with the mod
on SPT 5.0.0, reported what went wrong, and Claude fixed it. No human programmer
has reviewed the code. It is open source so anyone can check it — if you find a
bug, please open an [issue](https://github.com/Kaanori/spt-waermebildvisier/issues).

## Requirements

- SPT 5.0.0 (EFT 1.3.5.1). This version does not run on SPT 4.1 - see the older releases for that. BepInEx ships with SPT.

## Installation

1. Download `WaermebildVisier-2.0.1.zip` from the [Releases](https://github.com/Kaanori/spt-waermebildvisier/releases) page.
2. Extract it **into your SPT game folder** (the folder that contains `EscapeFromTarkov.exe`).
   The ZIP already has the right layout; the mod ends up in `BepInEx/plugins/`.
   On Windows, make sure "Extract All" does not add an extra subfolder.
3. Restart the game.

## Uninstall

Delete the mod's files from `BepInEx/plugins/` (settings: `BepInEx/config/` for client mods) and restart the game.

---

## How it works

- **Why you see nothing without the mod:** a magnifying scope draws its image with its own small camera. That camera only gets thermal vision if the scope itself is a thermal scope. The goggles only sit on the main camera.
- **What the mod does:** while the goggles are on, it also switches thermal on for the scope camera and gives it the goggles' settings.
- **Why the lens, the reticle and the red dot need extra help:** while thermal is on, the game sets a global shader value (`_ThermalVisionOn`). The shaders of the scope lens and of the reticle draw nothing while it is set, and the game paints the window of an active red dot sight black. The mod switches that value off only for these few draw calls and tells the red dot logic to behave as without goggles (`RotpunktFix.cs`).
- **Window glass:** two glass shaders paint panes solid black while thermal is on. With the setting on, the materials using them keep their normal transparent look (`FensterGlas.cs`).
- **The fence fix:** chain-link fences (blue construction fence on Factory, Cardinal fence, many LOD3 models) render as solid walls in thermal because the game shader sets alpha to 1 before the alpha test. While a thermal camera (goggles or scope) renders, the affected materials get the correct cutout shader and are switched back right after (`ZaunFix.cs`).

## Building from source

Needs the .NET 10 SDK. The game references come from NuGet (see `nuget.config`).

```bash
./build.sh             # Linux: build only
./build.sh --install   # build and copy into the game folder
```
```powershell
.\build.ps1            # Windows
.\build.ps1 -Install
```

The game folder is set in `Directory.Build.props` (Windows default `C:/SPT`)
or via the environment variable `SPT_DIR`.

## Support

Bugs and questions: [GitHub issues](https://github.com/Kaanori/spt-waermebildvisier/issues).

## License

MIT — see [LICENSE](https://github.com/Kaanori/spt-waermebildvisier/blob/main/LICENSE).
