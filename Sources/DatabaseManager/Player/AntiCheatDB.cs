using System;
using System.Collections.Concurrent;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.Application.Threading;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.DatabaseManager.Player
{
    /// <summary>
    /// Ghi nhật ký phát hiện gian lận / đục packet vào MySQL `anticheat_logs`,
    /// đẩy lại state thật, kick phiên và khóa tạm thời tài khoản khi vi phạm liên tục.
    /// Không trả chi tiết ngưỡng kiểm tra về client để tránh bị dò logic viết tool.
    /// </summary>
    public static class AntiCheatDB
    {
        public const int AutoKickThreshold = 15;
        private const long StrikeWindowMs = 5 * 60 * 1000L; // Điểm vi phạm tự xóa sau 5 phút nếu không tái phạm (tránh cộng dồn lag cả buổi)
        private const long TempLockoutMs = 3 * 60 * 1000L;  // 3 phút khóa tạm sau khi bị auto-kick (lưu RAM, không ghi ban=1 vào bảng users)

        public static volatile bool Enabled = true;

        private static readonly ConcurrentDictionary<int, long> _lockedUsers = new();
        private static readonly ConcurrentDictionary<int, (int Strikes, long LastMs)> _strikeWindow = new();

        public static void SetEnabled(bool enabled)
        {
            Enabled = enabled;
            var cfg = Manager.gI();
            if (cfg != null) cfg.AntiCheatEnabled = enabled;
            if (!enabled) ClearAllLockouts();
        }

        public static void ClearAllLockouts()
        {
            _lockedUsers.Clear();
            _strikeWindow.Clear();
            try
            {
                foreach (var ch in ClientManager.Gi().Characters.Values)
                    ch.AntiCheatStrikes = 0;
            }
            catch { }
        }

        public static bool IsUserLockedOut(int userId)
        {
            if (!Enabled || userId <= 0) return false;
            if (_lockedUsers.TryGetValue(userId, out var untilMs))
            {
                if (ServerUtils.CurrentTimeMillis() < untilMs) return true;
                _lockedUsers.TryRemove(userId, out _);
            }
            return false;
        }

        public static void ClearLockout(int userId)
        {
            if (userId <= 0) return;
            _lockedUsers.TryRemove(userId, out _);
            _strikeWindow.TryRemove(userId, out _);
        }

        public static void Log(CharModel ch, string violation, string detail, int strikeWeight = 1)
        {
            if (!Enabled) return;
            long now = ServerUtils.CurrentTimeMillis();
            if (ch != null && ch.Player?.IsAdmin != true)
            {
                var prev = _strikeWindow.TryGetValue(ch.UserId, out var rec) && (now - rec.LastMs) <= StrikeWindowMs
                    ? rec.Strikes
                    : 0;
                int nextStrikes = prev + strikeWeight;
                _strikeWindow[ch.UserId] = (nextStrikes, now);
                ch.AntiCheatStrikes = nextStrikes;
            }
            var ip = ch?.Player?.Session?.IpAddress ?? "";
            Server.Gi().Logger.Warning($"[ANTI-CHEAT] {violation} | user={ch?.UserId} char={ch?.Name} strikes={ch?.AntiCheatStrikes} | {detail}");
            try
            {
                using var conn = DbContext.gI().OpenData();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    INSERT INTO `anticheat_logs` (`user_id`, `char_name`, `violation`, `detail`, `ip`)
                    VALUES (@uid, @name, @v, @d, @ip);";
                cmd.Parameters.AddWithValue("@uid", ch != null ? (object)ch.UserId : DBNull.Value);
                cmd.Parameters.AddWithValue("@name", ch?.Name ?? "");
                cmd.Parameters.AddWithValue("@v", violation ?? "unknown");
                cmd.Parameters.AddWithValue("@d", detail ?? "");
                cmd.Parameters.AddWithValue("@ip", ip);
                cmd.ExecuteNonQuery();
            }
            catch { }

            if (ch != null && ch.Player?.IsAdmin != true)
            {
                // Ép ghi đè lại state thật của Server xuống client để xóa mọi giá trị sửa ảo trong RAM
                ch.CharacterHandler?.PushState("anticheat_sync");

                if (ch.AntiCheatStrikes >= AutoKickThreshold && ch.Player?.Session != null)
                {
                    if (ch.UserId > 0)
                    {
                        _lockedUsers[ch.UserId] = now + TempLockoutMs;
                        _strikeWindow.TryRemove(ch.UserId, out _);
                    }
                    var session = ch.Player.Session;
                    session.SendMessage(Service.Err("kicked", "Phiên kết nối không hợp lệ, vui lòng thử lại sau ít phút."));
                    ClientManager.Gi().KickSession(session);
                }
            }
        }
    }
}
