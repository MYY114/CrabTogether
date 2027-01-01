using UnityEngine;
using System;

namespace CrabTogether
{
    internal static class TideTravel
    {
        internal static string Notice="";
        static float expires,next,limit,cooldown;
        static bool joined;
        static float Now {get{return Time.unscaledTime;}}
        internal static void Say(string s)
        {
            Notice=s;expires=Now+5;
            Plugin.Log.LogInfo("[Tide] "+s);
        }
        internal static void Reset(){joined=false;next=limit=cooldown=0;}
        internal static void Tick()
        {
            if(Now>=expires)Notice="";
            if(NetSession.Role!=NetRole.Client || joined || Now<next)return;
            next=Now+0.75f;
            var me=Player.singlePlayer;
            if(me==null || me.dead || me.inCutscene || me.inMoonShell || Time.timeScale<=0)return;
            RemotePeer peer;
            NetSession.Peers.TryGetValue(NetSession.HostKey,out peer);
            if(!Ready(peer))
            {
                peer=null;
                foreach(var other in NetSession.Peers.Values)if(Ready(other)){peer=other;break;}
            }
            if(peer==null)return;
            if(limit==0)limit=Now+12;
            if(Now>limit){joined=true;Say("未找到安全落点，可在小队页重试");return;}
            if((me.transform.position-peer.Pos).sqrMagnitude<6.25f){joined=true;return;}
            Move(peer,true);
        }
        static bool Ready(RemotePeer p)
        {
            return p!=null && p.Life==1 && TeamLife.Fresh(p) && Now-p.LastSnapshotTime<1.5f;
        }
        internal static void Move(RemotePeer p,bool auto)
        {
            string result=Travel(p);
            if(result==null)
            {
                joined=true;cooldown=Now+3;
                Say("已抵达 "+p.Name+" 身边");
            }
            else if(!auto)Say(result);
        }
        static string Travel(RemotePeer peer)
        {
            var me=Player.singlePlayer;
            if(me==null || me.dead || me.inCutscene || me.inMoonShell || Time.timeScale<=0 ||
               me.respawningFromCliff || BossWarpManager.inBossScenario || me.attacking)
                return "当前状态无法传送";
            if(Now<cooldown)return "浮标正在回收，请稍候";
            if(!Ready(peer) || !NetSession.Peers.ContainsKey(peer.Id.m_SteamID))return "需要同地图的存活队友";
            if(!peer.OnGround)return "请等队友落地";
            for(int i=0;i<12;i++)
            {
                var dir=Quaternion.Euler(0,peer.Yaw+180+i*137.5f,0)*Vector3.forward;
                var spot=peer.Pos+dir*(i<6?1.6f:2.35f);
                RaycastHit hit;
                if(!Physics.Raycast(spot+Vector3.up*1.6f,Vector3.down,out hit,3.5f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                  || hit.normal.y<0.72f || hit.rigidbody!=null || Mathf.Abs(hit.point.y-peer.Pos.y)>1.5f)continue;
                Vector3 foot=hit.point+Vector3.up*0.18f;
                if(Physics.CheckCapsule(foot+Vector3.up*0.42f,foot+Vector3.up*1.1f,0.36f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                  || Physics.Linecast(peer.Pos+Vector3.up*0.8f,foot+Vector3.up*0.8f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
                bool occupied=false;
                foreach(var q in NetSession.Peers.Values)
                    if(Ready(q) && (q.Pos-foot).sqrMagnitude<1.0f){occupied=true;break;}
                if(occupied)continue;
                me.velocity=Vector3.zero;
                me.transform.position=foot;
                return null;
            }
            return "队友附近没有安全落点，靠近后再试";
        }
    }
}