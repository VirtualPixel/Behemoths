using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// What Hidden does with his hands while there is nobody to chase: he moves your loot around,
    /// and later on he brings you a monster. You can't see him, so it looks like it floats off by
    /// itself. Runs in place of his idling and roaming, and anything better to do ends it.
    /// </summary>
    internal class HiddenHands : MonoBehaviour
    {
        private enum Job { None, FetchLoot, CarryLoot, PutDown, FetchFriend, CarryFriend, ShowFriend }

        private const int MovesPerLevel = 5;
        private const float LootRest = 45f;
        private const float FriendRest = 90f;
        // Close enough to see it land, far enough to get going.
        private const float DropDistance = 5.5f;

        private static readonly HashSet<PhysGrabObject> moved = new();
        private static float nextFriend;

        public BossKit Kit = null!;

        private EnemyHidden hidden = null!;
        private Job job;
        private float timer;
        private float nextLook;
        private PhysGrabObject? loot;
        private Enemy? buddy;
        private PlayerAvatar? visit;
        private Vector3 spot;
        private Vector3 stand;
        private Vector3 lowering;

        public static void ForgetLevel()
        {
            moved.Clear();
            nextFriend = 0f;
        }

        private void Awake() => hidden = GetComponent<EnemyHidden>();

        private void OnDisable() => job = Job.None;

        private Vector3 Hands => hidden.playerPickupTransform.position;

        public bool Busy()
        {
            if (SemiFunc.EnemySpawnIdlePause()) return false;
            if (SemiFunc.EnemyForceLeave(Kit.Enemy) || (job == Job.None && !FindWork()))
            {
                Stop();
                return false;
            }
            timer -= Time.deltaTime;
            if (timer <= 0f)
            {
                Stop();
                return false;
            }
            SemiFunc.EnemyCartJump(Kit.Enemy);
            switch (job)
            {
                case Job.FetchLoot:
                    if (loot == null || loot.playerGrabbing.Count > 0) Stop();
                    else if (WalkTo(loot.centerPoint, 1.6f)) Go(Job.CarryLoot, 40f);
                    break;
                case Job.CarryLoot:
                    if (WalkTo(stand, 0.5f))
                    {
                        lowering = spot + Vector3.up;
                        Go(Job.PutDown, 6f);
                    }
                    break;
                case Job.FetchFriend:
                    if (buddy == null || !Carry.Loafing(buddy, false)) Stop();
                    else if (WalkTo(buddy.Rigidbody.transform.position, 1.8f)) Go(Job.CarryFriend, 40f);
                    break;
                case Job.CarryFriend: Bring(); break;
                case Job.ShowFriend:
                    // It hangs there for a moment, stunned and noisy, before he lets go.
                    Kit.Enemy.NavMeshAgent.ResetPath();
                    break;
            }
            return job != Job.None;
        }

        private bool FindWork()
        {
            if (Time.time < nextLook) return false;
            nextLook = Time.time + 3f;
            if (Kit.Steps >= 3 && Time.time > nextFriend)
            {
                buddy = Crowd.Others(Kit, Kit.Position, 30f).FirstOrDefault(e => Carry.Loafing(e, false) && Carts.Reachable(Kit.Enemy.NavMeshAgent.Agent, e.transform.position));
                visit = buddy != null ? Crowd.NextPlayer(Kit.Position, 60f, null) : null;
                if (visit != null)
                {
                    Go(Job.FetchFriend, 20f);
                    return true;
                }
            }
            if (moved.Count >= MovesPerLevel || !FindLoot()) return false;
            Go(Job.FetchLoot, 15f);
            return true;
        }

        private bool FindLoot()
        {
            loot = null;
            float closest = 15f;
            foreach (Collider hit in Physics.OverlapSphere(Kit.Position, closest, LayerMask.GetMask("PhysGrabObject")))
            {
                var valuable = hit.GetComponentInParent<ValuableObject>();
                if (!Carry.CanTake(valuable)) continue;
                PhysGrabObject thing = valuable.physGrabObject;
                float distance = Vector3.Distance(thing.centerPoint, Kit.Position);
                if (distance > closest || moved.Contains(thing) || thing.impactDetector.inCart || Carts.OffLimits(thing.centerPoint)) continue;
                RoomVolumeCheck room = thing.roomVolumeCheck;
                if (room != null && (room.inTruck || room.inExtractionPoint)) continue;
                if (Crowd.NextPlayer(thing.centerPoint, 5f, null) != null) continue;
                if (!Crowd.OnNavMesh(thing.centerPoint, 1.5f, out Vector3 beside) || !Carts.Reachable(Kit.Enemy.NavMeshAgent.Agent, beside)) continue;
                closest = distance;
                loot = thing;
            }
            return loot != null && HidingPlace.Find(Kit.Enemy.NavMeshAgent.Agent, loot.centerPoint, 8f, 35f, out spot, out stand);
        }

        private void Go(Job next, float time)
        {
            job = next;
            timer = time;
        }

        private bool WalkTo(Vector3 place, float close)
        {
            Kit.Enemy.NavMeshAgent.SetDestination(place);
            Vector3 left = place - Kit.Position;
            left.y = 0f;
            return left.magnitude < close;
        }

        private void Bring()
        {
            if (visit == null || visit.isDisabled)
            {
                Stop();
                return;
            }
            // Both hands full, so he isn't after anyone himself.
            Kit.Enemy.Vision.DisableVision(3f);
            WalkTo(visit.transform.position, 0f);
            Vector3 at = visit.transform.position;
            float distance = Vector3.Distance(Hands, at);
            if (distance < DropDistance && Crowd.Sees(Hands, visit, DropDistance + 2f) || distance < 3f) Go(Job.ShowFriend, 1f);
        }

        private void FixedUpdate()
        {
            if (job is Job.None or Job.FetchLoot or Job.FetchFriend) return;
            if (Kit.Enemy.IsStunned() || hidden.currentState is not (EnemyHidden.State.Idle or EnemyHidden.State.Roam))
            {
                Stop();
                return;
            }
            bool holding = true;
            switch (job)
            {
                case Job.CarryLoot:
                    holding = Carry.Loot(loot, Hands, 7f, Kit.Enemy);
                    break;
                case Job.PutDown:
                    lowering += Vector3.down * (0.6f * Time.fixedDeltaTime);
                    holding = Carry.Loot(loot, lowering, 1.5f);
                    // It rests on something once it stops following his hands down.
                    if (holding && loot!.centerPoint.y - lowering.y > 0.12f)
                    {
                        moved.Add(loot);
                        Stop();
                    }
                    break;
                case Job.CarryFriend:
                case Job.ShowFriend:
                    holding = Carry.Monster(buddy, Hands, 7f, Carry.Pace(Kit.Enemy));
                    break;
            }
            if (!holding) Stop();
        }

        /// <summary>Let go of whatever it is. It can't break for a moment longer, or wakes up in one.</summary>
        private void Stop()
        {
            if (job is Job.CarryLoot or Job.PutDown && loot != null) moved.Add(loot);
            if (job is Job.CarryFriend or Job.ShowFriend) nextFriend = Time.time + FriendRest;
            if (job != Job.None)
            {
                SemiFunc.EnemyCartJumpReset(Kit.Enemy);
                nextLook = Time.time + LootRest;
            }
            job = Job.None;
            loot = null;
            buddy = null;
            visit = null;
        }
    }
}
