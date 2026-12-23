using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// Shadow Child holds your eyes. Runs on each player's own machine, since that is where the
    /// camera is, so it takes the mod to feel it. You can still walk, and anything between you and
    /// it lets you go.
    /// </summary>
    internal class GazeHold : MonoBehaviour
    {
        // It needs 3.3 seconds to charge and you walk 2 meters a second.
        private const float CoverReach = 4f;
        private const float LongestHold = 4f;
        private const float Grace = 5f;

        public BossKit Kit = null!;

        private EnemyThinMan shadow = null!;
        private bool holding;
        private float since;
        private float freeUntil;

        private void Awake() => shadow = GetComponent<EnemyThinMan>();

        private void OnDisable() => holding = false;

        private void Update()
        {
            if (!BossRoundService.IsBossLevel || Kit.Steps == 0) return;
            bool looking = shadow.currentState == EnemyThinMan.State.OnScreen && Kit.Enemy.OnScreen.OnScreenLocal && InSight() && Picked();
            if (!looking || CameraTaken())
            {
                if (holding) LetGo();
                return;
            }
            if (Time.time < freeUntil) return;

            if (!holding)
            {
                if (!CoverNearby())
                {
                    // Nowhere to go, so no deal. Asked again in a second, not every frame.
                    freeUntil = Time.time + 1f;
                    return;
                }
                holding = true;
                since = Time.time;
            }
            else if (Time.time > since + LongestHold)
            {
                LetGo();
                return;
            }
            float pull = Kit.Steps >= 2 ? 3.5f : 2f;
            CameraAim.Instance.AimTargetSoftSet(Kit.Enemy.CenterTransform.position, 0.1f, pull, pull * 3f, gameObject, 90);
        }

        private void LetGo()
        {
            holding = false;
            freeUntil = Time.time + Grace;
        }

        // Its own target, and from the last step on one more, whoever is closest to it.
        private bool Picked()
        {
            PlayerAvatar me = PlayerAvatar.instance;
            if (me == null || me.isDisabled) return false;
            return shadow.playerTarget == me || (Kit.Steps >= 3 && Crowd.NextPlayer(Kit.Position, 20f, shadow.playerTarget) == me);
        }

        // The Peeper asks for the camera too, and it asked first.
        private bool CameraTaken()
        {
            CameraAim aim = CameraAim.Instance;
            return aim.AimTargetActive || (aim.AimTargetSoftTimer > 0f && aim.AimTargetSoftObject != null && aim.AimTargetSoftObject != gameObject);
        }

        private bool InSight() => Open(PlayerAvatar.instance.PlayerVisionTarget.VisionTransform.position);

        private bool Open(Vector3 eyes) => !Physics.Linecast(eyes, Kit.Enemy.CenterTransform.position, out RaycastHit hit, SemiFunc.LayerMaskGetVisionObstruct())
            || hit.transform.CompareTag("Player") || hit.transform.GetComponentInParent<EnemyParent>() == Kit.Parent;

        private bool CoverNearby()
        {
            Vector3 feet = PlayerAvatar.instance.transform.position;
            Vector3 eyes = PlayerAvatar.instance.PlayerVisionTarget.VisionTransform.position - feet;
            for (int i = 0; i < 12; i++)
                for (float far = 2f; far <= CoverReach; far += 2f)
                {
                    Vector3 step = Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward * far;
                    if (Physics.Raycast(feet + Vector3.up * 0.5f, step, far, LayerMask.GetMask("Default"))) break;
                    if (!Open(feet + step + eyes)) return true;
                }
            return false;
        }
    }
}
