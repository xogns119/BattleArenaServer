using System;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BattleArenaServer
{
    public static class MongoStore
    {
        public const string DB_NAME   = "mazegame";
        public const string LOGS_NAME = "match_logs";

        private static IMongoDatabase? _db;

        public static bool IsAvailable => _db != null;

        public static IMongoCollection<MatchLog> Logs => _db!.GetCollection<MatchLog>(LOGS_NAME);

        public static async Task<bool> ConnectAsync()
        {
            string config = Db.MongoConfig;
            if (config.Length == 0)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("[Mongo] dbsettings.json 에 \"Mongo\" 항목이 없습니다. MongoDB 없이 시작합니다.");
                Console.ResetColor();
                return false;
            }

            try
            {
                var client = new MongoClient(config);
                IMongoDatabase db = client.GetDatabase(DB_NAME);

                var sw = System.Diagnostics.Stopwatch.StartNew();
                await db.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1));

                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"[Mongo] 연결 성공 — {DB_NAME} ({sw.ElapsedMilliseconds}ms)");
                Console.ResetColor();

                _db = db;

                await EnsureIndexesAsync();
                return true;
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"[Mongo] 연결 실패 — {ex.GetType().Name}");
                Console.WriteLine("        MongoDB 없이 시작합니다. 판 로그는 남지 않습니다. (Windows : 서비스 MongoDB 확인)");
                Console.ResetColor();
                return false;
            }
        }

        private static async Task EnsureIndexesAsync()
        {
            var keys = Builders<MatchLog>.IndexKeys;
            await Logs.Indexes.CreateManyAsync(new[]
            {
                new CreateIndexModel<MatchLog>(keys.Ascending(x => x.MatchId),
                    new CreateIndexOptions { Unique = true, Name = "uq_match_id" }),
                new CreateIndexModel<MatchLog>(keys.Ascending("players.nickname").Descending(x => x.EndedAt),
                    new CreateIndexOptions { Name = "ix_player_recent" }),
            });
        }
    }
}
