using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// Trudge's black hole. It is the one the void staff leaves behind, which the game made out of
    /// his own slam, so everyone sees and hears it. The game's version drops anyone
    /// within six meters on the floor for five seconds. This one only does that in the middle, and
    /// further out it pulls at you while you're still on your feet.
    /// </summary>
    internal class BlackHole : MonoBehaviour
    {
        private const string Prefab = "Slow Walker Attack Void Staff Edition";
        private const float Cooldown = 25f;
        private const float Life = 5f;
        private const float ShortPull = 3f;

        private const float Edge = 4.5f;
        private const float Core = 1.2f;
        // You walk 2 meters a second and sprint 5. Walking just about gets you off the edge,
        // closer in it takes a sprint.
        private const float EdgePull = 1.6f;
        private const float CorePull = 3.2f;
        private const float PullEvery = 0.15f;
        // How fast the game's own movement eats a push.
        private const float MoveFriction = 10f;
        private const float LoosePull = 1200f;

        // It hits hard in the first instant, right in the middle, on each player's own machine.
        // So it never opens this close to anyone.
        private const float OpenDistance = 3f;
        private const float ThrowDistance = 8f;

        private static BlackHole? open;
        private static float nextOpen;

        private SlowWalkerAttack hole = null!;
        private float pullEnds;
        private float nextPull;
        private bool caught;

        /// <summary>Someone is lying in it. He waits, so it and his club are never one hit.</summary>
        public static bool HoldsSomeone => open != null && open.caught;

        public static bool IsOurs(SlowWalkerAttack attack) => open != null && open.hole == attack;

        public static void ForgetLevel()
        {
            open = null;
            nextOpen = 0f;
        }

        public static void Open(BossKit kit, Vector3 club, PlayerAvatar? target)
        {
            if (kit.Steps < 2 || open != null || Time.time < nextOpen) return;
            Vector3? aim = kit.Steps >= 4 && target != null && !target.isDisabled ? ShortOf(kit.Position, target.transform.position) : null;
            if ((aim == null || !Room(aim.Value, kit.Position, out Vector3 spot)) && !NearClub(club, kit.Position, out spot)) return;

            nextOpen = Time.time + Cooldown;
            GameObject thing = SemiFunc.IsMultiplayer()
                ? PhotonNetwork.Instantiate(Prefab, spot, Quaternion.identity)
                : Instantiate(Resources.Load<GameObject>(Prefab), spot, Quaternion.identity);
            open = thing.AddComponent<BlackHole>();
            open.pullEnds = Time.time + (kit.Steps >= 3 ? Life : ShortPull);
        }

        private static Vector3 ShortOf(Vector3 from, Vector3 to)
        {
            Vector3 way = to - from;
            way.y = 0f;
            return from + way.normalized * Mathf.Clamp(way.magnitude - OpenDistance - 0.5f, 1f, ThrowDistance);
        }

        private static bool NearClub(Vector3 club, Vector3 trudge, out Vector3 spot)
        {
            if (Room(club, trudge, out spot)) return true;
            for (float far = 2f; far <= 4f; far += 2f)
                for (int i = 0; i < 8; i++)
                    if (Room(club + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * far, trudge, out spot)) return true;
            return false;
        }

        // On the floor, in the same room as him, clear of people, the truck and extraction.
        private static bool Room(Vector3 wanted, Vector3 trudge, out Vector3 spot) =>
            Crowd.OnNavMesh(wanted, 1.5f, out spot)
            && Crowd.NextPlayer(spot, OpenDistance, null) == null
            && !Carts.OffLimits(spot)
            && !Walled(trudge + Vector3.up * 0.5f, spot + Vector3.up * 0.5f);

        private static bool Walled(Vector3 from, Vector3 to) => Physics.Linecast(from, to, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore);

        private void Awake()
        {
            hole = GetComponent<SlowWalkerAttack>();
            hole.vacuumForce = LoosePull;
            // His friends would only get stunned by it.
            hole.targetEnemies = false;
            // Loot gets bumped by other loot, not by this, and doors stay on.
            foreach (HurtCollider hurt in GetComponentsInChildren<HurtCollider>(true))
            {
                hurt.physLogic = false;
                hurt.enemyLogic = false;
            }
        }

        private void Update()
        {
            if (Time.time > pullEnds) hole.vacuumForce = 0f;
            if (Time.time < nextPull || Time.time > pullEnds)
            {
                if (Time.time > pullEnds) caught = false;
                return;
            }
            nextPull = Time.time + PullEvery;
            caught = false;
            Vector3 middle = transform.position + Vector3.up * 0.5f;
            foreach (PlayerAvatar player in GameDirector.instance.PlayerList)
            {
                if (player == null || player.isDisabled || player.tumble == null) continue;
                Vector3 body = player.isTumbling ? player.tumble.physGrabObject.centerPoint : player.transform.position + Vector3.up * 0.5f;
                Vector3 to = middle - body;
                if (to.magnitude > Edge || Walled(middle, body)) continue;
                Pull(player, to);
            }
        }

        private void Pull(PlayerAvatar player, Vector3 to)
        {
            float speed = Mathf.Lerp(CorePull, EdgePull, Mathf.InverseLerp(Core, Edge, to.magnitude));
            if (player.isTumbling)
            {
                caught |= to.magnitude < Core * 1.5f;
                Crowd.Toss(player, to.normalized * (speed * 0.3f));
                return;
            }
            // A hand on something that's bolted down beats it.
            if (player.physGrabber.grabbedStaticGrabObject != null) return;
            if (to.magnitude < Core)
            {
                caught = true;
                player.tumble.TumbleRequest(true, false);
                player.tumble.TumbleOverrideTime(1.5f);
                return;
            }
            to.y = 0f;
            player.ForceImpulse(to.normalized * (speed * MoveFriction * PullEvery));
        }

        private void OnDestroy()
        {
            if (open == this) open = null;
        }

        /// <summary>Nothing gets pulled through a wall, or out of someone's hands.</summary>
        public static void LeaveBehind(SlowWalkerAttack attack, List<PhysGrabObject> things)
        {
            Vector3 middle = attack.transform.position + Vector3.up * 0.5f;
            things.RemoveAll(t => t == null || t.isEnemy || t.playerGrabbing.Count > 0 || t.rb == null || t.rb.isKinematic || Walled(middle, t.centerPoint));
        }
    }
}
