using System.Collections.Generic;
using System.Threading.Tasks;
using MySqlConnector;

namespace BattleArenaServer
{
    public static class RankingRepository
    {
        public class RankRow
        {
            public string Nickname    { get; set; } = "";
            public int    BestScore   { get; set; }
            public int    GamesPlayed { get; set; }
        }

        public class ScoreRow
        {
            public string Nickname  { get; set; } = "";
            public int    BestScore { get; set; }
        }

        public static async Task<List<ScoreRow>> AllBestScoresAsync()
        {
            var list = new List<ScoreRow>();

            await using MySqlConnection conn = await Db.OpenAsync();
            await using var cmd = new MySqlCommand(
                "SELECT nickname, best_score FROM players WHERE games_played > 0", conn);

            await using MySqlDataReader reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new ScoreRow
                {
                    Nickname  = reader.GetString(0),
                    BestScore = reader.GetInt32(1),
                });
            }
            return list;
        }

        public static async Task<List<RankRow>> TopAsync(int n)
        {
            var list = new List<RankRow>();

            await using MySqlConnection conn = await Db.OpenAsync();
            await using var cmd = new MySqlCommand(
                "SELECT nickname, best_score, games_played " +
                "FROM players WHERE games_played > 0 ORDER BY best_score DESC, id LIMIT @n", conn);
            cmd.Parameters.AddWithValue("@n", n);

            await using MySqlDataReader reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new RankRow
                {
                    Nickname    = reader.GetString(0),
                    BestScore   = reader.GetInt32(1),
                    GamesPlayed = reader.GetInt32(2),
                });
            }
            return list;
        }
    }
}
