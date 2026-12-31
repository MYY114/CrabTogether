using System.Collections.Generic;
using UnityEngine;

namespace CrabTogether
{
    /// <summary>
    /// 按 F8 开关的联机面板（IMGUI）：创建/加入房间、邀请、玩家列表、聊天。
    /// </summary>
    internal static class ModMenu
    {
        private static bool _visible;
        private static string _joinId = "";
        private static string _chatInput = "";
        private static readonly List<string> _chatLog = new List<string>();
        private static Vector2 _chatScroll;
        private static Rect _rect = new Rect(14f, 14f, 490f, 440f);
        private static Font _font;
        private static int _tab = -1;
        private static string _nick="", _ip="", _port=DirectLink.DefaultPort.ToString(), _code="";
        private static Vector2 _rooms;
        private static Vector2 _players;

        public static bool Visible { get { return _visible; } }

        public static void AddChat(string line)
        {
            _chatLog.Add(line);
            if (_chatLog.Count > 60) _chatLog.RemoveAt(0);
            _chatScroll.y = 99999f;
        }

        public static void Draw()
        {
            Event e = Event.current;
            if (e != null && e.type == EventType.KeyDown && e.keyCode == KeyCode.F8)
            {
                _visible = !_visible;
                e.Use();
            }
            if (!_visible) return;

            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible) Cursor.visible = true;

            if (_font == null)
            {
                _font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "Arial" }, 16);
            }
            if (_font != null && GUI.skin != null && GUI.skin.font != _font)
            {
                GUI.skin.font = _font;
            }

            _rect = GUILayout.Window(0x43544D31, _rect, WindowFunc, "CrabTogether v" + Plugin.PluginVersion + " 联机  (F8 开关)");
        }

        private static void Connect(bool create, bool announce)
        {
            int port;
            if(!int.TryParse(_port.Trim(),out port) || port<1024 || port>65535)
            {
                NetSession.Status="端口范围为 1024–65535";
                return;
            }
            NetSession.StartDirect(create ? null : _ip,port,_code,_nick,announce);
        }

        private static void DirectControls()
        {
            var link=NetSession.Direct;
            if (link!=null)
            {
                GUILayout.Label((link.Host ? "房主" : "客机")+" · "+link.Name+"    TCP "+link.Port);
                GUILayout.Label((link.Host ? "本机 IPv4  " : "房主 IPv4  ")+link.Address);
                if (link.Host)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("房间码  "+link.Code);
                    if (GUILayout.Button("复制房间码")) GUIUtility.systemCopyBuffer=link.Code;
                    GUILayout.EndHorizontal();
                    GUILayout.Label(LanRooms.Info!="" ? LanRooms.Info : (link.Advertise ? "局域网可搜索，也可输入 IP 加入" : "仅 IP 直连，未开启搜房"));
                }
                if (GUILayout.Button(link.Host ? "关闭房间" : "断开连接")) NetSession.Leave();
                return;
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label("昵称",GUILayout.Width(42));
            _nick=GUILayout.TextField(_nick,20,GUILayout.Width(205));
            GUILayout.Label("端口",GUILayout.Width(45));
            _port=GUILayout.TextField(_port,5);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("局域网建房")) Connect(true,true);
            if(GUILayout.Button("仅 IP 建房")) Connect(true,false);
            if(GUILayout.Button(LanRooms.Searching ? "搜索中…" : "搜索局域网"))
                LanRooms.Find(Time.unscaledTime);
            GUILayout.EndHorizontal();
            if(LanRooms.Info!="") GUILayout.Label(LanRooms.Info);
            if(LanRooms.Found.Count>0)
            {
                _rooms=GUILayout.BeginScrollView(_rooms,GUILayout.Height(52));
                foreach(var room in LanRooms.Found)
                    if(GUILayout.Button("填入  "+room.ToString()))
                    {
                        _ip=room.Address.ToString(); _port=room.Port.ToString();
                    }
                GUILayout.EndScrollView();
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label("房主 IP",GUILayout.Width(65));
            _ip=GUILayout.TextField(_ip,15,GUILayout.Width(160));
            GUILayout.Label("房间码",GUILayout.Width(58));
            _code=GUILayout.TextField(_code,24);
            GUILayout.EndHorizontal();
            if(GUILayout.Button("加入房间")) Connect(false,false);
        }

        private static void SteamControls()
        {
            bool ready = NetSession.IsSteamReady();
            GUILayout.Label("Steam: " + (ready ? "已初始化" : "未就绪") + "    我: " + (ready ? NetSession.MyName : "-"));
            if (!ready) GUILayout.Label("请从 Steam 库启动游戏，或选择局域网 / IP 直连。");

            if (NetSession.Role == NetRole.Host)
            {
                GUILayout.Label("我是房主 · 大厅 ID: " + NetSession.LobbyId.m_SteamID);
            }
            else if (NetSession.Role == NetRole.Client)
            {
                GUILayout.Label("我是客机 · 大厅 ID: " + NetSession.LobbyId.m_SteamID);
            }

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("创建房间")) NetSession.CreateLobby();
            if (GUILayout.Button("邀请好友")) NetSession.InviteFriends();
            if (GUILayout.Button("离开房间")) NetSession.Leave();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("大厅ID", GUILayout.Width(56f));
            _joinId = GUILayout.TextField(_joinId.Trim(), GUILayout.Width(230f));
            if (GUILayout.Button("加入"))
            {
                ulong lid;
                if (ulong.TryParse(_joinId.Trim(), out lid)) NetSession.JoinLobby(lid);
                else NetSession.Status = "大厅 ID 格式不对";
            }
            if (GUILayout.Button("复制我的ID"))
            {
                if (NetSession.Role != NetRole.None) GUIUtility.systemCopyBuffer = NetSession.LobbyId.m_SteamID.ToString();
            }
            GUILayout.EndHorizontal();
        }

        private static void WindowFunc(int id)
        {
            if (_tab<0) _tab=NetSession.IsSteamReady() ? 0 : 1;
            if (NetSession.Role!=NetRole.None || NetSession.LobbyPending)
                _tab=NetSession.Direct!=null ? 1 : 0;
            else
            {
                int selected=GUILayout.Toolbar(_tab,new string[]{"Steam 好友","局域网 / IP 直连"});
                if (selected!=_tab)
                {
                    LanRooms.Close();
                    NetSession.Status="未联机";
                    _tab=selected;
                    GUI.FocusControl(null);
                }
            }
            GUILayout.Label("状态: " + NetSession.Status);
            if(_tab==1) DirectControls(); else SteamControls();
            if(NetSession.Role!=NetRole.None)
            {
                GUILayout.BeginHorizontal();
                bool battle=GUILayout.Toggle(WorldSync.Enabled,"共斗与掉落（会影响存档）");
                bool quest=battle && GUILayout.Toggle(WorldSync.Quests,"合并新任务进度");
                GUILayout.EndHorizontal();
                if(battle!=WorldSync.Enabled || quest!=WorldSync.Quests) WorldSync.Configure(battle,quest);
                GUILayout.Label(WorldSync.Status);
            }
            GUILayout.Space(4f);
            GUILayout.Label("在线玩家: " + (NetSession.Peers.Count + (NetSession.Role != NetRole.None ? 1 : 0)) + " / " + NetSession.MaxPlayers);
            bool scrollPlayers=NetSession.Peers.Count>3;
            if (scrollPlayers) _players=GUILayout.BeginScrollView(_players,GUILayout.Height(85f));
            foreach (var kv in NetSession.Peers)
            {
                RemotePeer p = kv.Value;
                float dist = -1f;
                Player me = Player.singlePlayer;
                if (me != null && p.HasSnapshot && p.Scene==UnityEngine.SceneManagement.SceneManager.GetActiveScene().name)
                    dist = Vector3.Distance(me.transform.position, p.Pos);
                string line = " · " + p.Name;
                if (!string.IsNullOrEmpty(p.Scene)) line += "  [场景 " + p.Scene + "]";
                if (dist >= 0f) line += string.Format("  距离 {0:F0}m", dist);
                if (p.PingMs >= 0f) line += string.Format("  延迟 {0:F0}ms", p.PingMs);
                if (!p.HasSnapshot) line += "  (暂无位置数据)";
                GUILayout.Label(line);
            }
            if (scrollPlayers) GUILayout.EndScrollView();

            GUILayout.Space(4f);
            GUILayout.Label("聊天");
            _chatScroll = GUILayout.BeginScrollView(_chatScroll, GUILayout.Height(90f));
            foreach (string l in _chatLog) GUILayout.Label(l);
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            _chatInput = GUILayout.TextField(_chatInput, 256, GUILayout.Width(340f));
            if (GUILayout.Button("发送", GUILayout.Width(60f)) && !string.IsNullOrEmpty(_chatInput))
            {
                NetSession.SendChat(_chatInput);
                AddChat("我: " + _chatInput);
                _chatInput = "";
            }
            GUILayout.EndHorizontal();

            GUILayout.FlexibleSpace();
            GUILayout.Label(_tab==1 ? "直连数据未加密，请使用可信网络。房间码仅分享给好友。" : "请确认双方使用相同版本的模组。");
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 22f));
        }
    }
}
