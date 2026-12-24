using System.Collections.Generic;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>What hung on the wall where the hole is now. Half a lamp doesn't stay up, and neither does its light.</summary>
    internal static class HoleProps
    {
        // Anything bigger is wall, not something on it.
        private const float Biggest = 2.2f;
        private const float Enough = 0.35f;

        public static bool Ruined(MeshFilter thing, float lost) =>
            lost > Enough && thing.TryGetComponent(out MeshRenderer look) && Mathf.Max(look.bounds.size.x, Mathf.Max(look.bounds.size.y, look.bounds.size.z)) < Biggest;

        public static void Clear(WallHole hole, HoleShape shape, LevelPieces pieces, List<MeshFilter> ruined)
        {
            foreach (MeshFilter thing in ruined)
            {
                if (thing == null) continue;
                thing.GetComponent<MeshRenderer>().enabled = false;
                foreach (Collider solid in thing.GetComponents<Collider>())
                    if (!solid.CompareTag("Wall")) solid.enabled = false;
            }

            Matrix4x4 toHole = hole.ToWorld.inverse;
            foreach (Component part in pieces.Burning())
            {
                Vector3 at = toHole.MultiplyPoint3x4(part.transform.position);
                // A lamp stands a bit off the wall it hangs on.
                if (at.z < shape.Front - 0.2f || at.z > shape.Back + 0.2f || !shape.Inside(at.x, at.y)) continue;
                if (part is Light light) PutOut(light);
                else ((ParticleSystem)part).gameObject.SetActive(false);
            }
        }

        private static void PutOut(Light light)
        {
            if (light.TryGetComponent(out PropLight prop))
            {
                // Or the game would switch it back on when you walk up to it.
                SemiFunc.LightRemove(prop);
                if (prop.halo != null) prop.halo.enabled = false;
            }
            light.enabled = false;
        }
    }
}
