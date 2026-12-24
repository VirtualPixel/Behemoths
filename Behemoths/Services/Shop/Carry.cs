using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// A monster holding something that isn't you. Host only: the bodies are the host's, so where
    /// they go is what everyone sees. Call it every physics step, and stop calling to let go.
    /// </summary>
    internal static class Carry
    {
        public static bool CanTake(ValuableObject? valuable) =>
            valuable != null && valuable.volumeType <= ValuableVolume.Type.Medium && valuable.physGrabObject.rb != null && !valuable.physGrabObject.rb.isKinematic
            && valuable.physGrabObject.playerGrabbing.Count == 0;

        /// <summary>False when it is gone, stuck somewhere, or in someone's hands.</summary>
        public static bool Loot(PhysGrabObject? thing, Vector3 to, float speed, Enemy? carrier = null)
        {
            if (thing == null || thing.rb == null || thing.rb.isKinematic || thing.playerGrabbing.Count > 0) return false;
            Vector3 way = to - thing.centerPoint;
            if (way.magnitude > 5f) return false;
            thing.OverrideZeroGravity();
            // Also covers the landing after it is let go.
            thing.OverrideIndestructible(2f);
            thing.rb.linearVelocity = Vector3.ClampMagnitude(way * 5f + Pace(carrier), speed);
            thing.rb.angularVelocity = Vector3.MoveTowards(thing.rb.angularVelocity, Vector3.zero, 0.2f);
            return true;
        }

        /// <summary>
        /// Small ones and the odd medium one, with nothing better to do right now. All of these walk
        /// on the same kind of legs, so they take being put down somewhere else.
        /// </summary>
        public static bool Loafing(Enemy enemy, bool small)
        {
            if (!enemy.HasStateStunned || !enemy.HasRigidbody || enemy.IsStunned() || enemy.CurrentState == EnemyState.Despawn) return false;
            if (!enemy.EnemyParent.Spawned || enemy.Rigidbody.rb.isKinematic || enemy.Rigidbody.physGrabObject.playerGrabbing.Count > 0) return false;
            if (enemy.TryGetComponent(out EnemyGnome gnome)) return Carts.Stolen == null && gnome.currentState is EnemyGnome.State.Idle or EnemyGnome.State.Move;
            if (enemy.TryGetComponent(out EnemyDuck duck)) return duck.currentState is EnemyDuck.State.Idle or EnemyDuck.State.Roam;
            if (enemy.TryGetComponent(out EnemyTick tick)) return tick.currentState is EnemyTick.State.Idle or EnemyTick.State.Roam;
            if (small) return false;
            if (enemy.TryGetComponent(out EnemyUpscream upscream)) return upscream.currentState is EnemyUpscream.State.Idle or EnemyUpscream.State.Roam;
            return enemy.TryGetComponent(out EnemyTumbler chef) && chef.currentState is EnemyTumbler.State.Idle or EnemyTumbler.State.Roam;
        }

        /// <summary>
        /// It is stunned for as long as it is held. That keeps it from hurting anyone on the way,
        /// and waking up is what puts it back on its feet and its path, in the game's own code,
        /// however the ride ended. Asleep is the default for that reason.
        /// </summary>
        public static bool Monster(Enemy? monster, Vector3 to, float speed, Vector3 pace, Quaternion? facing = null, bool asleep = true)
        {
            if (monster == null || !monster.isActiveAndEnabled || !monster.EnemyParent.Spawned || monster.CurrentState == EnemyState.Despawn) return false;
            if (monster.HasHealth && monster.Health.dead || monster.Rigidbody.physGrabObject.playerGrabbing.Count > 0) return false;
            Rigidbody body = monster.Rigidbody.rb;
            Vector3 way = to - body.position;
            if (body.isKinematic || way.magnitude > 6f) return false;
            if (asleep) monster.StateStunned.Set(1f);
            monster.Rigidbody.physGrabObject.OverrideZeroGravity();
            monster.Rigidbody.DeactivateCustomGravity(0.2f);
            body.linearVelocity = Vector3.ClampMagnitude(way * 5f + pace, speed);
            // Awake it turns itself.
            if (asleep) body.angularVelocity = facing != null ? Turn(body.rotation, facing.Value) : Vector3.MoveTowards(body.angularVelocity, Vector3.zero, 0.5f);
            return true;
        }

        /// <summary>Where its feet are, seen from the point its body is moved by. They all differ.</summary>
        public static Vector3 Feet(Enemy monster)
        {
            Rigidbody body = monster.Rigidbody.rb;
            Bounds? all = null;
            foreach (Collider part in body.GetComponentsInChildren<Collider>())
            {
                if (part.isTrigger || !part.enabled) continue;
                Bounds sum = all ?? part.bounds;
                sum.Encapsulate(part.bounds);
                all = sum;
            }
            return all is Bounds box ? new Vector3(box.center.x, box.min.y, box.center.z) - body.position : Vector3.zero;
        }

        private static Vector3 Turn(Quaternion from, Quaternion to)
        {
            (to * Quaternion.Inverse(from)).ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            return Mathf.Abs(angle) < 0.5f ? Vector3.zero : axis * Mathf.Clamp(angle * Mathf.Deg2Rad * 8f, -6f, 6f);
        }

        // Without this it trails a meter behind whoever is running with it.
        public static Vector3 Pace(Enemy? carrier) => carrier != null ? carrier.Rigidbody.rb.linearVelocity : Vector3.zero;
    }
}
