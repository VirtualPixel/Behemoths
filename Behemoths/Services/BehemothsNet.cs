using Photon.Pun;
using UnityEngine;

namespace Behemoths.Services
{
    /// <summary>
    /// The mod's own way of telling the room what the host rolled. It rides on PunManager's
    /// PhotonView, the one view every machine in the lobby already shares, so nothing here has
    /// to track view ids of its own. Both calls go out buffered: a player who joins halfway
    /// through a boss level is told exactly what everyone else was told when the level began.
    ///
    /// Only the host sends. Both receivers are gated on the master client, so a player in the
    /// room cannot declare a boss level or crown a monster.
    /// </summary>
    internal class BehemothsNet : MonoBehaviour
    {
        private const string LevelRpc = nameof(BehemothsLevelRPC);
        private const string BossRpc = nameof(BehemothsBossRPC);

        private static BehemothsNet? instance;

        /// <summary>
        /// Attach to PunManager's object. Called from its Start, which is where the game
        /// resolves the view we send through.
        /// </summary>
        public static void Attach(PunManager manager)
        {
            if (instance != null || manager == null || manager.photonView == null) return;
            instance = manager.gameObject.AddComponent<BehemothsNet>();
            // PUN caches which components a view dispatches to when the view wakes up, and
            // this one arrives long after that, so the cache has to be rebuilt or the calls
            // land on a view that does not know about them.
            manager.photonView.RefreshRpcMonoBehaviourCache();
            Plugin.LogInfo("[Net] boss state channel attached to PunManager");
        }

        private static PhotonView? View =>
            PunManager.instance != null ? PunManager.instance.photonView : null;

        // Only the host sends, and only the host may clear the room's standing copy, so the
        // check belongs here rather than at each call.
        private static bool Reachable =>
            SemiFunc.IsMultiplayer() && PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient
            && View != null && View.ViewID != 0;

        /// <summary>
        /// Host: drop the monsters the last level named. Called once, as the new level is
        /// rolled; without it the room keeps every Behemoth of the run and hands the pile to
        /// the next person who joins.
        /// </summary>
        public static void ClearBosses()
        {
            if (!Reachable) return;
            PhotonNetwork.RemoveBufferedRPCs(View!.ViewID, BossRpc);
            PhotonNetwork.RemoveBufferedRPCs(View!.ViewID, nameof(BehemothsHoleRPC));
        }

        /// <summary>
        /// Host: tell the room what this level is. Sent at every level start, boss or not, so a
        /// client never carries the last level's verdict into this one, and again when the
        /// numbers are retuned mid-level so a later joiner is shown the numbers in force. The
        /// standing copy is replaced rather than added to.
        /// </summary>
        public static void SendLevel(int levelSerial, bool isBossLevel, BossTuning tuning)
        {
            if (!Reachable) return;
            PhotonView view = View!;
            PhotonNetwork.RemoveBufferedRPCs(view.ViewID, LevelRpc);
            view.RPC(LevelRpc, RpcTarget.OthersBuffered, levelSerial, isBossLevel, tuning.Pack());
        }

        /// <summary>
        /// Host: name a monster the room should treat as a Behemoth. Stamped with the level it
        /// belongs to, because the room hands a joiner its standing messages in its own order
        /// and a monster must not be credited to the wrong level. Who sent it counts as part of
        /// that stamp, and comes off the message itself.
        /// </summary>
        public static void SendBoss(int levelSerial, EnemyParent parent)
        {
            if (!Reachable || parent == null || parent.photonView == null) return;
            View!.RPC(BossRpc, RpcTarget.OthersBuffered, levelSerial, parent.photonView.ViewID);
        }

        [PunRPC]
        private void BehemothsLevelRPC(int levelSerial, bool isBossLevel, float[] numbers, PhotonMessageInfo _info = default)
        {
            if (!SemiFunc.MasterOnlyRPC(_info)) return;
            BossRoundService.ClientLevel(HostOf(_info), levelSerial, isBossLevel, BossTuning.Unpack(numbers));
        }

        [PunRPC]
        private void BehemothsBossRPC(int levelSerial, int enemyParentViewID, PhotonMessageInfo _info = default)
        {
            if (!SemiFunc.MasterOnlyRPC(_info)) return;
            BossRoundService.ClientBoss(HostOf(_info), levelSerial, enemyParentViewID);
        }

        /// <summary>
        /// Host: a boss is about to fire its extra lasers. Every player's own game draws
        /// them and checks whether they hit that player.
        /// </summary>
        public static void SendVolley(EnemyParent parent, int lasers, float yaw, bool turns)
        {
            if (Reachable && parent.photonView != null)
                View!.RPC(nameof(BehemothsVolleyRPC), RpcTarget.Others, parent.photonView.ViewID, lasers, yaw, turns);
        }

        [PunRPC]
        private void BehemothsVolleyRPC(int enemyParentViewID, int lasers, float yaw, bool turns, PhotonMessageInfo _info = default)
        {
            if (!SemiFunc.MasterOnlyRPC(_info)) return;
            PhotonView? view = PhotonNetwork.GetPhotonView(enemyParentViewID);
            Shop.ClownLasers? clown = view != null ? view.GetComponentInChildren<Shop.ClownLasers>(true) : null;
            if (clown != null) clown.Fire(lasers, yaw, turns);
        }

        /// <summary>Host: another slam from the Mentalist. The bodies hit the floor for everyone, the bang is ours.</summary>
        public static void SendSlam(EnemyParent parent)
        {
            if (Reachable && parent.photonView != null)
                View!.RPC(nameof(BehemothsSlamRPC), RpcTarget.Others, parent.photonView.ViewID);
        }

        [PunRPC]
        private void BehemothsSlamRPC(int enemyParentViewID, PhotonMessageInfo _info = default)
        {
            if (!SemiFunc.MasterOnlyRPC(_info)) return;
            PhotonView? view = PhotonNetwork.GetPhotonView(enemyParentViewID);
            if (view != null) Shop.SlamSeries.Bang(view.GetComponent<EnemyParent>());
        }

        /// <summary>Host: he got on, or he's off. How that looks is done on every machine.</summary>
        public static void SendSaddle(EnemyParent pony, EnemyParent rider, bool on)
        {
            if (Reachable && pony.photonView != null && rider.photonView != null)
                View!.RPC(nameof(BehemothsSaddleRPC), RpcTarget.Others, pony.photonView.ViewID, rider.photonView.ViewID, on);
        }

        [PunRPC]
        private void BehemothsSaddleRPC(int ponyViewID, int riderViewID, bool on, PhotonMessageInfo _info = default)
        {
            if (!SemiFunc.MasterOnlyRPC(_info)) return;
            PhotonView? under = PhotonNetwork.GetPhotonView(ponyViewID), over = PhotonNetwork.GetPhotonView(riderViewID);
            EnemySnatcher? pony = under != null ? under.GetComponentInChildren<EnemySnatcher>(true) : null;
            EnemyHunter? hunter = over != null ? over.GetComponentInChildren<EnemyHunter>(true) : null;
            if (pony != null && hunter != null) Shop.Saddle.Set(pony, hunter, on);
        }

        /// <summary>Host: a hole in a wall. Buffered, so whoever joins later gets the same walls.</summary>
        public static void SendHole(int levelSerial, Shop.WallHole hole)
        {
            if (Reachable) View!.RPC(nameof(BehemothsHoleRPC), RpcTarget.OthersBuffered, levelSerial, hole.Pack());
        }

        /// <summary>Host: a burn where there was nothing to cut. Not worth keeping for who joins later.</summary>
        public static void SendScorch(int levelSerial, Vector3 at, Vector3 normal, float size)
        {
            if (Reachable) View!.RPC(nameof(BehemothsScorchRPC), RpcTarget.Others, levelSerial, at, normal, size);
        }

        [PunRPC]
        private void BehemothsScorchRPC(int levelSerial, Vector3 at, Vector3 normal, float size, PhotonMessageInfo _info = default)
        {
            if (SemiFunc.MasterOnlyRPC(_info)) Shop.WallHoles.HearScorch(HostOf(_info), levelSerial, at, normal, size);
        }

        [PunRPC]
        private void BehemothsHoleRPC(int levelSerial, float[] numbers, PhotonMessageInfo _info = default)
        {
            if (!SemiFunc.MasterOnlyRPC(_info)) return;
            Shop.WallHole? hole = Shop.WallHole.Unpack(numbers);
            if (hole != null) Shop.WallHoles.Hear(HostOf(_info), levelSerial, hole);
        }

        private static int HostOf(PhotonMessageInfo info) => info.Sender != null ? info.Sender.ActorNumber : 0;
    }
}
