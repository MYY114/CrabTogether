using System;
using System.IO;
using UnityEngine;

namespace CrabTogether
{
    /// <summary>
    /// 把本地玩家状态采集并周期性发给对端。
    /// 快照 v2 = 基础状态(33字节) + 动画参数块 [count][hash(4)+type(1)+value(4)]×count
    /// </summary>
    internal static class PlayerSync
    {
        public const float SendInterval = 0.05f; // 20 Hz
        private static float _nextSend;
        internal static Action<BinaryWriter,Player> AppendView;

        private static Animator _cachedAnim;
        private static RuntimeAnimatorController _cachedCtrl;
        private static AnimatorControllerParameter[] _animParams;

        public static void Tick()
        {
            if (NetSession.Role == NetRole.None || NetSession.Peers.Count == 0) return;
            float now = Time.unscaledTime;
            if (now < _nextSend) return;
            _nextSend = now + SendInterval;

            Player p = Player.singlePlayer;
            if (p == null) return;
            try
            {
                NetSession.SendSnapshot(BuildSnapshot(p));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Sync] 采集快照失败: " + e.Message);
            }
        }

        private static AnimatorControllerParameter[] GetAnimParams(Animator anim)
        {
            if (anim == null) return null;
            RuntimeAnimatorController ctrl = anim.runtimeAnimatorController;
            if (ctrl == null) return null;
            if (_cachedAnim != anim || _cachedCtrl != ctrl)
            {
                _cachedAnim = anim;
                _cachedCtrl = ctrl;
                _animParams = anim.parameters;
            }
            return _animParams;
        }

        private static byte[] BuildSnapshot(Player p)
        {
            using (MemoryStream ms = new MemoryStream(256))
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write((byte)MsgType.Snapshot);

                Vector3 pos = p.transform.position;
                Vector3 vel = p.velocity;
                float yaw = p.view != null ? p.view.transform.eulerAngles.y : p.transform.eulerAngles.y;
                float speed = vel.magnitude;
                bool onGround = p.groundDetector != null && p.groundDetector.touchingGround;

                bw.Write(pos.x); bw.Write(pos.y); bw.Write(pos.z);
                bw.Write(vel.x); bw.Write(vel.y); bw.Write(vel.z);
                bw.Write(yaw);
                bw.Write(speed);
                bw.Write((byte)(onGround ? 1 : 0));   // 至此 34 字节

                // 动画参数块：只发 float / int / bool，跳过 trigger
                Animator anim = p.view != null ? p.view.anim : null;
                AnimatorControllerParameter[] prms = GetAnimParams(anim);
                int start = (int)ms.Position;
                bw.Write((byte)0); // 占位 count
                int count = 0;
                if (prms != null && anim != null)
                {
                    for (int i = 0; i < prms.Length && count < 255; i++)
                    {
                        AnimatorControllerParameter prm = prms[i];
                        float v;
                        switch (prm.type)
                        {
                            case AnimatorControllerParameterType.Float:
                                v = anim.GetFloat(prm.nameHash);
                                break;
                            case AnimatorControllerParameterType.Int:
                                v = anim.GetInteger(prm.nameHash);
                                break;
                            case AnimatorControllerParameterType.Bool:
                                v = anim.GetBool(prm.nameHash) ? 1f : 0f;
                                break;
                            default:
                                continue;
                        }
                        bw.Write(prm.nameHash);
                        bw.Write((byte)prm.type);
                        bw.Write(v);
                        count++;
                    }
                }
                if(AppendView!=null)AppendView(bw,p);
                bw.Flush();
                byte[] data = ms.ToArray();
                data[start] = (byte)count;
                return data;
            }
        }
    }
}
