using System.Collections.Generic;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// What everyone owns going into a boss level. Travels to the other players on the end of the
    /// level's numbers, so their screen and the few effects that run on their side match the host.
    /// </summary>
    internal sealed class ShopReceipt
    {
        private const int PerEntry = 4;

        public static readonly ShopReceipt Empty = new(0, new List<Owned>());

        public readonly int CrewDollars;
        public readonly List<Owned> Owned;
        private readonly Dictionary<(Kind, Item), int> counts = new();

        public ShopReceipt(int crewDollars, List<Owned> owned)
        {
            CrewDollars = crewDollars;
            Owned = owned;
            foreach (Owned entry in owned) counts[(entry.Kind, entry.Item)] = entry.Now;
        }

        public int Count(Kind kind, Item item) => counts.TryGetValue((kind, item), out int count) ? count : 0;

        public float Total(Kind kind, Item item)
        {
            int count = Count(kind, item);
            return count == 0 ? 0f : ShopStock.Total(item, count);
        }

        public void Pack(List<float> numbers)
        {
            numbers.Add(CrewDollars);
            foreach (Owned entry in Owned)
            {
                numbers.Add(System.Array.IndexOf(ShopStock.Kinds, entry.Kind));
                numbers.Add((int)entry.Item);
                numbers.Add(entry.Shopped ? entry.Before : -1);
                numbers.Add(entry.Now);
            }
        }

        /// <summary>Reads as far as the numbers go. Anything this build doesn't sell is skipped.</summary>
        public static ShopReceipt Unpack(float[]? numbers, int from)
        {
            if (numbers == null || numbers.Length <= from) return Empty;
            var owned = new List<Owned>();
            for (int i = from + 1; i + PerEntry <= numbers.Length; i += PerEntry)
            {
                int kind = (int)numbers[i];
                var item = (Item)(int)numbers[i + 1];
                int before = (int)numbers[i + 2];
                int now = (int)numbers[i + 3];
                if (kind < 0 || kind >= ShopStock.Kinds.Length || now <= 0 || !Sells(ShopStock.Kinds[kind], item)) continue;
                owned.Add(new Owned(ShopStock.Kinds[kind], item, before < 0 ? now : before, now, before >= 0));
            }
            return new ShopReceipt((int)numbers[from], owned);
        }

        private static bool Sells(Kind kind, Item item)
        {
            foreach (Item sold in kind.Shelf)
                if (sold == item) return true;
            return false;
        }
    }
}
