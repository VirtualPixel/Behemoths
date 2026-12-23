using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// The Reaper learned to spin. He winds up on the spot, tears through the room off walls,
    /// furniture and closed doors, then falls over dizzy. It is his real body that turns and his
    /// own attack that cuts, so the game itself shows it to everyone.
    /// </summary>
    internal class Whirl : MonoBehaviour
    {
        private const float Cooldown = 25f;
        private const float WindUp = 1.3f;
        private const float Dizzy = 4f;
        private const float Travel = 9.5f;
        // Players get his angle 25 times a second. Past half a turn between two of those he would
        // look like he spins backwards. This is 58 degrees, so it takes three lost ones in a row.
        private const float TurnsPerSecond = 4f;
        private const int LootHits = 4;

        private static readonly List<Whirl> all = new();
        private static readonly Collider[] near = new Collider[64];

        public BossKit Kit = null!;

        private readonly Dictionary<PlayerAvatar, float> hit = new();
        private readonly HashSet<PhysGrabObject> bumped = new();
        private EnemyRunner reaper = null!;
        private Rigidbody body = null!;
        private bool windingUp;
        private bool spinning;
        private float started;
        private float ends;
        private float next;
        private float yaw;
        private float vanillaTurnLimit;
        private bool breaksHinges;
        private bool tearsHinges;
        private Vector3 way;
        private Vector3 goal;
        private Vector3 wall;
        private Vector3 lastSpot;
        private float lastMoved;
        private float nextLoot;
        private float nextBounce;

        public bool Busy => windingUp || spinning;

        private Vector3 Spot => body.position;

        private void Awake()
        {
            reaper = GetComponent<EnemyRunner>();
            body = reaper.enemy.Rigidbody.rb;
            breaksHinges = reaper.hurtCollider.physHingeBreak;
            tearsHinges = reaper.hurtCollider.physHingeDestroy;
        }

        private void OnEnable() => all.Add(this);

        private void OnDisable()
        {
            all.Remove(this);
            if (Busy) Stop(false);
        }

        /// <summary>He is about to attack. True when he spins up instead.</summary>
        public bool SpinUp(PlayerAvatar? target)
        {
            if (Kit.Steps < 2 || Busy || Time.time < next || target == null) return false;
            if (Vector3.Distance(target.transform.position, Spot) > 9f || Walled(target)) return false;
            Begin(target.transform.position - Spot);
            return true;
        }

        private void Begin(Vector3 towards)
        {
            next = Time.time + Cooldown;
            started = Time.time;
            windingUp = true;
            way = Flat(towards);
            yaw = body.rotation.eulerAngles.y;
            vanillaTurnLimit = body.maxAngularVelocity;
            body.maxAngularVelocity = 30f;
            hit.Clear();
            bumped.Clear();
            // A door is somewhere to hide. His blade normally takes those off.
            reaper.hurtCollider.physHingeBreak = false;
            reaper.hurtCollider.physHingeDestroy = false;
            reaper.UpdateState(EnemyRunner.State.StuckAttackNotice);
        }

        /// <summary>Spinning up on the spot. No blade yet.</summary>
        public void Winding()
        {
            reaper.enemy.NavMeshAgent.Stop(0.2f);
            if (Time.time < started + WindUp) return;
            windingUp = false;
            spinning = true;
            ends = Time.time + (Kit.Steps >= 3 ? 8f : 4f);
            lastSpot = Spot;
            lastMoved = Time.time;
            reaper.enemy.NavMeshAgent.Stop(0f);
            reaper.UpdateState(EnemyRunner.State.AttackPlayer);
            // His legs can be somewhere else than his body, and then he would spin on the spot.
            reaper.enemy.NavMeshAgent.Warp(Spot, true);
            Aim();
        }

        public void Spinning()
        {
            if (Vector3.Distance(Spot, lastSpot) > 0.7f)
            {
                lastSpot = Spot;
                lastMoved = Time.time;
            }
            if (Time.time > ends || Time.time > lastMoved + 1f)
            {
                Stop(true);
                return;
            }

            EnemyNavMeshAgent agent = reaper.enemy.NavMeshAgent;
            agent.OverrideAgent(Travel, 60f, 0.2f);
            // Fast enough as it is, the speed he bought stays out of it.
            agent.Agent.speed = Travel;
            reaper.enemy.Rigidbody.OverrideFollowPosition(0.2f, Travel + 1f);
            if (Kit.Steps >= 5) OffTheOthers();
            Vector3 left = goal - Spot;
            left.y = 0f;
            if (Time.time > nextBounce && (left.magnitude < 0.8f || Time.time > lastMoved + 0.4f))
            {
                if (Time.time > lastMoved + 0.4f) agent.Warp(Spot, true);
                Bounce(wall);
            }
            agent.SetDestination(goal);
            if (Time.time > nextLoot) SpareTheLoot();
        }

        /// <summary>The blade got someone. He goes off the other way, so nobody is ground up in a corner.</summary>
        public void Hit(PlayerAvatar player)
        {
            // The host hears about one hit for as long as they touch.
            bool again = hit.TryGetValue(player, out float when) && Time.time < when + 0.5f;
            hit[player] = Time.time;
            if (spinning && !again) Bounce(Flat(Spot - player.transform.position));
        }

        private void Bounce(Vector3 off)
        {
            nextBounce = Time.time + 0.25f;
            way = Vector3.Dot(way, off) < 0f ? Vector3.Reflect(way, off) : off;
            way = Quaternion.Euler(0f, Random.Range(-25f, 25f), 0f) * way;
            PlayerAvatar? someone = Kit.Steps >= 4 ? Crowd.NextPlayer(Spot, 12f, null) : null;
            if (someone != null && !JustHit(someone) && !Walled(someone))
            {
                Vector3 to = Flat(someone.transform.position - Spot);
                if (Vector3.Dot(to, off) > 0f) way = to;
            }
            Aim();
        }

        private bool JustHit(PlayerAvatar player) => hit.TryGetValue(player, out float when) && Time.time < when + 2.5f;

        // Off to wherever that way ends. Too close to a wall to get anywhere, he takes the longest way out.
        private void Aim()
        {
            if (!Crowd.OnNavMesh(Spot, 2f, out Vector3 from))
            {
                wall = -way;
                goal = Spot + way * 2f;
                return;
            }
            float far = Reach(from, way, out wall);
            if (far < 1.5f)
            {
                Vector3 first = way;
                for (int turn = 1; turn < 12; turn++)
                {
                    Vector3 other = Quaternion.Euler(0f, turn * 30f, 0f) * first;
                    float reach = Reach(from, other, out Vector3 off);
                    if (reach <= far) continue;
                    (far, way, wall) = (reach, other, off);
                }
            }
            goal = from + way * far;
        }

        // How far his body gets in a straight line, and what he bounces off when he's there.
        private static float Reach(Vector3 from, Vector3 way, out Vector3 wall)
        {
            float girth = 0.4f * BossRoundService.Tuning.Size, far = 15f;
            wall = -way;
            if (NavMesh.Raycast(from, from + way * far, out NavMeshHit edge, NavMesh.AllAreas))
            {
                far = edge.distance;
                if (Flat(edge.normal) != Vector3.zero) wall = Flat(edge.normal);
            }
            if (Physics.SphereCast(from + Vector3.up, girth, way, out RaycastHit solid, far, LayerMask.GetMask("Default", "PhysGrabObjectHinge"), QueryTriggerInteraction.Ignore))
            {
                far = solid.distance;
                if (Flat(solid.normal) != Vector3.zero) wall = Flat(solid.normal);
            }
            return Mathf.Max(far - 0.2f, 0f);
        }

        // Another one close by joins in, and when they meet they knock each other away.
        private void OffTheOthers()
        {
            foreach (Whirl other in all)
            {
                if (other == this) continue;
                Vector3 apart = Spot - other.Spot;
                if (!other.Busy && Time.time > other.next && apart.magnitude < 10f && other.reaper.currentState is EnemyRunner.State.Idle or EnemyRunner.State.Roam)
                    other.Begin(apart);
                if (!other.spinning || apart.magnitude > 2f * BossRoundService.Tuning.Size || Vector3.Dot(way, apart) > 0f) continue;
                Bounce(Flat(apart));
                other.Bounce(Flat(-apart));
            }
        }

        // The first few things in his way take the usual hits. The rest of the room gets off easy.
        private void SpareTheLoot()
        {
            nextLoot = Time.time + 0.1f;
            int count = Physics.OverlapSphereNonAlloc(Spot, 2.5f * BossRoundService.Tuning.Size, near, LayerMask.GetMask("PhysGrabObject"));
            for (int i = 0; i < count; i++)
            {
                PhysGrabObject thing = near[i].GetComponentInParent<PhysGrabObject>();
                if (thing == null || !thing.isValuable || bumped.Contains(thing)) continue;
                if (bumped.Count >= LootHits) thing.OverrideIndestructible(0.3f);
                else if (Vector3.Distance(thing.centerPoint, Spot) < 1.5f * BossRoundService.Tuning.Size) bumped.Add(thing);
            }
        }

        private void FixedUpdate()
        {
            if (!Busy) return;
            // Stunned, grabbed or on his way out: that's the end of it.
            if (reaper.currentState != (windingUp ? EnemyRunner.State.StuckAttackNotice : EnemyRunner.State.AttackPlayer))
            {
                Stop(false);
                return;
            }
            float speed = 360f * TurnsPerSecond * (windingUp ? Mathf.Clamp01((Time.time - started) / WindUp) : 1f);
            yaw += speed * Time.fixedDeltaTime;
            reaper.enemy.Rigidbody.DisableFollowRotation(0.1f, 5f);
            body.MoveRotation(Quaternion.Euler(0f, yaw, 0f));
            body.angularVelocity = Vector3.up * (speed * Mathf.Deg2Rad);
        }

        private void Stop(bool dizzy)
        {
            windingUp = false;
            spinning = false;
            next = Time.time + Cooldown;
            body.maxAngularVelocity = vanillaTurnLimit;
            reaper.hurtCollider.physHingeBreak = breaksHinges;
            reaper.hurtCollider.physHingeDestroy = tearsHinges;
            // Straight onto the timer: shorter stuns he bought don't count for this one.
            if (dizzy) reaper.enemy.StateStunned.stunTimer = Dizzy;
        }

        private bool Walled(PlayerAvatar player) =>
            Physics.Linecast(Spot + Vector3.up * 0.5f, player.transform.position + Vector3.up * 0.8f, LayerMask.GetMask("Default", "PhysGrabObjectHinge"), QueryTriggerInteraction.Ignore);

        private static Vector3 Flat(Vector3 way)
        {
            way.y = 0f;
            return way.normalized;
        }
    }
}
