using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MySqlConnector;

namespace BattleArenaServer
{
    public class MatchEntry
    {
        public int    PlayerId { get; set; }
        public string Nickname { get; set; } = "";
        public int    Score    { get; set; }
        public int    Coins    { get; set; }
        public int    Deaths   { get; set; }
    }

    public class RoundEvent
    {
        public double T     { get; set; }
        public int    Stage { get; set; }
        public string Type  { get; set; } = "";
        public string Who   { get; set; } = "";
        public int?   X     { get; set; }
        public int?   Y     { get; set; }
    }

    public class MatchRecord
    {
        public string           RoomCode     { get; set; } = "";
        public DateTime         StartedAt    { get; set; }
        public DateTime         EndedAt      { get; set; }
        public bool             Cleared      { get; set; }
        public int              StageReached { get; set; }
        public string           EndReason    { get; set; } = "";
        public List<MatchEntry> Entries      { get; set; } = new List<MatchEntry>();
        public List<RoundEvent> Events       { get; set; } = new List<RoundEvent>();
    }

    public static class MatchRepository
    {
        public static async Task<long> SaveAsync(MatchRecord match)
        {
            await using MySqlConnection conn = await Db.OpenAsync();
            await using MySqlTransaction tx = await conn.BeginTransactionAsync();

            try
            {
                await using var insertMatch = new MySqlCommand(
                    "INSERT INTO matches (room_code, started_at, ended_at, cleared, stage_reached, end_reason) " +
                    "VALUES (@code, @start, @end, @cleared, @stage, @reason)", conn, tx);
                insertMatch.Parameters.AddWithValue("@code",    match.RoomCode);
                insertMatch.Parameters.AddWithValue("@start",   match.StartedAt);
                insertMatch.Parameters.AddWithValue("@end",     match.EndedAt);
                insertMatch.Parameters.AddWithValue("@cleared", match.Cleared);
                insertMatch.Parameters.AddWithValue("@stage",   match.StageReached);
                insertMatch.Parameters.AddWithValue("@reason",  match.EndReason);
                await insertMatch.ExecuteNonQueryAsync();

                long matchId = insertMatch.LastInsertedId;

                foreach (MatchEntry e in match.Entries)
                {
                    await using var insertResult = new MySqlCommand(
                        "INSERT INTO match_results (match_id, player_id, score, coins, deaths) " +
                        "VALUES (@m, @p, @s, @c, @d)", conn, tx);
                    insertResult.Parameters.AddWithValue("@m", matchId);
                    insertResult.Parameters.AddWithValue("@p", e.PlayerId);
                    insertResult.Parameters.AddWithValue("@s", e.Score);
                    insertResult.Parameters.AddWithValue("@c", e.Coins);
                    insertResult.Parameters.AddWithValue("@d", e.Deaths);
                    await insertResult.ExecuteNonQueryAsync();

                    await using var updatePlayer = new MySqlCommand(
                        "UPDATE players SET " +
                        "  total_score   = total_score + @s, " +
                        "  best_score    = GREATEST(best_score, @s), " +
                        "  games_played  = games_played + 1, " +
                        "  games_cleared = games_cleared + @cl, " +
                        "  total_coins   = total_coins + @c " +
                        "WHERE id = @p", conn, tx);
                    updatePlayer.Parameters.AddWithValue("@s",  e.Score);
                    updatePlayer.Parameters.AddWithValue("@cl", match.Cleared ? 1 : 0);
                    updatePlayer.Parameters.AddWithValue("@c",  e.Coins);
                    updatePlayer.Parameters.AddWithValue("@p",  e.PlayerId);
                    await updatePlayer.ExecuteNonQueryAsync();
                }

                await tx.CommitAsync();
                return matchId;
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }
    }
}
