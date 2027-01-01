using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using HarmonyLib;

namespace CrabTogether
{
    internal static partial class WorldSync
    {
        static partial void PublishBoss();
        static partial void ReadBoss(BinaryReader r,byte[] bytes);
        static partial void ReleaseBoss(Mob m);
        static partial void InstallMirror();
        static partial void DamageFocus(Mob m,RemotePeer p);
        sealed partial class Mob
        {
            internal Enemy Target;
            internal ulong Key;
            internal uint Life;
            internal float LastHealth=-1, LastPoise=-1, LastState=-100, LastEngage;
            internal byte LastFlags;
            internal bool Dead, Hidden;
            internal int Clips=-1;
            internal bool RemoteKill;
            internal uint Phase;
            internal Vector3 Position;
            internal float Yaw, MotionTime;
            internal bool Moving;
        }
        static readonly Dictionary<ulong,Mob> mobs=new Dictionary<ulong,Mob>();
        static readonly Dictionary<Enemy,Mob> tracked=new Dictionary<Enemy,Mob>();
        static readonly HashSet<ulong> ambiguous=new HashSet<ulong>();
        static readonly HashSet<ulong> matched=new HashSet<ulong>();
        static readonly List<Mob> changed=new List<Mob>();
        static readonly List<Mob> stale=new List<Mob>();
        static uint nextLife;
        internal static Func<RemotePeer> ObserverTarget {get;set;}
        static RemotePeer ViewedPlayer()
        {
            return ObserverTarget==null ? null : ObserverTarget();
        }
        static bool Finite(float x){return !float.IsNaN(x) && !float.IsInfinity(x);}
        static ulong KeyFor(Enemy e)
        {
            var stats=e.enemyStats;
            string kind=e.gameObject.scene.name+"|"+e.GetType().Name+"|"+(stats==null?"":stats.ID)+"|";
            var state=e.GetComponent<SaveStateKillableEntity>();
            if(state!=null && !state.isDuplicate && !string.IsNullOrEmpty(state.UUID))
                return Id(kind+"uuid:"+state.UUID);
            // Position is deliberately excluded: a roaming enemy must keep the same id.
            var path=new StringBuilder(kind);
            for(Transform t=e.transform;t!=null;t=t.parent)
            {
                if(t.name.EndsWith("(Clone)",StringComparison.Ordinal))return 0;
                int rank=0;
                if(t.parent!=null)
                    for(int i=0;i<t.GetSiblingIndex();i++)if(t.parent.GetChild(i).name==t.name)rank++;
                path.Append('/').Append(t.name).Append('#').Append(rank);
            }
            return Id(path.ToString());
        }
        static void Restore(Mob m)
        {
            if(m.Hidden && m.Target!=null && !m.Target.dead)
            {
                m.Hidden=false;
                m.Target.gameObject.SetActive(true);
            }
        }
        static void ClearEnemies()
        {
            foreach(var m in mobs.Values){ReleaseBoss(m);Restore(m);}
            mobs.Clear();tracked.Clear();ambiguous.Clear();matched.Clear();rewards.Clear();changed.Clear();
            nextLife=0;
        }
        static void ScanEnemies()
        {
            ExpireLoot();
            stale.Clear();
            foreach(var m in mobs.Values)
            {
                if(m.Target==null)
                {
                    if(!m.Dead || !Hosting)stale.Add(m);
                    continue;
                }
                if(Hosting && m.Dead && !m.Target.dead && m.Target.health>0)
                {
                    m.Dead=false;m.Life=++nextLife;m.LastHealth=-1;m.Clips=-1;
                }
                if(!Hosting && matched.Contains(m.Key) && Now-m.LastState>7f)
                {
                    matched.Remove(m.Key);ReleaseBoss(m);Restore(m);
                }
            }
            foreach(var m in stale){ReleaseBoss(m);mobs.Remove(m.Key);tracked.Remove(m.Target);matched.Remove(m.Key);}
            if(Enemy.allEnemies==null)return;
            foreach(var e in Enemy.allEnemies)
            {
                if(e==null || e.enemyStats==null || e.isAlly || e is MultiEnemy || e is ExtraFocusTarget || tracked.ContainsKey(e) || e.startingHealth<=0 || !e.gameObject.activeInHierarchy)continue;
                ulong k=KeyFor(e);
                if(k==0 || ambiguous.Contains(k))continue;
                Mob prior;
                if(mobs.TryGetValue(k,out prior))
                {
                    if(prior.Target!=null && !prior.Target.dead)
                    {
                        ReleaseBoss(prior);ambiguous.Add(k);tracked.Remove(prior.Target);mobs.Remove(k);matched.Remove(k);
                        continue;
                    }
                    ReleaseBoss(prior);tracked.Remove(prior.Target);
                }
                var mob=new Mob{Key=k,Target=e,Life=Hosting ? ++nextLife : 0,Dead=e.dead};
                mobs[k]=mob;tracked[e]=mob;
            }
        }
        static byte Bits(Enemy e)
        {
            return (byte)((e.aggro?1:0)|(e.isBoss?2:0)|(e.dead?4:0));
        }
        static void PublishEnemies(bool full)
        {
            changed.Clear();
            foreach(var m in mobs.Values)
            {
                var e=m.Target;
                if(e==null || m.Dead)
                {
                    if(full && m.Dead)changed.Add(m);
                    continue;
                }
                if(!e.gameObject.activeInHierarchy || e.enemyStats==null)continue;
                var bits=Bits(e);
                bool moving=e.aggro && (e.isBoss || (e.transform.position-m.Position).sqrMagnitude>0.01f ||
                    Math.Abs(Mathf.DeltaAngle(e.transform.eulerAngles.y,m.Yaw))>3f || Now-m.LastState>(e.isBoss?0.2f:0.55f));
                if(!full && !moving && e.health==m.LastHealth && bits==m.LastFlags && Math.Abs(e.GetCurrentPoise()-m.LastPoise)<0.5f)continue;
                m.Position=e.transform.position;m.Yaw=e.transform.eulerAngles.y;m.LastState=Now;
                m.LastHealth=e.health;m.LastPoise=e.GetCurrentPoise();m.LastFlags=bits;
                changed.Add(m);
            }
            for(int first=0;first<changed.Count;first+=26)
            {
                int count=Math.Min(26,changed.Count-first);
                SendAll(Op.State,delegate(BinaryWriter w){
                    w.Write((byte)count);
                    for(int j=first;j<first+count;j++)
                    {
                        Mob m=changed[j];
                        w.Write(m.Key);w.Write(m.Life);
                        w.Write(m.Dead ? (byte)4 : m.LastFlags);
                        w.Write(m.LastHealth);w.Write(m.LastPoise);
                        w.Write(m.Position.x);w.Write(m.Position.y);w.Write(m.Position.z);w.Write(m.Yaw);
                    }
                });
            }
        }
        static void ReadStates(BinaryReader r)
        {
            int count=r.ReadByte();
            if(count>26 || r.BaseStream.Length-r.BaseStream.Position!=count*37)return;
            for(int i=0;i<count;i++)
            {
                ulong key=r.ReadUInt64();uint life=r.ReadUInt32();int bits=r.ReadByte();
                float hp=r.ReadSingle(), poise=r.ReadSingle();
                var pos=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                float yaw=r.ReadSingle();
                Mob m;
                if(!mobs.TryGetValue(key,out m) || m.Target==null || !Finite(hp) || !Finite(poise) || life==0 || life<m.Life)continue;
                Enemy e=m.Target;
                if(life!=m.Life){ReleaseBoss(m);m.Life=life;m.RemoteKill=false;m.Clips=-1;m.Dead=false;m.Phase=0;}
                matched.Add(key);m.LastState=Now;m.Moving=false;
                if((bits&4)!=0)
                {
                    ReleaseBoss(m);m.Dead=true;
                    // A historical kill is not a fresh reward. Hide the local copy only for this room.
                    if(!e.dead && !m.Hidden && e.gameObject.activeSelf)
                    {m.Hidden=true;e.gameObject.SetActive(false);}
                    continue;
                }
                if(e.dead || m.Dead || hp<=0 || e.isBoss!=((bits&2)!=0))continue;
                Restore(m);
                if(Math.Abs(e.health-hp)>0.001f)e.SetHealth(Math.Min(hp,e.startingHealth));
                if(poise>=0 && e.GetMaxPoise()>0 && Math.Abs(e.GetCurrentPoise()-poise)>0.05f)e.SetPoise(poise);
                var player=Player.singlePlayer;
                if((bits&1)==0 || player==null || !Finite(yaw) || Math.Abs(yaw)>360 ||
                   !Finite(pos.x) || !Finite(pos.y) || !Finite(pos.z))continue;
                var viewed=ViewedPlayer();
                var center=viewed==null?player.transform.position:viewed.Pos;
                if(viewed==null && !player.dead && !e.aggro && Nearby(e,center,80))e.Aggro();
                if(CanFollow(e,pos,center))
                {m.Position=pos;m.Yaw=yaw;m.MotionTime=Now;m.Moving=true;}
            }
        }
        // Only correct a boss when the local copy and host target are both near the player.
        static bool CanFollow(Enemy e,Vector3 target,Vector3 player)
        {
            if(!e.isBoss)return Nearby(e,player,90) && Nearby(e,target,35);
            return Nearby(e,player,120) && (target-player).sqrMagnitude<=120*120 && Nearby(e,target,160);
        }
        static void FollowEnemies()
        {
            float dt=Time.deltaTime;
            var player=Player.singlePlayer;
            var viewed=ViewedPlayer();
            if(dt<=0 || player==null || (player.dead && viewed==null) || player.inCutscene)return;
            var center=viewed==null?player.transform.position:viewed.Pos;
            foreach(var m in mobs.Values)
            {
                Enemy e=m.Target;
                if(!m.Moving || m.Dead || Now-m.MotionTime>0.65f || e==null || e.dead || (!e.aggro && viewed==null) ||
                   !e.gameObject.activeInHierarchy || e.rb==null || e.rb.isKinematic ||
                   !CanFollow(e,m.Position,center))continue;
                var t=e.transform;
                // Cancel a divergent local charge, then return to normal interpolation.
                if(e.isBoss && (m.Position-t.position).sqrMagnitude>12*12)
                {
                    e.rb.velocity=Vector3.zero;
                    t.position=m.Position;
                    var facing=t.eulerAngles;facing.y=m.Yaw;t.eulerAngles=facing;
                    continue;
                }
                float step=Math.Min(1f,dt*(e.isBoss?24f:14f));
                if((m.Position-t.position).sqrMagnitude>0.0025f)
                    t.position=Vector3.MoveTowards(t.position,Vector3.Lerp(t.position,m.Position,step),Math.Min(1f,dt*(e.isBoss?55f:20f)));
                var angles=t.eulerAngles;
                angles.y=Mathf.LerpAngle(angles.y,m.Yaw,step);
                t.eulerAngles=angles;
            }
        }
        static bool Nearby(Enemy e,Vector3 pos,float distance)
        {
            return (e.transform.position-pos).sqrMagnitude<=distance*distance;
        }
        static bool Controlled(Enemy e,out Mob m)
        {
            m=null;
            return e!=null && Linked && !Hosting && tracked.TryGetValue(e,out m) && matched.Contains(m.Key)
                && !m.Dead && Now-m.LastState<7f;
        }
        static bool BeforeHit(Entity __instance,HitEvent __0,ref bool __result)
        {
            try
            {
                Mob m;
                if(applying || !Controlled(__instance as Enemy,out m))return true;
                if(__0!=null && __0.source is Player)
                {
                    float amount=__0.damage;
                    if(Finite(amount) && amount>0)SendStrike(m,amount);
                }
                // Environment damage and enemy-on-enemy hits are resolved only on the host.
                __result=false;return false;
            }
            catch(Exception e){Warn(e);return true;}
        }
        static bool SendStrike(Mob m,float damage)
        {
            return Send(server,damage>0 ? Op.Hit : Op.Engage,delegate(BinaryWriter w)
            {
                w.Write(++serial);w.Write(m.Key);w.Write(m.Life);w.Write(damage);
            });
        }
        // Scripted bosses can consume a lethal hit to switch forms without calling base Enemy.Die.
        static void AfterHit(Entity __instance,bool __result)
        {
            try
            {
                if(!__result || !Hosting || !Linked)return;
                var e=__instance as Enemy;
                Mob m;
                if(e==null || !tracked.TryGetValue(e,out m) || m.Dead)return;
                if(e.dead){AfterDie(e);return;}
                if(!e.isBoss)return;
                m.Phase++;
                SendAll(Op.Phase,w=>{w.Write(m.Key);w.Write(m.Life);w.Write(m.Phase);});
            }
            catch(Exception e){Warn(e);}
        }
        static void ApplyPhase(BinaryReader r)
        {
            if(r.BaseStream.Length-r.BaseStream.Position!=16)return;
            ulong id=r.ReadUInt64();uint life=r.ReadUInt32(),phase=r.ReadUInt32();
            Mob m;
            if(!mobs.TryGetValue(id,out m) || !matched.Contains(id) || m.Life!=life || m.Dead ||
               m.Target==null || !m.Target.isBoss || m.Target.dead || phase<=m.Phase)return;
            ReleaseBoss(m);m.Phase=phase;
            applying=true;
            try { m.Target.TakeDamage(m.Target.health+1f); }
            finally { applying=false; }
        }
        static void AggroStarted(Enemy __instance)
        {
            try
            {
                Mob m;
                if(Controlled(__instance,out m) && Now-m.LastEngage>1f)
                {m.LastEngage=Now;SendStrike(m,0);}
            }
            catch(Exception e){Warn(e);}
        }
        static void ReceiveHit(RemotePeer p,BinaryReader r,bool engage)
        {
            if(r.BaseStream.Length-r.BaseStream.Position!=16 || !p.HasSnapshot || Now-p.LastSnapshotTime>3f)return;
            ulong key=r.ReadUInt64();uint life=r.ReadUInt32();float damage=r.ReadSingle();
            Mob m;
            if(!mobs.TryGetValue(key,out m) || m.Life!=life || m.Dead || m.Target==null || !Finite(damage))return;
            var e=m.Target;
            if(e.dead || e.isAlly || !e.gameObject.activeInHierarchy || !Nearby(e,p.Pos,engage?45:100))return;
            if(!e.aggro)e.Aggro();
            if(engage || damage<=0 || e.isInvincible || e.health<=0)return;
            DamageFocus(m,p);
            e.TakeDamage(Math.Min(e.health,damage));
            m.LastHealth=-1;
        }
        static void BeforeDie(Enemy __instance)
        {
            try
            {
                Mob m;
                if(!Hosting || !Linked || __instance.dead || !tracked.TryGetValue(__instance,out m) || m.Dead || m.Clips>=0)return;
                // Roll currency once on the host before the delayed native drop coroutine.
                m.Clips=__instance.CalculateClipsToDrop();
            }
            catch(Exception e){Warn(e);}
        }
        static void AfterDie(Enemy __instance)
        {
            try
            {
                Mob m;
                if(!Hosting || !Active || !tracked.TryGetValue(__instance,out m) || m.Dead || !__instance.dead)return;
                m.Dead=true;
                SendAll(Op.Kill,delegate(BinaryWriter w){w.Write(m.Key);w.Write(m.Life);w.Write(m.Clips);});
            }
            catch(Exception e){Warn(e);}
        }
        static void ApplyKill(BinaryReader r)
        {
            if(r.BaseStream.Length-r.BaseStream.Position!=16)return;
            ulong id=r.ReadUInt64();uint life=r.ReadUInt32();int clips=r.ReadInt32();
            Mob m;
            if(!mobs.TryGetValue(id,out m) || !matched.Contains(id) || m.Life!=life || m.Dead ||
               m.Target==null || m.Target.dead || !m.Target.gameObject.activeInHierarchy)return;
            var e=m.Target;
            m.Dead=true;ReleaseBoss(m);m.RemoteKill=true;m.Clips=clips>=0 && clips<=1000000?clips:0;
            RememberLoot(m);
            applying=true;
            try
            {
                var hit=new HitEvent(e);
                e.health=0;
                e.Die(hit);
                if(e.dead)GameManager.events.TriggerEntityKilled(hit);
            }
            finally{applying=false;}
        }
    }
}
