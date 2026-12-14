using System;
using System.Text;
using System.Threading.Tasks;
using MazeShared;
using Newtonsoft.Json.Linq;

namespace MazeClient
{
    public static class Program
    {
        private static Network _net = null!;
        private static string _nick = "";

        public static async Task Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            try { Console.Title = "2인 협동 미로탈출"; } catch { }

            string host = args.Length > 0 ? args[0] : "127.0.0.1";
            _net = new Network(host);

            while (!await _net.ConnectAsync())
            {
                Console.Clear();
                Header();
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"  서버({host}:{NetConfig.TCP_PORT})에 접속할 수 없습니다.");
                Console.ResetColor();
                Console.WriteLine("  서버를 먼저 실행했는지 확인하세요.");
                Console.WriteLine();
                Console.WriteLine("  엔터 : 다시 시도    Q : 종료");
                if (Console.ReadKey(true).Key == ConsoleKey.Q) return;
            }

            if (!await LoginAsync()) { _net.Close(); return; }
            await LobbyAsync();
            _net.Close();
        }

        private static void Header()
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("╔══════════════════════════════════════════╗");
            Console.WriteLine("║          2인 협동 미로탈출 게임            ║");
            Console.WriteLine("╚══════════════════════════════════════════╝");
            Console.ResetColor();
            Console.WriteLine();
        }

        public static async Task<JObject?> WaitPacketAsync(Func<JObject, bool> match, int timeoutMs = 6000)
        {
            DateTime until = DateTime.Now.AddMilliseconds(timeoutMs);
            while (DateTime.Now < until)
            {
                while (_net.Inbox.TryDequeue(out JObject? p))
                {
                    if (p.Value<int>("Type") == -1) return p;
                    if (match(p)) return p;
                }
                await Task.Delay(20);
            }
            return null;
        }

        private static bool IsResultOf(JObject p, int request)
        {
            return p.Value<int>("Type") == PacketType.RESULT && p.Value<int>("Request") == request;
        }

        private static async Task<bool> LoginAsync()
        {
            string notice = "";

            while (true)
            {
                Console.Clear();
                Header();
                if (notice.Length > 0)
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine("  " + notice);
                    Console.ResetColor();
                    Console.WriteLine();
                }

                Console.WriteLine("  1. 새 닉네임 등록");
                Console.WriteLine("  2. 등록한 닉네임으로 접속");
                Console.WriteLine("  Q. 종료");
                Console.WriteLine();
                Console.Write("  선택 > ");

                ConsoleKey key = Console.ReadKey(true).Key;
                if (key == ConsoleKey.Q) return false;
                if (key != ConsoleKey.D1 && key != ConsoleKey.D2 && key != ConsoleKey.NumPad1 && key != ConsoleKey.NumPad2) continue;
                bool register = key == ConsoleKey.D1 || key == ConsoleKey.NumPad1;

                Console.WriteLine(register ? "새 닉네임 등록" : "접속");
                Console.Write("  닉네임 (한글·영문·숫자 2~10자) : ");
                string nick = (Console.ReadLine() ?? "").Trim();
                if (nick.Length == 0) continue;

                await _net.SendAsync(new LoginPacket { Nickname = nick, Register = register });

                JObject? resp = await WaitPacketAsync(p =>
                    p.Value<int>("Type") == PacketType.WELCOME || IsResultOf(p, PacketType.LOGIN));

                if (resp == null) { notice = "서버 응답이 없습니다. 다시 시도하세요."; continue; }
                if (resp.Value<int>("Type") == -1) { Disconnected(); return false; }

                if (resp.Value<int>("Type") == PacketType.WELCOME)
                {
                    _nick = resp.Value<string>("Nickname") ?? nick;
                    return true;
                }

                notice = resp.Value<string>("Message") ?? "로그인 실패";
            }
        }

        private static async Task LobbyAsync()
        {
            string notice = $"{_nick}님, 환영합니다!";

            while (_net.Connected)
            {
                Console.CursorVisible = true;
                Console.Clear();
                Header();
                Console.WriteLine($"  로비  ·  {_nick}");
                Console.WriteLine();
                if (notice.Length > 0)
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine("  " + notice);
                    Console.ResetColor();
                    Console.WriteLine();
                }

                Console.WriteLine("  1. 방 만들기 (방 코드 발급)");
                Console.WriteLine("  2. 방 코드로 참가");
                Console.WriteLine("  3. 랭킹 보기");
                Console.WriteLine("  4. 내 기록 보기");
                Console.WriteLine("  Q. 종료");
                Console.WriteLine();
                Console.Write("  선택 > ");

                ConsoleKey key = Console.ReadKey(true).Key;
                notice = "";

                switch (key)
                {
                    case ConsoleKey.D1:
                    case ConsoleKey.NumPad1:
                    {
                        await _net.SendAsync(new SimpleRequestPacket { Type = PacketType.CREATE_ROOM });
                        JObject? resp = await WaitPacketAsync(p =>
                            p.Value<int>("Type") == PacketType.ROOM_INFO || IsResultOf(p, PacketType.CREATE_ROOM));
                        notice = await EnterRoomAsync(resp);
                        break;
                    }

                    case ConsoleKey.D2:
                    case ConsoleKey.NumPad2:
                    {
                        Console.WriteLine();
                        Console.Write("  방 코드 6자리 : ");
                        string code = (Console.ReadLine() ?? "").Trim().ToUpperInvariant();
                        if (code.Length == 0) break;

                        await _net.SendAsync(new JoinRoomPacket { Code = code });
                        JObject? resp = await WaitPacketAsync(p =>
                            p.Value<int>("Type") == PacketType.ROOM_INFO || IsResultOf(p, PacketType.JOIN_ROOM));
                        notice = await EnterRoomAsync(resp);
                        break;
                    }

                    case ConsoleKey.D3:
                    case ConsoleKey.NumPad3:
                        await ShowListAsync(PacketType.RANKING_REQ, PacketType.RANKING);
                        break;

                    case ConsoleKey.D4:
                    case ConsoleKey.NumPad4:
                        await ShowListAsync(PacketType.RECORD_REQ, PacketType.RECORD);
                        break;

                    case ConsoleKey.Q:
                        return;
                }
            }

            Disconnected();
        }

        private static async Task<string> EnterRoomAsync(JObject? resp)
        {
            if (resp == null) return "서버 응답이 없습니다.";
            int type = resp.Value<int>("Type");
            if (type == -1) return "서버와 연결이 끊겼습니다.";
            if (type != PacketType.ROOM_INFO) return resp.Value<string>("Message") ?? "방에 들어가지 못했습니다.";

            var screen = new GameScreen(_net, _nick);
            return await screen.RunAsync(resp);
        }

        private static async Task ShowListAsync(int request, int responseType)
        {
            await _net.SendAsync(new SimpleRequestPacket { Type = request });
            JObject? resp = await WaitPacketAsync(p => p.Value<int>("Type") == responseType || IsResultOf(p, request));

            Console.Clear();
            Header();

            if (resp == null || resp.Value<int>("Type") != responseType)
            {
                Console.WriteLine("  " + (resp?.Value<string>("Message") ?? "서버 응답이 없습니다."));
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine($"  {resp.Value<string>("Title")}");
                Console.ResetColor();
                Console.WriteLine();
                foreach (JToken line in resp["Lines"] ?? new JArray())
                    Console.WriteLine("  " + line.ToString());
            }

            Console.WriteLine();
            Console.WriteLine("  아무 키나 누르면 로비로 돌아갑니다.");
            Console.ReadKey(true);
        }

        private static void Disconnected()
        {
            Console.Clear();
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("  서버와 연결이 끊겼습니다.");
            Console.ResetColor();
            Console.WriteLine("  아무 키나 누르면 종료합니다.");
            Console.ReadKey(true);
        }
    }
}
