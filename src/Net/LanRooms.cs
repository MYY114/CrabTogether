using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace CrabTogether
{
    // Opt-in discovery only. No nickname or room code travels over UDP.
    internal static class LanRooms
    {
        const int Port = 28767;
        const string Query = "CrabTogether/5/FIND";
        const string Reply = "CT5/ROOM/";
        static Socket host, search;
        static float until, next, lastReply;
        static readonly byte[] buf = new byte[128];
        internal static readonly List<IPEndPoint> Found = new List<IPEndPoint>();
        internal static string Info = "";
        internal static bool Searching { get { return search != null; } }

        static bool Local(IPAddress ip)
        {
            var a=ip.GetAddressBytes();
            return a.Length==4 && (a[0]==10 || a[0]==127 || (a[0]==192 && a[1]==168)
                || (a[0]==172 && a[1]>=16 && a[1]<=31) || (a[0]==169 && a[1]==254)
                || (a[0]==100 && a[1]>=64 && a[1]<=127));
        }

        static List<IPAddress> Interfaces(bool broadcasts)
        {
            var result = new List<IPAddress>();
            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus!=OperationalStatus.Up || nic.NetworkInterfaceType==NetworkInterfaceType.Loopback) continue;
                    foreach (var addr in nic.GetIPProperties().UnicastAddresses)
                    {
                        IPAddress ip=addr.Address;
                        if (!Local(ip) || IPAddress.IsLoopback(ip)) continue;
                        if (broadcasts)
                        {
                            if (addr.IPv4Mask==null) continue;
                            var a=ip.GetAddressBytes(); var mask=addr.IPv4Mask.GetAddressBytes();
                            if (mask[3]>=254) continue;
                            for(int i=0;i<4;i++) a[i]=(byte)(a[i] | (255-mask[i]));
                            ip=new IPAddress(a);
                        }
                        if (!result.Contains(ip)) result.Add(ip);
                    }
                }
            }
            catch (Exception) { }
            return result;
        }

        internal static string LocalIPs()
        {
            var ips=Interfaces(false);
            if(ips.Count==0) return "请查看本机 IPv4 地址";
            return string.Join(" / ",ips.ConvertAll(x=>x.ToString()).ToArray());
        }

        static Socket Bind(int port)
        {
            var s=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);
            try
            {
                s.Bind(new IPEndPoint(IPAddress.Any,port));
                s.Blocking=false;
                return s;
            }
            catch { s.Close(); throw; }
        }

        internal static void Publish()
        {
            try { host=Bind(Port); lastReply=-1; }
            catch (SocketException) { Info="搜房端口不可用，仍可手动 IP 直连"; }
        }

        internal static void Find(float now)
        {
            Close();
            try
            {
                search=Bind(0);
                search.EnableBroadcast=true;
                until=now+4f;
                next=now;
                Info="正在搜索局域网…";
            }
            catch (SocketException) { Close(); Info="搜房不可用，请手动输入 IP"; }
        }

        static void Send(Socket s,string text,IPEndPoint target)
        {
            try { s.SendTo(Encoding.ASCII.GetBytes(text),target); }
            catch (SocketException) { }
        }

        static void Probe(IPAddress destination)
        {
            var endpoints=destination==null ? Interfaces(true) : new List<IPAddress>{destination};
            if(endpoints.Count==0) endpoints.Add(IPAddress.Broadcast);
            foreach(IPAddress ip in endpoints) Send(search,Query,new IPEndPoint(ip,Port));
        }

        internal static void Pump(float now, DirectLink link)
        {
            if (host==null && search==null) return;
            try
            {
                if (search!=null && now>=until)
                {
                    search.Close(); search=null;
                    Info=Found.Count==0 ? "未发现房间，可手动输入 IP" : "点击地址填入，再输入房间码";
                    return;
                }
                if (search!=null && now>=next) { next=now+1.2f; Probe(null); }
                Socket s=host ?? search;
                for(int i=0;i<8 && s.Poll(0,SelectMode.SelectRead);i++)
                {
                    EndPoint ep=new IPEndPoint(IPAddress.Any,0);
                    int size=s.ReceiveFrom(buf,ref ep);
                    var remote=(IPEndPoint)ep;
                    if (!Local(remote.Address)) continue;
                    string text=Encoding.ASCII.GetString(buf,0,size);
                    if (host!=null)
                    {
                        if (text==Query && link!=null && !link.Occupied && now-lastReply>=0.1f)
                        {
                            Send(host,Reply+link.Port,remote);
                            lastReply=now;
                        }
                    }
                    else if (remote.Port==Port && text.StartsWith(Reply,StringComparison.Ordinal))
                    {
                        int port;
                        if(!int.TryParse(text.Substring(Reply.Length),out port) || port<1024 || port>65535) continue;
                        var addr=new IPEndPoint(remote.Address,port);
                        if(Found.Count<12 && !Found.Contains(addr)) Found.Add(addr);
                    }
                }
            }
            catch (SocketException) { }
        }

        internal static void Close()
        {
            if(host!=null) host.Close();
            if(search!=null) search.Close();
            host=search=null;
            Found.Clear(); Info="";
        }
    }
}
