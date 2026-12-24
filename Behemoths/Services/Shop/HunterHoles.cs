using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// The Huntsman's shots go into the wall and out the other side. First just enough to look
    /// through, and a second shot at the edge makes it wider.
    /// </summary>
    internal static class HunterHoles
    {
        private const int FirstStep = 2;

        private static readonly HoleOrder[] orders =
        {
            Round(6, 0.55f, 0.24f),
            Round(8, 0.8f, 0.36f, 0.24f),
            Round(8, 1.05f, 0.5f, 0.24f),
            Round(8, 1.05f, 0.7f, 0.5f, 0.24f),
            Round(8, 1.6f, 1f, 0.5f, 0.24f),
            Round(6, 2.8f, 2.3f, HoleOrder.ForCart, 1f, 0.7f, 0.24f),
        };

        private static HoleOrder Round(int limit, float widest, params float[] sizes) =>
            new("Huntsman", limit, 0.5f, false, System.Array.ConvertAll(sizes, size => new Vector2(size, size))) { Widest = widest };

        internal static HoleOrder? Order(int steps) => steps < FirstStep ? null : orders[Mathf.Min(steps - FirstStep, orders.Length - 1)];

        /// <summary>Host: where the shot ended. The game stops it 10 cm short of what it hit.</summary>
        public static void Landed(EnemyHunter hunter, Vector3 at)
        {
            BossKit? kit = Moves.Owner(hunter);
            if (kit == null || Order(kit.Steps) is not { } order) return;
            Vector3 from = hunter.gunAimTransform.position, along = at - from;
            WallHoles.Hit(order, from, along.normalized, along.magnitude + 0.25f);
        }
    }
}
