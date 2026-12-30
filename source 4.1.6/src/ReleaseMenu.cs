using System;
using System.Collections.Generic;
using BepInEx.Configuration;

namespace ScopeLensEffects
{
    internal static class ReleaseMenu
    {
        private const int Plain = 0, Overall = 1, ScopeDirt = 2, DotDirt = 3;

        private sealed class Item
        {
            public ConfigEntryBase Shown, Inner;
            public int Kind, Part;
        }

        private static readonly List<Item> items = new List<Item>();
        private static ConfigEntry<float> overall;
        private static readonly ConfigEntry<float>[] scopeDirt = new ConfigEntry<float>[5], dotDirt = new ConfigEntry<float>[5];
        private static readonly string[] DirtParts = { "Irregularity", "Size", "Blur", "Opacity", "Amount" };

        private static readonly HashSet<string> OverallKeys = new HashSet<string>
        {
            "Edge Distortion", "Colour Fringe", "Edge Smear", "Shadow Darkness", "Veil Strength", "Rim Arc Strength",
            "Light Ghost Strength", "Ghost 2 Strength", "Ghost 3 Strength", "Ghost Rim Arc Strength", "Dust Visibility",
        };
        private const string StrengthTail = " 100 % = as set there, 0 % = off. Works on top of Overall Strength. The sections named here are advanced settings (tick Advanced settings at the top of the F12 menu).";

        private const string GeneralSection = "01. General";
        private const string AdvancedHint = " The detailed settings show when Advanced settings is ticked at the top of the F12 menu.";

        private static readonly Dictionary<string, string> Texts = new Dictionary<string, string>
        {
            [Settings.BesideScopeKey] = "On: on a sight with a magnifier mode and a 1x red dot / holo (e.g. EOTech HHS-1), the 1x glass in front keeps its effects while the magnifier mode is on and you are not aiming. Off: no effect on it in that mode.",
            ["Edge Distortion"] = "How much the picture and reticle bend near the edge of the visible circle. It follows your eye, so the reticle (near the centre) hardly bends.",
            ["Edge Distortion Lens Anchor"] = "Where Edge Distortion is centred. 0 = on your eye (the reticle, which sits where you look, hardly bends). 1 = on the lens centre, so anything near the lens rim, the reticle too while raising the gun, is pulled in toward the middle.",
            ["Rim Arc Small Light Boost"] = "Lets small bright lights (a flashlight further away) make rim arcs, not only big ones. Also used for the ghost's rim arc. 0 = the arc follows the total light near the rim (a small light barely makes one). Higher = a small light counts more by its brightness than its size, up to a set level; big lights stay the same.",
            ["Dust Small Light Boost"] = "Lets small bright lights (a flashlight further away) light the dirt, not only big ones. 0 = the dirt follows the total light nearby (a small light barely shows any). Higher = a small light lights the dirt more, up to a set level; big lights stay the same.",
            ["Reticle Light In Effects"] = "How much of the scope reticle's own light (a lit dot, ring or lines) counts as light for dirt, ghosts, veil and rim arcs. 0 = none (no reticle ghosts, the reticle does not light the dirt), 1 = all of it. Black reticles give no light either way.",
            ["Light Ghost Small Light Boost"] = "Makes the ghosts of small bright lights (a flashlight further away) brighter so they stand out, not only big lamps' ghosts. All three ghosts. 0 = off. Higher = brighter ghosts for small lights (up to 16 times at 1); big lights' ghosts stay the same. If faint things such as a lit reticle start to ghost, lower this or raise Light Minimum Brightness.",
            ["Ghosts Hidden In Shadow"] = "How much all ghosts fade where the scope picture is dark (the dark ring when your eye is off centre). 1 = no ghost inside the dark ring, 0 = ghosts keep their brightness there.",
            ["Light Steadying Time"] = "How long (seconds) the dirt, ghosts, rim arcs and veil take to follow a light getting brighter or dimmer. Stops them flickering when a small far light flickers (behind the reticle, hand sway). A light coming into view fades its effects in over about this time. 0 = follow every frame.",
            ["Bullet Spark Light"] = "How much the light of bullet sparks and impact flashes (the game's own and HollywoodFX's) counts for the ghosts, veil, lit dirt and rim arcs, on scopes and red dots. Each spark is followed until it is gone; the short light a hit casts on the wall counts the same way while it shines, and on scopes the game's own muzzle flash light is turned down too. Lamps keep their effects and the sparks themselves always show. 0 = none of it, 1 = like any other light. The scale follows the Small Light Boost settings, which let even a little spark light count in full: with them at 1, 0.35 uses about 1.5 % of the sparks' light, 0.5 about 6 %, 0.75 about 32 %. The puffs and bits a hit throws are not covered, so a little light from hits can still reach the dirt.",
            [Settings.StrengthKeys[0]] = "How strongly the picture and reticle bend near the edge, for scopes and red dots: multiplies Edge Distortion (03. Scope: Look, 07. Red Dot: Look)." + StrengthTail,
            [Settings.StrengthKeys[1]] = "How strong the red / blue colour separation toward the edge is, for scopes and red dots: multiplies Colour Fringe (03. Scope: Look, 07. Red Dot: Look)." + StrengthTail,
            [Settings.StrengthKeys[2]] = "How strong the light streaks and blur toward the edge are, for scopes and red dots: multiplies Edge Smear (03. Scope: Look, 07. Red Dot: Look)." + StrengthTail,
            [Settings.StrengthKeys[3]] = "How dark the scope gets outside the eye box when your eye is off centre (scopes only): multiplies Shadow Darkness (03. Scope: Look)." + StrengthTail,
            [Settings.StrengthKeys[4]] = "How bright the thin arcs on the rim next to a light are, for scopes and red dots: multiplies Rim Arc Strength (04. Scope: Real Light, 08. Red Dot: Real Light)." + StrengthTail,
            [Settings.StrengthKeys[5]] = "How bright the light ghosts of every light that does not come from the sky are (lamps, flashlights, fires; all three ghosts; the ghost's rim arc dims with them), for scopes and red dots: multiplies Light Ghost Strength, Ghost 2 Strength and Ghost 3 Strength (05. Scope: Light Ghost, 09. Red Dot: Light Ghost). Light from the sky has its own, the next one." + StrengthTail,
            [Settings.StrengthKeys[6]] = "How bright the light ghosts of light from the sky are (sun, moon, stars, and by day the sun's reflections on glass, metal, water or a sunlit wall; all three ghosts; the ghost's rim arc dims with them), for scopes and red dots: multiplies the same ghost strengths as Strength: Light Ghosts. The sky is told apart by Far Light Fade's distances." + StrengthTail,
            [Settings.StrengthKeys[7]] = "How bright the arc on the rim next to the ghost is, for scopes and red dots: multiplies Ghost Rim Arc Strength (05. Scope: Light Ghost, 09. Red Dot: Light Ghost)." + StrengthTail,
            [Settings.StrengthKeys[8]] = "How strongly the dirt on the glass shows when a light shines on it, for scopes and red dots: multiplies Dirt Visibility (06. Scope: Dirt, 10. Red Dot: Dirt)." + StrengthTail,
            ["Light Minimum Brightness"] ="Absolute brightness something must reach to count as a light (ghosts, dirt, veil, rim arcs). Stops the lit reticle and laser from ghosting in dark rooms. Raise if extra reticles show in the dark; lower if real lamps stop making ghosts.",
        };

        internal static readonly List<string> Missing = new List<string>();
        private static int order;

        internal static void Bind(ConfigFile shown, ConfigFile inner)
        {
            for (int i = 0; i + 2 < ReleaseDefaults.Values.Length; i += 3)
            {
                var definition = new ConfigDefinition(ReleaseDefaults.Values[i], ReleaseDefaults.Values[i + 1]);
                if (inner.ContainsKey(definition)) inner[definition].SetSerializedValue(ReleaseDefaults.Values[i + 2]);
            }

            string s = "01. General";
            Add(shown, inner, s, "1. General", "Enabled", false);
            overall = Percent(shown, s, "Overall Strength", 0f,
                "How strong the whole effect is, for scopes and red dots: distortion, colour fringe, smear, shadow darkness, veil, rim arcs, ghosts and dirt visibility. Sizes, lengths and positions stay the same (at 50 % a ghost is as big but half as bright). 100 % = as set in the detailed settings." + AdvancedHint);

            foreach (string key in Settings.StrengthKeys) Add(shown, inner, s, "1. General", key, false);
            Add(shown, inner, s, "1. General", "Skip Night Vision And Thermal Scopes", false);
            Add(shown, inner, s, "1. General", Settings.SkipDigitalClipOnKey, false);
            Add(shown, inner, s, "1. General", Settings.ReticleCoverKey, false);

            Add(shown, inner, s, "1. General", "Skip Light Effects With No Light", false);
            Add(shown, inner, s, "1. General", Settings.FarLightFadeKey, false);

            Add(shown, inner, s, "1. General", "Bullet Spark Light", false);
            Add(shown, inner, s, "9. Red Dot / Reflex", Settings.BesideScopeKey, false);
            s = "02. Eye Box";
            Add(shown, inner, s, "2. Eye Box", "Objective Diameter (mm)", false);
            Add(shown, inner, s, "2. Eye Box", "Eye Box Scale", false);
            Add(shown, inner, s, "2. Eye Box", "Ignore Steady Offset", false);

            Look(shown, inner, "03. Scope: Look", "3. Look", true);
            RealLight(shown, inner, "04. Scope: Real Light", "6. Lens Glare");
            Ghost(shown, inner, "05. Scope: Light Ghost", "5. Light Ghost", true);
            Dirt(shown, inner, "06. Scope: Dirt", "8. Dust", scopeDirt, "scope");
            Look(shown, inner, "07. Red Dot: Look", "9.1 Red Dot: Look", false);
            RealLight(shown, inner, "08. Red Dot: Real Light", "9.3 Red Dot: Lens Glare");
            Ghost(shown, inner, "09. Red Dot: Light Ghost", "9.2 Red Dot: Light Ghost", false);
            Dirt(shown, inner, "10. Red Dot: Dirt", "9.4 Red Dot: Dust", dotDirt, "red dot");
            for (int layer = 1; layer <= 7; layer++)
            {
                foreach (string part in DirtParts)
                    Add(shown, inner, $"{10 + layer}. Scope: Dirt Layer {layer}", $"8.{layer} Dust Layer {layer}", $"Dust {layer} {part}", true);
                foreach (string part in DirtParts)
                    Add(shown, inner, $"{17 + layer}. Red Dot: Dirt Layer {layer}", $"9.4.{layer} Red Dot: Dust Layer {layer}", $"Dust {layer} {part}", true);
            }

            shown.SettingChanged += (_, __) => Sync();
            shown.ConfigReloaded += (_, __) => Sync();
            Sync();
            foreach (string key in Missing) Plugin.Log?.LogWarning("[ScopeLens] release menu: no effect setting for " + key);
        }

        private static void Look(ConfigFile shown, ConfigFile inner, string s, string dev, bool scope)
        {
            Add(shown, inner, s, dev, "Edge Distortion", false);
            Add(shown, inner, s, dev, "Colour Fringe", false);
            Add(shown, inner, s, dev, "Edge Smear", false);
            if (scope)
            {
                Add(shown, inner, s, dev, "Shadow Softness", false);
                Add(shown, inner, s, dev, "Shadow Darkness", false);
            }
            Add(shown, inner, s, dev, "Edge Distortion Lens Anchor", true);
            Add(shown, inner, s, dev, "Light Edge Brightness", true);
            Add(shown, inner, s, dev, "Light Edge Blur", true);
        }

        private static void RealLight(ConfigFile shown, ConfigFile inner, string s, string dev)
        {
            Add(shown, inner, s, dev, "Veil Strength", false);
            Add(shown, inner, s, dev, "Rim Arc Strength", false);
            Add(shown, inner, s, dev, "Rim Arc Length", false);
            Add(shown, inner, s, dev, "Rim Arc Thickness", false);
            Add(shown, inner, s, dev, "Rim Arc Small Light Boost", true);
            Add(shown, inner, s, dev, "Rim Arc Light Distance", true);
            Add(shown, inner, s, dev, "Rim Arc Stickiness", true);
            Add(shown, inner, s, dev, "Rim Arc Stickiness Strength", true);
            Add(shown, inner, s, dev, "Rim Arc Stickiness Blur", true);
        }

        private static void Ghost(ConfigFile shown, ConfigFile inner, string s, string dev, bool scope)
        {
            foreach (string key in new[] { "Light Ghost Strength", "Light Ghost Size", "Light Ghost Blur", "Ghost Rim Arc Strength", "Ghost Rim Arc Length", "Ghost Rim Arc Thickness" })
                Add(shown, inner, s, dev, key, false);
            foreach (string key in new[] { "Ghost Rim Arc Ghost Distance", "Ghost Rim Arc Stickiness", "Ghost Rim Arc Stickiness Strength", "Ghost Rim Arc Stickiness Blur" })
                Add(shown, inner, s, dev, key, true);
            if (scope) Add(shown, inner, s, dev, "Reticle Light In Effects", true);
            Add(shown, inner, s, dev, "Light Minimum Brightness", true);

            Add(shown, inner, s, dev, "Light Steadying Time", true);
            Add(shown, inner, s, dev, "Light Ghost Small Light Boost", true);
            foreach (string key in new[] { "Ghost 2 Strength", "Ghost 2 Size", "Ghost 2 Blur", "Ghost 3 Strength", "Ghost 3 Size", "Ghost 3 Blur" })
                Add(shown, inner, s, dev, key, true);
            if (scope) Add(shown, inner, s, dev, "Ghosts Hidden In Shadow", true);
            Add(shown, inner, s, dev, "Light Ghost Colour Fringe", true);
            Add(shown, inner, s, dev, "Light Ghost Threshold", true);
        }

        private static void Dirt(ConfigFile shown, ConfigFile inner, string s, string dev, ConfigEntry<float>[] sliders, string what)
        {
            for (int p = 0; p < DirtParts.Length; p++)
                sliders[p] = Percent(shown, s, "Dirt " + DirtParts[p], p == 1 ? 20f : 0f,
                    $"Multiplies the {DirtParts[p].ToLowerInvariant()} of every {what} dirt layer (Dirt Layer 1-7, advanced settings). 100 % = each layer as set.");
            Add(shown, inner, s, dev, "Dust Light Reach", true);
            Add(shown, inner, s, dev, "Dust Visibility", true);
            Add(shown, inner, s, dev, "Dust Small Light Boost", true);
        }

        internal static ConfigEntry<bool> Toggle(ConfigFile shown, string section, string key, bool value, string text, bool advanced)
        {
            return shown.Bind(section, key, value, new ConfigDescription(text, null,
                new ConfigurationManagerAttributes { Order = --order, IsAdvanced = Advanced(section, advanced) }));
        }

        private static ConfigEntry<float> Percent(ConfigFile shown, string section, string key, float min, string text)
        {
            return shown.Bind(section, key, 100f, new ConfigDescription(text, new AcceptableValueRange<float>(min, 100f),
                new ConfigurationManagerAttributes { Order = --order, IsAdvanced = Advanced(section, false) }));
        }

        private static bool? Advanced(string section, bool advanced) => advanced || section != GeneralSection ? true : (bool?)null;

        private static void Add(ConfigFile shown, ConfigFile inner, string section, string devSection, string devKey, bool advanced)
        {
            var definition = new ConfigDefinition(devSection, devKey);
            if (!inner.ContainsKey(definition)) { Missing.Add(devSection + " / " + devKey); return; }
            ConfigEntryBase source = inner[definition];
            bool dot = devSection.StartsWith("9.", StringComparison.Ordinal);
            string text = Texts.TryGetValue(devKey, out string release)
                ? release + (dot ? " (Red dot / reflex sights.)" : "")
                : source.Description.Description;
            text = text.Replace("Dust", "Dirt").Replace("dust", "dirt");
            var description = new ConfigDescription(text, source.Description.AcceptableValues,
                new ConfigurationManagerAttributes { Order = --order, IsAdvanced = Advanced(section, advanced) });
            string key = devKey.Replace("Dust", "Dirt");
            ConfigEntryBase entry;
            if (source is ConfigEntry<float> number) entry = shown.Bind(section, key, number.Value, description);
            else if (source is ConfigEntry<bool> flag) entry = shown.Bind(section, key, flag.Value, description);
            else { Missing.Add(devSection + " / " + devKey + " (type)"); return; }
            var item = new Item { Shown = entry, Inner = source, Kind = Plain };
            if (devSection.StartsWith("8.", StringComparison.Ordinal) && devSection != "8. Dust" ||
                devSection.StartsWith("9.4.", StringComparison.Ordinal))
            {
                item.Kind = dot ? DotDirt : ScopeDirt;
                item.Part = Array.FindIndex(DirtParts, part => devKey.EndsWith(" " + part, StringComparison.Ordinal));
            }
            else if (OverallKeys.Contains(devKey)) item.Kind = Overall;
            items.Add(item);
        }

        private static void Sync()
        {
            foreach (Item item in items)
            {
                if (item.Inner is ConfigEntry<float> number)
                {
                    float factor = item.Kind == Overall ? overall.Value / 100f
                        : item.Kind == ScopeDirt ? scopeDirt[item.Part].Value / 100f
                        : item.Kind == DotDirt ? dotDirt[item.Part].Value / 100f
                        : 1f;
                    number.Value = ((ConfigEntry<float>)item.Shown).Value * factor;
                }
                else item.Inner.BoxedValue = item.Shown.BoxedValue;
            }
        }
    }
}
