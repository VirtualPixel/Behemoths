using System.Collections.Generic;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// The extra lasers. Level, at chest height, spread evenly around the room with his own one.
    /// Duck and they go over you. Every player with the mod draws them and only ever hurts
    /// themselves; without the mod there is nothing there.
    /// </summary>
    internal class ClownLasers : MonoBehaviour
    {
        // Crouched you are 0.43 tall and standing 1.7, so this misses the one and not the other.
        private const float Height = 0.95f;
        private const float Thickness = 0.24f;
        private const float PlayerRadius = 0.2f;
        private const float Reach = 10f;
        private const float WindUp = 1.5f;
        private const float Burn = 2.5f;
        // His own beam sweeps at about sixty.
        private const float TurnSpeed = 25f;
        private const int Damage = 30;

        public BossKit Kit = null!;

        /// <summary>Where his target has been, for aimlock.</summary>
        public readonly List<(float Time, Vector3 Position)> Trail = new();

        private EnemyBeamer clown = null!;
        private readonly List<LineRenderer> lines = new();
        private float[] lengths = new float[0];
        private Vector3 center;
        private float yaw;
        private float turn;
        private float firedAt = -100f;
        private float nextLook;
        private bool hit;
        private float nextCut, nextOwn;
        private int cutter;

        private void Awake() => clown = GetComponent<EnemyBeamer>();

        private void OnDisable() => Hide();

        public void Fire(int lasers, float facing, bool turns)
        {
            center = Kit.Position;
            if (Physics.Raycast(center + Vector3.up * 0.5f, Vector3.down, out RaycastHit floor, 4f, LayerMask.GetMask("Default"))) center = floor.point;
            center += Vector3.up * Height;
            yaw = facing;
            turn = turns ? TurnSpeed : 0f;
            firedAt = Time.time;
            nextLook = 0f;
            hit = false;
            lengths = new float[lasers];
            while (lines.Count < lasers) lines.Add(NewLine());
        }

        private LineRenderer NewLine()
        {
            var line = new GameObject("Behemoth laser").AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.useWorldSpace = true;
            line.positionCount = 2;
            // His own beam's material. No light and no sound of their own: five of those would cost.
            LineRenderer own = clown.laser.GetComponentInChildren<LineRenderer>(true);
            line.sharedMaterial = own.sharedMaterial;
            line.colorGradient = own.colorGradient;
            line.textureMode = own.textureMode;
            return line;
        }

        private Vector3 Direction(int laser) => Quaternion.Euler(0f, yaw + 360f / (lengths.Length + 1) * (laser + 1), 0f) * Vector3.forward;

        private void Update()
        {
            float age = Time.time - firedAt;
            bool stopped = clown.currentState != EnemyBeamer.State.AttackStart && clown.currentState != EnemyBeamer.State.Attack && age > 0.5f;
            if (lengths.Length == 0 || stopped || age > WindUp + Burn)
            {
                Hide();
                return;
            }

            bool burning = age > WindUp;
            if (burning) yaw += turn * Time.deltaTime;
            if (Time.time > nextLook)
            {
                nextLook = Time.time + 0.05f;
                for (int i = 0; i < lengths.Length; i++)
                    lengths[i] = Physics.Raycast(center, Direction(i), out RaycastHit wall, Reach, LayerMask.GetMask("Default")) ? wall.distance : Reach;
            }

            for (int i = 0; i < lines.Count; i++)
            {
                lines[i].enabled = i < lengths.Length;
                if (i >= lengths.Length) continue;
                lines[i].SetPosition(0, center);
                lines[i].SetPosition(1, center + Direction(i) * lengths[i]);
                // Hair thin and blinking while it only warns.
                lines[i].widthMultiplier = burning ? Thickness : Mathf.PingPong(age * 0.12f, 0.03f) + 0.01f;
            }
            if (burning && !hit) Touch();
            if (burning && SemiFunc.IsMasterClientOrSingleplayer() && Time.time > nextCut) Cut();
        }

        // One laser at a time. Not the first moment of the burn, so you see it eat into the wall.
        private void Cut()
        {
            nextCut = Time.time + 0.25f;
            if (Time.time - firedAt < WindUp + 0.5f || Order(Kit.Steps) is not { } order) return;
            cutter = (cutter + 1) % lengths.Length;
            WallHoles.Hit(order, center, Direction(cutter), Reach);
        }

        /// <summary>His own beam, for the steps where it cuts.</summary>
        public void CutWith(Transform beam)
        {
            // Its own timer. The other lasers used to take every turn.
            if (Time.time < nextOwn || Order(Kit.Steps) is not { } order) return;
            nextOwn = Time.time + 0.2f;
            // From his body. Close to a wall his nose is already in it.
            Vector3 out_ = beam.position - Kit.Position;
            float nose = new Vector2(out_.x, out_.z).magnitude;
            WallHoles.Hit(order, beam.position - beam.forward * nose, beam.forward, Reach + nose);
        }

        private const int FirstCut = 3;

        // Small round ones first, then doors. Six is plenty, more than that and it's one big room
        // with some pillars in it.
        private static readonly float[] rounds = { 1f, 0.7f };
        private static readonly HoleOrder[] orders =
        {
            Round(0.6f, 0.4f),
            Round(0.9f, 0.6f, 0.4f),
            Round(HoleOrder.TooNarrow, 0.9f, 0.6f, 0.4f),
            new("Clown", 3, 6f, true, new Vector2(1.7f, 2.3f), new Vector2(1.7f, 2f), new Vector2(HoleOrder.ForCart, 1.6f), new Vector2(HoleOrder.TooNarrow, 1.8f)) { Rounds = rounds },
            new("Clown", 4, 6f, true, new Vector2(2.2f, 2.4f), new Vector2(1.7f, 2.3f), new Vector2(1.7f, 2f), new Vector2(HoleOrder.ForCart, 1.6f), new Vector2(HoleOrder.TooNarrow, 1.8f)) { Rounds = rounds },
            new("Clown", 6, 6f, true, new Vector2(2.7f, 2.6f), new Vector2(2.2f, 2.4f), new Vector2(1.7f, 2.3f), new Vector2(1.7f, 2f), new Vector2(HoleOrder.ForCart, 1.6f), new Vector2(HoleOrder.TooNarrow, 1.8f)) { Rounds = rounds },
        };

        private static HoleOrder Round(params float[] sizes) => new("Clown", 3, 6f, false) { Rounds = sizes };

        internal static HoleOrder? Order(int steps) => steps < FirstCut ? null : orders[Mathf.Min(steps - FirstCut, orders.Length - 1)];

        private void Touch()
        {
            PlayerAvatar player = PlayerAvatar.instance;
            if (player == null || player.isDisabled) return;
            Vector3 feet = player.transform.position;
            float tall = player.isCrouching || player.isCrawling || player.isTumbling ? 0.45f : 1.7f;
            if (feet.y > center.y + Thickness / 2f || feet.y + tall < center.y - Thickness / 2f) return;

            var to = new Vector3(feet.x - center.x, 0f, feet.z - center.z);
            for (int i = 0; i < lengths.Length; i++)
            {
                Vector3 along = Direction(i);
                float reach = Vector3.Dot(to, along);
                if (reach < 0f || reach > lengths[i] || (to - along * reach).magnitude > Thickness / 2f + PlayerRadius) continue;
                Burned(player, along);
                return;
            }
        }

        // One hit for the whole volley, and none if his own beam just had you.
        private void Burned(PlayerAvatar player, Vector3 along)
        {
            hit = true;
            HurtCollider own = clown.laser.hurtCollider;
            if (own != null && own.isActiveAndEnabled && !own.CanHit(player.gameObject, own.playerDamageCooldown, false, player.transform.position, HurtCollider.HitType.Player)) return;

            // On the host the damage patch adds the boss part. Nobody adds it for a guest.
            int damage = SemiFunc.IsMasterClientOrSingleplayer() ? Damage : BossRoundService.BoostHit(Damage, player.playerHealth.maxHealth);
            player.playerHealth.Hurt(damage, true, SemiFunc.EnemyGetIndex(Kit.Enemy));
            player.tumble.TumbleRequest(true, false);
            player.tumble.TumbleOverrideTime(2f);
            Crowd.Toss(player, along * 5f);
        }

        /// <summary>
        /// Where the target was a moment ago. The moment is long enough that walking sideways keeps
        /// you out of a beam this size, and standing still doesn't.
        /// </summary>
        public Vector3 WhereItWas(PlayerAvatar player)
        {
            float delay = Safe / Walk;
            Trail.Add((Time.time, player.transform.position));
            while (Trail.Count > 1 && Trail[1].Time <= Time.time - delay) Trail.RemoveAt(0);
            return Trail[0].Position;
        }

        private const float Walk = 2f;
        /// <summary>Degrees a second. Walking circles around him at three meters is about this fast.</summary>
        private const float AimlockTurn = 38f;

        // From the middle of the beam to the middle of a Semibot it just misses, and some to spare.
        private static float Safe => 0.25f * Mathf.Max(1f, BossRoundService.Tuning.Size) + PlayerRadius + 0.35f;

        /// <summary>
        /// Where he faces next frame. Turning back would run you into where you were, so while you keep
        /// moving the beam stays beside you, on the side it came from.
        /// </summary>
        public float Aimlock(PlayerAvatar player, float now)
        {
            Vector3 was = WhereItWas(player) - Kit.Position, at = player.transform.position - Kit.Position;
            float to = Mathf.Atan2(was.x, was.z) * Mathf.Rad2Deg, straight = Mathf.Atan2(at.x, at.z) * Mathf.Rad2Deg;
            float walked = 0f;
            for (int i = 1; i < Trail.Count; i++) walked += Vector3.Distance(Trail[i - 1].Position, Trail[i].Position);
            if (walked < Safe * 0.6f) return Mathf.MoveTowardsAngle(now, to, AimlockTurn * Time.deltaTime);

            float side = Mathf.DeltaAngle(straight, now) < 0f ? -1f : 1f;
            // His nose swings wide and the turn lags, so more room than the beam alone needs, and
            // it looks at where you'll be in a moment.
            float beside = Mathf.Atan2(Safe * 1.5f, new Vector2(at.x, at.z).magnitude) * Mathf.Rad2Deg;
            Vector3 soon = at + Going() * 0.35f;
            float toward = Mathf.DeltaAngle(straight, Mathf.Atan2(soon.x, soon.z) * Mathf.Rad2Deg) * side;
            beside += Mathf.Clamp(toward, 0f, 30f);
            if (Mathf.DeltaAngle(straight, to) * side < beside) to = straight + side * beside;
            bool backing = Mathf.DeltaAngle(now, to) * side > 0f;
            return Mathf.MoveTowardsAngle(now, to, (backing ? AimlockTurn * 2f : AimlockTurn) * Time.deltaTime);
        }

        // Meters a second over the last tenth or so.
        private Vector3 Going()
        {
            (float time, Vector3 at) = Trail[Trail.Count - 1];
            for (int i = Trail.Count - 2; i >= 0; i--)
                if (time - Trail[i].Time > 0.12f) return Vector3.ProjectOnPlane(at - Trail[i].Position, Vector3.up) / (time - Trail[i].Time);
            return Vector3.zero;
        }

        private void Hide()
        {
            lengths = new float[0];
            foreach (LineRenderer line in lines)
                if (line != null) line.enabled = false;
        }
    }
}
