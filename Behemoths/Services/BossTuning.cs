using System.Collections.Generic;
using Behemoths.Configuration;
using Behemoths.Services.Shop;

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
        public readonly float HitCap;
        public readonly ShopReceipt Shop;

        private BossTuning(float size, float health, float damage, float orbValue, float valuableValue, float hitCap, ShopReceipt shop)
        {
            Size = size;
            Health = health;
            Damage = damage;
            OrbValue = orbValue;
            ValuableValue = valuableValue;
            HitCap = hitCap;
            Shop = shop;
        }

        /// <summary>A level that was never rolled: every number sits at vanilla.</summary>
        public static BossTuning Vanilla => new(1f, 1f, 1f, 1f, 1f, 100f, ShopReceipt.Empty);

        /// <summary>
        /// The configured numbers, grown for how deep the run is. The first level that can be a
        /// boss level gets them as they are. Size stays put, it has doorways to fit through.
        /// </summary>
        public static BossTuning FromConfig(int levelNumber, ShopReceipt shop)
        {
            int past = levelNumber - PluginConfig.EarliestLevel.Value;
            float damageGrowth = LevelGrowth.Flattening(past, PluginConfig.DamagePerLevel.Value);
            float valueGrowth = LevelGrowth.At(past, PluginConfig.ValuePerLevel.Value);
            return new BossTuning(
                PluginConfig.BossSizeMultiplier.Value,
                PluginConfig.BossHealthMultiplier.Value * LevelGrowth.Flattening(past, PluginConfig.HealthPerLevel.Value),
                PluginConfig.BossDamageMultiplier.Value * damageGrowth,
                PluginConfig.OrbValueMultiplier.Value * valueGrowth,
                PluginConfig.ValuableValueMultiplier.Value * valueGrowth,
                LevelGrowth.HitCap(PluginConfig.BossHitCap.Value, damageGrowth),
                shop);
        }

        // Everything from here on is the shop's.
        private const int ShopStart = 6;

        public float[] Pack()
        {
            var numbers = new List<float> { Size, Health, Damage, OrbValue, ValuableValue, HitCap };
            Shop.Pack(numbers);
            return numbers.ToArray();
        }

        /// <summary>
        /// Read what the host sent. Length-guarded, so a host on a build that carries one more
        /// number still lands on a client that does not know about it, and the other way round.
        /// </summary>
        public static BossTuning Unpack(float[] numbers) => new(
            Read(numbers, 0), Read(numbers, 1), Read(numbers, 2), Read(numbers, 3), Read(numbers, 4),
            Read(numbers, 5, PluginConfig.BossHitCap.Value), ShopReceipt.Unpack(numbers, ShopStart));

        private static float Read(float[] numbers, int index, float missing = 1f) =>
            numbers != null && numbers.Length > index ? numbers[index] : missing;
    }
}
