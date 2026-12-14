using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MazeShared;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BattleArenaServer
{
    public class ClientSession
    {
        private static readonly Regex NicknameRule = new Regex("^[가-힣A-Za-z0-9_]{2,10}$");

        public int    PlayerId { get; }
        public int    DbPlayerId { get; private set; }
        public string Nickname { get; private set; } = "Unknown";
        public bool   LoggedIn { get; private set; }
        public int    Token    { get; private set; }
        public IPAddress? RemoteAddress { get; }

        public EndPoint? UdpEndPoint { get; set; }
        public int  LastSeq      { get; set; }
        public int  AckSeq       { get; set; }
        public long NextStepTick { get; set; }

        public Room? Room       { get; set; }
        public int   X          { get; set; }
        public int   Y          { get; set; }
        public int   StageCoins { get; set; }
        public int   TotalCoins { get; set; }
        public int   Deaths     { get; set; }

        public int Points => (TotalCoins + StageCoins) * Room.COIN_POINTS;

        private readonly Socket _socket;
        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);
        private volatile bool _isConnected = true;

        public ClientSession(Socket socket, int playerId)
        {
            _socket  = socket;
            PlayerId = playerId;
            RemoteAddress = (socket.RemoteEndPoint as IPEndPoint)?.Address;
        }

        public async Task RunAsync()
        {
            Console.WriteLine($"[접속] ID:{PlayerId}  {_socket.RemoteEndPoint}");

            try
            {
                while (_isConnected)
                {
                    string? json = await PacketHelper.ReceiveAsync(_socket);
                    if (json == null) break;

                    await HandlePacketAsync(json);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[에러] ID:{PlayerId}  {ex.Message}");
            }
            finally
            {
                Disconnect();
            }
        }

        private async Task HandlePacketAsync(string json)
        {
            JObject packet;
            int type;
            try
            {
                packet = JObject.Parse(json);
                JToken? typeToken = packet["Type"];
                if (typeToken == null || typeToken.Type != JTokenType.Integer)
                {
                    Console.WriteLine($"[경고] ID:{PlayerId}  Type 없는 패킷 무시");
                    return;
                }
                type = typeToken.Value<int>();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[경고] ID:{PlayerId}  해석할 수 없는 패킷 무시 : {ex.GetType().Name}");
                return;
            }

            if (type != PacketType.LOGIN && !LoggedIn)
            {
                await SendResultAsync(type, false, "먼저 로그인하세요.");
                return;
            }

            try
            {
                switch (type)
                {
                    case PacketType.LOGIN:       await HandleLoginAsync(packet.ToObject<LoginPacket>()); break;
                    case PacketType.CHAT:        HandleChat(packet.ToObject<ChatPacket>());              break;
                    case PacketType.CREATE_ROOM: HandleCreateRoom();                                     break;
                    case PacketType.JOIN_ROOM:   HandleJoinRoom(packet.ToObject<JoinRoomPacket>());      break;
                    case PacketType.LEAVE_ROOM:  HandleLeaveRoom();                                      break;
                    case PacketType.RANKING_REQ: await HandleRankingAsync();                             break;
                    case PacketType.RECORD_REQ:  await HandleRecordAsync();                              break;
                    default:
                        Console.WriteLine($"[경고] ID:{PlayerId}  모르는 패킷 타입: {type}");
                        break;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[에러] ID:{PlayerId}  패킷 {type} 처리 실패 : {ex.Message}");
                await SendResultAsync(type, false, "서버에서 처리하지 못했습니다. 잠시 후 다시 시도하세요.");
            }
        }

        private async Task HandleLoginAsync(LoginPacket? login)
        {
            if (login == null) return;

            if (LoggedIn)
            {
                await SendResultAsync(PacketType.LOGIN, false, "이미 로그인했습니다.");
                return;
            }

            string nick = (login.Nickname ?? "").Trim();
            if (!NicknameRule.IsMatch(nick))
            {
                await SendResultAsync(PacketType.LOGIN, false, "닉네임은 한글·영문·숫자·_ 2~10글자입니다.");
                return;
            }

            string greeting;
            int dbId = 0;

            if (Db.IsAvailable)
            {
                PlayerRecord? player = login.Register
                    ? await PlayerRepository.RegisterAsync(nick)
                    : await PlayerRepository.LoginAsync(nick);

                if (player == null)
                {
                    await SendResultAsync(PacketType.LOGIN, false, login.Register
                        ? $"'{nick}' 은(는) 이미 등록된 닉네임입니다."
                        : $"'{nick}' 은(는) 등록되지 않은 닉네임입니다. 먼저 등록하세요.");
                    return;
                }

                if (!GameServer.Instance.TryClaimAccount(player.Id, PlayerId))
                {
                    Console.WriteLine($"[로그인] 거부 — {player.Nickname} 은(는) 이미 접속 중");
                    await SendResultAsync(PacketType.LOGIN, false, $"'{player.Nickname}' 은(는) 지금 접속 중인 닉네임입니다.");
                    return;
                }

                dbId = player.Id;
                nick = player.Nickname;

                greeting = player.GamesPlayed == 0
                    ? $"{nick}님, {(login.Register ? "등록을 마쳤습니다" : "처음 오셨네요")}! 환영합니다."
                    : $"{nick}님, 다시 오셨네요! 최고 {player.BestScore}점 · {player.GamesPlayed}판 · 탈출 {player.GamesCleared}번";
                greeting += await RankTextAsync(nick);
                greeting += await LastMatchTextAsync(nick);
            }
            else
            {
                bool ok = login.Register ? GameServer.Instance.RegisterGuest(nick) : GameServer.Instance.GuestExists(nick);
                if (!ok)
                {
                    await SendResultAsync(PacketType.LOGIN, false, login.Register
                        ? $"'{nick}' 은(는) 이미 등록된 닉네임입니다."
                        : $"'{nick}' 은(는) 등록되지 않은 닉네임입니다. 먼저 등록하세요.");
                    return;
                }
                greeting = $"{nick}님, 환영합니다. (DB 없이 실행 중 — 결과는 저장되지 않습니다)";
            }

            if (!GameServer.Instance.TryClaimNickname(nick, PlayerId))
            {
                if (dbId != 0) GameServer.Instance.ReleaseAccount(dbId, PlayerId);
                await SendResultAsync(PacketType.LOGIN, false, $"'{nick}' 은(는) 지금 접속 중인 닉네임입니다.");
                return;
            }

            DbPlayerId = dbId;
            Nickname   = nick;
            Token      = Random.Shared.Next(100000, int.MaxValue);
            LoggedIn   = true;

            Console.WriteLine($"[로그인] {Nickname} (접속번호 {PlayerId} · DB id {DbPlayerId})");

            await SendAsync(new WelcomePacket
            {
                PlayerId = PlayerId,
                Token    = Token,
                Nickname = Nickname,
                Message  = greeting,
            });
        }

        private static async Task<string> RankTextAsync(string nick)
        {
            try
            {
                if (RedisCache.IsAvailable)
                {
                    int? rank = await RankingCache.RankOfAsync(nick);
                    if (rank != null) return $" · 전체 {rank}위";
                }
            }
            catch { }
            return "";
        }

        private static async Task<string> LastMatchTextAsync(string nick)
        {
            if (!MongoStore.IsAvailable) return "";
            try
            {
                var logs = await MatchLogRepository.RecentByNicknameAsync(nick, 1);
                if (logs.Count == 0) return "";

                LogPlayer? me = logs[0].Players.Find(p => p.Nickname == nick);
                if (me == null) return "";

                string result = logs[0].Cleared ? "탈출 성공" : $"{logs[0].StageReached}스테이지에서 종료";
                return $" · 지난 판 {result} ({me.Score}점 · 사망 {me.Deaths})";
            }
            catch
            {
                return "";
            }
        }

        private void HandleChat(ChatPacket? chat)
        {
            if (chat == null || string.IsNullOrWhiteSpace(chat.Message)) return;

            string msg = chat.Message.Length > 60 ? chat.Message.Substring(0, 60) : chat.Message;
            GameServer.Instance.Loop.Post(() => Room?.SendToAll(new ChatEchoPacket { Nickname = Nickname, Message = msg }));
        }

        private void HandleCreateRoom()
        {
            GameServer.Instance.Loop.Post(() =>
            {
                if (Room != null)
                {
                    _ = SendResultAsync(PacketType.CREATE_ROOM, false, "이미 방에 들어가 있습니다.");
                    return;
                }
                GameServer.Instance.CreateRoom(this);
            });
        }

        private void HandleJoinRoom(JoinRoomPacket? join)
        {
            string code = (join?.Code ?? "").Trim().ToUpperInvariant();

            GameServer.Instance.Loop.Post(() =>
            {
                if (Room != null)
                {
                    _ = SendResultAsync(PacketType.JOIN_ROOM, false, "이미 방에 들어가 있습니다.");
                    return;
                }

                Room? room = GameServer.Instance.FindRoom(code);
                if (room == null)
                {
                    _ = SendResultAsync(PacketType.JOIN_ROOM, false, $"'{code}' 코드의 방이 없습니다.");
                    return;
                }

                string? error = room.Join(this);
                if (error != null) _ = SendResultAsync(PacketType.JOIN_ROOM, false, error);
            });
        }

        private void HandleLeaveRoom()
        {
            GameServer.Instance.Loop.Post(() =>
            {
                if (Room == null)
                {
                    _ = SendResultAsync(PacketType.LEAVE_ROOM, true, "로비로 돌아왔습니다.");
                    return;
                }
                Room.Leave(this, "방을 나감");
                _ = SendResultAsync(PacketType.LEAVE_ROOM, true, "방에서 나왔습니다.");
            });
        }

        private async Task HandleRankingAsync()
        {
            var lines = new List<string>();
            string source;

            if (RedisCache.IsAvailable)
            {
                var top = await RankingCache.TopAsync(10);
                foreach (var e in top)
                    lines.Add($"{e.Rank,2}위  {TextUtil.PadVisual(e.Nickname, 12)}{e.Score,5}점{(e.Nickname == Nickname ? "  ← 나" : "")}");

                int? myRank = await RankingCache.RankOfAsync(Nickname);
                lines.Add("");
                lines.Add(myRank.HasValue ? $"내 순위 : {myRank.Value}위 / {await RankingCache.CountAsync()}명" : "내 순위 : 기록 없음");
                source = $"(Redis Sorted Set '{RankingCache.KEY}' 에서 조회)";
            }
            else if (Db.IsAvailable)
            {
                var top = await RankingRepository.TopAsync(10);
                for (int i = 0; i < top.Count; i++)
                    lines.Add($"{i + 1,2}위  {TextUtil.PadVisual(top[i].Nickname, 12)}{top[i].BestScore,5}점  ({top[i].GamesPlayed}판){(top[i].Nickname == Nickname ? "  ← 나" : "")}");
                source = "(Redis 미연결 — MySQL players 테이블에서 조회)";
            }
            else
            {
                source = "DB 없이 실행 중이라 랭킹이 없습니다.";
            }

            if (lines.Count == 0) lines.Add("아직 기록이 없습니다. 첫 번째 주인공이 되어 보세요!");
            lines.Add(source);

            await SendAsync(new ListPacket { Type = PacketType.RANKING, Title = "최고 점수 TOP 10", Lines = lines.ToArray() });
        }

        private async Task HandleRecordAsync()
        {
            var lines = new List<string>();

            if (Db.IsAvailable)
            {
                PlayerRecord? me = await PlayerRepository.FindByNicknameAsync(Nickname);
                if (me != null)
                    lines.Add($"플레이 {me.GamesPlayed}판 · 탈출 {me.GamesCleared}번 · 최고 {me.BestScore}점 · 누적 코인 {me.TotalCoins}개   (MySQL)");
            }
            else
            {
                lines.Add("DB 없이 실행 중이라 전적이 없습니다.");
            }

            lines.Add("");
            lines.Add("최근 판 5개 (MongoDB match_logs)");

            if (!MongoStore.IsAvailable)
            {
                lines.Add("  MongoDB 가 연결되어 있지 않아 판 로그가 없습니다.");
            }
            else
            {
                var logs = await MatchLogRepository.RecentByNicknameAsync(Nickname, 5);
                if (logs.Count == 0) lines.Add("  아직 기록이 없습니다.");

                foreach (var log in logs)
                {
                    LogPlayer? me = log.Players.Find(p => p.Nickname == Nickname);
                    if (me == null) continue;
                    string partner = log.Players.Find(p => p.Nickname != Nickname)?.Nickname ?? "-";
                    string result = log.Cleared ? "탈출 성공" : $"{log.StageReached}스테이지 종료";
                    int seconds = (int)(log.EndedAt - log.StartedAt).TotalSeconds;
                    int deaths = log.Events.FindAll(e => e.Type == "death").Count;

                    lines.Add($"  판번호 {log.MatchId,3}  {log.EndedAt.ToLocalTime():MM-dd HH:mm}  {TextUtil.PadVisual(result, 14)}" +
                              $"{me.Score,4}점  코인 {me.Coins,2}  파트너 {partner}  ({seconds}초 · 팀 사망 {deaths}번 · 사건 {log.Events.Count}개)");
                }
            }

            await SendAsync(new ListPacket { Type = PacketType.RECORD, Title = $"{Nickname} 님의 기록", Lines = lines.ToArray() });
        }

        public Task SendResultAsync(int request, bool ok, string message)
        {
            return SendAsync(new ResultPacket { Request = request, Ok = ok, Message = message });
        }

        public async Task SendAsync(object packet)
        {
            if (!_isConnected) return;

            try
            {
                await PacketHelper.SendAsync(_socket, packet, _sendLock);
            }
            catch
            {
                Disconnect();
            }
        }

        public void Disconnect()
        {
            if (!_isConnected) return;
            _isConnected = false;

            Console.WriteLine($"[퇴장] {Nickname} (ID:{PlayerId})");

            try
            {
                _socket.Shutdown(SocketShutdown.Both);
                _socket.Close();
            }
            catch { }

            if (LoggedIn) GameServer.Instance.ReleaseNickname(Nickname, PlayerId);
            if (DbPlayerId != 0) GameServer.Instance.ReleaseAccount(DbPlayerId, PlayerId);
            GameServer.Instance.Loop?.Post(() => Room?.Leave(this, "연결 끊김"));
            GameServer.Instance.RemoveSession(PlayerId);
        }
    }
}
