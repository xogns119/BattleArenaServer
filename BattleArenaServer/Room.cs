using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MazeShared;

namespace BattleArenaServer
{
    public enum RoomState
    {
        Waiting,
        Playing,
        Finished,
    }

    public class Enemy
    {
        public int X, Y, Dx, Dy;
    }

    public class Room
    {
        public const int MAX_PLAYERS        = 2;
        public const int COIN_POINTS        = 10;
        public const int START_FREEZE_TICKS = 90;
        public const int DEATH_FREEZE_TICKS = 45;
        public const int CLEAR_DELAY_TICKS  = 75;
        public const int ENEMY_STEP_TICKS   = 9;

        public string    Code  { get; }
        public RoomState State { get; private set; } = RoomState.Waiting;

        private readonly GameLoop _loop;
        private readonly List<ClientSession> _players = new List<ClientSession>();
        private readonly Random _rng = new Random();
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly List<RoundEvent> _events = new List<RoundEvent>();
        private DateTime _startedAt;

        private MazeMap? _map;
        private int  _stageIndex;
        private readonly Dictionary<int, Cell> _coins = new Dictionary<int, Cell>();
        private readonly List<Enemy> _enemies = new List<Enemy>();
        private bool _doorOpen;
        private long _freezeUntil;
        private long _nextStageAt = -1;
        private int  _epoch;

        public Room(string code, GameLoop loop)
        {
            Code  = code;
            _loop = loop;
        }

        public string Describe() => string.Join(", ", _players.Select(p => p.Nickname)) + (State == RoomState.Playing ? $" · {_stageIndex + 1}스테이지" : "");

        public bool AcceptsMoves(long tick) => State == RoomState.Playing && tick >= _freezeUntil && _nextStageAt < 0;

        public string? Join(ClientSession s)
        {
            if (State != RoomState.Waiting) return "이미 게임이 시작된 방입니다.";
            if (_players.Count >= MAX_PLAYERS) return "방이 가득 찼습니다.";

            _players.Add(s);
            s.Room = this;
            s.StageCoins = 0;
            s.TotalCoins = 0;
            s.Deaths = 0;

            Console.WriteLine($"[방] {Code} 입장 : {s.Nickname} ({_players.Count}/{MAX_PLAYERS})");

            SendToAll(new RoomInfoPacket
            {
                Code    = Code,
                Players = _players.Select(p => p.Nickname).ToArray(),
                Message = _players.Count < MAX_PLAYERS
                    ? $"방 코드 {Code} 를 팀원에게 알려주세요. 팀원을 기다리는 중..."
                    : "두 명이 모였습니다. 곧 시작합니다!",
            });

            if (_players.Count == MAX_PLAYERS) StartGame();
            return null;
        }

        public void Leave(ClientSession s, string reason)
        {
            if (!_players.Contains(s)) return;

            if (State == RoomState.Playing)
            {
                AddEvent("leave", s);
                Finish(false, $"{s.Nickname}님이 나가서 게임이 끝났습니다. ({reason})");
                return;
            }

            _players.Remove(s);
            s.Room = null;
            _loop.ClearInputs(s);

            if (_players.Count == 0)
            {
                GameServer.Instance.RemoveRoom(this);
                return;
            }

            SendToAll(new RoomInfoPacket
            {
                Code    = Code,
                Players = _players.Select(p => p.Nickname).ToArray(),
                Message = $"{s.Nickname}님이 나갔습니다. 방 코드 {Code} 로 다시 기다리는 중...",
            });
        }

        private void StartGame()
        {
            State = RoomState.Playing;
            _clock.Restart();
            _startedAt = DateTime.Now;
            Console.WriteLine($"[방] {Code} 게임 시작 : {string.Join(", ", _players.Select(p => p.Nickname))}");
            LoadStage(0, GameServer.Instance.Loop.Tick);
        }

        private void LoadStage(int index, long tick)
        {
            _stageIndex = index;
            _map = new MazeMap(Stages.Maps[index]);
            _nextStageAt = -1;

            foreach (var p in _players) p.StageCoins = 0;
            ResetStageObjects();
            ResetPositions();
            _freezeUntil = tick + START_FREEZE_TICKS;

            AddEvent("stage_start", null);

            SendToAll(new StageStartPacket
            {
                Stage      = index + 1,
                StageCount = Stages.Count,
                Name       = Stages.Names[index],
                Rows       = Stages.Maps[index],
                FreezeMs   = START_FREEZE_TICKS * NetConfig.TICK_MS,
            });
            SendScore();
        }

        private void ResetStageObjects()
        {
            _coins.Clear();
            int id = (_stageIndex + 1) * 100;
            foreach (Cell c in _map!.Coins) _coins[id++] = c;

            _enemies.Clear();
            foreach (EnemySpawn e in _map.Enemies)
                _enemies.Add(new Enemy { X = e.X, Y = e.Y, Dx = e.Dx, Dy = e.Dy });

            _doorOpen = false;
        }

        private void ResetPositions()
        {
            for (int i = 0; i < _players.Count; i++)
            {
                List<Cell> starts = i == 0 ? _map!.StartsA : _map!.StartsB;
                Cell c = starts[_rng.Next(starts.Count)];

                ClientSession p = _players[i];
                p.X = c.X;
                p.Y = c.Y;
                p.NextStepTick = 0;
                _loop.ClearInputs(p);
            }
            _epoch++;
        }

        public void Update(long tick)
        {
            if (State != RoomState.Playing || _map == null) return;

            if (_nextStageAt >= 0)
            {
                if (tick >= _nextStageAt)
                {
                    if (_stageIndex + 1 < Stages.Count) LoadStage(_stageIndex + 1, tick);
                    else Finish(true, "축하합니다! 모든 스테이지를 탈출했습니다!");
                }
                return;
            }

            if (tick < _freezeUntil) return;

            foreach (ClientSession p in _players)
            {
                if (tick < p.NextStepTick) continue;
                if (!_loop.TryTakeInput(p, out InputCommand cmd)) continue;

                p.NextStepTick = tick + NetConfig.STEP_TICKS;
                p.AckSeq = cmd.Seq;

                int x = p.X, y = p.Y;
                if (!_map.Step(ref x, ref y, cmd.Dx, cmd.Dy, _doorOpen)) continue;
                p.X = x;
                p.Y = y;

                if (CheckPlayerTile(p, tick)) return;
            }

            UpdateDoor();

            if (tick % ENEMY_STEP_TICKS == 0)
            {
                foreach (Enemy e in _enemies) MoveEnemy(e);

                foreach (ClientSession p in _players)
                {
                    if (_enemies.Any(e => e.X == p.X && e.Y == p.Y))
                    {
                        Kill(p, "순찰 장애물에 부딪혔습니다", tick);
                        return;
                    }
                }
            }

            if (_players.Count == MAX_PLAYERS && _players.All(p => _map.TileAt(p.X, p.Y) == MazeMap.EXIT))
                ClearStage(tick);
        }

        private bool CheckPlayerTile(ClientSession p, long tick)
        {
            char tile = _map!.TileAt(p.X, p.Y);

            if (tile == MazeMap.SPIKE)
            {
                Kill(p, "가시 함정을 밟았습니다", tick);
                return true;
            }

            if (_enemies.Any(e => e.X == p.X && e.Y == p.Y))
            {
                Kill(p, "순찰 장애물에 부딪혔습니다", tick);
                return true;
            }

            int coinId = -1;
            foreach (var pair in _coins)
            {
                if (pair.Value.X == p.X && pair.Value.Y == p.Y) { coinId = pair.Key; break; }
            }

            if (coinId >= 0)
            {
                _coins.Remove(coinId);
                p.StageCoins++;
                AddEvent("coin", p);

                SendToAll(new CoinTakenPacket { CoinId = coinId, PlayerId = p.PlayerId, Nickname = p.Nickname });
                SendScore();
            }

            return false;
        }

        private void UpdateDoor()
        {
            bool onSwitch = _players.Any(p => _map!.TileAt(p.X, p.Y) == MazeMap.SWITCH);
            bool inDoorway = _players.Any(p => _map!.TileAt(p.X, p.Y) == MazeMap.DOOR);
            bool open = onSwitch || (_doorOpen && inDoorway);

            if (open != _doorOpen)
            {
                _doorOpen = open;
                AddEvent(open ? "door_open" : "door_close", null);
            }
        }

        private void MoveEnemy(Enemy e)
        {
            int nx = e.X + e.Dx, ny = e.Y + e.Dy;
            if (!_map!.EnemyCanEnter(nx, ny))
            {
                e.Dx = -e.Dx;
                e.Dy = -e.Dy;
                nx = e.X + e.Dx;
                ny = e.Y + e.Dy;
                if (!_map.EnemyCanEnter(nx, ny)) return;
            }
            e.X = nx;
            e.Y = ny;
        }

        private void Kill(ClientSession p, string reason, long tick)
        {
            p.Deaths++;
            AddEvent("death", p);
            Console.WriteLine($"[방] {Code} {p.Nickname} 사망 ({reason}) → 스테이지 {_stageIndex + 1} 처음부터");

            SendToAll(new PlayerDiedPacket
            {
                PlayerId = p.PlayerId,
                Nickname = p.Nickname,
                Reason   = reason,
                FreezeMs = DEATH_FREEZE_TICKS * NetConfig.TICK_MS,
            });

            foreach (var q in _players) q.StageCoins = 0;
            ResetStageObjects();
            ResetPositions();
            _freezeUntil = tick + DEATH_FREEZE_TICKS;
            SendScore();
        }

        private void ClearStage(long tick)
        {
            foreach (var p in _players)
            {
                p.TotalCoins += p.StageCoins;
                p.StageCoins = 0;
                _loop.ClearInputs(p);
            }

            AddEvent("stage_clear", null);
            Console.WriteLine($"[방] {Code} 스테이지 {_stageIndex + 1} 클리어");

            bool last = _stageIndex + 1 >= Stages.Count;
            SendToAll(new StageClearPacket
            {
                Stage   = _stageIndex + 1,
                Message = last ? "마지막 스테이지 탈출!" : $"스테이지 {_stageIndex + 1} 클리어! 다음 스테이지로 이동합니다",
            });
            SendScore();

            _nextStageAt = tick + CLEAR_DELAY_TICKS;
        }

        private void Finish(bool cleared, string message)
        {
            if (State == RoomState.Finished) return;
            State = RoomState.Finished;
            _clock.Stop();

            var record = new MatchRecord
            {
                RoomCode     = Code,
                StartedAt    = _startedAt,
                EndedAt      = DateTime.Now,
                Cleared      = cleared,
                StageReached = _stageIndex + 1,
                EndReason    = cleared ? "clear" : message.Length > 50 ? message.Substring(0, 50) : message,
                Events       = new List<RoundEvent>(_events),
            };

            var board = new StringBuilder();
            foreach (var p in _players)
            {
                int score = p.TotalCoins * COIN_POINTS;

                if (p.DbPlayerId != 0)
                    record.Entries.Add(new MatchEntry { PlayerId = p.DbPlayerId, Nickname = p.Nickname, Score = score, Coins = p.TotalCoins, Deaths = p.Deaths });

                if (board.Length > 0) board.Append('|');
                board.Append($"{p.PlayerId},{p.Nickname},{p.TotalCoins},{score},{p.Deaths}");
            }

            if (record.Entries.Count > 0)
            {
                GameServer.Instance.Saves.Enqueue(record);
                Console.WriteLine($"[방] {Code} 게임 종료 (탈출 {cleared}) → 저장 큐에 넣음");
            }
            else
            {
                Console.WriteLine($"[방] {Code} 게임 종료 (탈출 {cleared}) → DB 없이 실행 중이라 저장하지 않음");
            }

            SendToAll(new GameOverPacket { Cleared = cleared, Board = board.ToString(), Message = message });

            foreach (var p in _players)
            {
                p.Room = null;
                _loop.ClearInputs(p);
            }
            _players.Clear();
            GameServer.Instance.RemoveRoom(this);
        }

        private void AddEvent(string kind, ClientSession? who)
        {
            _events.Add(new RoundEvent
            {
                T     = Math.Round(_clock.Elapsed.TotalSeconds, 1),
                Stage = _stageIndex + 1,
                Type  = kind,
                Who   = who?.Nickname ?? "",
                X     = who?.X,
                Y     = who?.Y,
            });
        }

        private void SendScore()
        {
            var sb = new StringBuilder();
            foreach (var p in _players)
            {
                if (sb.Length > 0) sb.Append('|');
                sb.Append($"{p.PlayerId},{p.Nickname},{p.TotalCoins + p.StageCoins},{p.Points},{p.Deaths}");
            }
            SendToAll(new ScorePacket { Board = sb.ToString() });
        }

        public void SendToAll(object packet)
        {
            foreach (var p in _players) _ = p.SendAsync(packet);
        }

        public async Task BroadcastStateAsync(UdpServer udp, long tick)
        {
            if (State != RoomState.Playing || _map == null) return;

            bool frozen = !AcceptsMoves(tick);

            var body = new StringBuilder();
            foreach (var p in _players) body.Append($"|{p.PlayerId},{p.Nickname},{p.X},{p.Y}");

            var objs = new StringBuilder(UdpPacket.OBJS);
            foreach (var c in _coins) objs.Append($"|c,{c.Key},{c.Value.X},{c.Value.Y}");
            foreach (var e in _enemies) objs.Append($"|e,0,{e.X},{e.Y}");

            string bodyMsg = body.ToString();
            string objsMsg = objs.ToString();
            string header = $"{_epoch}|{(_doorOpen ? 1 : 0)}|{(frozen ? 1 : 0)}";

            foreach (var p in _players)
            {
                if (p.UdpEndPoint == null) continue;
                await udp.SendToAsync(p.UdpEndPoint, $"{UdpPacket.STATE}|{p.AckSeq}|{header}{bodyMsg}");
                await udp.SendToAsync(p.UdpEndPoint, objsMsg);
            }
        }
    }
}
