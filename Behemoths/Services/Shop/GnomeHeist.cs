using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// Gnomes steal a cart. Two on the handle, the rest along the sides, off to a room without you
    /// in it, and then they hack at what's inside. It takes at least three of them, so thinning
    /// them out stops it, and so does a hand on the cart.
    /// </summary>
    internal class GnomeHeist : MonoBehaviour
    {
        private enum Job { None, WalkUp, Push, Hack }

        private const int Needed = 3;
        private const int Crew = 6;
        private const float HackEvery = 3f;
        /// <summary>Most of the cart's worth one theft can cost you.</summary>
        private const float HackShare = 0.35f;

        private readonly List<EnemyGnome> crew = new();
        private PhysGrabCart? cart;
        private Job job;
        private float timer;
        private float lost;
        private float belly;
        private float nextLook;
        private float nextHack;
        private EnemyGnome? swinger;
        private float swingUntil;
        private Vector3 hideout;
        private float worth;
        private float lastWorth;

        private static GnomeHeist? instance;

        private static GnomeHeist Here()
        {
            if (instance == null) instance = EnemyGnomeDirector.instance.gameObject.AddComponent<GnomeHeist>();
            return instance;
        }

        /// <summary>True while this gnome is working and shouldn't be wandering.</summary>
        public static bool Drives(EnemyGnome gnome, BossKit kit)
        {
            if (kit.Steps < 3 || EnemyGnomeDirector.instance == null) return false;
            GnomeHeist heist = Here();
            if (heist.job == Job.None) heist.Plan(gnome);
            if (heist.job == Job.None || !heist.crew.Contains(gnome)) return false;
            if (gnome == heist.swinger && Time.time < heist.swingUntil) gnome.UpdateState(EnemyGnome.State.Attack);
            return true;
        }

        /// <summary>Eyes on the job. On their own they turn to the middle of the group, so away from the cart.</summary>
        public static bool Faces(EnemyGnome gnome, BossKit kit)
        {
            if (instance == null || instance.job == Job.None || instance.cart == null || !instance.crew.Contains(gnome)) return false;
            Transform frame = instance.cart.transform;
            Vector3 toCart = frame.position - Feet(gnome), look = toCart;
            if (instance.job == Job.Push && toCart.magnitude < instance.Hold + 1.5f) look = frame.forward;
            else if (instance.job != Job.Hack && gnome.enemy.Rigidbody.rb.linearVelocity.magnitude > 0.3f) look = gnome.enemy.Rigidbody.rb.linearVelocity;
            look.y = 0f;
            if (look.sqrMagnitude < 0.01f) return false;
            gnome.rotationTarget = Quaternion.LookRotation(look);
            gnome.rotationTransform.rotation = SemiFunc.SpringQuaternionGet(gnome.rotationSpring, gnome.rotationTarget);
            return true;
        }

        private float Hold => (cart != null && cart.isSmallCart ? 1.5f : 2f) + belly;

        private static bool Fit(EnemyGnome gnome) =>
            gnome != null && gnome.isActiveAndEnabled && !gnome.enemy.IsStunned() && gnome.enemy.EnemyParent.Spawned && !gnome.enemy.Health.dead;

        private void Plan(EnemyGnome gnome)
        {
            if (Time.time < nextLook || EnemyGnomeDirector.instance.currentState != EnemyGnomeDirector.State.Idle) return;
            nextLook = Time.time + 2f;
            crew.Clear();
            crew.AddRange(EnemyGnomeDirector.instance.gnomes.Where(Fit).Take(Crew));
            if (crew.Count < Needed) return;

            belly = Carts.Belly(gnome.enemy);
            Vector3 position = gnome.enemy.Rigidbody.transform.position;
            cart = Carts.Unattended(gnome.enemy.NavMeshAgent.Agent, position, 30f, 2f + belly, true);
            if (cart == null) return;
            Carts.Take(cart);
            Go(Job.WalkUp, 20f);
        }

        private void Go(Job next, float time)
        {
            job = next;
            timer = time;
            lost = 0f;
        }

        private void Update()
        {
            if (job == Job.None) return;
            crew.RemoveAll(g => !Fit(g));
            // Someone got hit, picked up or spotted. All of them drop it and mean business.
            if (EnemyGnomeDirector.instance.currentState is EnemyGnomeDirector.State.AttackSet or EnemyGnomeDirector.State.AttackPlayer or EnemyGnomeDirector.State.AttackValuable)
            {
                Scatter();
                return;
            }
            if (crew.Count < Needed || cart == null || !Carts.Free(cart) || Carts.OffLimits(cart.transform.position, cart))
            {
                Scatter();
                return;
            }

            timer -= Time.deltaTime;
            switch (job)
            {
                case Job.WalkUp: WalkUp(); break;
                case Job.Push: Push(); break;
                case Job.Hack: Hack(); break;
            }
        }

        private void WalkUp()
        {
            if (timer <= 0f || !Carts.HandleSpot(cart!, Hold, out Vector3 spot))
            {
                Scatter();
                return;
            }
            crew[0].enemy.NavMeshAgent.SetDestination(spot);
            StandAround(1);
            Vector3 off = spot - Feet(crew[0]);
            off.y = 0f;
            int close = crew.Count(g => Vector3.Distance(Feet(g), cart!.transform.position) < Hold + 1.5f);
            if (off.magnitude > 0.6f || close < Needed) return;
            if (!Carts.Hideout(crew[0].enemy.NavMeshAgent.Agent, cart!.transform.position, 10f, 50f, out hideout))
            {
                Scatter();
                return;
            }
            Go(Job.Push, 60f);
        }

        private void Push()
        {
            EnemyGnome driver = crew[0];
            driver.enemy.NavMeshAgent.SetDestination(hideout);
            driver.enemy.NavMeshAgent.OverrideAgent(1.8f, 6f, 0.25f);
            StandAround(1);
            foreach (EnemyGnome gnome in crew.Skip(1)) gnome.enemy.NavMeshAgent.OverrideAgent(3f, 10f, 0.25f);

            if (timer > 0f && lost < 3f && Vector3.Distance(Feet(driver), hideout) > 2f) return;
            // There, or as far as it goes. Same work either way.
            worth = lastWorth = Worth();
            nextHack = Time.time + HackEvery;
            cart!.cartActive = false;
            Go(Job.Hack, 60f);
        }

        private void FixedUpdate()
        {
            if (job != Job.Push || crew.Count == 0 || !Fit(crew[0]) || cart == null || !Carts.Free(cart)) return;
            // The handle belongs to whoever is at it. When the driver drops, the next one has to
            // get there first, and until then the cart just rolls.
            Vector3 feet = Feet(crew[0]);
            if (Vector3.Distance(feet, cart.transform.position) > Hold + 1.5f)
            {
                lost += Time.fixedDeltaTime;
                return;
            }
            Vector3 heading = crew[0].enemy.NavMeshAgent.AgentVelocity;
            heading.y = 0f;
            Vector3 facing = heading.magnitude > 0.2f ? heading : cart.transform.position - feet;
            lost = Carts.Steer(cart, feet, facing, belly) ? 0f : lost + Time.fixedDeltaTime;
        }

        // The second one takes the other half of the handle, the rest line up along the sides.
        private void StandAround(int from)
        {
            Transform frame = cart!.transform;
            float side = 0.8f + belly;
            for (int i = from; i < crew.Count; i++)
            {
                Vector3 place = i == 1
                    ? frame.position - frame.forward * Hold + frame.right * (0.4f + belly)
                    : frame.position + frame.right * (i % 2 == 0 ? side : -side) + frame.forward * (0.6f * ((i - 2) / 2) - 0.3f);
                if (Crowd.OnNavMesh(place, 1f, out Vector3 spot)) crew[i].enemy.NavMeshAgent.SetDestination(spot);
            }
        }

        // One swing at a time. The swing is theirs, the damage is the game's own smallest break,
        // sound and noise included, so you can follow it. The cart itself is never touched.
        private void Hack()
        {
            StandAround(0);
            if (Time.time < nextHack) return;
            nextHack = Time.time + HackEvery;

            float now = Worth();
            bool hitByItself = now < lastWorth - 1f;
            List<PhysGrabObject> loot = Carts.Inside(cart!);
            if (timer <= 0f || loot.Count == 0 || now <= worth * (1f - HackShare))
            {
                Scatter();
                return;
            }

            // Started from its own state and asked for again until the arm moves, like the game does it.
            swinger = crew[Random.Range(0, crew.Count)];
            swingUntil = Time.time + 0.4f;
            if (!hitByItself)
            {
                PhysGrabObject thing = loot[Random.Range(0, loot.Count)];
                thing.impactDetector.BreakLight(thing.centerPoint, true);
            }
            lastWorth = Worth();
        }

        private float Worth() => Carts.Inside(cart!).Sum(Carts.Worth);

        private static Vector3 Feet(EnemyGnome gnome) => gnome.enemy.Rigidbody.transform.position;

        private void Scatter()
        {
            job = Job.None;
            crew.Clear();
            cart = null;
            Carts.Drop();
        }
    }
}
