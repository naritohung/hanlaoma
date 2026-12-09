using System;
using System.Collections.Generic;
using MySql.Data.MySqlClient;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Threading;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.DatabaseManager.Player
{
    public class TopRankRow
    {
        public string Uid { get; set; }
        public string Name { get; set; }
        public string RealmId { get; set; }
        public long Exp { get; set; }
        public long Stones { get; set; }
        public int Kills { get; set; }
    }

    /// <summary>
    /// Truy vấn MySQL bảng `characters` (giống CharacterDB.cs trong KHACHHANGVIP).
    /// </summary>
    public static class CharacterDB
    {
        public static CharModel GetByUserId(int userId)
        {
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT `id`, `user_id`, `name`, `appearance`, `save_data`, `map_id`, `zone_id`, `x`, `y`, `dir`,
                       `realm_id`, `exp`, `stones`, `kills`, `sect_id`, `sect_role`
                FROM `characters` WHERE `user_id`=@uid LIMIT 1;";
            cmd.Parameters.AddWithValue("@uid", userId);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return null;

            var uid = r.GetInt32("user_id").ToString();
            var ch = new CharModel
            {
                Id = r.GetInt32("id"),
                UserId = r.GetInt32("user_id"),
                Uid = uid,
                Name = r.GetString("name"),
                Appearance = SafeParseObject(r.GetString("appearance")),
                SaveData = SafeParseObject(r.GetString("save_data")),
                MapId = r.GetString("map_id"),
                ZoneId = r.GetInt32("zone_id"),
                X = r.GetInt32("x"),
                Y = r.GetInt32("y"),
                Dir = r.GetInt32("dir"),
                RealmId = r.GetString("realm_id"),
                Exp = r.GetInt64("exp"),
                Stones = r.GetInt64("stones"),
                Kills = r.GetInt32("kills"),
                SectId = r.IsDBNull(r.GetOrdinal("sect_id")) ? null : r.GetInt32("sect_id"),
                SectRole = r.IsDBNull(r.GetOrdinal("sect_role")) ? null : r.GetString("sect_role")
            };
            ch.SyncFieldsToSaveData();
            ch.RecalculateStats(refill: true);
            return ch;
        }

        public static bool IsNameExist(string name)
        {
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM `characters` WHERE LOWER(`name`)=LOWER(@n) LIMIT 1;";
            cmd.Parameters.AddWithValue("@n", (name ?? "").Trim());
            return cmd.ExecuteScalar() != null;
        }

        public static (CharModel ch, string error) Create(Model.Character.Player player, JObject appearance)
        {
            var rawName = (appearance?.Value<string>("name") ?? player.Username ?? "").Trim();
            if (rawName.Length < 2 || rawName.Length > 24)
                return (null, "Đạo hiệu phải từ 2 đến 24 ký tự.");

            if (IsNameExist(rawName))
                return (null, "Đạo hiệu này đã có người sử dụng.");

            var map = Cache.Gi().GetMap("tan_vien");
            int tile = Cache.Gi().TileSize;
            int spawnX = (map?.Spawn?.Tx ?? 8) * tile + tile / 2;
            int spawnY = (map?.Spawn?.Ty ?? 26) * tile + tile - 4;

            var outfit = appearance?.Value<string>("outfit");
            var saveData = CharModel.CreateDefaultSave(outfit);
            var appCopy = appearance != null ? (JObject)appearance.DeepClone() : new JObject();
            appCopy["name"] = rawName;
            appCopy["realmId"] = "pham_nhan";
            appCopy["realm"] = Cache.Gi().GetRealm("pham_nhan").Name;

            var ch = new CharModel
            {
                UserId = player.Id,
                Uid = player.Uid,
                Name = rawName,
                Player = player,
                Appearance = appCopy,
                SaveData = saveData,
                MapId = "tan_vien",
                ZoneId = 1,
                X = spawnX,
                Y = spawnY,
                Dir = 0,
                RealmId = "pham_nhan",
                Exp = 0,
                Stones = 0,
                Kills = 0
            };
            ch.RecalculateStats(refill: true);

            try
            {
                using var conn = DbContext.gI().OpenData();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT INTO `characters`
                    (`user_id`, `name`, `appearance`, `save_data`, `map_id`, `zone_id`, `x`, `y`, `dir`, `realm_id`, `exp`, `stones`, `kills`)
                    VALUES
                    (@userId, @name, @app, @save, @mapId, @zoneId, @x, @y, @dir, @realmId, @exp, @stones, @kills);
                    SELECT LAST_INSERT_ID();";
                cmd.Parameters.AddWithValue("@userId", ch.UserId);
                cmd.Parameters.AddWithValue("@name", ch.Name);
                cmd.Parameters.AddWithValue("@app", ch.Appearance.ToString(Formatting.None));
                cmd.Parameters.AddWithValue("@save", ch.SaveData.ToString(Formatting.None));
                cmd.Parameters.AddWithValue("@mapId", ch.MapId);
                cmd.Parameters.AddWithValue("@zoneId", ch.ZoneId);
                cmd.Parameters.AddWithValue("@x", ch.X);
                cmd.Parameters.AddWithValue("@y", ch.Y);
                cmd.Parameters.AddWithValue("@dir", ch.Dir);
                cmd.Parameters.AddWithValue("@realmId", ch.RealmId);
                cmd.Parameters.AddWithValue("@exp", ch.Exp);
                cmd.Parameters.AddWithValue("@stones", ch.Stones);
                cmd.Parameters.AddWithValue("@kills", ch.Kills);
                ch.Id = Convert.ToInt32(cmd.ExecuteScalar());
                return (ch, null);
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return (null, "Đạo hiệu này đã có người sử dụng.");
            }
        }

        public static void Update(CharModel ch)
        {
            if (ch == null || ch.Id <= 0) return;
            try
            {
                ch.SyncFieldsToSaveData();
                string appJson;
                string saveJson;
                lock (ch.InventoryLock)
                {
                    appJson = ch.Appearance.ToString(Formatting.None);
                    saveJson = ch.SaveData.ToString(Formatting.None);
                }
                using var conn = DbContext.gI().OpenData();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    UPDATE `characters` SET
                        `appearance`=@app,
                        `save_data`=@save,
                        `map_id`=@mapId,
                        `zone_id`=@zoneId,
                        `x`=@x,
                        `y`=@y,
                        `dir`=@dir,
                        `realm_id`=@realmId,
                        `exp`=@exp,
                        `stones`=@stones,
                        `kills`=@kills,
                        `sect_id`=@sectId,
                        `sect_role`=@sectRole
                    WHERE `id`=@id;";
                cmd.Parameters.AddWithValue("@app", appJson);
                cmd.Parameters.AddWithValue("@save", saveJson);
                cmd.Parameters.AddWithValue("@mapId", ch.MapId);
                cmd.Parameters.AddWithValue("@zoneId", ch.ZoneId);
                cmd.Parameters.AddWithValue("@x", ch.X);
                cmd.Parameters.AddWithValue("@y", ch.Y);
                cmd.Parameters.AddWithValue("@dir", ch.Dir);
                cmd.Parameters.AddWithValue("@realmId", ch.RealmId);
                cmd.Parameters.AddWithValue("@exp", ch.Exp);
                cmd.Parameters.AddWithValue("@stones", ch.Stones);
                cmd.Parameters.AddWithValue("@kills", ch.Kills);
                cmd.Parameters.AddWithValue("@sectId", (object)ch.SectId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@sectRole", (object)ch.SectRole ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@id", ch.Id);
                cmd.ExecuteNonQuery();
                ch.Dirty = false;
            }
            catch (Exception ex)
            {
                Server.Gi().Logger.Error($"CharacterDB.Update({ch.Name}) error", ex);
            }
        }

        public static List<TopRankRow> GetTopLeaderboard(int limit = 20)
        {
            var list = new List<TopRankRow>();
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT `user_id`, `name`, `realm_id`, `exp`, `stones`, `kills`
                FROM `characters`
                ORDER BY `exp` DESC, `kills` DESC
                LIMIT @lim;";
            cmd.Parameters.AddWithValue("@lim", limit);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new TopRankRow
                {
                    Uid = r.GetInt32("user_id").ToString(),
                    Name = r.GetString("name"),
                    RealmId = r.GetString("realm_id"),
                    Exp = r.GetInt64("exp"),
                    Stones = r.GetInt64("stones"),
                    Kills = r.GetInt32("kills")
                });
            }
            return list;
        }

        private static JObject SafeParseObject(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return new JObject();
            try { return JObject.Parse(raw); }
            catch { return new JObject(); }
        }
    }
}
