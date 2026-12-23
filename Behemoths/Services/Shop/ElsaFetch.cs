using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// Elsa plays fetch. She takes what you're holding and runs off with it, and she only knows
    /// the first half of the game. Hit her and she drops it. Wait and she does too.
    /// </summary>
    internal class ElsaFetch : MonoBehaviour
    {
        private const float Reach = 2.2f;
        private const float RunFor = 15f;
        private const float Rest = 45f;

        public BossKit Kit = null!;

        private EnemyElsa elsa = null!;
        private PhysGrabObject? toy;
        private Vector3 goal;
        private float ends;
        private float next;
        private int health;

        private void Awake() => elsa = GetComponent<EnemyElsa>();

        private void OnDisable() => toy = null;

        private Vector3 Mouth => elsa.jawTransform.position + elsa.enemy.Rigidbody.transform.forward * 0.35f;

        /// <summary>She is at your feet. If you're holding something she likes, it's hers.</summary>
        public void Snatch()
        {
            if (Kit.Steps < 3 || Time.time < next || elsa.playerTarget == null || elsa.currentState != EnemyElsa.State.GoToPlayerSmall) return;
            PhysGrabObject held = elsa.playerTarget.physGrabber.grabbedPhysGrabObject;
            if (held == null || !held.isValuable || held.rb == null || held.rb.isKinematic || held.impactDetector.valuableObject == null) return;
            if (held.impactDetector.valuableObject.volumeType > ValuableVolume.Type.Medium) return;
            if (Vector3.Distance(held.centerPoint, Mouth) > Reach) return;
            next = Time.time + 1f;
            if (!Carts.Hideout(Kit.Enemy.NavMeshAgent.Agent, Kit.Position, 10f, 40f, out goal)) return;

            foreach (PhysGrabber hand in held.playerGrabbing.ToArray()) Crowd.KnockLoose(hand.playerAvatar, 1.5f);
            toy = held;
            ends = Time.time + RunFor;
            health = Kit.Enemy.HasHealth ? Kit.Enemy.Health.healthCurrent : 0;
            elsa.UpdateState(EnemyElsa.State.RoamSmall);
        }

        public bool Busy()
        {
            if (toy == null) return false;
            Kit.Enemy.Vision.DisableVision(1.5f);
            elsa.OverrideMoveSpeed(4.5f);
            Kit.Enemy.NavMeshAgent.SetDestination(goal);
            SemiFunc.EnemyCartJump(Kit.Enemy);
            Vector3 left = goal - Kit.Position;
            left.y = 0f;
            if (left.magnitude < 1.5f || Time.time > ends) Drop();
            return toy != null;
        }

        private void FixedUpdate()
        {
            if (toy == null) return;
            bool hurt = Kit.Enemy.HasHealth && Kit.Enemy.Health.healthCurrent < health;
            if (hurt || Kit.Enemy.IsStunned() || elsa.currentState != EnemyElsa.State.RoamSmall)
            {
                // Knocked out of her mouth, so this one can break.
                if (hurt) toy.OverrideIndestructible(0f);
                Drop();
                return;
            }
            // It takes a moment before everyone's hand is off it.
            if (toy.playerGrabbing.Count > 0 && Time.time < ends - RunFor + 0.5f) return;
            if (!Carry.Loot(toy, Mouth, 9f, Kit.Enemy)) Drop();
        }

        private void Drop()
        {
            toy = null;
            next = Time.time + Rest;
            SemiFunc.EnemyCartJumpReset(Kit.Enemy);
        }
    }
}
