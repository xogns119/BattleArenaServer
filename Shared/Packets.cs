namespace MazeShared
{
    public static class NetConfig
    {
        public const int TCP_PORT = 7777;
        public const int UDP_PORT = 7778;
        public const int TICK_MS = 33;
        public const int STEP_TICKS = 4;
        public const int MOVE_COOLDOWN_MS = STEP_TICKS * TICK_MS;
    }

    public static class PacketType
    {
        public const int LOGIN       = 1;
        public const int CHAT        = 2;
        public const int CREATE_ROOM = 3;
        public const int JOIN_ROOM   = 4;
        public const int LEAVE_ROOM  = 5;
        public const int RANKING_REQ = 6;
        public const int RECORD_REQ  = 7;

        public const int WELCOME     = 11;
        public const int CHAT_ECHO   = 12;
        public const int RESULT      = 13;
        public const int ROOM_INFO   = 15;
        public const int PLAYER_IN   = 20;
        public const int PLAYER_OUT  = 21;
        public const int SCORE       = 31;

        public const int STAGE_START = 40;
        public const int COIN_TAKEN  = 41;
        public const int PLAYER_DIED = 42;
        public const int STAGE_CLEAR = 43;
        public const int GAME_OVER   = 44;
        public const int RANKING     = 45;
        public const int RECORD      = 46;
    }

    public static class UdpPacket
    {
        public const string JOIN   = "JOIN";
        public const string JOINED = "JOINED";
        public const string MOVE   = "MOVE";
        public const string STATE  = "STATE";
        public const string OBJS   = "OBJS";
    }

    public class LoginPacket
    {
        public int    Type     { get; set; } = PacketType.LOGIN;
        public string Nickname { get; set; } = "";
        public bool   Register { get; set; }
    }

    public class ChatPacket
    {
        public int    Type    { get; set; } = PacketType.CHAT;
        public string Message { get; set; } = "";
    }

    public class SimpleRequestPacket
    {
        public int Type { get; set; }
    }

    public class JoinRoomPacket
    {
        public int    Type { get; set; } = PacketType.JOIN_ROOM;
        public string Code { get; set; } = "";
    }

    public class WelcomePacket
    {
        public int    Type     { get; set; } = PacketType.WELCOME;
        public int    PlayerId { get; set; }
        public int    Token    { get; set; }
        public string Nickname { get; set; } = "";
        public string Message  { get; set; } = "";
    }

    public class ResultPacket
    {
        public int    Type    { get; set; } = PacketType.RESULT;
        public int    Request { get; set; }
        public bool   Ok      { get; set; }
        public string Message { get; set; } = "";
    }

    public class ChatEchoPacket
    {
        public int    Type     { get; set; } = PacketType.CHAT_ECHO;
        public string Nickname { get; set; } = "";
        public string Message  { get; set; } = "";
    }

    public class NoticePacket
    {
        public int    Type    { get; set; }
        public string Message { get; set; } = "";
    }

    public class RoomInfoPacket
    {
        public int      Type    { get; set; } = PacketType.ROOM_INFO;
        public string   Code    { get; set; } = "";
        public string[] Players { get; set; } = new string[0];
        public string   Message { get; set; } = "";
    }

    public class StageStartPacket
    {
        public int      Type       { get; set; } = PacketType.STAGE_START;
        public int      Stage      { get; set; }
        public int      StageCount { get; set; }
        public string   Name       { get; set; } = "";
        public string[] Rows       { get; set; } = new string[0];
        public int      FreezeMs   { get; set; }
    }

    public class CoinTakenPacket
    {
        public int    Type     { get; set; } = PacketType.COIN_TAKEN;
        public int    CoinId   { get; set; }
        public int    PlayerId { get; set; }
        public string Nickname { get; set; } = "";
    }

    public class ScorePacket
    {
        public int    Type  { get; set; } = PacketType.SCORE;
        public string Board { get; set; } = "";
    }

    public class PlayerDiedPacket
    {
        public int    Type     { get; set; } = PacketType.PLAYER_DIED;
        public int    PlayerId { get; set; }
        public string Nickname { get; set; } = "";
        public string Reason   { get; set; } = "";
        public int    FreezeMs { get; set; }
    }

    public class StageClearPacket
    {
        public int    Type    { get; set; } = PacketType.STAGE_CLEAR;
        public int    Stage   { get; set; }
        public string Message { get; set; } = "";
    }

    public class GameOverPacket
    {
        public int    Type    { get; set; } = PacketType.GAME_OVER;
        public bool   Cleared { get; set; }
        public string Board   { get; set; } = "";
        public string Message { get; set; } = "";
    }

    public class ListPacket
    {
        public int      Type  { get; set; }
        public string   Title { get; set; } = "";
        public string[] Lines { get; set; } = new string[0];
    }
}
