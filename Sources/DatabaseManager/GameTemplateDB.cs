using System;
using System.Collections.Generic;
using MySql.Data.MySqlClient;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Threading;
using TuTien2D_Server.Model.Data;

namespace TuTien2D_Server.DatabaseManager
{
    /// <summary>
    /// Quản lý 10 bảng dữ liệu game template trong MySQL `tutien2d` (giống database data của NRO KHACHHANGVIP).
    /// Tự động tạo bảng, tự seed lần đầu từ RES/game-data.json nếu bảng rỗng, và nạp trực tiếp từ MySQL vào Cache!
    /// </summary>
    public static class GameTemplateDB
    {
        public static void EnsureTablesAndSeed(GameDataRoot fallbackJson)
        {
            using var conn = DbContext.gI().OpenData();
            EnsureSchema(conn);

            if (CountRows(conn, "game_maps") == 0 && fallbackJson?.Maps != null)
                SeedMaps(conn, fallbackJson.Maps.Values);
            else if (fallbackJson?.Maps != null)
                SyncMapSpawns(conn, fallbackJson.Maps.Values);
            if (CountRows(conn, "game_monsters") == 0 && fallbackJson?.Enemies != null)
                SeedMonsters(conn, fallbackJson.Enemies.Values);
            if (CountRows(conn, "game_realms") == 0 && fallbackJson?.Realms != null)
                SeedRealms(conn, fallbackJson.Realms);
            else if (fallbackJson?.Realms != null)
                SyncRealmsFromJson(conn, fallbackJson.Realms);
            if (CountRows(conn, "game_items") == 0 && fallbackJson?.Items != null)
                SeedItems(conn, fallbackJson.Items.Values);
            else if (fallbackJson?.Items != null)
                SyncItemsFromJson(conn, fallbackJson.Items.Values);
            if (CountRows(conn, "game_skills") == 0 && fallbackJson?.Skills != null)
                SeedSkills(conn, fallbackJson.Skills.Values);
            if (CountRows(conn, "game_seeds") == 0 && fallbackJson?.Seeds != null)
                SeedSeeds(conn, fallbackJson.Seeds.Values);
            if (CountRows(conn, "game_food_shop") == 0 && fallbackJson?.FoodShop != null)
                SeedFoodShop(conn, fallbackJson.FoodShop.Values);
            if (CountRows(conn, "game_talismans") == 0 && fallbackJson?.Talismans != null)
                SeedTalismans(conn, fallbackJson.Talismans.Values);
            if (CountRows(conn, "game_brew_recipes") == 0 && fallbackJson?.BrewRecipes != null)
                SeedBrewRecipes(conn, fallbackJson.BrewRecipes.Values);
            if (CountRows(conn, "game_forge_recipes") == 0 && fallbackJson?.ForgeRecipes != null)
                SeedForgeRecipes(conn, fallbackJson.ForgeRecipes.Values);
        }

        public static void LoadAllIntoCache()
        {
            var cache = Cache.Gi();
            using var conn = DbContext.gI().OpenData();

            cache.Maps = LoadMaps(conn);
            cache.Enemies = LoadMonsters(conn);
            cache.Realms = LoadRealms(conn);
            cache.RealmsById.Clear();
            for (int i = 0; i < cache.Realms.Count; i++)
            {
                cache.Realms[i].Index = i;
                cache.RealmsById[cache.Realms[i].Id] = cache.Realms[i];
            }
            cache.Items = LoadItems(conn);
            foreach (var it in cache.Items.Values)
            {
                if (!string.IsNullOrWhiteSpace(it.OptionsJson))
                    ApplyItemOptionsToSoStats(it);
            }
            cache.Skills = LoadSkills(conn);
            cache.Seeds = LoadSeeds(conn);
            cache.FoodShop = LoadFoodShop(conn);
            cache.Talismans = LoadTalismans(conn);
            cache.BrewRecipes = LoadBrewRecipes(conn);
            cache.ForgeRecipes = LoadForgeRecipes(conn);

            Server.Gi().Logger.Print(
                $"Loaded MySQL Game Templates: {cache.Maps.Count} maps, {cache.Enemies.Count} monsters, " +
                $"{cache.Realms.Count} realms, {cache.Items.Count} items, {cache.Skills.Count} skills, " +
                $"{cache.ForgeRecipes.Count} forge, {cache.BrewRecipes.Count} brew, {cache.Seeds.Count} seeds."
            );
        }

        public static void UpdateMonster(EnemyTemplate m)
        {
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                UPDATE `game_monsters` SET
                    `name`=@name, `level`=@lv, `hp`=@hp, `exp`=@exp, `speed`=@spd,
                    `contact_dmg`=@dmg, `respawn_sec`=@rs, `is_boss`=@boss
                WHERE `id`=@id;";
            cmd.Parameters.AddWithValue("@name", m.Name);
            cmd.Parameters.AddWithValue("@lv", m.Level);
            cmd.Parameters.AddWithValue("@hp", m.Hp);
            cmd.Parameters.AddWithValue("@exp", m.Exp);
            cmd.Parameters.AddWithValue("@spd", m.Speed);
            cmd.Parameters.AddWithValue("@dmg", m.ContactDmg);
            cmd.Parameters.AddWithValue("@rs", m.RespawnSec);
            cmd.Parameters.AddWithValue("@boss", m.IsBoss ? 1 : 0);
            cmd.Parameters.AddWithValue("@id", m.Id);
            cmd.ExecuteNonQuery();
            Cache.Gi().Enemies[m.Id] = m;
        }

        public static void ApplyItemOptionsToSoStats(ItemTemplate it)
        {
            if (it == null || string.IsNullOrWhiteSpace(it.Id)) return;
            var so = Cache.Gi().SoStats;
            if (so == null) return;
            var d = so["d"] as JObject;
            if (d == null)
            {
                d = new JObject();
                so["d"] = d;
            }

            JObject merged = d[it.Id] is JObject existing ? (JObject)existing.DeepClone() : new JObject();
            if (!string.IsNullOrWhiteSpace(it.OptionsJson))
            {
                try
                {
                    var parsed = JObject.Parse(it.OptionsJson);
                    merged = parsed;
                }
                catch { }
            }

            void SyncInt(string key, int val)
            {
                if (val != 0) merged[key] = val;
                else merged.Remove(key);
            }
            SyncInt("atkBonus", it.AtkBonus);
            SyncInt("hpBonus", it.HpBonus);
            SyncInt("mpBonus", it.MpBonus);
            SyncInt("bpBonus", it.BpBonus);

            if (merged.Count > 0) d[it.Id] = merged;
            else d.Remove(it.Id);
        }

        public static void UpdateItem(ItemTemplate it)
        {
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                UPDATE `game_items` SET
                    `name`=@name, `slot`=@slot, `type`=@type, `require_realm`=@rr, `price`=@p, `sell`=@s,
                    `atk_bonus`=@atk, `hp_bonus`=@hp, `mp_bonus`=@mp, `bp_bonus`=@bp,
                    `heal_hp`=@hh, `heal_mp`=@hm, `options_json`=@opt
                WHERE `id`=@id;";
            cmd.Parameters.AddWithValue("@name", it.Name ?? it.Id);
            cmd.Parameters.AddWithValue("@slot", it.Slot ?? "");
            cmd.Parameters.AddWithValue("@type", it.Type ?? "");
            cmd.Parameters.AddWithValue("@rr", it.RequireRealm ?? "");
            cmd.Parameters.AddWithValue("@p", it.Price);
            cmd.Parameters.AddWithValue("@s", it.Sell);
            cmd.Parameters.AddWithValue("@atk", it.AtkBonus);
            cmd.Parameters.AddWithValue("@hp", it.HpBonus);
            cmd.Parameters.AddWithValue("@mp", it.MpBonus);
            cmd.Parameters.AddWithValue("@bp", it.BpBonus);
            cmd.Parameters.AddWithValue("@hh", it.HealHp);
            cmd.Parameters.AddWithValue("@hm", it.HealMp);
            cmd.Parameters.AddWithValue("@opt", string.IsNullOrWhiteSpace(it.OptionsJson) ? (object)DBNull.Value : it.OptionsJson);
            cmd.Parameters.AddWithValue("@id", it.Id);
            cmd.ExecuteNonQuery();
            Cache.Gi().Items[it.Id] = it;
            ApplyItemOptionsToSoStats(it);
        }

        public static void CreateItem(ItemTemplate it)
        {
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                INSERT INTO `game_items`
                    (`id`,`name`,`slot`,`type`,`require_realm`,`price`,`sell`,`atk_bonus`,`hp_bonus`,`mp_bonus`,`bp_bonus`,`heal_hp`,`heal_mp`,`options_json`)
                VALUES (@id,@name,@slot,@type,@rr,@p,@s,@atk,@hp,@mp,@bp,@hh,@hm,@opt);";
            cmd.Parameters.AddWithValue("@id", it.Id);
            cmd.Parameters.AddWithValue("@name", it.Name ?? it.Id);
            cmd.Parameters.AddWithValue("@slot", it.Slot ?? "");
            cmd.Parameters.AddWithValue("@type", it.Type ?? "");
            cmd.Parameters.AddWithValue("@rr", it.RequireRealm ?? "");
            cmd.Parameters.AddWithValue("@p", it.Price);
            cmd.Parameters.AddWithValue("@s", it.Sell);
            cmd.Parameters.AddWithValue("@atk", it.AtkBonus);
            cmd.Parameters.AddWithValue("@hp", it.HpBonus);
            cmd.Parameters.AddWithValue("@mp", it.MpBonus);
            cmd.Parameters.AddWithValue("@bp", it.BpBonus);
            cmd.Parameters.AddWithValue("@hh", it.HealHp);
            cmd.Parameters.AddWithValue("@hm", it.HealMp);
            cmd.Parameters.AddWithValue("@opt", string.IsNullOrWhiteSpace(it.OptionsJson) ? (object)DBNull.Value : it.OptionsJson);
            cmd.ExecuteNonQuery();
            Cache.Gi().Items[it.Id] = it;
            ApplyItemOptionsToSoStats(it);
        }

        public static void DeleteItem(string id)
        {
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM `game_items` WHERE `id`=@id;";
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();
            Cache.Gi().Items.Remove(id);
            if (Cache.Gi().SoStats?["d"] is JObject d)
                d.Remove(id);
        }

        public static void UpdateRealm(RealmTemplate r)
        {
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                UPDATE `game_realms` SET
                    `name`=@name, `hp_max`=@hp, `mp_max`=@mp, `sp_max`=@sp, `bp_max`=@bp, `exp_max`=@exp, `can_meditate`=@cm
                WHERE `id`=@id;";
            cmd.Parameters.AddWithValue("@name", r.Name);
            cmd.Parameters.AddWithValue("@hp", r.HpMax);
            cmd.Parameters.AddWithValue("@mp", r.MpMax);
            cmd.Parameters.AddWithValue("@sp", r.SpMax);
            cmd.Parameters.AddWithValue("@bp", r.BpMax);
            cmd.Parameters.AddWithValue("@exp", r.ExpMax);
            cmd.Parameters.AddWithValue("@cm", r.CanMeditate ? 1 : 0);
            cmd.Parameters.AddWithValue("@id", r.Id);
            cmd.ExecuteNonQuery();
            Cache.Gi().RealmsById[r.Id] = r;
            var idx = Cache.Gi().Realms.FindIndex(x => x.Id == r.Id);
            if (idx >= 0) Cache.Gi().Realms[idx] = r;
        }

        public static void UpdateMap(string id, string name, int zones, bool safe)
        {
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE `game_maps` SET `name`=@n, `zones`=@z, `safe`=@s WHERE `id`=@id;";
            cmd.Parameters.AddWithValue("@n", name);
            cmd.Parameters.AddWithValue("@z", Math.Clamp(zones, 1, 20));
            cmd.Parameters.AddWithValue("@s", safe ? 1 : 0);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();
            if (Cache.Gi().Maps.TryGetValue(id, out var m))
            {
                m.Name = name;
                m.Zones = Math.Clamp(zones, 1, 20);
                m.Safe = safe;
            }
        }

        private static int CountRows(MySqlConnection conn, string table)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT COUNT(*) FROM `{table}`;";
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        private static void EnsureSchema(MySqlConnection conn)
        {
            string[] ddl =
            {
                @"CREATE TABLE IF NOT EXISTS `game_maps` (
                  `id` VARCHAR(64) NOT NULL, `name` VARCHAR(128) NOT NULL, `cols` INT NOT NULL DEFAULT 40, `rows` INT NOT NULL DEFAULT 30,
                  `tile_size` INT NOT NULL DEFAULT 32, `zones` INT NOT NULL DEFAULT 3, `spawn_tx` INT NOT NULL DEFAULT 8, `spawn_ty` INT NOT NULL DEFAULT 26,
                  `safe` TINYINT(1) NOT NULL DEFAULT 0, `portals_json` LONGTEXT NOT NULL, `enemies_json` LONGTEXT NOT NULL, PRIMARY KEY (`id`)
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;",
                @"CREATE TABLE IF NOT EXISTS `game_monsters` (
                  `id` VARCHAR(64) NOT NULL, `name` VARCHAR(128) NOT NULL, `level` INT NOT NULL DEFAULT 1, `hp` INT NOT NULL DEFAULT 30,
                  `exp` INT NOT NULL DEFAULT 5, `speed` DOUBLE NOT NULL DEFAULT 40, `aggro` DOUBLE NOT NULL DEFAULT 0,
                  `wander_radius` DOUBLE NOT NULL DEFAULT 24, `contact_dmg` INT NOT NULL DEFAULT 4, `respawn_sec` INT NOT NULL DEFAULT 12,
                  `is_boss` TINYINT(1) NOT NULL DEFAULT 0, PRIMARY KEY (`id`)
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;",
                @"CREATE TABLE IF NOT EXISTS `game_realms` (
                  `realm_index` INT NOT NULL, `id` VARCHAR(64) NOT NULL, `name` VARCHAR(128) NOT NULL, `hp_max` INT NOT NULL DEFAULT 100,
                  `mp_max` INT NOT NULL DEFAULT 100, `sp_max` INT NOT NULL DEFAULT 30, `bp_max` INT NOT NULL DEFAULT 50,
                  `exp_max` BIGINT NOT NULL DEFAULT 100, `can_meditate` TINYINT(1) NOT NULL DEFAULT 1, PRIMARY KEY (`id`), UNIQUE KEY `uq_realm_idx` (`realm_index`)
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;",
                @"CREATE TABLE IF NOT EXISTS `game_items` (
                  `id` VARCHAR(64) NOT NULL, `name` VARCHAR(128) NOT NULL, `slot` VARCHAR(32) NOT NULL DEFAULT '', `type` VARCHAR(32) NOT NULL DEFAULT '',
                  `require_realm` VARCHAR(64) NOT NULL DEFAULT '', `price` INT NOT NULL DEFAULT 0, `sell` INT NOT NULL DEFAULT 0,
                  `atk_bonus` INT NOT NULL DEFAULT 0, `hp_bonus` INT NOT NULL DEFAULT 0, `mp_bonus` INT NOT NULL DEFAULT 0,
                  `bp_bonus` INT NOT NULL DEFAULT 0, `heal_hp` INT NOT NULL DEFAULT 0, `heal_mp` INT NOT NULL DEFAULT 0, PRIMARY KEY (`id`)
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;",
                @"CREATE TABLE IF NOT EXISTS `game_skills` (
                  `id` VARCHAR(64) NOT NULL, `name` VARCHAR(128) NOT NULL, `mp_cost` INT NOT NULL DEFAULT 10, `cd` DOUBLE NOT NULL DEFAULT 2.0,
                  `skill_range` DOUBLE NOT NULL DEFAULT 160, `power` DOUBLE NOT NULL DEFAULT 1.4, `shape` VARCHAR(32) NOT NULL DEFAULT 'single', PRIMARY KEY (`id`)
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;",
                @"CREATE TABLE IF NOT EXISTS `game_seeds` (
                  `seed_id` VARCHAR(64) NOT NULL, `crop_id` VARCHAR(64) NOT NULL, `grow_sec` INT NOT NULL DEFAULT 300,
                  `wet_sec` INT NOT NULL DEFAULT 60, `tier` VARCHAR(64) NOT NULL DEFAULT '', PRIMARY KEY (`seed_id`)
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;",
                @"CREATE TABLE IF NOT EXISTS `game_food_shop` (
                  `item_id` VARCHAR(64) NOT NULL, `cost` INT NOT NULL DEFAULT 100, `per_day` INT NOT NULL DEFAULT 0, PRIMARY KEY (`item_id`)
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;",
                @"CREATE TABLE IF NOT EXISTS `game_talismans` (
                  `id` VARCHAR(64) NOT NULL, `item_id` VARCHAR(64) NOT NULL, `name` VARCHAR(128) NOT NULL, `sp` INT NOT NULL DEFAULT 0,
                  `cooldown` DOUBLE NOT NULL DEFAULT 10, `restore_mp` INT NOT NULL DEFAULT 0, `shield` INT NOT NULL DEFAULT 0,
                  `speed_mult` DOUBLE NOT NULL DEFAULT 1.0, `duration` DOUBLE NOT NULL DEFAULT 0, `cost` INT NOT NULL DEFAULT 50, PRIMARY KEY (`item_id`)
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;",
                @"CREATE TABLE IF NOT EXISTS `game_brew_recipes` (
                  `id` VARCHAR(64) NOT NULL, `name` VARCHAR(128) NOT NULL, `stones` INT NOT NULL DEFAULT 0, `ingredients_json` TEXT NOT NULL, PRIMARY KEY (`id`)
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;",
                @"CREATE TABLE IF NOT EXISTS `game_forge_recipes` (
                  `id` VARCHAR(64) NOT NULL, `name` VARCHAR(128) NOT NULL, `stones` INT NOT NULL DEFAULT 0, `ore` INT NOT NULL DEFAULT 0,
                  `require_realm` VARCHAR(64) NOT NULL DEFAULT '', `slot` VARCHAR(32) NOT NULL DEFAULT '', PRIMARY KEY (`id`)
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;"
            };
            foreach (var sql in ddl)
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = sql;
                cmd.ExecuteNonQuery();
            }

            // Đảm bảo cột options_json tồn tại trên game_items (lưu đầy đủ các option mở rộng như spBonus, mpRegen, lifesteal, poison, fly...)
            try
            {
                using var checkCmd = conn.CreateCommand();
                checkCmd.CommandText = @"
                    SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'game_items' AND COLUMN_NAME = 'options_json';";
                if (Convert.ToInt32(checkCmd.ExecuteScalar()) == 0)
                {
                    using var alterCmd = conn.CreateCommand();
                    alterCmd.CommandText = "ALTER TABLE `game_items` ADD COLUMN `options_json` LONGTEXT NULL;";
                    alterCmd.ExecuteNonQuery();
                }
            }
            catch { }
        }

        private static void SeedMaps(MySqlConnection conn, IEnumerable<MapTemplate> rows)
        {
            using var tx = conn.BeginTransaction();
            foreach (var m in rows)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = @"INSERT IGNORE INTO `game_maps`
                    (`id`,`name`,`cols`,`rows`,`tile_size`,`zones`,`spawn_tx`,`spawn_ty`,`safe`,`portals_json`,`enemies_json`)
                    VALUES (@id,@n,@c,@r,@ts,@z,@sx,@sy,@sf,@pj,@ej);";
                cmd.Parameters.AddWithValue("@id", m.Id);
                cmd.Parameters.AddWithValue("@n", m.Name ?? m.Id);
                cmd.Parameters.AddWithValue("@c", m.Cols);
                cmd.Parameters.AddWithValue("@r", m.Rows);
                cmd.Parameters.AddWithValue("@ts", m.TileSize);
                cmd.Parameters.AddWithValue("@z", m.Zones > 0 ? m.Zones : 3);
                cmd.Parameters.AddWithValue("@sx", m.Spawn?.Tx ?? 8);
                cmd.Parameters.AddWithValue("@sy", m.Spawn?.Ty ?? 26);
                cmd.Parameters.AddWithValue("@sf", m.Safe ? 1 : 0);
                cmd.Parameters.AddWithValue("@pj", JsonConvert.SerializeObject(m.Portals ?? new()));
                cmd.Parameters.AddWithValue("@ej", JsonConvert.SerializeObject(m.Enemies ?? new()));
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        private static void SyncMapSpawns(MySqlConnection conn, IEnumerable<MapTemplate> rows)
        {
            using var tx = conn.BeginTransaction();
            foreach (var m in rows)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = @"INSERT INTO `game_maps`
                    (`id`,`name`,`cols`,`rows`,`tile_size`,`zones`,`spawn_tx`,`spawn_ty`,`safe`,`portals_json`,`enemies_json`)
                    VALUES (@id,@n,@c,@r,@ts,@z,@sx,@sy,@sf,@pj,@ej)
                    ON DUPLICATE KEY UPDATE `cols`=@c, `rows`=@r, `spawn_tx`=@sx, `spawn_ty`=@sy;";
                cmd.Parameters.AddWithValue("@id", m.Id);
                cmd.Parameters.AddWithValue("@n", m.Name ?? m.Id);
                cmd.Parameters.AddWithValue("@c", m.Cols);
                cmd.Parameters.AddWithValue("@r", m.Rows);
                cmd.Parameters.AddWithValue("@ts", m.TileSize > 0 ? m.TileSize : 32);
                cmd.Parameters.AddWithValue("@z", m.Zones > 0 ? m.Zones : 3);
                cmd.Parameters.AddWithValue("@sx", m.Spawn?.Tx ?? 8);
                cmd.Parameters.AddWithValue("@sy", m.Spawn?.Ty ?? 26);
                cmd.Parameters.AddWithValue("@sf", m.Safe ? 1 : 0);
                cmd.Parameters.AddWithValue("@pj", JsonConvert.SerializeObject(m.Portals ?? new()));
                cmd.Parameters.AddWithValue("@ej", JsonConvert.SerializeObject(m.Enemies ?? new()));
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        private static void SyncRealmsFromJson(MySqlConnection conn, List<RealmTemplate> rows)
        {
            // Tự đồng bộ bảng game_realms nếu MySQL đang chứa dữ liệu cũ bị phẳng (<= 200) hoặc quá cao (> 2000 ở Kết Đan)
            int maxHpInDb = 0;
            using (var checkCmd = conn.CreateCommand())
            {
                checkCmd.CommandText = "SELECT IFNULL(MAX(`hp_max`), 0) FROM `game_realms`;";
                maxHpInDb = Convert.ToInt32(checkCmd.ExecuteScalar());
            }
            if (maxHpInDb >= 1200 && maxHpInDb <= 2000) return;

            using var tx = conn.BeginTransaction();
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = @"UPDATE `game_realms` SET
                    `realm_index`=@idx, `name`=@n, `hp_max`=@hp, `mp_max`=@mp, `sp_max`=@sp, `bp_max`=@bp, `exp_max`=@exp, `can_meditate`=@cm
                    WHERE `id`=@id;";
                cmd.Parameters.AddWithValue("@idx", i);
                cmd.Parameters.AddWithValue("@n", r.Name ?? r.Id);
                cmd.Parameters.AddWithValue("@hp", r.HpMax);
                cmd.Parameters.AddWithValue("@mp", r.MpMax);
                cmd.Parameters.AddWithValue("@sp", r.SpMax);
                cmd.Parameters.AddWithValue("@bp", r.BpMax);
                cmd.Parameters.AddWithValue("@exp", r.ExpMax);
                cmd.Parameters.AddWithValue("@cm", r.CanMeditate ? 1 : 0);
                cmd.Parameters.AddWithValue("@id", r.Id);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
            Server.Gi().Logger.Print($"[GameTemplateDB] Auto-synced progressive realm stats for {rows.Count} realms into MySQL.");
        }

        private static void SyncItemsFromJson(MySqlConnection conn, IEnumerable<ItemTemplate> rows)
        {
            // Tự đồng bộ chỉ số trang bị vào game_items nếu MySQL đang chứa toàn bộ atk_bonus = 0 và hp_bonus = 0
            int maxBonus = 0;
            using (var chk = conn.CreateCommand())
            {
                chk.CommandText = "SELECT IFNULL(MAX(GREATEST(`atk_bonus`, `hp_bonus`, `mp_bonus`, `bp_bonus`)), 0) FROM `game_items`;";
                maxBonus = Convert.ToInt32(chk.ExecuteScalar());
            }
            if (maxBonus > 0) return;

            int updated = 0;
            using var tx = conn.BeginTransaction();
            foreach (var it in rows)
            {
                if (it.AtkBonus == 0 && it.HpBonus == 0 && it.MpBonus == 0 && it.BpBonus == 0) continue;
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = @"UPDATE `game_items` SET
                    `atk_bonus`=@atk, `hp_bonus`=@hp, `mp_bonus`=@mp, `bp_bonus`=@bp
                    WHERE `id`=@id;";
                cmd.Parameters.AddWithValue("@atk", it.AtkBonus);
                cmd.Parameters.AddWithValue("@hp", it.HpBonus);
                cmd.Parameters.AddWithValue("@mp", it.MpBonus);
                cmd.Parameters.AddWithValue("@bp", it.BpBonus);
                cmd.Parameters.AddWithValue("@id", it.Id);
                updated += cmd.ExecuteNonQuery();
            }
            tx.Commit();
            Server.Gi().Logger.Print($"[GameTemplateDB] Auto-synced equipment stats for {updated} items into MySQL.");
        }

        private static void SeedMonsters(MySqlConnection conn, IEnumerable<EnemyTemplate> rows)
        {
            using var tx = conn.BeginTransaction();
            foreach (var e in rows)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = @"INSERT IGNORE INTO `game_monsters`
                    (`id`,`name`,`level`,`hp`,`exp`,`speed`,`aggro`,`wander_radius`,`contact_dmg`,`respawn_sec`,`is_boss`)
                    VALUES (@id,@n,@lv,@hp,@exp,@spd,@ag,@wr,@dmg,@rs,@b);";
                cmd.Parameters.AddWithValue("@id", e.Id);
                cmd.Parameters.AddWithValue("@n", e.Name ?? e.Id);
                cmd.Parameters.AddWithValue("@lv", e.Level);
                cmd.Parameters.AddWithValue("@hp", e.Hp);
                cmd.Parameters.AddWithValue("@exp", e.Exp);
                cmd.Parameters.AddWithValue("@spd", e.Speed);
                cmd.Parameters.AddWithValue("@ag", e.Aggro);
                cmd.Parameters.AddWithValue("@wr", e.WanderRadius);
                cmd.Parameters.AddWithValue("@dmg", e.ContactDmg);
                cmd.Parameters.AddWithValue("@rs", e.RespawnSec);
                cmd.Parameters.AddWithValue("@b", e.IsBoss ? 1 : 0);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        private static void SeedRealms(MySqlConnection conn, List<RealmTemplate> rows)
        {
            using var tx = conn.BeginTransaction();
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = @"INSERT IGNORE INTO `game_realms`
                    (`realm_index`,`id`,`name`,`hp_max`,`mp_max`,`sp_max`,`bp_max`,`exp_max`,`can_meditate`)
                    VALUES (@idx,@id,@n,@hp,@mp,@sp,@bp,@exp,@cm);";
                cmd.Parameters.AddWithValue("@idx", i);
                cmd.Parameters.AddWithValue("@id", r.Id);
                cmd.Parameters.AddWithValue("@n", r.Name ?? r.Id);
                cmd.Parameters.AddWithValue("@hp", r.HpMax);
                cmd.Parameters.AddWithValue("@mp", r.MpMax);
                cmd.Parameters.AddWithValue("@sp", r.SpMax);
                cmd.Parameters.AddWithValue("@bp", r.BpMax);
                cmd.Parameters.AddWithValue("@exp", r.ExpMax);
                cmd.Parameters.AddWithValue("@cm", r.CanMeditate ? 1 : 0);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        private static void SeedItems(MySqlConnection conn, IEnumerable<ItemTemplate> rows)
        {
            using var tx = conn.BeginTransaction();
            foreach (var it in rows)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = @"INSERT IGNORE INTO `game_items`
                    (`id`,`name`,`slot`,`type`,`require_realm`,`price`,`sell`,`atk_bonus`,`hp_bonus`,`mp_bonus`,`bp_bonus`,`heal_hp`,`heal_mp`)
                    VALUES (@id,@n,@sl,@tp,@rr,@p,@s,@atk,@hp,@mp,@bp,@hh,@hm);";
                cmd.Parameters.AddWithValue("@id", it.Id);
                cmd.Parameters.AddWithValue("@n", it.Name ?? it.Id);
                cmd.Parameters.AddWithValue("@sl", it.Slot ?? "");
                cmd.Parameters.AddWithValue("@tp", it.Type ?? "");
                cmd.Parameters.AddWithValue("@rr", it.RequireRealm ?? "");
                cmd.Parameters.AddWithValue("@p", it.Price);
                cmd.Parameters.AddWithValue("@s", it.Sell);
                cmd.Parameters.AddWithValue("@atk", it.AtkBonus);
                cmd.Parameters.AddWithValue("@hp", it.HpBonus);
                cmd.Parameters.AddWithValue("@mp", it.MpBonus);
                cmd.Parameters.AddWithValue("@bp", it.BpBonus);
                cmd.Parameters.AddWithValue("@hh", it.HealHp);
                cmd.Parameters.AddWithValue("@hm", it.HealMp);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        private static void SeedSkills(MySqlConnection conn, IEnumerable<SkillTemplate> rows)
        {
            using var tx = conn.BeginTransaction();
            foreach (var sk in rows)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = @"INSERT IGNORE INTO `game_skills` (`id`,`name`,`mp_cost`,`cd`,`skill_range`,`power`,`shape`)
                    VALUES (@id,@n,@mp,@cd,@r,@pw,@sh);";
                cmd.Parameters.AddWithValue("@id", sk.Id);
                cmd.Parameters.AddWithValue("@n", sk.Name ?? sk.Id);
                cmd.Parameters.AddWithValue("@mp", sk.MpCost);
                cmd.Parameters.AddWithValue("@cd", sk.Cd);
                cmd.Parameters.AddWithValue("@r", sk.Range);
                cmd.Parameters.AddWithValue("@pw", sk.Power);
                cmd.Parameters.AddWithValue("@sh", sk.Shape ?? "single");
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        private static void SeedSeeds(MySqlConnection conn, IEnumerable<SeedTemplate> rows)
        {
            using var tx = conn.BeginTransaction();
            foreach (var s in rows)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "INSERT IGNORE INTO `game_seeds` (`seed_id`,`crop_id`,`grow_sec`,`wet_sec`,`tier`) VALUES (@s,@c,@g,@w,@t);";
                cmd.Parameters.AddWithValue("@s", s.Seed);
                cmd.Parameters.AddWithValue("@c", s.Crop);
                cmd.Parameters.AddWithValue("@g", s.GrowSec);
                cmd.Parameters.AddWithValue("@w", s.WetSec);
                cmd.Parameters.AddWithValue("@t", s.Tier ?? "");
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        private static void SeedFoodShop(MySqlConnection conn, IEnumerable<FoodShopItem> rows)
        {
            using var tx = conn.BeginTransaction();
            foreach (var f in rows)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "INSERT IGNORE INTO `game_food_shop` (`item_id`,`cost`,`per_day`) VALUES (@id,@c,@p);";
                cmd.Parameters.AddWithValue("@id", f.Id);
                cmd.Parameters.AddWithValue("@c", f.Cost);
                cmd.Parameters.AddWithValue("@p", f.PerDay);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        private static void SeedTalismans(MySqlConnection conn, IEnumerable<TalismanTemplate> rows)
        {
            using var tx = conn.BeginTransaction();
            foreach (var t in rows)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = @"INSERT IGNORE INTO `game_talismans`
                    (`id`,`item_id`,`name`,`sp`,`cooldown`,`restore_mp`,`shield`,`speed_mult`,`duration`,`cost`)
                    VALUES (@id,@it,@n,@sp,@cd,@rm,@sh,@sm,@du,@c);";
                cmd.Parameters.AddWithValue("@id", t.Id);
                cmd.Parameters.AddWithValue("@it", t.Item);
                cmd.Parameters.AddWithValue("@n", t.Name ?? t.Id);
                cmd.Parameters.AddWithValue("@sp", t.Sp);
                cmd.Parameters.AddWithValue("@cd", t.Cooldown);
                cmd.Parameters.AddWithValue("@rm", t.RestoreMp);
                cmd.Parameters.AddWithValue("@sh", t.Shield);
                cmd.Parameters.AddWithValue("@sm", t.SpeedMult);
                cmd.Parameters.AddWithValue("@du", t.Duration);
                cmd.Parameters.AddWithValue("@c", t.Cost);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        private static void SeedBrewRecipes(MySqlConnection conn, IEnumerable<BrewRecipeTemplate> rows)
        {
            using var tx = conn.BeginTransaction();
            foreach (var b in rows)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "INSERT IGNORE INTO `game_brew_recipes` (`id`,`name`,`stones`,`ingredients_json`) VALUES (@id,@n,@s,@ij);";
                cmd.Parameters.AddWithValue("@id", b.Id);
                cmd.Parameters.AddWithValue("@n", b.Name ?? b.Id);
                cmd.Parameters.AddWithValue("@s", b.Stones);
                cmd.Parameters.AddWithValue("@ij", JsonConvert.SerializeObject(b.Ingredients ?? new()));
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        private static void SeedForgeRecipes(MySqlConnection conn, IEnumerable<ForgeRecipeTemplate> rows)
        {
            using var tx = conn.BeginTransaction();
            foreach (var fr in rows)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "INSERT IGNORE INTO `game_forge_recipes` (`id`,`name`,`stones`,`ore`,`require_realm`,`slot`) VALUES (@id,@n,@s,@o,@rr,@sl);";
                cmd.Parameters.AddWithValue("@id", fr.Id);
                cmd.Parameters.AddWithValue("@n", fr.Name ?? fr.Id);
                cmd.Parameters.AddWithValue("@s", fr.Stones);
                cmd.Parameters.AddWithValue("@o", fr.Ore);
                cmd.Parameters.AddWithValue("@rr", fr.RequireRealm ?? "");
                cmd.Parameters.AddWithValue("@sl", fr.Slot ?? "");
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        private static Dictionary<string, MapTemplate> LoadMaps(MySqlConnection conn)
        {
            var dict = new Dictionary<string, MapTemplate>();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM `game_maps`;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var id = r.GetString("id");
                dict[id] = new MapTemplate
                {
                    Id = id,
                    Name = r.GetString("name"),
                    Cols = r.GetInt32("cols"),
                    Rows = r.GetInt32("rows"),
                    TileSize = r.GetInt32("tile_size"),
                    Zones = r.GetInt32("zones"),
                    Spawn = new SpawnPoint { Tx = r.GetInt32("spawn_tx"), Ty = r.GetInt32("spawn_ty") },
                    Safe = r.GetInt32("safe") == 1,
                    Portals = JsonConvert.DeserializeObject<List<PortalTemplate>>(r.GetString("portals_json")) ?? new(),
                    Enemies = JsonConvert.DeserializeObject<List<MapEnemySpawn>>(r.GetString("enemies_json")) ?? new()
                };
            }
            return dict;
        }

        private static Dictionary<string, EnemyTemplate> LoadMonsters(MySqlConnection conn)
        {
            var dict = new Dictionary<string, EnemyTemplate>();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM `game_monsters`;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var id = r.GetString("id");
                dict[id] = new EnemyTemplate
                {
                    Id = id,
                    Name = r.GetString("name"),
                    Level = r.GetInt32("level"),
                    Hp = r.GetInt32("hp"),
                    Exp = r.GetInt32("exp"),
                    Speed = r.GetDouble("speed"),
                    Aggro = r.GetDouble("aggro"),
                    WanderRadius = r.GetDouble("wander_radius"),
                    ContactDmg = r.GetInt32("contact_dmg"),
                    RespawnSec = r.GetInt32("respawn_sec"),
                    IsBoss = r.GetInt32("is_boss") == 1
                };
            }
            return dict;
        }

        private static List<RealmTemplate> LoadRealms(MySqlConnection conn)
        {
            var list = new List<RealmTemplate>();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM `game_realms` ORDER BY `realm_index` ASC;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new RealmTemplate
                {
                    Index = r.GetInt32("realm_index"),
                    Id = r.GetString("id"),
                    Name = r.GetString("name"),
                    HpMax = r.GetInt32("hp_max"),
                    MpMax = r.GetInt32("mp_max"),
                    SpMax = r.GetInt32("sp_max"),
                    BpMax = r.GetInt32("bp_max"),
                    ExpMax = r.GetInt64("exp_max"),
                    CanMeditate = r.GetInt32("can_meditate") == 1
                });
            }
            return list;
        }

        private static Dictionary<string, ItemTemplate> LoadItems(MySqlConnection conn)
        {
            var dict = new Dictionary<string, ItemTemplate>();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM `game_items`;";
            using var r = cmd.ExecuteReader();
            int optOrd = -1;
            try { optOrd = r.GetOrdinal("options_json"); } catch { }
            while (r.Read())
            {
                var id = r.GetString("id");
                dict[id] = new ItemTemplate
                {
                    Id = id,
                    Name = r.GetString("name"),
                    Slot = r.GetString("slot"),
                    Type = r.GetString("type"),
                    RequireRealm = r.GetString("require_realm"),
                    Price = r.GetInt32("price"),
                    Sell = r.GetInt32("sell"),
                    AtkBonus = r.GetInt32("atk_bonus"),
                    HpBonus = r.GetInt32("hp_bonus"),
                    MpBonus = r.GetInt32("mp_bonus"),
                    BpBonus = r.GetInt32("bp_bonus"),
                    HealHp = r.GetInt32("heal_hp"),
                    HealMp = r.GetInt32("heal_mp"),
                    OptionsJson = (optOrd >= 0 && !r.IsDBNull(optOrd)) ? r.GetString(optOrd) : ""
                };
            }
            return dict;
        }

        private static Dictionary<string, SkillTemplate> LoadSkills(MySqlConnection conn)
        {
            var dict = new Dictionary<string, SkillTemplate>();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM `game_skills`;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var id = r.GetString("id");
                dict[id] = new SkillTemplate
                {
                    Id = id,
                    Name = r.GetString("name"),
                    MpCost = r.GetInt32("mp_cost"),
                    Cd = r.GetDouble("cd"),
                    Range = r.GetDouble("skill_range"),
                    Power = r.GetDouble("power"),
                    Shape = r.GetString("shape")
                };
            }
            return dict;
        }

        private static Dictionary<string, SeedTemplate> LoadSeeds(MySqlConnection conn)
        {
            var dict = new Dictionary<string, SeedTemplate>();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM `game_seeds`;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var id = r.GetString("seed_id");
                dict[id] = new SeedTemplate
                {
                    Seed = id,
                    Crop = r.GetString("crop_id"),
                    GrowSec = r.GetInt32("grow_sec"),
                    WetSec = r.GetInt32("wet_sec"),
                    Tier = r.GetString("tier")
                };
            }
            return dict;
        }

        private static Dictionary<string, FoodShopItem> LoadFoodShop(MySqlConnection conn)
        {
            var dict = new Dictionary<string, FoodShopItem>();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM `game_food_shop`;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var id = r.GetString("item_id");
                dict[id] = new FoodShopItem { Id = id, Cost = r.GetInt32("cost"), PerDay = r.GetInt32("per_day") };
            }
            return dict;
        }

        private static Dictionary<string, TalismanTemplate> LoadTalismans(MySqlConnection conn)
        {
            var dict = new Dictionary<string, TalismanTemplate>();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM `game_talismans`;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var item = r.GetString("item_id");
                dict[item] = new TalismanTemplate
                {
                    Id = r.GetString("id"),
                    Item = item,
                    Name = r.GetString("name"),
                    Sp = r.GetInt32("sp"),
                    Cooldown = r.GetDouble("cooldown"),
                    RestoreMp = r.GetInt32("restore_mp"),
                    Shield = r.GetInt32("shield"),
                    SpeedMult = r.GetDouble("speed_mult"),
                    Duration = r.GetDouble("duration"),
                    Cost = r.GetInt32("cost")
                };
            }
            return dict;
        }

        private static Dictionary<string, BrewRecipeTemplate> LoadBrewRecipes(MySqlConnection conn)
        {
            var dict = new Dictionary<string, BrewRecipeTemplate>();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM `game_brew_recipes`;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var id = r.GetString("id");
                dict[id] = new BrewRecipeTemplate
                {
                    Id = id,
                    Name = r.GetString("name"),
                    Stones = r.GetInt32("stones"),
                    Ingredients = JsonConvert.DeserializeObject<Dictionary<string, int>>(r.GetString("ingredients_json")) ?? new()
                };
            }
            return dict;
        }

        private static Dictionary<string, ForgeRecipeTemplate> LoadForgeRecipes(MySqlConnection conn)
        {
            var dict = new Dictionary<string, ForgeRecipeTemplate>();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM `game_forge_recipes`;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var id = r.GetString("id");
                dict[id] = new ForgeRecipeTemplate
                {
                    Id = id,
                    Name = r.GetString("name"),
                    Stones = r.GetInt32("stones"),
                    Ore = r.GetInt32("ore"),
                    RequireRealm = r.GetString("require_realm"),
                    Slot = r.GetString("slot")
                };
            }
            return dict;
        }
    }
}
