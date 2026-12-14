using System;
using System.Threading.Tasks;
using MySqlConnector;

namespace BattleArenaServer
{
    public class PlayerRecord
    {
        public int    Id           { get; set; }
        public string Nickname     { get; set; } = "";
        public int    BestScore    { get; set; }
        public int    GamesPlayed  { get; set; }
        public int    GamesCleared { get; set; }
        public int    TotalCoins   { get; set; }
    }

    public static class PlayerRepository
    {
        public static async Task<PlayerRecord?> RegisterAsync(string nickname)
        {
            try
            {
                PlayerRecord player = await CreateAsync(nickname);
                Console.WriteLine($"[DB] 새 플레이어 가입 : {nickname} (id {player.Id})");
                await TouchLoginAsync(player.Id);
                return player;
            }
            catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
            {
                return null;
            }
        }

        public static async Task<PlayerRecord?> LoginAsync(string nickname)
        {
            PlayerRecord? player = await FindByNicknameAsync(nickname);
            if (player != null) await TouchLoginAsync(player.Id);
            return player;
        }

        public static async Task<PlayerRecord?> FindByNicknameAsync(string nickname)
        {
            await using MySqlConnection conn = await Db.OpenAsync();
            await using var cmd = new MySqlCommand(
                "SELECT id, nickname, best_score, games_played, games_cleared, total_coins " +
                "FROM players WHERE nickname = @nick", conn);
            cmd.Parameters.AddWithValue("@nick", nickname);

            await using MySqlDataReader reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync()) return null;

            return new PlayerRecord
            {
                Id           = reader.GetInt32(0),
                Nickname     = reader.GetString(1),
                BestScore    = reader.GetInt32(2),
                GamesPlayed  = reader.GetInt32(3),
                GamesCleared = reader.GetInt32(4),
                TotalCoins   = reader.GetInt32(5),
            };
        }

        public static async Task<PlayerRecord> CreateAsync(string nickname)
        {
            await using MySqlConnection conn = await Db.OpenAsync();
            await using var cmd = new MySqlCommand("INSERT INTO players (nickname) VALUES (@nick)", conn);
            cmd.Parameters.AddWithValue("@nick", nickname);
            await cmd.ExecuteNonQueryAsync();

            return new PlayerRecord
            {
                Id       = (int)cmd.LastInsertedId,
                Nickname = nickname,
            };
        }

        public static async Task TouchLoginAsync(int playerId)
        {
            await using MySqlConnection conn = await Db.OpenAsync();
            await using var cmd = new MySqlCommand("UPDATE players SET last_login_at = NOW() WHERE id = @id", conn);
            cmd.Parameters.AddWithValue("@id", playerId);

            int changed = await cmd.ExecuteNonQueryAsync();
            if (changed != 1)
                Console.WriteLine($"[DB] 경고 : 접속 시각 기록이 {changed}줄 바뀌었습니다 (id {playerId})");
        }
    }
}
