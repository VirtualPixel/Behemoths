using System.Linq;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// Rugrat got a cart. He walks up to the handle, fills it with what he comes across, throws
    /// out of it, and runs off with it when someone gets close. Take the handle and it's yours.
    /// Runs in place of his idling and roaming; the throw itself is the game's own.
    /// </summary>
    internal class RugratCart : MonoBehaviour
    {
        private enum Job { None, WalkUp, Push, Load, Throwing }

        public BossKit Kit = null!;

        private EnemyValuableThrower rugrat = null!;
        private PhysGrabCart? cart;
        private Job job;
        private float timer;
        private float lost;
        private float belly;
        private float nextLook;
        private float nextThrow;
        private bool fleeing;
        private Vector3 goal;
        private PhysGrabObject? loot;

        public static RugratCart? Of(BossKit kit) => kit.Steps >= 3 ? kit.GetComponent<RugratCart>() : null;

        private float Hold => (cart != null && cart.isSmallCart ? 1.5f : 2f) + belly;

        private void Awake() => rugrat = GetComponent<EnemyValuableThrower>();

        private void OnDisable()
        {
            if (job != Job.None) LetGo();
        }

        /// <summary>He is holding a cart, so what he sees and hears doesn't pull him off it. He looks for himself.</summary>
        public static bool HandsFull(EnemyValuableThrower rugrat) => Of(rugrat)?.job is Job.Push or Job.Load;

        /// <summary>The thing he is about to throw came out of the cart, so that's the one he throws.</summary>
        public static bool ThrowsFromCart(EnemyValuableThrower rugrat) => Of(rugrat)?.job == Job.Throwing;

        private static RugratCart? Of(EnemyValuableThrower rugrat)
        {
            BossKit? kit = BossRoundService.IsBossLevel ? BossKit.Of(rugrat) : null;
            return kit != null ? Of(kit) : null;
        }

        /// <summary>True while the cart is what he is doing.</summary>
        public bool Busy()
        {
            if (job == Job.None && !FindOne()) return false;
            if (job == Job.Throwing) job = Job.Push;
            if (cart == null || !Carts.Free(cart) || Carts.OffLimits(cart.transform.position, cart))
            {
                LetGo();
                return false;
            }

            timer -= Time.deltaTime;
            switch (job)
            {
                case Job.WalkUp: WalkUp(); break;
                case Job.Push: Push(); break;
                case Job.Load: Load(); break;
            }
            return job is Job.WalkUp or Job.Push or Job.Load;
        }

        /// <summary>Done throwing. True when he still has a cart to get back to.</summary>
        public bool BackToCart()
        {
            if (job != Job.Throwing || cart == null || !Carts.Free(cart)) return false;
            nextThrow = Time.time + 6f;
            Go(Job.WalkUp, 10f);
            rugrat.UpdateState(EnemyValuableThrower.State.Roam);
            return true;
        }

        private bool FindOne()
        {
            if (Time.time < nextLook) return false;
            nextLook = Time.time + 2f;
            belly = Carts.Belly(Kit.Enemy);
            cart = Carts.Unattended(rugrat.enemy.NavMeshAgent.Agent, Kit.Position, 25f, 2f + belly, false);
            if (cart == null) return false;
            Carts.Take(cart);
            Go(Job.WalkUp, 15f);
            return true;
        }

        private void Go(Job next, float time)
        {
            job = next;
            timer = time;
            lost = 0f;
        }

        private void WalkUp()
        {
            if (timer <= 0f || !Carts.HandleSpot(cart!, Hold, out Vector3 spot))
            {
                LetGo();
                return;
            }
            rugrat.enemy.NavMeshAgent.SetDestination(spot);
            Vector3 off = spot - Kit.Position;
            off.y = 0f;
            if (off.magnitude > 0.8f) return;
            PickGoal();
            Go(Job.Push, 60f);
        }

        private void PickGoal()
        {
            fleeing = false;
            goal = Kit.Position;
            LevelPoint point = SemiFunc.LevelPointGet(Kit.Position, 5f, 20f);
            if (point != null && !point.Truck && !point.inStartRoom && !Carts.OffLimits(point.transform.position)) goal = point.transform.position;
        }

        private void Push()
        {
            PlayerAvatar? player = Crowd.NextPlayer(Kit.Position, 12f, null);
            bool seen = player != null && Crowd.Sees(rugrat.enemy.CenterTransform.position, player, 12f);
            if (seen && Vector3.Distance(player!.transform.position, Kit.Position) < 6f && !fleeing)
            {
                fleeing = Carts.Hideout(rugrat.enemy.NavMeshAgent.Agent, Kit.Position, 10f, 60f, out goal);
                if (!fleeing)
                {
                    // Nowhere to run with it. He'd rather have his hands free then.
                    LetGo();
                    return;
                }
            }
            else if (seen && !fleeing && Time.time > nextThrow && ThrowAt(player!)) return;

            rugrat.enemy.NavMeshAgent.SetDestination(goal);
            // As fast as a player walks a cart, a little more when he's running from one.
            rugrat.enemy.NavMeshAgent.OverrideAgent(fleeing ? 3.5f : 2f, 6f, 0.25f);

            if (Vector3.Distance(Kit.Position, goal) < 1.5f || timer <= 0f)
            {
                PickGoal();
                timer = 60f;
            }
            if (!fleeing && !seen && Time.time > nextLook && Carts.Inside(cart!).Count < 6)
            {
                nextLook = Time.time + 2f;
                loot = LooseLoot();
                if (loot != null) Go(Job.Load, 3f);
            }
        }

        private bool ThrowAt(PlayerAvatar player)
        {
            PhysGrabObject? best = Carts.Inside(cart!).OrderByDescending(Carts.Worth).FirstOrDefault(o => o.impactDetector.valuableObject.volumeType <= ValuableVolume.Type.Big);
            if (best == null) return false;
            job = Job.Throwing;
            rugrat.playerTarget = player;
            Crowd.TellTarget(rugrat.photonView, "UpdatePlayerTargetRPC", player);
            rugrat.valuableTarget = best;
            rugrat.UpdateState(EnemyValuableThrower.State.GoToTarget);
            return true;
        }

        private PhysGrabObject? LooseLoot()
        {
            var inside = Carts.Inside(cart!);
            foreach (Collider hit in Physics.OverlapSphere(cart!.transform.position, 3f, LayerMask.GetMask("PhysGrabObject")))
            {
                var valuable = hit.GetComponentInParent<ValuableObject>();
                if (valuable == null || valuable.volumeType > ValuableVolume.Type.Medium || valuable.physGrabObject.playerGrabbing.Count > 0) continue;
                if (valuable.physGrabObject.rb == null || valuable.physGrabObject.rb.isKinematic || inside.Contains(valuable.physGrabObject)) continue;
                return valuable.physGrabObject;
            }
            return null;
        }

        // Up, over, and let go. It can't break on the way, and it lands like anything you drop in.
        private void Load()
        {
            rugrat.enemy.NavMeshAgent.ResetPath();
            if (loot == null || loot.playerGrabbing.Count > 0 || timer <= 0f)
            {
                Go(Job.Push, 60f);
                return;
            }
            Vector3 to = cart!.inCart.position + Vector3.up * 1.2f - loot.centerPoint;
            var flat = new Vector3(to.x, 0f, to.z);
            loot.OverrideIndestructible(1f);
            if (flat.magnitude < 0.2f)
            {
                loot.rb.linearVelocity = Vector3.zero;
                Go(Job.Push, 60f);
                return;
            }
            loot.OverrideZeroGravity();
            loot.rb.linearVelocity = to.y > 0.3f ? Vector3.up * 3f : Vector3.ClampMagnitude(to * 4f, 3f);
        }

        private void FixedUpdate()
        {
            if (job is Job.None or Job.Throwing) return;
            // His states don't run while he's stunned, so it is noticed here.
            if (rugrat.enemy.IsStunned() || rugrat.currentState is not (EnemyValuableThrower.State.Idle or EnemyValuableThrower.State.Roam))
            {
                LetGo();
                return;
            }
            if (job != Job.Push || cart == null || !Carts.Free(cart)) return;
            Vector3 heading = rugrat.enemy.NavMeshAgent.AgentVelocity;
            heading.y = 0f;
            Vector3 facing = heading.magnitude > 0.2f ? heading : cart.transform.position - Kit.Position;
            lost = Carts.Steer(cart, Kit.Position, facing, belly) ? 0f : lost + Time.fixedDeltaTime;
            if (lost > 3f) LetGo();
        }

        private void LetGo()
        {
            job = Job.None;
            cart = null;
            loot = null;
            Carts.Drop();
            if (isActiveAndEnabled && rugrat.currentState is EnemyValuableThrower.State.Idle or EnemyValuableThrower.State.Roam)
                rugrat.UpdateState(EnemyValuableThrower.State.Leave);
        }
    }
}
