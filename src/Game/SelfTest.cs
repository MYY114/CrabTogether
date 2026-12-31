using System.Collections.Generic;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CrabTogether
{
    /// <summary>
    /// 自检（仅测试用，配置 [测试] SelfTestPuppet=true 开启）：
    /// 不用第二个账号，直接把本地玩家复制成一个假对端，用来验证远端模型克隆 + 动画参数同步链路。
    /// 假对端不进入 NetSession.Peers，不会影响联网收发。
    /// </summary>
    internal static class SelfTest
    {
        public const ulong SelfTestKey = 0xFFFF000000000001UL;

        private static float _next;
        public static RemotePeer Peer;

        public static void Tick()
        {
            if (Plugin.SelfTestPuppet == null || !Plugin.SelfTestPuppet.Value)
            {
                Peer = null;
                return;
            }
            float now = Time.unscaledTime;
            if (now < _next) return;
            _next = now + 0.05f;

            Player p = Player.singlePlayer;
            if (p == null || p.view == null)
            {
                Peer = null;
                return;
            }
            if (Peer == null)
            {
                Peer = new RemotePeer { Id = new CSteamID(1UL), Name = "假人自检" };
                Plugin.Log.LogInfo("[自检] 启动 puppet 自检：将在本地玩家前方 3 米生成克隆体");
            }

            Peer.Scene = SceneManager.GetActiveScene().name;
            Vector3 fwd = p.view.transform.forward;
            Peer.Pos = p.transform.position + fwd * 3f;
            Peer.Vel = Vector3.zero;
            Peer.Yaw = p.view.transform.eulerAngles.y;
            Peer.Speed = 0f;
            Peer.OnGround = true;
            Peer.HasSnapshot = true;
            Peer.LastSnapshotTime = now;
            Peer.AnimParams = CollectAnimParams(p.view.anim);
        }

        private static AnimParam[] CollectAnimParams(Animator anim)
        {
            if (anim == null) return null;
            AnimatorControllerParameter[] prms;
            try { prms = anim.parameters; }
            catch { return null; }
            List<AnimParam> list = new List<AnimParam>();
            for (int i = 0; i < prms.Length; i++)
            {
                AnimatorControllerParameter prm = prms[i];
                AnimParam ap;
                ap.Hash = prm.nameHash;
                ap.Type = (byte)prm.type;
                switch (prm.type)
                {
                    case AnimatorControllerParameterType.Float:
                        ap.Value = anim.GetFloat(prm.nameHash);
                        break;
                    case AnimatorControllerParameterType.Int:
                        ap.Value = anim.GetInteger(prm.nameHash);
                        break;
                    case AnimatorControllerParameterType.Bool:
                        ap.Value = anim.GetBool(prm.nameHash) ? 1f : 0f;
                        break;
                    default:
                        continue;
                }
                list.Add(ap);
            }
            return list.ToArray();
        }
    }
}
