using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MazeShared;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MazeClient
{
    public class Network
    {
        private readonly string _host;
        private Socket? _tcp;
        private Socket? _udp;
        private IPEndPoint? _udpServer;
        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);

        public readonly ConcurrentQueue<JObject> Inbox = new ConcurrentQueue<JObject>();

        public int PlayerId { get; private set; }
        public int Token    { get; private set; }
        public int Seq      { get; private set; }

        public volatile bool   Connected;
        public volatile bool   UdpJoined;
        public volatile string LastState = "";
        public volatile string LastObjs  = "";
        public volatile string UdpError  = "";

        public Network(string host)
        {
            _host = host;
        }

        public async Task<bool> ConnectAsync()
        {
            try
            {
                IPAddress ip = await ResolveAsync(_host);
                _tcp = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                await _tcp.ConnectAsync(ip, NetConfig.TCP_PORT);
                _udpServer = new IPEndPoint(ip, NetConfig.UDP_PORT);
                Connected = true;
                _ = TcpReceiveLoopAsync();
                return true;
            }
            catch
            {
                Connected = false;
                return false;
            }
        }

        private static async Task<IPAddress> ResolveAsync(string host)
        {
            if (IPAddress.TryParse(host, out IPAddress? ip)) return ip;
            foreach (IPAddress a in await Dns.GetHostAddressesAsync(host))
                if (a.AddressFamily == AddressFamily.InterNetwork) return a;
            return IPAddress.Loopback;
        }

        public void Close()
        {
            Connected = false;
            try { _tcp?.Close(); } catch { }
            try { _udp?.Close(); } catch { }
        }

        public async Task SendAsync(object packet)
        {
            if (_tcp == null || !Connected) return;

            byte[] body = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(packet));
            byte[] full = new byte[4 + body.Length];
            BitConverter.GetBytes(body.Length).CopyTo(full, 0);
            body.CopyTo(full, 4);

            await _sendLock.WaitAsync();
            try
            {
                int sent = 0;
                while (sent < full.Length)
                    sent += await _tcp.SendAsync(new ArraySegment<byte>(full, sent, full.Length - sent), SocketFlags.None);
            }
            catch
            {
                Connected = false;
            }
            finally
            {
                _sendLock.Release();
            }
        }

        private async Task TcpReceiveLoopAsync()
        {
            byte[] header = new byte[4];

            while (_tcp != null && Connected)
            {
                try
                {
                    if (!await ReadExactAsync(_tcp, header, 4)) break;

                    int len = BitConverter.ToInt32(header, 0);
                    if (len <= 0 || len > 65535) break;

                    byte[] body = new byte[len];
                    if (!await ReadExactAsync(_tcp, body, len)) break;

                    JObject packet = JObject.Parse(Encoding.UTF8.GetString(body));
                    if (packet.Value<int>("Type") == PacketType.WELCOME)
                    {
                        PlayerId = packet.Value<int>("PlayerId");
                        Token    = packet.Value<int>("Token");
                        StartUdp();
                    }
                    Inbox.Enqueue(packet);
                }
                catch
                {
                    break;
                }
            }

            Connected = false;
            Inbox.Enqueue(new JObject { ["Type"] = -1 });
        }

        private static async Task<bool> ReadExactAsync(Socket socket, byte[] buffer, int size)
        {
            int read = 0;
            while (read < size)
            {
                int n = await socket.ReceiveAsync(new ArraySegment<byte>(buffer, read, size - read), SocketFlags.None);
                if (n == 0) return false;
                read += n;
            }
            return true;
        }

        private void StartUdp()
        {
            try
            {
                _udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                _udp.Bind(new IPEndPoint(IPAddress.Any, 0));

                if (OperatingSystem.IsWindows())
                {
                    try { _udp.IOControl((IOControlCode)(-1744830452), new byte[] { 0, 0, 0, 0 }, null); }
                    catch { }
                }

                Seq = 0;
                UdpJoined = false;
                _ = UdpReceiveLoopAsync();
                _ = UdpJoinLoopAsync();
            }
            catch (Exception ex)
            {
                UdpError = "UDP 시작 실패 : " + ex.Message;
            }
        }

        private async Task UdpJoinLoopAsync()
        {
            while (Connected && !UdpJoined)
            {
                await SendUdpAsync($"{UdpPacket.JOIN}|{PlayerId}|{Token}");
                await Task.Delay(300);
            }
        }

        public async Task<int> SendMoveAsync(int dx, int dy)
        {
            Seq++;
            await SendUdpAsync($"{UdpPacket.MOVE}|{PlayerId}|{Seq}|{dx}|{dy}");
            return Seq;
        }

        private async Task SendUdpAsync(string msg)
        {
            if (_udp == null || _udpServer == null) return;
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(msg);
                await _udp.SendToAsync(new ArraySegment<byte>(data), SocketFlags.None, _udpServer);
            }
            catch (Exception ex)
            {
                UdpError = "전송 실패 : " + ex.Message;
            }
        }

        private async Task UdpReceiveLoopAsync()
        {
            byte[] buffer = new byte[4096];
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);

            while (_udp != null && Connected)
            {
                try
                {
                    var r = await _udp.ReceiveFromAsync(new ArraySegment<byte>(buffer), SocketFlags.None, from);
                    string msg = Encoding.UTF8.GetString(buffer, 0, r.ReceivedBytes);

                    if (msg.StartsWith(UdpPacket.STATE))       LastState = msg;
                    else if (msg.StartsWith(UdpPacket.OBJS))   LastObjs = msg;
                    else if (msg.StartsWith(UdpPacket.JOINED)) UdpJoined = true;
                }
                catch (SocketException se) when (se.SocketErrorCode == SocketError.ConnectionReset)
                {
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    UdpError = $"수신 중단 : {ex.GetType().Name} {ex.Message}";
                    break;
                }
            }
        }
    }
}
