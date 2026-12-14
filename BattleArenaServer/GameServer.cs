using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using MazeShared;

namespace BattleArenaServer
{
    public class GameServer
    {
        public static GameServer Instance { get; private set; } = null!;

        private const string ROOM_CODE_CHARS = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        private const int ROOM_CODE_LENGTH = 6;

        private Socket? _listenSocket;
        private int _nextPlayerId;
        private readonly System.Diagnostics.Stopwatch _uptime = new System.Diagnostics.Stopwatch();
        private readonly Random _rng = new Random();

        private readonly ConcurrentDictionary<int, ClientSession> _sessions = new ConcurrentDictionary<int, ClientSession>();
        private readonly ConcurrentDictionary<string, int> _onlineNicknames = new ConcurrentDictionary<string, int>();
        private readonly ConcurrentDictionary<string, Room> _rooms = new ConcurrentDictionary<string, Room>();

        private readonly ConcurrentDictionary<int, int> _accounts = new ConcurrentDictionary<int, int>();
        private readonly ConcurrentDictionary<string, byte> _guestNicknames = new ConcurrentDictionary<string, byte>();

        public GameLoop  Loop  { get; private set; } = null!;
        public SaveQueue Saves { get; } = new SaveQueue();

        public GameServer()
        {
            Instance = this;
        }

        public async Task StartAsync()
        {
            PrintBanner();
            _uptime.Start();

            await Db.CheckAsync();
            _ = Saves.RunAsync();

            if (await RedisCache.ConnectAsync())
                await RankingCache.EnsureFilledAsync("서버 시작");
            RedisCache.Reconnected += () => _ = RankingCache.EnsureFilledAsync("재연결");

            if (await MongoStore.ConnectAsync())
                Console.WriteLine($"[Mongo] 판 로그 {await MatchLogRepository.CountAsync()}개");

            Console.WriteLine();

            _listenSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            _listenSocket.Bind(new IPEndPoint(IPAddress.Any, NetConfig.TCP_PORT));
            _listenSocket.Listen(100);
            Console.WriteLine($"[TCP] 포트 {NetConfig.TCP_PORT}번에서 접속을 기다립니다...");

            var udpServer = new UdpServer();
            await udpServer.StartAsync();

            Loop = new GameLoop(udpServer);
            _ = Loop.RunAsync();

            _ = StatsLoopAsync();
            _ = ConsoleCommandLoopAsync();

            while (true)
            {
                Socket clientSocket = await _listenSocket.AcceptAsync();
                clientSocket.NoDelay = true;

                int playerId = Interlocked.Increment(ref _nextPlayerId);
                var session = new ClientSession(clientSocket, playerId);
                _sessions.TryAdd(playerId, session);

                Console.WriteLine($"[현재 접속자] {_sessions.Count}명");
                _ = session.RunAsync();
            }
        }

        private async Task StatsLoopAsync()
        {
            while (true)
            {
                await Task.Delay(5000);
                if (Loop == null) continue;

                Console.WriteLine(
                    $"[통계] t={_uptime.Elapsed.TotalSeconds,5:F0}s | " +
                    $"접속 {_sessions.Count,3} | 방 {_rooms.Count,2} | " +
                    $"틱 {Loop.Tick,6} | 입력 {Loop.InputCount,6} | " +
                    $"거부 {Loop.RejectCount,4} | 폐기 {Loop.DropCount,4} | " +
                    $"저장 {Saves.Saved} 실패 {Saves.Failed} 대기 {Saves.Pending}");
            }
        }

        private async Task ConsoleCommandLoopAsync()
        {
            await Task.Yield();

            while (true)
            {
                string? line = await Task.Run(() => Console.ReadLine());
                if (line == null) return;

                string trimmed = line.Trim();
                if (trimmed.StartsWith("log "))
                {
                    await PrintRecentLogsAsync(trimmed.Substring(4).Trim());
                    continue;
                }
                if (trimmed.StartsWith("replay "))
                {
                    if (long.TryParse(trimmed.Substring(7).Trim(), out long id)) await PrintReplayAsync(id);
                    else Console.WriteLine("  사용법 : replay 판번호   (예 : replay 7)");
                    continue;
                }

                switch (trimmed.ToLower())
                {
                    case "rank":    await PrintRankingAsync();       break;
                    case "rankdb":  await PrintRankingFromDbAsync(); break;
                    case "rebuild": await RebuildRankingAsync();     break;

                    case "who":
                        foreach (var s in GetSessions())
                            Console.WriteLine($"  접속번호 {s.PlayerId,3} · DB id {s.DbPlayerId,4} · {s.Nickname} · 방 {s.Room?.Code ?? "-"}");
                        break;

                    case "rooms":
                        foreach (var r in _rooms.Values)
                            Console.WriteLine($"  방 {r.Code} · {r.State} · {r.Describe()}");
                        if (_rooms.IsEmpty) Console.WriteLine("  열린 방이 없습니다.");
                        break;

                    case "":
                        break;

                    default:
                        Console.WriteLine("  명령 : rank (Redis 랭킹) · rankdb (MySQL 랭킹) · rebuild (Redis 다시 채우기) · who (접속자) · rooms (방 목록)");
                        Console.WriteLine("         log 닉네임 (최근 판 5개 · MongoDB) · replay 판번호 (판 다시 보기 · MongoDB)");
                        break;
                }
            }
        }

        private static async Task PrintRecentLogsAsync(string nickname)
        {
            if (!MongoStore.IsAvailable) { Console.WriteLine("  MongoDB 가 연결되어 있지 않습니다."); return; }
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var logs = await MatchLogRepository.RecentByNicknameAsync(nickname, 5);
                Console.WriteLine($"  ── {nickname} 의 최근 판 {logs.Count}개 (MongoDB · {sw.Elapsed.TotalMilliseconds:0.0}ms) ──");
                foreach (var log in logs)
                {
                    var me = log.Players.Find(p => p.Nickname == nickname);
                    if (me == null) continue;
                    string result = log.Cleared ? "탈출 성공" : $"{log.StageReached}스테이지 종료";
                    Console.WriteLine($"  판번호 {log.MatchId,4} · 방 {log.RoomCode} · {log.EndedAt.ToLocalTime():MM-dd HH:mm} · {result} · " +
                                      $"{me.Score,3}점 · 코인 {me.Coins} · 사망 {me.Deaths} · 사건 {log.Events.Count}개");
                }
                if (logs.Count == 0) Console.WriteLine("  판 기록이 없습니다.");
            }
            catch (Exception ex) { Console.WriteLine($"  읽지 못했습니다 : {ex.GetType().Name}"); }
        }

        private static async Task PrintReplayAsync(long matchId)
        {
            if (!MongoStore.IsAvailable) { Console.WriteLine("  MongoDB 가 연결되어 있지 않습니다."); return; }
            try
            {
                MatchLog? log = await MatchLogRepository.FindByMatchIdAsync(matchId);
                if (log == null) { Console.WriteLine($"  판번호 {matchId} 의 로그가 없습니다."); return; }

                Console.WriteLine($"  ── 판번호 {log.MatchId} (방 {log.RoomCode}) · {log.StartedAt.ToLocalTime():HH:mm:ss} ~ {log.EndedAt.ToLocalTime():HH:mm:ss} ──");
                foreach (var e in log.Events)
                    Console.WriteLine($"  {e.T,6:0.0}s  [{e.Stage}] {DescribeEvent(e)}");
                Console.WriteLine("  결과 : " + string.Join(" · ", log.Players.ConvertAll(p => $"{p.Nickname} {p.Score}점 (코인 {p.Coins} · 사망 {p.Deaths})")));
            }
            catch (Exception ex) { Console.WriteLine($"  읽지 못했습니다 : {ex.GetType().Name}"); }
        }

        private static string DescribeEvent(LogEvent e) => e.Type switch
        {
            "stage_start" => "스테이지 시작",
            "coin"        => $"{e.Who} 코인 획득 ({e.X},{e.Y})",
            "death"       => $"{e.Who} 사망 ({e.X},{e.Y}) → 스테이지 처음부터",
            "door_open"   => "문 열림",
            "door_close"  => "문 닫힘",
            "stage_clear" => "★ 스테이지 클리어",
            "leave"       => $"{e.Who} 나감",
            _             => $"{e.Type} {e.Who}",
        };

        private static async Task PrintRankingAsync()
        {
            if (!RedisCache.IsAvailable)
            {
                Console.WriteLine("  Redis 가 연결되어 있지 않아 MySQL 에서 읽습니다.");
                await PrintRankingFromDbAsync();
                return;
            }

            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var top = await RankingCache.TopAsync(10);
                long total = await RankingCache.CountAsync();
                sw.Stop();

                Console.WriteLine($"  ── 랭킹 TOP 10 (Redis · {total}명 중 · {sw.Elapsed.TotalMilliseconds:0.0}ms) ──");
                foreach (var e in top)
                    Console.WriteLine($"  {e.Rank,2}위  {TextUtil.PadVisual(e.Nickname, 12)}{e.Score,4}점");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  Redis 에서 읽지 못했습니다 : {ex.Message}");
            }
        }

        private static async Task RebuildRankingAsync()
        {
            if (!RedisCache.IsAvailable || !Db.IsAvailable)
            {
                Console.WriteLine("  Redis 와 MySQL 이 둘 다 연결되어 있어야 합니다.");
                return;
            }
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                int n = await RankingCache.RebuildAsync();
                Console.WriteLine($"  [랭킹] MySQL 에서 {n}명을 다시 채웠습니다 ({sw.ElapsedMilliseconds}ms)");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  다시 채우지 못했습니다 : {ex.Message}");
            }
        }

        private static async Task PrintRankingFromDbAsync()
        {
            if (!Db.IsAvailable)
            {
                Console.WriteLine("  DB 없이 실행 중이라 랭킹이 없습니다.");
                return;
            }

            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var top = await RankingRepository.TopAsync(10);
                sw.Stop();

                Console.WriteLine($"  ── 랭킹 TOP 10 (MySQL · {sw.Elapsed.TotalMilliseconds:0.0}ms) ──");
                for (int i = 0; i < top.Count; i++)
                    Console.WriteLine($"  {i + 1,2}위  {TextUtil.PadVisual(top[i].Nickname, 12)}{top[i].BestScore,4}점  ({top[i].GamesPlayed}판)");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  랭킹을 읽지 못했습니다 : {ex.Message}");
            }
        }

        public void RemoveSession(int playerId)
        {
            _sessions.TryRemove(playerId, out _);
            Console.WriteLine($"[현재 접속자] {_sessions.Count}명");
        }

        public ClientSession? FindSession(int playerId)
        {
            _sessions.TryGetValue(playerId, out ClientSession? session);
            return session;
        }

        public bool TryClaimNickname(string nickname, int playerId)
        {
            return _onlineNicknames.TryAdd(nickname, playerId);
        }

        public bool TryClaimAccount(int dbPlayerId, int playerId) => _accounts.TryAdd(dbPlayerId, playerId);

        public void ReleaseAccount(int dbPlayerId, int playerId)
            => _accounts.TryRemove(new KeyValuePair<int, int>(dbPlayerId, playerId));

        public ClientSession? FindSessionByDbId(int dbPlayerId)
            => _accounts.TryGetValue(dbPlayerId, out int playerId) ? FindSession(playerId) : null;

        public bool RegisterGuest(string nickname) => _guestNicknames.TryAdd(nickname, 0);

        public bool GuestExists(string nickname) => _guestNicknames.ContainsKey(nickname);

        public List<ClientSession> GetSessions() => new List<ClientSession>(_sessions.Values);

        public void ReleaseNickname(string nickname, int playerId)
        {
            if (_onlineNicknames.TryGetValue(nickname, out int owner) && owner == playerId)
                _onlineNicknames.TryRemove(nickname, out _);
        }

        public IEnumerable<Room> Rooms => _rooms.Values;

        public Room CreateRoom(ClientSession host)
        {
            string code;
            do
            {
                var chars = new char[ROOM_CODE_LENGTH];
                for (int i = 0; i < chars.Length; i++)
                    chars[i] = ROOM_CODE_CHARS[_rng.Next(ROOM_CODE_CHARS.Length)];
                code = new string(chars);
            }
            while (_rooms.ContainsKey(code));

            var room = new Room(code, Loop);
            _rooms[code] = room;
            Console.WriteLine($"[방] {code} 생성 (방장 {host.Nickname})");
            room.Join(host);
            return room;
        }

        public Room? FindRoom(string code)
        {
            _rooms.TryGetValue(code.Trim().ToUpperInvariant(), out Room? room);
            return room;
        }

        public void RemoveRoom(Room room)
        {
            if (_rooms.TryRemove(room.Code, out _))
                Console.WriteLine($"[방] {room.Code} 닫힘");
        }

        private void PrintBanner()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("╔══════════════════════════════════════╗");
            Console.WriteLine("║   2인 협동 미로탈출 게임 서버          ║");
            Console.WriteLine("║   (배틀아레나 6~10주차 소스 기반)     ║");
            Console.WriteLine("╠══════════════════════════════════════╣");
            Console.WriteLine("║  TCP 7777 (로그인·방·이벤트)           ║");
            Console.WriteLine("║  UDP 7778 (조작·상태)                  ║");
            Console.WriteLine("╚══════════════════════════════════════╝");
            Console.ResetColor();
            Console.WriteLine();
        }

        public static async Task Main()
        {
            var server = new GameServer();

            try
            {
                await server.StartAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[서버 에러] {ex.Message}");
                if (!Console.IsInputRedirected)
                {
                    Console.WriteLine("아무 키나 누르면 종료합니다.");
                    Console.ReadKey();
                }
            }
        }
    }
}
