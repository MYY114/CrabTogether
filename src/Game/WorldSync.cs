using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using Steamworks;

namespace CrabTogether
{
    // Reliable control channel. No world packets are accepted through player relays.
    internal static partial class WorldSync
    {
        enum Op : byte { Ready=1, Ack, State, Hit, Kill, Loot, Progress, Stop, Engage, Phase, BossMotion }
        sealed class Link
        {
            internal RemotePeer Peer;
            internal ulong Cookie;
            internal float Seen, Window;
            internal int Hits;
            internal bool Tasks;
            internal uint Serial;
            internal bool Accept(uint serial)
            {
                if(serial<=Serial) return false;
                Serial=serial;
                if(Now-Window>1f){Window=Now;Hits=0;}
                return ++Hits<=100;
            }
        }
        static float Now { get { return Time.unscaledTime; } }
        static bool Hosting { get { return NetSession.Role==NetRole.Host; } }
        static bool installed;
        internal static bool Enabled { get; private set; }
        internal static bool Quests { get; private set; }
        internal static string Status="同场景、同周目，所有参战者需分别勾选。";
        static ProgressData save;
        static int cycle;
        static string scene="";
        static ulong epoch, cookie, zone;
        static uint serial;
        static float nextHello, nextScan, nextState, nextFull, nextProgress, hostSeen, warnAt;
        static readonly Dictionary<ulong,Link> links=new Dictionary<ulong,Link>();
        static readonly List<ulong> expired=new List<ulong>();
        static readonly Queue<KeyValuePair<RemotePeer,byte[]>> inbox=new Queue<KeyValuePair<RemotePeer,byte[]>>();
        static RemotePeer server;
        static Player boundPlayer;
        static bool applying;
        static bool Active { get { return Enabled && save!=null && scene==NetSession.SceneName && NetSession.Role!=NetRole.None && Player.singlePlayer!=null; } }
        static bool Linked { get { return Active && (Hosting ? links.Count>0 : server!=null && epoch!=0 && Now-hostSeen<5f); } }
        static ulong NewKey(){return BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(),0);}
        static ulong Id(string text)
        {
            unchecked {ulong h=14695981039346656037UL;foreach(char c in text){h^=c;h*=1099511628211UL;}return h;}
        }
        internal static void Install()
        {
            try
            {
                InstallPatches();InstallMirror();
                NetSession.OnWorld=Enqueue;
                NetSession.OnRoomEnded=delegate {Configure(false,false);};
                installed=true;
                Plugin.Log.LogInfo("[World] co-op hooks ready");
            }
            catch(Exception e)
            {
                Status="共斗未能加载，请检查 BepInEx 日志";
                Plugin.Log.LogError("[World] hooks disabled: "+e);
            }
        }
        internal static void Configure(bool battle,bool tasks)
        {
            if(!installed) return;
            if(Enabled && !battle && NetSession.Role!=NetRole.None) StopPeers();
            if(battle!=Enabled)
            {
                ResetWorld();
                save=null;
                ClearProgress();
            }
            if(tasks!=Quests) ClearProgress();
            Enabled=battle;
            Quests=Enabled && tasks;
            nextHello=nextProgress=0;
            Status=Enabled ? "等待同场景队友开启共斗" : "共斗关闭。建议使用专用联机存档。";
        }
        static void ResetWorld()
        {
            ClearEnemies();
            boundPlayer=null;inbox.Clear();links.Clear();server=null;
            scene=""; epoch=zone=0;cookie=NewKey();serial=0;
            nextScan=nextHello=nextState=nextFull=0;hostSeen=-100;
        }
        static void StopPeers()
        {
            if(Hosting) SendAll(Op.Stop,null);
            else if(server!=null) Send(server,Op.Stop,null);
        }
        static void Enqueue(RemotePeer p,byte[] bytes)
        {
            if(Enabled && bytes.Length>=26 && inbox.Count<1024)
                inbox.Enqueue(new KeyValuePair<RemotePeer,byte[]>(p,bytes));
        }
        static void Warn(Exception e)
        {
            if(Now>=warnAt){warnAt=Now+4;Plugin.Log.LogWarning("[World] "+e);}
        }
        internal static void Tick()
        {
            if(!Enabled)return;
            try { Step(); }
            catch(Exception e)
            {
                Warn(e);
                Configure(false,false);
                Status="共斗遇到异常，已暂停。请检查日志。";
            }
        }
        static void Step()
        {
            string current=NetSession.SceneName;
            if(NetSession.Role==NetRole.None || current=="Title" || current=="Pretitle")
            { Configure(false,false); return; }
            if(scene!="" && current!=scene) ResetWorld();
            if(Player.singlePlayer==null || string.IsNullOrEmpty(current) || GameManager.instance==null ||
                CrabFile.current==null || CrabFile.current.progressData==null || BossWarpManager.inBossScenario)
            { Status="等待普通存档和玩家就绪（不支持 Boss Rush）"; if(scene!="") ResetWorld();return; }
            var data=CrabFile.current.progressData;
            if(save!=null && (save!=data || cycle!=data.newGamePlus))
            {Configure(false,false);Status="存档已切换，请重新选择共斗";return;}
            // Same-map respawn can replace the player and enemies within one frame.
            // Renew the client cookie to reject messages intended for the old objects.
            if(!Hosting && scene!="" && !ReferenceEquals(boundPlayer,Player.singlePlayer))ResetWorld();
            if(scene=="")
            {
                boundPlayer=Player.singlePlayer;
                save=data; cycle=data.newGamePlus; scene=current;
                zone=Id(scene+"|"+cycle);cookie=NewKey();epoch=Hosting?NewKey():0;
                if(Quests && flags.Count==0) MapProgress();
            }
            if(Hosting)
            {
                expired.Clear();
                foreach(var kv in links)
                {
                    RemotePeer p;
                    if(!NetSession.Peers.TryGetValue(kv.Key,out p) || !ReferenceEquals(p,kv.Value.Peer) || p.Scene!=scene || Now-kv.Value.Seen>5f)
                        expired.Add(kv.Key);
                }
                foreach(ulong key in expired) links.Remove(key);
            }
            else
            {
                RemotePeer p;
                NetSession.Peers.TryGetValue(NetSession.HostKey,out p);
                if(server!=null && (!ReferenceEquals(p,server) || p.Scene!=scene || Now-hostSeen>5f))
                {
                    ClearEnemies();server=null;epoch=0;cookie=NewKey();nextHello=nextScan=0;
                }
                if(p!=null && p.Scene==scene && Now>=nextHello)
                {
                    nextHello=Now+1f;
                    Send(p,Op.Ready,w=>w.Write(Quests));
                }
            }
            if(Now>=nextScan){nextScan=Now+0.45f; ScanEnemies();}
            int budget=256;
            while(inbox.Count>0 && budget-->0)
            {
                var packet=inbox.Dequeue();
                try { Receive(packet.Key,packet.Value); }
                catch(Exception e){Warn(e);}
            }
            if(Hosting && links.Count>0 && Now>=nextState)
            {
                nextState=Now+0.0625f;
                bool full=Now>=nextFull;
                if(full) nextFull=Now+2.5f;
                PublishEnemies(full);PublishBoss();
            }
            if(!Hosting && Linked)FollowEnemies();
            if(Quests && Now>=nextProgress){nextProgress=Now+0.5f;TrackProgress();}
            int count=Hosting ? links.Count : (Linked ? 1 : 0);
            Status=Hosting ? "共斗已接入 "+count+" 名客机" : count==0 ? "等待房主开启共斗并进入同场景、同周目" : "已同步房主 · 匹配 "+matched.Count+" 个敌人";
            if(Quests)Status+=!Hosting && !hostTasks ? " · 等待房主开启任务" : " · 任务新增 "+journal.Count;
        }

        static bool Send(RemotePeer p,Op op,Action<BinaryWriter> payload)
        {
            if(p==null)return false;
            ulong tag=cookie;
            if(Hosting)
            {
                Link l;
                if(!links.TryGetValue(p.Id.m_SteamID,out l))return false;
                tag=l.Cookie;
            }
            using(var m=new MemoryStream())
            using(var w=new BinaryWriter(m,Encoding.UTF8))
            {
                w.Write((byte)MsgType.World);w.Write((byte)op);w.Write(zone);w.Write(epoch);w.Write(tag);
                if(payload!=null)payload(w);
                return NetSession.SendWorld(p,m.ToArray());
            }
        }
        static void SendAll(Op op,Action<BinaryWriter> payload)
        {
            foreach(var l in links.Values)
                if(l.Peer.Scene==scene && (op!=Op.Progress || l.Tasks)) Send(l.Peer,op,payload);
        }
        static void Receive(RemotePeer p,byte[] bytes)
        {
            ulong sender=p.Id.m_SteamID;
            RemotePeer current;
            if(!Active || !NetSession.Peers.TryGetValue(sender,out current) || !ReferenceEquals(current,p) || p.Scene!=scene)return;
            using(var r=new BinaryReader(new MemoryStream(bytes,false)))
            {
                if(r.ReadByte()!=(byte)MsgType.World)return;
                Op op=(Op)r.ReadByte();
                if(r.ReadUInt64()!=zone)return;
                ulong world=r.ReadUInt64(), tag=r.ReadUInt64();
                if(Hosting)
                {
                    Link l;
                    links.TryGetValue(sender,out l);
                    if(op==Op.Ready && bytes.Length==27 && tag!=0)
                    {
                        bool tasks=r.ReadBoolean();
                        bool fresh=l==null || l.Cookie!=tag || !ReferenceEquals(p,l.Peer);
                        if(fresh){l=new Link{Peer=p,Cookie=tag};links[sender]=l;nextFull=0;}
                        bool sendHistory=fresh || (tasks && !l.Tasks) || world!=epoch;
                        l.Seen=Now;l.Tasks=tasks;
                        Send(p,Op.Ack,w=>w.Write(Quests));
                        if(tasks && Quests && sendHistory) SendProgress(p,journal);
                        return;
                    }
                    if(l==null || tag!=l.Cookie || world!=epoch)return;
                    if(op==Op.Stop){links.Remove(sender);return;}
                    if(op==Op.Hit || op==Op.Engage)
                    {
                        uint seq=r.ReadUInt32();
                        if(l.Accept(seq))ReceiveHit(p,r,op==Op.Engage);
                    }
                    if(op==Op.Progress && Quests && l.Tasks) MergeProgress(r,true);
                    return;
                }
                if(sender!=NetSession.HostKey || tag!=cookie || world==0)return;
                if(op==Op.Ack && bytes.Length==27)
                {
                    if(epoch!=0 && epoch!=world){ClearEnemies();ScanEnemies();}
                    epoch=world;server=p;hostSeen=Now;
                    hostTasks=r.ReadBoolean();
                    return;
                }
                if(world!=epoch || !Linked)return;
                switch(op)
                {
                    case Op.Stop: ResetWorld();break;
                    case Op.State: ReadStates(r);break;
                    case Op.BossMotion: ReadBoss(r,bytes);break;
                    case Op.Kill: ApplyKill(r);break;
                    case Op.Phase: ApplyPhase(r);break;
                    case Op.Loot: ApplyLoot(r);break;
                    case Op.Progress: if(Quests && hostTasks)MergeProgress(r,false);break;
                }
            }
        }
    }
}
