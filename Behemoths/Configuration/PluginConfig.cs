using BepInEx.Configuration;

namespace Behemoths.Configuration
{
    public enum VerbosityLevel
    {
        Off = 0,
        Debug = 1,
        Verbose = 2
    }

    /// <summary>
    /// Player-facing settings. The host's config rules the run, since every boss decision is
    /// made on the host. Ranges are declared so REPOConfig draws sliders. The everyday knobs
    /// sit in the first sections; the body caps and orb physics live under Tuning.
    /// </summary>
    internal static class PluginConfig
    {
        // General
        public static ConfigEntry<bool> Enabled = null!;
        public static ConfigEntry<bool> AnnounceBossLevel = null!;
        public static ConfigEntry<VerbosityLevel> LoggingLevel = null!;

        // Boss Levels
        public static ConfigEntry<float> BaseChance = null!;
        public static ConfigEntry<float> MaxChance = null!;
        public static ConfigEntry<int> CooldownLevels = null!;
        public static ConfigEntry<int> EarliestLevel = null!;
        public static ConfigEntry<bool> MoonLevelsOnly = null!;

        // Boss Monsters
        public static ConfigEntry<float> BossSizeMultiplier = null!;
        public static ConfigEntry<float> BossHealthMultiplier = null!;
        public static ConfigEntry<float> BossDamageMultiplier = null!;
        public static ConfigEntry<float> BossDamageResistance = null!;
        public static ConfigEntry<float> BossHitCap = null!;
        public static ConfigEntry<bool> BossTremors = null!;

        // Boss Loot
        public static ConfigEntry<float> OrbValueMultiplier = null!;
        public static ConfigEntry<float> ValuableValueMultiplier = null!;
        public static ConfigEntry<bool> OrbGlow = null!;

        // Map Odds
        public static ConfigEntry<float> MapManor = null!;
        public static ConfigEntry<float> MapArctic = null!;
        public static ConfigEntry<float> MapWizard = null!;
        public static ConfigEntry<float> MapMuseum = null!;
        public static ConfigEntry<float> MapOther = null!;

        // Tuning
        public static ConfigEntry<float> BossColliderCap = null!;
        public static ConfigEntry<float> BossHeightCap = null!;
        public static ConfigEntry<float> BossWidthCap = null!;
        public static ConfigEntry<float> OrbSizeMultiplier = null!;
        public static ConfigEntry<float> OrbWeightMultiplier = null!;
        public static ConfigEntry<float> OrbDurability = null!;

        public static void Init(ConfigFile config)
        {
            Enabled = config.Bind("General", "Enabled", true,
                "Turns boss levels on or off.");

            AnnounceBossLevel = config.Bind("General", "AnnounceBossLevel", true,
                "Shows BOSS LEVEL on the game's moon-phase screen once the level loads, with this level's numbers. Everyone running the mod sees it, reading the host's numbers. On a level a new moon starts, the boss lines are added under the moon's own.");

            LoggingLevel = config.Bind("General", "LogLevel", VerbosityLevel.Off,
                "Off logs a few lines per level: the boss roll, the loot boost and the popup. Debug adds every Behemoth, hit and orb. Verbose logs everything.");

            BaseChance = config.Bind("Boss Levels", "BaseChance", 10f,
                new ConfigDescription(
                    "Percent chance a level is a boss level at the start of a run. It climbs toward MaxChance along the game's difficulty curve.",
                    new AcceptableValueRange<float>(0f, 100f)));

            MaxChance = config.Bind("Boss Levels", "MaxChance", 60f,
                new ConfigDescription(
                    "Percent chance from level 10 on. If it is lower than BaseChance, BaseChance wins. A chance of 100 means every eligible level, on any map whose odds are above 0.",
                    new AcceptableValueRange<float>(0f, 100f)));

            CooldownLevels = config.Bind("Boss Levels", "CooldownLevels", 3,
                new ConfigDescription(
                    "Normal levels that must pass after a boss level before another can roll. 0 allows back to back. Saved with the run.",
                    new AcceptableValueRange<int>(0, 20)));

            EarliestLevel = config.Bind("Boss Levels", "EarliestLevel", 3,
                new ConfigDescription(
                    "First level that can be a boss level. The game holds its nastier monsters back for the first two levels too.",
                    new AcceptableValueRange<int>(1, 50)));

            MoonLevelsOnly = config.Bind("Boss Levels", "MoonLevelsOnly", false,
                "Boss levels land on every level a new moon phase starts (5, 10, 15, 20, then every 5th) and nowhere else. The chance and the cooldown are skipped, EarliestLevel and a map's 0 odds still hold.");

            BossSizeMultiplier = config.Bind("Boss Monsters", "SizeMultiplier", 1.4f,
                new ConfigDescription(
                    "How much bigger a Behemoth is. Its body grows wider with it but stays door height, so it can still follow you through the building. Players need ScalerCore to see the size.",
                    new AcceptableValueRange<float>(1f, 4f)));

            BossHealthMultiplier = config.Bind("Boss Monsters", "HealthMultiplier", 3f,
                new ConfigDescription(
                    "Health compared to a normal monster of the same kind. The Tick keeps its normal health.",
                    new AcceptableValueRange<float>(1f, 20f)));

            BossDamageMultiplier = config.Bind("Boss Monsters", "DamageMultiplier", 2f,
                new ConfigDescription(
                    "How much harder a Behemoth hits. Applies to every player, with or without the mod.",
                    new AcceptableValueRange<float>(1f, 10f)));

            BossDamageResistance = config.Bind("Boss Monsters", "DamageResistance", 0.5f,
                new ConfigDescription(
                    "Share of incoming damage a Behemoth ignores, on top of its extra health. 0.5 takes half damage, 0 turns it off.",
                    new AcceptableValueRange<float>(0f, 0.9f)));

            BossHitCap = config.Bind("Boss Monsters", "HitCap", 75f,
                new ConfigDescription(
                    "The most one boosted hit can take, as a percent of a player's max health, unless the normal hit already took more. 100 turns the cap off.",
                    new AcceptableValueRange<float>(10f, 100f)));

            BossTremors = config.Bind("Boss Monsters", "Tremors", true,
                "Shakes your camera when a Behemoth moves nearby. Your own setting, not the host's.");

            OrbValueMultiplier = config.Bind("Boss Loot", "OrbValueMultiplier", 2.5f,
                new ConfigDescription(
                    "Cash value of the orb a Behemoth drops, compared to a normal orb. Every player gets it.",
                    new AcceptableValueRange<float>(1f, 10f)));

            ValuableValueMultiplier = config.Bind("Boss Loot", "ValuableMultiplier", 1.5f,
                new ConfigDescription(
                    "Cash value of every other valuable on a boss level. The extraction goal does not go up, so the extra is profit.",
                    new AcceptableValueRange<float>(1f, 5f)));

            OrbGlow = config.Bind("Boss Loot", "OrbGlow", true,
                "Amber glow on Behemoth orbs. Your own setting, not the host's.");

            MapManor = config.Bind("Map Odds", "Manor", 1f,
                new ConfigDescription(
                    "Multiplier on the boss-level chance at Headman Manor. 0 means never.",
                    new AcceptableValueRange<float>(0f, 3f)));

            MapArctic = config.Bind("Map Odds", "Arctic", 0.75f,
                new ConfigDescription(
                    "Multiplier on the chance at McJannek Station. Lower by default, the corridors are tight.",
                    new AcceptableValueRange<float>(0f, 3f)));

            MapWizard = config.Bind("Map Odds", "Wizard", 1.25f,
                new ConfigDescription(
                    "Multiplier on the chance at Swiftbroom Academy. Higher by default, the halls are big.",
                    new AcceptableValueRange<float>(0f, 3f)));

            MapMuseum = config.Bind("Map Odds", "Museum", 1.25f,
                new ConfigDescription(
                    "Multiplier on the chance at the Museum of Human Art. Higher by default, the galleries are open.",
                    new AcceptableValueRange<float>(0f, 3f)));

            MapOther = config.Bind("Map Odds", "OtherMaps", 1f,
                new ConfigDescription(
                    "Multiplier on the chance on any other map, modded ones included.",
                    new AcceptableValueRange<float>(0f, 3f)));

            BossColliderCap = config.Bind("Tuning", "ColliderCap", 0f,
                new ConfigDescription(
                    "Holds the whole body (hitbox, grab body, reach) at this multiple of vanilla while the look keeps growing. 0 lets the body follow SizeMultiplier.",
                    new AcceptableValueRange<float>(0f, 4f)));

            BossHeightCap = config.Bind("Tuning", "HeightCap", 1f,
                new ConfigDescription(
                    "How tall the body may get, as a multiple of vanilla. 1 keeps door height. 0 lets it grow as tall as it looks, and a big one gets stuck in doorways.",
                    new AcceptableValueRange<float>(0f, 4f)));

            BossWidthCap = config.Bind("Tuning", "WidthCap", 0f,
                new ConfigDescription(
                    "How wide the body may get, as a multiple of vanilla. 0 follows the look. Try 1.5 if a map's doorways give wide Behemoths trouble.",
                    new AcceptableValueRange<float>(0f, 4f)));

            OrbSizeMultiplier = config.Bind("Tuning", "OrbSizeMultiplier", 2f,
                new ConfigDescription(
                    "How big a Behemoth orb is. Players need ScalerCore to see the size.",
                    new AcceptableValueRange<float>(1f, 6f)));

            OrbWeightMultiplier = config.Bind("Tuning", "OrbWeightMultiplier", 2.5f,
                new ConfigDescription(
                    "How heavy a Behemoth orb is, set apart from its size.",
                    new AcceptableValueRange<float>(1f, 20f)));

            OrbDurability = config.Bind("Tuning", "OrbDurability", 5f,
                new ConfigDescription(
                    "How much knocking around a Behemoth orb takes before it loses value. 5 is about five times a normal valuable, 1 is normal.",
                    new AcceptableValueRange<float>(1f, 20f)));
        }
    }
}
