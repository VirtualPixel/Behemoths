using System.Collections.Generic;
using Behemoths.Services.Shop;
using UnityEngine;
using UnityEngine.UI;

namespace Behemoths.Services
{
    /// <summary>
    /// Announces a boss level on the game's own moon-phase screen, listing this level's
    /// numbers. When a level opens a new moon, the screen keeps the moon's title and lines and
    /// the boss lines follow them; any other level gets the screen retitled BOSS LEVEL.
    /// Called from the game's moon check, which runs once per level as the intro finishes
    /// for every player.
    /// </summary>
    internal static class BossAnnouncer
    {
        private const int MostLines = 9;

        /// <summary>Shows the popup. False when the screen isn't ready, so the game's own check runs.</summary>
        public static bool Show(MoonUI mui)
        {
            var rm = RunManager.instance;
            if (rm == null || mui.textTitle == null) return false;

            // The moon graphics come from the current moon, cleared when there is none, the
            // same way the game's check fills them, so a later moon screen still looks right.
            int ml = Mathf.Clamp(rm.moonLevel, 0, rm.moons.Count);
            SetGraphic(mui.moonGraphicPreviousest, rm.MoonGetIcon(ml - 2));
            SetGraphic(mui.moonGraphicPrevious, rm.MoonGetIcon(ml - 1));
            SetGraphic(mui.moonGraphicCurrent, rm.MoonGetIcon(ml));
            SetGraphic(mui.moonGraphicNext, rm.MoonGetIcon(ml + 1));

            // The lines quote the numbers this level was rolled at, so a host who tunes them
            // sees the numbers, and everyone else is shown the host's rather than their own.
            BossTuning tuning = BossRoundService.Tuning;
            float size = tuning.Size;
            float health = tuning.Health;
            float damage = tuning.Damage;
            float orbs = tuning.OrbValue;
            float loot = tuning.ValuableValue;
            // All the numbers on one line. The shop needs the room.
            string numbers = $"{size:0.#}x the size, {health:0.#}x the health, hits {damage:0.#}x as hard, orbs worth {orbs:0.#}x";
            if (loot > 1.01f) numbers += $", everything else {loot:0.#}x";

            var bossLines = new List<Moon.MoonAttribute>();
            foreach (string receipt in ShopLines.Write(tuning.Shop.Owned, tuning.Shop.CrewDollars))
            {
                int fit = ShopLines.Fit(receipt);
                bossLines.Add(Line(fit < 100 ? $"<size={fit}%>{receipt}</size>" : receipt));
            }

            // Same test the game's check uses to decide the moon screen shows this level.
            bool newMoon = rm.moonLevelChanged && rm.moonLevel > 0 && rm.moonLevel <= rm.moons.Count;
            List<Moon.MoonAttribute> lines;
            if (newMoon)
            {
                // A fresh list: the moon's own one lives on the Moon asset for the whole session.
                lines = new List<Moon.MoonAttribute>(rm.MoonGetAttributes(rm.moonLevel));
                lines.Add(Line($"<color=#FF4A3D>BOSS LEVEL</color> {numbers}"));
                lines.AddRange(bossLines);
                // One more than this and the last one is on top of the skip button.
                if (lines.Count > MostLines) lines.RemoveRange(MostLines, lines.Count - MostLines);
                mui.textTitle.text = rm.MoonGetName(rm.moonLevel);
            }
            else
            {
                bossLines.Insert(0, Line(numbers));
                lines = bossLines;
                mui.textTitle.text = "BOSS LEVEL";
            }
            mui.attributes = lines;
            mui.SetState(MoonUI.State.Start);

            // Consumed here, or the next level's check shows the moon screen a level late.
            rm.moonLevelChanged = false;
            Plugin.LogAlways(newMoon ? "[Announce] boss lines added to the moon popup" : "[Announce] BOSS LEVEL popup shown");
            return true;
        }

        private static Moon.MoonAttribute Line(string text) => new() { text = text };

        private static void SetGraphic(RawImage img, Texture tex)
        {
            if (img == null) return;
            img.texture = tex;
            img.color = tex != null ? Color.white : Color.clear;
        }
    }
}
