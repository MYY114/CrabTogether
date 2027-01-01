using System;
using System.IO;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using UnityEngine;
using CrabTogether;
using N=CrabTogether.NetSession;

// One isolated set of game statics per player, using real TCP via loopback.
public sealed class Seat : MarshalByRefObject
{
    int number;
    public void Open(int index,string code,float now)
    {
        number=index;
        Time.unscaledTime=now;
        N.OnSceneChanged("Shallows");
        N.StartDirect(index==0 ? null : "127.0.0.1",38768,code,"Crab"+index,false);
        if(N.Direct==null) throw new Exception(N.Status);
    }
    public string Key(){return N.Direct.Code;}
    public void Step(float now)
    {
        Time.unscaledTime=now;
        if(N.Direct==null)return;
        Player.singlePlayer.transform.position=new Vector3(number,now,2);
        N.Tick();
        PlayerSync.Tick();
    }
    public bool HasEveryone(int total,float recent)
    {
        if(N.Peers.Count!=total-1)return false;
        int seen=1<<number;
        foreach(var p in N.Peers.Values)
        {
            if(!p.HasSnapshot || p.Pos.y<recent || p.Name!="Crab"+(int)p.Pos.x || p.AnimParams==null || p.AnimParams.Length!=3)return false;
            seen|=1<<(int)p.Pos.x;
        }
        return seen==(1<<total)-1;
    }
    public bool HasScene(string name,string scene)
    {
        foreach(var p in N.Peers.Values)if(p.Name==name)return p.Scene==scene;
        return false;
    }
    public bool Kick(string name)
    {
        foreach(var p in N.Peers.Values)if(p.Name==name)return N.Kick(p);
        return false;
    }
    public int Count(){return N.Peers.Count;}
    public string Status(){return N.Status;}
    public void Say(string text){N.SendChat(text);}
    public string Chat(){return ModMenu.Last;}
    public void Move(string scene){N.OnSceneChanged(scene);}
    public void Interrupt()
    {
        var s=(Socket)typeof(DirectLink).GetField("socket",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(N.Direct);
        s.Close();
    }
    public void Leave(){if(N.Direct!=null)N.Leave();}
}

class Room16
{
    static Seat[] seats=new Seat[17];
    static float now;
    static void Pump(int frames)
    {
        for(int i=0;i<frames;i++)
        {
            now+=0.025f;
            foreach(var p in seats)if(p!=null)p.Step(now);
            Thread.Sleep(5);
        }
    }
    static void Check(bool ok,string label)
    {
        if(!ok)throw new Exception(label);
        Console.WriteLine("PASS "+label);
    }
    static void All(int size,string label)
    {
        for(int i=0;i<size;i++)if(!seats[i].HasEveryone(size,now-0.6f))
            throw new Exception(label+" seat="+i+" peers="+seats[i].Count()+" "+seats[i].Status());
        Check(true,label);
    }
    static void Chat(int from)
    {
        seats[from].Say("消息"+from);Pump(12);
        for(int i=0;i<16;i++)if(i!=from && seats[i].Chat()!="Crab"+from+": 消息"+from)throw new Exception("chat seat "+i);
        Check(true,"Chat fanout from "+from+" to 15 others");
    }
    static int Main()
    {
        Console.OutputEncoding=System.Text.Encoding.UTF8;
        try
        {
            for(int i=0;i<seats.Length;i++)
            {
                AppDomain d=AppDomain.CreateDomain("Seat"+i);
                seats[i]=(Seat)d.CreateInstanceAndUnwrap(typeof(Seat).Assembly.FullName,typeof(Seat).FullName);
            }
            seats[0].Open(0,"",now);
            string key=seats[0].Key();
            for(int i=1;i<5;i++)seats[i].Open(i,key,now);
            Pump(60);All(5,"5-player room");
            for(int i=5;i<16;i++)seats[i].Open(i,key,now);
            Pump(120);All(16,"16 players see 15 unique recent positions and animations each");
            seats[16].Open(16,key,now);Pump(24);
            Check(seats[16].Status().Contains("已满") && seats[16].Count()==0,"17th refused");
            Chat(0); Chat(11);
            seats[6].Move("Reef");Pump(20);
            for(int i=0;i<16;i++)if(i!=6 && !seats[i].HasScene("Crab6","Reef"))throw new Exception("scene seat "+i);
            Check(true,"All 15 saw scene change");
            seats[6].Move("Shallows");Pump(45);All(16,"Scene return without rejoining");
            seats[9].Interrupt();Pump(16);
            Check(seats[9].Status().Contains("重连"),"broken socket schedules reconnect");
            for(int i=0;i<16;i++)if(i!=9 && seats[i].Count()!=14)throw new Exception("peer loss seat "+i);
            Check(true,"15 others stay connected");
            Pump(110);All(16,"Automatic reconnect restores all 240 peer views");
            seats[15].Leave();Pump(32);All(15,"Voluntary leave frees seat");
            seats[15].Open(15,key,now);Pump(50);All(16,"Live rejoin");
            Check(!seats[2].Kick("Crab15"),"client cannot remove player");
            Check(seats[0].Kick("Crab15"),"host kicked selected player");
            Pump(120);All(15,"remaining players stay connected");
            Check(seats[15].Count()==0 && seats[15].Status().Contains("移出"),"kick does not auto-reconnect");
            seats[0].Leave();Pump(30);
            for(int i=1;i<16;i++)if(seats[i].Count()!=0 || seats[i].Status().Contains("重连"))throw new Exception("quit seat "+i);
            Check(true,"Host shutdown ends room cleanly");
            return 0;
        }
        catch(Exception e){Console.WriteLine("FAIL "+e);return 1;}
        finally{foreach(var s in seats)if(s!=null)s.Leave();}
    }
}
