using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Steamworks;
using UnityEngine;

namespace CrabTogether
{
    internal enum NetRole { None, Host, Client }

    internal enum MsgType : byte
    {
        Hello = 1,
        Welcome = 2,
        Snapshot = 3,
        Chat = 4,
        Bye = 5,
        Ping = 6,
        Scene = 7,
        Pong = 8
    }

    internal struct AnimParam
    {
        public int Hash;
        public byte Type;
        public float Value;
    }

    internal class RemotePeer
    {
        public CSteamID Id;
        public string Name = "?";
        public string Scene = "";
        public float LastRecvTime;
        public float LastSnapshotTime;
        public Vector3 Pos;
        public Vector3 Vel;
        public float Yaw;
        public float Speed;
        public bool OnGround;
        public bool HasSnapshot;
        public float PingMs = -1f;
        public AnimParam[] AnimParams;
    }

    /// <summary>
    /// 双人会话。Steam 与独立 TCP 直连共用消息处理、角色同步和超时检测。
    /// </summary>
    internal static class NetSession
    {
        public const int ChannelControl = 0;
        public const int ChannelState = 1;

        public static NetRole Role = NetRole.None;
        public static CSteamID LobbyId = CSteamID.Nil;
        public static string Status = "未联机（按 F8 打开联机面板）";
        public static readonly Dictionary<ulong, RemotePeer> Peers = new Dictionary<ulong, RemotePeer>();

        public const float PeerTimeoutSeconds = 8f;
        private const float HandshakeTimeout = 12f;
        private const float RetryInterval = 2f;
        private static CSteamID _host = CSteamID.Nil;
        private static bool _connecting;
        private static float _deadline, _retryAt;
        private static int _attempt;
        private const int HandshakeFlags = Constants.k_nSteamNetworkingSend_Reliable |
            Constants.k_nSteamNetworkingSend_AutoRestartBrokenSession;

        private static bool _callbacksReady;
        private static SteamManager _steamManager;
        private static FieldInfo _steamInitedField;
        private static readonly IntPtr[] _msgBuf = new IntPtr[64];
        private static float _nextPing;
        private static string _localScene = "";

        private static Callback<GameLobbyJoinRequested_t> _cbJoinRequested;
        private static Callback<SteamNetworkingMessagesSessionRequest_t> _cbSessionRequest;
        private static Callback<SteamNetworkingMessagesSessionFailed_t> _cbSessionFailed;
        private static CallResult<LobbyCreated_t> _crLobbyCreated;
        private static CallResult<LobbyEnter_t> _crLobbyEnter;

        private static float _nextSteamProbe;
        internal static DirectLink Direct { get; private set; }
        internal static bool LobbyPending { get; private set; }

        internal static void StartDirect(string ip, int port, string code, string nickname, bool announce)
        {
            if (Role != NetRole.None || LobbyPending) { Status="请先离开当前房间或等待大厅响应"; return; }
            LanRooms.Close();
            var link=new DirectLink();
            try
            {
                link.Open(ip,port,code,nickname,announce,Time.unscaledTime);
                Direct=link;
                Role=link.Host ? NetRole.Host : NetRole.Client;
                if (link.Advertise) LanRooms.Publish();
                Status=link.Host ? "房间已创建，等待好友加入" : "正在连接并验证房间码…";
                link.Connected=delegate
                {
                    if (link.Host) { Status="已验证房间码，等待玩家信息"; return; }
                    BeginHandshake(new CSteamID(link.Partner));
                };
                link.Message=delegate(byte[] data)
                {
                    HandleMessage(new CSteamID(link.Partner),data);
                };
                link.Lost=delegate(string reason)
                {
                    if (link.Host)
                    {
                        Peers.Clear();
                        Status=reason+"，等待好友加入";
                    }
                    else EndSession(reason+"，请重新加入");
                };
            }
            catch (Exception e)
            {
                link.Dispose();
                Direct=null;
                Role=NetRole.None;
                Status=e is System.Net.Sockets.SocketException ? "无法打开连接，请检查端口是否被占用" : e.Message;
            }
        }

        public static bool IsSteamReady()
        {
            if (_steamInitedField == null)
            {
                _steamInitedField = typeof(SteamManager).GetField("m_bInitialized", BindingFlags.Instance | BindingFlags.NonPublic);
            }
            if (_steamManager == null)
            {
                if (Time.unscaledTime < _nextSteamProbe) return false;
                _nextSteamProbe = Time.unscaledTime + 0.5f;
                _steamManager = UnityEngine.Object.FindObjectOfType<SteamManager>();
                if (_steamManager == null) return false;
            }
            if (_steamInitedField == null) return false;
            try { return (bool)_steamInitedField.GetValue(_steamManager); }
            catch { return false; }
        }

        public static CSteamID MyId
        {
            get { return SteamUser.GetSteamID(); }
        }

        public static string MyName
        {
            get
            {
                if (Direct != null) return Direct.Name;
                try { return SteamFriends.GetPersonaName(); }
                catch { return "Crab"; }
            }
        }

        public static void InitCallbacks()
        {
            if (_callbacksReady) return;
            _callbacksReady = true;
            _cbJoinRequested = Callback<GameLobbyJoinRequested_t>.Create(OnGameLobbyJoinRequested);
            _cbSessionRequest = Callback<SteamNetworkingMessagesSessionRequest_t>.Create(OnSessionRequest);
            _cbSessionFailed = Callback<SteamNetworkingMessagesSessionFailed_t>.Create(OnSessionFailed);
            Plugin.Log.LogInfo("[Net] Steam 回调已注册");
        }

        public static void OnSceneChanged(string scene)
        {
            _localScene = scene;
            // 场景切换时把场景名告知对端（可靠通道）
            if (Role != NetRole.None && Peers.Count > 0)
            {
                byte[] p = BuildStringMessage(MsgType.Scene, scene);
                Broadcast(p, ChannelControl, Constants.k_nSteamNetworkingSend_Reliable);
            }
            // 房主把当前场景写到大厅数据里，方便好友加入前看到
            if (Role == NetRole.Host && LobbyId != CSteamID.Nil)
            {
                try { SteamMatchmaking.SetLobbyData(LobbyId, "ct_scene", scene ?? ""); }
                catch (Exception e) { Plugin.Log.LogWarning("[Net] 更新大厅场景失败: " + e.Message); }
            }
        }

        public static void Tick()
        {
            float now = Time.unscaledTime;
            LanRooms.Pump(now,Direct);
            if (Direct != null)
            {
                Direct.Pump(now);
                if (Direct == null) return;
            }
            else if (!IsSteamReady())
            {
                LobbyPending=false;
                if (Role != NetRole.None) EndSession("Steam 未就绪，连接已断开，请重新建房或加入", false);
                return;
            }
            else
            {
                InitCallbacks();
                ReceiveAll();
            }
            if (_connecting)
            {
                if (now >= _deadline)
                {
                    EndSession("连接房主超时，请检查网络后重新加入");
                    return;
                }
                if (now >= _retryAt) SendHello();
            }

            // 心跳（没有玩家对象时也维持连接）；带 4 字节时间戳用于测延迟
            if (Role != NetRole.None && now >= _nextPing)
            {
                _nextPing = now + 0.5f;
                byte[] ping = new byte[5];
                ping[0] = (byte)MsgType.Ping;
                Buffer.BlockCopy(BitConverter.GetBytes(now), 0, ping, 1, 4);
                Broadcast(ping, ChannelControl, Constants.k_nSteamNetworkingSend_UnreliableNoDelay);
            }

            // 超时移除
            List<ulong> dead = null;
            foreach (var kv in Peers)
            {
                if (now - kv.Value.LastRecvTime > PeerTimeoutSeconds)
                {
                    if (dead == null) dead = new List<ulong>();
                    dead.Add(kv.Key);
                }
            }
            if (dead != null)
            {
                foreach (ulong id in dead)
                {
                    Plugin.Log.LogWarning("[Net] 对端超时断开: " + Peers[id].Name + " (" + id + ")");
                    Disconnected(id, "连接超时");
                }
            }
        }

        // ---------------- 大厅 ----------------

        public static void CreateLobby()
        {
            if (LobbyPending || Direct != null) return;
            LanRooms.Close();
            if (!IsSteamReady()) { Status = "Steam 未就绪，无法创建房间"; return; }
            if (Role != NetRole.None) Leave();
            _crLobbyCreated = CallResult<LobbyCreated_t>.Create(OnLobbyCreated);
            SteamAPICall_t h = SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypePublic, 2);
            _crLobbyCreated.Set(h);
            LobbyPending = _crLobbyCreated.IsActive();
            Status = "正在创建房间...";
            Plugin.Log.LogInfo("[Net] CreateLobby 已请求");
        }

        private static void OnLobbyCreated(LobbyCreated_t r, bool bIOFailure)
        {
            LobbyPending=false;
            if (Direct != null)
            {
                if (!bIOFailure && r.m_eResult==EResult.k_EResultOK) SteamMatchmaking.LeaveLobby(new CSteamID(r.m_ulSteamIDLobby));
                return;
            }
            if (bIOFailure || r.m_eResult != EResult.k_EResultOK)
            {
                Status = "创建房间失败: " + (bIOFailure ? "IO Failure" : r.m_eResult.ToString());
                Plugin.Log.LogWarning("[Net] " + Status);
                return;
            }
            LobbyId = new CSteamID(r.m_ulSteamIDLobby);
            Role = NetRole.Host;
            SteamMatchmaking.SetLobbyData(LobbyId, "ct_ver", "1");
            SteamMatchmaking.SetLobbyData(LobbyId, "ct_name", MyName);
            SteamMatchmaking.SetLobbyData(LobbyId, "ct_host", MyId.m_SteamID.ToString());
            SteamMatchmaking.SetLobbyData(LobbyId, "ct_scene", _localScene);
            SteamMatchmaking.SetLobbyData(LobbyId, "ct_appid", "1887840");
            SteamMatchmaking.SetLobbyJoinable(LobbyId, true);
            Status = "房间已创建，等待好友加入";
            Plugin.Log.LogInfo("[Net] 大厅已创建: " + LobbyId.m_SteamID + " host=" + MyName);
        }

        public static void JoinLobby(ulong lobbySteamId)
        {
            if (LobbyPending || Direct != null) return;
            LanRooms.Close();
            if (!IsSteamReady()) { Status = "Steam 未就绪，无法加入房间"; return; }
            if (lobbySteamId == 0) { Status = "请输入有效的大厅 ID"; return; }
            if (Role != NetRole.None) Leave();
            _crLobbyEnter = CallResult<LobbyEnter_t>.Create(OnLobbyEnter);
            SteamAPICall_t h = SteamMatchmaking.JoinLobby(new CSteamID(lobbySteamId));
            _crLobbyEnter.Set(h);
            LobbyPending = _crLobbyEnter.IsActive();
            Status = "正在加入大厅...";
            Plugin.Log.LogInfo("[Net] JoinLobby 已请求: " + lobbySteamId);
        }

        public static void InviteFriends()
        {
            if (Role == NetRole.None || LobbyId == CSteamID.Nil)
            {
                Status = "还没有创建/加入房间";
                return;
            }
            try { SteamFriends.ActivateGameOverlayInviteDialog(LobbyId); }
            catch (Exception e) { Plugin.Log.LogWarning("[Net] 打开邀请面板失败: " + e.Message); }
        }

        public static void Leave()
        {
            if (Role != NetRole.None)
                Broadcast(new byte[] { (byte)MsgType.Bye }, ChannelControl, Constants.k_nSteamNetworkingSend_Reliable);
            EndSession("已离开房间");
        }

        private static void EndSession(string reason, bool leaveLobby = true)
        {
            LanRooms.Close();
            if (Direct!=null) { Direct.Dispose(); Direct=null; }
            if (leaveLobby && LobbyId != CSteamID.Nil)
            {
                try { SteamMatchmaking.LeaveLobby(LobbyId); }
                catch (Exception e) { Plugin.Log.LogWarning("[Net] Leave 异常: " + e.Message); }
            }
            Peers.Clear();
            _connecting = false;
            _host = CSteamID.Nil;
            LobbyId = CSteamID.Nil;
            Role = NetRole.None;
            Status = reason;
            Plugin.Log.LogInfo("[Net] " + Status);
        }

        private static void Disconnected(ulong id, string reason)
        {
            if (Role == NetRole.Client && id == _host.m_SteamID)
            {
                EndSession("与房主断开（" + reason + "），请重新加入");
            }
            else if (Peers.Remove(id) && Role == NetRole.Host)
            {
                if (Direct!=null) Direct.Drop();
                Status = "好友已断开（" + reason + "），等待加入";
                Plugin.Log.LogInfo("[Net] " + Status);
            }
        }

        private static void OnLobbyEnter(LobbyEnter_t r, bool bIOFailure)
        {
            LobbyPending=false;
            if (Direct != null)
            {
                if (!bIOFailure && r.m_EChatRoomEnterResponse==1) SteamMatchmaking.LeaveLobby(new CSteamID(r.m_ulSteamIDLobby));
                return;
            }
            if (bIOFailure)
            {
                Status = "加入大厅失败（IO）";
                return;
            }
            if (r.m_EChatRoomEnterResponse != 1)
            {
                Status = "加入大厅被拒绝: " + r.m_EChatRoomEnterResponse;
                if (Role != NetRole.Host) Role = NetRole.None;
                return;
            }
            LobbyId = new CSteamID(r.m_ulSteamIDLobby);
            CSteamID owner = SteamMatchmaking.GetLobbyOwner(LobbyId);
            if (owner == CSteamID.Nil)
            {
                EndSession("没有找到房主，请重新加入");
                return;
            }
            if (owner == MyId)
            {
                Role = NetRole.Host;
                Status = "房间已创建，等待好友加入";
            }
            else
            {
                BeginHandshake(owner);
            }
        }

        private static void BeginHandshake(CSteamID owner)
        {
            Role = NetRole.Client;
            _host = owner;
            _connecting = true;
            _attempt = 0;
            _deadline = Time.unscaledTime + HandshakeTimeout;
            SendHello();
        }

        private static void SendHello()
        {
            _retryAt = Time.unscaledTime + RetryInterval;
            _attempt++;
            using (var hello = new MemoryStream())
            using (var bw = new BinaryWriter(hello, Encoding.UTF8))
            {
                bw.Write((byte)MsgType.Hello);
                bw.Write(MyName);
                // 追加场景名，保留旧版 Hello 的名字前缀。
                bw.Write(_localScene ?? "");
                bool sent = SendTo(_host, hello.ToArray(), ChannelControl, HandshakeFlags);
                Status = (sent ? "正在连接房主" : "握手发送失败，等待重试") + "（第 " + _attempt + " 次）";
                Plugin.Log.LogInfo("[Net] Hello: " + Status);
            }
        }

        private static void OnGameLobbyJoinRequested(GameLobbyJoinRequested_t t)
        {
            Plugin.Log.LogInfo("[Net] 收到好友邀请加入: " + t.m_steamIDLobby.m_SteamID);
            JoinLobby(t.m_steamIDLobby.m_SteamID);
        }

        private static void OnSessionRequest(SteamNetworkingMessagesSessionRequest_t t)
        {
            if (Direct != null) return;
            if (!IsPartner(t.m_identityRemote.GetSteamID64())) return;
            bool ok = SteamNetworkingMessages.AcceptSessionWithUser(ref t.m_identityRemote);
            Plugin.Log.LogInfo("[Net] 收到 P2P 会话请求, accept=" + ok);
        }

        private static void OnSessionFailed(SteamNetworkingMessagesSessionFailed_t t)
        {
            if (Direct != null) return;
            ulong id = t.m_info.m_identityRemote.GetSteamID64();
            Plugin.Log.LogWarning("[Net] P2P 会话失败: " + t.m_info.m_szEndDebug);
            if (_connecting && id == _host.m_SteamID)
            {
                Status = "P2P 连接失败，等待重试";
                return;
            }
            Disconnected(id, "P2P 会话失败");
        }

        private static bool IsPartner(ulong id)
        {
            if (Direct!=null) return Direct.Ready && Direct.Partner==id;
            if (id == 0 || LobbyId == CSteamID.Nil) return false;
            if (Role == NetRole.Client) return id == _host.m_SteamID;
            if (Role != NetRole.Host || id == MyId.m_SteamID) return false;
            int count = SteamMatchmaking.GetNumLobbyMembers(LobbyId);
            for (int i = 0; i < count; i++)
                if (SteamMatchmaking.GetLobbyMemberByIndex(LobbyId, i).m_SteamID == id) return true;
            return false;
        }

        // ---------------- 收发 ----------------

        public static bool SendTo(CSteamID target, byte[] data, int channel, int flags)
        {
            if (Direct != null) return target.m_SteamID==Direct.Partner && Direct.Send(data);
            try
            {
                SteamNetworkingIdentity id = default(SteamNetworkingIdentity);
                id.SetSteamID(target);
                GCHandle pin = GCHandle.Alloc(data, GCHandleType.Pinned);
                try
                {
                    IntPtr ptr = pin.AddrOfPinnedObject();
                    EResult r = SteamNetworkingMessages.SendMessageToUser(ref id, ptr, (uint)data.Length, flags, channel);
                    if (r != EResult.k_EResultOK)
                    {
                        Plugin.Log.LogWarning("[Net] SendMessageToUser -> " + target.m_SteamID + " 失败: " + r);
                        return false;
                    }
                    return true;
                }
                finally { pin.Free(); }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("[Net] SendTo 异常: " + e.Message);
                return false;
            }
        }

        public static void Broadcast(byte[] data, int channel, int flags)
        {
            foreach (var kv in Peers)
            {
                SendTo(kv.Value.Id, data, channel, flags);
            }
        }

        public static void SendSnapshot(byte[] data)
        {
            foreach (var kv in Peers)
            {
                SendTo(kv.Value.Id, data, ChannelState, Constants.k_nSteamNetworkingSend_UnreliableNoDelay);
            }
        }

        private static void ReceiveAll()
        {
            for (int ch = 0; ch <= 1; ch++)
            {
                int n;
                try { n = SteamNetworkingMessages.ReceiveMessagesOnChannel(ch, _msgBuf, _msgBuf.Length); }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning("[Net] ReceiveMessagesOnChannel 异常: " + e.Message);
                    return;
                }
                for (int i = 0; i < n; i++)
                {
                    IntPtr p = _msgBuf[i];
                    try
                    {
                        SteamNetworkingMessage_t m = SteamNetworkingMessage_t.FromIntPtr(p);
                        byte[] data = new byte[m.m_cbSize];
                        if (m.m_cbSize > 0) Marshal.Copy(m.m_pData, data, 0, m.m_cbSize);
                        CSteamID from = new CSteamID(m.m_identityPeer.GetSteamID64());
                        HandleMessage(from, data);
                    }
                    catch (Exception e)
                    {
                        Plugin.Log.LogWarning("[Net] 处理消息异常: " + e.Message);
                    }
                    finally
                    {
                        SteamNetworkingMessage_t.Release(p);
                    }
                }
            }
        }

        private static RemotePeer GetOrCreatePeer(CSteamID id)
        {
            RemotePeer peer;
            if (!Peers.TryGetValue(id.m_SteamID, out peer))
            {
                peer = new RemotePeer { Id = id, Name = "玩家" + id.m_SteamID.ToString().Substring(id.m_SteamID.ToString().Length - 4), LastRecvTime = Time.unscaledTime };
                Peers[id.m_SteamID] = peer;
                Plugin.Log.LogInfo("[Net] 新增对端: " + id.m_SteamID);
            }
            return peer;
        }

        private static void HandleMessage(CSteamID from, byte[] data)
        {
            if (Role == NetRole.None || data == null || data.Length == 0) return;
            MsgType type = (MsgType)data[0];
            float now = Time.unscaledTime;
            // 丢弃未完成握手的快照及断线后晚到的消息，防止已删除的玩家重新出现。
            if (type != MsgType.Hello && type != MsgType.Welcome && !Peers.ContainsKey(from.m_SteamID))
            {
                if (type == MsgType.Bye && _connecting && from == _host)
                    Disconnected(from.m_SteamID, "房主已离开");
                return;
            }

            switch (type)
            {
                case MsgType.Hello:
                {
                    if (Role != NetRole.Host || !IsPartner(from.m_SteamID)) return;
                    int off = 1;
                    string name = ReadString(data, ref off);
                    string scene = off < data.Length ? ReadString(data, ref off) : "";
                    // 回复 Welcome（含我的名字 / 场景 / 位置）
                    var ms = new MemoryStream();
                    var bw = new BinaryWriter(ms, Encoding.UTF8);
                    bw.Write((byte)MsgType.Welcome);
                    bw.Write(MyName);
                    bw.Write(_localScene);
                    Vector3 p = Vector3.zero;
                    Player sp = Player.singlePlayer;
                    if (sp != null) p = sp.transform.position;
                    bw.Write(p.x); bw.Write(p.y); bw.Write(p.z);
                    if (!SendTo(from, ms.ToArray(), ChannelControl, HandshakeFlags))
                    {
                        if (Peers.Count == 0) Status = "握手回复失败，等待好友重试";
                        return;
                    }
                    RemotePeer peer = GetOrCreatePeer(from);
                    if (Direct != null) Direct.AwaitingHello=false;
                    peer.LastRecvTime = now;
                    peer.Name = name;
                    peer.Scene = scene;
                    Plugin.Log.LogInfo("[Net] Hello from " + name + " scene=" + scene);
                    Status = "有好友已连接";
                    break;
                }
                case MsgType.Welcome:
                {
                    if (!_connecting || Role != NetRole.Client || from != _host) return;
                    int off = 1;
                    string name = ReadString(data, ref off);
                    string scene = ReadString(data, ref off);
                    if (off + 12 > data.Length) return;
                    _connecting = false;
                    RemotePeer peer = GetOrCreatePeer(from);
                    peer.LastRecvTime = now;
                    peer.Name = name;
                    peer.Scene = scene;
                    peer.Pos = new Vector3(BitConverter.ToSingle(data, off), BitConverter.ToSingle(data, off + 4), BitConverter.ToSingle(data, off + 8));
                    peer.HasSnapshot = true;
                    // 握手期间可能发生切图。也让旧版房主得到客机初始场景。
                    SendTo(from, BuildStringMessage(MsgType.Scene, _localScene), ChannelControl, Constants.k_nSteamNetworkingSend_Reliable);
                    Plugin.Log.LogInfo("[Net] Welcome from " + peer.Name + " scene=" + peer.Scene);
                    Status = "已连接房主: " + peer.Name;
                    break;
                }
                case MsgType.Snapshot:
                {
                    if (data.Length < 34) return;
                    RemotePeer peer = GetOrCreatePeer(from);
                    peer.LastRecvTime = now;
                    int off = 1;
                    peer.Pos = new Vector3(BitConverter.ToSingle(data, off), BitConverter.ToSingle(data, off + 4), BitConverter.ToSingle(data, off + 8));
                    peer.Vel = new Vector3(BitConverter.ToSingle(data, off + 12), BitConverter.ToSingle(data, off + 16), BitConverter.ToSingle(data, off + 20));
                    peer.Yaw = BitConverter.ToSingle(data, off + 24);
                    peer.Speed = BitConverter.ToSingle(data, off + 28);
                    peer.OnGround = (data[off + 32] & 1) != 0;
                    peer.HasSnapshot = true;
                    peer.LastSnapshotTime = now;
                    // 35 字节起：动画参数块 [count][hash(4)+type(1)+value(4)] × count
                    if (data.Length >= 35)
                    {
                        int cnt = data[34];
                        int p = 35;
                        List<AnimParam> list = cnt > 0 ? new List<AnimParam>(cnt) : null;
                        for (int i = 0; i < cnt && p + 9 <= data.Length; i++)
                        {
                            AnimParam ap;
                            ap.Hash = BitConverter.ToInt32(data, p);
                            ap.Type = data[p + 4];
                            ap.Value = BitConverter.ToSingle(data, p + 5);
                            p += 9;
                            list.Add(ap);
                        }
                        peer.AnimParams = list != null && list.Count > 0 ? list.ToArray() : null;
                    }
                    break;
                }
                case MsgType.Ping:
                {
                    RemotePeer peer;
                    if (Peers.TryGetValue(from.m_SteamID, out peer)) peer.LastRecvTime = now;
                    if (data.Length >= 5)
                    {
                        // 原样带回时间戳回 Pong，发送方用自己的时钟算往返
                        byte[] pong = new byte[5];
                        pong[0] = (byte)MsgType.Pong;
                        Buffer.BlockCopy(data, 1, pong, 1, 4);
                        SendTo(from, pong, ChannelControl, Constants.k_nSteamNetworkingSend_UnreliableNoDelay);
                    }
                    break;
                }
                case MsgType.Pong:
                {
                    RemotePeer peer;
                    if (Peers.TryGetValue(from.m_SteamID, out peer))
                    {
                        peer.LastRecvTime = now;
                        if (data.Length >= 5)
                        {
                            float sent = BitConverter.ToSingle(data, 1);
                            float ms = (now - sent) * 1000f;
                            peer.PingMs = ms >= 0f && ms < 5000f ? ms : 0f;
                        }
                    }
                    break;
                }
                case MsgType.Scene:
                {
                    RemotePeer peer;
                    if (Peers.TryGetValue(from.m_SteamID, out peer))
                    {
                        peer.Scene = ReadString(data, 1);
                        peer.LastRecvTime = now;
                        Plugin.Log.LogInfo("[Net] 对端 " + peer.Name + " 切到场景: " + peer.Scene);
                    }
                    break;
                }
                case MsgType.Chat:
                {
                    string text = ReadString(data, 1);
                    RemotePeer peer;
                    string name = Peers.TryGetValue(from.m_SteamID, out peer) ? peer.Name : from.m_SteamID.ToString();
                    Plugin.Log.LogInfo("[聊天] " + name + ": " + text);
                    ModMenu.AddChat(name + ": " + text);
                    break;
                }
                case MsgType.Bye:
                {
                    RemotePeer peer;
                    if (Peers.TryGetValue(from.m_SteamID, out peer))
                    {
                        Plugin.Log.LogInfo("[Net] 对端离开: " + peer.Name);
                        Disconnected(from.m_SteamID, "对方已离开");
                    }
                    break;
                }
            }
        }

        public static void SendChat(string text)
        {
            if (Role == NetRole.None || Peers.Count == 0) return;
            byte[] p = BuildStringMessage(MsgType.Chat, text);
            Broadcast(p, ChannelControl, Constants.k_nSteamNetworkingSend_Reliable);
        }

        private static byte[] BuildStringMessage(MsgType type, string text)
        {
            var ms = new MemoryStream();
            var bw = new BinaryWriter(ms, Encoding.UTF8);
            bw.Write((byte)type);
            bw.Write(text ?? "");
            return ms.ToArray();
        }

        private static string ReadString(byte[] data, int offset)
        {
            int off = offset;
            return ReadString(data, ref off);
        }

        private static string ReadString(byte[] data, ref int offset)
        {
            // 与 BinaryWriter.Write(string) 一致：7-bit 长度前缀 + UTF-8
            int len = 0, shift = 0, pos = offset;
            while (pos < data.Length)
            {
                byte b = data[pos++];
                len |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
            }
            if (len < 0 || len > data.Length - pos) { offset = data.Length; return ""; }
            string s = Encoding.UTF8.GetString(data, pos, len);
            offset = pos + len;
            return s;
        }
    }
}
