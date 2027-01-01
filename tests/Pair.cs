using System;
using System.Collections.Generic;
using Steamworks;
using UnityEngine;
using H=Host.NetSession;
using C=Client.NetSession;
class FakeLobby{
 static string version="";
 public static string GetLobbyData(CSteamID l,string key){return key=="ct_ver"?version:"";}
 public static int GetNumLobbyMembers(CSteamID l){return 2;} public static CSteamID GetLobbyMemberByIndex(CSteamID l,int i){return i==0?H.MyId:C.MyId;}
 public static bool SetLobbyData(CSteamID l,string s,string v){if(s=="ct_ver")version=v;return true;}
 public static bool SetLobbyJoinable(CSteamID l,bool b){return true;}
 public static void LeaveLobby(CSteamID l){}
 public static CSteamID GetLobbyOwner(CSteamID l){return H.MyId;}
 public static SteamAPICall_t CreateLobby(ELobbyType t,int n){throw new Exception();}
 public static SteamAPICall_t JoinLobby(CSteamID id){throw new Exception();}
}
class Wire{
 public static Queue<Action> queue=new Queue<Action>();public static bool broken;public static int n,passed,attempts; public static bool drop,failReply;
 public static bool Send(CSteamID a,CSteamID b,byte[] data,int channel){
  if(data[0]==1)attempts++; if(broken || (failReply && data[0]==2))return false; if(drop)return true;
  if((data[0]==3)!=(channel==1))throw new Exception("channel");
  if(channel==1)n++;
  queue.Enqueue(delegate{if(b==C.MyId)C.HandleMessage(a,data);else if(b==H.MyId)H.HandleMessage(a,data);else throw new Exception("id");});return true;
 }
 public static void Flush(){while(queue.Count>0)queue.Dequeue()();}
 static void Check(bool ok,string s){if(!ok)throw new Exception("FAIL "+s); passed++;Console.WriteLine("PASS "+s);}
 static void Join(){C.OnLobbyEnter(new LobbyEnter_t{m_ulSteamIDLobby=55555,m_EChatRoomEnterResponse=1},false);Flush();}
 static void Main(){
  Console.OutputEncoding=System.Text.Encoding.UTF8;
  H.OnSceneChanged("Shallows");C.OnSceneChanged("Reef");
  H.OnLobbyCreated(new LobbyCreated_t{m_ulSteamIDLobby=55555,m_eResult=EResult.k_EResultOK},false);
  Join();
  var h=H.Peers[20002];var c=C.Peers[10001];
  Check(h.Name=="Client蟹"&&c.Name=="Host蟹"&&C.Role==Client.NetRole.Client&&H.Role==Host.NetRole.Host,"Hello/Welcome + names");
  Check(h.Scene=="Reef"&&c.Scene=="Shallows","initial scene both ways; host sees ["+h.Scene+"] client sees ["+c.Scene+"]");
  string msg=new string('蟹',60);H.SendChat(msg);Flush();Check(ModMenu.Last=="Host蟹: "+msg,"host to client UTF8 chat");
  C.SendChat("收到");Flush();Check(ModMenu.Last=="Client蟹: 收到","client to host UTF8 chat");
  C.OnSceneChanged("Shallows");H.OnSceneChanged("Reef");Flush();Check(h.Scene=="Shallows"&&c.Scene=="Reef","scene change both ways");
  for(int i=1;i<=200;i++){
   Time.unscaledTime=i*0.06f;H.Tick();C.Tick();
   Player.singlePlayer.transform.position=new Vector3(i,2,3);Host.PlayerSync.Tick();
   Player.singlePlayer.transform.position=new Vector3(-i,4,5);Client.PlayerSync.Tick();
   Flush();
  }
  Check(n==400&&c.Pos.x==200&&h.Pos.x==-200&&c.Pos.y==2&&h.Pos.y==4&&h.Yaw==90&&c.Speed==5&&c.OnGround,"400 simulated snapshots");
  Check(h.AnimParams.Length==3&&c.AnimParams.Length==3&&h.AnimParams[0].Value==1.25f&&c.AnimParams[1].Value==12&&c.AnimParams[2].Value==1,"animation parameters");
  Check(h.PingMs>=0&&c.PingMs>=0,"heartbeat");C.Leave();Flush();Check(H.Peers.Count==0&&C.Peers.Count==0,"leave");
  Join();broken=true;Time.unscaledTime+=9;H.Tick();C.Tick();Check(H.Peers.Count==0&&C.Peers.Count==0,"timeout removal");
  Check(H.Status.Contains("等待加入")&&H.Role==Host.NetRole.Host,"host waits after timeout");
  Check(C.Role==Client.NetRole.None&&C.LobbyId==CSteamID.Nil&&C.Status.Contains("断开"),"client reset after timeout");
  C.HandleMessage(H.MyId,new byte[35]{3,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0});
  Check(C.Peers.Count==0,"late state after exit ignored");
  attempts=0;Join();Check(C.Status.Contains("失败"),"immediate failed send visible");
  for(int i=0;i<6;i++){Time.unscaledTime+=2;C.Tick();Flush();}
  Check(attempts==6&&C.Peers.Count==0&&C.Role==Client.NetRole.None&&C.Status.Contains("超时"),"six attempts and 12s timeout");
  broken=false;drop=true;Join();Time.unscaledTime+=12;C.Tick();Flush();
  Check(C.Role==Client.NetRole.None&&C.Status.Contains("超时"),"silent packet loss timeout");
  drop=false;failReply=true;Join();
  Check(H.Peers.Count==0&&H.Status.Contains("回复失败"),"failed Welcome does not mark connected");
  failReply=false;Time.unscaledTime+=2;C.Tick();Flush();
  Check(C.Peers.Count==1&&H.Peers.Count==1&&C.Status.Contains("已连接"),"retry succeeds");
  C.Leave();Flush();Check(H.Status.Contains("等待加入")&&H.Peers.Count==0,"host label after client Bye");
  byte[] stale=new byte[35];stale[0]=3;H.HandleMessage(C.MyId,stale);
  Check(H.Peers.Count==0,"late snapshot cannot recreate player");
  H.HandleMessage(new CSteamID(30003),new byte[]{1,1,65});
  Check(H.Peers.Count==0,"foreign Hello ignored");
  broken=true;Join();broken=false;C.HandleMessage(H.MyId,stale);
  Check(C.Peers.Count==0,"snapshot cannot bypass handshake");
  C.Leave();int sent=attempts;Time.unscaledTime+=3;C.Tick();Flush();Check(sent==attempts,"cancel retry on Leave");
  C.OnLobbyEnter(new LobbyEnter_t{m_ulSteamIDLobby=55555,m_EChatRoomEnterResponse=1},false);
  C.OnSceneChanged("Updated");Flush();Check(H.Peers[20002].Scene=="Updated","change scene during handshake");
  H.Leave();Flush();Check(C.Role==Client.NetRole.None&&C.Peers.Count==0&&C.Status.Contains("断开"),"host Bye resets client");
  H.HandleMessage(C.MyId,new byte[]{1,1,65});Check(H.Role==Host.NetRole.None&&H.Peers.Count==0,"late Hello ignored after Leave");
  Console.WriteLine("TOTAL PASS "+passed);
 }
}
