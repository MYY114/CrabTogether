using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CrabTogether
{
    /// <summary>
    /// CrabTogether 入口插件：Steam、局域网发现与 IP 直连。
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.crabtogether.mod";
        public const string PluginName = "CrabTogether";
        public const string PluginVersion = "0.11.0";

        internal static ManualLogSource Log;
        internal static Plugin Instance;

        internal static ConfigEntry<float> AutoContinueSeconds;
        internal static ConfigEntry<bool> AutoCreateLobby;
        internal static ConfigEntry<bool> SelfTestPuppet;

        private bool _autoContinueDone;
        private bool _autoLobbyTried;
        private float _titleEnterTime = -1f;
        private string _lastScene = "";

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            WorldSync.Install();
            RespawnGuard.Install();
            TeamLife.Install();
            TideItems.Install();
            NetSession.OnRoomEnded+=TideTravel.Reset;
            AutoContinueSeconds = Config.Bind("测试", "AutoContinueSeconds", 0f, "进入标题界面后自动开始新游戏的等待秒数，0=关闭（仅自动化测试用）");
            AutoCreateLobby = Config.Bind("测试", "AutoCreateLobby", false, "进入标题界面后自动创建联机房间（仅自动化测试用）");
            SelfTestPuppet = Config.Bind("测试", "SelfTestPuppet", false, "在本地玩家前方生成一个假对端克隆体，验证远端模型/动画链路（仅自动化测试用）");
            Log.LogInfo("CrabTogether v" + PluginVersion + " loaded.");
        }

        private void Update()
        {
            try
            {
                string scene = SceneManager.GetActiveScene().name;
                if (scene != _lastScene)
                {
                    _lastScene = scene;
                    if (scene == "Title")
                    {
                        _titleEnterTime = Time.unscaledTime;
                        _autoContinueDone = false;
                    }
                    Log.LogInfo("[场景] -> " + scene);
                    NetSession.OnSceneChanged(scene);
                }

                if (!_autoContinueDone && AutoContinueSeconds.Value > 0f && scene == "Title"
                    && StartScreen.instance != null && Time.unscaledTime - _titleEnterTime >= AutoContinueSeconds.Value)
                {
                    _autoContinueDone = true;
                    AutoStartNewGame();
                }

                if (!_autoLobbyTried && AutoCreateLobby.Value && scene == "Title" && NetSession.IsSteamReady()
                    && NetSession.Role == NetRole.None && Time.unscaledTime - _titleEnterTime >= 3f)
                {
                    _autoLobbyTried = true;
                    Log.LogInfo("[测试] 自动创建联机房间");
                    NetSession.CreateLobby();
                }

                NetSession.Tick();
                TeamLife.Tick();
                WorldSync.Tick();
                PlayerSync.Tick();
                SelfTest.Tick();
                RemotePuppet.Tick();
                TideTravel.Tick();
                TideItems.Tick();
            }
            catch (Exception e)
            {
                Log.LogError("[CT] Update 异常: " + e);
            }
        }

        private void AutoStartNewGame()
        {
            try
            {
                StartScreen ss = StartScreen.instance;
                SaveMenu sm = ss.savemenu;
                if (GameManager.instance == null)
                {
                    Log.LogWarning("[测试] GameManager 为空，跳过自动开始");
                    return;
                }
                if (sm != null && sm.usedSlots > 0)
                {
                    Log.LogInfo("[测试] 自动继续上次存档");
                    ss.LoadLastUsedSlot();
                }
                else
                {
                    Log.LogInfo("[测试] 自动开始新游戏");
                    ss.VeryFirstNewGame();
                }
            }
            catch (Exception e)
            {
                Log.LogError("[测试] 自动开始失败: " + e);
            }
        }

        private void LateUpdate(){ TeamLife.LateTick(); WorldSync.BossTick(); }

        private void OnGUI()
        {
            ModMenu.Draw();
        }

        private void OnApplicationQuit()
        {
            if (NetSession.Direct != null) NetSession.Leave();
            LanRooms.Close();
        }
    }
}
