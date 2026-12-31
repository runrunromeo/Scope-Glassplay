# Scope Glassplay: source code for SPT 5.0

The source code of the Scope Glassplay release DLL (`BepInEx/plugins/ScopeGlassplay/ScopeGlassplay.dll`), a
BepInEx client plugin, for **SPT 5.0**. The SPT 4.1.6 build has its own folder next to this one.

## Build

1. Install the .NET 10 SDK.
2. Run:

   ```powershell
   ./build.ps1
   ```

   The first build downloads the reference packages (BepInEx, the game's and SPT's reference libraries) from the feeds
   in `NuGet.Config`. Your SPT folder is not needed.
3. The result is `bin/Release/ScopeGlassplay.dll`.

The sight data (each scope's eyepiece edge and each red dot / reflex sight's window shape) is not part of this
source. The released DLL has it built in; a DLL built from this source alone shows no effect on any sight. To use
it, put `scopes.txt.gz` and `red-dots.txt.gz` (the resources of the released DLL) into a `data`
folder here before building.

## What is where

| File | What it does |
|---|---|
| `src/Plugin.cs` | The plugin: loads the settings, installs the hooks, the per-frame calls, stands aside for the dev build. |
| `src/Hooks500.cs` | The hooks into the game: after the scope picture, after the red dot, and where shots and hits throw sparks and light. |
| `src/LensHook500.cs`, `src/Stubs500.cs` | What one draw hands over in SPT 5.0, and stand-ins for the parts only the SPT 4.1.6 build has. |
| `src/LensEffect500.cs` | SPT 5.0: where the effects are drawn, the lens outline they end at, the smooth picture edge. |
| `src/LensEffect.cs` | Draws the effects on the scope picture and on red dot / reflex glass, with the built-in sight data. |
| `src/LensEffect.Steady.cs` | Light Steadying Time: the light effects follow a light's brightness smoothly. |
| `src/LensEffect.FarFade.cs` | Far Light Fade Distance: how far away the things in the scope and behind a red dot are, and which of them are the sky. |
| `src/LensEffect.SunMask.cs` | Strength: Light Ghosts (Skylight): where sun or moon light falls, so its reflections count as light from the sky. |
| `src/LensEffect.ArmMemory.cs` | A lamp the gun or a hand hides from the eye keeps its effects on a red dot's glass. |
| `src/LensEffect.ScopeCover.cs` | The same for scopes. |
| `src/LensEffect.GunCover.cs` | The gun's own parts in front of a red dot (a rear sight) hide its effects. |
| `src/LensEffect.ReticleCover.cs` | The same parts and the arms hide the red dot's reticle. |
| `src/GlassMesh500.cs`, `src/GlassOutline500.cs` | The outline of a red dot glass in SPT 5.0: its effects never go past it. |
| `src/CameraEvents500.cs`, `src/Readback500.cs` | Unity camera events and read-backs the SPT 5.0 way. |
| `src/LensEffect.Sparks.cs` | Bullet Spark Light: follows the sparks and impact flashes of shots (and the light a hit casts) so their light counts only as much as set. |
| `src/LensEffect.LineSparks.cs` | Bullet Spark Light: the game's flying line sparks, which are no particle system. |
| `src/LensEffect.MuzzleLight.cs` | Bullet Spark Light on scopes: the game's own muzzle flash light, turned down in the scope picture only. |
| `src/LensEffect.LightSkip.cs`, `src/LensEffect.GlassScale.cs` | Shared with the SPT 4.1.6 build; not in use in SPT 5.0 yet. |
| `src/Settings.cs` | All effect settings (bound to a file that is never written). |
| `src/ReleaseMenu.cs` | The F12 menu (24 sections) and how it feeds the effect settings (Overall Strength, Dirt %). |
| `src/ReleaseDefaults.cs` | The default look. |
| `shaders/LensDistortion.shader` | The shader source. |
| `assets/scope-glassplay.bundle` | The same shader, built with Unity 6000.5.7f1. |
