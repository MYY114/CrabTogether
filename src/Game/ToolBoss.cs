using System;
using System.Collections.Generic;
using UnityEngine;
using HarmonyLib;
using Obj=UnityEngine.Object;

namespace CrabTogether
{
    internal static partial class TideItems
    {
        static bool practice, entered;
        static float launchTime, terrainUntil;
        internal static bool PracticeTransition { get {return practice || Time.unscaledTime<terrainUntil;} }
        static Enemy sparring;
        static float aggroAt;
        static void BossPage()
        {
            var options=new List<Entry>{
                new Entry(7,"独立挑战","挑战","挑选首领，进入原版战场。使用临时进度，结束后返回。",delegate{Fights(0);}),
                new Entry(4,"召唤陪练","召唤","在身旁生成本地图已加载的单体首领副本。特殊场地首领请用独立挑战。",delegate{Nearby(0);})
            };
            if(sparring!=null)options.Add(new Entry(2,"移除陪练","移除","保留原版首领。",delegate{RemoveSparring();BossPage();}));
            ToolsList(options,ShowTools);
        }
        static string BossTitle(string key,string fallback)
        {
            string name=string.IsNullOrEmpty(key)?"":LocalizedText.GetText(key,true);
            return string.IsNullOrEmpty(name)||name.StartsWith("LOC:")?fallback:Clean(name,44);
        }
        static string BossCaption(string name)
        {
            switch(name){
                case "警卫队长内弗罗":return "内弗罗";
                case "憩潮暴君玛吉斯塔":return "玛吉斯塔";
                case "恐吓螃蟹平家蟹":return "平家蟹";
                case "凝乳培根蛋酱意大利面鉴赏家":return "意面鉴赏家";
                case "疾奔污泥压路机":return "污泥压路机";
                case "贪得无厌寄居蟹":return "贪婪寄居蟹";
                case "风投资本蟹罗兰德":return "罗兰德";
                case "漂白之王坎特查":return "坎特查";
                case "偷走螺轮的螃蟹费斯":return "费斯";
                case "极度无礼的蜗牛":return "无礼蜗牛";
            }
            return name.Contains("帕腊水母")?"帕腊水母":Clean(name,6);
        }
        static int Sequence(BossRushScenarioData data)
        {
            int n;
            string[] s=data.name.Split('_');
            return s.Length>1 && s[0]=="CM" && int.TryParse(s[1],out n)?n:999;
        }
        static void Fights(int page)
        {
            var sets=Resources.FindObjectsOfTypeAll<BossRushScenarioData>();
            Array.Sort(sets,(a,b)=>Sequence(a).CompareTo(Sequence(b)));
            var seen=new HashSet<string>();
            var entries=new List<Entry>();
            foreach(var set in sets)
            {
                if(set.bosses==null)continue;
                foreach(var row in set.bosses)
                {
                    var warp=row.warpFile;
                    if(warp==null || !seen.Add(warp.name))continue;
                    int index=seen.Count-1;
                    if(index/10!=page)continue;
                    string name=BossTitle(row.bossDisplayNameIndex,warp.name);
                    string note=name+"\n按 F8 可退出挑战，返回时游戏会保存。";
                    entries.Add(new Entry(4,name,BossCaption(name),note,delegate{
                        Ask("进入挑战",note,delegate{
                            if(!CanFight() || warp==null)return;
                            RemoveSparring();ToggleTools();shield=false;
                            BossWarpManager.StartBossScenario(warp);
                            practice=true;entered=false;launchTime=Time.unscaledTime;
                        },delegate{Fights(page);});
                    }){picture=set.thumbnail});
                }
            }
            if(seen.Count==0){TideTravel.Say("尚未载入挑战，请进入地图后再试");return;}
            Navigation(entries,page,seen.Count,Fights,BossPage);
        }
        static bool CanFight()
        {
            if(Online || NetSession.LobbyPending){TideTravel.Say("首领练习仅限单人，请先离开房间");return false;}
            if(Boss.IsBossActive() || BossWarpManager.inBossScenario){TideTravel.Say("请先结束当前首领战");return false;}
            return true;
        }
        static void LeavePractice()
        {
            if(!practice || !BossWarpManager.inBossScenario)return;
            ToggleTools();practice=false;terrainUntil=Time.unscaledTime+15;
            BossWarpManager.EndBossScenario();
        }
        static void Nearby(int page)
        {
            var entries=new List<Entry>();
            var seen=new HashSet<string>();
            foreach(var b in Resources.FindObjectsOfTypeAll<Boss>())
            {
                if(!b.gameObject.scene.isLoaded || b.useDoubleHealthBar!=null)continue;
                var e=b.GetEnemy();
                if(e==null || e.dead || e==sparring || !seen.Add(b.bossName))continue;
                if((seen.Count-1)/10!=page)continue;
                string name=BossTitle(b.bossName,b.name);
                string note=name+"\n在附近空地生成一个陪练，替换上一个陪练。";
                entries.Add(new Entry(4,name,BossCaption(name),note,delegate{
                    Ask("召唤陪练",note,delegate{
                        if(!CanFight() || e==null || e.dead)return;
                        if(SpawnSparring(e))ToggleTools();
                    },delegate{Nearby(page);});
                }));
            }
            if(seen.Count==0){TideTravel.Say("本地图没有可用的首领，请选择独立挑战");return;}
            Navigation(entries,page,seen.Count,Nearby,BossPage);
        }
        static bool Landing(Player p,out Vector3 point)
        {
            var origin=p.transform.position;
            for(int k=0;k<12;k++)
            {
                var delta=Quaternion.Euler(0,k*137.5f,0)*p.transform.forward*8;
                RaycastHit hit;
                if(!Physics.Raycast(origin+delta+Vector3.up*4,Vector3.down,out hit,8,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                    || hit.normal.y<.8f || hit.rigidbody!=null || Mathf.Abs(hit.point.y-origin.y)>2.5f)continue;
                point=hit.point+Vector3.up*.25f;
                if(!Physics.CheckCapsule(point+Vector3.up*1.6f,point+Vector3.up*3,1.45f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                    && !Physics.Linecast(origin+Vector3.up,point+Vector3.up,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))return true;
            }
            point=Vector3.zero;return false;
        }
        static bool SpawnSparring(Enemy source)
        {
            var p=Player.singlePlayer;
            Vector3 pos;
            if(!Landing(p,out pos)){TideTravel.Say("附近没有足够的空地");return false;}
            RemoveSparring();
            var staging=new GameObject("CT staging");
            staging.SetActive(false);
            try
            {
                var dir=p.transform.position-pos;dir.y=0;
                var e=Obj.Instantiate(source,pos,Quaternion.LookRotation(dir),staging.transform);
                // Strip encounter and save bindings before the copy can receive Awake or OnEnable.
                foreach(var b in e.GetComponentsInChildren<Boss>(true))Obj.DestroyImmediate(b);
                foreach(var save in e.GetComponentsInChildren<SaveStateObject>(true))Obj.DestroyImmediate(save);
                e.bossScript=null;e.preventAggro=false;e.preventVisualAggro=false;
                e.dropOnDeath=e.hideOnDeath=new GameObject[0];
                e.acquireOnDeath=e.acquireOnDeathNGPlus=new Item[0];
                e.dropData=new DropData[0];e.skipSpawnHealthBar=false;
                e.name="CT_Practice_"+source.name;
                sparring=e;e.gameObject.SetActive(true);e.transform.SetParent(null,true);
                aggroAt=Time.unscaledTime+.6f;
                return true;
            }
            catch {RemoveSparring();throw;}
            finally{Obj.Destroy(staging);}
        }
        static void RemoveSparring()
        {
            if(sparring!=null){sparring.gameObject.SetActive(false);Obj.Destroy(sparring.gameObject);}
            sparring=null;aggroAt=0;
        }
        static bool PracticeDeath(Enemy __instance)
        {
            if(!ReferenceEquals(__instance,sparring))return true;
            RemoveSparring();TideTravel.Say("陪练结束");return false;
        }
        static void PracticeTick(Player p)
        {
            // The native loading fade starts before the scenario flag is set.
            if(practice)
            {
                if(BossWarpManager.inBossScenario)entered=true;
                else if(entered || Time.unscaledTime-launchTime>30)
                {
                    practice=false;
                    terrainUntil=Time.unscaledTime+15;
                }
            }
            if(sparring==null)return;
            if(Online || p==null || p.dead || area!=NetSession.SceneName || sparring.dead || BossWarpManager.inBossScenario){
                RemoveSparring();return;
            }
            if(aggroAt>0 && Time.timeScale>0 && Time.unscaledTime>=aggroAt)
            {
                aggroAt=0;sparring.SetHealth(sparring.startingHealth);sparring.Aggro();
            }
        }
    }
}