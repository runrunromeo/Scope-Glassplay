# Scope Glassplay

**Your scopes and red dots look like real glass.** This mod aims to mimic the scope and sight lens effects of the game Bodycam: bright lights leave ghosts on the glass, dirt on the lens lights up when a lamp shines in, the picture bends and fringes near the edge, and the scope goes dark when your eye is off centre.

A BepInEx client mod for **SPT 4.1.6** and **SPT 5.0.0**. Each SPT version has its own zip: take the one for yours. A few settings are only in the SPT 4.1.6 build for now; they are marked below.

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
- **Light from the sky has its own ghost slider:** the sun, the moon, the stars, and by day the sun's reflections on glass, metal or water (**Strength: Light Ghosts (Skylight)**, 33 % by default).
- **Rim arcs:** a thin bright arc on the rim nearest a bright light.
- **Dirt on the glass:** specks, smudges and haze that only show when a light shines into the scope, brighter near the light. Seven layers of dirt, and every scope gets a new dirt placement every raid.
- **Lit reticles stay out of it:** a scope's own lit reticle (a red dot, ring or lines) does not make ghosts or light the dirt, and a light behind the reticle keeps its own colour.
- **Steady light effects:** a small, far light that flickers (behind the reticle, with hand sway) makes the dirt and ghosts flicker much less (**Light Steadying Time**).

**Red dot and reflex sights**

- The same effects on red dot and reflex glass (no eye box shadow), drawn inside each sight's own window shape, with their own settings.
- **Every red dot on the gun has its effects**, not only the one you aim through: one on top of a scope, on another sight or on a canted mount too. Whatever is in front of it hides them.
- **What is in front of a red dot hides its reticle too:** a rear sight, any other part of the gun or a hand between your eye and the glass hides the reticle exactly where it covers it, instead of the reticle showing through the metal (**Reticle Hidden Behind Objects**, 01. General, on by default). The sight's own housing stays as the game draws it.
- A light just outside an open reflex glass fades the effects in and out instead of switching them.
- **Flip magnifiers** (such as the EOTech HHS-1) **and standalone magnifiers with a red dot in front** (such as the G33 from [Make Magnifier Great Again](https://github.com/alanyung-yl/MakeMagnifierGreatAgain) with a red dot in its slot): with the magnifier on and while not aiming, the 1x sight in front keeps its effects (**1x Sight Effect In Magnifier Mode**, on by default, SPT 4.1.6 only), and the magnifier's body hides it where it is in front. Swung aside, the red dot gets its effects as usual. A light behind a magnifier's reticle keeps its ghost, and a red dot's reticle seen through the magnifier makes no ghosts.

**Other**

- **A hidden lamp still lights the glass:** a lamp inside the sight's glass keeps its ghosts, rim arcs and lit dirt while a rear sight, another part of the gun or a hand hides the lamp from your eye. What is in front only hides the part of the glass behind it. A red dot sight has to have had the lamp in view first.
- **Far lights fade:** a light far away gives weaker ghosts, rim arcs and lit dirt (**Far Light Fade Distance**: full effect up to 12 m by default, none at twice that distance; 10-100 m).
- **Bullet sparks don't flood the glass** (SPT 4.1.6 only): the sparks and impact flashes of your shots (the game's own and [HollywoodFX](https://github.com/SleepingPills/HollywoodFX)'s), and the short light a hit casts on the wall, count only a little for ghosts, dirt, veil and rim arcs, so shooting at something close no longer fills the scope with lit dirt. Lamps keep their effects and the sparks themselves still show (**Bullet Spark Light**). The puffs and bits a hit throws are not covered, so a little light from hits can still reach the dirt.
- **Night vision and thermal scopes** are left untouched (can be turned off). A night vision / thermal **clip-on in front of a scope** (such as the SkeetIR with [Make Magnifier Great Again](https://github.com/alanyung-yl/MakeMagnifierGreatAgain)) has its own switch: by default the scope behind keeps its effects.
- **Skip Light Effects With No Light** (on by default, SPT 4.1.6 only): with no bright light in view, the light effects are not drawn at all, which saves graphics card time.

## Which sights

The effects come from built-in data for each sight: about 165 scope lenses and 140 red dot / reflex glasses, vanilla and modded. Vanilla sights whose model WTT - Content Backport or Epic's All In One replaces have data for both models, so they work with or without those mods. A sight uses its data on any gun. **A sight that is not vanilla and not from the mods below gets no effect at all: it looks the same as without this mod.** Newer versions of Scope Glassplay can add more sights. On SPT 5.0.0 only vanilla sights have been checked in game so far.

Supported sights mod list :

[WTT - Content Backport](https://github.com/WelcomeToThursday/WTT-Backport)

[WTT - Armory](https://github.com/WelcomeToThursday/WTT-Armory/tree/4.0)

[Eco's Attachment Emporium](https://github.com/Eco9341/tarkovMods)

[Eco's WW2 Pack](https://github.com/Eco9341/Eco-WW2-Pack/tree/main/EcoWW2Pack/Resources/bundles/Mods)

[Epic's All In One](https://github.com/EpicRangeTime/EpicRangeTime-Weapons)

[Eukyre's Consortium of Things](https://github.com/eukyre/Eukyre-Consortium)

[ISB-Aishi](https://github.com/Sam-C-137/ISB-Aishi)

[Sankese Arms](https://gitlab.com/Sankese/SankeseArms/-/tree/main?ref_type=heads)

[Make Magnifier Great Again](https://github.com/alanyung-yl/MakeMagnifierGreatAgain)

## Settings (F12)

Press F12 for the BepInEx configuration manager. Only **01. General** shows at first: that is all most players need. Tick **Advanced settings** at the top to see every setting.

| Section | What is there |
|---|---|
| **01. General** | Enabled, **Overall Strength** (one slider for the whole look, scopes and red dots), nine **Strength** sliders (one per effect), Skip Night Vision And Thermal Scopes, Skip Night Vision / Thermal Clip-Ons, Reticle Hidden Behind Objects, Far Light Fade Distance. SPT 4.1.6 only: Skip Light Effects With No Light, Bullet Spark Light, 1x Sight Effect In Magnifier Mode, PiP Disabler Effects (advanced), PiP Disabler Eye Box (advanced). |
| **02. Eye Box** | How big the eye box is and how forgiving your eye position is (this section and all below: advanced). |
| **03-06. Scope** | Look (distortion, colour fringe, smear, shadow), Real Light (veil, rim arcs), Light Ghost, Dirt. |
| **07-10. Red Dot** | The same for red dot and reflex sights. |
| **11-24. Dirt Layers** | Each of the seven dirt layers, for scopes and for red dots. |

**Overall Strength** changes how strong the effects are, not how big: at 50 % a ghost is as big but half as bright. The nine **Strength** sliders do the same for one effect each, 0 to 100 %: Edge Distortion, Colour Fringe, Edge Smear, Eye Box Shadow, Rim Arcs, Light Ghosts, Light Ghosts (Skylight), Ghost Rim Arcs and Dirt. 0 % turns that effect off.

**Strength: Light Ghosts** is for lamps, flashlights and fires. **Strength: Light Ghosts (Skylight)** is for light from the sky, the sun's reflections included; it starts at 33 %, all the others at 100 %.

The **Dirt** sliders (Irregularity, Size, Blur, Opacity, Amount) multiply all seven dirt layers at once.

**Bullet Spark Light** (SPT 4.1.6 only, 0.35 by default) sets how much the sparks' light counts: 0 = none, 1 = like any other light. Its scale follows the Small Light Boost settings, which let even a little spark light count in full: with them at 1, 0.35 uses about 1.5 % of the sparks' light, 0.5 about 6 %, 0.75 about 32 %.

## Requirements

- SPT 4.1.6 or SPT 5.0.0 (also runs on 5.0.1), with the zip for that version.
- Optional mods : [WTT - Content Backport](https://github.com/WelcomeToThursday/WTT-Backport) , [WTT - Armory](https://github.com/WelcomeToThursday/WTT-Armory/tree/4.0) , [Eco's Attachment Emporium](https://github.com/Eco9341/tarkovMods) , [Eco's WW2 Pack](https://github.com/Eco9341/Eco-WW2-Pack/tree/main/EcoWW2Pack/Resources/bundles/Mods) , [Epic's All In One](https://github.com/EpicRangeTime/EpicRangeTime-Weapons) , [Eukyre's Consortium of Things](https://github.com/eukyre/Eukyre-Consortium) , [ISB-Aishi](https://github.com/Sam-C-137/ISB-Aishi) , [Sankese Arms](https://gitlab.com/Sankese/SankeseArms/-/tree/main?ref_type=heads) , [Make Magnifier Great Again](https://github.com/alanyung-yl/MakeMagnifierGreatAgain)

## Compatibility

These notes are for the SPT 4.1.6 build. The SPT 5.0.0 build has no special support for the mods below yet.

CAUTION: [Re-Classic](https://github.com/ReplayDEVYT/CutContent)(1.3.1) and [FuckTheseOptics](https://github.com/SPT-FuckThisGame/SPT-FuckTheseOptics)(0.4.3) will conflict with each other. Installing both is not recommended.

- **Works with [FuckTheseOptics](https://github.com/SPT-FuckThisGame/SPT-FuckTheseOptics)**, including its Pixel-locked optics.
  With Pixel-locked optics on, a few scopes (mostly modded flip magnifiers) show leftovers of FuckTheseOptics' own scope picture: four white squares or a thin flickering ring at the edge of the lens while aiming, and a light arc in the lens after you stop aiming at a strong light. They come from FuckTheseOptics (they also show with Scope Glassplay turned off). Scope Glassplay hides them by itself whenever Pixel-locked optics are on; nothing to set.
  Sparkles inside the scope picture after aiming at a bright light also come from FuckTheseOptics. They are part of its picture, Scope Glassplay has no way to hide them.
  With Pixel-locked optics on, a place counts as a light only if the scope's own picture of that moment shows it too, so the fading DLSS / TAA trail of a gunshot flash lights the dirt less.

- **Works with [Re-Classic](https://github.com/ReplayDEVYT/CutContent).** With its Alpha Scope Glass on, the glass of a 1x sight is left out of the magnified picture; Scope Glassplay does this by itself, nothing to set.

- **Works with [PiP Disabler](https://github.com/Fiodorwellfme/PiP-Disabler)** (2.1.0). On a scope it draws without the picture-in-picture view, the lens effects are drawn on its picture: dirt, ghosts, rim arcs, edge distortion and colour fringe. PiP Disabler's own zoom, vignette and reticle stay as they are. Nothing to set: it switches on by itself when PiP Disabler is installed. Its vignette is the only dark ring by default; **PiP Disabler Eye Box** (01. General, advanced) adds this mod's eye box shadow too. **PiP Disabler Effects** (01. General, advanced) turns the effects off there. Scopes PiP Disabler leaves alone, and red dot / reflex sights, get their effects as usual.

- **Works with [HollywoodFX](https://github.com/SleepingPills/HollywoodFX).** Its sparks and impact flashes are covered by **Bullet Spark Light** like the game's own.

- **Works with [SPT-Red-Dot-Tweaker](https://github.com/space-commits/SPT-Red-Dot-Tweaker).** When its Dot Scale makes the dot smaller or bigger, the red dot glare and dirt keep the sight's own size.

  **PiP Disabler can cause excessive zoom when aiming down sights.** It calculates magnification using its own Baseline FOV setting. Scope Glassplay does not change that calculation. Tests resulting extra zoom on the HHS-1 at 3x with Scope Glassplay turned off.

## Install

1. Take the zip for your SPT version and extract it into your SPT folder (the one with `EscapeFromTarkov.exe`).
2. You should now have `BepInEx/plugins/ScopeGlassplay/ScopeGlassplay.dll`.

To uninstall, delete the `BepInEx/plugins/ScopeGlassplay` folder.

The settings file is `BepInEx/config/com.runrunromeo.scopeglassplay.cfg`.

## Disclaimer

This mod's code and the in-game tuning tools were built with the help of AI. The testing and tuning were done by hand: every sight was tested and tuned in game manually, one by one, using those AI-built tools.
