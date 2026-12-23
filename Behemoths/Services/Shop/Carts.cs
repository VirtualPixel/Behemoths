using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// Everything a monster needs to push a cart. Host only. It is held where you hold it, by the
    /// handle, and steered with the numbers the game steers it with when you do.
    /// </summary>
    internal static class Carts
    {
        // Rugrat and the gnomes share it, or they'd take turns with the same cart all night.
        private const float TheftCooldown = 90f;
        private const float ListAge = 5f;

        private static readonly List<PhysGrabCart> carts = new();
        private static float listedAt = -100f;
        private static float heldUntil;

        public static float NextTheft { get; private set; }

        /// <summary>The one being stolen right now, so there is never a second thief on it.</summary>
        public static PhysGrabCart? Stolen { get; private set; }

        public static void ForgetLevel()
        {
            carts.Clear();
            listedAt = -100f;
            NextTheft = 0f;
            Stolen = null;
        }

        public static List<PhysGrabCart> All()
        {
            if (Time.time > listedAt + ListAge)
            {
                listedAt = Time.time;
                carts.Clear();
                carts.AddRange(Object.FindObjectsByType<PhysGrabCart>(FindObjectsSortMode.None));
            }
            carts.RemoveAll(c => c == null || !c.isActiveAndEnabled);
            return carts;
        }

        /// <summary>The closest cart nobody is using, that can be walked up to from the handle side.</summary>
        public static PhysGrabCart? Unattended(NavMeshAgent thief, Vector3 position, float reach, float hold, bool full)
        {
            if (Time.time < NextTheft || Stolen != null) return null;
            PhysGrabCart? best = null;
            foreach (PhysGrabCart cart in All())
            {
                float distance = Vector3.Distance(cart.transform.position, position);
                if (distance > reach || !Free(cart) || OffLimits(cart.transform.position, cart)) continue;
                if (Crowd.NextPlayer(cart.transform.position, 6f, null) != null) continue;
                if (full && Inside(cart).Count == 0) continue;
                if (!HandleSpot(cart, hold, out Vector3 spot) || !Reachable(thief, spot)) continue;
                reach = distance;
                best = cart;
            }
            return best;
        }

        public static void Take(PhysGrabCart cart) => Stolen = cart;

        /// <summary>
        /// A thief has it by the handle right now. The game switches a cart off the moment no player
        /// holds it, and it should stay lit up like it does for you.
        /// </summary>
        public static bool HeldByThief(PhysGrabCart cart) => cart == Stolen && Time.time < heldUntil;

        public static void Drop()
        {
            if (Stolen != null && Free(Stolen)) Stolen.cartActive = false;
            Stolen = null;
            heldUntil = 0f;
            NextTheft = Time.time + TheftCooldown;
        }

        /// <summary>No hands on it. The moment there are, it is yours again.</summary>
        public static bool Free(PhysGrabCart cart) =>
            cart != null && cart.isActiveAndEnabled && cart.physGrabObject.playerGrabbing.Count == 0
            && !(cart.isSmallCart && cart.itemEquippable != null && (cart.itemEquippable.isEquipped || cart.itemEquippable.isEquipping || cart.itemEquippable.isUnequipping));

        /// <summary>The truck and every extraction point, with some room around them.</summary>
        public static bool OffLimits(Vector3 position, PhysGrabCart? cart = null)
        {
            RoomVolumeCheck? room = cart != null ? cart.physGrabObject.roomVolumeCheck : null;
            if (room != null && (room.inTruck || room.inExtractionPoint)) return true;
            foreach (GameObject point in RoundDirector.instance.extractionPointList)
                if (point != null && Vector3.Distance(point.transform.position, position) < 5f) return true;
            return false;
        }

        public static bool Reachable(NavMeshAgent agent, Vector3 spot)
        {
            var path = new NavMeshPath();
            return agent.isOnNavMesh && agent.CalculatePath(spot, path) && path.status == NavMeshPathStatus.PathComplete;
        }

        public static bool HandleSpot(PhysGrabCart cart, float hold, out Vector3 spot)
        {
            Vector3 back = -cart.transform.forward;
            back.y = 0f;
            return Crowd.OnNavMesh(cart.transform.position + back.normalized * hold, 0.75f, out spot);
        }

        /// <summary>A room with nobody in it, that isn't the truck or an extraction point.</summary>
        public static bool Hideout(NavMeshAgent agent, Vector3 from, float near, float far, out Vector3 spot)
        {
            spot = from;
            float best = 0f;
            foreach (LevelPoint point in SemiFunc.LevelPointGetWithinDistance(from, near, far) ?? new List<LevelPoint>())
            {
                if (point == null || point.Truck || point.inStartRoom || (point.Room != null && (point.Room.Truck || point.Room.Extraction))) continue;
                float room = SemiFunc.PlayerNearestDistance(point.transform.position);
                if (room <= best || room < 12f || OffLimits(point.transform.position)) continue;
                if (!Crowd.OnNavMesh(point.transform.position, 2f, out Vector3 ground) || !Reachable(agent, ground)) continue;
                best = room;
                spot = ground;
            }
            return best > 0f;
        }

        /// <summary>
        /// One physics step of holding the handle: the game's own steering with the monster where
        /// the player would be. False when it got away from them.
        /// </summary>
        public static bool Steer(PhysGrabCart cart, Vector3 feet, Vector3 facing, float belly)
        {
            facing.y = 0f;
            facing.Normalize();
            Rigidbody body = cart.rb;
            float near = (cart.isSmallCart ? 1.5f : 2f) + belly;
            float pace = Mathf.Clamp01(Vector3.Dot(body.linearVelocity, facing) / 5f);
            Vector3 target = feet + facing * (near + 0.5f * pace);

            cart.CartMassOverride(4f);
            cart.cartActive = true;
            heldUntil = Time.time + 0.2f;

            Vector3 to = target - body.position;
            float distance = Mathf.Clamp01(to.magnitude);
            Vector3 speed = Vector3.MoveTowards(body.linearVelocity, Vector3.ClampMagnitude(to.normalized * (5f * distance), 5f), distance * 2f);
            speed.y = body.linearVelocity.y;
            body.linearVelocity = Vector3.ClampMagnitude(speed, 5f);

            Vector3 away = body.position - feet;
            float angle = Mathf.DeltaAngle(body.rotation.eulerAngles.y, Quaternion.LookRotation(new Vector3(away.x, 0f, away.z)).eulerAngles.y);
            float turn = Mathf.Clamp(Mathf.Clamp(Mathf.Abs(angle) / 180f, 0.2f, 1f) * 20f, 0f, 4f);
            body.angularVelocity = Vector3.ClampMagnitude(
                Vector3.MoveTowards(body.angularVelocity, Vector3.ClampMagnitude(Vector3.up * (Mathf.Deg2Rad * angle * turn), 4f), turn), 4f);

            return to.magnitude < 2.5f && Crowd.OnNavMesh(body.position, 1.5f, out _);
        }

        /// <summary>How far the body sticks out in front, so a big one doesn't stand in the cart.</summary>
        public static float Belly(Enemy enemy)
        {
            float widest = 0f;
            foreach (Collider part in enemy.Rigidbody.GetComponentsInChildren<Collider>())
                if (!part.isTrigger) widest = Mathf.Max(widest, Mathf.Max(part.bounds.extents.x, part.bounds.extents.z));
            return Mathf.Clamp(widest - 0.3f, 0f, 1.5f);
        }

        /// <summary>
        /// The loot in it. The game only counts when a player is close by, so this looks for itself.
        /// </summary>
        public static List<PhysGrabObject> Inside(PhysGrabCart cart)
        {
            var loot = new List<PhysGrabObject>();
            foreach (Collider hit in Physics.OverlapBox(cart.inCart.position, cart.inCart.localScale / 2f, cart.inCart.rotation, LayerMask.GetMask("PhysGrabObject")))
            {
                var valuable = hit.GetComponentInParent<ValuableObject>();
                if (valuable != null && valuable.physGrabObject.rb != null && !valuable.physGrabObject.rb.isKinematic && !loot.Contains(valuable.physGrabObject))
                    loot.Add(valuable.physGrabObject);
            }
            return loot;
        }

        public static float Worth(PhysGrabObject thing) => thing.impactDetector.valuableObject.dollarValueCurrent;
    }
}
