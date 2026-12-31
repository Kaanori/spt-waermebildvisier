# Changelog

## 2.0.1 — 2026-12-31

Version 2.0.0 loaded on SPT 5.0 but had no visible effect in the raid: EFT 1.3.5 moved thermal vision into a new render system. This version makes the mod work again.

- **Thermal in the scope works on SPT 5.0.** With the goggles on, the lens of a magnifying scope was a flat grey area. The scope camera now gets the goggles' thermal settings and is really activated, and the lens is drawn again (the lens shader discarded every pixel while thermal vision was on).
- **Scope reticle is back** with thermal on.
- **Red dot and holo sights:** the window is no longer black and the dot is visible with thermal on.
- **Fence fix confirmed on SPT 5.0:** chain-link fences are see-through in thermal again.
- **New setting "Clear thermal image"** (on by default): the goggles and the scope show a clean thermal image without pixelation, noise, glitches, motion blur or low frame rate. Real thermal sights keep their own look.
- **New setting "See through window glass in thermal"** (off by default, experimental): window panes no longer show as closed surfaces in the thermal image. Not tested on every map yet - please report panes that stay closed.

## 2.0.0 — 2026-12-23

- Ported to **SPT 5.0.0** (EFT 1.3.5.1, BepInEx 6). This version does **not** run on SPT 4.1; the 4.1 releases stay available on GitHub.
- All F12 settings, messages and log lines are now in English. Your values are carried over automatically on the first start.
- Removed the setting "Glas ausblenden" (hide glass) and the lens workaround: the game code they changed no longer exists in EFT 1.3.
- The mod loads on SPT 5.0, but the scope image and the fence fix have not been checked on every scope yet - please report problems.

## 1.2.0 — 2026-11-12

- New: fixes see-through chain-link fences in thermal vision (e.g. the blue construction fence on Factory). They turned into solid walls because of a game shader bug ("p0/Reflective/Bumped Specular SMap Transparent Cutoff" sets alpha to 1 before the alpha test). While a thermal camera renders (goggles and scope camera), affected materials temporarily use the correct cutout shader, then switch back. Setting: "Fix see-through fences in thermal (game shader bug)", on by default (`ZaunFix.cs`).

## 1.1.0 — 2026-11-03

- First release as a standalone repository (SPT 4.1.6).
