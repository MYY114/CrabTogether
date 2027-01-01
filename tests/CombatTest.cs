using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using UnityEngine;
using CrabTogether;
using N=CrabTogether.NetSession;
public class CombatTest
{
    static int index,nodes;
    static Stopwatch clock=Stopwatch.StartNew();
    static Enemy mob=new Enemy("mob"),boss=new TestBoss(),safe=new Enemy("isolated"),party=new Enemy("party");
    static ProgressData.ProgressBool Flag(int n){return CrabFile.current.progressData.shallowsBools[n];}
    static void Check(bool ok,string text)
    {
        if(!ok)throw new Exception(text+" / "+N.Status+" / "+WorldSync.Status);
        Console.WriteLine("PASS "+text);
    }
    static void Pump()
    {
        Time.unscaledTime=(float)clock.Elapsed.TotalSeconds;
        if(N.Direct!=null){N.Tick();WorldSync.Tick();PlayerSync.Tick();}
        Thread.Sleep(8);
    }
    static void Wait(Func<bool> condition,string name,int limit=8500)
    {
        long until=clock.ElapsedMilliseconds+limit;
        while(!condition() && clock.ElapsedMilliseconds<until)Pump();
        Check(condition(),name);
    }
    static void Barrier(string label)
    {
        File.WriteAllText(index+"-"+label+".ok","");
        Wait(delegate{for(int i=0;i<nodes;i++)if(!File.Exists(i+"-"+label+".ok"))return false;return true;},label,15000);
    }
    static void Settle(int ms)
    {
        long until=clock.ElapsedMilliseconds+ms;
        while(clock.ElapsedMilliseconds<until)Pump();
    }
    public static int Main(string[] args)
    {
        Console.OutputEncoding=System.Text.Encoding.UTF8;
        try
        {
            index=int.Parse(args[0]);nodes=int.Parse(args[1]);
            WorldSync.Install();
            N.OnSceneChanged("Shallows");
            Flag(1).unlocked=index==1;
            mob.localDrop=boss.localDrop=index==0?1:0;
            if(index==0)
            {
                N.StartDirect(null,38769,"","Host",false);
                Check(N.Direct!=null,"host ready");
                File.WriteAllText("ready.tmp",N.Direct.Code);
            }
            else
            {
                Wait(()=>File.Exists("ready.tmp"),"test room ready");
                N.StartDirect("127.0.0.1",38769,File.ReadAllText("ready.tmp"),"Guest"+index,false);
            }
            Wait(()=>N.Peers.Count==nodes-1,"all joined",20000);
            Check(!WorldSync.Enabled,"opt-in default");
            WorldSync.Configure(true,true);
            Check(WorldSync.Enabled,"HarmonyX hooks installed");
            Wait(()=>WorldSync.Status.Contains(index==0?"接入 "+(nodes-1)+" 名":"匹配 4 个"),"bind scene objects",15000);
            Barrier("baseline");
            PlayerSync.AppendView=delegate(BinaryWriter w,Player p){
                w.Write(11f);w.Write(12f);w.Write(13f);
                w.Write(5f);w.Write(25f);w.Write(0f);
                w.Write(60f);w.Write(0.75f);
            };
            N.Broadcast(new byte[]{(byte)MsgType.Life,(byte)(index==1?2:1)},0,Steamworks.Constants.k_nSteamNetworkingSend_Reliable);
            Wait(delegate{
                int down=0;
                foreach(var peer in N.Peers.Values){
                    if(peer.Life==0 || peer.ViewPos.z!=13f || peer.ViewAngles.y!=25f ||
                       peer.ViewFov!=60f || peer.HealthRatio!=0.75f)return false;
                    if(peer.Life==2)down++;
                }
                return down==(index==1?0:1);
            },"observer state and camera relay");
            Barrier("observing");
            if(index==1)N.Broadcast(new byte[]{(byte)MsgType.Life,1},0,Steamworks.Constants.k_nSteamNetworkingSend_Reliable);
            Wait(delegate{foreach(var peer in N.Peers.Values)if(peer.Life!=1)return false;return true;},"rejoined after spectating");
            Barrier("alive");
            Check(Flag(1).unlocked==(index==1),"old save stays private");
            if(index==1)mob.Hit(20);
            Wait(()=>mob.health==80,"client damage routed once");
            Barrier("firsthit");
            if(index==0){mob.Hit(10);mob.SetPoise(15);}
            Wait(()=>mob.health==70 && mob.poise==15,"host damage and poise");
            if(index==1){Flag(2).unlocked=true; Flag(4).unlocked=true;}
            Wait(()=>Flag(2).unlocked,"new quest to host and peers");
            Barrier("questreceived");
            if(index==0)Flag(3).unlocked=true;
            Wait(()=>Flag(3).unlocked,"host quest to clients");
            Check(Flag(4).unlocked==(index==1),"excluded point of no return");
            Barrier("beforekill");
            if(index!=0)mob.Hit(75);
            Wait(()=>mob.dead,"simultaneous lethal hits");
            DropData drop=mob.dropData[0];
            if(index!=0){mob.Rewards();mob.dropData=null;}
            Barrier("corpse removed");
            if(index==0)mob.Rewards();
            Wait(()=>drop.count==1,"shared item roll");
            Settle(250);
            Check(mob.kills==1 && mob.clips==22 && mob.rolls==(index==0?1:0) &&
                  drop.selected==1 && drop.count==1,"one kill, one loot roll, equal clips");
            Barrier("bossready");
            if(index==1)boss.Aggro();
            Wait(()=>boss.aggro,"boss engagement");
            Barrier("aggro");
            if(index==0){boss.transform.position=new Vector3(3,0,0);boss.transform.eulerAngles=new Vector3(0,90,0);}
            Wait(()=>Math.Abs(boss.transform.position.x-3)<0.1f && Math.Abs(boss.transform.eulerAngles.y-90)<3,"boss movement and heading");
            Barrier("movement");
            if(index!=0){boss.transform.position=new Vector3(67,0,0);boss.rb.isKinematic=true;}
            Settle(400);
            if(index!=0){Check(boss.transform.position.x==67,"scripted body left alone");boss.rb.isKinematic=false;}
            Wait(()=>Math.Abs(boss.transform.position.x-3)<0.1f,"64 unit boss correction");
            Barrier("corrected");
            if(index==1)Player.singlePlayer=new Player();
            Settle(500);
            Wait(()=>WorldSync.Status.Contains(index==0?"接入 "+(nodes-1)+" 名":"匹配 4 个"),"same map rebind");
            Barrier("rebound");
            if(index==0)boss.Hit(60);
            Wait(()=>boss.health==40,"boss HP");
            Barrier("phase1");
            if(index==1)boss.Hit(50);
            Wait(()=>boss.phase==1 && boss.health==100,"scripted phase transition");
            Barrier("phase2");
            if(index==1)boss.Hit(120);
            Wait(()=>boss.dead && boss.kills==1,"boss defeat");
            Barrier("split");
            if(index==2)N.OnSceneChanged("Reef");
            Settle(350);Barrier("othermap");
            if(index==0)safe.Hit(25);
            if(index==2)
            {
                Settle(500);Check(safe.health==100,"separate scene isolated");
                Enemy.allEnemies.Remove(mob);mob=new Enemy("mob");
                N.OnSceneChanged("Shallows");
            }
            Wait(()=>safe.health==75,"scene catch-up");
            if(index==2)Check(!mob.gameObject.activeSelf && mob.kills==0 && mob.dropData[0].count==0,"no loot for historical death");
            Barrier("return");
            if(index==2)WorldSync.Configure(true,false);
            Settle(1400);Barrier("privacy");
            if(index==0)Flag(5).unlocked=true;
            Settle(1000);
            Check(Flag(5).unlocked==(index!=2),"task opt-out");
            Barrier("together");
            party.Hit(1);
            Wait(()=>party.health==100-nodes,"every player contributes exactly once");
            Barrier("done");
            if(index==0)N.Leave();
            else Wait(()=>N.Direct==null,"clean disconnect");
            Check(!WorldSync.Enabled,"reset on leave");
            if(index==2)Check(mob.gameObject.activeSelf,"restore local enemy on leave");
            return 0;
        }
        catch(Exception e){Console.WriteLine("FAIL "+e);return 1;}
        finally{if(N.Direct!=null)N.Leave();}
    }
}
