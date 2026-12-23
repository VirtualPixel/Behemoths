using System.Linq;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>Bella gives a gnome, a duck or a tick a ride, and it hops off at you when she goes for you.</summary>
    internal class BellaRide : MonoBehaviour
    {
        private const float PickUp = 7f;
        private const float Longest = 60f;
        private const float Rest = 40f;

        public BossKit Kit = null!;

        private EnemyTricycle bella = null!;
        private Transform? seat;
        private Enemy? passenger;
        private bool hopping;
        private Vector3 takeOff;
        private Vector3 landing;
        private float hopped;
        private float ends;
        private float next;

        private void Awake() => bella = GetComponent<EnemyTricycle>();

        private void OnDisable() => LetOff();

        /// <summary>The top of the saddle. It moves and grows with the tricycle you see.</summary>
        private Vector3 Seat
        {
            get
            {
                if (seat == null) seat = bella.visuals.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "seat");
                return seat != null ? seat.TransformPoint(0f, 0.06f, -0.14f) : Kit.Enemy.CenterTransform.position;
            }
        }

        private bool Driving => bella.currentState is EnemyTricycle.State.Idle or EnemyTricycle.State.Roam or EnemyTricycle.State.RoamAggro
            or EnemyTricycle.State.Investigate or EnemyTricycle.State.BellRing or EnemyTricycle.State.BellRing2 or EnemyTricycle.State.BellRing3
            or EnemyTricycle.State.StateBeforeAttack or EnemyTricycle.State.AttackTell or EnemyTricycle.State.AttackTellShort;

        private void FixedUpdate()
        {
            if (!SemiFunc.IsMasterClientOrSingleplayer() || Kit.Steps < 3) return;
            if (passenger == null)
            {
                if (Time.time < next || !Driving || Kit.Enemy.IsStunned()) return;
                next = Time.time + 1f;
                Enemy? walker = Crowd.Others(Kit, Kit.Position, PickUp).FirstOrDefault(e => Carry.Loafing(e, true));
                if (walker == null || Physics.Linecast(Kit.Enemy.CenterTransform.position, walker.CenterTransform.position, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore)) return;
                passenger = walker;
                ends = Time.time + Longest;
                Bump(false);
                return;
            }
            if (hopping)
            {
                Hop();
                return;
            }
            if (bella.currentState is EnemyTricycle.State.Attack or EnemyTricycle.State.AttackShort)
            {
                HopOff(bella.playerTarget != null && !bella.playerTarget.isDisabled ? bella.playerTarget : Nearest());
                return;
            }
            Quaternion ahead = Quaternion.Euler(0f, Kit.Enemy.Rigidbody.transform.eulerAngles.y, 0f);
            if (!Driving || Kit.Enemy.IsStunned() || Time.time > ends || !Carry.Monster(passenger, Seat - Carry.Feet(passenger) + Vector3.down * Belly(passenger), 10f, Carry.Pace(Kit.Enemy), ahead)) LetOff();
        }

        // A tick's legs go down either side of the saddle, so it is the belly that sits on it.
        private static float Belly(Enemy rider) => rider.TryGetComponent(out EnemyTick tick) ? 0.16f * tick.anim.transform.lossyScale.y : 0f;

        // She also swings at nobody in particular, with you standing right there.
        private PlayerAvatar? Nearest()
        {
            Vector3 eyes = Kit.Enemy.CenterTransform.position;
            return GameDirector.instance.PlayerList.Where(p => p != null && !p.isDisabled && Crowd.Sees(eyes, p, 10f))
                .OrderBy(p => Vector3.Distance(eyes, p.transform.position)).FirstOrDefault();
        }

        /// <summary>That's its stop: right in front of you. It is awake a second after it lands.</summary>
        private void HopOff(PlayerAvatar? target)
        {
            takeOff = passenger!.Rigidbody.rb.position + Carry.Feet(passenger);
            Vector3 to = target != null ? target.transform.position - takeOff : Vector3.zero;
            to.y = 0f;
            Vector3 spot = takeOff + to.normalized * Mathf.Clamp(to.magnitude - 1.2f, 0f, 10f);
            if (target == null || !Crowd.OnNavMesh(new Vector3(spot.x, target.transform.position.y, spot.z), 1.5f, out landing))
            {
                LetOff();
                return;
            }
            hopping = true;
            hopped = Time.time;
        }

        private void Hop()
        {
            float flight = 0.4f + Vector3.Distance(takeOff, landing) / 12f, along = (Time.time - hopped) / flight;
            Vector3 speed = (landing - takeOff) / flight + Vector3.up * (4f * (1f - 2f * along) / flight);
            Vector3 at = Vector3.Lerp(takeOff, landing, along) + Vector3.up * (4f * along * (1f - along));
            if (along < 1f && Carry.Monster(passenger, at - Carry.Feet(passenger!), 20f, speed)) return;
            if (passenger != null && along >= 1f) passenger.Rigidbody.rb.linearVelocity = Vector3.down;
            LetOff();
        }

        private void LetOff()
        {
            hopping = false;
            if (passenger == null) return;
            Bump(true);
            passenger = null;
            next = Time.time + Rest;
        }

        // Two bodies in one place would throw each other around the room.
        private void Bump(bool solid)
        {
            Collider[] own = Kit.Enemy.Rigidbody.GetComponentsInChildren<Collider>();
            foreach (Collider theirs in passenger!.Rigidbody.GetComponentsInChildren<Collider>())
                foreach (Collider mine in own) Physics.IgnoreCollision(mine, theirs, !solid);
        }
    }
}
