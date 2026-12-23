using UnityEngine;

namespace Behemoths.Services.Shop
{
    internal static partial class Moves
    {
        private const float AimlockTime = 4f;
        private const float AimlockRoom = 1.2f;

        /// <summary>
        /// Two attacks he takes turns with once he owns both: every laser at once with him standing
        /// still, or only his own while he walks at you. Never together.
        /// </summary>
        private static void Clown()
        {
            Start<EnemyBeamer>("StateAttackStart", (clown, kit) =>
            {
                kit.Count++;
                kit.Flag = kit.Steps >= 4 && kit.Count % 2 == 0;
                if (kit.Flag) return;
                int lasers = kit.Steps >= 3 ? 5 : kit.Steps == 2 ? 3 : 1;
                float yaw = clown.aimHorizontalTarget.eulerAngles.y;
                if (clown.playerTarget != null) yaw = Quaternion.LookRotation(clown.playerTarget.transform.position - kit.Position).eulerAngles.y;
                kit.GetComponent<ClownLasers>().Fire(lasers, yaw, kit.Steps >= 5);
                BehemothsNet.SendVolley(kit.Parent, lasers, yaw, kit.Steps >= 5);
            });
            Start<EnemyBeamer>("StateAttack", (clown, kit) =>
            {
                kit.Next = Time.time + AimlockTime;
                kit.GetComponent<ClownLasers>().Trail.Clear();
            });
            During<EnemyBeamer>("StateAttack", (clown, kit) =>
            {
                if (clown.currentState == EnemyBeamer.State.Attack && clown.stateTimer > 0f) kit.GetComponent<ClownLasers>().CutWith(clown.laserRayTransform);
                if (!kit.Flag || clown.currentState != EnemyBeamer.State.Attack || clown.playerTarget == null) return;
                bool over = Time.time >= kit.Next || clown.playerTarget.isDisabled;
                clown.aimHorizontalLerp = over ? 1f : 0f;
                if (over)
                {
                    clown.stateTimer = 0f;
                    return;
                }

                // The beam starts off to one side from the wind-up, and comes for where you were.
                float yaw = kit.GetComponent<ClownLasers>().Aimlock(clown.playerTarget, clown.horizontalRotationTarget.eulerAngles.y);
                clown.aimHorizontalTarget = Quaternion.Euler(0f, yaw, 0f);
                clown.aimHorizontalResult = 0f;
                // The beam starts at his nose, and on a boss that is more than two meters out. Any closer
                // and it starts behind you, so he comes no nearer than that and backs off if he has to.
                Vector3 nose = clown.laserStartTransform.position - kit.Position, away = kit.Position - clown.playerTarget.transform.position;
                nose.y = away.y = 0f;
                float keep = nose.magnitude + AimlockRoom;
                bool close = away.magnitude < keep;
                clown.enemy.NavMeshAgent.SetDestination(clown.playerTarget.transform.position + away.normalized * keep);
                clown.enemy.NavMeshAgent.OverrideAgent(close ? 2.5f : 1f, close ? 10f : 4f, 0.25f);
            });
        }
    }
}
