using Behemoths.Configuration;
using UnityEngine;

namespace Behemoths.Services
{
    /// <summary>
    /// Rides on a boss's body and shakes the camera while the boss moves nearby, so a Behemoth
    /// is felt through the walls before it is seen. Camera shake is local, so every player
    /// running the mod gets their own, and each can turn theirs off. Lives on the enemy's own
    /// object, so it goes away with the level.
    /// </summary>
    internal class BehemothTremor : MonoBehaviour
    {
        private const float Interval = 0.45f;
        private const float MinSpeed = 1f;
        private const float NearDistance = 3f;
        private const float FarDistance = 14f;
        private const float Duration = 0.3f;

        private EnemyParent? _parent;
        private Rigidbody? _rb;
        private float _timer;

        public void Setup(EnemyParent parent, Rigidbody rb)
        {
            _parent = parent;
            _rb = rb;
        }

        private void Update()
        {
            if (_parent == null || _rb == null || !_parent.Spawned) return;

            _timer -= Time.deltaTime;
            if (_timer > 0f) return;
            _timer = Interval;

            if (!PluginConfig.BossTremors.Value) return;
            if (_rb.velocity.sqrMagnitude < MinSpeed * MinSpeed) return;

            var director = GameDirector.instance;
            if (director == null || director.CameraShake == null) return;

            // Bigger boss, heavier footfall. Size comes from the level's tuning rather than
            // the local config, so the shake matches the monster the host actually made.
            float strength = 1.2f * BossRoundService.Tuning.Size;
            director.CameraShake.ShakeDistance(strength, NearDistance, FarDistance, _rb.position, Duration);
        }
    }
}
