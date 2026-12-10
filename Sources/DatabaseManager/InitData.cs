using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Threading;
using TuTien2D_Server.Model.Data;

namespace TuTien2D_Server.DatabaseManager
{
    public class InitData
    {
        public InitData()
        {
            var fallback = ReadJsonSeed();
            VerifyMySqlConnection();
            GameTemplateDB.EnsureTablesAndSeed(fallback);
            GameTemplateDB.LoadAllIntoCache();
            Application.Handlers.Character.HuyetMaCocHandler.RegisterTemplates();
        }

        private GameDataRoot ReadJsonSeed()
        {
            var dataPath = ServerUtils.ProjectDir(Manager.gI().GameDataPath);
            GameDataRoot root = new();
            if (File.Exists(dataPath))
            {
                root = JsonConvert.DeserializeObject<GameDataRoot>(File.ReadAllText(dataPath)) ?? new GameDataRoot();
            }
            var cache = Cache.Gi();
            cache.TileSize = root.TileSize > 0 ? root.TileSize : 32;
            cache.SeedPacks = root.SeedPacks ?? new();
            cache.QuestMeta = root.QuestMeta ?? new();
            cache.Rules = root.Rules ?? new();
            cache.DailyRewards = root.DailyRewards ?? new();
            cache.LinhCanList = root.LinhCanList ?? new();

            // Nạp bảng chỉ số chi tiết (op: "so") cho 120 trang bị, 120 chiêu chủ động & 14 bị động
            var soPath = ServerUtils.ProjectDir("RES/so-stats.json");
            if (File.Exists(soPath))
            {
                try
                {
                    var soObj = JObject.Parse(File.ReadAllText(soPath));
                    cache.SoStats = soObj;
                    int dCnt = (soObj["d"] as JObject)?.Count ?? 0;
                    int cCnt = (soObj["c"] as JObject)?.Count ?? 0;
                    int bCnt = (soObj["b"] as JObject)?.Count ?? 0;
                    Server.Gi().Logger.Print($"Loaded RES/so-stats.json: {dCnt} items, {cCnt} active skills, {bCnt} passives.");
                }
                catch (Exception ex)
                {
                    Server.Gi().Logger.Error("Failed loading RES/so-stats.json", ex);
                }
            }
            return root;
        }

        private void VerifyMySqlConnection()
        {
            using var conn = DbContext.gI().OpenAccount();
            using (var ensureRole = conn.CreateCommand())
            {
                ensureRole.CommandText = "SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'users' AND COLUMN_NAME = 'role';";
                if (Convert.ToInt32(ensureRole.ExecuteScalar()) == 0)
                {
                    ensureRole.CommandText = "ALTER TABLE `users` ADD COLUMN `role` TINYINT NOT NULL DEFAULT 0 AFTER `email`;";
                    ensureRole.ExecuteNonQuery();
                }
            }
            using (var ensure = conn.CreateCommand())
            {
                ensure.CommandText = @"
                    CREATE TABLE IF NOT EXISTS `anticheat_logs` (
                      `id` INT NOT NULL AUTO_INCREMENT,
                      `user_id` INT DEFAULT NULL,
                      `char_name` VARCHAR(64) DEFAULT NULL,
                      `violation` VARCHAR(64) NOT NULL,
                      `detail` TEXT NOT NULL,
                      `ip` VARCHAR(64) DEFAULT NULL,
                      `created_at` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                      PRIMARY KEY (`id`),
                      KEY `idx_ac_user` (`user_id`),
                      KEY `idx_ac_violation` (`violation`)
                    ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;";
                ensure.ExecuteNonQuery();
            }

            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT DATABASE(), COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE();";
            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                Server.Gi().Logger.Print($"Connected MySQL XAMPP `{reader.GetString(0)}` ({reader.GetInt32(1)} tables) OK!");
            }
        }
    }
}
