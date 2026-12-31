# Scope Glassplay: source code

The source code of the Scope Glassplay release DLL (`BepInEx/plugins/ScopeGlassplay/ScopeGlassplay.dll`), a
BepInEx client plugin, for **SPT 4.1.6**. The SPT 5.0 build has its own folder next to this one.

## Build

1. Install a .NET SDK.
2. Run:

   ```powershell
   ./build.ps1 -GameDir "C:\path\to\your\SPT"
   ```

   The game's own DLLs are referenced from that folder (`EscapeFromTarkov_Data/Managed`, `BepInEx/core`). Nothing is
   downloaded.
3. The result is `bin/Release/ScopeGlassplay.dll`.

If the build cannot find .NET Framework 4.7.2 reference assemblies, pass `-FrameworkPath` with a folder that has
them, for example Unity's `MonoBleedingEdge/lib/mono/4.7.2-api`.

The sight data (each scope's eyepiece edge and each red dot / reflex sight's window shape) is not part of this
source. The released DLL has it built in; a DLL built from this source alone shows no effect on any sight. To use
it, put `scopes.txt.gz` and `red-dots.txt.gz` (the resources of the released DLL) into a `data`
folder here before building.

## What is where

| File | What it does |
|---|---|
| `src/Plugin.cs` | The plugin: loads the settings and the shader, installs the hook, stands aside for the dev build. |
| `src/LensHook.cs` | The Harmony hook into the game's optic draw: right after the scope picture, after the red dot glass, and at the end of the optic step. |
| `src/LensEffect.cs` | Draws the effects on the scope picture and on red dot / reflex glass, with the built-in sight data. |
| `src/LensEffect.Steady.cs` | Light Steadying Time: the light effects follow a light's brightness smoothly. |
| `src/LensEffect.FarFade.cs` | Far Light Fade Distance: how far away the things in the scope and behind a red dot are, and which of them are the sky. |
| `src/LensEffect.SunMask.cs` | Strength: Light Ghosts (Skylight): where sun or moon light falls, so its reflections count as light from the sky. |
| `src/LensEffect.ArmMemory.cs` | A lamp the gun or a hand hides from the eye keeps its effects on a red dot's glass. |
| `src/LensEffect.ScopeCover.cs` | The same for scopes. |
| `src/LensEffect.GunCover.cs` | The gun's own parts in front of a red dot (a rear sight) hide its effects. |
| `src/LensEffect.ReticleCover.cs` | The same parts and the arms hide the red dot's reticle. |
| `src/LensEffect.LightSkip.cs` | Skip Light Effects With No Light. |
| `src/PiPDisablerCompat.cs` | Works with PiP Disabler: the effects on the scope picture it draws without picture-in-picture. |
| `src/LensEffect.Sparks.cs` | Bullet Spark Light: follows the sparks and impact flashes of shots (and the light a hit casts) so their light counts only as much as set. |
| `src/LensEffect.LineSparks.cs` | Bullet Spark Light: the game's flying line sparks, which are no particle system. |
| `src/LensEffect.MuzzleLight.cs` | Bullet Spark Light on scopes: the game's own muzzle flash light, turned down in the scope picture only. |
| `src/LensEffect.GlassScale.cs` | Red dot glass scaled by another mod (e.g. Red Dot Tweaker's Dot Scale): the effects keep the glass at its own size. |
| `src/Settings.cs` | All effect settings (bound to a file that is never written). |
| `src/ReleaseMenu.cs` | The F12 menu (24 sections) and how it feeds the effect settings (Overall Strength, Dirt %). |
| `src/ReleaseDefaults.cs` | The default look. |
| `src/ReClassicCompat.cs`, `src/FtoCompat.cs` | Work with Re-Classic and FuckTheseOptics. |
| `shaders/LensDistortion.shader` | The shader source. |
| `assets/scope-glassplay.bundle` | The same shader, built with Unity 2022.3.43f1. |
