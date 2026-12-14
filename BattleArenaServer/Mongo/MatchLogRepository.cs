using System.Collections.Generic;
using System.Threading.Tasks;
using MongoDB.Driver;

namespace BattleArenaServer
{
    public static class MatchLogRepository
    {
        public static async Task InsertAsync(MatchLog log)
        {
            await MongoStore.Logs.InsertOneAsync(log);
        }

        public static async Task<List<MatchLog>> RecentByNicknameAsync(string nickname, int n)
        {
            var filter = Builders<MatchLog>.Filter.Eq("players.nickname", nickname);
            return await MongoStore.Logs.Find(filter)
                                        .SortByDescending(x => x.EndedAt)
                                        .Limit(n)
                                        .ToListAsync();
        }

        public static async Task<MatchLog?> FindByMatchIdAsync(long matchId)
        {
            return await MongoStore.Logs.Find(x => x.MatchId == matchId).FirstOrDefaultAsync();
        }

        public static async Task<long> CountAsync()
            => await MongoStore.Logs.CountDocumentsAsync(FilterDefinition<MatchLog>.Empty);
    }
}
