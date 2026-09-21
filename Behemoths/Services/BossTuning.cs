using Behemoths.Configuration;

namespace Behemoths.Services
{
    /// <summary>
    /// The numbers a boss level was rolled at. The host reads them from its own config and
    /// sends them out with the level, so the boss screen and the tremors on every other
    /// machine quote the host's settings instead of whatever that player has in their file.
    /// </summary>
    internal readonly struct BossTuning
    {
        public readonly float Size;
        public readonly float Health;
        public readonly float Damage;
        public readonly float OrbValue;
        public readonly float ValuableValue;

        private BossTuning(float size, float health, float damage, float orbValue, float valuableValue)
        {
            Size = size;
            Health = health;
            Damage = damage;
            OrbValue = orbValue;
            ValuableValue = valuableValue;
        }

        /// <summary>A level that was never rolled: every number sits at vanilla.</summary>
        public static BossTuning Vanilla => new(1f, 1f, 1f, 1f, 1f);

        public static BossTuning FromConfig() => new(
            PluginConfig.BossSizeMultiplier.Value,
            PluginConfig.BossHealthMultiplier.Value,
            PluginConfig.BossDamageMultiplier.Value,
            PluginConfig.OrbValueMultiplier.Value,
            PluginConfig.ValuableValueMultiplier.Value);

        public float[] Pack() => new[] { Size, Health, Damage, OrbValue, ValuableValue };

        /// <summary>
        /// Read what the host sent. Length-guarded, so a host on a build that carries one more
        /// number still lands on a client that does not know about it, and the other way round.
        /// </summary>
        public static BossTuning Unpack(float[] numbers) => new(
            Read(numbers, 0), Read(numbers, 1), Read(numbers, 2), Read(numbers, 3), Read(numbers, 4));

        private static float Read(float[] numbers, int index) =>
            numbers != null && numbers.Length > index ? numbers[index] : 1f;
    }
}
