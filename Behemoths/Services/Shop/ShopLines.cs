using System.Collections.Generic;
using System.Globalization;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// Writes the receipts. Takes purchases and nothing about who is on the level, so the screen
    /// can't give that away.
    /// </summary>
    internal static class ShopLines
    {
        public const string New = "<color=#FFB347>";
        public const string EndNew = "</color>";

        public static List<string> Write(IReadOnlyList<Owned> owned, int crewDollars)
        {
            var receipts = new List<string>();
            Owned? previous = null;
            string line = "";
            foreach (Owned entry in owned)
            {
                if (!entry.Shopped || entry.Now <= 0) continue;
                if (previous == null || previous.Value.Kind != entry.Kind)
                {
                    if (line != "") receipts.Add(line);
                    line = entry.Kind.Name + ": ";
                }
                else line += ", ";
                string text = Text(entry.Kind, entry.Item, entry.Now);
                line += entry.Now > entry.Before ? New + text + EndNew : text;
                previous = entry;
            }
            if (line != "") receipts.Add(line);
            if (receipts.Count == 0) return receipts;

            var lines = new List<string>
            {
                crewDollars >= 1000
                    ? $"The bosses went shopping. You broke or forgot enough to chip in ${crewDollars / 1000}K"
                    : "The bosses went shopping"
            };
            lines.AddRange(receipts);
            lines.Add("Some of them are in here with you. The store won't say who");
            return lines;
        }

        /// <summary>One item as the screen says it: the total, never the change.</summary>
        public static string Text(Kind kind, Item item, int count)
        {
            if (item == Item.Special) return kind.Steps[System.Math.Min(count, kind.Steps.Length) - 1];
            string total = ShopStock.Total(item, count).ToString("0.#", CultureInfo.InvariantCulture);
            return item switch
            {
                Item.Range => $"+{total} range",
                Item.Sight => $"sees {total}m further",
                Item.Hearing => $"hears {total}% further",
                Item.Speed => $"+{total}% speed",
                Item.Stun => $"{total}% shorter stuns",
                Item.Rest => $"back {total}% sooner after they leave",
                Item.Overtime => "nobody goes home early",
                Item.Rider => "taught the Huntsman to ride. Neither of them has a license",
                _ => "",
            };
        }

        /// <summary>
        /// Size of a line in percent of normal, so a long receipt still ends on the screen. The
        /// moon screen neither wraps nor shrinks, and runs off both sides at about 160 letters.
        /// </summary>
        public static int Fit(string line)
        {
            const int fits = 160;
            int letters = line.Replace(New, "").Replace(EndNew, "").Length;
            return letters <= fits ? 100 : fits * 100 / letters;
        }
    }
}
