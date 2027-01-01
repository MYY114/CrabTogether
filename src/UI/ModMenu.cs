using System;
using System.Collections.Generic;
using UnityEngine;

namespace CrabTogether
{
    // No interactive overlay. Commands and player selection live in the game's inventory.
    internal static class ModMenu
    {
        internal static readonly List<string> Messages=new List<string>();
        static GUIStyle style;
        static string status=NetSession.Status;
        internal static void Clear(){Messages.Clear();}
        internal static void AddChat(string line)
        {
            line=line.Replace("<","＜").Replace(">","＞").Replace("\n"," ").Replace("\r"," ");
            if(line.Length>100)line=line.Substring(0,100)+"…";
            if(Messages.Count>=10)Messages.RemoveAt(0);
            Messages.Add(line);TideTravel.Say(line);
        }
        internal static void Tick()
        {
            if(status==NetSession.Status)return;
            status=NetSession.Status;
            if(status!="" && status!="已离开房间" && !status.StartsWith("好友已断开（已移出房间"))TideTravel.Say(status);
        }
        static void Say(string text,float y,Color color)
        {
            var r=new Rect(8,y,Screen.width-16,56);
            var old=GUI.color;
            GUI.color=new Color(.05f,.17f,.24f,.94f);
            foreach(int x in new[]{-2,2})foreach(int dy in new[]{-2,2})
                GUI.Label(new Rect(r.x+x,r.y+dy,r.width,r.height),text,style);
            GUI.color=color;GUI.Label(r,text,style);GUI.color=old;
        }
        internal static void Draw()
        {
            if(Event.current.type!=EventType.Repaint)return;
            bool watching=TeamLife.Waiting || TeamLife.Respawning;
            string stats=TideItems.Overlay;
            if(!watching && TideTravel.Notice=="" && stats=="")return;
            if(style==null)style=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,richText=false,wordWrap=true,fontStyle=FontStyle.Bold};
            style.normal.textColor=Color.white;
            style.fontSize=Mathf.Clamp(Screen.height/44,15,24);
            if(TideTravel.Notice!="")Say(TideTravel.Notice,6,new Color(1,.94f,.72f));
            if(stats!="")Say(stats,Screen.height-68,new Color(.68f,1,.94f));
            if(!watching)return;
            var p=TeamLife.Target;
            var line=p==null?(TeamLife.Respawning?"正在返回重生点":"全队阵亡  ·  "+TeamLife.Seconds+" 秒后重生"):
                "观战  "+p.Name+"   "+Mathf.RoundToInt(p.HealthRatio*100)+"%    "+TeamLife.Count+" 人存活"+(TeamLife.Count>1?"    ← → 切换":"");
            Say(line,Screen.height-88,new Color(.64f,1,.93f));
        }
    }
}