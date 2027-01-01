using System;
using System.Collections.Generic;
using UnityEngine;

namespace CrabTogether
{
    internal static class ModMenu
    {
        static bool _visible, reveal, placed;
        static string _joinId="",_nick="",_ip="",_code="",_port=DirectLink.DefaultPort.ToString(),_chatInput="";
        static int _tab=-1,page,unread;
        static Vector2 _chatScroll,_rooms,body;
        static Rect _rect=new Rect(0,0,540,574);
        static readonly List<string> _chatLog=new List<string>();
        static Font font;
        static GUIStyle title,text,muted,tag,button,primary,field,panel,card,danger,center;
        static Texture2D surface;
        static readonly Color ink=Hex(0xeaf7f8),mint=Hex(0x57e2cb),dim=Hex(0xa0bdc9),coral=Hex(0xff967f);
        static CursorLockMode cursorMode;
        static bool wasVisible;
        public static bool Visible {get{return _visible;}}
        static Color Hex(int v){return new Color((v>>16)/255f,((v>>8)&255)/255f,(v&255)/255f);}
        public static void AddChat(string line)
        {
            _chatLog.Add(line);
            if(_chatLog.Count>60)_chatLog.RemoveAt(0);
            if(!_visible||page!=2)unread++;
            _chatScroll.y=99999;
        }
        static Texture2D Tile(Color color,int radius)
        {
            var t=new Texture2D(24,24,TextureFormat.RGBA32,false);
            t.hideFlags=HideFlags.HideAndDontSave;t.wrapMode=TextureWrapMode.Clamp;
            for(int y=0;y<24;y++)for(int x=0;x<24;x++){
                float dx=Math.Max(0,Math.Abs(x-11.5f)-(12-radius));
                float dy=Math.Max(0,Math.Abs(y-11.5f)-(12-radius));
                var p=color;p.a*=Mathf.Clamp01(radius+0.5f-Mathf.Sqrt(dx*dx+dy*dy));
                t.SetPixel(x,y,p);
            }
            t.Apply(false,true);return t;
        }
        static GUIStyle Label(int size,Color color,bool bold=false)
        {
            var s=new GUIStyle{font=font,fontSize=size,richText=false,wordWrap=true,
                fontStyle=bold?FontStyle.Bold:FontStyle.Normal,alignment=TextAnchor.MiddleLeft,
                margin=new RectOffset(3,3,3,3),padding=new RectOffset(0,0,2,2)};
            s.normal.textColor=color;return s;
        }
        static GUIStyle Box(Color bg,Color fg,bool bold=false)
        {
            GUIStyle s=Label(15,fg,bold);
            s.normal.background=Tile(bg,7);s.border=new RectOffset(9,9,9,9);
            s.padding=new RectOffset(12,12,8,8);s.alignment=TextAnchor.MiddleCenter;
            s.hover.background=Tile(Color.Lerp(bg,ink,0.12f),7);s.hover.textColor=fg;
            s.active.background=Tile(Color.Lerp(bg,Color.black,0.18f),7);s.active.textColor=fg;
            s.focused=s.normal;s.stretchWidth=true;return s;
        }
        static void Init()
        {
            if(surface!=null && font!=null)return;
            font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei","SimHei","Arial"},16);
            title=Label(21,ink,true);title.wordWrap=false;title.clipping=TextClipping.Clip;text=Label(15,ink);muted=Label(13,dim);tag=Label(14,mint,true);tag.wordWrap=false;tag.clipping=TextClipping.Clip;
            center=Label(16,ink,true);center.alignment=TextAnchor.MiddleCenter;
            button=Box(Hex(0x25465a),ink);primary=Box(mint,Hex(0x102734),true);
            danger=Box(Hex(0x482e39),coral,true);field=Box(Hex(0x0a1c29),ink);
            field.alignment=TextAnchor.MiddleLeft;field.wordWrap=false;field.clipping=TextClipping.Clip;
            field.focused.background=Tile(Hex(0x173f4d),7);field.focused.textColor=ink;
            panel=Box(new Color(.038f,.093f,.14f,.98f),ink);
            panel.padding=new RectOffset(18,18,14,14);
            panel.hover=panel.active=panel.normal;surface=panel.normal.background;
            card=Box(Hex(0x162f40),ink);card.hover=card.active=card.normal;
        }
        static void Toggle()
        {
            _visible=!_visible;GUI.FocusControl(null);reveal=false;
            if(_visible){cursorMode=Cursor.lockState;wasVisible=Cursor.visible;}
            else {Cursor.lockState=cursorMode;Cursor.visible=wasVisible;}
        }
        public static void Draw()
        {
            var e=Event.current;
            if(e.type==EventType.KeyDown && e.keyCode==KeyCode.F8){Toggle();e.Use();}
            if(!_visible && !TeamLife.Waiting && !TeamLife.Respawning)return;
            Init();
            Matrix4x4 old=GUI.matrix;
            float scale=Mathf.Clamp(Mathf.Min(Screen.width/558f,Screen.height/596f),0.1f,1.25f);
            if(Screen.width<=1920 && Screen.height<=1080)scale=Mathf.Min(1f,scale);
            float width=Screen.width/scale,height=Screen.height/scale;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            try
            {
                if(!_visible){Hud(width,height);return;}
                if(Cursor.lockState!=CursorLockMode.None)Cursor.lockState=CursorLockMode.None;
                if(!Cursor.visible)Cursor.visible=true;
                if(!placed){placed=true;_rect.x=(width-_rect.width)/2;_rect.y=(height-_rect.height)/2;}
                _rect.x=Mathf.Clamp(_rect.x,0,Mathf.Max(0,width-540));_rect.y=Mathf.Clamp(_rect.y,0,Mathf.Max(0,height-574));
                _rect=GUI.Window(0x43544d31,_rect,WindowFunc,"",panel);
            }
            finally{GUI.matrix=old;}
        }
        static void Bar(Rect r,float health)
        {
            Color old=GUI.color;GUI.color=Hex(0x355063);GUI.DrawTexture(r,Texture2D.whiteTexture);
            r.width*=Mathf.Clamp01(health);GUI.color=health<0.3f?coral:mint;
            GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=old;
        }
        static void Hud(float width,float height)
        {
            var p=TeamLife.Target;
            var x=(width-420)/2f;var y=height-136f;
            GUI.Box(new Rect(x,y,420,105),"",panel);
            if(p==null){
                GUI.Label(new Rect(x+10,y+16,400,32),TeamLife.Respawning?"正在返回重生点":"全队阵亡    /    "+TeamLife.Seconds+" 秒后重生",center);
                GUI.Label(new Rect(x+45,y+53,345,30),"F8   小队",muted);
                return;
            }
            GUI.Label(new Rect(x+20,y+10,170,25),"观战中   ·   "+TeamLife.Count+" 人存活",tag);
            GUI.Label(new Rect(x+188,y+10,220,25),TeamLife.Count>1?"←  →   切换队友      F8   小队":"F8   小队",muted);
            GUI.Label(new Rect(x+20,y+36,310,36),Short(p.Name,16),title);
            GUI.Label(new Rect(x+348,y+39,64,30),Pct(p),text);
            Bar(new Rect(x+20,y+80,380,6),p.HealthRatio);
        }
        static string Short(string name,int n){return name.Length<=n?name:name.Substring(0,n-1)+"…";}
        static string Pct(RemotePeer p){return Mathf.RoundToInt(p.HealthRatio*100)+"%";}
        static bool Btn(string name,GUIStyle style=null,float w=0)
        {
            return w>0?GUILayout.Button(name,style??button,GUILayout.Width(w),GUILayout.Height(36)):
                GUILayout.Button(name,style??button,GUILayout.Height(36));
        }
        static string Input(string value,int len,float w=0)
        {
            return w>0?GUILayout.TextField(value,len,field,GUILayout.Width(w),GUILayout.Height(36)):
                GUILayout.TextField(value,len,field,GUILayout.Height(36));
        }
        static void Row(){GUILayout.BeginHorizontal();}
        static void End(){GUILayout.EndHorizontal();}
        static void Line(string label,GUIStyle style=null){GUILayout.Label(label,style??text);}
        static void Key(string label,float w){GUILayout.Label(label,muted,GUILayout.Width(w),GUILayout.Height(36));}
        static void Section(){GUILayout.BeginVertical(card);}
        static void Next(){GUILayout.EndVertical();GUILayout.Space(6);}
        static void Switch(int index){page=index;body=Vector2.zero;GUI.FocusControl(null);reveal=false;}
        static void WindowFunc(int id)
        {
            GUILayout.BeginArea(new Rect(17,12,506,550));
            bool online=NetSession.Role!=NetRole.None;
            if(!online){page=0;reveal=false;}
            Row();GUILayout.Label("CrabTogether",title,GUILayout.Width(165),GUILayout.Height(36));GUILayout.Label("v"+Plugin.PluginVersion,muted,GUILayout.Width(62),GUILayout.Height(36));
            GUILayout.FlexibleSpace();GUILayout.Label(online?(NetSession.Peers.Count+1)+" / 16  在线":"离线",tag,GUILayout.Width(108),GUILayout.Height(36));
            if(Btn("关闭  F8",button,96))Toggle();End();
            GUILayout.Space(6);
            if(online)
            {
                Row();
                if(Btn("房间",page==0?primary:button))Switch(0);
                if(Btn("小队",page==1?primary:button))Switch(1);
                if(Btn("聊天"+(unread>0?"  "+Math.Min(99,unread):""),page==2?primary:button))Switch(2);
                End();
            }
            else
            {
                if(_tab<0)_tab=NetSession.IsSteamReady()?0:1;
                Row();
                if(Btn("Steam 好友",_tab==0?primary:button) && _tab!=0){_tab=0;LanRooms.Close();GUI.FocusControl(null);}
                if(Btn("局域网 / IP 直连",_tab==1?primary:button) && _tab!=1){_tab=1;GUI.FocusControl(null);}
                End();
            }
            GUILayout.Space(5);
            if(page==2)Chat();
            else
            {
                body=GUILayout.BeginScrollView(body,false,false,GUILayout.Height(412));
                if(page==1)Roster();
                else
                {
                    if(online||NetSession.LobbyPending)_tab=NetSession.Direct!=null?1:0;
                    Section();Line(NetSession.Status,tag);Next();
                    if(_tab==1)DirectControls();else SteamControls();
                    if(NetSession.Role!=NetRole.None)Battle();
                }
                GUILayout.EndScrollView();
            }
            GUILayout.FlexibleSpace();
            if(!online)Line("联机前请备份存档，直连仅限可信网络。",muted);
            GUILayout.EndArea();
            GUI.DragWindow(new Rect(0,0,380,48));
        }
        static void Connect(bool create,bool announce)
        {
            int port;
            if(!int.TryParse(_port.Trim(),out port)||port<1024||port>65535){NetSession.Status="端口范围为 1024–65535";return;}
            NetSession.StartDirect(create?null:_ip,port,_code,_nick,announce);
        }
        static void DirectControls()
        {
            var link=NetSession.Direct;
            if(link!=null)
            {
                Section();
                Row();GUILayout.Label((link.Host?"房主   ":"客机   ")+Short(link.Name,18),tag,GUILayout.Width(310));GUILayout.FlexibleSpace();GUILayout.Label("TCP "+link.Port,muted,GUILayout.Width(88));End();
                Row();Line((link.Host?"本机   ":"房主   ")+link.Address);
                if(Btn("复制地址",button,106))GUIUtility.systemCopyBuffer=link.Address;End();
                if(link.Host)
                {
                    Row();Line(reveal?link.Code:"房间码  •••• •••• •••• ••••");
                    if(Btn(reveal?"隐藏":"显示",button,78))reveal=!reveal;
                    if(Btn("复制房间码",button,118))GUIUtility.systemCopyBuffer=link.Code;End();
                    Line(link.Advertise?"局域网可搜索此房间，房间码请私发。":"仅 IP 直连，房间码请私发。",muted);
                }
                Next();
                if(Btn(link.Host?"关闭房间":"离开房间",danger))NetSession.Leave();
                return;
            }
            Section();Row();Key("昵称",44);_nick=Input(_nick,20);Key("端口",42);_port=Input(_port,5,88);End();
            Row();if(Btn("局域网建房"))Connect(true,true);if(Btn("仅 IP 建房"))Connect(true,false);End();Next();
            Section();Row();Line("加入队友",tag);GUILayout.FlexibleSpace();
            if(Btn(LanRooms.Searching?"搜索中…":"搜索局域网",button,142))LanRooms.Find(Time.unscaledTime);
            End();
            if(LanRooms.Info!="")Line(LanRooms.Info,muted);
            if(LanRooms.Found.Count>0)
            {
                _rooms=GUILayout.BeginScrollView(_rooms,GUILayout.Height(74));
                foreach(var room in LanRooms.Found)
                    if(Btn("填入   "+room.ToString())){_ip=room.Address.ToString();_port=room.Port.ToString();}
                GUILayout.EndScrollView();
            }
            Row();Key("房主 IP",72);_ip=Input(_ip,15);End();
            Row();Key("房间码",72);_code=Input(_code,24);End();
            if(Btn("加入房间",primary))Connect(false,false);
            Next();
        }
        static void SteamControls()
        {
            bool ready=NetSession.IsSteamReady();
            bool online=NetSession.Role!=NetRole.None;
            Section();Line(ready?"Steam   /   "+NetSession.MyName:"Steam 未就绪，请从 Steam 库启动游戏或切换到直连。",muted);
            if(online)
            {
                Row();Line((NetSession.Role==NetRole.Host?"房主":"客机")+"    "+NetSession.LobbyId.m_SteamID,tag);
                if(Btn("复制大厅 ID",button,126))GUIUtility.systemCopyBuffer=NetSession.LobbyId.m_SteamID.ToString();
                End();
                Row();if(Btn("邀请好友"))NetSession.InviteFriends();if(Btn("离开房间",danger))NetSession.Leave();End();
            }
            else
            {
                if(Btn("创建 Steam 房间",primary))NetSession.CreateLobby();
                GUILayout.Space(8);Row();Key("大厅 ID",65);_joinId=Input(_joinId,22).Trim();
                if(Btn("加入",button,85))
                {
                    ulong lid;
                    if(ulong.TryParse(_joinId,out lid))NetSession.JoinLobby(lid);
                    else NetSession.Status="请填写数字大厅 ID";
                }
                End();
            }
            Next();
        }
        static void Battle()
        {
            GUILayout.Space(5);Section();Line("共斗设置    /    会影响存档",tag);
            bool battle=WorldSync.Enabled,quests=WorldSync.Quests;
            Row();
            if(Btn("共斗与掉落   "+(battle?"开":"关"),battle?primary:button))battle=!battle;
            if(Btn("合并新任务   "+(quests?"开":"关"),quests?primary:button) && battle)quests=!quests;
            End();
            if(!battle)quests=false;
            if(battle!=WorldSync.Enabled || quests!=WorldSync.Quests)WorldSync.Configure(battle,quests);
            Line(battle?WorldSync.Status:"开启共斗后可合并新任务。",muted);Next();
        }
        static void Roster()
        {
            int living=0,dead=0;
            var me=Player.singlePlayer;
            if(me!=null){if(me.dead)dead++;else living++;}
            foreach(var other in NetSession.Peers.Values)if(TeamLife.Fresh(other)){if(other.Life==1)living++;else dead++;}
            Line("当前场景     "+living+" 人存活     "+dead+" 人阵亡",tag);
            if(me!=null)
            {
                Section();Row();GUILayout.Label("我    /    "+(NetSession.Role==NetRole.Host?"房主":"客机"),text,GUILayout.Width(210));GUILayout.FlexibleSpace();
                Line(me.dead?(TeamLife.Waiting?"观战中":"重生中"):"存活  "+Mathf.RoundToInt(100f*me.health/Mathf.Max(1,me.startingHealth))+"%",tag);End();
                if(!me.dead && me.startingHealth>0)Bar(GUILayoutUtility.GetRect(1,4,GUILayout.ExpandWidth(true)),me.health/me.startingHealth);
                Next();
            }
            foreach(var p in NetSession.Peers.Values)
            {
                Section();Row();GUILayout.Label(Short(p.Name,15)+(p==TeamLife.Target?"   当前视角":""),p==TeamLife.Target?tag:text,GUILayout.Width(295));
                GUILayout.FlexibleSpace();
                bool fresh=TeamLife.Fresh(p);
                GUILayout.Label(p.Scene!=NetSession.SceneName?"其他场景":!fresh?"等待数据":p.Life==1?"存活  "+Pct(p):p.Life==2?"观战中":"重生中",muted,GUILayout.Width(88));End();
                if(fresh&&p.Life==1)Bar(GUILayoutUtility.GetRect(1,4,GUILayout.ExpandWidth(true)),p.HealthRatio);
                string distance=(me!=null&&fresh)?Mathf.RoundToInt(Vector3.Distance(me.transform.position,p.Pos))+" m":"";
                Line(Short(p.Scene??"",32)+"    "+distance+(p.PingMs>=0?"    "+Mathf.RoundToInt(p.PingMs)+" ms":""),muted);
                Next();
            }
        }
        static void Chat()
        {
            unread=0;
            _chatScroll=GUILayout.BeginScrollView(_chatScroll,GUILayout.Height(354));
            if(_chatLog.Count==0)Line("暂无消息",muted);
            foreach(var l in _chatLog)Line(l);
            GUILayout.EndScrollView();
            Row();GUI.SetNextControlName("ct-chat");_chatInput=Input(_chatInput,256);
            bool enter=Event.current.type==EventType.KeyDown && Event.current.keyCode==KeyCode.Return && GUI.GetNameOfFocusedControl()=="ct-chat" && string.IsNullOrEmpty(UnityEngine.Input.compositionString);
            if(enter)Event.current.Use();
            if((Btn("发送",primary,90)||enter)&&!string.IsNullOrWhiteSpace(_chatInput))
            {NetSession.SendChat(_chatInput);AddChat("我   "+_chatInput);_chatInput="";}
            End();
        }
    }
}