using System;
using System.Collections.Generic;
using Microsoft.Extensions.Configuration;

namespace TuTien2D_Server.DatabaseManager
{
    /// <summary>
    /// Quản lý cấu hình từ config.json (giữ nguyên pattern Manager.gI() của KHACHHANGVIP).
    /// </summary>
    public class Manager
    {
        private static Manager _instance;
        private readonly IConfiguration _configuration;

        public int Os { get; set; } = 1;
        public string ServerName { get; set; } = "TUTIEN2D_BEAR_SV1";
        public string ServerHost { get; set; } = "0.0.0.0";
        public int ServerPort { get; set; } = 41740;
        public bool IsDebug { get; set; }
        public int MaxPlayers { get; set; } = 5000;
        public int ZonesPerMap { get; set; } = 3;
        public int MaxPlayersPerZone { get; set; } = 35;
        public string ClientDir { get; set; } = "wwwroot";
        public string GameDataPath { get; set; } = "RES/game-data.json";
        public int AutoSaveSec { get; set; } = 20;
        public bool AllowGuest { get; set; } = true;
        public bool EnableCaptcha { get; set; } = false;
        public bool AntiCheatEnabled { get; set; } = true;
        public string JwtSecret { get; set; } = "TUTIEN2D_BEAR_LOCAL_SECRET_KEY_2026";

        public string MySqlHost { get; set; } = "127.0.0.1";
        public int MySqlPort { get; set; } = 3306;
        public string MySqlUsername { get; set; } = "root";
        public string MySqlPassword { get; set; } = "";
        public string MySqlDBData { get; set; } = "tutien2d";
        public string MySqlDBAccount { get; set; } = "tutien2d";

        public int MaxConnectSocket { get; set; } = 5000;
        public int MaxSessionPerIp { get; set; } = 30;
        public int MaxConnectPerIpPerSec { get; set; } = 20;
        public HashSet<string> WhitelistedIps { get; } = new(StringComparer.OrdinalIgnoreCase);

        public int ExpUp { get; set; } = 1;
        public int StoneUp { get; set; } = 1;
        public int ProtocolVersion { get; set; } = 28;

        public static Manager gI() => _instance;

        public static void CreateManager(IConfiguration configuration)
        {
            _instance = new Manager(configuration);
        }

        public Manager(IConfiguration configuration)
        {
            _configuration = configuration;
            Init();
        }

        public void Init()
        {
            try
            {
                Os = int.TryParse(_configuration["os"], out var os) ? os : 1;
                var sv = _configuration.GetSection("server");
                ServerName = sv["name"] ?? ServerName;
                ServerHost = sv["host"] ?? ServerHost;
                ServerPort = int.TryParse(sv["port"], out var port) ? port : ServerPort;
                IsDebug = bool.TryParse(sv["debug"], out var dbg) && dbg;
                MaxPlayers = int.TryParse(sv["max-players"], out var mp) ? mp : MaxPlayers;
                ZonesPerMap = int.TryParse(sv["zones-per-map"], out var zpm) ? Math.Max(1, zpm) : ZonesPerMap;
                MaxPlayersPerZone = int.TryParse(sv["max-players-per-zone"], out var mpz) ? Math.Max(5, mpz) : MaxPlayersPerZone;
                ClientDir = sv["client-dir"] ?? ClientDir;
                GameDataPath = sv["game-data-path"] ?? GameDataPath;
                AutoSaveSec = int.TryParse(sv["auto-save-sec"], out var asv) ? Math.Max(5, asv) : AutoSaveSec;
                AllowGuest = !bool.TryParse(sv["allow-guest"], out var ag) || ag;
                EnableCaptcha = bool.TryParse(sv["enable-captcha"], out var ec) && ec;
                AntiCheatEnabled = !bool.TryParse(sv["anti-cheat"], out var ac) || ac;
                Player.AntiCheatDB.Enabled = AntiCheatEnabled;
                JwtSecret = sv["jwt-secret"] ?? JwtSecret;

                var mysql = _configuration.GetSection("database:mysql");
                MySqlHost = mysql["host"] ?? MySqlHost;
                MySqlPort = int.TryParse(mysql["port"], out var mport) ? mport : MySqlPort;
                MySqlUsername = mysql["user"] ?? MySqlUsername;
                MySqlPassword = mysql["password"] ?? "";
                MySqlDBData = mysql["database:data"] ?? MySqlDBData;
                MySqlDBAccount = mysql["database:account"] ?? MySqlDBAccount;

                var sock = _configuration.GetSection("socket");
                MaxConnectSocket = int.TryParse(sock["max-connect"], out var mc) ? mc : MaxConnectSocket;
                MaxSessionPerIp = int.TryParse(sock["max-sessions-per-ip"], out var ms) ? ms : MaxSessionPerIp;
                MaxConnectPerIpPerSec = int.TryParse(sock["max-connect-per-second"], out var mps) ? mps : MaxConnectPerIpPerSec;
                foreach (var ip in sock.GetSection("whitelist-ips").GetChildren())
                {
                    if (!string.IsNullOrWhiteSpace(ip.Value)) WhitelistedIps.Add(ip.Value.Trim());
                }

                ExpUp = int.TryParse(_configuration["exp-up"], out var eu) ? Math.Max(1, eu) : 1;
                StoneUp = int.TryParse(_configuration["stone-up"], out var su) ? Math.Max(1, su) : 1;
                ProtocolVersion = int.TryParse(_configuration["version:protocol"], out var pv) ? pv : 28;
            }
            catch (Exception e)
            {
                Console.WriteLine($"[Config] Error reading config.json: {e.Message}");
            }
        }
    }
}
