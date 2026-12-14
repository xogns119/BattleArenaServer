using System;
using System.Collections.Generic;
using System.Linq;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace BattleArenaServer
{
    [BsonIgnoreExtraElements]
    public class MatchLog
    {
        [BsonId]                       public ObjectId        Id           { get; set; }
        [BsonElement("match_id")]      public long            MatchId      { get; set; }
        [BsonElement("room_code")]     public string          RoomCode     { get; set; } = "";
        [BsonElement("cleared")]       public bool            Cleared      { get; set; }
        [BsonElement("stage_reached")] public int             StageReached { get; set; }
        [BsonElement("started_at")]    public DateTime        StartedAt    { get; set; }
        [BsonElement("ended_at")]      public DateTime        EndedAt      { get; set; }
        [BsonElement("players")]       public List<LogPlayer> Players      { get; set; } = new List<LogPlayer>();
        [BsonElement("events")]        public List<LogEvent>  Events       { get; set; } = new List<LogEvent>();

        public static MatchLog From(MatchRecord m, long matchId) => new MatchLog
        {
            MatchId      = matchId,
            RoomCode     = m.RoomCode,
            Cleared      = m.Cleared,
            StageReached = m.StageReached,
            StartedAt    = m.StartedAt.ToUniversalTime(),
            EndedAt      = m.EndedAt.ToUniversalTime(),
            Players      = m.Entries.Select(e => new LogPlayer
            {
                DbId = e.PlayerId, Nickname = e.Nickname, Score = e.Score, Coins = e.Coins, Deaths = e.Deaths,
            }).ToList(),
            Events       = m.Events.Select(e => new LogEvent
            {
                T = e.T, Stage = e.Stage, Type = e.Type, Who = e.Who, X = e.X, Y = e.Y,
            }).ToList(),
        };
    }

    [BsonIgnoreExtraElements]
    public class LogPlayer
    {
        [BsonElement("db_id")]    public int    DbId     { get; set; }
        [BsonElement("nickname")] public string Nickname { get; set; } = "";
        [BsonElement("score")]    public int    Score    { get; set; }
        [BsonElement("coins")]    public int    Coins    { get; set; }
        [BsonElement("deaths")]   public int    Deaths   { get; set; }
    }

    [BsonIgnoreExtraElements]
    public class LogEvent
    {
        [BsonElement("t")]                      public double T     { get; set; }
        [BsonElement("stage")]                  public int    Stage { get; set; }
        [BsonElement("type")]                   public string Type  { get; set; } = "";
        [BsonElement("who"), BsonIgnoreIfNull]  public string? Who  { get; set; }
        [BsonElement("x"),   BsonIgnoreIfNull]  public int?   X     { get; set; }
        [BsonElement("y"),   BsonIgnoreIfNull]  public int?   Y     { get; set; }
    }
}
