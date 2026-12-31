using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using HarmonyLib;

namespace CrabTogether
{
    internal static partial class WorldSync
    {
        sealed class Pick
        {
            internal GameObject Object;
            internal int Table,Index;
        }
        sealed class Capture
        {
            internal Mob Mob;
            internal readonly List<Pick> Picks=new List<Pick>();
        }
        [ThreadStatic] static Capture capture;
        static uint nextLoot;
        sealed class Reward
        {
            internal uint Life,Last;
            internal DropData[] Tables;
            internal Scene Scene;
            internal Vector3 Position;
            internal float Until;
        }
        static readonly Dictionary<ulong,Reward> rewards=new Dictionary<ulong,Reward>();
        static void RememberLoot(Mob m)
        {
            var e=m.Target;
            rewards[m.Key]=new Reward{Life=m.Life,Tables=e.dropData,Scene=e.gameObject.scene,
                Position=e.transform.position,Until=Now+30};
        }
        static void ExpireLoot()
        {
            if(rewards.Count==0)return;
            expired.Clear();
            foreach(var kv in rewards)if(kv.Value.Until<Now)expired.Add(kv.Key);
            foreach(var key in expired)rewards.Remove(key);
        }
        static void InstallPatches()
        {
            var harmony=new Harmony("com.crabtogether.mod.world");
            try
            {
                Patch(harmony,typeof(Entity),"TakeDamage","BeforeHit","AfterHit",new Type[]{typeof(HitEvent)});
                Patch(harmony,typeof(Enemy),"TriggerAggro",null,"AggroStarted");
                Patch(harmony,typeof(Enemy),"Die","BeforeDie","AfterDie",new Type[]{typeof(HitEvent)});
                Patch(harmony,typeof(Enemy),"CalculateClipsToDrop","UseSharedClips",null);
                Patch(harmony,typeof(Enemy),"SpawnDrops","BeginDrops",null,null,"FinishDrops");
                Patch(harmony,typeof(DropData),"DropSelection",null,"Selected",new Type[]{typeof(int)});
            }
            catch { harmony.UnpatchSelf(); throw; }
        }
        static HarmonyMethod Hook(string name)
        {
            if(name==null)return null;
            var m=typeof(WorldSync).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic);
            if(m==null)throw new MissingMethodException(name);
            return new HarmonyMethod(m);
        }
        static void Patch(Harmony h,Type type,string name,string pre,string post,Type[] args=null,string end=null)
        {
            var m=AccessTools.Method(type,name,args);
            if(m==null)throw new MissingMethodException(type.Name,name);
            h.Patch(m,Hook(pre),Hook(post),null,Hook(end),null);
        }
        static bool UseSharedClips(Enemy __instance,ref int __result)
        {
            Mob m;
            if(!Enabled || !tracked.TryGetValue(__instance,out m) || m.Clips<0 || (!Hosting && !m.RemoteKill))return true;
            __result=m.Clips;
            return false;
        }
        static bool BeginDrops(Enemy __instance,out Capture __state)
        {
            __state=capture;
            capture=null;
            Mob m;
            if(!Enabled || !tracked.TryGetValue(__instance,out m))return true;
            if(m.RemoteKill)return false;
            if(Hosting && Linked)capture=new Capture{Mob=m};
            return true;
        }
        static void Selected(DropData __instance,int __0,GameObject __result)
        {
            if(capture==null || __result==null || capture.Mob.Target==null)return;
            DropData[] tables=capture.Mob.Target.dropData;
            if(tables==null)return;
            int group=Array.IndexOf(tables,__instance);
            if(group>=0 && __0>=0 && __0<__instance.dropTable.Length)
                capture.Picks.Add(new Pick{Object=__result,Table=group,Index=__0});
        }
        static void FinishDrops(Capture __state)
        {
            var c=capture;
            capture=__state;
            if(c==null || !Hosting || !Linked)return;
            try
            {
                foreach(var pick in c.Picks)
                {
                    if(pick.Object==null)continue;
                    Vector3 pos=pick.Object.transform.position;
                    uint order=++nextLoot;
                    SendAll(Op.Loot,delegate(BinaryWriter w)
                    {
                        w.Write(c.Mob.Key);w.Write(c.Mob.Life);w.Write(order);
                        w.Write(pick.Table);w.Write(pick.Index);
                        w.Write(pos.x);w.Write(pos.y);w.Write(pos.z);
                    });
                }
            }
            catch(Exception e){Warn(e);}
        }
        static void ApplyLoot(BinaryReader r)
        {
            if(r.BaseStream.Length-r.BaseStream.Position!=36)return;
            ulong id=r.ReadUInt64();uint life=r.ReadUInt32(),order=r.ReadUInt32();
            int table=r.ReadInt32(),index=r.ReadInt32();
            var pos=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            Reward reward;
            if(!rewards.TryGetValue(id,out reward) || reward.Life!=life || order<=reward.Last ||
               Now>reward.Until || !reward.Scene.isLoaded || !((reward.Position-pos).sqrMagnitude<=3600f))return;
            DropData[] drops=reward.Tables;
            if(drops==null || table<0 || table>=drops.Length || drops[table]==null)return;
            DropData data=drops[table];
            if(data.dropTable==null || index<0 || index>=data.dropTable.Length || data.dropTable[index]==null ||
                data.dropTable[index].item==null)return;
            reward.Last=order;
            // Only instantiate an existing entry in this enemy's own local loot table.
            var spawn=data.DropSelection(index);
            if(spawn==null)return;
            SceneManager.MoveGameObjectToScene(spawn,reward.Scene);
            spawn.transform.SetPositionAndRotation(pos,Quaternion.identity);
        }
    }
}
