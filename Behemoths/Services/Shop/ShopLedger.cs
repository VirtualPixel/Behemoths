using System;
using System.Collections.Generic;

namespace Behemoths.Services.Shop
{
    /// <summary>One monster's line on this boss level's screen: what it owned and what it owns now.</summary>
    internal readonly struct Owned
    {
        public readonly Kind Kind;
        public readonly Item Item;
        public readonly int Before;
        public readonly int Now;
        /// <summary>False when the monster stayed home this time. It still owns its stuff.</summary>
        public readonly bool Shopped;

        public Owned(Kind kind, Item item, int before, int now, bool shopped)
        {
            Kind = kind;
            Item = item;
            Before = before;
            Now = now;
            Shopped = shopped;
        }
    }

    /// <summary>
    /// The books of the boss shop, kept in the run's own save. The same save, seed and level always
    /// come to the same purchases, so reloading doesn't reroll what they bought.
    /// </summary>
    internal sealed class ShopLedger
    {
        private const string Prefix = "behemothsShop.";
        private const string SeedKey = Prefix + "seed";
        private const string CrewKey = Prefix + "crew";
        private const string CrewSeenKey = Prefix + "crewSeen";
        private const string SpentKey = Prefix + "spent";
        private const int EarlyShoppers = 3;
        public const int MaxShoppers = 4;

        private readonly IDictionary<string, int> save;

        public ShopLedger(IDictionary<string, int> save) => this.save = save;

        private int Get(string key) => save.TryGetValue(key, out int value) ? value : 0;

        private static string Key(Kind kind, Item item) => Prefix + kind.Id + "." + item;

        public int Count(Kind kind, Item item) => Get(Key(kind, item));

        /// <summary>
        /// What bosses have been paid by the time a level starts, in thousands: 4 on the first
        /// level, half more every level after. Depends on nothing but the level, so there is
        /// nothing to save.
        /// </summary>
        public static int Earned(int level, int incomePercent)
        {
            long done = Math.Max(0, level - 1);
            return (int)Math.Min(int.MaxValue / 2, (4 * done + done * (done + 1) / 4) * incomePercent / 100);
        }

        public int Wallet(int level, int incomePercent) =>
            Earned(level, incomePercent) + Get(CrewKey) / 1000 - Get(SpentKey);

        /// <summary>
        /// The crew's part, in dollars: a tenth of what they broke and a fiftieth of what they left
        /// lying around. Never more than half of what the level pays bosses anyway.
        /// </summary>
        public int CrewPays(int level, float broken, float leftBehind, int incomePercent)
        {
            int most = (Earned(level + 1, incomePercent) - Earned(level, incomePercent)) * 500;
            int cut = Math.Min(most, (int)(broken * 0.1f + leftBehind * 0.02f));
            if (cut > 0) save[CrewKey] = Get(CrewKey) + cut;
            return Math.Max(0, cut);
        }

        /// <summary>
        /// A trip to the shop before a boss level. A few kinds out of everything the run can throw
        /// at you go, whether or not they turn out to be on this level. Returns what everyone owns
        /// afterwards, and how much of the crew's money was in the till since last time.
        /// </summary>
        public List<Owned> Visit(int level, int incomePercent, IReadOnlyCollection<Kind> customers, Func<int> newSeed, out int crewDollars)
        {
            if (!save.ContainsKey(SeedKey)) save[SeedKey] = newSeed();
            var random = new Random(unchecked(Get(SeedKey) * 397 ^ level));

            crewDollars = Get(CrewKey) - Get(CrewSeenKey);
            save[CrewSeenKey] = Get(CrewKey);

            // Drawn in the order of the shelves, not the order they were handed over in.
            var waiting = new List<Kind>();
            foreach (Kind kind in ShopStock.Kinds)
                if (kind == ShopStock.Everyone || Contains(customers, kind)) waiting.Add(kind);

            var before = new Dictionary<string, int>();
            var shopped = new HashSet<Kind>();
            int visits = level < 10 ? EarlyShoppers : MaxShoppers;
            while (visits > 0 && waiting.Count > 0)
            {
                int pick = random.Next(waiting.Count);
                Kind kind = waiting[pick];
                waiting.RemoveAt(pick);
                int budget = Wallet(level, incomePercent) / visits;
                if (!Shop(kind, level, budget, random, before)) continue;
                shopped.Add(kind);
                visits--;
            }

            var owned = new List<Owned>();
            foreach (Kind kind in ShopStock.Kinds)
                foreach (Item item in kind.Shelf)
                {
                    int now = Count(kind, item);
                    if (now == 0) continue;
                    owned.Add(new Owned(kind, item, before.TryGetValue(Key(kind, item), out int was) ? was : now, now, shopped.Contains(kind)));
                }
            return owned;
        }

        private static bool Contains(IReadOnlyCollection<Kind> customers, Kind kind)
        {
            foreach (Kind customer in customers)
                if (customer == kind) return true;
            return false;
        }

        private bool Shop(Kind kind, int level, int budget, Random random, Dictionary<string, int> before)
        {
            bool bought = false;
            while (true)
            {
                var basket = new List<Item>();
                foreach (Item item in kind.Shelf)
                {
                    int have = Count(kind, item);
                    if (have >= kind.Limit(item) || level < kind.MinLevel(item, have + 1) || ShopStock.Price(item, have) > budget) continue;
                    basket.Add(item);
                    // The good stuff is first on the shelf, and nobody walks past it if they can pay.
                    if (item is Item.Special or Item.Rider) break;
                }
                if (basket.Count == 0) return bought;

                Item choice = basket[random.Next(basket.Count)];
                int owned = Count(kind, choice);
                int price = ShopStock.Price(choice, owned);
                string key = Key(kind, choice);
                if (!before.ContainsKey(key)) before[key] = owned;
                save[key] = owned + 1;
                save[SpentKey] = Get(SpentKey) + price;
                budget -= price;
                bought = true;
            }
        }
    }
}
