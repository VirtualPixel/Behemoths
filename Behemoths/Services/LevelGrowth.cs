using System;

namespace Behemoths.Services
{
    /// <summary>
    /// How much a boss level's numbers grow the deeper the run goes. Cash climbs in a straight
    /// line. Health and damage never stop either but flatten out, because a boss that takes ten
    /// minutes to shoot is boring, not scary. No Unity types in here, so the tests can run it without the game.
    /// </summary>
    internal static class LevelGrowth
    {
        // The game keeps health and the haul in ints. These stay far enough under the limit
        // that a level full of maxed out loot still adds up.
        private const int MaxHealth = 1_000_000_000;
        private const float MaxValue = 10_000_000f;

        private const double FlattensAfter = 10d;

        public static float At(int levelsPast, float percentPerLevel) =>
            1f + Math.Max(0, levelsPast) * Math.Max(0f, percentPerLevel) / 100f;

        /// <summary>
        /// Starts out as steep as At, then every level adds a little less than the one before.
        /// </summary>
        public static float Flattening(int levelsPast, float percentPerLevel) =>
            1f + (float)(FlattensAfter * Math.Log(1d + Math.Max(0, levelsPast) / FlattensAfter)) * Math.Max(0f, percentPerLevel) / 100f;

        /// <summary>
        /// Closes in on 100 as the damage grows but never gets there, so a hit you would
        /// survive at full health is still survivable. 100 means the host turned the cap off.
        /// </summary>
        public static float HitCap(float percent, float growth) =>
            percent >= 100f ? 100f : 100f - (100f - percent) / Math.Max(1f, growth);

        public static int Hit(int damage, float multiplier, int maxHealth, float hitCap)
        {
            if (damage <= 0 || multiplier <= 1f) return damage;

            int boosted = (int)Math.Min(Math.Round((double)damage * multiplier), MaxHealth);
            if (hitCap >= 100f) return boosted;
            // Rounded down, so the last few percent never round up to a full health bar.
            int cap = (int)(maxHealth * (double)hitCap / 100d);
            return Math.Min(boosted, Math.Max(damage, cap));
        }

        public static int Health(int vanilla, float multiplier) =>
            (int)Math.Max(1d, Math.Min(Math.Round(vanilla * (double)Math.Max(1f, multiplier)), MaxHealth));

        public static float Value(float vanilla, float multiplier) =>
            (float)Math.Max(vanilla, Math.Min(Math.Round((double)vanilla * multiplier), MaxValue));
    }
}
