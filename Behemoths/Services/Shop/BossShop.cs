using System;
using System.Collections.Generic;
using Behemoths.Configuration;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// Opens the boss shop before a boss level and pays the crew's share in after every level. The
    /// books are the run's own stats, so they save, load and reset with the run.
    /// </summary>
    internal static class BossShop
    {
        // What the crew broke on this level. Goes on the books when the level is done, because
        // that is when the game saves.
        private static float broken;

        private static int LevelNumber => RunManager.instance.levelsCompleted + 1;

        private static bool Open => PluginConfig.Enabled.Value && PluginConfig.BossShop.Value;

        public static ShopReceipt Visit()
        {
            if (!Open) return ShopReceipt.Empty;

            var ledger = new ShopLedger(StatsManager.instance.runStats);
            List<Owned> owned = ledger.Visit(LevelNumber, PluginConfig.ShopIncome.Value, Customers(),
                () => UnityEngine.Random.Range(1, int.MaxValue), out int crewDollars);
            Plugin.LogInfo($"[Shop] level {LevelNumber}: {owned.Count} kinds of stuff owned, ${ledger.Wallet(LevelNumber, PluginConfig.ShopIncome.Value)}K left");
            return new ShopReceipt(crewDollars, owned);
        }

        /// <summary>
        /// Every monster this run can throw at you, from the game's own lists. Not the ones picked
        /// for this level: the screen would give them away.
        /// </summary>
        private static List<Kind> Customers()
        {
            var customers = new List<Kind>();
            EnemyDirector director = EnemyDirector.instance;
            int runsPlayed = DataDirector.instance.SettingValueFetch(DataDirector.Setting.RunsPlayed);
            foreach (List<EnemySetup> list in new[] { director.enemiesDifficulty1, director.enemiesDifficulty2, director.enemiesDifficulty3 })
                foreach (EnemySetup setup in list)
                {
                    if (setup == null || runsPlayed < setup.runsPlayed) continue;
                    foreach (PrefabRef prefab in setup.spawnObjects)
                    {
                        Kind? kind = ByPrefab(prefab.PrefabName);
                        if (kind != null && !customers.Contains(kind)) customers.Add(kind);
                    }
                }
            return customers;
        }

        // Prefabs are called "Enemy - Slow Walker" where the class is EnemySlowWalker.
        private static Kind? ByPrefab(string? prefabName)
        {
            if (string.IsNullOrEmpty(prefabName)) return null;
            string flat = prefabName!.Replace(" ", "").Replace("-", "");
            foreach (Kind kind in ShopStock.Kinds)
                if (string.Equals(flat, "Enemy" + kind.Id, StringComparison.OrdinalIgnoreCase)) return kind;
            return null;
        }

        public static void CrewBroke(float dollars)
        {
            if (dollars > 0f) broken += dollars;
        }

        /// <summary>The level is done. Whatever is still lying around counts as forgotten.</summary>
        public static void PayDay()
        {
            float lost = broken;
            broken = 0f;
            if (!Open) return;

            float leftBehind = 0f;
            foreach (ValuableObject valuable in UnityEngine.Object.FindObjectsOfType<ValuableObject>())
                if (valuable.dollarValueSet) leftBehind += valuable.dollarValueCurrent;

            int cut = new ShopLedger(StatsManager.instance.runStats).CrewPays(LevelNumber, lost, leftBehind, PluginConfig.ShopIncome.Value);
            Plugin.LogInfo($"[Shop] crew broke ${lost:0} and left ${leftBehind:0}, bosses got ${cut}");
        }

        public static void ForgetLevel() => broken = 0f;
    }
}
