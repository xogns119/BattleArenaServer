using System;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace BattleArenaServer
{
    public static class PacketHelper
    {
        public const int MAX_BODY = 65535;

        public static Task SendAsync(Socket socket, object packet, SemaphoreSlim sendLock)
        {
            return SendAsync(socket, JsonConvert.SerializeObject(packet), sendLock);
        }

        public static async Task SendAsync(Socket socket, string json, SemaphoreSlim sendLock)
        {
            byte[] body = Encoding.UTF8.GetBytes(json);
            byte[] packet = new byte[4 + body.Length];
            BitConverter.GetBytes(body.Length).CopyTo(packet, 0);
            body.CopyTo(packet, 4);

            await sendLock.WaitAsync();
            try
            {
                int sent = 0;
                while (sent < packet.Length)
                {
                    sent += await socket.SendAsync(
                        new ArraySegment<byte>(packet, sent, packet.Length - sent),
                        SocketFlags.None);
                }
            }
            finally
            {
                sendLock.Release();
            }
        }

        public static async Task<string?> ReceiveAsync(Socket socket)
        {
            byte[]? headerBytes = await ReceiveExactAsync(socket, 4);
            if (headerBytes == null) return null;

            int bodyLength = BitConverter.ToInt32(headerBytes, 0);
            if (bodyLength <= 0 || bodyLength > MAX_BODY)
            {
                Console.WriteLine($"[경고] 비정상 패킷 길이: {bodyLength}");
                return null;
            }

            byte[]? bodyBytes = await ReceiveExactAsync(socket, bodyLength);
            if (bodyBytes == null) return null;

            return Encoding.UTF8.GetString(bodyBytes);
        }

        private static async Task<byte[]?> ReceiveExactAsync(Socket socket, int count)
        {
            byte[] buffer = new byte[count];
            int received = 0;

            while (received < count)
            {
                int n = await socket.ReceiveAsync(
                    new ArraySegment<byte>(buffer, received, count - received),
                    SocketFlags.None);

                if (n == 0) return null;
                received += n;
            }

            return buffer;
        }
    }
}
