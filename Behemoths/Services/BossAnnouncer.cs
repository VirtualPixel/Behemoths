using System.Collections.Generic;
using Behemoths.Configuration;
using UnityEngine;
using UnityEngine.UI;

namespace Behemoths.Services
{
    /// <summary>
    /// Announces a boss level on the game's own moon-phase screen, retitled BOSS LEVEL and
    /// listing this level's numbers. Called from the game's moon check, which runs once per
    /// level as the intro finishes for every player.
    /// </summary>
    internal static class BossAnnouncer
    {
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

            // The lines quote the config, so a host who tunes the numbers sees the numbers.
            float size = PluginConfig.BossSizeMultiplier.Value;
            float health = PluginConfig.BossHealthMultiplier.Value;
            float damage = PluginConfig.BossDamageMultiplier.Value;
            float orbs = PluginConfig.OrbValueMultiplier.Value;
            float loot = PluginConfig.ValuableValueMultiplier.Value;
            var lines = new List<Moon.MoonAttribute>
            {
                new Moon.MoonAttribute { text = size > 1.01f ? $"Behemoths roam this level, {size:0.#}x their size" : "Behemoths roam this level" },
                new Moon.MoonAttribute { text = $"{health:0.#}x the health, hits {damage:0.#}x as hard" },
                new Moon.MoonAttribute { text = $"Their orbs are worth {orbs:0.#}x" }
            };
            if (loot > 1.01f)
                lines.Add(new Moon.MoonAttribute { text = $"Every valuable is worth {loot:0.#}x more" });

            mui.textTitle.text = "BOSS LEVEL";
            mui.attributes = lines;
            mui.SetState(MoonUI.State.Start);

            // On a moon change the moon's own screen would queue up behind this one. Its
            // modifiers apply either way.
            rm.moonLevelChanged = false;
            Plugin.LogAlways("[Announce] BOSS LEVEL popup shown");
            return true;
        }

        private static void SetGraphic(RawImage img, Texture tex)
        {
            if (img == null) return;
            img.texture = tex;
            img.color = tex != null ? Color.white : Color.clear;
        }
    }
}
