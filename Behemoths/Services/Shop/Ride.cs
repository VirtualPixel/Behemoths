using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>One monster sitting on another. The one underneath does the driving and has this on it. Host only.</summary>
    internal abstract class Ride : MonoBehaviour
    {
        public BossKit Kit = null!;

        protected Enemy? passenger;
        protected bool hopping;
        protected Vector3 takeOff;
        protected float hopped;
        protected float next;

        /// <summary>The top of the saddle, wherever that is right now.</summary>
        protected abstract Vector3 Seat { get; }

        protected virtual void Board(Enemy walker)
        {
            passenger = walker;
            Bump(false);
        }

        protected void TakeOff()
        {
            takeOff = passenger!.Rigidbody.rb.position + Carry.Feet(passenger);
            hopping = true;
            hopped = Time.time;
        }

        /// <summary>One step of a hop, feet first. False once it is there, or when it can't go on.</summary>
        protected bool Hop(Vector3 to, bool asleep = true)
        {
            float flight = 0.4f + Vector3.Distance(takeOff, to) / 12f, along = (Time.time - hopped) / flight;
            if (along >= 1f || passenger == null) return false;
            Vector3 speed = (to - takeOff) / flight + Vector3.up * (4f * (1f - 2f * along) / flight);
            Vector3 at = Vector3.Lerp(takeOff, to, along) + Vector3.up * (4f * along * (1f - along));
            return Carry.Monster(passenger, at - Carry.Feet(passenger), 20f, speed, asleep: asleep);
        }

        protected virtual void LetOff()
        {
            hopping = false;
            if (passenger == null) return;
            Bump(true);
            passenger = null;
        }

        // Two bodies in one place would throw each other around the room.
        private void Bump(bool solid)
        {
            Collider[] own = Kit.Enemy.Rigidbody.GetComponentsInChildren<Collider>(true);
            foreach (Collider theirs in passenger!.Rigidbody.GetComponentsInChildren<Collider>(true))
                foreach (Collider mine in own) Physics.IgnoreCollision(mine, theirs, !solid);
        }
    }
}
