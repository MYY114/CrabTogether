using System;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.Threading;
using System.Reflection;
using System.IO;
using UnityEngine;
using CrabTogether;
using N=CrabTogether.NetSession;

class Loopback
{
    const int Port=38766;
    static Stopwatch timer=Stopwatch.StartNew();
    static void Check(bool b,string s)
    {
        if(!b) throw new Exception(s+" / "+N.Status);
        Console.WriteLine("PASS "+s);
    }
    static void Tick()
    {
        Time.unscaledTime=(float)timer.Elapsed.TotalSeconds;
        if (N.Direct!=null) { N.Tick(); PlayerSync.Tick(); }
        else LanRooms.Pump(Time.unscaledTime,null);
        Thread.Sleep(5);
    }
    static void Wait(Func<bool> cond,string test,int ms=5000)
    {
        long until=timer.ElapsedMilliseconds+ms;
        while (!cond() && timer.ElapsedMilliseconds<until) Tick();
        Check(cond(),test);
    }
    static RemotePeer Peer { get {foreach (var p in N.Peers.Values) return p;return null;} }
    static void Host()
    {
        N.OnSceneChanged("浅滩");
        Player.singlePlayer.transform.position=new Vector3(50,60,70);
        N.StartDirect(null,Port,"","螃蟹房主",true);
        Check(N.Direct!=null && N.Direct.Advertise && LanRooms.Info=="","LAN host listening");
        File.WriteAllText("test-key.tmp",N.Direct.Code);
        Wait(()=>Peer!=null,"authenticated join",15000);
        Check(Peer.Name=="客机" && Peer.Scene=="海岸","client nickname and scene");
        N.SendChat("你好，客机！");
        Wait(()=>ModMenu.Last.Contains("房主你好") && Peer!=null && Peer.HasSnapshot && Peer.Pos.x==-8,"chat and snapshot");
        Check(Peer.AnimParams.Length==3 && Peer.Yaw==90 && Peer.OnGround && Peer.Speed==5,"animation and movement");
        Wait(()=>Peer!=null && Peer.Scene=="浅滩" && Peer.Pos.x==123 && Peer.PingMs>=0,"scene change, motion and heartbeat");
        N.SendChat("ACK1");
        Wait(()=>Peer==null && !N.Direct.Occupied,"client left, host reusable");
        Wait(()=>Peer!=null,"rejoined");
        Wait(()=>ModMenu.Last.Contains("REJOIN"),"rejoined chat");
        N.Leave();
        Check(N.Role==NetRole.None && N.Direct==null,"host shutdown");
        N.StartDirect(null,Port,"","Host",false);
        Check(N.Direct!=null && !N.Direct.Advertise,"IP-only immediate rebind");
        N.Leave();
    }
    static void Client()
    {
        string key=File.ReadAllText("test-key.tmp");
        N.OnSceneChanged("海岸");
        N.StartDirect("bad",Port,key,"客机",false);
        Check(N.Direct==null && N.Status.Contains("IPv4"),"reject invalid IP");
        N.StartDirect("127.0.0.1",Port,"abc","客机",false);
        Check(N.Direct==null && N.Status.Contains("16"),"reject invalid code");
        N.StartDirect(null,Port,"","客机",false);
        Check(N.Direct==null,"detect occupied port");
        LanRooms.Find(0);
        var field=typeof(LanRooms).GetField("next",BindingFlags.Static|BindingFlags.NonPublic);
        field.SetValue(null,float.MaxValue);
        // Exercise actual discovery request and reply, with loopback as the only destination.
        typeof(LanRooms).GetMethod("Probe",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{IPAddress.Loopback});
        Wait(()=>LanRooms.Found.Count==1,"UDP room discovery on loopback");
        var room=LanRooms.Found[0];
        Check(room.Port==Port && room.Address.Equals(IPAddress.Loopback),"discovered TCP address");
        string wrong=(key[0]=='A'?"B":"A")+key.Substring(1);
        N.StartDirect("127.0.0.1",Port,wrong,"客机",false);
        Wait(()=>N.Direct==null,"reject wrong room code");
        Check(Peer==null && N.Status.Contains("房间码"),"wrong code feedback");
        Player.singlePlayer.transform.position=new Vector3(-8,2,3);
        N.StartDirect(room.Address.ToString(),room.Port,key.ToLowerInvariant(),"客机",false);
        Wait(()=>Peer!=null,"direct handshake");
        Check(Peer.Name=="螃蟹房主" && Peer.Scene=="浅滩","host nickname and scene");
        N.SendChat("房主你好");
        Wait(()=>ModMenu.Last.Contains("你好，客机！") && Peer!=null && Peer.Pos.x==50 && Peer.PingMs>=0,"host chat, state and heartbeat");
        var extra=new DirectLink(); bool rejected=false;
        extra.Lost=delegate(string s){rejected=true;};
        extra.Connected=delegate{throw new Exception("unexpected join");};
        extra.Open("127.0.0.1",Port,key,"第三位",false,Time.unscaledTime);
        for(int i=0;i<200&&!rejected;i++){Tick();extra.Pump(Time.unscaledTime);}
        Check(rejected && Peer!=null,"full room refuses third player");extra.Dispose();
        N.OnSceneChanged("浅滩");
        Player.singlePlayer.transform.position=new Vector3(123,0,0);
        Wait(()=>ModMenu.Last.Contains("ACK1"),"host confirmed updates");
        N.Leave();
        Thread.Sleep(150);
        N.StartDirect("127.0.0.1",Port,key,"回来的客机",false);
        Wait(()=>Peer!=null,"manual rejoin");
        N.SendChat("REJOIN");
        Wait(()=>N.Direct==null && N.Peers.Count==0 && N.Role==NetRole.None,"host exit resets client");
    }

    public static int Main(string[] args)
    {
        Console.OutputEncoding=System.Text.Encoding.UTF8;
        try
        {
            if(args[0]=="host") Host(); else Client();
            return 0;
        }
        catch(Exception e){Console.WriteLine("FAIL "+e.ToString());return 1;}
        finally{if(N.Direct!=null)N.Leave();LanRooms.Close();}
    }
}
