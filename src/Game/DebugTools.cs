using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace CrabTogether
{
    internal static partial class TideItems
    {
        static bool toolsOpen, shield, coordinates, network;
        static float openingUntil, nextSample, frameTime=1f/60f;
        static Player owner;
        static string area;
        internal static string Overlay="";

        static bool Ready(Player p)
        {
            return p!=null && !p.dead && !p.inCutscene && !p.inMoonShell && !p.grabbed &&
                !BossWarpManager.inBossScenario && !TeamLife.Waiting && !TeamLife.Respawning;
        }
        static void ToolsTick()
        {
            var p=Player.singlePlayer;
            PracticeTick(p);
            if(owner!=p || area!=NetSession.SceneName || p==null || p.dead)
            {
                shield=false;owner=p;area=NetSession.SceneName;
            }
            if(Input.GetKeyDown(KeyCode.F8))ToggleTools();
            if(openingUntil>0)
            {
                if(current!=null && current.isActiveAndEnabled)openingUntil=0;
                else if(Time.unscaledTime>=openingUntil)
                {
                    openingUntil=0;toolsOpen=false;choices=null;refresh=false;current=null;
                }
            }
            if(!Ready(p)){Overlay="";return;}
            if(!shield && !coordinates && !network){Overlay="";return;}
            if(shield && Time.timeScale>0)p.MakeInvincible(.25f);
            if(toolsOpen || Time.timeScale<=0){Overlay="";return;}
            frameTime=Mathf.Lerp(frameTime,Time.unscaledDeltaTime,.1f);
            if(Time.unscaledTime<nextSample)return;
            nextSample=Time.unscaledTime+.25f;
            string line=shield?"保护中    ":"";
            if(coordinates)line+=Mathf.RoundToInt(1f/Mathf.Max(.001f,frameTime))+" FPS    "+p.transform.position.ToString("F1");
            if(network)line+=(line.Length>0?"\n":"")+Report();
            Overlay=line;
        }
        static string Report()
        {
            string role=!Online?"离线":(Host?"房主":"客机")+"  "+(NetSession.Peers.Count+1)+" 人";
            return role+"    "+WorldSync.BossReport();
        }
        static void ToggleTools()
        {
            var ui=GUIManager.instance;
            if(ui==null || ui.pauseMenu==null)return;
            var pm=ui.pauseMenu;
            if(toolsOpen && pm.windowActive && current!=null && current.isActiveAndEnabled)
            {
                toolsOpen=false;openingUntil=0;pending=null;choices=null;refresh=false;search=false;
                ui.ForceClosePauseMenu();return;
            }
            if((!Ready(Player.singlePlayer) && !(practice && BossWarpManager.inBossScenario && Player.singlePlayer!=null && !Player.singlePlayer.dead && !Player.singlePlayer.inCutscene)) || ui.IsLoading(false) ||
                (!pm.windowActive && (ui.windowOpen || Time.timeScale<=0)))return;
            for(int i=0;i<pm.tabs.Count;i++)
            {
                var tab=pm.tabs[i];
                if(tab==null)continue;
                var list=tab.GetComponentInChildren<InventoryList>(true);
                if(list==null || !(list.buttonPrefab is ItemButtonFlag))continue;
                current=list;pending=null;search=false;toolsOpen=true;
                ShowTools();
                openingUntil=Time.unscaledTime+1.5f;
                if(!pm.windowActive)
                {
                    int old=pm.startingTabIndex;
                    try {pm.startingTabIndex=i;pm.Open();}
                    finally {pm.startingTabIndex=old;}
                }
                else if(!list.isActiveAndEnabled)
                {
                    pm.SetTab(i);
                    AccessTools.Field(typeof(MenuWindowTabbed),"currentTabIndex").SetValue(pm,i);
                }
                return;
            }
        }
        static void Apply(Action<Player> action,string result)
        {
            var p=Player.singlePlayer;
            if(!Ready(p))return;
            action(p);TideTravel.Say(result);
        }
        static string State(bool value){return value?"已开启，点击关闭。":"已关闭，点击开启。";}
        static void ShowTools()
        {
            if(practice && BossWarpManager.inBossScenario)
            {
                ToolsList(new List<Entry>{
                    new Entry(9,"继续战斗","继续","返回当前战斗。",ToggleTools),
                    new Entry(2,"结束挑战","退出","离开挑战并返回原地图。",LeavePractice)
                },null);
                return;
            }
            choices=new List<Entry>{
                new Entry(0,"添加微塑料","货币","选择增加的货币数量。",delegate{WalletPage(false);}),
                new Entry(5,"添加鲜味水晶","水晶","选择增加的水晶数量。",delegate{WalletPage(true);}),
                new Entry(11,"添加物品","物品","按类别浏览库存，可查看图标和拥有数量。",Categories),
                new Entry(1,"添加护符","护符","选择搭便车者。强化版单独列出。",delegate{Browse(1,0);}),
                new Entry(4,"首领挑战","Boss","选择单人首领战。",BossPage),
                new Entry(12,"恢复生命","回血","将当前角色的生命值补满。",delegate{
                    Apply(p=>p.SetHealth(p.startingHealth),"生命已恢复");
                }),
                new Entry(1,"修补外壳","修壳","修复身上装备的壳。",delegate{
                    var p=Player.singlePlayer;
                    if(!Ready(p) || !p.HasEquippedShell || p.equippedShell==null){TideTravel.Say("当前没有装备外壳");return;}
                    p.equippedShell.ResetHealth();TideTravel.Say("外壳已修复");
                }),
                new Entry(5,"补充鲜味","鲜味","补满鲜味能量。",delegate{Apply(p=>p.FillUmami(),"鲜味已补满");}),
                new Entry(6,"补充海带","补给","补满当前可携带的回复用品。",delegate{Apply(p=>p.ResetDrink(),"补给已恢复");}),
                new Entry(3,"清除异常","净化","清除当前角色的异常状态。",delegate{Apply(p=>p.ResetAfflictions(),"异常状态已清除");}),
                new Entry(13,"临时保护",shield?"撤防":"保护",State(shield)+"\n仅当前角色生效，死亡或切换地图后解除。",delegate{
                    shield=!shield;ShowTools();TideTravel.Say(shield?"临时保护开启":"临时保护关闭");
                }),
                new Entry(7,"帧率与坐标",coordinates?"隐藏":"坐标",State(coordinates)+"\n关闭库存后显示帧率和世界坐标。",delegate{coordinates=!coordinates;ShowTools();}),
                new Entry(8,"联机与首领状态",network?"收起":"同步",State(network)+"\n"+Report(),delegate{network=!network;ShowTools();}),
                new Entry(0,"复制诊断信息","复制","复制地图、坐标和同步情况，不包含口令与地址。",delegate{
                    var p=Player.singlePlayer;
                    if(p==null)return;
                    GUIUtility.systemCopyBuffer=Plugin.PluginVersion+" "+NetSession.SceneName+" "+p.transform.position.ToString("F1")+" "+Report();
                    TideTravel.Say("已复制诊断信息");
                }),
                new Entry(9,"返回游戏","关闭","关闭当前页面。",ToggleTools)
            };
            refresh=true;
        }
    }
}
