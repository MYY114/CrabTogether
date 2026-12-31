using System;
using System.IO;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace CrabTogether
{
    // TCP framing and room-code verification. All I/O after BeginConnect is nonblocking.
    // This transport is intended for trusted networks. Gameplay data is not encrypted.
    internal sealed class DirectLink : IDisposable
    {
        internal const int DefaultPort = 28766;
        const int MaxFrame = 4096;
        readonly byte[] rx = new byte[MaxFrame + 2], tx = new byte[65536];
        int read, queued;
        Socket listener, socket;
        IAsyncResult connecting;
        float deadline;
        byte[] challenge, response;
        internal bool Host { get; private set; }
        internal bool Ready { get; private set; }
        internal string Code { get; private set; }
        internal string Name { get; private set; }
        internal int Port { get; private set; }
        internal string Address { get; private set; }
        internal bool Advertise { get; private set; }
        internal const ulong HostId = 10001;
        private ulong nextId = 20002;
        private readonly Dictionary<ulong,DirectLink> clients = new Dictionary<ulong,DirectLink>();
        private readonly List<ulong> active = new List<ulong>(16);
        internal bool Occupied { get { return listener!=null ? clients.Count!=0 : socket!=null; } }
        internal bool Full { get { return clients.Count>=NetSession.MaxPlayers-1; } }
        internal Action<ulong,byte[]> ClientMessage;
        internal Action<ulong,string> ClientLost;
        internal bool AwaitingHello { get; set; }
        internal Action Connected;
        internal Action<byte[]> Message;
        internal Action<string> Lost;

        static byte[] RandomBytes(int count)
        {
            var b = new byte[count];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            return b;
        }

        static Socket Tcp()
        {
            return new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        }

        internal void Open(string ip, int port, string code, string nickname, bool announce, float now)
        {
            if (port < 1024 || port > 65535) throw new ArgumentException("端口范围为 1024–65535");
            Port = port;
            Host = ip == null;
            Name = (nickname ?? "").Trim().Replace("<","").Replace(">","").Replace("\n","").Replace("\r","");
            if (Name.Length == 0) Name = Host ? "房主" : "客机";
            if (Name.Length > 20) Name = Name.Substring(0,20);
            if (Host)
            {
                Code = BitConverter.ToString(RandomBytes(8)).Replace("-", "");
                Address = LanRooms.LocalIPs();
                listener = Tcp();
                listener.ExclusiveAddressUse = true;
                listener.Bind(new IPEndPoint(IPAddress.Any, port));
                listener.Listen(32);
                listener.Blocking = false;
                Advertise = announce;
                return;
            }
            IPAddress addr;
            if (!IPAddress.TryParse(ip.Trim(),out addr) || addr.AddressFamily != AddressFamily.InterNetwork ||
                addr.GetAddressBytes()[0] >= 224 || addr.GetAddressBytes()[0] == 0 || ip.Trim().Split('.').Length != 4)
                throw new ArgumentException("请输入房主的 IPv4 地址");
            Address = addr.ToString();
            Code = (code ?? "").Trim().Replace("-", "").Replace(" ", "").ToUpperInvariant();
            if (Code.Length != 16) throw new ArgumentException("请填写房主提供的 16 位房间码");
            foreach (char c in Code) if (!Uri.IsHexDigit(c)) throw new ArgumentException("房间码只能包含 0–9 和 A–F");
            socket = Tcp();
            deadline = now + 10f;
            connecting = socket.BeginConnect(new IPEndPoint(addr,port), null, null);
        }

        void Configure(float now)
        {
            socket.NoDelay = true;
            socket.Blocking = false;
            deadline = now + 6f;
            if (Host)
            {
                challenge = RandomBytes(16);
                Queue(Combine(new byte[]{0xc1}, challenge));
            }
        }

        static byte[] Combine(params byte[][] parts)
        {
            using (var ms = new MemoryStream())
            {
                foreach (byte[] p in parts) ms.Write(p,0,p.Length);
                return ms.ToArray();
            }
        }

        byte[] Proof(byte direction)
        {
            using (var mac = new HMACSHA256(Encoding.ASCII.GetBytes(Code)))
                return mac.ComputeHash(Combine(Encoding.ASCII.GetBytes("CrabTogether/7"),new byte[]{direction},challenge,response));
        }

        static bool Match(byte[] data, int offset, byte[] proof)
        {
            int diff = 0;
            for (int i=0;i<proof.Length;i++) diff |= data[offset+i] ^ proof[i];
            return diff == 0;
        }

        void Authenticate(byte[] p, float now)
        {
            if (!Host && p.Length==1 && p[0]==0xce) throw new InvalidDataException("房间已满（16/16）");
            if (!Host && challenge == null && p.Length == 17 && p[0] == 0xc1)
            {
                challenge = new byte[16];
                Buffer.BlockCopy(p,1,challenge,0,16);
                response = RandomBytes(16);
                Queue(Combine(new byte[]{0xc2},response,Proof(2)));
                return;
            }
            if (Host && p.Length == 49 && p[0] == 0xc2)
            {
                response = new byte[16];
                Buffer.BlockCopy(p,1,response,0,16);
                if (!Match(p,17,Proof(2)))
                {
                    Queue(new byte[]{0xcf});
                    Flush();
                    throw new InvalidDataException("房间码不匹配");
                }
                Queue(Combine(new byte[]{0xc3},Proof(3)));
            }
            else if (Host || response == null || p.Length != 33 || p[0] != 0xc3 || !Match(p,1,Proof(3)))
                throw new InvalidDataException("请检查房间码和模组版本");
            Ready = true;
            AwaitingHello = Host;
            deadline = now + 6f;
            Connected();
        }

        void Queue(byte[] p)
        {
            if (p.Length < 1 || p.Length > MaxFrame || queued + 2 + p.Length > tx.Length)
                throw new InvalidDataException("消息过长或网络拥堵");
            tx[queued++] = (byte)p.Length;
            tx[queued++] = (byte)(p.Length >> 8);
            Buffer.BlockCopy(p,0,tx,queued,p.Length);
            queued += p.Length;
        }

        internal bool Send(byte[] p)
        {
            if (!Ready || p.Length > MaxFrame || queued + 2 + p.Length > tx.Length) return false;
            // When the connection lags, let old positions drain before queuing more.
            if ((p[0] == (byte)MsgType.Snapshot || (p[0]==(byte)MsgType.Forward && p.Length>9 && p[9]==(byte)MsgType.Snapshot)) && queued > 32768) return false;
            Queue(p);
            return true;
        }

        void Flush()
        {
            if (queued == 0 || !socket.Poll(0,SelectMode.SelectWrite)) return;
            SocketError err;
            int sent = socket.Send(tx,0,queued,SocketFlags.None,out err);
            if (err == SocketError.WouldBlock) return;
            if (err != SocketError.Success || sent == 0) throw new IOException("发送失败");
            queued -= sent;
            if (queued > 0) Buffer.BlockCopy(tx,sent,tx,0,queued);
        }

        void Receive(float now)
        {
            for (int i=0;i<192 && socket != null;i++)
            {
                int need = 2;
                if (read >= 2)
                {
                    int size = rx[0] | (rx[1] << 8);
                    if (size == 0 || size > MaxFrame) throw new InvalidDataException("消息长度无效");
                    need += size;
                }
                if (read < need)
                {
                    if (!socket.Poll(0,SelectMode.SelectRead)) break;
                    SocketError err;
                    int count = socket.Receive(rx,read,need-read,SocketFlags.None,out err);
                    if (err == SocketError.WouldBlock) break;
                    if (err != SocketError.Success || count == 0) throw new IOException("对方已断开");
                    read += count;
                    if (read < need || need == 2) continue;
                }
                byte[] packet = new byte[need-2];
                Buffer.BlockCopy(rx,2,packet,0,packet.Length);
                read = 0;
                if (!Ready) Authenticate(packet, now);
                else Message(packet);
            }
        }

        internal bool HasClient(ulong id)
        {
            DirectLink child;
            return clients.TryGetValue(id,out child) && child.Ready;
        }

        internal void Joined(ulong id)
        {
            DirectLink child;
            if (clients.TryGetValue(id,out child)) child.AwaitingHello=false;
        }

        internal bool Route(ulong target, byte[] data)
        {
            if (!Host) return target==HostId && Send(data);
            DirectLink child;
            return clients.TryGetValue(target,out child) && child.Send(data);
        }

        internal void Remove(ulong id)
        {
            DirectLink child;
            if (!clients.TryGetValue(id,out child)) return;
            clients.Remove(id);
            child.Dispose();
        }

        void AcceptOne(float now)
        {
            Socket next=listener.Accept();
            if (Full)
            {
                try { next.Blocking=false; next.Send(new byte[]{1,0,0xce}); }
                finally { next.Close(); }
                return;
            }
            ulong id=nextId++;
            var child=new DirectLink {socket=next, Host=true, Code=this.Code};
            child.Connected=delegate {};
            child.Message=delegate(byte[] p) { ClientMessage(id,p); };
            child.Lost=delegate(string why) { Remove(id); ClientLost(id,why); };
            try { child.Configure(now); clients.Add(id,child); }
            catch { child.Dispose(); throw; }
        }

        internal void Pump(float now)
        {
            if (listener != null)
            {
                try
                {
                    for(int i=0;i<8 && listener.Poll(0,SelectMode.SelectRead);i++) AcceptOne(now);
                }
                catch(SocketException e) { Plugin.Log.LogWarning("[TCP] "+e.SocketErrorCode); }
                active.Clear();
                active.AddRange(clients.Keys);
                foreach (ulong id in active)
                {
                    DirectLink child;
                    if (clients.TryGetValue(id,out child)) child.Pump(now);
                }
                return;
            }
            try
            {
                if (socket == null) return;
                if ((!Ready || AwaitingHello) && now >= deadline) throw new IOException("连接或验证超时");
                if (connecting != null)
                {
                    if (!connecting.IsCompleted) return;
                    socket.EndConnect(connecting);
                    connecting = null;
                    Configure(now);
                }
                // Consume any pending Bye before sending the next heartbeat or snapshot.
                Receive(now);
                if (socket != null) Flush();
            }
            catch (Exception e)
            {
                string why = e is SocketException ? "连接失败，请检查地址、端口和网络" : e.Message;
                Drop();
                Lost(why);
            }
        }

        internal void Drop()
        {
            if (socket != null) { try { socket.Close(); } catch (SocketException) {} }
            socket = null;
            connecting = null;
            Ready = AwaitingHello = false;
            read = queued = 0;
            challenge = response = null;
        }

        public void Dispose()
        {
            var closing=new List<Socket>();
            foreach (var child in clients.Values) child.Finish(closing);
            clients.Clear();
            Finish(closing);
            if (listener != null) { listener.Close(); listener = null; }
            if(closing.Count==0)return;
            // A bounded foreground worker can finish orderly shutdown even when the host
            // process exits immediately. One worker per room, never one per guest.
            var worker=new System.Threading.Thread(new System.Threading.ThreadStart(delegate {
                var scratch=new byte[4096];
                var clock=System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    while(closing.Count>0 && clock.ElapsedMilliseconds<800)
                    {
                        for(int i=closing.Count-1;i>=0;i--)
                        {
                            Socket s=closing[i];
                            try { if(!s.Poll(0,SelectMode.SelectRead) || s.Receive(scratch)>0)continue; }
                            catch(SocketException){}
                            s.Close();closing.RemoveAt(i);
                        }
                        if(closing.Count>0)System.Threading.Thread.Sleep(5);
                    }
                }
                finally {foreach(var s in closing)s.Close();}
            }));
            worker.Start();
        }

        void Finish(List<Socket> closing)
        {
            if (Ready && socket!=null)
            {
                try
                {
                    Flush();
                    socket.Shutdown(SocketShutdown.Send);
                    closing.Add(socket);
                    socket=null;
                }
                catch(Exception) {}
            }
            Drop();
        }
    }
}

