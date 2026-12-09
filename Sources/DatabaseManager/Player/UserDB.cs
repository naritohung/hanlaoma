using System;
using MySql.Data.MySqlClient;
using TuTien2D_Server.Application.IO;

namespace TuTien2D_Server.DatabaseManager.Player
{
    /// <summary>
    /// Truy vấn MySQL bảng `users` (ID số tự tăng 1,2,3... & password thường không mã hóa, chuẩn KHACHHANGVIP).
    /// </summary>
    public static class UserDB
    {
        public const string PlayerEmailDomain = "players.phamnhan.game";

        public static string NormalizeEmail(string input)
        {
            var s = (input ?? "").Trim().ToLowerInvariant();
            if (s.Contains("@")) return s;
            return $"{s}@{PlayerEmailDomain}";
        }

        public static string NormalizeUsername(string input)
        {
            var s = (input ?? "").Trim().ToLowerInvariant();
            var suffix = "@" + PlayerEmailDomain;
            if (s.EndsWith(suffix)) return s.Substring(0, s.Length - suffix.Length);
            if (s.Contains("@")) return s.Split('@')[0];
            return s;
        }

        public static (Model.Character.Player player, string error) Register(string usernameOrEmail, string password, string ip, bool isGuest = false)
        {
            var email = NormalizeEmail(usernameOrEmail);
            var username = NormalizeUsername(usernameOrEmail);
            if (string.IsNullOrWhiteSpace(username) || username.Length < 2)
                return (null, "Đạo hiệu phải từ 2 ký tự trở lên.");
            if (!isGuest && (string.IsNullOrEmpty(password) || password.Length < 6))
                return (null, "Password should be at least 6 characters");

            var rawPassword = isGuest
                ? (string.IsNullOrEmpty(password) ? "guest_" + ServerUtils.RandomNumber(100000, 999999) : password)
                : password;

            try
            {
                using var conn = DbContext.gI().OpenAccount();
                using var check = conn.CreateCommand();
                check.CommandText = "SELECT `id` FROM `users` WHERE `username`=@u OR `email`=@e LIMIT 1;";
                check.Parameters.AddWithValue("@u", username);
                check.Parameters.AddWithValue("@e", email);
                if (check.ExecuteScalar() != null)
                {
                    return (null, "User already registered");
                }

                int id;
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        INSERT INTO `users` (`username`, `password`, `email`, `is_guest`, `last_ip`, `last_login_at`)
                        VALUES (@u, @pass, @e, @guest, @ip, NOW());
                        SELECT LAST_INSERT_ID();";
                    cmd.Parameters.AddWithValue("@u", username);
                    cmd.Parameters.AddWithValue("@pass", rawPassword);
                    cmd.Parameters.AddWithValue("@e", email);
                    cmd.Parameters.AddWithValue("@guest", isGuest ? 1 : 0);
                    cmd.Parameters.AddWithValue("@ip", ip ?? "");
                    id = Convert.ToInt32(cmd.ExecuteScalar());
                }

                var uid = id.ToString();
                var expSec = DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds();
                var accessToken = ServerUtils.CreateJwt(uid, email, username, Manager.gI().JwtSecret, expSec);
                var refreshToken = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");

                using (var upd = conn.CreateCommand())
                {
                    upd.CommandText = "UPDATE `users` SET `access_token`=@at, `refresh_token`=@rt WHERE `id`=@id;";
                    upd.Parameters.AddWithValue("@at", accessToken);
                    upd.Parameters.AddWithValue("@rt", refreshToken);
                    upd.Parameters.AddWithValue("@id", id);
                    upd.ExecuteNonQuery();
                }

                return (new Model.Character.Player
                {
                    Id = id,
                    Uid = uid,
                    Username = username,
                    Email = email,
                    IsGuest = isGuest,
                    AccessToken = accessToken,
                    RefreshToken = refreshToken
                }, null);
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return (null, "User already registered");
            }
        }

        public static (Model.Character.Player player, string error) Login(string usernameOrEmail, string password, string ip)
        {
            var email = NormalizeEmail(usernameOrEmail);
            var username = NormalizeUsername(usernameOrEmail);

            using var conn = DbContext.gI().OpenAccount();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT `id`, `username`, `password`, `email`, `role`, `is_guest`, `ban`, `ban_reason`
                FROM `users`
                WHERE (`email`=@e OR `username`=@u) AND BINARY `password`=@pass
                LIMIT 1;";
            cmd.Parameters.AddWithValue("@e", email);
            cmd.Parameters.AddWithValue("@u", username);
            cmd.Parameters.AddWithValue("@pass", password ?? "");

            Model.Character.Player player = null;
            using (var r = cmd.ExecuteReader())
            {
                if (!r.Read()) return (null, "Invalid login credentials");
                var id = r.GetInt32("id");
                player = new Model.Character.Player
                {
                    Id = id,
                    Uid = id.ToString(),
                    Username = r.GetString("username"),
                    Email = r.GetString("email"),
                    Role = r.GetInt32("role"),
                    IsGuest = r.GetInt32("is_guest") == 1,
                    IsBan = r.GetInt32("ban") == 1,
                    BanReason = r.IsDBNull(r.GetOrdinal("ban_reason")) ? null : r.GetString("ban_reason")
                };
            }

            if (player.IsBan)
                return (null, string.IsNullOrWhiteSpace(player.BanReason) ? "Tài khoản đang bị khóa." : player.BanReason);

            var expSec = DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds();
            player.AccessToken = ServerUtils.CreateJwt(player.Uid, player.Email, player.Username, Manager.gI().JwtSecret, expSec);
            player.RefreshToken = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");

            using var upd = conn.CreateCommand();
            upd.CommandText = "UPDATE `users` SET `access_token`=@at, `refresh_token`=@rt, `last_ip`=@ip, `last_login_at`=NOW() WHERE `id`=@id;";
            upd.Parameters.AddWithValue("@at", player.AccessToken);
            upd.Parameters.AddWithValue("@rt", player.RefreshToken);
            upd.Parameters.AddWithValue("@ip", ip ?? "");
            upd.Parameters.AddWithValue("@id", player.Id);
            upd.ExecuteNonQuery();

            return (player, null);
        }

        public static Model.Character.Player GetByAccessToken(string accessToken)
        {
            if (string.IsNullOrWhiteSpace(accessToken)) return null;
            var trimmed = accessToken.Trim();
            var verifiedSub = ServerUtils.VerifyJwtGetUid(trimmed, Manager.gI().JwtSecret);

            using var conn = DbContext.gI().OpenAccount();
            using var cmd = conn.CreateCommand();
            if (int.TryParse(verifiedSub, out var userId) && userId > 0)
            {
                cmd.CommandText = @"
                    SELECT `id`, `username`, `email`, `role`, `is_guest`, `ban`, `ban_reason`, `access_token`, `refresh_token`
                    FROM `users` WHERE `id`=@id LIMIT 1;";
                cmd.Parameters.AddWithValue("@id", userId);
            }
            else
            {
                cmd.CommandText = @"
                    SELECT `id`, `username`, `email`, `role`, `is_guest`, `ban`, `ban_reason`, `access_token`, `refresh_token`
                    FROM `users` WHERE `access_token`=@at LIMIT 1;";
                cmd.Parameters.AddWithValue("@at", trimmed);
            }
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return null;
            return ReadPlayer(r);
        }

        public static Model.Character.Player RefreshByToken(string refreshToken, string ip)
        {
            if (string.IsNullOrWhiteSpace(refreshToken)) return null;
            using var conn = DbContext.gI().OpenAccount();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT `id`, `username`, `email`, `role`, `is_guest`, `ban`, `ban_reason`, `access_token`, `refresh_token`
                FROM `users` WHERE `refresh_token`=@rt LIMIT 1;";
            cmd.Parameters.AddWithValue("@rt", refreshToken.Trim());
            Model.Character.Player player;
            using (var r = cmd.ExecuteReader())
            {
                if (!r.Read()) return null;
                player = ReadPlayer(r);
            }
            if (player.IsBan) return null;

            var expSec = DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds();
            player.AccessToken = ServerUtils.CreateJwt(player.Uid, player.Email, player.Username, Manager.gI().JwtSecret, expSec);
            player.RefreshToken = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");

            using var upd = conn.CreateCommand();
            upd.CommandText = "UPDATE `users` SET `access_token`=@at, `refresh_token`=@rt, `last_ip`=@ip, `last_login_at`=NOW() WHERE `id`=@id;";
            upd.Parameters.AddWithValue("@at", player.AccessToken);
            upd.Parameters.AddWithValue("@rt", player.RefreshToken);
            upd.Parameters.AddWithValue("@ip", ip ?? "");
            upd.Parameters.AddWithValue("@id", player.Id);
            upd.ExecuteNonQuery();
            return player;
        }

        public static bool EmailExists(string email)
        {
            using var conn = DbContext.gI().OpenAccount();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM `users` WHERE `email`=@e OR `username`=@u LIMIT 1;";
            cmd.Parameters.AddWithValue("@e", NormalizeEmail(email));
            cmd.Parameters.AddWithValue("@u", NormalizeUsername(email));
            return cmd.ExecuteScalar() != null;
        }

        public static void SetOnline(int userId, bool online)
        {
            try
            {
                using var conn = DbContext.gI().OpenAccount();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE `users` SET `online`=@on WHERE `id`=@id;";
                cmd.Parameters.AddWithValue("@on", online ? 1 : 0);
                cmd.Parameters.AddWithValue("@id", userId);
                cmd.ExecuteNonQuery();
            }
            catch { }
        }

        public static void ResetAllOnline()
        {
            try
            {
                using var conn = DbContext.gI().OpenAccount();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE `users` SET `online`=0 WHERE `online`=1;";
                cmd.ExecuteNonQuery();
            }
            catch { }
        }

        public static bool DeleteUser(int userId)
        {
            using var conn = DbContext.gI().OpenAccount();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM `users` WHERE `id`=@id;";
            cmd.Parameters.AddWithValue("@id", userId);
            return cmd.ExecuteNonQuery() > 0;
        }

        public static void InsertReport(int? reporterId, string targetName, string reason)
        {
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO `moderation_reports` (`reporter_id`, `target_name`, `reason`) VALUES (@r, @t, @m);";
            cmd.Parameters.AddWithValue("@r", (object)reporterId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@t", targetName ?? "");
            cmd.Parameters.AddWithValue("@m", reason ?? "");
            cmd.ExecuteNonQuery();
        }

        public static bool SetRoleByUsername(string username, int role)
        {
            using var conn = DbContext.gI().OpenAccount();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE `users` SET `role`=@role WHERE `username`=@u;";
            cmd.Parameters.AddWithValue("@role", role);
            cmd.Parameters.AddWithValue("@u", (username ?? "").Trim().ToLowerInvariant());
            return cmd.ExecuteNonQuery() > 0;
        }

        public static bool SetRole(int userId, int role)
        {
            using var conn = DbContext.gI().OpenAccount();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE `users` SET `role`=@role WHERE `id`=@id;";
            cmd.Parameters.AddWithValue("@role", role);
            cmd.Parameters.AddWithValue("@id", userId);
            return cmd.ExecuteNonQuery() > 0;
        }

        public static (bool ok, string message) ChangePassword(int userId, string oldPass, string newPass)
        {
            if (string.IsNullOrEmpty(newPass) || newPass.Length < 6)
                return (false, "Mật khẩu mới cần tối thiểu 6 ký tự.");
            if (newPass.Length > 72)
                return (false, "Mật khẩu mới tối đa 72 ký tự.");

            using var conn = DbContext.gI().OpenAccount();
            using (var chk = conn.CreateCommand())
            {
                chk.CommandText = "SELECT COUNT(*) FROM `users` WHERE `id`=@id AND BINARY `password`=@old;";
                chk.Parameters.AddWithValue("@id", userId);
                chk.Parameters.AddWithValue("@old", oldPass ?? "");
                if (Convert.ToInt32(chk.ExecuteScalar()) <= 0)
                    return (false, "Mật khẩu hiện tại không chính xác.");
            }
            using (var upd = conn.CreateCommand())
            {
                upd.CommandText = "UPDATE `users` SET `password`=@newPass WHERE `id`=@id;";
                upd.Parameters.AddWithValue("@newPass", newPass);
                upd.Parameters.AddWithValue("@id", userId);
                upd.ExecuteNonQuery();
            }
            return (true, "Đổi mật khẩu thành công!");
        }

        private static Model.Character.Player ReadPlayer(MySqlDataReader r)
        {
            var id = r.GetInt32("id");
            return new Model.Character.Player
            {
                Id = id,
                Uid = id.ToString(),
                Username = r.GetString("username"),
                Email = r.GetString("email"),
                Role = r.GetInt32("role"),
                IsGuest = r.GetInt32("is_guest") == 1,
                IsBan = r.GetInt32("ban") == 1,
                BanReason = r.IsDBNull(r.GetOrdinal("ban_reason")) ? null : r.GetString("ban_reason"),
                AccessToken = r.IsDBNull(r.GetOrdinal("access_token")) ? null : r.GetString("access_token"),
                RefreshToken = r.IsDBNull(r.GetOrdinal("refresh_token")) ? null : r.GetString("refresh_token")
            };
        }
    }
}
