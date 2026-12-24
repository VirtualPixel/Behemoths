using System.Linq;
using UnityEngine;

namespace Behemoths.Services.Shop
{
    /// <summary>
    /// How the Huntsman looks on the Pony, on every machine. His hips are pinned to its back, his
    /// legs go down its sides, and the rest of him turns to whatever he's aiming at.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    internal class Saddle : MonoBehaviour
    {
        // Off his model: hips above the ground, and from there to the top of his hat.
        private const float HipHeight = 0.74f;
        private const float Torso = 1.65f;
        private const float HalfHead = 0.3f;
        private const float Waist = 0.17f;
        private const float Back = 0.2f;

        private EnemyHunter hunter = null!;
        private EnemySnatcher? pony;
        private Transform look = null!, torso = null!;
        private Transform[] legs = null!;
        private Vector3[] legHome = null!;
        private bool on;
        private float grip;
        private float duck, duckSpeed;
        private readonly RaycastHit[] roofs = new RaycastHit[32];

        private static EnemySnatcher? measured;
        private static Transform? spine;

        /// <summary>The top of its back. Moves and grows with the pony you see.</summary>
        public static Vector3 Point(EnemySnatcher pony)
        {
            Transform back = Spine(pony);
            return back.position + back.up * (Back * back.lossyScale.y);
        }

        public static float Hips(EnemyHunter hunter) => HipHeight * hunter.enemyHunterAnim.transform.lossyScale.y;

        // The first one is the pony itself, the others with that name are its poses.
        private static Transform Spine(EnemySnatcher pony)
        {
            if (measured == pony && spine != null) return spine;
            measured = pony;
            spine = pony.snatcherVisuals.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Spine Main") ?? pony.enemy.CenterTransform;
            return spine;
        }

        public static void Set(EnemySnatcher pony, EnemyHunter hunter, bool on)
        {
            if (!hunter.TryGetComponent(out Saddle saddle))
            {
                if (!on) return;
                saddle = hunter.gameObject.AddComponent<Saddle>();
                saddle.Learn(hunter);
            }
            saddle.on = on;
            if (on) saddle.pony = pony;
        }

        private void Learn(EnemyHunter who)
        {
            hunter = who;
            look = who.enemyHunterAnim.transform;
            torso = who.verticalAimTransform.parent;
            legs = look.GetComponentsInChildren<Transform>(true).Where(t => t.name is "[LEG RIGHT]" or "[LEG LEFT]").OrderByDescending(t => t.name).ToArray();
            legHome = legs.Select(l => l.localPosition).ToArray();
        }

        private void OnDisable()
        {
            on = false;
            grip = 0f;
            Stand();
        }

        private void Stand()
        {
            pony = null;
            duck = duckSpeed = 0f;
            torso.localRotation = Quaternion.identity;
            for (int i = 0; i < legs.Length; i++) legs[i].SetLocalPositionAndRotation(legHome[i], Quaternion.identity);
        }

        private void LateUpdate()
        {
            if (pony is null) return;
            grip = Mathf.MoveTowards(grip, on && pony != null ? 1f : 0f, Time.deltaTime * 5f);
            if (grip <= 0f || pony == null)
            {
                grip = 0f;
                Stand();
                return;
            }

            Transform back = Spine(pony);
            float size = look.lossyScale.y;
            Vector3 seat = Point(pony), ahead = Vector3.ProjectOnPlane(back.forward, Vector3.up).normalized;
            if (ahead == Vector3.zero) return;
            Quaternion straight = Quaternion.LookRotation(ahead);
            // It rears up and he hangs on, but he doesn't lie on his back.
            Quaternion lean = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, back.up), 30f);

            Quaternion facing = lean * Quaternion.Euler(0f, look.eulerAngles.y, 0f);
            look.rotation = Quaternion.Slerp(look.rotation, facing, grip);
            look.position = Vector3.Lerp(look.position, seat - look.up * (HipHeight * size), grip);

            duck = Mathf.SmoothDamp(duck, Low(seat, ahead, size), ref duckSpeed, 0.12f);
            torso.localRotation = Quaternion.Euler(duck * grip, 0f, 0f);

            // Knees out and a bit forward. The hips stay with the pony when he turns.
            for (int i = 0; i < legs.Length; i++)
            {
                float side = legs[i].name == "[LEG RIGHT]" ? 1f : -1f;
                Transform frame = legs[i].parent;
                Quaternion hang = lean * straight * Quaternion.Euler(-30f, 0f, 28f * side);
                Vector3 hip = seat + lean * straight * new Vector3(0.16f * side * size, 0f, 0f);
                Quaternion rotation = Quaternion.Slerp(frame.rotation, hang, grip);
                Vector3 at = Vector3.Lerp(frame.TransformPoint(legHome[i]), hip - hang * new Vector3(0f, HipHeight * size, 0f), grip);
                legs[i].SetPositionAndRotation(at, rotation);
            }
        }

        /// <summary>How far he bends down for what's overhead, here and where they'll be in a moment.</summary>
        private float Low(Vector3 seat, Vector3 ahead, float size)
        {
            float tall = Torso * size, room = tall;
            Vector3 soon = Vector3.ProjectOnPlane(pony!.enemy.Rigidbody.velocity, Vector3.up) * 0.7f;
            // One long box from below the saddle, all the way to where they'll be. Rays miss a doorway.
            float below = 0.5f * size;
            Vector3 first = seat - ahead * (0.2f * size), last = seat + ahead * tall + soon, way = last - first;
            Vector3 box = new(0.1f, 0.05f, way.magnitude / 2f);
            int found = Physics.BoxCastNonAlloc((first + last) / 2f + Vector3.down * below, box, Vector3.up, roofs, Quaternion.LookRotation(way), below + tall, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < found; i++)
            {
                // Anything lower than this and the pony's own head doesn't fit under it either.
                float over = roofs[i].distance - below;
                if (over > 0.2f * size && roofs[i].collider.GetComponentInParent<EnemyParent>() == null) room = Mathf.Min(room, over);
            }
            if (room >= tall) return 0f;
            // He folds at the waist, and lying forward it's the back of his head that sticks up.
            float head = HalfHead * size, up = tall - Waist * size, reach = Mathf.Sqrt(up * up + head * head);
            return Mathf.Clamp((Mathf.Acos(Mathf.Clamp((room - Waist * size - 0.25f) / reach, -1f, 1f)) + Mathf.Atan2(head, up)) * Mathf.Rad2Deg, 0f, 100f);
        }
    }
}
