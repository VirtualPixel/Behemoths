using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Behemoths.Services.Shop;
using Xunit;

namespace Behemoths.Tests
{
    public class BossShopTests
    {
        private static readonly Kind[] Everybody = ShopStock.Kinds.Where(k => k != ShopStock.Everyone).ToArray();

        private static Kind Named(string name) => ShopStock.Kinds.Single(k => k.Name == name);

        private static List<Owned> Visit(Dictionary<string, int> save, int level, IReadOnlyCollection<Kind>? customers = null) =>
            new ShopLedger(save).Visit(level, 100, customers ?? Everybody, () => 1234, out _);

        /// <summary>A crew that breaks $6K and forgets $15K a level, with a boss level every third one.</summary>
        private static List<Owned> Run(Dictionary<string, int> save, int toLevel, Action<int, List<Owned>, int>? onBoss = null)
        {
            var ledger = new ShopLedger(save);
            var last = new List<Owned>();
            for (int level = 1; level <= toLevel; level++)
            {
                if (level >= 3 && (toLevel - level) % 3 == 0)
                {
                    last = ledger.Visit(level, 100, Everybody, () => 1234, out int crew);
                    onBoss?.Invoke(level, last, crew);
                }
                ledger.CrewPays(level, 6000f, 15000f, 100);
            }
            return last;
        }

        [Fact]
        public void PayGoesUpWithTheLevelAndTheSetting()
        {
            Assert.Equal(0, ShopLedger.Earned(1, 100));
            for (int level = 1; level < 200; level++)
                Assert.True(ShopLedger.Earned(level + 1, 100) > ShopLedger.Earned(level, 100));
            Assert.Equal(ShopLedger.Earned(50, 100) * 2, ShopLedger.Earned(50, 200), 1.0);
            Assert.Equal(0, ShopLedger.Earned(50, 0));
        }

        [Fact]
        public void TheCrewNeverPaysMoreThanHalfALevel()
        {
            var save = new Dictionary<string, int>();
            int cut = new ShopLedger(save).CrewPays(10, 5_000_000f, 5_000_000f, 100);
            int level = (ShopLedger.Earned(11, 100) - ShopLedger.Earned(10, 100)) * 1000;
            Assert.InRange(cut, 1, level / 2);
        }

        [Fact]
        public void NobodyBuysOnCredit()
        {
            var save = new Dictionary<string, int>();
            var ledger = new ShopLedger(save);
            for (int level = 1; level <= 200; level++)
            {
                Visit(save, level);
                Assert.True(ledger.Wallet(level, 100) >= 0);
            }
        }

        [Fact]
        public void NothingGoesPastItsLimitOrShowsUpEarly()
        {
            var save = new Dictionary<string, int>();
            for (int level = 1; level <= 400; level++)
                foreach (Owned entry in Visit(save, level))
                {
                    Assert.InRange(entry.Now, 1, entry.Kind.Limit(entry.Item));
                    if (entry.Now > entry.Before)
                        Assert.True(level >= entry.Kind.MinLevel(entry.Item, entry.Now));
                }
            foreach (Kind kind in Everybody)
                Assert.Equal(kind.Steps.Length, new ShopLedger(save).Count(kind, Item.Special));
        }

        [Fact]
        public void EveryStepHasItsOwnLine()
        {
            foreach (Kind kind in Everybody)
            {
                Assert.InRange(kind.Steps.Length, 2, kind.Name == "Clown" ? 8 : kind.Name == "Huntsman" ? 7 : 5);
                Assert.Equal(kind.Steps.Length, kind.Steps.Distinct().Count());
                for (int step = 1; step <= kind.Steps.Length; step++)
                    Assert.Equal(kind.Steps[step - 1], ShopLines.Text(kind, Item.Special, step));
            }
        }

        [Fact]
        public void EveryCopyOfAnItemDoesSomethingAndTheRiskyOnesStop()
        {
            foreach (Item item in new[] { Item.Range, Item.Sight, Item.Hearing, Item.Speed, Item.Stun, Item.Rest })
                for (int count = 1; count <= Math.Min(ShopStock.Limit(item), 50); count++)
                    Assert.True(ShopStock.Total(item, count) > ShopStock.Total(item, count - 1));
            Assert.Equal(30f, ShopStock.Total(Item.Speed, ShopStock.Limit(Item.Speed)));
            Assert.Equal(60f, ShopStock.Total(Item.Stun, ShopStock.Limit(Item.Stun)));
            Assert.Equal(60f, ShopStock.Total(Item.Rest, ShopStock.Limit(Item.Rest)));
        }

        [Fact]
        public void OnlyThePonyTakesTheHuntsmanAlong()
        {
            Kind seller = Assert.Single(ShopStock.Kinds, k => k.Shelf.Contains(Item.Rider));
            Assert.Equal("Pony", seller.Name);
            Assert.Same(ShopStock.Pony, seller);
            Assert.Equal(1, seller.Limit(Item.Rider));
            Assert.Equal(0, ShopReceipt.Empty.Count(ShopStock.Pony, Item.Rider));

            var bought = new List<int>();
            for (int seed = 1; seed <= 200; seed++)
            {
                var save = new Dictionary<string, int>();
                for (int level = 1; level <= 60; level++)
                {
                    int now = seed;
                    if (!new ShopLedger(save).Visit(level, 100, Everybody, () => now, out _).Any(o => o.Item == Item.Rider && o.Now > o.Before)) continue;
                    bought.Add(level);
                    break;
                }
            }
            bought.Sort();
            Assert.True(bought[0] >= 8, $"first at {bought[0]}");
            Assert.True(bought.Count > 100 && bought[bought.Count / 2] <= 30, $"{bought.Count} of 200 runs, half by {bought[bought.Count / 2]}");
        }

        [Fact]
        public void HolesComeEarlyAndTheLinesSaySo()
        {
            Kind clown = Named("Clown"), hunter = Named("Huntsman");
            Assert.DoesNotContain(clown.Steps.Take(2).Concat(hunter.Steps.Take(1)), s => s.Contains("hole") || s.Contains("door"));
            Assert.All(clown.Steps.Skip(2).Take(3).Concat(hunter.Steps.Skip(1).Take(5)), s => Assert.Contains("hole", s));
            // Which walls take a big one is up to the walls.
            Assert.All(clown.Steps.Concat(hunter.Steps), s => Assert.DoesNotContain("cart", s));

            int seen = 0, late = 0;
            for (int seed = 1; seed <= 300; seed++)
            {
                var save = new Dictionary<string, int>();
                var ledger = new ShopLedger(save);
                int now = seed;
                bool Cuts() => ledger.Count(clown, Item.Special) >= 3 || ledger.Count(hunter, Item.Special) >= 2;
                for (int level = 4; level <= 60; level += 4)
                {
                    bool news = ledger.Visit(level, 100, Everybody, () => now, out _).Any(o => o.Item == Item.Special && o.Now > o.Before);
                    if (level == 24 && Cuts()) seen++;
                    if (level == 60 && news) late++;
                }
            }
            Assert.True(seen > 150, $"{seen} of 300 runs had holes by level 24");
            Assert.True(late > 200, $"{late} of 300 runs still had an ability to buy at level 60");
        }

        [Fact]
        public void ThereIsStillSomethingToBuyAtLevel200()
        {
            var save = new Dictionary<string, int>();
            Assert.Contains(Run(save, 200), o => o.Now > o.Before);
        }

        [Fact]
        public void ReloadingTheSaveDoesNotRerollThePurchases()
        {
            var save = new Dictionary<string, int>();
            Run(save, 29);
            var copy = new Dictionary<string, int>(save);
            Assert.Equal(Text(Visit(save, 30)), Text(Visit(copy, 30)));
            Assert.Equal(save, copy);
        }

        [Fact]
        public void SavesFromBeforeTheShopStartWithNothing()
        {
            var save = new Dictionary<string, int> { ["level"] = 7 };
            Assert.All(Everybody, k => Assert.Equal(0, new ShopLedger(save).Count(k, Item.Special)));
            Visit(save, 8);
            Assert.Equal(7, save["level"]);
        }

        [Fact]
        public void SoldOutMeansTheyKeepTheMoney()
        {
            var save = new Dictionary<string, int>();
            foreach (Kind kind in ShopStock.Kinds)
                foreach (Item item in kind.Shelf)
                    save[$"behemothsShop.{kind.Id}.{item}"] = kind.Limit(item) == int.MaxValue ? 1_000_000 : kind.Limit(item);
            int before = new ShopLedger(save).Wallet(50, 100);
            Assert.Empty(ShopLines.Write(Visit(save, 50), 0));
            Assert.Equal(before, new ShopLedger(save).Wallet(50, 100));
        }

        [Fact]
        public void MissingMonstersAreNotAdvertised()
        {
            var save = new Dictionary<string, int>();
            Kind trudge = Named("Trudge");
            for (int level = 1; level <= 60; level++)
                Assert.All(Visit(save, level, new[] { trudge }), o => Assert.True(o.Kind == trudge || o.Kind == ShopStock.Everyone));
        }

        [Fact]
        public void TheOrderTheGameListsMonstersInChangesNothing()
        {
            var one = new Dictionary<string, int>();
            var two = new Dictionary<string, int>();
            for (int level = 1; level <= 40; level++)
                Assert.Equal(Text(Visit(one, level)), Text(Visit(two, level, Everybody.Reverse().ToArray())));
        }

        [Fact]
        public void EveryShopperShowsEverythingItOwnsWithTheNewPartsMarked()
        {
            var save = new Dictionary<string, int>();
            for (int level = 1; level <= 200; level++)
            {
                List<Owned> owned = Visit(save, level);
                List<string> lines = ShopLines.Write(owned, 0);
                foreach (IGrouping<Kind, Owned> group in owned.Where(o => o.Shopped).GroupBy(o => o.Kind))
                {
                    string line = Assert.Single(lines, l => l.StartsWith(group.Key.Name + ": "));
                    foreach (Owned entry in group)
                    {
                        string text = ShopLines.Text(entry.Kind, entry.Item, entry.Now);
                        Assert.Contains(text, line);
                        Assert.Equal(entry.Now > entry.Before, line.Contains(ShopLines.New + text + ShopLines.EndNew));
                    }
                }
                foreach (Owned entry in owned.Where(o => !o.Shopped))
                    Assert.DoesNotContain(lines, l => l.StartsWith(entry.Kind.Name + ": "));
                Assert.InRange(owned.Where(o => o.Shopped).Select(o => o.Kind).Distinct().Count(), 0, ShopLedger.MaxShoppers);
                Assert.All(lines, l => Assert.InRange(ShopLines.Fit(l), 75, 100));
            }
        }

        [Fact]
        public void OnlyFourKindsCallOtherMonsters()
        {
            string[] calls = { "calls 1 monster", "calls 2 monsters", "it calls", "wakes up", "comes to look", "come to look", "for the noise", "can hear it" };
            Assert.Equal(new[] { "Animal", "Bella", "Mentalist", "Peeper" },
                Everybody.Where(k => k.Steps.Any(s => calls.Any(s.Contains))).Select(k => k.Name).OrderBy(n => n));
        }

        [Fact]
        public void NoStepIsTooLongForTheScreenOnItsOwn()
        {
            foreach (Kind kind in Everybody)
                Assert.All(kind.Steps, s => Assert.Equal(100, ShopLines.Fit(kind.Name + ": " + s)));
        }

        [Fact]
        public void HiddenRedecoratesBeforeHeBringsAnyone()
        {
            Kind hidden = Named("Hidden");
            Assert.Equal(3, hidden.Steps.Length);
            Assert.All(hidden.Steps, s => Assert.StartsWith("redecorates", s));
            Assert.Contains("carries you", hidden.Steps[1]);
            Assert.EndsWith("brings friends", hidden.Steps[2]);
        }

        [Fact]
        public void MentalistStopsAtTenSlams()
        {
            Kind mentalist = Named("Mentalist");
            Assert.Equal(4, mentalist.Steps.Length);
            Assert.Contains("slams you 5 times", mentalist.Steps[2]);
            Assert.Contains("slams you 10 times", mentalist.Steps[3]);
            Assert.Equal(11, mentalist.MinLevel(Item.Special, 4));
        }

        /// <summary>Two hosts with the same receipts and different monsters in the next room.</summary>
        [Fact]
        public void TheScreenOnlyKnowsWhatWasBought()
        {
            var save = new Dictionary<string, int>();
            List<Owned> owned = Run(save, 30);
            foreach (string name in new[] { "Trudge", "Gnomes", "Pony" })
            {
                List<Owned> atHome = Visit(new Dictionary<string, int>(save), 33, Everybody);
                List<Owned> again = Visit(new Dictionary<string, int>(save), 33, Everybody.OrderBy(k => k.Name == name ? 0 : 1).ToArray());
                Assert.Equal(ShopLines.Write(atHome, 0), ShopLines.Write(again, 0));
            }
            Assert.Equal(ShopLines.Write(owned, 5000), ShopLines.Write(owned.ToArray(), 5000));
        }

        [Fact]
        public void TheOtherPlayersReadTheSameReceipt()
        {
            var numbers = new List<float> { 1f, 2f, 3f, 4f, 5f, 6f };
            List<Owned> owned = Run(new Dictionary<string, int>(), 80);
            new ShopReceipt(4321, owned).Pack(numbers);
            ShopReceipt read = ShopReceipt.Unpack(numbers.ToArray(), 6);
            Assert.Equal(4321, read.CrewDollars);
            Assert.Equal(ShopLines.Write(owned, 4321), ShopLines.Write(read.Owned, read.CrewDollars));
            Assert.All(owned, o => Assert.Equal(o.Now, read.Count(o.Kind, o.Item)));
        }

        [Fact]
        public void AShortOrBrokenReceiptIsNotAProblem()
        {
            Assert.Same(ShopReceipt.Empty, ShopReceipt.Unpack(null, 6));
            Assert.Same(ShopReceipt.Empty, ShopReceipt.Unpack(new float[6], 6));
            Assert.Empty(ShopReceipt.Unpack(new[] { 9f, 1f, 0f }, 0).Owned);
            Assert.Empty(ShopReceipt.Unpack(new[] { 9f, 999f, 0f, 1f, 2f, -4f, 0f, 1f, 2f, 1f, 777f, 1f, 2f }, 0).Owned);
        }

        [Fact]
        public void PrintATypicalRun()
        {
            string? file = Environment.GetEnvironmentVariable("SHOP_RUN");
            if (file == null) return;
            var text = new StringWriter();
            foreach (int level in new[] { 5, 10, 20, 50, 200 })
            {
                var save = new Dictionary<string, int>();
                List<string> screen = new();
                List<Owned> owned = Run(save, level, (_, o, crew) => screen = ShopLines.Write(o, crew));
                text.WriteLine($"== {level}: {owned.Sum(o => (long)o.Now)} items, specials {owned.Where(o => o.Item == Item.Special).Sum(o => o.Now)} over {owned.Count(o => o.Item == Item.Special)} kinds, wallet {new ShopLedger(save).Wallet(level, 100)}");
                foreach (string line in screen) text.WriteLine($"{ShopLines.Fit(line)}% {line}");
            }
            File.WriteAllText(file, text.ToString());
        }

        private static string Text(List<Owned> owned) =>
            string.Join("\n", ShopLines.Write(owned, 0));
    }
}
