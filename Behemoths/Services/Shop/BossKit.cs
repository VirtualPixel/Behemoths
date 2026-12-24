using System.Collections.Generic;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// What one boss carries: which customer it is, its vanilla numbers, and the little its own
    /// ability has to remember between two moves. Sits on the monster and goes when it goes.
    /// </summary>
    internal class BossKit : MonoBehaviour
    {
        private static readonly Dictionary<Enemy, BossKit> kits = new();
        private static readonly Dictionary<MonoBehaviour, BossKit?> byPart = new();

        /// <summary>Speed bought, as a multiplier, for the monsters that bought any.</summary>
        public static readonly Dictionary<EnemyNavMeshAgent, float> Speed = new();

        public Enemy Enemy = null!;
        public EnemyParent Parent = null!;
        public Kind Kind = null!;

        // The ability's own notes. Each one uses them its own way.
        public int Count;
        public bool Flag;
        public float Next;
        public PlayerAvatar? Player;
        public readonly List<Object> Done = new();

        private float sight;
        private float hearing;
        private float gone;
        private float goneMax;
        private Transform? pull;
        private Vector3 pullSize;
        private FloaterAttackLogic? lift;
        private float liftRange;

        /// <summary>How far along its own ability is. 0 when it never bought it.</summary>
        public int Steps => BossRoundService.Tuning.Shop.Count(Kind, Item.Special);

        public Vector3 Position => Enemy.HasRigidbody ? Enemy.Rigidbody.transform.position : Enemy.transform.position;

        private float Bought(Item item) => BossRoundService.Tuning.Shop.Total(Kind, item);

        public static BossKit? Of(Enemy? enemy) => enemy != null && kits.TryGetValue(enemy, out BossKit kit) ? kit : null;

        /// <summary>The kit a monster's brain, or any other part of it, belongs to. Null unless it is a boss.</summary>
        public static BossKit? Of(MonoBehaviour part)
        {
            if (byPart.TryGetValue(part, out BossKit? kit)) return kit;
            // The thrown head lives on its own, away from the body.
            EnemyParent parent = part is EnemyBombThrowerHead head ? head.controller.enemy.EnemyParent : part.GetComponentInParent<EnemyParent>(true);
            kit = parent != null ? Of(parent.Enemy) : null;
            // Not a boss yet is not an answer worth keeping.
            if (kit != null) byPart[part] = kit;
            return kit;
        }

        public static void ForgetLevel()
        {
            kits.Clear();
            byPart.Clear();
            Carts.ForgetLevel();
            TrudgeDents.ForgetLevel();
            Moves.ForgetLevel();
            BlackHole.ForgetLevel();
            HiddenHands.ForgetLevel();
            HidingPlace.ForgetLevel();
            PonyRide.ForgetLevel();
            Speed.Clear();
            Crowd.ForgetLevel();
        }

        /// <summary>
        /// Runs on every spawn. Everything is set from the vanilla number, so it can run as often
        /// as it likes.
        /// </summary>
        public static void Equip(EnemyParent parent, Enemy enemy)
        {
            if (!kits.TryGetValue(enemy, out BossKit kit))
            {
                Kind? kind = KindOf(parent);
                if (kind == null) return;
                kit = enemy.gameObject.AddComponent<BossKit>();
                kit.Enemy = enemy;
                kit.Parent = parent;
                kit.Kind = kind;
                kit.Measure();
                kits[enemy] = kit;
                if (kind.Id == "Beamer") kit.gameObject.AddComponent<ClownLasers>().Kit = kit;
                if (kind.Id == "ValuableThrower") kit.gameObject.AddComponent<RugratCart>().Kit = kit;
                if (kind.Id == "Hidden") kit.gameObject.AddComponent<HiddenHands>().Kit = kit;
                if (kind.Id == "Elsa") kit.gameObject.AddComponent<ElsaFetch>().Kit = kit;
                if (kind.Id == "Tricycle") kit.gameObject.AddComponent<BellaRide>().Kit = kit;
                if (kind.Id == "Snatcher") kit.gameObject.AddComponent<PonyRide>().Kit = kit;
                if (kind.Id == "Runner") kit.gameObject.AddComponent<Whirl>().Kit = kit;
                if (kind.Id == "ThinMan") kit.gameObject.AddComponent<GazeHold>().Kit = kit;
            }
            kit.Forget();
            if (SemiFunc.IsMasterClientOrSingleplayer()) kit.Dress();
        }

        private void Forget()
        {
            Count = 0;
            Flag = false;
            Next = 0f;
            Player = null;
            Done.Clear();
        }

        private void Measure()
        {
            if (Enemy.HasVision) sight = Enemy.Vision.VisionDistance;
            if (Enemy.HasStateInvestigate) hearing = Enemy.StateInvestigate.rangeMultiplier;
            gone = Parent.DespawnedTimeMin;
            goneMax = Parent.DespawnedTimeMax;
            var slam = Parent.GetComponentInChildren<SlowWalkerAttack>(true);
            if (slam != null)
            {
                pull = slam.vacuumSphere;
                pullSize = pull.localScale;
            }
            lift = Parent.GetComponentInChildren<FloaterAttackLogic>(true);
            if (lift != null) liftRange = lift.range;
        }

        private void Dress()
        {
            if (Enemy.HasVision) Enemy.Vision.VisionDistance = sight + Bought(Item.Sight);
            if (Enemy.HasStateInvestigate) Enemy.StateInvestigate.rangeMultiplier = hearing * (1f + Bought(Item.Hearing) / 100f);
            if (Enemy.HasNavMeshAgent && Bought(Item.Speed) > 0f) Speed[Enemy.NavMeshAgent] = 1f + Bought(Item.Speed) / 100f;
            // The game reads the pull's size as how far away it catches a player.
            if (pull != null) pull.localScale = pullSize + Vector3.one * Bought(Item.Range);
            if (lift != null) lift.range = liftRange + Bought(Item.Range);

            ShopReceipt shop = BossRoundService.Tuning.Shop;
            float sooner = 1f - shop.Total(ShopStock.Everyone, Item.Rest) / 100f;
            Parent.DespawnedTimeMin = gone * sooner;
            Parent.DespawnedTimeMax = goneMax * sooner;
            // Longer than any level lasts. The game's own pause is minutes at most.
            if (shop.Count(ShopStock.Everyone, Item.Overtime) > 0) Parent.SpawnedTimerPause(36000f);
        }

        public float StunTime(float time) => time * (1f - Bought(Item.Stun) / 100f);

        /// <summary>Extra meters for the distance checks ReachPatch already looks after.</summary>
        public static float ThrowRange(Enemy enemy)
        {
            BossKit? kit = Of(enemy);
            return kit != null && kit.Kind.Id == "ValuableThrower" ? kit.Bought(Item.Range) : 0f;
        }

        private static Kind? KindOf(EnemyParent parent)
        {
            foreach (MonoBehaviour part in parent.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (part == null) continue;
                string name = part.GetType().Name;
                foreach (Kind kind in ShopStock.Kinds)
                    if (name == (kind.Id == "Head" ? "EnemyHeadController" : "Enemy" + kind.Id)) return kind;
            }
            return null;
        }
    }
}
