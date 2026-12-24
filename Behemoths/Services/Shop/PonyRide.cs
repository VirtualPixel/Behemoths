using System.Collections.Generic;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// The Huntsman rides the Pony. It walks, he shoots. Hurt him or stun either one and he's off,
    /// and it takes him a while to try again.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    internal class PonyRide : Ride
    {
        private const float Reach = 3f;
        private const float Waits = 9f;
        private const float Rest = 25f;
        private const float BetweenShots = 5f;
        private const float Sight = 14f;

        private static readonly Dictionary<EnemyHunter, PonyRide> riders = new();

        private EnemySnatcher pony = null!;
        private EnemyHunter? hunter;
        private LayerMask bumpsInto;
        private Vector3 landing;
        private bool seated;
        private bool thrown;
        private int health;
        private float nextLook;
        private float nextShot;

        public static void ForgetLevel() => riders.Clear();

        /// <summary>The ride this Huntsman is on, or null when he's on his own two feet.</summary>
        public static PonyRide? Under(EnemyHunter hunter) => riders.Count > 0 && riders.TryGetValue(hunter, out PonyRide ride) ? ride : null;

        public static bool Ridden(EnemySnatcher pony)
        {
            foreach (PonyRide ride in riders.Values)
                if (ride.pony == pony) return true;
            return false;
        }

        private static bool Sold => BossRoundService.IsBossLevel && BossRoundService.Tuning.Shop.Count(ShopStock.Pony, Item.Rider) > 0;

        private void Awake() => pony = GetComponent<EnemySnatcher>();

        private void OnDisable()
        {
            if (passenger == null) return;
            passenger.StateStunned.Set(2f);
            LetOff();
        }

        protected override Vector3 Seat => Saddle.Point(pony);

        // Where his boots go so that his hips are on the saddle.
        private Vector3 Boots => Seat + Vector3.down * Saddle.Hips(hunter!);

        private bool PonyFit => !pony.enemy.IsStunned() && !pony.CeilingActive && !pony.DeathActive && pony.enemy.CurrentState != EnemyState.Despawn
            && pony.currentState is not (EnemySnatcher.State.Spawn or EnemySnatcher.State.Death or EnemySnatcher.State.Despawn or EnemySnatcher.State.Stun);

        private bool PonyCalm => PonyFit && pony.currentState is EnemySnatcher.State.Idle or EnemySnatcher.State.Roam && !(pony.mounting != null && pony.mounting.Driver());

        private static bool Calm(EnemyHunter one) => one.isActiveAndEnabled && one.enemy.EnemyParent.Spawned && !one.enemy.IsStunned() && !one.enemy.Health.dead
            && one.enemy.CurrentState != EnemyState.Despawn && one.currentState is EnemyHunter.State.Idle or EnemyHunter.State.Roam
            && one.enemy.Rigidbody.physGrabObject.playerGrabbing.Count == 0;

        private void Update()
        {
            if (!SemiFunc.IsMasterClientOrSingleplayer()) return;
            if (passenger == null)
            {
                if (Time.time >= nextLook && Time.time >= next && Sold) Meet();
                return;
            }
            if (hunter == null || thrown) return;
            // The saddle's taken.
            if (pony.mounting != null) pony.mounting.OverrideDisableMounting(0.2f);
            if (hunter.currentState is not (EnemyHunter.State.Aim or EnemyHunter.State.Shoot or EnemyHunter.State.ShootEnd))
                hunter.horizontalAimTarget = Quaternion.Euler(0f, pony.enemy.Rigidbody.transform.eulerAngles.y, 0f);
            if (seated) Hunt();
        }

        /// <summary>He walks up to it, and it waits for him once he's close.</summary>
        private void Meet()
        {
            nextLook = Time.time + 0.5f;
            if (!PonyCalm) return;
            EnemyHunter? close = null;
            float best = float.MaxValue;
            foreach (EnemyParent parent in EnemyDirector.instance.enemiesSpawned)
            {
                if (parent == null || parent.Enemy == null || !parent.Enemy.TryGetComponent(out EnemyHunter one) || Under(one) != null || !Calm(one)) continue;
                float away = Vector3.Distance(one.enemy.Rigidbody.transform.position, Kit.Position);
                if (away >= best) continue;
                best = away;
                close = one;
            }
            if (close == null) return;
            if (best < Reach && !Physics.Linecast(close.enemy.CenterTransform.position, pony.enemy.CenterTransform.position, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore))
            {
                GetOn(close);
                return;
            }
            if (!Crowd.OnNavMesh(Kit.Position, 2f, out Vector3 beside) || !Carts.Reachable(close.enemy.NavMeshAgent.Agent, beside)) return;
            if (close.currentState == EnemyHunter.State.Idle) close.UpdateState(EnemyHunter.State.Roam);
            else if (!close.stateImpulse) close.enemy.NavMeshAgent.SetDestination(beside);
            if (best > Waits) return;
            if (pony.currentState == EnemySnatcher.State.Roam) pony.UpdateState(EnemySnatcher.State.Idle);
            else pony.stateTimer = Mathf.Min(pony.stateTimer, pony.stateTimerMax - 1f);
        }

        private void GetOn(EnemyHunter one)
        {
            hunter = one;
            riders[one] = this;
            health = one.enemy.Health.healthCurrent;
            seated = thrown = false;
            Board(one.enemy);
            // Up there he's taller than any doorway. The pony's body is the one that has to fit.
            Rigidbody body = one.enemy.Rigidbody.rb;
            bumpsInto = body.excludeLayers;
            body.excludeLayers = bumpsInto | LayerMask.GetMask("Default", "PhysGrabObjectHinge");
            if (one.currentState != EnemyHunter.State.Idle) one.UpdateState(EnemyHunter.State.Idle);
            TakeOff();
        }

        private void FixedUpdate()
        {
            if (passenger == null || !SemiFunc.IsMasterClientOrSingleplayer()) return;
            if (thrown)
            {
                if (Hop(landing)) return;
                if (passenger.isActiveAndEnabled && passenger.EnemyParent.Spawned)
                {
                    passenger.StateStunned.Set(2f);
                    if (!passenger.Rigidbody.rb.isKinematic) passenger.Rigidbody.rb.linearVelocity = Vector3.down;
                }
                LetOff();
                return;
            }
            Enemy rider = passenger;
            if (!PonyFit || rider.IsStunned() || rider.Health.healthCurrent < health || rider.Rigidbody.physGrabObject.playerGrabbing.Count > 0)
            {
                Throw();
                return;
            }
            health = rider.Health.healthCurrent;
            Still(rider);
            if (hopping)
            {
                if (Hop(Boots, false)) return;
                hopping = false;
                seated = true;
                nextShot = Time.time + 1f;
                Saddle.Set(pony, hunter!, true);
                BehemothsNet.SendSaddle(Kit.Parent, rider.EnemyParent, true);
            }
            if (!Carry.Monster(rider, Boots - Carry.Feet(rider), 20f, Carry.Pace(Kit.Enemy), asleep: false)) LetOff();
        }

        // His own legs stay out of it, and going up and down with the pony isn't a fall.
        private void Still(Enemy rider)
        {
            rider.Rigidbody.DisableFollowPosition(0.1f, 5f);
            rider.Rigidbody.timeSinceStun = 2f;
            rider.NavMeshAgent.Disable(0.2f);
            Vector3 at = rider.Rigidbody.rb.position;
            rider.transform.position = new Vector3(at.x, pony.enemy.transform.position.y, at.z);
        }

        /// <summary>It found someone, so that's who he shoots at. Not while it has them in its mouth.</summary>
        private void Hunt()
        {
            PlayerAvatar target = pony.playerTarget;
            if (hunter!.currentState != EnemyHunter.State.Idle || Time.time < nextShot || target == null || target.isDisabled) return;
            if (pony.currentState is EnemySnatcher.State.Grab or EnemySnatcher.State.SnatchPlayerToPoint or EnemySnatcher.State.SnatchFinish
                or EnemySnatcher.State.TonguePullOut or EnemySnatcher.State.TongueRelease or EnemySnatcher.State.DefensiveGrabShake) return;
            if (!Crowd.Sees(hunter.gunAimTransform.position, target, Sight)) return;
            nextShot = Time.time + BetweenShots;
            Transform eyes = target.PlayerVisionTarget.VisionTransform;
            hunter.shootFast = false;
            hunter.investigatePoint = hunter.investigatePointTransformPrevious = eyes.position;
            hunter.investigatePointHasTransform = true;
            hunter.investigatePointTransform = eyes;
            if (SemiFunc.IsMultiplayer()) hunter.photonView.RPC("UpdateInvestigationPoint", Photon.Pun.RpcTarget.Others, eyes.position);
            hunter.UpdateState(EnemyHunter.State.Aim);
        }

        /// <summary>He wants to go look at something. It does the walking.</summary>
        public void GoLook(Vector3 at)
        {
            pony.enemy.StateInvestigate.onInvestigateTriggeredPosition = at;
            pony.OnInvestigate();
        }

        private void Throw()
        {
            Transform body = pony.enemy.Rigidbody.transform;
            landing = Kit.Position;
            foreach (Vector3 side in new[] { body.right, -body.right, -body.forward, body.forward })
            {
                if (Physics.Raycast(pony.enemy.CenterTransform.position, side, 2f, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore)) continue;
                if (!Crowd.OnNavMesh(Kit.Position + side * 1.7f, 0.8f, out Vector3 floor)) continue;
                landing = floor;
                break;
            }
            if (seated) Unseat();
            thrown = true;
            TakeOff();
        }

        private void Unseat()
        {
            seated = false;
            if (hunter == null) return;
            Saddle.Set(pony, hunter, false);
            BehemothsNet.SendSaddle(Kit.Parent, hunter.enemy.EnemyParent, false);
        }

        protected override void LetOff()
        {
            if (seated) Unseat();
            if (hunter is not null) riders.Remove(hunter);
            if (passenger != null) passenger.Rigidbody.rb.excludeLayers = bumpsInto;
            base.LetOff();
            hunter = null;
            thrown = false;
            next = Time.time + Rest;
        }
    }
}
