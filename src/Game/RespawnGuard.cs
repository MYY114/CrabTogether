using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace CrabTogether
{
    internal static class RespawnGuard
    {
        internal static void Install()
        {
            // The game yields ReloadGameScenesRoutine before destroying the old Player.
            // Patch only this cleanup call, leaving placement, HUD and corpse creation intact.
            var harmony=new Harmony("com.crabtogether.mod.respawn");
            try
            {
                var iterator=AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(GameManager),"Respawn_Proper"));
                if(iterator==null)throw new MissingMethodException("Respawn_Proper.MoveNext");
                harmony.Patch(iterator,null,null,new HarmonyMethod(typeof(RespawnGuard),"RewriteCleanup"),null,null);
                Plugin.Log.LogInfo("[Respawn] reload guard ready");
            }
            catch(Exception ex)
            {
                harmony.UnpatchSelf();
                Plugin.Log.LogWarning("[Respawn] reload guard unavailable: "+ex);
            }
            try
            {
                new Harmony("com.crabtogether.mod.terrain").Patch(
                    AccessTools.Method(typeof(TerrainDetector),"WorldPosToSplatCoord"),null,
                    new HarmonyMethod(typeof(RespawnGuard),"CheckTerrain"),null,null,null);
            }
            catch(Exception ex){Plugin.Log.LogWarning("[Respawn] terrain guard unavailable: "+ex);}
        }

        // A newly positioned player can briefly be outside the previous terrain tile.
        // Native lookup rejects upper bounds but misses negative indices. Route those
        // samples through its existing no-material path instead of sampling a wrong tile.
        static void CheckTerrain(ref Vector3 __result,float[,,] ___splatmapData)
        {
            if(___splatmapData==null || (NetSession.Role==NetRole.None && !TideItems.PracticeTransition))return;
            if((uint)(int)__result.z>=(uint)___splatmapData.GetLength(0) ||
               (uint)(int)__result.x>=(uint)___splatmapData.GetLength(1))
                __result.z=___splatmapData.GetLength(0);
        }

        static IEnumerable<CodeInstruction> RewriteCleanup(IEnumerable<CodeInstruction> code)
        {
            var list=new List<CodeInstruction>(code);
            var player=AccessTools.PropertyGetter(typeof(Player),"singlePlayer");
            var obj=AccessTools.PropertyGetter(typeof(Component),"gameObject");
            var destroy=AccessTools.Method(typeof(UnityEngine.Object),"Destroy",new Type[]{typeof(UnityEngine.Object)});
            int found=0;
            for(int i=1;i+1<list.Count;i++)
            {
                if(!list[i-1].Calls(player) || !list[i].Calls(obj) || !list[i+1].Calls(destroy))continue;
                list[i].opcode=OpCodes.Call;
                list[i].operand=AccessTools.Method(typeof(RespawnGuard),"OldObject");
                found++;
            }
            if(found!=1)throw new InvalidOperationException("Unexpected respawn cleanup signature");
            return list;
        }

        static GameObject OldObject(Player old)
        {
            if(old!=null || NetSession.Role==NetRole.None)return old.gameObject;
            // Unity Destroy(null) is a no-op. Continue the native respawn coroutine.
            Plugin.Log.LogInfo("[Respawn] old player already unloaded, continuing native placement");
            return null;
        }
    }
}
