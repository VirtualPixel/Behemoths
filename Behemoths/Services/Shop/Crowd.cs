using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Photon.Pun;
using UnityEngine;
using UnityEngine.AI;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// What bosses do to each other and to the crew. Host only, and everything goes through the
    /// game's own calls, so it reaches the other players by itself.
    /// </summary>
    internal static class Crowd
    {
        // One call for the whole level, not one per monster, or they'd keep calling each other
        // until the entire map stands in one room.
        private const float CallCooldown = 15f;
        private const float CallReach = 40f;

        private static float nextCall;

        public static void ForgetLevel() => nextCall = 0f;

        /// <summary>
        /// Send the closest monsters over to have a look. They walk there and look around, they
        /// don't know where anybody is. Nobody new is spawned.
        /// </summary>
        public static List<Enemy> Call(BossKit caller, Vector3 position, int count, Kind? only = null)
        {
            var called = new List<Enemy>();
            if (count <= 0 || Time.time < nextCall) return called;
            foreach (Enemy enemy in Others(caller, position, only != null ? CallReach * 1.5f : CallReach).Where(e => only == null || BossKit.Of(e)?.Kind == only).Take(count))
            {
                Send(enemy, position);
                called.Add(enemy);
            }
            if (called.Count > 0) nextCall = Time.time + CallCooldown;
            return called;
        }

        public static void Send(Enemy enemy, Vector3 position) => enemy.StateInvestigate.Set(position, true);

        public static Enemy? NearestMonster(BossKit self, Vector3 position, float reach, float tooClose = 0f) =>
            Others(self, position, reach).FirstOrDefault(e => Vector3.Distance(e.transform.position, position) >= tooClose);

        /// <summary>Every other monster that is up and about, closest first.</summary>
        public static IEnumerable<Enemy> Others(BossKit self, Vector3 position, float reach) =>
            EnemyDirector.instance.enemiesSpawned
                .Where(p => p != null && p.Spawned && p.Enemy != null && p.Enemy != self.Enemy)
                .Select(p => p.Enemy)
                .Where(e => e.HasStateInvestigate && !(e.HasHealth && e.Health.dead) && Vector3.Distance(e.transform.position, position) <= reach)
                .OrderBy(e => Vector3.Distance(e.transform.position, position))
                .ToList();

        /// <summary>The closest living player to a spot, minus the ones it is already done with.</summary>
        public static PlayerAvatar? NextPlayer(Vector3 position, float reach, PlayerAvatar? not, List<Object>? done = null)
        {
            PlayerAvatar? closest = null;
            foreach (PlayerAvatar player in GameDirector.instance.PlayerList)
            {
                if (player == null || player.isDisabled || player == not || (done != null && done.Contains(player))) continue;
                float distance = Vector3.Distance(player.transform.position, position);
                if (distance > reach) continue;
                reach = distance;
                closest = player;
            }
            return closest;
        }

        /// <summary>Whoever has the most room between them and the next player. Null when nobody is alone.</summary>
        public static PlayerAvatar? Loner()
        {
            PlayerAvatar? loner = null;
            float most = 8f;
            foreach (PlayerAvatar player in GameDirector.instance.PlayerList)
            {
                if (player == null || player.isDisabled) continue;
                PlayerAvatar? company = NextPlayer(player.transform.position, 999f, player);
                float room = company != null ? Vector3.Distance(player.transform.position, company.transform.position) : 0f;
                if (room <= most) continue;
                most = room;
                loner = player;
            }
            return loner;
        }

        /// <summary>Whatever they were holding, they aren't any more.</summary>
        public static void KnockLoose(PlayerAvatar player, float seconds = 0.5f)
        {
            if (player.physGrabber != null) player.physGrabber.OverrideGrabRelease(-1, seconds);
        }

        /// <summary>
        /// One thing out of their inventory, onto the floor beside them. The game lets only the
        /// owner ask for that and the host carry it out, so the host carries it out as if they had.
        /// </summary>
        public static void EmptyPocket(PlayerAvatar player, ItemEquippable[] items)
        {
            // Not over a pit or off a ledge. No floor beside them, nothing falls.
            if (!OnNavMesh(player.transform.position, 1f, out Vector3 floor)) return;
            int owner = player.physGrabber.photonView.ViewID;
            foreach (ItemEquippable item in items)
            {
                if (item == null || !item.IsEquipped() || (SemiFunc.IsMultiplayer() && item.ownerPlayerId != owner)) continue;
                Vector3 drop = floor + Vector3.up * 0.7f;
                if (!SemiFunc.IsMultiplayer() || player.isLocal)
                {
                    item.ForceUnequip(drop, owner);
                    return;
                }
                item.isForceUnequipping = true;
                item.unequipTimer = 0.4f;
                item.physGrabObject.OverrideDeactivateReset();
                item.RPC_CompleteUnequip(owner, drop, true, new PhotonMessageInfo(player.photonView.Owner, PhotonNetwork.ServerTimestamp, item.photonView));
                // Their own game hands it to them as if they had asked for it. Out of the hand too.
                player.StartCoroutine(LetGoAgain(player));
                return;
            }
        }

        private static IEnumerator LetGoAgain(PlayerAvatar player)
        {
            yield return new WaitForSeconds(0.6f);
            KnockLoose(player);
        }

        /// <summary>Throw someone who is already tumbling, at a speed instead of a force.</summary>
        public static void Toss(PlayerAvatar player, Vector3 speed) => player.tumble.TumbleForce(speed * player.tumble.rb.mass);

        /// <summary>
        /// Nothing but air and loose stuff between here and them. The game's own check has to land
        /// on their body, and loot flying around is enough to stop it.
        /// </summary>
        public static bool Sees(Vector3 from, PlayerAvatar player, float reach) =>
            player.enemyVisionFreezeTimer <= 0f && Open(from, player, reach);

        /// <summary>The same without the half second where nobody can see someone who just fell over.</summary>
        public static bool Open(Vector3 from, PlayerAvatar player, float reach)
        {
            Vector3 at = player.isTumbling ? player.tumble.physGrabObject.centerPoint : player.PlayerVisionTarget.VisionTransform.position;
            return Vector3.Distance(from, at) < reach
                && !Physics.Linecast(from, at, LayerMask.GetMask("Default", "PhysGrabObjectHinge"), QueryTriggerInteraction.Ignore);
        }

        public static bool OnNavMesh(Vector3 position, float slack, out Vector3 found)
        {
            bool hit = NavMesh.SamplePosition(position, out NavMeshHit spot, slack, -1);
            found = spot.position;
            return hit;
        }

        /// <summary>Tell the room who a monster is after now, through that monster's own message.</summary>
        public static void TellTarget(PhotonView view, string rpc, PlayerAvatar player)
        {
            if (SemiFunc.IsMultiplayer()) view.RPC(rpc, RpcTarget.All, player.photonView.ViewID);
        }
    }
}
