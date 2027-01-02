using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using HarmonyLib;
using System.Reflection;

namespace CrabTogether
{
    internal sealed class TideSlot : MonoBehaviour
    {
        internal InventoryList list;
        internal TideItems.Entry item;
    }

    // Menu entries are temporary UI objects, never items in the game's sellable list.
    internal static partial class TideItems
    {
        const string Flag="CrabTogether.TidePair.1";
        internal sealed class Entry
        {
            internal int art;
            internal Sprite picture;
            internal string title,caption,detail;
            internal Action action;
            internal Entry(int icon,string name,string shortName,string desc,Action use)
            {art=icon;title=name;caption=shortName;detail=desc;action=use;}
        }
        static readonly Entry Box=new Entry(11,"潮汐百宝盒","联机","打开后可建房、加入或管理小队。\n\n月螺把九件宝贝收进旧饭盒。\n晃一晃，还能听见朋友们在敲壳。",OpenKit);
        static readonly Entry[] Items={
            new Entry(0,"安家罐头","建房","创建 Steam、局域网或 IP 房间。\n\n罐头里早就没了沙丁鱼，倒是还挤得下十六只小螃蟹。",Create),
            new Entry(1,"传潮扇贝","邀请","邀请好友。直连房主可复制邀请口令，私发给队友。\n\n贴到耳边，能听见远处有人在敲壳。",Invite),
            new Entry(2,"散席拉环","解散","房主解散房间，所有人断开。\n\n派对结束时，最后一只蟹要记得拉灯。",Dissolve),
            new Entry(3,"断线剪","断开","客机退出联机，其他人继续冒险。\n\n浅滩的钓线总缠得很紧。剪断一根就好。",Disconnect),
            new Entry(4,"逐客蟹钳","踢人","房主选择一名队友，将其移出房间。\n\n写着「请勿夹手」。螃蟹没有手。",delegate{Roster(true);}),
            new Entry(5,"归潮浮标","传送","传送到同地图队友身边。\n\n月螺在旧鱼漂上打了一个解不开的结，线的另一端总有个朋友在等你。",delegate{Roster(false);}),
            new Entry(6,"漂流瓶","加入","加入好友房间。先复制邀请口令或 Steam 大厅 ID，再使用。\n\n没有地址的信，海流也能送到。",Join),
            new Entry(7,"同钳徽章","共斗","设置共斗、掉落与任务同步。会影响存档，建议先备份。\n\n两把叉子压扁了瓶盖，成了一枚小小的勋章。",Battle),
            new Entry(8,"贝壳听筒","消息","查看房间消息，发送短句或已复制的文字。\n\n一听就知道，另一头也在冒泡。",Chat)
        };
        static readonly Sprite[] Art=new Sprite[14];
        static readonly System.Reflection.MethodInfo Spawn=AccessTools.Method(typeof(AutoPopulatedList),"SpawnCapsule");
        static readonly System.Reflection.MethodInfo Refresh=AccessTools.Method(typeof(AutoPopulatedList),"Refresh");
        static InventoryList current;
        static List<Entry> choices;
        static Action pending;
        static bool refresh;
        static int delay;
        static Font chinese;
        static Font Face()
        {
            if(chinese==null)chinese=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei","SimHei","Arial"},40);
            return chinese;
        }
        // Some characters (including 邀) are absent from the baked game font.
        // Fall back only for affected strings, without modifying the global font assets.
        static void Label(TMPro.TextMeshProUGUI label,string value,bool detail=false)
        {
            var rt=label.rectTransform;
            var child=rt.Find("CT_LocalText");
            if(child!=null)child.gameObject.SetActive(false);
            if(value==null)return;
            bool missing=false;
            foreach(char c in value)
                if(c>127 && !label.font.HasCharacter(c,true,false)){missing=true;break;}
            if(!missing || Face()==null){label.text=value;return;}
            label.text="";
            Text t;
            if(child==null)
            {
                t=new GameObject("CT_LocalText",typeof(RectTransform)).AddComponent<Text>();
                t.rectTransform.SetParent(rt,false);
                t.rectTransform.anchorMin=Vector2.zero;t.rectTransform.anchorMax=Vector2.one;
                t.rectTransform.offsetMin=t.rectTransform.offsetMax=Vector2.zero;
                t.raycastTarget=false;t.supportRichText=false;t.font=Face();
                t.resizeTextForBestFit=true;t.resizeTextMinSize=12;
                t.alignment=TextAnchor.UpperLeft;
            }
            else {t=child.GetComponent<Text>();child.gameObject.SetActive(true);}
            // Empty TMP text collapses its layout. Reserve space for the translated description.
            if(detail)
            {
                var box=t.rectTransform;
                box.anchorMin=new Vector2(0,1);box.anchorMax=Vector2.one;
                box.pivot=new Vector2(.5f,1);box.anchoredPosition=Vector2.zero;
                box.sizeDelta=new Vector2(0,rt.rect.width*.80f);
            }
            t.color=label.color;
            t.fontSize=detail?Math.Max(18,Mathf.RoundToInt(rt.rect.width/16f)):Math.Max(32,Mathf.RoundToInt(label.fontSize));
            t.resizeTextMaxSize=t.fontSize;
            if(detail && value.Length<=70)
            {
                t.resizeTextForBestFit=false;
                t.verticalOverflow=VerticalWrapMode.Overflow;
            }
            else
            {
                t.resizeTextForBestFit=true;
                t.verticalOverflow=VerticalWrapMode.Truncate;
            }
            t.text=value;
        }
        internal static void Install()
        {
            var h=new Harmony("com.crabtogether.mod.tide");
            try
            {
                h.Patch(AccessTools.Method(typeof(MoonSnailShell),"Rest"),null,new HarmonyMethod(typeof(TideItems),"Rested"),null,null,null);
                h.Patch(AccessTools.Method(typeof(InventoryList),"SpawnCapsules"),new HarmonyMethod(typeof(TideItems),"Insert"),null,null,null,null);
                h.Patch(AccessTools.Method(typeof(ItemButtonFlag),"Select"),new HarmonyMethod(typeof(TideItems),"Preview"),null,null,null,null);
                // Some bosses process story events in overrides before calling Enemy.Die.
                var guard=new HarmonyMethod(typeof(TideItems),"PracticeDeath"){priority=Priority.First};
                foreach(var type in typeof(Enemy).Assembly.GetTypes())
                {
                    if(!typeof(Enemy).IsAssignableFrom(type))continue;
                    var die=type.GetMethod("Die",BindingFlags.Instance|BindingFlags.DeclaredOnly|
                        BindingFlags.Public|BindingFlags.NonPublic,null,new[]{typeof(HitEvent)},null);
                    if(die!=null && !die.IsAbstract)h.Patch(die,guard,null,null,null,null);
                }
                NetSession.OnRoomEnded+=ModMenu.Clear;
            }
            catch(Exception ex){h.UnpatchSelf();Plugin.Log.LogError("[Tide] "+ex);}
        }
        static bool Unlocked()
        {
            return CrabFile.current!=null && !BossWarpManager.inBossScenario && CrabFile.current.GetBool(Flag);
        }
        static void Rested()
        {
            var p=Player.singlePlayer;
            if(p==null || !p.inMoonShell || CrabFile.current==null || BossWarpManager.inBossScenario || Unlocked())return;
            CrabFile.current.SetBool(Flag,true);
            TideTravel.Say("获得潮汐百宝盒  ·  在垃圾库存中使用");
        }
        static bool Insert(InventoryList __instance)
        {
            if(!(__instance.buttonPrefab is ItemButtonFlag))return true;
            if(!(__instance==current && toolsOpen) && !Unlocked())return true;
            try
            {
                if(__instance==current && choices!=null)
                {
                    foreach(var item in choices)Add(__instance,item);
                    if(__instance.nothingHereObject!=null)__instance.nothingHereObject.SetActive(false);
                    return false;
                }
                Add(__instance,Box);
            }
            catch(Exception ex){Plugin.Log.LogWarning("[Tide] inventory "+ex);}
            return true;
        }
        static void Add(InventoryList list,Entry item)
        {
            int i=item.art;
            if(Art[i]==null)Art[i]=TideArt.Icon(i);
            var flag=(ItemButtonFlag)Spawn.Invoke(list,null);
            var slot=flag.gameObject.AddComponent<TideSlot>();
            slot.list=list;slot.item=item;
            flag.name="CT_Tide_"+item.caption;
            if(flag.icon!=null){flag.icon.enabled=true;flag.icon.sprite=item.picture!=null?item.picture:Art[i];flag.icon.preserveAspect=true;}
            if(flag.amountText!=null)flag.amountText.text="";
            var go=new GameObject("Caption",typeof(RectTransform));
            var text=go.AddComponent<Text>();var rect=text.rectTransform;
            rect.SetParent(flag.transform,false);
            rect.anchorMin=new Vector2(.03f,.01f);rect.anchorMax=new Vector2(.97f,.29f);
            rect.offsetMin=rect.offsetMax=Vector2.zero;
            text.font=Face();text.raycastTarget=false;text.supportRichText=false;
            text.color=new Color(.04f,.16f,.2f);text.fontStyle=FontStyle.Bold;
            text.alignment=TextAnchor.MiddleCenter;text.resizeTextForBestFit=true;
            text.resizeTextMinSize=9;text.resizeTextMaxSize=24;text.fontSize=24;
            text.horizontalOverflow=HorizontalWrapMode.Wrap;text.text=item.caption;
            if(flag.icon!=null && flag.icon.transform!=flag.transform)
            {
                flag.icon.rectTransform.localScale*=.84f;
                flag.icon.rectTransform.anchoredPosition+=new Vector2(0,9);
            }
            var btn=flag.GetComponent<Button>();
            if(btn!=null){btn.interactable=true;btn.onClick.AddListener(delegate{
                if(pending!=null || (!toolsOpen && !Unlocked()) || slot==null || !slot.isActiveAndEnabled)return;
                current=list;pending=item.action;delay=Time.frameCount;
            });}
        }
        static bool Preview(ItemButtonFlag __instance)
        {
            var slot=__instance.GetComponent<TideSlot>();
            if(slot==null)
            {
                var list=__instance.GetComponentInParent<InventoryList>();
                if(list!=null && list.thumbnail!=null)
                {
                    Label(list.thumbnail.displayName,null);Label(list.thumbnail.description,null);
                }
                return true;
            }
            var thumb=slot.list.thumbnail;
            if(thumb==null)return false;
            var item=slot.item;
            thumb.icon.enabled=true;thumb.icon.sprite=item.picture!=null?item.picture:Art[item.art];thumb.icon.material=null;
            Label(thumb.displayName,item.title);
            Label(thumb.description,item.detail,true);
            return false;
        }
        static void OpenKit()
        {
            search=false;
            choices=new List<Entry>(Items);
            choices.Add(new Entry(9,"收起百宝盒","收起","返回原版库存。",CloseKit));
            refresh=true;
        }
        static void CloseKit(){search=false;choices=null;refresh=true;}
        static void Page(List<Entry> items)
        {
            items.Add(new Entry(9,"返回百宝盒","返回","回到九项联机操作。",Back));
            choices=items;refresh=true;
        }
        static void Back(){OpenKit();}
        static void Finish(string s){Back();TideTravel.Say(s);}
        static void Confirm(string question,string desc,Action yes)
        {
            choices=new List<Entry>{
                new Entry(9,"取消","取消",question+"\n\n"+desc,Back),
                new Entry(10,question,"确认",desc,yes)
            };
            refresh=true;
        }
        internal static void Tick()
        {
            ModMenu.Tick();TravelTick();
            try { ToolsTick(); }
            catch(Exception ex){openingUntil=0;toolsOpen=false;pending=null;choices=null;refresh=false;Plugin.Log.LogWarning("[Tools] "+ex);}
            if(openingUntil>0)return;
            if(current==null || !current.isActiveAndEnabled)
            {
                pending=null;choices=null;current=null;refresh=false;search=false;toolsOpen=false;return;
            }
            if(Time.frameCount==delay)return;
            try
            {
                SearchTick();
                var action=pending;pending=null;
                if(action!=null)action();
                if(refresh && current!=null && current.isActiveAndEnabled)
                {
                    refresh=false;
                    AccessTools.Field(typeof(PagedButtonList),"currentPage").SetValue(current,0);
                    Refresh.Invoke(current,null);
                    var b=current.GetComponentInChildren<TideSlot>();
                    if(b!=null){b.GetComponent<Button>().Select();Preview(b.GetComponent<ItemButtonFlag>());}
                }
            }
            catch(Exception ex){pending=null;refresh=false;choices=null;Plugin.Log.LogWarning("[Tide] "+ex);TideTravel.Say("操作未完成，请重新打开库存");}
        }
    }
}