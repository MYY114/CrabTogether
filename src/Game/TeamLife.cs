using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using HarmonyLib;
using Steamworks;

namespace CrabTogether
{
    // Delay only GameManager's death sequence. The real Player is already dead
    // and cannot fight while observing. The native sequence owns saving and spawning.
    internal static class TeamLife
    {
        static readonly List<RemotePeer> live=new List<RemotePeer>();
        static Player fallen;
        static GameManager manager;
        static string area;
        static bool waiting, releasing, teamSpawn;
        static byte sent=255;
        static float nextSend, until, answerAt, tutorialAt;
        static YesNoMenuWindow prompt;
        static MethodInfo answer, died;
        static RemotePeer watching;
        static Camera moved;
        static Vector3 previousPos, smoothPos;
        static Quaternion previousRot, smoothRot;
        static float previousFov;
        static bool snap;
        static float Now { get {return Time.unscaledTime;} }
        internal static bool Waiting {get{return waiting;}}
        internal static int Seconds {get{return until>0 ? Math.Max(0, (int)Math.Ceiling(until-Now)) : 0;}}
        internal static int Count {get{return live.Count;}}
        internal static RemotePeer Target {get{return watching;}}
        internal static bool Respawning {get{return teamSpawn;}}
        internal static bool Fresh(RemotePeer p)
        {
            return p.Scene==NetSession.SceneName && p.HasSnapshot && Now-p.LastSnapshotTime<NetSession.PeerTimeoutSeconds
                && Now-p.LifeTime<NetSession.PeerTimeoutSeconds && p.Life!=0;
        }
        internal static void Install()
        {
            var h=new Harmony("com.crabtogether.mod.team");
            try
            {
                answer=AccessTools.Method(typeof(YesNoMenuWindow),"Yes");
                died=AccessTools.Method(typeof(GameManager),"PlayerDied");
                if(answer==null || died==null)throw new MissingMethodException("Team respawn methods");
                h.Patch(died,new HarmonyMethod(typeof(TeamLife),"BeforeDeath"),null,null,null,null);
                h.Patch(AccessTools.Method(typeof(RespawnSpawnPoint),"SpawnPrompt"),null,
                    new HarmonyMethod(typeof(TeamLife),"OnPrompt"),null,null,null);
                WorldSync.ObserverTarget=delegate{return watching;};
                PlayerSync.AppendView=WriteView;
                Camera.onPreCull+=BeforeRender;
                Plugin.Log.LogInfo("[Team] spectator and group respawn ready");
            }
            catch(Exception ex){h.UnpatchSelf();Plugin.Log.LogError("[Team] "+ex);}
        }
        static void WriteView(BinaryWriter w,Player p)
        {
            Camera c=Camera.main;
            var pos=c!=null?c.transform.position:p.transform.position;
            var rot=c!=null?c.transform.eulerAngles:Vector3.zero;
            w.Write(pos.x);w.Write(pos.y);w.Write(pos.z);
            w.Write(rot.x);w.Write(rot.y);w.Write(rot.z);
            w.Write(c!=null?c.fieldOfView:0f);
            w.Write(p.startingHealth>0 ? Mathf.Clamp01(p.health/p.startingHealth):0f);
            PoseSync.WriteWeapon(w,p.view);
        }
        static void Send(byte value)
        {
            if(NetSession.Role==NetRole.None || NetSession.Peers.Count==0){sent=255;return;}
            if(sent==value && Now<nextSend)return;
            sent=value;nextSend=Now+0.65f;
            NetSession.Broadcast(new byte[]{(byte)MsgType.Life,value},NetSession.ChannelControl,Constants.k_nSteamNetworkingSend_Reliable);
        }
        static bool BeforeDeath(GameManager __instance)
        {
            if(releasing)return true;
            if(waiting)return false;
            var p=Player.singlePlayer;
            if(p==null || !p.dead || NetSession.Role==NetRole.None || BossWarpManager.inBossScenario)return true;
            bool together=false;
            foreach(var peer in NetSession.Peers.Values)
                if(Fresh(peer) && peer.Life!=3){together=true;break;}
            if(!together)return true;
            manager=__instance;fallen=p;area=NetSession.SceneName;waiting=true;until=0;
            Plugin.Log.LogInfo("[Team] down, delaying native respawn");
            return false;
        }
        static void OnPrompt(YesNoMenuWindow ___spawnedPrompt)
        {
            if(teamSpawn && ___spawnedPrompt!=null){prompt=___spawnedPrompt;answerAt=Now+0.25f;}
        }
        static void ClearWatch()
        {
            RestoreCamera();waiting=false;watching=null;live.Clear();until=0;
        }
        static void Resume(bool group)
        {
            var gm=manager;manager=null;
            ClearWatch();
            if(gm==null || fallen==null || Player.singlePlayer!=fallen)return;
            teamSpawn=group;releasing=true;
            Plugin.Log.LogInfo(group?"[Team] wipe, starting native respawn":"[Team] party unavailable, resuming normal respawn");
            try{died.Invoke(gm,null);}
            finally{releasing=false;}
        }
        internal static void Cycle(int step)
        {
            if(live.Count==0)return;
            int i=live.IndexOf(watching);
            var next=live[i<0?0:(i+step+live.Count)%live.Count];
            if(next!=watching){watching=next;snap=true;Plugin.Log.LogInfo("[Team] watching "+next.Name);}
        }
        internal static void Tick()
        {
            RestoreCamera();
            var p=Player.singlePlayer;
            if(teamSpawn && (NetSession.Role==NetRole.None || NetSession.SceneName!=area ||
                 (p!=null && p!=fallen && !p.dead)))
            {teamSpawn=false;prompt=null;fallen=null;Plugin.Log.LogInfo("[Team] respawn finished");}
            // A queued tutorial can otherwise pause a dead player's local game indefinitely.
            var ui=GUIManager.instance;
            if(Now>=tutorialAt && (waiting || teamSpawn) && p!=null && p.dead && ui!=null && ui.windowForcingPause && ui.windowOnTop is TutorialPopup)
            {
                Plugin.Log.LogInfo("[Team] dismissing tutorial while down");
                tutorialAt=Now+0.7f;
                ui.CloseTopWindow();
            }
            if(teamSpawn && prompt!=null && Now>=answerAt)
            {
                var choice=prompt;prompt=null;
                if(choice.gameObject.activeInHierarchy){answer.Invoke(choice,null);Plugin.Log.LogInfo("[Team] checkpoint confirmed");}
            }
            if(waiting && (NetSession.Role==NetRole.None || NetSession.SceneName!=area || p==null || p!=fallen))
                Resume(false);
            if(waiting)
            {
                live.Clear();int members=0;
                foreach(var peer in NetSession.Peers.Values)
                {
                    if(!Fresh(peer))continue;
                    members++;
                    if(peer.Life==1)live.Add(peer);
                }
                if(members==0)Resume(until>0);
                else if(live.Count>0)
                {
                    until=0;
                    if(!live.Contains(watching))Cycle(1);
                    if(Time.timeScale>0 && live.Count>1)
                    {
                        if(Input.GetKeyDown(KeyCode.LeftArrow))Cycle(-1);
                        if(Input.GetKeyDown(KeyCode.RightArrow))Cycle(1);
                    }
                }
                else
                {
                    watching=null;
                    if(until==0){until=Now+3f;Plugin.Log.LogInfo("[Team] all down, countdown started");}
                    if(Now>=until)Resume(true);
                }
            }
            byte life=0;
            if(waiting)life=2;
            else if(teamSpawn)life=3;
            else if(p!=null && !p.dead && !BossWarpManager.inBossScenario)life=1;
            Send(life);
        }
        static void RestoreCamera()
        {
            if(moved!=null)
            {
                moved.transform.SetPositionAndRotation(previousPos,previousRot);
                moved.fieldOfView=previousFov;
            }
            moved=null;
        }
        static void BeforeRender(Camera camera)
        {
            if(!waiting || watching==null || camera!=Camera.main)return;
            if(moved==null)LateTick();
            if(moved!=null && camera==moved)camera.transform.SetPositionAndRotation(smoothPos,smoothRot);
        }
        internal static void LateTick()
        {
            var peer=watching;
            if(!waiting || peer==null || peer.Life!=1)return;
            Camera c=Camera.main;
            if(c==null)return;
            var to=peer.ViewPos;
            var rot=Quaternion.Euler(peer.ViewAngles);
            bool valid=peer.ViewFov>=10 && peer.ViewFov<=155 && (to-peer.Pos).sqrMagnitude<=10000;
            if(!valid)
            {
                rot=Quaternion.Euler(15,peer.Yaw,0);
                to=peer.Pos+Vector3.up-rot*Vector3.forward*5f;
            }
            float k=snap || (smoothPos-to).sqrMagnitude>225?1f:1f-Mathf.Exp(-32f*Time.unscaledDeltaTime);
            snap=false;
            smoothPos=Vector3.Lerp(smoothPos,to,k);smoothRot=Quaternion.Slerp(smoothRot,rot,k);
            if(moved!=c){previousPos=c.transform.position;previousRot=c.transform.rotation;previousFov=c.fieldOfView;}
            moved=c;c.transform.SetPositionAndRotation(smoothPos,smoothRot);
            if(valid)c.fieldOfView=peer.ViewFov;
        }
    }
}