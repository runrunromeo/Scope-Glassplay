using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using BepInEx.Configuration;

namespace ScopeLensEffects
{
    internal static class Settings
    {
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> SkipDigital, SkipDigitalClipOn;
        internal const string SkipDigitalClipOnKey = "Skip Night Vision / Thermal Clip-Ons";
        internal static ConfigEntry<bool> ReticleCover;
        internal const string ReticleCoverKey = "Reticle Hidden Behind Objects";

        internal static ConfigEntry<float> ObjectiveMm;
        internal static ConfigEntry<float> EyeBoxScale;
        internal static ConfigEntry<bool> Compensate;

        internal static ConfigEntry<float> Distortion;
        internal static ConfigEntry<float> Fringe;
        internal static ConfigEntry<float> Smear;
        internal static ConfigEntry<float> ShadowSoftness;
        internal static ConfigEntry<float> ShadowDarkness;
        internal static ConfigEntry<float> RimGlow;
        internal static ConfigEntry<float> LightEdgeBrightness, LightEdgeBlur;
        internal static ConfigEntry<float> RimDistortion, RimDistortionWidth, EdgeDistortionAnchor, EdgeFollowsShadow, ShadowPull;
        internal static ConfigEntry<bool> RimDistortionStrongerOnly;

        internal static ConfigEntry<float> GhostStrength;
        internal static ConfigEntry<float> SkylightReflections;
        internal static ConfigEntry<float> GhostSize;
        internal static ConfigEntry<float> GhostFringe;
        internal static ConfigEntry<float> GhostThreshold;
        internal static ConfigEntry<float> GhostBlur;
        internal static ConfigEntry<float> Ghost2Strength, Ghost2Size, Ghost2Blur;
        internal static ConfigEntry<float> Ghost3Strength, Ghost3Size, Ghost3Blur;
        internal static ConfigEntry<float> GhostsHiddenInShadow;
        internal static ConfigEntry<float> GhostSmallLightBoost, RimArcSmallLightBoost;

        internal static ConfigEntry<float> VeilStrength;
        internal static ConfigEntry<float> RimArcStrength;
        internal static ConfigEntry<float> RimArcLength;
        internal static ConfigEntry<float> GhostRimArcLength;
        internal static ConfigEntry<float> RimArcWidth, RimArcReach, GhostRimArcWidth, GhostRimArcReach;
        internal static ConfigEntry<float> LightFloor;

        internal static ConfigEntry<float> LightSteadyTime, LightStrengthNeeded;
        internal static ConfigEntry<float> RimArcStick, GhostRimArcStick, RimArcStickBlur, GhostRimArcStickBlur, RimArcStickStrength, GhostRimArcStickStrength;

        internal const int DustLayers = 7;
        internal static ConfigEntry<float> DustReach;
        internal static ConfigEntry<float> DustVisibility;
        internal static ConfigEntry<float> DustSmallLightBoost;
        internal static ConfigEntry<float>[] DustIrregular = new ConfigEntry<float>[DustLayers];
        internal static ConfigEntry<float>[] DustSize = new ConfigEntry<float>[DustLayers];
        internal static ConfigEntry<float>[] DustBlur = new ConfigEntry<float>[DustLayers];
        internal static ConfigEntry<float>[] DustOpacity = new ConfigEntry<float>[DustLayers];
        internal static ConfigEntry<float>[] DustAmount = new ConfigEntry<float>[DustLayers];

        internal static ConfigEntry<float> GhostRimArc;
        internal static ConfigEntry<bool> SkipLightsWhenDark;
        internal static ConfigEntry<bool> SmoothPictureEdge;

        internal static ConfigEntry<bool> RedDotEnabled;
        internal static ConfigEntry<bool> RedDotLiveFrame;
        internal static ConfigEntry<bool> RedDotKeepAimedFrame, RedDotFrameDepth, RedDotBesideScope;
        internal static ConfigEntry<bool> RedDotOtherSights;
        internal const string BesideScopeKey = "1x Sight Effect In Magnifier Mode";
        internal const string OtherSightsKey = "Effects On Other Sights Of The Gun";

        internal static bool HideFtoLeaks => true;
        internal static ConfigEntry<float> RedDotReticleLight, ScopeReticleLight;
        internal static ConfigEntry<float> RedDotLightLeak;
        internal static ConfigEntry<float> FarLightFade;
        internal const string FarLightFadeKey = "Far Light Fade Distance (m)";

#pragma warning disable CS0649
        internal static ConfigEntry<float> SparkLight, SparkMargin;
        internal static ConfigEntry<bool> LightBeforeDlss;
#pragma warning restore CS0649

        internal static ConfigEntry<float> DistortionPercent, FringePercent, SmearPercent, ShadowPercent,
            RimArcPercent, GhostPercent, GhostSkyPercent, GhostRimArcPercent, DirtPercent;
        internal static readonly string[] StrengthKeys =
        {
            "Strength: Edge Distortion", "Strength: Colour Fringe", "Strength: Edge Smear", "Strength: Eye Box Shadow",
            "Strength: Rim Arcs", "Strength: Light Ghosts", "Strength: Light Ghosts (Skylight)", "Strength: Ghost Rim Arcs", "Strength: Dirt",
        };

        internal static float Scaled(ConfigEntry<float> value, ConfigEntry<float> percent)
        {
            float v = value.Value;
            if (percent == null || percent.Value == 100f) return v;
            v *= Math.Max(percent.Value, 0f) / 100f;
            if (value.Description.AcceptableValues is AcceptableValueRange<float> range)
                v = Math.Min(Math.Max(v, range.MinValue), range.MaxValue);
            return v;
        }

        internal static float DistortionNow => Scaled(Distortion, DistortionPercent);
        internal static float FringeNow => Scaled(Fringe, FringePercent);
        internal static float SmearNow => Scaled(Smear, SmearPercent);
        internal static float ShadowDarknessNow => Scaled(ShadowDarkness, ShadowPercent);
        internal static float RimArcNow => Scaled(RimArcStrength, RimArcPercent);

        private static float GhostOtherPct => GhostPercent == null ? 100f : Math.Max(GhostPercent.Value, 0f);
        private static float GhostSkyPct => GhostSkyPercent == null ? GhostOtherPct : Math.Max(GhostSkyPercent.Value, 0f);
        private static float GhostTopPct => Math.Max(GhostOtherPct, GhostSkyPct);
        internal static bool GhostSkySplit => GhostOtherPct != GhostSkyPct;
        internal static float GhostSkyWeight => GhostTopPct > 0f ? GhostSkyPct / GhostTopPct : 0f;
        internal static float GhostOtherWeight => GhostTopPct > 0f ? GhostOtherPct / GhostTopPct : 0f;
        internal static float Ghost1Now => ScaledBy(GhostStrength, GhostTopPct);
        internal static float Ghost2Now => ScaledBy(Ghost2Strength, GhostTopPct);
        internal static float Ghost3Now => ScaledBy(Ghost3Strength, GhostTopPct);

        internal static float ScaledBy(ConfigEntry<float> value, float percent)
        {
            float v = value.Value;
            if (percent == 100f) return v;
            v *= Math.Max(percent, 0f) / 100f;
            if (value.Description.AcceptableValues is AcceptableValueRange<float> range)
                v = Math.Min(Math.Max(v, range.MinValue), range.MaxValue);
            return v;
        }
        internal static float GhostRimArcNow => Scaled(GhostRimArc, GhostRimArcPercent);
        internal static float DustVisibilityNow => Scaled(DustVisibility, DirtPercent);

        internal const bool Release = true;

        internal static void Bind(ConfigFile config)
        {
            var hidden = new ConfigFile(System.IO.Path.Combine(System.IO.Path.GetTempPath(), Plugin.Guid + ".fixed.cfg"), false) { SaveOnConfigSet = false };

            ConfigFile shown = config;
            config = hidden;
            const string general = "1. General", eye = "2. Eye Box", look = "3. Look", ghost = "5. Light Ghost";
            const string glare = "6. Lens Glare";
            VeilStrength = config.Bind(glare, "Veil Strength", 0.25f,
                Describe("Milky haze over the whole glass while a bright light is in the scope, stronger near the light. 0 = off.", 100, new AcceptableValueRange<float>(0f, 2f)));
            RimArcStrength = config.Bind(glare, "Rim Arc Strength", 0.6f,
                Describe("Thin bright arc on the rim nearest the light. 0 = off.", 70, new AcceptableValueRange<float>(0f, 20f)));
            RimArcLength = config.Bind(glare, "Rim Arc Length", 120f,
                Describe("How far the arc runs around the rim, in degrees. 360 = all the way round.", 60, new AcceptableValueRange<float>(10f, 360f)));

            RimArcSmallLightBoost = config.Bind(glare, "Rim Arc Small Light Boost", 0f,
                Describe("Lets small bright lights (a flashlight further away) make rim arcs, not only big ones. Also used for the ghost's rim arc. 0 = as before (the arc follows the total light near the rim: a small light barely makes one). Higher = a small light counts more by its brightness than its size, up to a set level; lights that already make a stronger arc (big ones) stay the same.", 65, new AcceptableValueRange<float>(0f, 1f)));

            RimArcWidth = config.Bind(glare, "Rim Arc Thickness", 0.016f,
                Describe("How thick the arc is, as a share of the lens radius.", 58, new AcceptableValueRange<float>(0.004f, 0.3f)));
            RimArcReach = config.Bind(glare, "Rim Arc Light Distance", 1f,
                Describe("How close the light must be to the rim before the arc shows, as a share of the lens radius. 1 = anywhere (fades in from the centre), 0.2 = only when the light is near the rim.", 56, new AcceptableValueRange<float>(0.05f, 1f)));

            RimArcStick = config.Bind(glare, "Rim Arc Stickiness", 0.2f,
                Describe("Like water: how close a light must come to the rim (share of the lens radius) before it and the rim arc start reaching for each other and stick together. As bright as the arc. 0 = off.", 54, new AcceptableValueRange<float>(0f, 0.6f)));

            RimArcStickStrength = config.Bind(glare, "Rim Arc Stickiness Strength", 2f,
                Describe("How hard the light and the rim arc pull on each other: higher = fatter bulges that join from further away, with a thicker neck. 0 = they only touch.", 53, new AcceptableValueRange<float>(0f, 6f)));
            RimArcStickBlur = config.Bind(glare, "Rim Arc Stickiness Blur", 0.3f,
                Describe("Softens the edge of the stuck part between the light and the arc. 0 = sharp (still smooth, no saw teeth), 1 = very soft.", 52, new AcceptableValueRange<float>(0f, 1f)));

            const string dust = "8. Dust";
            DustReach = config.Bind(dust, "Dust Light Reach", 0.35f,
                Describe("How close dust must be to a light (or to a light's ghost) to show, as a share of the lens radius. Higher = dust further from the light shows too. All layers.", 100, new AcceptableValueRange<float>(0.02f, 2f)));
            DustVisibility = config.Bind(dust, "Dust Visibility", 1f,
                Describe("How strongly dust shows. The brighter the light, the clearer the dust. 0 = no dust. All layers.", 90, new AcceptableValueRange<float>(0f, 20f)));
            DustSmallLightBoost = config.Bind(dust, "Dust Small Light Boost", 0.5f,
                Describe("Lets small bright lights (a flashlight further away) light the dust, not only big ones. 0 = dust follows the total light nearby (as before: a small light barely shows any dust). Higher = a small light lights the dust more (counted by its brightness more than its size), up to a set level; lights that already light the dust more than that (big ones) stay the same.", 85, new AcceptableValueRange<float>(0f, 1f)));

            float[,] layers =
            {
                { 0.6f, 0.100f, 1.0f, 0.15f, 0.20f },
                { 0.5f, 0.050f, 0.7f, 0.25f, 0.20f },
                { 0.5f, 0.030f, 0.5f, 0.40f, 0.20f },
                { 0.4f, 0.018f, 0.4f, 0.60f, 0.20f },
                { 0.3f, 0.012f, 0.3f, 0.80f, 0.20f },
                { 0.2f, 0.008f, 0.2f, 1.00f, 0.25f },
                { 1.0f, 0.020f, 0.2f, 0.60f, 0.08f },
            };
            for (int i = 0; i < DustLayers; i++)
            {
                string section = "8." + (i + 1) + " Dust Layer " + (i + 1), name = "Dust " + (i + 1) + " ";
                DustIrregular[i] = config.Bind(section, name + "Irregularity", layers[i, 0],
                    Describe("Shape of this layer's specks. 0 = round, 1 = very uneven and stretched.", 100, new AcceptableValueRange<float>(0f, 1f)));
                DustSize[i] = config.Bind(section, name + "Size", layers[i, 1],
                    Describe("Size of this layer's specks, as a share of the lens radius.", 90, new AcceptableValueRange<float>(0.002f, 0.25f)));
                DustBlur[i] = config.Bind(section, name + "Blur", layers[i, 2],
                    Describe("0 = sharp edge, 1 = soft out-of-focus blob.", 80, new AcceptableValueRange<float>(0f, 1f)));
                DustOpacity[i] = config.Bind(section, name + "Opacity", layers[i, 3],
                    Describe("How solid this layer's specks are. 0 = layer off.", 70, new AcceptableValueRange<float>(0f, 1f)));
                DustAmount[i] = config.Bind(section, name + "Amount", layers[i, 4],
                    Describe("How many specks this layer has. 0 = none.", 60, new AcceptableValueRange<float>(0f, 1f)));
            }
            GhostRimArc = config.Bind(ghost, "Ghost Rim Arc Strength", 0.6f,
                Describe("The same thin rim arc as Rim Arc Strength, on the rim next to ghost 1. 0 = off.", 50, new AcceptableValueRange<float>(0f, 20f)));
            GhostRimArcLength = config.Bind(ghost, "Ghost Rim Arc Length", 120f,
                Describe("How far the ghost's arc runs around the rim, in degrees. 360 = all the way round.", 45, new AcceptableValueRange<float>(10f, 360f)));
            GhostRimArcWidth = config.Bind(ghost, "Ghost Rim Arc Thickness", 0.016f,
                Describe("How thick the ghost's arc is, as a share of the lens radius.", 44, new AcceptableValueRange<float>(0.004f, 0.3f)));
            GhostRimArcReach = config.Bind(ghost, "Ghost Rim Arc Ghost Distance", 1f,
                Describe("How close ghost 1 must be to the rim before its arc shows, as a share of the lens radius. 1 = anywhere, 0.2 = only near the rim.", 43, new AcceptableValueRange<float>(0.05f, 1f)));
            GhostRimArcStick = config.Bind(ghost, "Ghost Rim Arc Stickiness", 0.2f,
                Describe("Same as Rim Arc Stickiness, for ghost 1 and its arc. 0 = off.", 42, new AcceptableValueRange<float>(0f, 0.6f)));
            GhostRimArcStickStrength = config.Bind(ghost, "Ghost Rim Arc Stickiness Strength", 2f,
                Describe("Same as Rim Arc Stickiness Strength, for ghost 1 and its arc.", 41, new AcceptableValueRange<float>(0f, 6f)));
            GhostRimArcStickBlur = config.Bind(ghost, "Ghost Rim Arc Stickiness Blur", 0.3f,
                Describe("Softens the edge of the stuck part between ghost 1 and its arc. 0 = sharp, 1 = very soft.", 40, new AcceptableValueRange<float>(0f, 1f)));
            ScopeReticleLight = config.Bind(ghost, "Reticle Light In Effects", 0f,
                Describe("Scopes: how much of the reticle's own light (a lit dot, ring or lines) counts as light for dust, ghosts, glare and rim arcs. 0 = none (no reticle ghosts, the reticle does not light the dust), 1 = all of it (0.1.62 behaviour). Black reticles give no light either way. Red dots have their own in 9. Red Dot / Reflex.", 68, new AcceptableValueRange<float>(0f, 1f)));
            LightFloor = config.Bind(ghost, "Light Minimum Brightness", 1.5f,
                Describe("Absolute brightness something must reach to count as a light (ghosts, dust, glare, tube dashes). Stops the lit reticle and laser from ghosting in dark rooms. Raise if extra reticles show in the dark; lower if real lamps stop making ghosts.", 69, new AcceptableValueRange<float>(0f, 20f)));

            LightSteadyTime = config.Bind(ghost, "Light Steadying Time", 0.2f,
                Describe("How long (seconds) the dirt, ghosts, rim arcs, veil and tube dashes take to follow a light getting brighter or dimmer. Stops them flickering when a small far light flickers (behind the reticle, hand sway). A light coming into view fades its effects in over about this time. 0 = follow every frame (before 0.1.98).", 67, new AcceptableValueRange<float>(0f, 1f)));
            LightStrengthNeeded = config.Bind(ghost, "Light Strength Needed", 0f,
                Describe("How much light must reach the scope for the light effects (dirt, ghosts, rim arcs, veil, tube dashes). It counts brightness and size together, so a light far away (small) needs to be brighter: the sun always counts, a near lamp counts, a far flashlight fades out. Lights just under it fade smoothly. 0 = every light counts (before 0.1.98); higher = only stronger lights.", 66, new AcceptableValueRange<float>(0f, 1f)));
            GhostBlur = config.Bind(ghost, "Light Ghost Blur", 0f,
                Describe("Ghost 1: 0 = sharp, 1 = very blurred.", 85, new AcceptableValueRange<float>(0f, 1f)));
            GhostSmallLightBoost = config.Bind(ghost, "Light Ghost Small Light Boost", 0f,
                Describe("Makes the ghosts of small bright lights (a flashlight further away) brighter so they stand out, not only big lamps' ghosts. All three ghosts. 0 = as before. Higher = brighter ghosts for small lights (up to 16 times at 1); big lights' ghosts stay the same. If faint things such as a lit reticle start to ghost, lower this or raise Light Minimum Brightness.", 84, new AcceptableValueRange<float>(0f, 1f)));
            Ghost2Strength = config.Bind(ghost, "Ghost 2 Strength", 0.15f,
                Describe("Ghost 2 (smaller mirrored copy nearer the centre): brightness. 0 = off.", 40, new AcceptableValueRange<float>(0f, 2f)));
            Ghost2Size = config.Bind(ghost, "Ghost 2 Size", 0.38f,
                Describe("Ghost 2: size, and how far from the centre it lands.", 39, new AcceptableValueRange<float>(0.05f, 1.5f)));
            Ghost2Blur = config.Bind(ghost, "Ghost 2 Blur", 0f,
                Describe("Ghost 2: 0 = sharp, 1 = very blurred.", 38, new AcceptableValueRange<float>(0f, 1f)));
            Ghost3Strength = config.Bind(ghost, "Ghost 3 Strength", 0.09f,
                Describe("Ghost 3 (small upright copy on the light's own side): brightness. 0 = off.", 30, new AcceptableValueRange<float>(0f, 2f)));
            Ghost3Size = config.Bind(ghost, "Ghost 3 Size", 0.16f,
                Describe("Ghost 3: size, and how far from the centre it lands.", 29, new AcceptableValueRange<float>(0.05f, 1.5f)));
            Ghost3Blur = config.Bind(ghost, "Ghost 3 Blur", 0f,
                Describe("Ghost 3: 0 = sharp, 1 = very blurred.", 28, new AcceptableValueRange<float>(0f, 1f)));
            GhostStrength = config.Bind(ghost, "Light Ghost Strength", 0.35f,
                Describe("Ghost 1: brightness of the mirrored ghost a bright light throws on the far side of the lens centre. It moves opposite to the light and bends along the rim. 0 = off.", 100, new AcceptableValueRange<float>(0f, 2f)));
            GhostsHiddenInShadow = config.Bind(ghost, "Ghosts Hidden In Shadow", 1f,
                Describe("How much all ghosts fade where the scope picture is dark: the dark ring when your eye is off centre (this mod's and the game's own). 1 = no ghost inside the dark ring, 0 = ghosts keep their brightness there (as before 0.1.28).", 95, new AcceptableValueRange<float>(0f, 1f)));

            SkylightReflections = config.Bind(ghost, "Skylight Reflections", 1f,
                Describe("How much of the light the sun casts on things (its glint on glass, metal or water, a sunlit wall) follows Strength: Light Ghosts (Skylight) like the sky itself: where the sun reaches (its own shadows), by day. At night only the moon and the sky count as Skylight: a lit spot there is a lamp or a flashlight. Only while the two strengths differ. 0 = only the sky itself counts as Skylight (as 0.1.222), 1 = all sunlit light.", 69, new AcceptableValueRange<float>(0f, 1f)));
            GhostSize = config.Bind(ghost, "Light Ghost Size", 1.25f,
                Describe("Ghost 1: how far out the ghost lands. Higher = it reaches the rim (and starts to bend) sooner.", 90, new AcceptableValueRange<float>(0.6f, 2.5f)));
            GhostFringe = config.Bind(ghost, "Light Ghost Colour Fringe", 0.02f,
                Describe("Yellow-green outer edge and blue-violet inner edge on the ghost.", 80, new AcceptableValueRange<float>(0f, 0.15f)));
            GhostThreshold = config.Bind(ghost, "Light Ghost Threshold", 1.5f,
                Describe("Only things this many times brighter than the scope picture's average make a ghost. Lower = more things ghost.", 70, new AcceptableValueRange<float>(0.3f, 10f)));
            Enabled = config.Bind(general, "Enabled", true,
                Describe("Turn all lens effects on or off.", 100));

            ConfigEntry<float> Strength(int index, string what) => config.Bind(general, StrengthKeys[index], 100f,
                Describe(what + " 100 = as set there, 0 = off.",
                    99 - index, new AcceptableValueRange<float>(0f, 100f)));
            DistortionPercent = Strength(0, "How strongly the picture and reticle bend near the edge, scopes and red dots: percent of Edge Distortion in 3. Look and 9.1 Red Dot: Look.");
            FringePercent = Strength(1, "How strong the red / blue colour separation toward the edge is, scopes and red dots: percent of Colour Fringe in 3. Look and 9.1 Red Dot: Look.");
            SmearPercent = Strength(2, "How strong the light streaks / blur toward the edge are, scopes and red dots: percent of Edge Smear in 3. Look and 9.1 Red Dot: Look.");
            ShadowPercent = Strength(3, "How dark the eye-box shadow gets when your eye is off centre (scopes only): percent of Shadow Darkness in 3. Look.");
            RimArcPercent = Strength(4, "How bright the thin rim arcs next to a light are, scopes and red dots: percent of Rim Arc Strength in 6. Lens Glare and 9.3 Red Dot: Lens Glare.");
            GhostPercent = Strength(5, "How bright the light ghosts of every light that is not in the sky are (lamps, flashlights, fires, sparks; all three ghosts; the ghost's rim arc dims with them), scopes and red dots: percent of Light Ghost Strength, Ghost 2 Strength and Ghost 3 Strength in 5. Light Ghost and 9.2 Red Dot: Light Ghost. Light from the sky has its own: Strength: Light Ghosts (Skylight).");

            GhostSkyPercent = Strength(6, "How bright the light ghosts of light from the sky are (sun, moon, stars; all three ghosts; the ghost's rim arc dims with them), scopes and red dots: percent of the same ghost strengths as Strength: Light Ghosts. The sky is told apart by Far Light Fade's distances (where nothing but the sky is drawn); while those are missing every light uses Strength: Light Ghosts.");
            GhostRimArcPercent = Strength(7, "How bright the rim arc next to ghost 1 is, scopes and red dots: percent of Ghost Rim Arc Strength in 5. Light Ghost and 9.2 Red Dot: Light Ghost.");
            DirtPercent = Strength(8, "How strongly the lit dirt shows, scopes and red dots: percent of Dust Visibility in 8. Dust and 9.4 Red Dot: Dust.");
            SkipDigital = config.Bind(general, "Skip Night Vision And Thermal Scopes", true,
                Describe("Leave scopes and sights that show an electronic picture (night vision, thermal) untouched, including a night vision / thermal clip-on used alone. A clip-on in front of another scope follows Skip Night Vision / Thermal Clip-Ons instead.", 80));

            SkipDigitalClipOn = config.Bind(general, SkipDigitalClipOnKey, false,
                Describe("Only for a night vision / thermal clip-on (e.g. SkeetIR from MakeMagnifierGreatAgain) mounted in front of another scope, while the clip-on is in use. Off: the scope behind keeps its effects. On: no effects then, like a thermal scope.", 79));
            ReticleCover = config.Bind(general, ReticleCoverKey, true,
                Describe("On: a rear sight, any other part of the gun, the sight's own housing or a hand between your eye and the glass of a red dot / reflex sight hides the reticle where it covers it, as in the real world. Off: the reticle shows through them, as the game draws it.", 78));

            FarLightFade = config.Bind(general, FarLightFadeKey, 12f,
                Describe("How far away (metres) a light still gives its full rim arcs, ghosts and lit dirt, on scopes and red dots. Further away they fade out evenly and are gone at twice this distance (12: full up to 12 m, half at 18 m, none from 24 m). The sky (sun, moon) always counts. The light itself is never dimmed.", 72, new AcceptableValueRange<float>(10f, 100f)));

            SparkLight = hidden.Bind(general, "Bullet Spark Light", 0.35f,
                Describe("How much the light of bullet sparks and flashes (the game's impact effect particles, HollywoodFX's included: sparks, impact flashes, tracer and burning bits) counts for the ghosts, veil, lit dirt, rim arcs and tube dashes, on scopes and red dots. Each spark is followed until it dies; the short light each hit switches on (lighting the wall it hit) counts the same way while it shines. On scopes the game's own muzzle flash light is also turned down this much in the scope picture (0 = off there, as with HollywoodFX, which replaces it). 0 = none of it, 1 = like any other light (off). The scale follows Small Light Boost, which makes even a little spark light count fully: with the boosts at 1 the share used is this value to the 4th power (0.35 = 1.5 %, 0.5 = 6 %, 0.75 = 32 %), with them at 0 it is this value as it is. Lamps keep their effects. The sparks themselves always show.", 71, new AcceptableValueRange<float>(0f, 1f)));

            ObjectiveMm = config.Bind(eye, "Objective Diameter (mm)", 24f,
                Describe("Front lens size. With the current zoom it sets the exit pupil: higher zoom = smaller eye box.", 100, new AcceptableValueRange<float>(5f, 80f)));
            EyeBoxScale = config.Bind(eye, "Eye Box Scale", 1.5f,
                Describe("How forgiving eye position is. Lower = the scope blacks out sooner when your eye is off centre.", 90, new AcceptableValueRange<float>(0.1f, 10f)));
            Compensate = config.Bind(eye, "Ignore Steady Offset", true,
                Describe("Slowly cancels a constant eye offset so a steady aim is clear; movement, sway and raising the gun still show the shadow.", 80));

            Distortion = config.Bind(look, "Edge Distortion", 0.25f,
                Describe("How much the picture and reticle bend near the edge of the visible circle. This follows your eye (the reticle stays near its centre, so it hardly bends); see Rim Distortion for a band fixed to the lens rim.", 100, new AcceptableValueRange<float>(0f, 1.5f)));
            EdgeFollowsShadow = config.Bind(look, "Edge Distortion Follows Game Shadow", 1f,
                Describe("1 = Edge Distortion is strongest right at the edge of the game's own dark scope shadow and pulls toward the open part, so a reticle coming out at that edge is pulled like the scenery next to it. 0 = the old Edge Distortion (centred by Edge Distortion Lens Anchor). In between = a mix. Costs two extra lens draws per frame while > 0.", 100, new AcceptableValueRange<float>(0f, 1f)));
            ShadowPull = config.Bind(look, "Game Shadow Pull", 0.3f,
                Describe("How hard the picture (reticle too) is pulled in toward the open part at the game's shadow edge, when Edge Distortion follows the game shadow. Multiplies Edge Distortion. The darker a point, the stronger the pull.", 100, new AcceptableValueRange<float>(0f, 1f)));
            EdgeDistortionAnchor = config.Bind(look, "Edge Distortion Lens Anchor", 0f,
                Describe("Where Edge Distortion is centred. 0 = on your eye (as before: the reticle, which sits where you look, hardly bends). 1 = on the lens centre, so anything near the lens rim, the reticle too while raising the gun, is pulled in toward the middle. In between = in between.", 99, new AcceptableValueRange<float>(0f, 1f)));
            RimDistortion = config.Bind(look, "Rim Distortion", 0.5f,
                Describe("Magnifies the picture (reticle, scene, lights, ghosts) more and more toward the lens rim, in a band fixed to the rim wherever your eye is (at the rim: 1 + 3 x this). Unlike Edge Distortion it does not follow the eye, so a reticle coming in from the rim while raising the gun bends too. 0 = off.", 98, new AcceptableValueRange<float>(0f, 30f)));
            RimDistortionWidth = config.Bind(look, "Rim Distortion Width", 0.2f,
                Describe("How wide the rim band is, as a share of the lens radius.", 97, new AcceptableValueRange<float>(0.02f, 0.8f)));
            RimDistortionStrongerOnly = config.Bind(look, "Rim Distortion: Use Stronger Only", true,
                Describe("On = no doubling: where Edge Distortion is already bending the picture (its edge, which is the rim when your eye is lined up), Rim Distortion gives way. Off = add them together.", 96));
            Fringe = config.Bind(look, "Colour Fringe", 0.015f,
                Describe("Red/blue colour separation toward the edge.", 90, new AcceptableValueRange<float>(0f, 0.1f)));
            Smear = config.Bind(look, "Edge Smear", 0.05f,
                Describe("Light streaks/blur toward the edge.", 80, new AcceptableValueRange<float>(0f, 0.3f)));
            ShadowSoftness = config.Bind(look, "Shadow Softness", 0.12f,
                Describe("Width of the soft edge of the eye-box shadow.", 70, new AcceptableValueRange<float>(0.02f, 0.6f)));
            ShadowDarkness = config.Bind(look, "Shadow Darkness", 0.95f,
                Describe("How dark the part outside the eye box gets.", 60, new AcceptableValueRange<float>(0f, 1f)));
            LightEdgeBrightness = config.Bind(look, "Light Edge Brightness", 1f,
                Describe("How much bright lights and their ghosts keep their brightness near the lens edge, where the eye-box shadow darkens the picture. 1 = full brightness, 0 = darken like the rest.", 45, new AcceptableValueRange<float>(0f, 1f)));
            LightEdgeBlur = config.Bind(look, "Light Edge Blur", 0.5f,
                Describe("How much bright lights and their ghosts blur as they get near the lens edge. 0 = stay sharp.", 44, new AcceptableValueRange<float>(0f, 1f)));
            RimGlow = config.Bind(look, "Rim Glow", 0.6f,
                Describe("Coloured ring of light on the edge of the visible circle.", 50, new AcceptableValueRange<float>(0f, 3f)));

            SkipLightsWhenDark = config.Bind(general, "Skip Light Effects With No Light", true,
                Describe("On (recommended): while the scope or red dot shows no bright light, the light effects (ghosts, rim arcs, veil, lit dirt) are not drawn at all, which saves graphics card time. When a light comes into view they fade in within a moment. Distortion, colour fringe, smear and shadow always draw. Off = always draw the light effects." + No500Check, 75));

            const string redDot = "9. Red Dot / Reflex";

            RedDotEnabled = hidden.Bind(redDot, "Red Dot Effects", true, Describe("", 100));
            RedDotLiveFrame = hidden.Bind(redDot, "Frame Follows The View", true, Describe("", 80));
            RedDotKeepAimedFrame = hidden.Bind(redDot, "Frame Keeps Aimed Shape", true, Describe("", 79));
            RedDotFrameDepth = hidden.Bind(redDot, "Frame Follows Housing Depth", true, Describe("", 78));
            RedDotReticleLight = hidden.Bind(redDot, "Reticle Light In Effects", 0f, Describe("", 70, new AcceptableValueRange<float>(0f, 1f)));
            RedDotBesideScope = hidden.Bind(redDot, BesideScopeKey, true, Describe("", 75));
            RedDotOtherSights = hidden.Bind(redDot, OtherSightsKey, true, Describe("", 74));
            RedDotLightLeak = hidden.Bind(redDot, "Light Leak Past Frame", 0.25f, Describe("", 69, new AcceptableValueRange<float>(0f, 0.3f)));
            BindRedDotCopies(config);
            ReleaseMenu.Bind(shown, hidden);
        }

        private static readonly string[] RedDotFields =
        {
            nameof(Distortion), nameof(Fringe), nameof(Smear), nameof(LightEdgeBrightness), nameof(LightEdgeBlur),
            nameof(RimDistortion), nameof(RimDistortionWidth), nameof(EdgeDistortionAnchor), nameof(RimDistortionStrongerOnly),
            nameof(GhostStrength), nameof(GhostSize), nameof(GhostFringe), nameof(GhostThreshold), nameof(GhostBlur),
            nameof(Ghost2Strength), nameof(Ghost2Size), nameof(Ghost2Blur), nameof(Ghost3Strength), nameof(Ghost3Size), nameof(Ghost3Blur),
            nameof(GhostSmallLightBoost), nameof(GhostRimArc), nameof(GhostRimArcLength), nameof(GhostRimArcWidth), nameof(GhostRimArcReach),
            nameof(GhostRimArcStick), nameof(GhostRimArcStickStrength), nameof(GhostRimArcStickBlur), nameof(LightFloor), nameof(LightSteadyTime), nameof(LightStrengthNeeded),
            nameof(VeilStrength), nameof(RimArcStrength), nameof(RimArcLength), nameof(RimArcSmallLightBoost), nameof(RimArcWidth),
            nameof(RimArcReach), nameof(RimArcStick), nameof(RimArcStickStrength), nameof(RimArcStickBlur),
            nameof(DustReach), nameof(DustVisibility), nameof(DustSmallLightBoost),
            nameof(DustIrregular), nameof(DustSize), nameof(DustBlur), nameof(DustOpacity), nameof(DustAmount),
        };
        private static readonly Dictionary<FieldInfo, object> scopeEntries = new Dictionary<FieldInfo, object>();
        private static readonly Dictionary<FieldInfo, object> dotEntries = new Dictionary<FieldInfo, object>();
        internal static bool RedDotActive { get; private set; }

        private static string RedDotSection(string scopeSection)
        {
            if (scopeSection == "3. Look") return "9.1 Red Dot: Look";
            if (scopeSection == "5. Light Ghost") return "9.2 Red Dot: Light Ghost";
            if (scopeSection == "6. Lens Glare") return "9.3 Red Dot: Lens Glare";
            if (scopeSection == "8. Dust") return "9.4 Red Dot: Dust";
            if (scopeSection.StartsWith("8.", StringComparison.Ordinal)) return "9.4." + scopeSection.Substring(2).Replace("Dust Layer", "Red Dot: Dust Layer");
            return "9. Red Dot / Reflex";
        }

        private static ConfigEntryBase CopyForRedDot(ConfigFile config, ConfigEntryBase entry)
        {
            string section = RedDotSection(entry.Definition.Section);
            var description = new ConfigDescription(entry.Description.Description + " (Red dot / reflex sights.)",
                entry.Description.AcceptableValues, entry.Description.Tags);
            if (entry is ConfigEntry<float> number) return config.Bind(section, entry.Definition.Key, number.Value, description);
            if (entry is ConfigEntry<bool> flag) return config.Bind(section, entry.Definition.Key, flag.Value, description);
            throw new InvalidOperationException("no red dot copy for " + entry.Definition.Key);
        }

        private static void BindRedDotCopies(ConfigFile config)
        {
            foreach (string name in RedDotFields)
            {
                FieldInfo field = typeof(Settings).GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
                object scope = field.GetValue(null);
                scopeEntries[field] = scope;
                if (scope is ConfigEntry<float>[] layers)
                {
                    var copies = new ConfigEntry<float>[layers.Length];
                    for (int i = 0; i < layers.Length; i++) copies[i] = (ConfigEntry<float>)CopyForRedDot(config, layers[i]);
                    dotEntries[field] = copies;
                }
                else dotEntries[field] = CopyForRedDot(config, (ConfigEntryBase)scope);
            }
        }

        private static FieldInfo[] swapFields;
        private static object[] swapScope, swapDot;
        private static Action<object>[] swapSetters;

        private static void BuildSwap()
        {
            swapFields = new FieldInfo[scopeEntries.Count];
            swapScope = new object[swapFields.Length];
            swapDot = new object[swapFields.Length];
            swapSetters = new Action<object>[swapFields.Length];
            int i = 0;
            foreach (var pair in scopeEntries)
            {
                swapFields[i] = pair.Key;
                swapScope[i] = pair.Value;
                swapDot[i] = dotEntries[pair.Key];
                swapSetters[i] = Setter(pair.Key);
                i++;
            }
        }

        private static Action<object> Setter(FieldInfo field)
        {
            try
            {
                ParameterExpression value = Expression.Parameter(typeof(object), "value");
                Action<object> set = Expression.Lambda<Action<object>>(
                    Expression.Block(typeof(void), Expression.Assign(Expression.Field(null, field), Expression.Convert(value, field.FieldType))), value).Compile();
                set(field.GetValue(null));
                return set;
            }
            catch (Exception) { return null; }
        }

        internal static void UseRedDot(bool on)
        {
            if (on == RedDotActive) return;
            RedDotActive = on;
            if (swapFields == null) BuildSwap();
            object[] values = on ? swapDot : swapScope;
            for (int i = 0; i < swapFields.Length; i++)
            {
                if (swapSetters[i] != null) swapSetters[i](values[i]);
                else swapFields[i].SetValue(null, values[i]);
            }
        }

        private const string No500Check = " SPT 5.0: no effect, the game cannot do this check; the light effects always draw.";

        private static ConfigDescription Describe(string text, int order, AcceptableValueBase range = null)
        {
            return new ConfigDescription(text, range, new ConfigurationManagerAttributes { Order = order });
        }
    }

    internal sealed class ConfigurationManagerAttributes
    {
        public int? Order;

#pragma warning disable CS0649
        public bool? IsAdvanced;
#pragma warning restore CS0649
    }
}
