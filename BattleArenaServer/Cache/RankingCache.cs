using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace BattleArenaServer
{
    public static class RankingCache
    {
        public const string KEY = "maze:rank:best";

        public class Entry
        {
            public int    Rank     { get; set; }
            public string Nickname { get; set; } = "";
            public int    Score    { get; set; }
        }

        public static async Task<bool> UpdateBestAsync(string nickname, int score)
        {
            IDatabase db = RedisCache.Db0;

            double? now = await db.SortedSetScoreAsync(KEY, nickname);
            if (now == null || score > now.Value)
            {
                await db.SortedSetAddAsync(KEY, nickname, score);
                return true;
            }
            return false;
        }

        public static async Task<List<Entry>> TopAsync(int n)
        {
            SortedSetEntry[] rows = await RedisCache.Db0.SortedSetRangeByRankWithScoresAsync(KEY, 0, n - 1, Order.Descending);

            var list = new List<Entry>();
            for (int i = 0; i < rows.Length; i++)
            {
                list.Add(new Entry
                {
                    Rank     = i + 1,
                    Nickname = rows[i].Element.ToString(),
                    Score    = (int)rows[i].Score,
                });
            }
            return list;
        }

        public static async Task<int?> RankOfAsync(string nickname)
        {
            long? r = await RedisCache.Db0.SortedSetRankAsync(KEY, nickname, Order.Descending);
            return r == null ? null : (int)r.Value + 1;
        }

        public static async Task<long> CountAsync() => await RedisCache.Db0.SortedSetLengthAsync(KEY);

        public static async Task<int> RebuildAsync()
        {
            List<RankingRepository.ScoreRow> rows = await RankingRepository.AllBestScoresAsync();

            IDatabase db = RedisCache.Db0;
            await db.KeyDeleteAsync(KEY);

            var batch = new List<SortedSetEntry>(1000);
            foreach (var row in rows)
            {
                batch.Add(new SortedSetEntry(row.Nickname, row.BestScore));
                if (batch.Count == 1000)
                {
                    await db.SortedSetAddAsync(KEY, batch.ToArray());
                    batch.Clear();
                }
            }
            if (batch.Count > 0)
                await db.SortedSetAddAsync(KEY, batch.ToArray());

            return rows.Count;
        }

        public static async Task EnsureFilledAsync(string why)
        {
            if (!RedisCache.IsAvailable || !Db.IsAvailable) return;

            try
            {
                if (await RedisCache.Db0.KeyExistsAsync(KEY))
                {
                    Console.WriteLine($"[랭킹] Redis 에 {await CountAsync()}명 있음 ({why})");
                    return;
                }

                var sw = Stopwatch.StartNew();
                int n = await RebuildAsync();
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"[랭킹] Redis 가 비어 있어 MySQL 에서 {n}명을 채웠습니다 ({sw.ElapsedMilliseconds}ms · {why})");
                Console.ResetColor();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[랭킹] 다시 채우기 실패 : {ex.Message}");
            }
        }
    }
}
