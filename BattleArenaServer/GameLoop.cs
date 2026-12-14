using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using MazeShared;

namespace BattleArenaServer
{
    public class GameLoop
    {
        public const int MAX_PENDING = 5;

        private readonly UdpServer _udp;
        private readonly ConcurrentQueue<Action> _posted = new ConcurrentQueue<Action>();
        private readonly Dictionary<int, Queue<InputCommand>> _pending = new Dictionary<int, Queue<InputCommand>>();

        private long _tick;
        private long _inputCount;
        private long _rejectCount;
        private long _dropCount;

        public long Tick        => Interlocked.Read(ref _tick);
        public long InputCount  => Interlocked.Read(ref _inputCount);
        public long RejectCount => Interlocked.Read(ref _rejectCount);
        public long DropCount   => Interlocked.Read(ref _dropCount);

        public GameLoop(UdpServer udp)
        {
            _udp = udp;
        }

        public void Post(Action action)
        {
            _posted.Enqueue(action);
        }

        public async Task RunAsync()
        {
            Console.WriteLine($"[게임] 틱 루프 시작 ({1000 / NetConfig.TICK_MS}fps) · 입력 버퍼 {MAX_PENDING}개 · " +
                              $"걸음 쿨타임 {NetConfig.STEP_TICKS}틱({NetConfig.MOVE_COOLDOWN_MS}ms)");
            Console.WriteLine();

            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(NetConfig.TICK_MS));

            while (await timer.WaitForNextTickAsync())
            {
                long tick = Interlocked.Increment(ref _tick);

                try
                {
                    RunPosted();
                    IntakeInputs(tick);

                    var rooms = GameServer.Instance.Rooms.ToList();
                    foreach (Room room in rooms) room.Update(tick);
                    foreach (Room room in rooms) await room.BroadcastStateAsync(_udp, tick);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[게임 루프 에러] {ex}");
                }
            }
        }

        private void RunPosted()
        {
            while (_posted.TryDequeue(out Action? action))
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[게임 루프] 요청 처리 실패 : {ex.Message}");
                }
            }
        }

        private void IntakeInputs(long tick)
        {
            while (_udp.Inputs.TryDequeue(out InputCommand cmd))
            {
                Interlocked.Increment(ref _inputCount);

                ClientSession? s = GameServer.Instance.FindSession(cmd.PlayerId);
                if (s == null || !s.LoggedIn || !SameHost(cmd.From, s))
                {
                    Interlocked.Increment(ref _rejectCount);
                    continue;
                }

                if (cmd.Kind == InputKind.Join)
                {
                    if (cmd.Token != s.Token)
                    {
                        Interlocked.Increment(ref _rejectCount);
                        continue;
                    }

                    if (s.UdpEndPoint == null || !s.UdpEndPoint.Equals(cmd.From))
                        Console.WriteLine($"[UDP] {s.Nickname} 주소 등록 {cmd.From}");

                    s.UdpEndPoint = cmd.From;
                    _ = _udp.SendToAsync(cmd.From, $"{UdpPacket.JOINED}|{s.PlayerId}");
                    continue;
                }

                if (s.UdpEndPoint == null || !s.UdpEndPoint.Equals(cmd.From))
                {
                    Interlocked.Increment(ref _rejectCount);
                    continue;
                }

                if (cmd.Seq <= s.LastSeq)
                {
                    Interlocked.Increment(ref _rejectCount);
                    continue;
                }
                s.LastSeq = cmd.Seq;

                if (!MazeMap.IsValidDirection(cmd.Dx, cmd.Dy))
                {
                    Interlocked.Increment(ref _rejectCount);
                    continue;
                }

                Room? room = s.Room;
                if (room == null || !room.AcceptsMoves(tick))
                {
                    s.AckSeq = cmd.Seq;
                    continue;
                }

                if (!_pending.TryGetValue(s.PlayerId, out var queue))
                {
                    queue = new Queue<InputCommand>();
                    _pending[s.PlayerId] = queue;
                }

                if (queue.Count >= MAX_PENDING)
                {
                    queue.Dequeue();
                    Interlocked.Increment(ref _dropCount);
                }

                queue.Enqueue(cmd);
            }
        }

        private static bool SameHost(EndPoint from, ClientSession s)
        {
            return from is IPEndPoint ip && s.RemoteAddress != null && ip.Address.Equals(s.RemoteAddress);
        }

        public bool TryTakeInput(ClientSession s, out InputCommand cmd)
        {
            cmd = default;
            if (!_pending.TryGetValue(s.PlayerId, out var queue) || queue.Count == 0) return false;
            cmd = queue.Dequeue();
            return true;
        }

        public void ClearInputs(ClientSession s)
        {
            if (_pending.TryGetValue(s.PlayerId, out var queue))
            {
                while (queue.Count > 0) s.AckSeq = Math.Max(s.AckSeq, queue.Dequeue().Seq);
                _pending.Remove(s.PlayerId);
            }
        }
    }
}
