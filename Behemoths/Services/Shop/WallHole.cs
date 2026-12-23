using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>Where a hole is and how big. All of it travels, so every player cuts the same one.</summary>
    internal sealed class WallHole
    {
        private const int Numbers = 9;

        /// <summary>Bottom of the hole, at the face of the wall that was hit.</summary>
        public Vector3 Position;
        /// <summary>Looking into the wall.</summary>
        public float Yaw;
        public float Width;
        public float Height;
        /// <summary>From this side's wall to the other room, both walls and whatever is between them.</summary>
        public float Depth;
        public int Seed;
        /// <summary>You can walk through. Otherwise it's a hole up in the wall.</summary>
        public bool OnFloor = true;

        // A bit of slack on both sides for skirting boards and paintings.
        private const float Slack = 0.3f;

        public Quaternion Rotation => Quaternion.Euler(0f, Yaw, 0f);
        public Vector3 Forward => Rotation * Vector3.forward;
        public Vector3 Right => Rotation * Vector3.right;
        public Matrix4x4 ToWorld => Matrix4x4.TRS(Position, Rotation, Vector3.one);

        public HoleShape Shape() => new(Width, Height, -Slack, Depth + Slack, Seed, OnFloor);

        public Vector3 At(float x, float y, float z) => Position + Rotation * new Vector3(x, y, z);

        public float[] Pack() => new[] { Position.x, Position.y, Position.z, Yaw, Width, Height, Depth, Seed, OnFloor ? 1f : 0f };

        public static WallHole? Unpack(float[]? numbers)
        {
            if (numbers == null || numbers.Length < Numbers) return null;
            foreach (float number in numbers)
                if (float.IsNaN(number) || float.IsInfinity(number)) return null;
            return new WallHole
            {
                Position = new Vector3(numbers[0], numbers[1], numbers[2]),
                Yaw = numbers[3],
                Width = Mathf.Clamp(numbers[4], 0.1f, 4f),
                Height = Mathf.Clamp(numbers[5], 0.1f, 4f),
                Depth = Mathf.Clamp(numbers[6], 0.02f, HoleSpot.Deepest),
                Seed = (int)numbers[7],
                OnFloor = numbers[8] > 0.5f,
            };
        }
    }
}
