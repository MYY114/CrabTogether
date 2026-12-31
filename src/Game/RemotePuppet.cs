using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CrabTogether
{
    /// <summary>
    /// 远程玩家可视化：克隆本地玩家的 PlayerView 模型（保留 Animator），
    /// 每帧同步位置/朝向，并把对端发来的动画参数写进克隆体 Animator（动作来自对端本人）。
    /// 克隆失败时退回占位胶囊。
    /// </summary>
    internal static class RemotePuppet
    {
        private class Visual
        {
            public GameObject Root;
            public GameObject Model;
            public TextMesh Label;
            public Animator Anim;
            public HashSet<int> ValidHashes;
            public Vector3 DisplayPos;
            public bool HasPos;
            public float DisplayYaw;
            public bool RealModel;
            public bool PendingActivate;
            public int CreatedFrame;
        }

        private static readonly Dictionary<ulong, Visual> _visuals = new Dictionary<ulong, Visual>();
        private static Font _font;
        private static int _lastSpawn = -1;

        public static void Tick()
        {
            RemotePeer fake = SelfTest.Peer;

            // 清理已断开的对端
            List<ulong> gone = null;
            foreach (var kv in _visuals)
            {
                if (NetSession.Peers.ContainsKey(kv.Key)) continue;
                if (fake != null && kv.Key == SelfTest.SelfTestKey) continue;
                if (gone == null) gone = new List<ulong>();
                gone.Add(kv.Key);
            }
            if (gone != null)
            {
                foreach (ulong id in gone)
                {
                    RemoveVisual(id);
                }
            }

            Camera cam = Camera.main;
            float dt = Time.unscaledDeltaTime;
            float kPos = 1f - Mathf.Exp(-14f * dt);
            float kRot = 1f - Mathf.Exp(-10f * dt);
            string localScene = SceneManager.GetActiveScene().name;

            foreach (var kv in NetSession.Peers)
            {
                UpdatePeer(kv.Key, kv.Value, cam, kPos, kRot, localScene);
            }
            if (fake != null)
            {
                UpdatePeer(SelfTest.SelfTestKey, fake, cam, kPos, kRot, localScene);
            }
        }

        private static void RemoveVisual(ulong id)
        {
            Visual v;
            if (!_visuals.TryGetValue(id, out v)) return;
            if (v.Root != null) UnityEngine.Object.Destroy(v.Root);
            _visuals.Remove(id);
        }

        private static void UpdatePeer(ulong key, RemotePeer peer, Camera cam, float kPos, float kRot, string localScene)
        {
            Visual v;
            if (peer.Scene != localScene || !peer.HasSnapshot || Player.singlePlayer == null || Player.singlePlayer.view == null)
            {
                if (_visuals.TryGetValue(key,out v) && v.Root!=null && v.Root.activeSelf)
                {
                    v.Root.SetActive(false);
                    v.HasPos=false;
                }
                return;
            }
            if (!_visuals.TryGetValue(key, out v) || v.Root == null)
            {
                if (_lastSpawn == Time.frameCount) return;
                _lastSpawn = Time.frameCount;
                // 场景切换后旧显示对象会随场景销毁，这里重建
                v = Create(peer);
                _visuals[key] = v;
            }

            // 克隆体创建后等下一帧（脚本和物理组件已真正销毁）再激活
            if (v.PendingActivate && Time.frameCount > v.CreatedFrame)
            {
                v.PendingActivate = false;
                if (v.Model != null && !v.Model.activeSelf) v.Model.SetActive(true);
                if (v.Anim != null)
                {
                    try
                    {
                        v.ValidHashes = new HashSet<int>();
                        AnimatorControllerParameter[] pms = v.Anim.parameters;
                        for (int i = 0; i < pms.Length; i++) v.ValidHashes.Add(pms[i].nameHash);
                    }
                    catch (Exception e) { Plugin.Log.LogWarning("[Puppet] 激活后读取动画参数失败: " + e.Message); }
                }
                Plugin.Log.LogInfo("[Puppet] 克隆体已激活: " + peer.Name);
            }

            // 用速度做一点外推，弥补 20Hz 更新间隔；速度很小时不外推，避免原地漂移
            float since = Mathf.Clamp(Time.unscaledTime - peer.LastSnapshotTime, 0f, 0.2f);
            Vector3 target = peer.Vel.sqrMagnitude > 0.01f ? peer.Pos + peer.Vel * since : peer.Pos;
            if (!v.HasPos)
            {
                v.DisplayPos = target;
                v.DisplayYaw = peer.Yaw;
                v.HasPos = true;
            }
            v.DisplayPos = Vector3.Lerp(v.DisplayPos, target, kPos);
            v.DisplayYaw = Mathf.LerpAngle(v.DisplayYaw, peer.Yaw, kRot);
            v.Root.transform.position = v.DisplayPos;
            v.Root.transform.rotation = Quaternion.Euler(0f, v.DisplayYaw, 0f);

            if (v.Label != null && cam != null)
            {
                v.Label.transform.rotation = cam.transform.rotation;
            }

            // 把对端发来的动画参数写到克隆体上
            if (v.Anim != null && peer.AnimParams != null && v.ValidHashes != null)
            {
                try
                {
                    AnimParam[] list = peer.AnimParams;
                    for (int i = 0; i < list.Length; i++)
                    {
                        AnimParam ap = list[i];
                        if (!v.ValidHashes.Contains(ap.Hash)) continue;
                        switch ((AnimatorControllerParameterType)ap.Type)
                        {
                            case AnimatorControllerParameterType.Float:
                                v.Anim.SetFloat(ap.Hash, ap.Value);
                                break;
                            case AnimatorControllerParameterType.Int:
                                v.Anim.SetInteger(ap.Hash, (int)ap.Value);
                                break;
                            case AnimatorControllerParameterType.Bool:
                                v.Anim.SetBool(ap.Hash, ap.Value != 0f);
                                break;
                        }
                    }
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("[Puppet] 应用动画参数异常: " + e.Message);
                }
            }

            if (!v.Root.activeSelf) v.Root.SetActive(true);
        }

        private static Visual Create(RemotePeer peer)
        {
            GameObject root = new GameObject("CT_Remote_" + peer.Name);
            GameObject model = null;
            Animator anim = null;
            bool realModel = false;
            bool pendingActivate = false;

            try
            {
                Player sp = Player.singlePlayer;
                if (sp != null && sp.view != null)
                {
                    GameObject src = sp.view.gameObject;
                    // 先把源物体临时停用，这样 Instantiate 出来的克隆体不会执行任何 Awake/OnEnable；
                    // 同一帧内马上恢复，玩家无感
                    bool srcWasActive = src.activeSelf;
                    if (srcWasActive) src.SetActive(false);
                    try
                    {
                        model = UnityEngine.Object.Instantiate(src, root.transform, false);
                    }
                    finally
                    {
                        if (srcWasActive) src.SetActive(true);
                    }
                    model.name = "Model";
                    model.transform.localPosition = Vector3.zero;
                    model.transform.localRotation = Quaternion.identity;

                    // 去掉所有行为脚本（克隆体从未 Awake，直接销毁最干净，没有 OnDestroy 副作用）
                    foreach (MonoBehaviour mb in model.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if (mb != null) UnityEngine.Object.Destroy(mb);
                    }
                    // 先拆关节再拆刚体：有 CharacterJoint 时 Rigidbody 是拆不掉的
                    foreach (Joint j in model.GetComponentsInChildren<Joint>(true))
                    {
                        if (j != null) UnityEngine.Object.Destroy(j);
                    }
                    foreach (Rigidbody rb in model.GetComponentsInChildren<Rigidbody>(true))
                    {
                        if (rb != null) UnityEngine.Object.Destroy(rb);
                    }
                    foreach (Collider c in model.GetComponentsInChildren<Collider>(true))
                    {
                        if (c != null) UnityEngine.Object.Destroy(c);
                    }
                    foreach (AudioSource au in model.GetComponentsInChildren<AudioSource>(true))
                    {
                        if (au != null) UnityEngine.Object.Destroy(au);
                    }

                    anim = model.GetComponentInChildren<Animator>(true);
                    if (anim != null)
                    {
                        // 克隆体的控制器若为空，用本地玩家当前控制器兜底
                        if (anim.runtimeAnimatorController == null && sp.view.anim != null)
                        {
                            anim.runtimeAnimatorController = sp.view.anim.runtimeAnimatorController;
                        }
                        anim.applyRootMotion = false;
                        realModel = true;
                    }
                    // 下一帧再激活克隆体，确保上面销毁的组件已经真正移除
                    pendingActivate = true;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Puppet] 克隆玩家模型失败，改用占位胶囊: " + e);
                model = null;
                anim = null;
                realModel = false;
            }

            if (model == null)
            {
                model = CreatePlaceholderBody(root);
            }

            GameObject labelGo = new GameObject("Name");
            labelGo.transform.SetParent(root.transform, false);
            labelGo.transform.localPosition = new Vector3(0f, 2.0f, 0f);
            TextMesh tm = labelGo.AddComponent<TextMesh>();
            if (_font == null)
            {
                _font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "Arial" }, 36);
            }
            if (_font != null) tm.font = _font;
            tm.fontSize = 36;
            tm.characterSize = 0.06f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = Color.white;
            tm.text = peer.Name;
            MeshRenderer mr = labelGo.GetComponent<MeshRenderer>();
            if (mr != null && _font != null) mr.sharedMaterial = _font.material;

            Visual v = new Visual
            {
                Root = root,
                Model = model,
                Label = tm,
                Anim = anim,
                RealModel = realModel,
                PendingActivate = pendingActivate,
                CreatedFrame = Time.frameCount
            };
            if (anim != null)
            {
                try
                {
                    v.ValidHashes = new HashSet<int>();
                    AnimatorControllerParameter[] pms = anim.parameters;
                    for (int i = 0; i < pms.Length; i++) v.ValidHashes.Add(pms[i].nameHash);
                }
                catch (Exception e) { Plugin.Log.LogWarning("[Puppet] 读取动画参数失败: " + e.Message); }
            }
            Plugin.Log.LogInfo("[Puppet] 创建远程玩家显示: " + peer.Name + (realModel ? " (真实模型+动画)" : " (占位胶囊)") + " 参数数=" + (v.ValidHashes != null ? v.ValidHashes.Count : 0));
            return v;
        }

        private static GameObject CreatePlaceholderBody(GameObject root)
        {
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            UnityEngine.Object.Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = new Vector3(0.45f, 0.55f, 0.45f);
            body.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            Renderer rend = body.GetComponent<Renderer>();
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Standard");
            Material mat = new Material(shader);
            mat.color = new Color(1f, 0.55f, 0.15f, 0.95f);
            rend.material = mat;
            return body;
        }
    }
}
