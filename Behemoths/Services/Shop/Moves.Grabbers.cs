using UnityEngine;

namespace Behemoths.Services.Shop
{
    internal static partial class Moves
    {
        /// <summary>The ones that get hold of you.</summary>
        private static void Grabbers()
        {
            Instead<EnemyHidden>("StateIdle", (hidden, kit) => kit.GetComponent<HiddenHands>().Busy());
            Instead<EnemyHidden>("StateRoam", (hidden, kit) => kit.GetComponent<HiddenHands>().Busy());
            Start<EnemyHidden>("StatePlayerMove", (hidden, kit) =>
            {
                if (kit.Steps < 2) return;
                Enemy? monster = Crowd.NearestMonster(kit, kit.Position, 60f, 6f);
                if (monster != null && Crowd.OnNavMesh(monster.transform.position, 3f, out Vector3 spot)) hidden.agentDestination = spot;
            });
            // Remembered on the way in, because being picked up makes you let go.
            Start<EnemyHidden>("StatePlayerNotice", (hidden, kit) => kit.Done.Clear());
            During<EnemyHidden>("StatePlayerGoTo", (hidden, kit) =>
            {
                PhysGrabObject? held = kit.Steps >= 2 && hidden.playerTarget != null ? hidden.playerTarget.physGrabber.grabbedPhysGrabObject : null;
                if (held == null || held.isEnemy || held.isPlayer || held.isCart || held.rb == null || held.rb.isKinematic || kit.Done.Contains(held)) return;
                kit.Done.Clear();
                kit.Done.Add(held);
            });
            During<EnemyHidden>("StatePlayerMove", (hidden, kit) =>
            {
                if (kit.Done.Count == 0 || kit.Done[0] is not PhysGrabObject loot || loot == null) return;
                // From the first tug until it has landed again.
                loot.OverrideIndestructible(2f);
                if (loot.playerGrabbing.Count > 0) return;
                Vector3 to = kit.Position + Vector3.up * 1.5f - hidden.transform.forward - loot.centerPoint;
                if (to.magnitude > 8f)
                {
                    kit.Done.Clear();
                    return;
                }
                loot.OverrideZeroGravity();
                loot.rb.linearVelocity = Vector3.ClampMagnitude(to * 4f, 7f);
            });

            During<EnemyHeartHugger>("StateLure", (hugger, kit) =>
            {
                if (Time.time < kit.Next) return;
                kit.Next = Time.time + 1f;
                kit.Count++;
                // One pocket every other second, so running out of the gas still saves the rest.
                bool pockets = kit.Steps >= 2 && kit.Count % 2 == 0 && hugger.playersInGas.Count > 0;
                ItemEquippable[] items = pockets ? Object.FindObjectsByType<ItemEquippable>(FindObjectsSortMode.None) : new ItemEquippable[0];
                foreach (var sniffer in hugger.playersInGas)
                {
                    if (sniffer.playerAvatar == null) continue;
                    Crowd.KnockLoose(sniffer.playerAvatar, 1f);
                    if (pockets) Crowd.EmptyPocket(sniffer.playerAvatar, items);
                }
            });
        }
    }
}
