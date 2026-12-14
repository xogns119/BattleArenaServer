using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MazeShared;
using Newtonsoft.Json.Linq;

namespace MazeClient
{
    public class GameScreen
    {
        private struct Seg
        {
            public string Text;
            public ConsoleColor Color;
            public Seg(string t, ConsoleColor c) { Text = t; Color = c; }
        }

        private readonly Network _net;
        private readonly string _nick;

        private string   _roomCode = "";
        private string[] _roomPlayers = new string[0];
        private string   _roomMessage = "";

        private MazeMap? _map;
        private int      _stage;
        private int      _stageCount;
        private string   _stageName = "";

        private readonly List<(int id, string nick, int x, int y)> _players = new List<(int, string, int, int)>();
        private readonly Dictionary<int, (int x, int y)> _coins = new Dictionary<int, (int, int)>();
        private readonly HashSet<int> _takenCoins = new HashSet<int>();
        private readonly List<(int x, int y)> _enemies = new List<(int, int)>();
        private bool _doorOpen;
        private bool _frozen = true;
        private int  _epoch = -1;

        private int  _serverX, _serverY;
        private int  _predX, _predY;
        private int  _serverAck;
        private int  _lastAck = -1;
        private bool _predictOn = true;
        private int  _corrections;
        private readonly List<(int seq, int dx, int dy)> _pending = new List<(int, int, int)>();
        private DateTime _lastMoveAt = DateTime.MinValue;

        private string _board = "";
        private readonly List<(string text, ConsoleColor color)> _log = new List<(string, ConsoleColor)>();
        private string _banner = "";
        private ConsoleColor _bannerColor = ConsoleColor.White;
        private DateTime _bannerUntil = DateTime.MinValue;

        private bool _typing;
        private string? _exitMessage;

        public GameScreen(Network net, string nick)
        {
            _net  = net;
            _nick = nick;
        }

        public async Task<string> RunAsync(JObject roomInfo)
        {
            Handle(roomInfo);
            Console.CursorVisible = false;
            Console.Clear();

            while (_exitMessage == null)
            {
                while (_exitMessage == null && _net.Inbox.TryDequeue(out JObject? p)) Handle(p);
                if (_exitMessage != null) break;

                await ReadKeysAsync();
                ApplyUdpState();
                Render();
                await Task.Delay(30);
            }

            Console.CursorVisible = true;
            Console.Clear();
            return _exitMessage;
        }

        private void Handle(JObject p)
        {
            int type = p.Value<int>("Type");

            switch (type)
            {
                case -1:
                    _exitMessage = "서버와 연결이 끊겼습니다.";
                    break;

                case PacketType.ROOM_INFO:
                    _roomCode    = p.Value<string>("Code") ?? "";
                    _roomPlayers = p["Players"]?.ToObject<string[]>() ?? new string[0];
                    _roomMessage = p.Value<string>("Message") ?? "";
                    AddLog(_roomMessage, ConsoleColor.Gray);
                    break;

                case PacketType.STAGE_START:
                    _stage      = p.Value<int>("Stage");
                    _stageCount = p.Value<int>("StageCount");
                    _stageName  = p.Value<string>("Name") ?? "";
                    _map        = new MazeMap(p["Rows"]?.ToObject<string[]>() ?? new string[0]);
                    _pending.Clear();
                    _takenCoins.Clear();
                    _coins.Clear();
                    _enemies.Clear();
                    _doorOpen = false;
                    _frozen = true;
                    Console.Clear();
                    SetBanner($"{_stageName}  —  준비!", ConsoleColor.Cyan, p.Value<int>("FreezeMs"));
                    AddLog($"{_stageName} 시작. 둘 다 E(출구)에 서면 클리어!", ConsoleColor.Cyan);
                    break;

                case PacketType.COIN_TAKEN:
                {
                    int coinId = p.Value<int>("CoinId");
                    _takenCoins.Add(coinId);
                    _coins.Remove(coinId);
                    string who = p.Value<string>("Nickname") ?? "";
                    AddLog(who == _nick ? "코인 획득! +10점" : $"{who}님이 코인을 획득했습니다", ConsoleColor.Yellow);
                    break;
                }

                case PacketType.SCORE:
                    _board = p.Value<string>("Board") ?? "";
                    break;

                case PacketType.PLAYER_DIED:
                {
                    string who = p.Value<string>("Nickname") ?? "";
                    string reason = p.Value<string>("Reason") ?? "";
                    _pending.Clear();
                    _takenCoins.Clear();
                    SetBanner($"{(who == _nick ? "내가" : who + "님이")} 죽었습니다! 스테이지를 처음부터 다시 시작합니다",
                              ConsoleColor.Red, p.Value<int>("FreezeMs") + 600);
                    AddLog($"{who} : {reason} → 각자 랜덤 출발점에서 다시 시작", ConsoleColor.Red);
                    break;
                }

                case PacketType.STAGE_CLEAR:
                    _frozen = true;
                    SetBanner(p.Value<string>("Message") ?? "스테이지 클리어!", ConsoleColor.Green, 2500);
                    AddLog(p.Value<string>("Message") ?? "", ConsoleColor.Green);
                    break;

                case PacketType.GAME_OVER:
                    ShowResult(p);
                    _exitMessage = p.Value<bool>("Cleared") ? "탈출 성공! 결과가 저장되었습니다." : (p.Value<string>("Message") ?? "게임 종료");
                    break;

                case PacketType.CHAT_ECHO:
                    AddLog($"{p.Value<string>("Nickname")} : {p.Value<string>("Message")}", ConsoleColor.White);
                    break;

                case PacketType.RESULT:
                    if (p.Value<int>("Request") == PacketType.LEAVE_ROOM)
                        _exitMessage = p.Value<string>("Message") ?? "방에서 나왔습니다.";
                    else
                        AddLog(p.Value<string>("Message") ?? "", ConsoleColor.Yellow);
                    break;
            }
        }

        private async Task ReadKeysAsync()
        {
            int dx = 0, dy = 0;

            while (Console.KeyAvailable)
            {
                ConsoleKeyInfo key = Console.ReadKey(intercept: true);

                switch (key.Key)
                {
                    case ConsoleKey.W: case ConsoleKey.UpArrow:    dx = 0;  dy = -1; break;
                    case ConsoleKey.S: case ConsoleKey.DownArrow:  dx = 0;  dy = 1;  break;
                    case ConsoleKey.A: case ConsoleKey.LeftArrow:  dx = -1; dy = 0;  break;
                    case ConsoleKey.D: case ConsoleKey.RightArrow: dx = 1;  dy = 0;  break;

                    case ConsoleKey.C:
                        await ChatAsync();
                        return;

                    case ConsoleKey.P:
                        _predictOn = !_predictOn;
                        _corrections = 0;
                        if (!_predictOn) { _predX = _serverX; _predY = _serverY; }
                        break;

                    case ConsoleKey.Escape:
                        await _net.SendAsync(new SimpleRequestPacket { Type = PacketType.LEAVE_ROOM });
                        AddLog("방을 나가는 중...", ConsoleColor.Gray);
                        break;
                }
            }

            if (dx == 0 && dy == 0) return;
            if (_map == null || _frozen || !_net.UdpJoined) return;
            if ((DateTime.Now - _lastMoveAt).TotalMilliseconds < NetConfig.MOVE_COOLDOWN_MS) return;

            _lastMoveAt = DateTime.Now;
            int seq = await _net.SendMoveAsync(dx, dy);
            _pending.Add((seq, dx, dy));

            if (_predictOn) _map.Step(ref _predX, ref _predY, dx, dy, _doorOpen);
        }

        private async Task ChatAsync()
        {
            _typing = true;
            try
            {
                Console.CursorVisible = true;
                Console.Clear();
                Console.WriteLine();
                Console.WriteLine("  팀원에게 보낼 메시지를 입력하고 엔터 (그냥 엔터면 취소)");
                Console.WriteLine();
                Console.Write("  > ");
                string msg = Console.ReadLine() ?? "";
                if (!string.IsNullOrWhiteSpace(msg)) await _net.SendAsync(new ChatPacket { Message = msg });
            }
            finally
            {
                Console.CursorVisible = false;
                Console.Clear();
                _typing = false;
            }
        }

        private void ApplyUdpState()
        {
            string s = _net.LastState;
            if (!string.IsNullOrEmpty(s))
            {
                string[] parts = s.Split('|');
                if (parts.Length >= 5)
                {
                    int.TryParse(parts[1], out _serverAck);
                    int.TryParse(parts[2], out int epoch);
                    _doorOpen = parts[3] == "1";
                    _frozen   = parts[4] == "1";

                    _players.Clear();
                    for (int i = 5; i < parts.Length; i++)
                    {
                        string[] f = parts[i].Split(',');
                        if (f.Length < 4) continue;
                        if (!int.TryParse(f[0], out int id)) continue;
                        if (!int.TryParse(f[2], out int x))  continue;
                        if (!int.TryParse(f[3], out int y))  continue;
                        _players.Add((id, f[1], x, y));
                        if (id == _net.PlayerId) { _serverX = x; _serverY = y; }
                    }

                    if (epoch != _epoch)
                    {
                        _epoch = epoch;
                        _pending.Clear();
                        _predX = _serverX;
                        _predY = _serverY;
                        _lastAck = _serverAck;
                    }
                    else if (_serverAck != _lastAck)
                    {
                        _lastAck = _serverAck;
                        Reconcile();
                    }
                }
            }

            string o = _net.LastObjs;
            if (!string.IsNullOrEmpty(o))
            {
                _coins.Clear();
                _enemies.Clear();
                string[] parts = o.Split('|');
                for (int i = 1; i < parts.Length; i++)
                {
                    string[] f = parts[i].Split(',');
                    if (f.Length < 4) continue;
                    if (!int.TryParse(f[1], out int id)) continue;
                    if (!int.TryParse(f[2], out int x))  continue;
                    if (!int.TryParse(f[3], out int y))  continue;

                    if (f[0] == "c" && !_takenCoins.Contains(id)) _coins[id] = (x, y);
                    else if (f[0] == "e") _enemies.Add((x, y));
                }
            }
        }

        private void Reconcile()
        {
            _pending.RemoveAll(p => p.seq <= _serverAck);

            if (!_predictOn || _map == null)
            {
                _predX = _serverX;
                _predY = _serverY;
                return;
            }

            int beforeX = _predX, beforeY = _predY;
            _predX = _serverX;
            _predY = _serverY;

            foreach (var p in _pending) _map.Step(ref _predX, ref _predY, p.dx, p.dy, _doorOpen);

            if (_predX != beforeX || _predY != beforeY) _corrections++;
        }

        private void AddLog(string text, ConsoleColor color)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            _log.Add((text, color));
            while (_log.Count > 4) _log.RemoveAt(0);
        }

        private void SetBanner(string text, ConsoleColor color, int ms)
        {
            _banner = text;
            _bannerColor = color;
            _bannerUntil = DateTime.Now.AddMilliseconds(Math.Max(ms, 1200));
        }

        private void Render()
        {
            if (_typing) return;

            var lines = new List<List<Seg>>();

            string partner = _roomPlayers.FirstOrDefault(n => n != _nick) ?? "(대기 중)";
            lines.Add(Line(($"  방 코드 {_roomCode}", ConsoleColor.Cyan),
                           ($"   ·   나 {_nick} ", ConsoleColor.White), ("@", ConsoleColor.Green),
                           ($"   ·   팀원 {partner} ", ConsoleColor.White), ("&", ConsoleColor.Cyan)));

            if (_map == null)
            {
                lines.Add(Line(("", ConsoleColor.Gray)));
                lines.Add(Line(("  ┌──────────────────────────────┐", ConsoleColor.Cyan)));
                lines.Add(Line(($"  │   방 코드 :  {_roomCode,-6}            │", ConsoleColor.Cyan)));
                lines.Add(Line(("  └──────────────────────────────┘", ConsoleColor.Cyan)));
                lines.Add(Line(("", ConsoleColor.Gray)));
                lines.Add(Line(($"  {_roomMessage}", ConsoleColor.Yellow)));
                lines.Add(Line(($"  참가자 : {string.Join(", ", _roomPlayers)}  ({_roomPlayers.Length}/2)", ConsoleColor.White)));
                lines.Add(Line(("", ConsoleColor.Gray)));
                AppendLog(lines);
                lines.Add(Line(("  Esc 방 나가기   C 채팅", ConsoleColor.DarkGray)));
                Flush(lines);
                return;
            }

            lines.Add(Line(($"  {_stageName}  ({_stage}/{_stageCount})", ConsoleColor.Yellow),
                           ($"     문 : {(_doorOpen ? "열림" : "닫힘")}", _doorOpen ? ConsoleColor.Green : ConsoleColor.DarkYellow)));
            lines.Add(Line(("", ConsoleColor.Gray)));

            for (int y = 0; y < _map.Height; y++)
            {
                var row = new List<Seg> { new Seg("  ", ConsoleColor.Gray) };
                for (int x = 0; x < _map.Width; x++)
                {
                    var (ch, color) = Glyph(x, y);
                    if (row.Count > 0 && row[row.Count - 1].Color == color)
                        row[row.Count - 1] = new Seg(row[row.Count - 1].Text + ch, color);
                    else
                        row.Add(new Seg(ch.ToString(), color));
                }
                lines.Add(row);
            }

            lines.Add(Line(("", ConsoleColor.Gray)));

            var board = new List<Seg> { new Seg("  ", ConsoleColor.Gray) };
            foreach (string entry in _board.Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] f = entry.Split(',');
                if (f.Length < 5) continue;
                bool me = f[1] == _nick;
                board.Add(new Seg($"{(me ? "@" : "&")} {f[1]}  코인 {f[2]}  {f[3]}점  사망 {f[4]}     ",
                                  me ? ConsoleColor.Green : ConsoleColor.Cyan));
            }
            lines.Add(board);

            if (DateTime.Now < _bannerUntil)
                lines.Add(Line(($"  ▶ {_banner}", _bannerColor)));
            else if (_frozen)
                lines.Add(Line(("  ▶ 잠시 기다리세요...", ConsoleColor.DarkGray)));
            else
                lines.Add(Line((_map.Source.Length > 0 && string.Concat(_map.Source).Contains('S') ? "  ▶ 문(D)은 누군가 스위치(S)를 밟고 있는 동안만 열립니다. 둘 다 출구(E)로!" : "  ▶ 코인(o)을 모으고 둘 다 출구(E)에 서면 클리어!", ConsoleColor.Gray)));

            lines.Add(Line((_predictOn
                ? $"  예측 ON   확인 안 된 입력 {_pending.Count}개   보정 {_corrections}회   서버 확인 번호 {_serverAck}"
                : "  예측 OFF  서버 답을 기다립니다", ConsoleColor.DarkGray),
                (string.IsNullOrEmpty(_net.UdpError) ? "" : $"   [UDP] {_net.UdpError}", ConsoleColor.Red)));

            AppendLog(lines);
            lines.Add(Line(("  WASD/방향키 이동   C 채팅   P 예측 끄기/켜기   Esc 방 나가기", ConsoleColor.DarkGray)));

            Flush(lines);
        }

        private (char ch, ConsoleColor color) Glyph(int x, int y)
        {
            foreach (var p in _players)
            {
                int px = p.x, py = p.y;
                if (p.id == _net.PlayerId) { px = _predX; py = _predY; }
                if (px == x && py == y) return (p.id == _net.PlayerId ? '@' : '&', p.id == _net.PlayerId ? ConsoleColor.Green : ConsoleColor.Cyan);
            }

            if (_predictOn && (_serverX != _predX || _serverY != _predY) && _serverX == x && _serverY == y)
                return ('+', ConsoleColor.DarkGreen);

            foreach (var e in _enemies)
                if (e.x == x && e.y == y) return ('X', ConsoleColor.Magenta);

            foreach (var c in _coins.Values)
                if (c.x == x && c.y == y) return ('o', ConsoleColor.Yellow);

            switch (_map!.TileAt(x, y))
            {
                case MazeMap.WALL:   return ('#', ConsoleColor.DarkGray);
                case MazeMap.SPIKE:  return ('^', ConsoleColor.Red);
                case MazeMap.EXIT:   return ('E', ConsoleColor.Green);
                case MazeMap.SWITCH: return ('S', _doorOpen ? ConsoleColor.Cyan : ConsoleColor.Blue);
                case MazeMap.DOOR:   return _doorOpen ? ('.', ConsoleColor.DarkYellow) : ('D', ConsoleColor.Yellow);
                default:             return (' ', ConsoleColor.Gray);
            }
        }

        private void AppendLog(List<List<Seg>> lines)
        {
            lines.Add(Line(("  ── 알림 ──", ConsoleColor.DarkGray)));
            for (int i = 0; i < 4; i++)
                lines.Add(i < _log.Count ? Line(("  " + _log[i].text, _log[i].color)) : Line(("", ConsoleColor.Gray)));
        }

        private static List<Seg> Line(params (string text, ConsoleColor color)[] parts)
        {
            return parts.Select(p => new Seg(p.text, p.color)).ToList();
        }

        private static void Flush(List<List<Seg>> lines)
        {
            try
            {
                int width = Math.Max(60, Console.WindowWidth - 1);
                Console.SetCursorPosition(0, 0);

                for (int i = 0; i < lines.Count; i++)
                {
                    int used = 0;
                    foreach (Seg seg in lines[i])
                    {
                        var sb = new StringBuilder();
                        foreach (char c in seg.Text)
                        {
                            int w = TextUtil.VisualWidth(c);
                            if (used + w > width) break;
                            sb.Append(c);
                            used += w;
                        }
                        Console.ForegroundColor = seg.Color;
                        Console.Write(sb.ToString());
                    }

                    Console.ResetColor();
                    Console.Write(new string(' ', Math.Max(0, width - used)));
                    if (i < lines.Count - 1) Console.WriteLine();
                }
            }
            catch
            {
            }
        }

        private void ShowResult(JObject p)
        {
            Console.ResetColor();
            Console.Clear();
            bool cleared = p.Value<bool>("Cleared");

            Console.ForegroundColor = cleared ? ConsoleColor.Green : ConsoleColor.Yellow;
            Console.WriteLine();
            Console.WriteLine(cleared ? "  ★ 탈출 성공! ★" : "  게임 종료");
            Console.ResetColor();
            Console.WriteLine();
            Console.WriteLine("  " + (p.Value<string>("Message") ?? ""));
            Console.WriteLine();
            Console.WriteLine("  닉네임        코인    점수    사망");
            Console.WriteLine("  ─────────────────────────────────");

            foreach (string entry in (p.Value<string>("Board") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] f = entry.Split(',');
                if (f.Length < 5) continue;
                Console.ForegroundColor = f[1] == _nick ? ConsoleColor.Green : ConsoleColor.Cyan;
                Console.WriteLine($"  {TextUtil.PadVisual(f[1], 12)}  {f[2],4}    {f[3],4}    {f[4],4}");
            }

            Console.ResetColor();
            Console.WriteLine();
            Console.WriteLine("  점수는 클리어한 스테이지의 코인만 인정됩니다 (코인 1개 = 10점).");
            Console.WriteLine("  결과는 MySQL(전적) · Redis(랭킹) · MongoDB(플레이 로그)에 저장됩니다.");
            Console.WriteLine();
            Console.WriteLine("  엔터를 누르면 로비로 돌아갑니다.");

            while (Console.KeyAvailable) Console.ReadKey(true);
            while (Console.ReadKey(true).Key != ConsoleKey.Enter) { }
        }
    }
}
