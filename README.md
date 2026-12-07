# Scope Glassplay

**Your scopes and red dots look like real glass.** This mod aims to mimic the scope and sight lens effects of the game Bodycam: bright lights leave ghosts on the glass, dirt on the lens lights up when a lamp shines in, the picture bends and fringes near the edge, and the scope goes dark when your eye is off centre.

A BepInEx client mod for **SPT 4.1.6**.

## Showcase

**EOTech Vudu**

![Vudu](vudu%20other%20glass%202.gif)

**EOTech Vudu**

![Vudu flashlight](vudu%20flashligh%20glass.gif)

**EOTech EXPS3-1** : effects while not aiming

![EXPS3-1](EXPS3-1%20non-ADS%20glass.gif)

**Walther MRS**

![MRS](MRS%20glass.gif)

**Walther MRS**

![MRS](mrs%20glass-2.gif)

## What it does

**Scopes**

- **Eye box shadow:** with your eye off centre (moving, sway, raising the gun), a dark ring closes in from the side, smaller at higher zoom. A steady aim stays clear.
- **Edge distortion, colour fringe and edge smear** near the edge of the picture. The centre, where your reticle is, stays sharp and straight.
- **Light ghosts:** a bright light (a flashlight, a lamp, the sun) leaves a dimmer, mirrored ghost on the glass that moves the other way when the scope sways, and bends into arcs along the rim. Up to three ghosts per light.
- **Rim arcs:** a thin bright arc on the rim nearest a bright light.
- **Dirt on the glass:** specks, smudges and haze that only show when a light shines into the scope, brighter near the light. Seven layers of dirt, and every scope gets a new dirt placement every raid.
- **Lit reticles stay out of it:** a scope's own lit reticle (a red dot, ring or lines) does not make ghosts or light the dirt, and a light behind the reticle keeps its own colour.
- **Steady light effects:** a small, far light that flickers (behind the reticle, with hand sway) makes the dirt and ghosts flicker much less (**Light Steadying Time**).

**Red dot and reflex sights**

- The same effects on red dot and reflex glass (no eye box shadow), drawn inside each sight's own window shape, with their own settings.

**Other**

- **Night vision and thermal scopes** are left untouched (can be turned off).
- **Skip Light Effects With No Light** (on by default): with no bright light in view, the light effects are not drawn at all, which saves graphics card time.

## Which sights

The effects come from built-in data for each sight: about 120 scope lenses and 115 red dot / reflex glasses, vanilla and modded. **A sight that is not vanilla and not from the mods below gets no effect at all: it looks the same as without this mod**.

Supported sights mod list :

[WTT - Content Backport](https://github.com/WelcomeToThursday/WTT-Backport)

[WTT - Armory](https://github.com/WelcomeToThursday/WTT-Armory/tree/4.0)

[Eco's Attachment Emporium](https://sp-mod.com/mod/2882/ecos-attachment-emporium)

[Eco's WW2 Pack](https://sp-mod.com/mod/2884/ecos-ww2-pack)

[Epic's All In One](https://github.com/EpicRangeTime/EpicRangeTime-Weapons)

[Eukyre's Consortium of Things](https://github.com/eukyre/Eukyre-Consortium)

[ISB-Aishi](https://github.com/Sam-C-137/ISB-Aishi)

## Settings (F12)

Press F12 for the BepInEx configuration manager. Tick **Advanced settings** at the top to see every setting.

| Section | What is there |
|---|---|
| **01. General** | Enabled, **Overall Strength** (one slider for the whole look, scopes and red dots), Skip Night Vision And Thermal Scopes, Skip Light Effects With No Light. |
| **02. Eye Box** | How big the eye box is and how forgiving your eye position is. |
| **03-06. Scope** | Look (distortion, colour fringe, smear, shadow), Real Light (veil, rim arcs), Light Ghost, Dirt. |
| **07-10. Red Dot** | The same for red dot and reflex sights. |
| **11-24. Dirt Layers** | Each of the seven dirt layers, for scopes and for red dots (advanced). |

**Overall Strength** changes how strong the effects are, not how big: at 50 % a ghost is as big but half as bright. The **Dirt** sliders (Irregularity, Size, Blur, Opacity, Amount) multiply all seven dirt layers at once.

## Requirements

- SPT 4.1.6.
- Recommeded : [WTT - Content Backport](https://github.com/WelcomeToThursday/WTT-Backport) , [Stance Overhaul](https://github.com/space-commits/spt-stance-overhaul).

  The built-in data was made with [WTT - Content Backport](https://github.com/WelcomeToThursday/WTT-Backport) sight models.
- Optional : [WTT - Armory](https://github.com/WelcomeToThursday/WTT-Armory/tree/4.0) , [Eco's Attachment Emporium](https://sp-mod.com/mod/2882/ecos-attachment-emporium) , [Eco's WW2 Pack](https://sp-mod.com/mod/2884/ecos-ww2-pack) , [Epic's All In One](https://github.com/EpicRangeTime/EpicRangeTime-Weapons) , [Eukyre's Consortium of Things](https://github.com/eukyre/Eukyre-Consortium) , [ISB-Aishi](https://github.com/Sam-C-137/ISB-Aishi).

## Install

1. Extract the zip into your SPT folder (the one with `EscapeFromTarkov.exe`).
2. You should now have `BepInEx/plugins/ScopeGlassplay/ScopeGlassplay.dll`.

To uninstall, delete the `BepInEx/plugins/ScopeGlassplay` folder.

The settings file is `BepInEx/config/com.runrunromeo.scopeglassplay.cfg`.

## Source code

The `source` folder has the full source of this DLL, including the shader. See `source/README.md` to build it. The built-in sight data is not part of the source.

## Disclaimer

This mod's code and the in-game tuning tools were built with the help of AI. The testing and tuning were done by hand: every sight was tested and tuned in game manually, one by one, using those AI-built tools.
