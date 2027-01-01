using System;
using System.IO;
using UnityEngine;
using HarmonyLib;

namespace CrabTogether
{
    internal static partial class WorldSync
    {
        sealed partial class Mob
        {
            internal StaticHitbox[] boxes;
            internal bool mirrored, events;
            internal Animator driver;
            internal AIState resume;
            internal float received,focusUntil;
            internal RemotePeer focus;
            internal ulong mask;
        }
        static partial void InstallMirror()
        {
            var h=new Harmony("com.crabtogether.mod.boss");
            var guard=new HarmonyMethod(AccessTools.Method(typeof(WorldSync),"AllowAnimationLogic"));
            foreach(var t in typeof(Player).Assembly.GetTypes())
            {
                if(!typeof(StateMachineBehaviour).IsAssignableFrom(t))continue;
                foreach(var method in AccessTools.GetDeclaredMethods(t))
                    if(method.Name.StartsWith("OnState") && method.GetParameters().Length>0 &&
                       method.GetParameters()[0].ParameterType==typeof(Animator) && !method.IsAbstract)
                        h.Patch(method,guard,null,null,null,null);
            }
            Patch(h,typeof(AIState),"EnterState","AllowDecision",null);
            Patch(h,typeof(Enemy),"get_aggroTargetPosition",null,"HostFocus");
        }
        static bool AllowAnimationLogic(Animator __0)
        {
            if(RemotePuppet.IsReplica(__0))return false;
            if(!Hosting && Enabled)
                foreach(var m in mobs.Values)if(m.mirrored && m.driver==__0)return false;
            return true;
        }
        static bool AllowDecision(AIState __instance)
        {
            if(Hosting || !Enabled)return true;
            var e=__instance.character as Enemy;
            Mob m;
            return !Controlled(e,out m) || !m.mirrored;
        }
        static partial void DamageFocus(Mob m,RemotePeer p)
        {
            if(m.Target.isBoss){m.focus=p;m.focusUntil=Now+2.8f;}
        }
        static void HostFocus(Enemy __instance,ref Vector3 __result)
        {
            Mob m;
            if(!Hosting || !Linked || !tracked.TryGetValue(__instance,out m) || !__instance.isBoss)return;
            var p=Player.singlePlayer.dead?ViewedPlayer():(m.focusUntil>Now?m.focus:null);
            if(p!=null && p.Life==1 && TeamLife.Fresh(p) && links.ContainsKey(p.Id.m_SteamID) && Nearby(__instance,p.Pos,65))
                __result=p.Pos;
        }
        static StaticHitbox[] Boxes(Mob m)
        {
            if(m.boxes==null)m.boxes=m.Target.GetComponentsInChildren<StaticHitbox>(true);
            return m.boxes;
        }
        internal static string BossReport()
        {
            if(!Enabled)return "共斗未开启";
            if(!Linked)return "等待共斗连接";
            foreach(var m in mobs.Values)
            {
                var e=m.Target;
                if(e==null || m.Dead || !e.isBoss || !e.gameObject.activeInHierarchy ||
                    (!m.mirrored && (m.LastFlags&3)!=3))continue;
                return "Boss  "+Mathf.CeilToInt(e.health)+"/"+Mathf.CeilToInt(e.startingHealth)+"    "+
                    (Hosting?"房主控制":m.mirrored?"上次更新 "+Mathf.RoundToInt((Now-m.received)*1000)+" ms":"等待动作");
            }
            return "共斗已连接    暂无交战首领";
        }
        static partial void PublishBoss()
        {
            foreach(var m in changed)
            {
                var e=m.Target;
                if(e==null || m.Dead || (m.LastFlags&3)!=3 || e.view==null)continue;
                var a=e.view.anim;
                if(a==null || !a.isInitialized || a.layerCount==0)continue;
                var boxes=Boxes(m);
                ulong mask=0;
                int n=Math.Min(64,boxes.Length);
                for(int i=0;i<n;i++)
                    if(boxes[i]!=null && boxes[i].isActiveAndEnabled && boxes[i].hitboxEnabled)mask|=1UL<<i;
                SendAll(Op.BossMotion,w=>{
                    w.Write(m.Key);w.Write(m.Life);w.Write((byte)n);w.Write(mask);
                    PoseSync.Write(w,a);
                });
            }
        }
        static partial void ReadBoss(BinaryReader r,byte[] bytes)
        {
            if(bytes.Length<48)return;
            ulong key=r.ReadUInt64();uint life=r.ReadUInt32();
            int n=r.ReadByte();ulong mask=r.ReadUInt64();int at=(int)r.BaseStream.Position;
            int count=r.ReadByte();
            Mob m;
            if(n>64 || count<1 || count>12 || bytes.Length!=at+1+9*count ||
                !mobs.TryGetValue(key,out m) || m.Life!=life || !matched.Contains(key) ||
                !m.Moving || m.Dead || Now-m.MotionTime>0.5f)return;
            var e=m.Target;var p=Player.singlePlayer;
            if(e==null || e.dead || !e.isBoss || !e.gameObject.activeInHierarchy || p==null ||
                p.inCutscene || e.view==null || (p.dead && ViewedPlayer()==null))return;
            var anim=e.view.anim;
            if(anim==null || !anim.isInitialized || anim.layerCount<count ||
                !anim.HasState(0,BitConverter.ToInt32(bytes,at+1)) || Math.Min(64,Boxes(m).Length)!=n)return;
            if(m.mirrored && m.driver!=anim)ReleaseBoss(m);
            if(!m.mirrored)
            {
                m.driver=anim;m.events=anim.fireEvents;m.resume=(AIState)AccessTools.PropertyGetter(typeof(Character),"defaultState").Invoke(e,null);
                m.mirrored=true;
                e.BreakAI();
                anim.fireEvents=false;
                Plugin.Log.LogInfo("[Boss] following host: "+e.name+" layers="+count+" hitboxes="+n);
            }
            m.mask=mask;m.received=Now;
            PoseSync.Play(anim,bytes,at);
        }
        static void ApplyBoxes(Mob m,bool clear)
        {
            var b=m.boxes;
            if(b==null)return;
            for(int i=0;i<Math.Min(b.Length,64);i++)
            {
                var h=b[i]; if(h==null || h.transform==m.Target.transform)continue;
                bool on=!clear && (m.mask&(1UL<<i))!=0;
                if(h is Hitbox && ((Hitbox)h).hitboxAlwaysEnabled)continue;
                if(on && !h.gameObject.activeSelf && h.transform.IsChildOf(m.Target.transform))
                    h.gameObject.SetActive(true);
                if(h.hitboxEnabled!=on)h.hitboxEnabled=on;
            }
        }
        internal static void BossTick()
        {
            if(Hosting || !Enabled)return;
            foreach(var m in mobs.Values)
            {
                if(!m.mirrored)continue;
                var e=m.Target;var p=Player.singlePlayer;
                if(!Linked || e==null || e.dead || m.Dead || !e.gameObject.activeInHierarchy ||
                   Now-m.received>0.65f || m.driver==null || p==null || p.inCutscene ||
                   (p.dead && ViewedPlayer()==null))
                {ReleaseBoss(m);continue;}
                if(e.currentAIState!=null)e.BreakAI();
                if(e.rb!=null && !e.rb.isKinematic)e.rb.velocity=Vector3.zero;
                var t=e.transform;
                float f=1f-Mathf.Exp(-58f*Time.unscaledDeltaTime);
                t.position=(m.Position-t.position).sqrMagnitude>16?m.Position:Vector3.Lerp(t.position,m.Position,f);
                var angles=t.eulerAngles;angles.y=Mathf.LerpAngle(angles.y,m.Yaw,f);t.eulerAngles=angles;
                ApplyBoxes(m,false);
            }
        }
        static partial void ReleaseBoss(Mob m)
        {
            if(!m.mirrored)return;
            m.mirrored=false;
            if(m.driver!=null)m.driver.fireEvents=m.events;
            var e=m.Target;
            if(e==null || e.dead)return;
            ApplyBoxes(m,true);
            if(m.resume!=null && e.gameObject.activeInHierarchy && e.currentAIState==null && !m.Dead)
                m.resume.EnterState();
            Plugin.Log.LogInfo("[Boss] released "+e.name);
        }
    }
}