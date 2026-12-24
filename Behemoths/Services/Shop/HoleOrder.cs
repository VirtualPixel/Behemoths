using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>What a monster asks for when it hits a wall: how big, how often and how many.</summary>
    internal sealed class HoleOrder
    {
        /// <summary>From this wide on it's meant for people, so it goes down to the floor where the wall lets it.</summary>
        public const float ForPeople = 0.7f;

        /// <summary>
        /// A cart is 1.25 wide. Anything between these two would take half of it and keep it, so
        /// there is nothing between them.
        /// </summary>
        public const float TooNarrow = 1.05f, ForCart = 1.5f;

        /// <summary>Whose budget it comes out of.</summary>
        public readonly string Who;
        public readonly int Limit;
        public readonly float Between;
        public readonly bool OnFloor;
        /// <summary>Width and height, the one it wants first.</summary>
        public readonly Vector2[] Sizes;

        /// <summary>Where none of those fit: round ones, off the floor.</summary>
        public float[] Rounds = System.Array.Empty<float>();

        /// <summary>Another hit on the edge makes it wider, up to this. 0 when it never does.</summary>
        public float Widest;

        public HoleOrder(string who, int limit, float between, bool onFloor, params Vector2[] sizes)
        {
            Who = who;
            Limit = limit;
            Between = between;
            OnFloor = onFloor;
            Sizes = sizes;
        }
    }
}
