using System;
using System.Collections.Generic;
using UnityEngine;
using N=CrabTogether.NetSession;

namespace CrabTogether
{
    internal static partial class TideItems
    {
        static bool Host {get{return N.Role==NetRole.Host;}}
        static bool Online {get{return N.Role!=NetRole.None;}}
        static string Clean(string text,int n)
        {
            string s=(text??"").Replace("<","＜").Replace(">","＞").Replace("\r"," ").Replace("\n"," ").Trim();
            if(s.Length<=n)return s;
            return s.Substring(0,char.IsHighSurrogate(s[n-1])?n-1:n)+"…";
        }
        static bool Offline()
        {
            if(N.LobbyPending){Finish("请等待 Steam 大厅响应");return false;}
            if(Online){Finish("请先离开当前房间");return false;}
            return true;
        }
        static string Nick()
        {
            return N.IsSteamReady()?N.MyName:"小蟹"+UnityEngine.Random.Range(1000,10000);
        }
        static void Create()
        {
            if(!Offline())return;
            Page(new List<Entry>{
                new Entry(0,"Steam 好友","Steam","用 Steam 创建好友房间。建好后使用传潮扇贝邀请好友。",delegate{
                    if(!Offline())return;N.CreateLobby();Finish(N.Status);
                }),
                new Entry(5,"局域网建房","局域网","允许同一局域网搜索。使用传潮扇贝复制邀请口令。",delegate{Direct(true);}),
                new Entry(6,"IP 直连建房","直连","仅通过 IPv4 地址和房间码加入。默认端口 28766。",delegate{Direct(false);})
            });
        }
        static void Direct(bool advertise)
        {
            if(!Offline())return;
            N.StartDirect(null,DirectLink.DefaultPort,"",Nick(),advertise);Finish(N.Status);
        }
        static void Invite()
        {
            if(!Host){Finish("只有房主可以邀请好友");return;}
            if(N.Direct==null)
            {
                Back();GUIManager.instance.ForceClosePauseMenu();N.InviteFriends();return;
            }
            var link=N.Direct;
            var list=new List<Entry>();
            foreach(string ip in link.Address.Split(new[]{" / "},StringSplitOptions.RemoveEmptyEntries))
            {
                System.Net.IPAddress address;
                if(!System.Net.IPAddress.TryParse(ip,out address))continue;
                var endpoint=ip+":"+link.Port;
                list.Add(new Entry(1,"复制邀请","地址"+(list.Count+1),endpoint+"\n\n复制包含房间码的邀请口令。请只发给信任的朋友。",delegate{
                    if(!Host || N.Direct!=link){Finish("房间已变更");return;}
                    GUIUtility.systemCopyBuffer=endpoint+" "+link.Code;Finish("已复制邀请口令，请私发给好友");
                }));
            }
            list.Add(new Entry(6,"复制房间码","房间码","复制 16 位房间码。队友可通过局域网搜索后使用。",delegate{
                if(!Host || N.Direct!=link){Finish("房间已变更");return;}
                GUIUtility.systemCopyBuffer=link.Code;Finish("已复制房间码");
            }));
            Page(list);
        }
        static void Join()
        {
            if(Online){Finish(N.Status);return;}
            if(!Offline())return;
            var options=new List<Entry>{
                new Entry(6,"使用邀请口令","口令","读取剪贴板中的 Steam 大厅 ID 或「IP:端口 房间码」。Steam 好友也可直接接受邀请。",Paste),
                new Entry(5,"搜索局域网","搜索","搜索约 4 秒。选中房间前请先复制好友发来的 16 位房间码。",delegate{
                    if(!Offline())return;
                    LanRooms.Find(Time.unscaledTime);
                    search=true;TideTravel.Say("正在搜索局域网");
                })
            };
            Page(options);
        }
        static bool search;
        static void SearchTick()
        {
            if(!search || LanRooms.Searching)return;
            search=false;
            if(Online || N.LobbyPending)return;
            if(LanRooms.Found.Count==0){Finish("未发现局域网房间");return;}
            var options=new List<Entry>();
            foreach(var room in LanRooms.Found)
            {
                var endpoint=room;
                options.Add(new Entry(6,"局域网房间","房间"+(options.Count+1),room+"\n\n使用剪贴板中的房间码加入。",delegate{
                    Connect(endpoint.Address.ToString(),endpoint.Port,GUIUtility.systemCopyBuffer.Trim());
                }));
            }
            Page(options);
        }
        static void Paste()
        {
            if(!Offline())return;
            string text=GUIUtility.systemCopyBuffer.Trim();
            ulong id;
            if(ulong.TryParse(text,out id) && id>0){N.JoinLobby(id);Finish(N.Status);return;}
            var a=text.Split(new[]{' ',':','\n','\t','\r'},StringSplitOptions.RemoveEmptyEntries);
            int port=DirectLink.DefaultPort;
            if(a.Length==2 || (a.Length==3 && int.TryParse(a[1],out port)))
                Connect(a[0],port,a[a.Length-1]);
            else Finish("请先复制完整的邀请口令或 Steam 大厅 ID");
        }
        static void Connect(string ip,int port,string key)
        {
            if(!Offline())return;
            N.StartDirect(ip,port,key,Nick(),false);Finish(N.Status);
        }
        static void Dissolve()
        {
            if(!Host){Finish("只有房主可以解散房间");return;}
            var room=N.LobbyId;var link=N.Direct;
            Confirm("解散房间？","所有队友将断开连接。已保存的进度不受影响。",delegate{
                if(!Host || N.LobbyId!=room || N.Direct!=link){Finish("房间已变更");return;}
                N.Leave();Finish("房间已解散");
            });
        }
        static void Disconnect()
        {
            if(N.Role!=NetRole.Client){Finish(Host?"房主请使用散席拉环":"当前未加入房间");return;}
            N.Leave();Finish("已断开连接");
        }
        static void Roster(bool kick)
        {
            if(!Online){Finish("请先加入房间");return;}
            if(kick && !Host){Finish("只有房主可以移出玩家");return;}
            var options=new List<Entry>();
            foreach(var p in N.Peers.Values)
            {
                var player=p;
                var name=Clean(p.Name,10);
                string id=(p.Id.m_SteamID%10000).ToString("D4");
                var me=Player.singlePlayer;
                string where=TeamLife.Fresh(p) && me!=null?Mathf.RoundToInt(Vector3.Distance(me.transform.position,p.Pos))+" 米":"其他区域";
                string status=p.Life==1?"存活 "+Mathf.RoundToInt(p.HealthRatio*100)+"%":p.Life==2?"观战":"等待中";
                string hint="编号 "+id+"    "+status+"\n"+where+(p.PingMs>=0?"   "+Mathf.RoundToInt(p.PingMs)+" ms":"");
                options.Add(new Entry(kick?4:5,name,Clean(p.Name,4),hint+"\n\n"+(kick?"选择后确认移出该玩家。":"选择后传送到该队友身边。"),delegate{
                    RemotePeer live;
                    if(!N.Peers.TryGetValue(player.Id.m_SteamID,out live)||!ReferenceEquals(player,live)){Finish("该玩家已离开");return;}
                    if(kick)
                        Confirm("移出队友？",name+"  #"+id+"\n\n只断开这名玩家的连接。",delegate{
                            Finish(N.Kick(player)?"已移出 "+name:"该玩家已离开或你不是房主");
                        });
                    else
                    {
                        Back();GUIManager.instance.ForceClosePauseMenu();
                        travel=player;until=Time.unscaledTime+3;
                    }
                }));
            }
            if(options.Count==0){Finish("房间内还没有其他玩家");return;}
            Page(options);
        }
        static RemotePeer travel;
        static float until;
        static void TravelTick()
        {
            if(travel==null)return;
            RemotePeer live;
            if(Time.unscaledTime>until || !N.Peers.TryGetValue(travel.Id.m_SteamID,out live) || !ReferenceEquals(live,travel))
            {travel=null;TideTravel.Say("传送取消");return;}
            if(Time.timeScale<=0 || GUIManager.instance==null || GUIManager.instance.windowForcingPause)return;
            var p=travel;travel=null;TideTravel.Move(p,false);
        }
        static void Battle()
        {
            if(!Online){Finish("请先加入房间");return;}
            string state="\n\n"+(N.Peers.Count+1)+" / 16  在线\n"+(WorldSync.Enabled?WorldSync.Status:"未开启共斗");
            Page(new List<Entry>{
                new Entry(7,"共斗与掉落","共斗","所有参战者分别开启。击杀可能触发剧情和自动保存。"+state,delegate{Configure(true,false);}),
                new Entry(10,"共斗和任务","含任务","同时合并新任务进度。存档变化无法撤销。"+state,delegate{Configure(true,true);}),
                new Entry(3,"关闭共斗","关闭","停止共斗、掉落与任务同步。"+state,delegate{Configure(false,false);})
            });
        }
        static void Configure(bool battle,bool tasks)
        {
            if(!Online){Finish("房间已关闭");return;}
            WorldSync.Configure(battle,tasks);
            Finish(WorldSync.Enabled?(WorldSync.Quests?"已开启共斗与任务":"已开启共斗与掉落"):"共斗已关闭");
        }
        static void Chat()
        {
            if(!Online){Finish("请先加入房间");return;}
            var options=new List<Entry>();
            foreach(string s in new[]{"集合","准备好了","等一下","谢谢"})
            {
                string msg=s;
                options.Add(new Entry(8,msg,msg,"发送给房间内的队友。",delegate{Send(msg);}));
            }
            options.Add(new Entry(6,"发送文字","发文字","读取已复制的文字，确认预览后发送。",delegate{
                string msg=Clean(GUIUtility.systemCopyBuffer,64);
                if(msg.Length==0){Finish("剪贴板为空");return;}
                Confirm("发送给全队？",msg,delegate{Send(msg);});
            }));
            for(int i=ModMenu.Messages.Count-1;i>=0;i--)
                options.Add(new Entry(8,"队伍消息","消息"+(i+1),ModMenu.Messages[i],Back));
            Page(options);
        }
        static void Send(string msg)
        {
            if(!Online || N.Peers.Count==0){Finish("当前没有队友");return;}
            N.SendChat(msg);ModMenu.AddChat("我："+msg);Back();
        }
    }
}