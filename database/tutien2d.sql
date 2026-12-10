-- ============================================================================
--  TUTIEN2D_SERVER — MySQL Schema for Database `tutien2d` (XAMPP)
--  Theo format kiến trúc server C# KHACHHANGVIP (ID số 1,2,3... & password thường)
-- ============================================================================

CREATE DATABASE IF NOT EXISTS `tutien2d`
  CHARACTER SET utf8mb4
  COLLATE utf8mb4_unicode_ci;

USE `tutien2d`;

-- 1. Tài khoản người chơi (ID số tự tăng 1, 2, 3..., password thuần không mã hóa MD5/SHA)
CREATE TABLE IF NOT EXISTS `users` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `username` VARCHAR(64) NOT NULL,
  `password` VARCHAR(255) NOT NULL,
  `email` VARCHAR(128) NOT NULL,
  `role` TINYINT NOT NULL DEFAULT 0 COMMENT '0 = Nguoi choi, 1 = Admin',
  `is_guest` TINYINT(1) NOT NULL DEFAULT 0,
  `ban` TINYINT(1) NOT NULL DEFAULT 0,
  `ban_reason` VARCHAR(255) DEFAULT NULL,
  `online` TINYINT(1) NOT NULL DEFAULT 0,
  `access_token` TEXT DEFAULT NULL,
  `refresh_token` VARCHAR(255) DEFAULT NULL,
  `last_ip` VARCHAR(64) DEFAULT NULL,
  `last_login_at` DATETIME DEFAULT NULL,
  `created_at` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_users_username` (`username`),
  UNIQUE KEY `uq_users_email` (`email`),
  KEY `idx_users_refresh_token` (`refresh_token`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- 2. Nhân vật tu sĩ (liên kết trực tiếp qua user_id = 1, 2, 3...)
CREATE TABLE IF NOT EXISTS `characters` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `user_id` INT NOT NULL,
  `name` VARCHAR(64) NOT NULL,
  `appearance` LONGTEXT NOT NULL,
  `save_data` LONGTEXT NOT NULL,
  `map_id` VARCHAR(64) NOT NULL DEFAULT 'tan_vien',
  `zone_id` INT NOT NULL DEFAULT 1,
  `x` INT NOT NULL DEFAULT 272,
  `y` INT NOT NULL DEFAULT 860,
  `dir` INT NOT NULL DEFAULT 0,
  `realm_id` VARCHAR(64) NOT NULL DEFAULT 'pham_nhan',
  `exp` BIGINT NOT NULL DEFAULT 0,
  `stones` BIGINT NOT NULL DEFAULT 0,
  `kills` INT NOT NULL DEFAULT 0,
  `sect_id` INT DEFAULT NULL,
  `sect_role` VARCHAR(32) DEFAULT NULL,
  `updated_at` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  `created_at` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_char_user_id` (`user_id`),
  UNIQUE KEY `uq_char_name` (`name`),
  KEY `idx_char_realm_exp` (`realm_id`, `exp`),
  KEY `idx_char_sect` (`sect_id`),
  CONSTRAINT `fk_char_user` FOREIGN KEY (`user_id`) REFERENCES `users` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- 3. Tông Môn (tương đương bảng `clan` trong NRO)
CREATE TABLE IF NOT EXISTS `sects` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `name` VARCHAR(64) NOT NULL,
  `phe` VARCHAR(32) NOT NULL DEFAULT 'chinh',
  `leader_id` INT NOT NULL,
  `level` INT NOT NULL DEFAULT 1,
  `exp` BIGINT NOT NULL DEFAULT 0,
  `slogan` VARCHAR(255) NOT NULL DEFAULT '',
  `members_json` LONGTEXT NOT NULL,
  `created_at` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_sects_name` (`name`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- 4. Giftcode (tương đương `giftcode` trong KHACHHANGVIP)
CREATE TABLE IF NOT EXISTS `giftcodes` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `code` VARCHAR(64) NOT NULL,
  `stones` INT NOT NULL DEFAULT 0,
  `exp` INT NOT NULL DEFAULT 0,
  `items_json` TEXT DEFAULT NULL,
  `max_uses` INT NOT NULL DEFAULT 1000,
  `used_count` INT NOT NULL DEFAULT 0,
  `active` TINYINT(1) NOT NULL DEFAULT 1,
  `created_at` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_giftcodes_code` (`code`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `giftcode_logs` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `giftcode_id` INT NOT NULL,
  `user_id` INT NOT NULL,
  `claimed_at` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_gift_user` (`giftcode_id`, `user_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- 5. Báo cáo vi phạm (/api/moderation/report)
CREATE TABLE IF NOT EXISTS `moderation_reports` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `reporter_id` INT DEFAULT NULL,
  `target_name` VARCHAR(64) DEFAULT NULL,
  `reason` TEXT NOT NULL,
  `created_at` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- 6. Nhật ký chống gian lận / đục packet (Anti-Cheat Logs)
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
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- ============================================================================
--  CÁC BẢNG DỮ LIỆU GAME TEMPLATE (giống database data bên NRO KHACHHANGVIP)
--  Server tự nạp trực tiếp từ MySQL; sửa trong phpMyAdmin hoặc Admin Panel!
-- ============================================================================

CREATE TABLE IF NOT EXISTS `game_maps` (
  `id` VARCHAR(64) NOT NULL,
  `name` VARCHAR(128) NOT NULL,
  `cols` INT NOT NULL DEFAULT 40,
  `rows` INT NOT NULL DEFAULT 30,
  `tile_size` INT NOT NULL DEFAULT 32,
  `zones` INT NOT NULL DEFAULT 3,
  `spawn_tx` INT NOT NULL DEFAULT 8,
  `spawn_ty` INT NOT NULL DEFAULT 26,
  `safe` TINYINT(1) NOT NULL DEFAULT 0,
  `portals_json` LONGTEXT NOT NULL,
  `enemies_json` LONGTEXT NOT NULL,
  PRIMARY KEY (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `game_monsters` (
  `id` VARCHAR(64) NOT NULL,
  `name` VARCHAR(128) NOT NULL,
  `level` INT NOT NULL DEFAULT 1,
  `hp` INT NOT NULL DEFAULT 30,
  `exp` INT NOT NULL DEFAULT 5,
  `speed` DOUBLE NOT NULL DEFAULT 40,
  `aggro` DOUBLE NOT NULL DEFAULT 0,
  `wander_radius` DOUBLE NOT NULL DEFAULT 24,
  `contact_dmg` INT NOT NULL DEFAULT 4,
  `respawn_sec` INT NOT NULL DEFAULT 12,
  `is_boss` TINYINT(1) NOT NULL DEFAULT 0,
  PRIMARY KEY (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `game_realms` (
  `realm_index` INT NOT NULL,
  `id` VARCHAR(64) NOT NULL,
  `name` VARCHAR(128) NOT NULL,
  `hp_max` INT NOT NULL DEFAULT 100,
  `mp_max` INT NOT NULL DEFAULT 100,
  `sp_max` INT NOT NULL DEFAULT 30,
  `bp_max` INT NOT NULL DEFAULT 50,
  `exp_max` BIGINT NOT NULL DEFAULT 100,
  `can_meditate` TINYINT(1) NOT NULL DEFAULT 1,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_realm_idx` (`realm_index`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `game_items` (
  `id` VARCHAR(64) NOT NULL,
  `name` VARCHAR(128) NOT NULL,
  `slot` VARCHAR(32) NOT NULL DEFAULT '',
  `type` VARCHAR(32) NOT NULL DEFAULT '',
  `require_realm` VARCHAR(64) NOT NULL DEFAULT '',
  `price` INT NOT NULL DEFAULT 0,
  `sell` INT NOT NULL DEFAULT 0,
  `atk_bonus` INT NOT NULL DEFAULT 0,
  `hp_bonus` INT NOT NULL DEFAULT 0,
  `mp_bonus` INT NOT NULL DEFAULT 0,
  `bp_bonus` INT NOT NULL DEFAULT 0,
  `heal_hp` INT NOT NULL DEFAULT 0,
  `heal_mp` INT NOT NULL DEFAULT 0,
  PRIMARY KEY (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `game_skills` (
  `id` VARCHAR(64) NOT NULL,
  `name` VARCHAR(128) NOT NULL,
  `mp_cost` INT NOT NULL DEFAULT 10,
  `cd` DOUBLE NOT NULL DEFAULT 2.0,
  `skill_range` DOUBLE NOT NULL DEFAULT 160,
  `power` DOUBLE NOT NULL DEFAULT 1.4,
  `shape` VARCHAR(32) NOT NULL DEFAULT 'single',
  PRIMARY KEY (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `game_seeds` (
  `seed_id` VARCHAR(64) NOT NULL,
  `crop_id` VARCHAR(64) NOT NULL,
  `grow_sec` INT NOT NULL DEFAULT 300,
  `wet_sec` INT NOT NULL DEFAULT 60,
  `tier` VARCHAR(64) NOT NULL DEFAULT '',
  PRIMARY KEY (`seed_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `game_food_shop` (
  `item_id` VARCHAR(64) NOT NULL,
  `cost` INT NOT NULL DEFAULT 100,
  `per_day` INT NOT NULL DEFAULT 0,
  PRIMARY KEY (`item_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `game_talismans` (
  `id` VARCHAR(64) NOT NULL,
  `item_id` VARCHAR(64) NOT NULL,
  `name` VARCHAR(128) NOT NULL,
  `sp` INT NOT NULL DEFAULT 0,
  `cooldown` DOUBLE NOT NULL DEFAULT 10,
  `restore_mp` INT NOT NULL DEFAULT 0,
  `shield` INT NOT NULL DEFAULT 0,
  `speed_mult` DOUBLE NOT NULL DEFAULT 1.0,
  `duration` DOUBLE NOT NULL DEFAULT 0,
  `cost` INT NOT NULL DEFAULT 50,
  PRIMARY KEY (`item_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `game_brew_recipes` (
  `id` VARCHAR(64) NOT NULL,
  `name` VARCHAR(128) NOT NULL,
  `stones` INT NOT NULL DEFAULT 0,
  `ingredients_json` TEXT NOT NULL,
  PRIMARY KEY (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `game_forge_recipes` (
  `id` VARCHAR(64) NOT NULL,
  `name` VARCHAR(128) NOT NULL,
  `stones` INT NOT NULL DEFAULT 0,
  `ore` INT NOT NULL DEFAULT 0,
  `require_realm` VARCHAR(64) NOT NULL DEFAULT '',
  `slot` VARCHAR(32) NOT NULL DEFAULT '',
  PRIMARY KEY (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

-- Giftcode mẫu mặc định
INSERT IGNORE INTO `giftcodes` (`code`, `stones`, `exp`, `items_json`, `max_uses`, `active`) VALUES
  ('TUTIENBEAR', 500, 300, '{}', 99999, 1),
  ('TANTHU', 200, 100, '{}', 99999, 1);

-- ============================================================================
-- Tán Tu Chiến Bảng (9 nhánh hệ tu, chốt thưởng 22:00 hàng ngày)
-- ============================================================================
CREATE TABLE IF NOT EXISTS `chienbang_boards` (
  `nhanh` VARCHAR(16) NOT NULL,
  `hang` INT NOT NULL,
  `user_id` INT DEFAULT NULL,
  `bot_index` INT NOT NULL DEFAULT -1,
  `name` VARCHAR(64) NOT NULL,
  `realm_id` VARCHAR(32) NOT NULL DEFAULT 'luyen_khi_1',
  `updated_at` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`nhanh`, `hang`),
  KEY `idx_cb_user` (`user_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `chienbang_history` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `nhanh` VARCHAR(16) NOT NULL,
  `ngay` INT NOT NULL,
  `user_id` INT DEFAULT NULL,
  `name` VARCHAR(64) NOT NULL,
  `la_nguoi` TINYINT(1) NOT NULL DEFAULT 0,
  `settled_at` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_cb_hist` (`nhanh`, `ngay`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS `chienbang_rewards` (
  `id` INT NOT NULL AUTO_INCREMENT,
  `user_id` INT NOT NULL,
  `ngay` INT NOT NULL,
  `nhanh` VARCHAR(16) NOT NULL,
  `hang` INT NOT NULL,
  `stones` INT NOT NULL DEFAULT 0,
  `items_json` TEXT DEFAULT NULL,
  `title_id` VARCHAR(64) DEFAULT NULL,
  `title_until_ms` BIGINT NOT NULL DEFAULT 0,
  `claimed` TINYINT(1) NOT NULL DEFAULT 0,
  `created_at` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_cb_rw` (`user_id`, `ngay`),
  KEY `idx_cb_rw_claim` (`user_id`, `claimed`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
