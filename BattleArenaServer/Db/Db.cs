using System;
using System.IO;
using System.Threading.Tasks;
using MySqlConnector;
using Newtonsoft.Json;

namespace BattleArenaServer
{
    public static class Db
    {
        private const string SETTINGS_FILE = "dbsettings.json";

        public static string ConnectionString { get; private set; } = "";
        public static bool   IsAvailable      { get; private set; }
        public static string RedisConfig      { get; private set; } = "";
        public static string MongoConfig      { get; private set; } = "";

        private class Settings
        {
            public string ConnectionString { get; set; } = "";
            public string Redis            { get; set; } = "";
            public string Mongo            { get; set; } = "";
        }

        public static bool LoadSettings()
        {
            string path = Path.Combine(AppContext.BaseDirectory, SETTINGS_FILE);

            if (!File.Exists(path))
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"[DB] {SETTINGS_FILE} 가 없습니다.");
                Console.WriteLine("     dbsettings.sample.json 을 복사해서 dbsettings.json 으로 만들고");
                Console.WriteLine("     비밀번호를 적은 뒤 다시 빌드하세요.");
                Console.ResetColor();
                return false;
            }

            Settings? s = JsonConvert.DeserializeObject<Settings>(File.ReadAllText(path));
            ConnectionString = s?.ConnectionString ?? "";
            RedisConfig      = s?.Redis ?? "";
            MongoConfig      = s?.Mongo ?? "";
            return ConnectionString.Length > 0;
        }

        public static async Task<MySqlConnection> OpenAsync()
        {
            var conn = new MySqlConnection(ConnectionString);
            await conn.OpenAsync();
            return conn;
        }

        public static async Task<bool> CheckAsync()
        {
            if (!LoadSettings())
            {
                IsAvailable = false;
                return false;
            }

            try
            {
                await using MySqlConnection conn = await OpenAsync();
                await using var cmd = new MySqlCommand("SELECT VERSION()", conn);
                object? version = await cmd.ExecuteScalarAsync();

                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"[DB] 연결 성공 — MySQL {version}");
                Console.ResetColor();

                IsAvailable = true;
            }
            catch (MySqlException ex)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"[DB] 연결 실패 ({ex.Number}) {ex.Message}");
                Console.WriteLine(ex.Number switch
                {
                    1045 => "     → 아이디나 비밀번호가 틀렸습니다. sql/schema.sql 을 실행했는지, dbsettings.json 을 확인하세요.",
                    1049 => "     → DB 가 없습니다. sql/schema.sql 을 먼저 실행하세요.",
                    1042 => "     → MySQL 서버가 꺼져 있습니다. 서비스(MySQL84)를 확인하세요.",
                    _    => "     → MySQL 이 켜져 있는지, sql/schema.sql 을 실행했는지 확인하세요.",
                });
                Console.WriteLine("     DB 없이 시작합니다. 게임은 되지만 결과는 저장되지 않습니다.");
                Console.ResetColor();

                IsAvailable = false;
            }

            return IsAvailable;
        }
    }
}
