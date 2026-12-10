using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.Application.Threading;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Model.Data;
using TuTien2D_Server.Model.Map;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Tán Tu Chiến Bảng — Hệ thống Đấu Trường Nhân Bản theo 9 Hệ Tu tại Chấp Sự Đại Hội:
    /// - Lấy dữ liệu trực tiếp từ người chơi thật trong MySQL `characters` (ưu tiên RAM nếu đang online),
    ///   sắp xếp theo Top Tu Vi từng nhánh hệ tu (lấp thêm Tán Tu NPC nếu nhánh dưới 20 suất).
    /// - Khiêu chiến tạo phòng solo riêng (`chien_bang_dai`), sao chép nhân bản thật (ngoại hình, trang bị,
    ///   chỉ số, toàn bộ chiêu thức đã học) của người chơi ở hạng đó.
    /// - Có sẵn 10/10 lượt, trừ dần sau khi đánh, tự hồi +1 lượt mỗi 2 tiếng, đầy lại lúc 22:00 giờ VN,
    ///   mua thêm tối đa 10 lượt/ngày với giá 1.000 Linh Thạch/lượt.
    /// - Chốt bảng & phát thưởng Top 1–10 + danh hiệu Đệ Nhất sau 22:00 mỗi ngày (UTC+7).
    /// - Chống bug & chống trùng tuyệt đối khi đánh liên tục hoặc đang trong trận:
    ///   khóa nguyên tử 3 tầng (người đánh / suất hạng / UID đối thủ), Interlocked Single-Resolution,
    ///   chống spam 2.5s + nghỉ sau trận 3s, tự nhả khóa khi rời đài / mất kết nối.
    /// </summary>
    public static class ChienBangHandler
    {
        public const string MAP_DAI = "chien_bang_dai";
        private const int TILE = 32;
        private const long VN_OFFSET_MS = 7L * 3600L * 1000L;
        private const int GIO_CHOT = 22;
        private const long DAY_MS = 24L * 3600L * 1000L;

        public const int LUOT_MOI_NGAY = 10;
        public const long REGEN_INTERVAL_MS = 2L * 3600L * 1000L; // 2 giờ hồi 1 lượt
        public const int GIA_MUA_LUOT = 1000;                     // 1.000 Linh Thạch / lượt
        public const int MUA_TOI_DA_NGAY = 10;                    // Tối đa 10 lượt mua/ngày (tổng pip <= 20)
        private const int TURNS_SCHEMA_VER = 2;

        private const int KHIEU_CHIEN_TOI_DA = 5;
        private const int MIN_BOARD_SLOTS = 20;
        private const int MAX_BOARD_SLOTS = 200;
        private const long DEM_NGUOC_MS = 3_000L;
        private const long TRAN_KEO_DAI_MS = 90_000L;
        private const long CHALLENGE_SPAM_CD_MS = 2_500L;
        private const long POST_MATCH_CD_MS = 3_000L;
        private const long BUY_SPAM_CD_MS = 500L;

        // DaiLongUyen core offset = (9, 7); corners = (5+9, 6+7) & (11+9, 6+7)
        private const int SPAWN_LEFT_X = 14 * TILE;
        private const int SPAWN_RIGHT_X = 20 * TILE;
        private const int SPAWN_Y = 13 * TILE;

        public static readonly string[] Branches = { "tan", "chinh", "the", "nho", "thien", "ma", "hop", "huyet", "doc" };

        private static readonly Dictionary<string, string> BranchNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["tan"]   = "Tán Tu",
            ["chinh"] = "Kiếm Tu",
            ["the"]   = "Thể Tu",
            ["nho"]   = "Nho Tu",
            ["thien"] = "Thiền Tu",
            ["ma"]    = "Quỷ Tu",
            ["hop"]   = "Mị Tu",
            ["huyet"] = "Huyết Tu",
            ["doc"]   = "Độc Tu"
        };

        private static readonly Dictionary<string, string> BranchTitles = new(StringComparer.OrdinalIgnoreCase)
        {
            ["tan"]   = "de_nhat_tan_tu",
            ["chinh"] = "de_nhat_kiem_tu",
            ["the"]   = "de_nhat_the_tu",
            ["nho"]   = "de_nhat_nho_tu",
            ["thien"] = "de_nhat_thien_tu",
            ["ma"]    = "de_nhat_quy_tu",
            ["hop"]   = "de_nhat_mi_tu",
            ["huyet"] = "de_nhat_huyet_tu",
            ["doc"]   = "de_nhat_doc_tu"
        };

        private sealed class BoardSlot
        {
            public string Nhanh;
            public int Hang;
            public int UserId;       // > 0 nếu là người chơi thật trong data, 0 nếu là Tán Tu NPC
            public int BotIndex;     // >= 0 nếu là NPC fallback, -1 nếu người chơi thật
            public string Name;
            public string RealmId;
            public bool IsRealPlayer => UserId > 0;
        }

        private sealed class HistoryEntry
        {
            public int Ngay;
            public string Name;
            public bool LaNguoi;
        }

        private sealed class RewardItemSpec
        {
            [JsonProperty("id")] public string Id;
            [JsonProperty("n")] public int Qty;
            [JsonProperty("khoa")] public bool Khoa;
        }

        private sealed class MatchSession
        {
            public long MatchId;
            public string ChallengerUid;
            public int ChallengerUserId;
            public string Nhanh;
            public int ChallengerOldRank;
            public int TargetRank;
            public int DefenderUserId;
            public int DefenderBotIndex;
            public string DefenderName;
            public string SlotLockKey;
            public int ArenaTheme;
            public CharModel Clone;
            public int CloneAtk;
            public List<SkillTemplate> CopiedSkills = new();
            public Dictionary<string, long> SkillReadyAtMs = new(StringComparer.OrdinalIgnoreCase);
            public int NextSkillCursor;
            public long LastCloneAttackMs;
            public int CloneAttackCount;
            public int PlayerDamage;
            public int CloneDamage;
            public long EnteredAtMs;
            public long FightStartAtMs;
            public long EndsAtMs;
            public bool FightStarted;
            public int ResolvedFlag; // 0 = chưa kết thúc, 1 = đã kết thúc (Interlocked.Exchange chống trùng 100%)
            public string ReturnMap;
            public int ReturnX;
            public int ReturnY;
            public bool Finished => Volatile.Read(ref ResolvedFlag) != 0;
        }

        private static readonly object _initLock = new();
        private static readonly object _boardLock = new();
        private static readonly object _matchLock = new();
        private static bool _initialized;
        private static long _nextMatchId;
        private static long _lastRealSyncMs;

        private static readonly Dictionary<string, List<BoardSlot>> _boards = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, List<HistoryEntry>> _history = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<int> _settledDays = new();

        // Active matches & 3-tier anti-duplicate locks
        private static readonly ConcurrentDictionary<string, MatchSession> _matchesByChallenger = new();
        private static readonly ConcurrentDictionary<string, string> _lockedSlots = new();       // "nhanh:hang" -> challengerUid
        private static readonly ConcurrentDictionary<int, string> _lockedDefenderUsers = new();  // defenderUserId -> challengerUid
        private static readonly ConcurrentDictionary<string, long> _lastChallengeReqMs = new();
        private static readonly ConcurrentDictionary<string, long> _postMatchCooldownUntilMs = new();
        private static readonly ConcurrentDictionary<string, long> _lastBuyReqMs = new();

        private static readonly string[] BotSurnames = { "Lâm", "Tần", "Mộ Dung", "Hàn", "Tiêu", "Vân", "Lạc", "Bạch", "Mặc", "Diệp", "Tô", "Lục", "Cổ", "Thẩm", "Liễu" };
        private static readonly string[] BotGivenNames = { "Thanh Phong", "Vô Trần", "Kiếm Tâm", "Tử Vân", "Nguyệt Hàn", "Huyền Chân", "Lăng Tiêu", "Bích Dao", "Trường Sinh", "Phi Tuyết", "Minh Không", "Tàng Phong", "Hồng Liên", "Thiên Vũ", "Ngọc Hành", "Hạo Nhiên", "Tịch Dương" };
        private static readonly string[] FallbackSkills = { "hoa_cau", "phong_nhan", "bang_thau", "dia_thich", "loi_chuong" };
        // Các đấu trường chiến trường hoành tráng cho Chiến Bảng Đài:
        // 2 = Viêm Long Đài (núi lửa dung nham), 5 = Canh Kim Đài (kiếm khí hoàng kim),
        // 6 = Hậu Thổ Đài (đại địa chiến trường), 1 = Thiên Khuyết Đài (vân tiêu cổ đài)
        private static readonly int[] EpicBattleArenas = { 2, 5, 6, 1 };

        public static int? GetArenaThemeForZone(Zone zone)
        {
            if (zone == null || !IsChienBangMap(zone.Map.Id)) return null;
            if (!string.IsNullOrEmpty(zone.OwnerUid) &&
                _matchesByChallenger.TryGetValue(zone.OwnerUid, out var match) &&
                !match.Finished)
            {
                return match.ArenaTheme;
            }
            return 2; // Mặc định Viêm Long Đài (chiến trường rực lửa)
        }

        public static bool IsChienBangMap(string mapId) =>
            string.Equals(mapId, MAP_DAI, StringComparison.OrdinalIgnoreCase);

        public static bool IsPlayerInMatch(string uid) =>
            !string.IsNullOrEmpty(uid) && _matchesByChallenger.ContainsKey(uid);

        /// <summary>
        /// Chỉ số ngày Chiến Bảng theo mốc 22:00 giờ VN (khớp 100% client `PNTT.ChienBang.ngay(now)`).
        /// </summary>
        public static int GetChienBangDay(long nowMs)
        {
            double shifted = (nowMs + VN_OFFSET_MS) - (GIO_CHOT * 3600L * 1000L);
            return (int)Math.Floor(shifted / DAY_MS);
        }

        /// <summary>
        /// Mốc timestamp (ms UTC) của lần chốt 22:00 giờ VN kế tiếp (khớp 100% `PNTT.ChienBang.chotKeTiep(now)`).
        /// </summary>
        public static long GetNextResetMs(long nowMs)
        {
            long day = GetChienBangDay(nowMs);
            return (day + 1L) * DAY_MS + (GIO_CHOT * 3600L * 1000L) - VN_OFFSET_MS;
        }

        public static string NormalizeBranch(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "tan";
            var k = raw.Trim().ToLowerInvariant();
            return BranchNames.ContainsKey(k) ? k : "tan";
        }

        public static string GetPlayerBranch(CharModel ch)
        {
            if (ch?.SaveData == null) return "tan";
            var dao = ch.SaveData.Value<string>("dao") ?? "";
            return NormalizeBranch(dao);
        }

        public static void Init()
        {
            lock (_initLock)
            {
                if (_initialized) return;
                try
                {
                    EnsureTables();
                    LoadAllBoardsAndHistory();
                    SyncRealPlayersToBoards(force: true);
                    _initialized = true;
                    Server.Gi().Logger.Print("[ChienBang] Đã khởi tạo Tán Tu Chiến Bảng (dữ liệu người chơi thật từ CSDL, 9 hệ tu, 10/10 lượt + hồi 2h/lượt, chốt 22:00 VN).");
                }
                catch (Exception ex)
                {
                    Server.Gi().Logger.Error("[ChienBang] Init error", ex);
                }
            }
        }

        private static void EnsureInitialized()
        {
            if (!_initialized) Init();
        }

        private static void EnsureTables()
        {
            using var conn = DbContext.gI().OpenData();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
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
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;";
            cmd.ExecuteNonQuery();
        }

        private static void LoadAllBoardsAndHistory()
        {
            lock (_boardLock)
            {
                _boards.Clear();
                _history.Clear();
                _settledDays.Clear();
                foreach (var br in Branches)
                {
                    _boards[br] = new List<BoardSlot>();
                    _history[br] = new List<HistoryEntry>();
                }

                using var conn = DbContext.gI().OpenData();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT `nhanh`, `hang`, `user_id`, `bot_index`, `name`, `realm_id` FROM `chienbang_boards` ORDER BY `nhanh`, `hang` ASC;";
                    using var r = cmd.ExecuteReader();
                    while (r.Read())
                    {
                        var nh = NormalizeBranch(r.GetString(0));
                        _boards[nh].Add(new BoardSlot
                        {
                            Nhanh = nh,
                            Hang = r.GetInt32(1),
                            UserId = r.IsDBNull(2) ? 0 : r.GetInt32(2),
                            BotIndex = r.GetInt32(3),
                            Name = r.GetString(4),
                            RealmId = r.GetString(5)
                        });
                    }
                }

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT `nhanh`, `ngay`, `name`, `la_nguoi` FROM `chienbang_history` ORDER BY `ngay` DESC LIMIT 200;";
                    using var r = cmd.ExecuteReader();
                    while (r.Read())
                    {
                        var nh = NormalizeBranch(r.GetString(0));
                        int ngay = r.GetInt32(1);
                        _settledDays.Add(ngay);
                        if (_history[nh].Count < 14)
                        {
                            _history[nh].Add(new HistoryEntry
                            {
                                Ngay = ngay,
                                Name = r.GetString(2),
                                LaNguoi = r.GetInt32(3) == 1
                            });
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Đồng bộ toàn bộ người chơi thật từ MySQL `characters` vào 9 nhánh Hệ Tu theo Top Tu Vi,
        /// tự cập nhật tên & cảnh giới mới nhất, gỡ ghế cũ nếu đã đổi hệ tu, và lấp NPC Tán Tu nếu nhánh dưới 20 suất.
        /// </summary>
        private static void SyncRealPlayersToBoards(bool force = false)
        {
            long now = ServerUtils.CurrentTimeMillis();
            if (!force && now - _lastRealSyncMs < 45_000L) return;
            _lastRealSyncMs = now;

            try
            {
                var realCharsByBranch = new Dictionary<string, List<(int userId, string name, string realmId, int realmIdx, long exp)>>(StringComparer.OrdinalIgnoreCase);
                foreach (var br in Branches) realCharsByBranch[br] = new();
                var userActualBranch = new Dictionary<int, (string branch, string name, string realmId)>();

                var cache = Cache.Gi();
                using (var conn = DbContext.gI().OpenData())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT `user_id`, `name`, `realm_id`, `exp`, `save_data` FROM `characters`;";
                    using var r = cmd.ExecuteReader();
                    while (r.Read())
                    {
                        int uid = r.GetInt32(0);
                        string name = r.GetString(1);
                        string realmId = r.GetString(2);
                        long exp = r.GetInt64(3);
                        string dao = "";
                        try
                        {
                            if (!r.IsDBNull(4))
                            {
                                var sd = JObject.Parse(r.GetString(4));
                                dao = sd.Value<string>("dao") ?? "";
                            }
                        }
                        catch { }

                        var live = ClientManager.Gi().GetCharacter(uid.ToString());
                        if (live != null)
                        {
                            name = live.Name;
                            realmId = live.RealmId;
                            exp = live.Exp;
                            dao = live.SaveData?.Value<string>("dao") ?? dao;
                        }

                        string br = NormalizeBranch(dao);
                        int rIdx = cache.GetRealmIndex(realmId);
                        userActualBranch[uid] = (br, name, realmId);
                        realCharsByBranch[br].Add((uid, name, realmId, rIdx, exp));
                    }
                }

                lock (_boardLock)
                {
                    foreach (var br in Branches)
                    {
                        var list = _boards[br];
                        bool changed = false;

                        // 1. Cập nhật thông tin & gỡ ghế của người chơi đã xóa hoặc đã đổi sang hệ tu khác
                        for (int i = list.Count - 1; i >= 0; i--)
                        {
                            var slot = list[i];
                            if (slot.IsRealPlayer)
                            {
                                if (!userActualBranch.TryGetValue(slot.UserId, out var actual) ||
                                    !string.Equals(actual.branch, br, StringComparison.OrdinalIgnoreCase))
                                {
                                    if (_lockedSlots.ContainsKey(SlotKey(br, slot.Hang))) continue;
                                    list.RemoveAt(i);
                                    changed = true;
                                }
                                else if (slot.Name != actual.name || slot.RealmId != actual.realmId)
                                {
                                    slot.Name = actual.name;
                                    slot.RealmId = actual.realmId;
                                    changed = true;
                                }
                            }
                        }

                        if (changed)
                        {
                            for (int i = 0; i < list.Count; i++) list[i].Hang = i + 1;
                        }

                        // 2. Nạp toàn bộ người chơi thật có trong data vào bảng theo Top Tu Vi
                        var existingRealIds = new HashSet<int>(list.Where(s => s.IsRealPlayer).Select(s => s.UserId));
                        var sortedReal = realCharsByBranch[br]
                            .OrderByDescending(x => x.realmIdx)
                            .ThenByDescending(x => x.exp)
                            .ToList();

                        if (list.Count == 0)
                        {
                            int rank = 1;
                            foreach (var p in sortedReal.Take(MAX_BOARD_SLOTS))
                            {
                                list.Add(new BoardSlot
                                {
                                    Nhanh = br,
                                    Hang = rank++,
                                    UserId = p.userId,
                                    BotIndex = -1,
                                    Name = p.name,
                                    RealmId = p.realmId
                                });
                            }
                            changed = true;
                        }
                        else
                        {
                            foreach (var p in sortedReal)
                            {
                                if (existingRealIds.Contains(p.userId)) continue;
                                // Ưu tiên thay suất NPC bot cuối bảng không bị khóa, hoặc thêm mới vào cuối
                                int botPos = -1;
                                for (int i = list.Count - 1; i >= 0; i--)
                                {
                                    if (!list[i].IsRealPlayer && !_lockedSlots.ContainsKey(SlotKey(br, list[i].Hang)))
                                    {
                                        botPos = i;
                                        break;
                                    }
                                }
                                if (botPos >= 0)
                                {
                                    list[botPos] = new BoardSlot
                                    {
                                        Nhanh = br,
                                        Hang = botPos + 1,
                                        UserId = p.userId,
                                        BotIndex = -1,
                                        Name = p.name,
                                        RealmId = p.realmId
                                    };
                                    existingRealIds.Add(p.userId);
                                    changed = true;
                                }
                                else if (list.Count < MAX_BOARD_SLOTS)
                                {
                                    list.Add(new BoardSlot
                                    {
                                        Nhanh = br,
                                        Hang = list.Count + 1,
                                        UserId = p.userId,
                                        BotIndex = -1,
                                        Name = p.name,
                                        RealmId = p.realmId
                                    });
                                    existingRealIds.Add(p.userId);
                                    changed = true;
                                }
                            }
                        }

                        // 3. Nếu nhánh chưa đủ 20 người chơi thật -> lấp thêm Tán Tu NPC ở các hạng dưới
                        int nextBotIdx = 0;
                        var usedBots = new HashSet<int>(list.Where(s => !s.IsRealPlayer).Select(s => s.BotIndex));
                        while (list.Count < MIN_BOARD_SLOTS)
                        {
                            while (usedBots.Contains(nextBotIdx)) nextBotIdx++;
                            var bot = BuildBotSpec(nextBotIdx);
                            list.Add(new BoardSlot
                            {
                                Nhanh = br,
                                Hang = list.Count + 1,
                                UserId = 0,
                                BotIndex = nextBotIdx,
                                Name = bot.Name,
                                RealmId = bot.RealmId
                            });
                            usedBots.Add(nextBotIdx);
                            nextBotIdx++;
                            changed = true;
                        }

                        if (changed)
                        {
                            for (int i = 0; i < list.Count; i++) list[i].Hang = i + 1;
                            PersistBranchBoard(br, list);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Server.Gi().Logger.Error("[ChienBang] SyncRealPlayersToBoards error", ex);
            }
        }

        private static void PersistBranchBoard(string nhanh, List<BoardSlot> slots)
        {
            try
            {
                using var conn = DbContext.gI().OpenData();
                using var tx = conn.BeginTransaction();
                using (var del = conn.CreateCommand())
                {
                    del.Transaction = tx;
                    del.CommandText = "DELETE FROM `chienbang_boards` WHERE `nhanh`=@nh;";
                    del.Parameters.AddWithValue("@nh", nhanh);
                    del.ExecuteNonQuery();
                }
                foreach (var s in slots)
                {
                    using var ins = conn.CreateCommand();
                    ins.Transaction = tx;
                    ins.CommandText = @"
                        INSERT INTO `chienbang_boards` (`nhanh`, `hang`, `user_id`, `bot_index`, `name`, `realm_id`)
                        VALUES (@nh, @h, @uid, @bi, @name, @realm);";
                    ins.Parameters.AddWithValue("@nh", nhanh);
                    ins.Parameters.AddWithValue("@h", s.Hang);
                    ins.Parameters.AddWithValue("@uid", s.UserId > 0 ? (object)s.UserId : DBNull.Value);
                    ins.Parameters.AddWithValue("@bi", s.BotIndex);
                    ins.Parameters.AddWithValue("@name", s.Name ?? "Tán Tu");
                    ins.Parameters.AddWithValue("@realm", s.RealmId ?? "luyen_khi_1");
                    ins.ExecuteNonQuery();
                }
                tx.Commit();
            }
            catch (Exception ex)
            {
                Server.Gi().Logger.Error($"[ChienBang] PersistBranchBoard({nhanh}) error", ex);
            }
        }

        public static void OnChangeDao(CharModel ch, string oldDao, string newDao)
        {
            if (ch == null || ch.UserId <= 0) return;
            EnsureInitialized();
            string oldBr = NormalizeBranch(oldDao);
            string newBr = NormalizeBranch(newDao);
            if (string.Equals(oldBr, newBr, StringComparison.OrdinalIgnoreCase)) return;

            lock (_boardLock)
            {
                if (_boards.TryGetValue(oldBr, out var oldList))
                {
                    int idx = oldList.FindIndex(s => s.UserId == ch.UserId);
                    if (idx >= 0)
                    {
                        oldList.RemoveAt(idx);
                        for (int i = 0; i < oldList.Count; i++) oldList[i].Hang = i + 1;
                        PersistBranchBoard(oldBr, oldList);
                    }
                }
            }
        }

        // ==================== HỆ THỐNG LƯỢT (10/10 + HỒI 2 GIỜ/LƯỢT + MUA 1000 LT) ====================
        private static (int luotCon, int luotMua, long hoiSauMs, long hoiLucDen) SyncAndGetTurns(CharModel ch, long nowMs)
        {
            lock (ch.InventoryLock)
            {
                var cb = ItemHandler.EnsureObj(ch.SaveData, "chienBang");
                int curDay = GetChienBangDay(nowMs);
                int ver = cb.Value<int?>("ver") ?? 0;
                int savedDay = cb.Value<int?>("ngay") ?? -1;
                int luot = cb.Value<int?>("luot") ?? LUOT_MOI_NGAY;
                long hoiLuc = cb.Value<long?>("hoiLuc") ?? 0;
                int daMua = cb.Value<int?>("daMua") ?? 0;
                bool changed = false;

                if (ver != TURNS_SCHEMA_VER || savedDay != curDay)
                {
                    ver = TURNS_SCHEMA_VER;
                    savedDay = curDay;
                    luot = LUOT_MOI_NGAY;
                    hoiLuc = 0;
                    daMua = 0;
                    changed = true;
                }
                else
                {
                    if (luot < 0) { luot = 0; changed = true; }
                    if (luot < LUOT_MOI_NGAY)
                    {
                        if (hoiLuc <= 0)
                        {
                            hoiLuc = nowMs;
                            changed = true;
                        }
                        else if (nowMs > hoiLuc)
                        {
                            long elapsed = nowMs - hoiLuc;
                            int regen = (int)(elapsed / REGEN_INTERVAL_MS);
                            if (regen > 0)
                            {
                                luot = Math.Min(LUOT_MOI_NGAY, luot + regen);
                                hoiLuc = luot >= LUOT_MOI_NGAY ? 0 : hoiLuc + regen * REGEN_INTERVAL_MS;
                                changed = true;
                            }
                        }
                    }
                    else if (hoiLuc != 0)
                    {
                        hoiLuc = 0;
                        changed = true;
                    }
                }

                if (changed)
                {
                    cb["ver"] = ver;
                    cb["ngay"] = savedDay;
                    cb["luot"] = luot;
                    cb["hoiLuc"] = hoiLuc;
                    cb["daMua"] = daMua;
                    ch.Dirty = true;
                }

                long hoiLucDen = (luot < LUOT_MOI_NGAY && hoiLuc > 0) ? (hoiLuc + REGEN_INTERVAL_MS) : 0;
                long hoiSauMs = hoiLucDen > 0 ? Math.Max(0, hoiLucDen - nowMs) : 0;
                return (luot, daMua, hoiSauMs, hoiLucDen);
            }
        }

        private static bool TryConsumeOneTurn(CharModel ch, long nowMs, out string err)
        {
            err = null;
            lock (ch.InventoryLock)
            {
                var (luotCon, _, _, _) = SyncAndGetTurns(ch, nowMs);
                if (luotCon <= 0)
                {
                    err = "Đã hết lượt khiêu chiến! Tự hồi 1 lượt sau 2 giờ hoặc mua thêm với 1.000 Linh Thạch.";
                    return false;
                }
                var cb = ItemHandler.EnsureObj(ch.SaveData, "chienBang");
                int nextLuot = luotCon - 1;
                cb["luot"] = nextLuot;
                if (nextLuot < LUOT_MOI_NGAY && (cb.Value<long?>("hoiLuc") ?? 0) <= 0)
                    cb["hoiLuc"] = nowMs;
                ch.Dirty = true;
                return true;
            }
        }

        // ==================== RPC ROUTER (`chienbang.*`) ====================
        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            EnsureInitialized();
            long now = ServerUtils.CurrentTimeMillis();

            switch (cmd)
            {
                case "chienbang.xem":
                    HandleXem(ch, rid, args, now);
                    return true;

                case "chienbang.soi":
                    HandleSoi(ch, rid, args);
                    return true;

                case "chienbang.mua":
                    HandleMuaLuot(ch, rid, now);
                    return true;

                case "chienbang.danh":
                    HandleStartBattle(ch, rid, args, now);
                    return true;

                default:
                    return false;
            }
        }

        private static string SlotKey(string nhanh, int hang) => $"{nhanh}:{hang}";

        private static bool CanChallengeRank(int myRank, int targetRank, int totalSlots)
        {
            if (targetRank < 1 || targetRank > totalSlots) return false;
            if (myRank > 0)
                return targetRank < myRank && (myRank - targetRank) <= KHIEU_CHIEN_TOI_DA;
            return targetRank > Math.Max(0, totalSlots - KHIEU_CHIEN_TOI_DA);
        }

        private static void HandleXem(CharModel ch, int rid, JObject args, long nowMs)
        {
            SyncRealPlayersToBoards(force: false);

            string myBranch = GetPlayerBranch(ch);
            string reqBranch = args?.Value<string>("nhanh");
            string viewBranch = string.IsNullOrWhiteSpace(reqBranch) ? myBranch : NormalizeBranch(reqBranch);
            bool isMyBranch = string.Equals(viewBranch, myBranch, StringComparison.OrdinalIgnoreCase);

            var (luotCon, luotMua, hoiSauMs, hoiLucDen) = SyncAndGetTurns(ch, nowMs);
            bool inMatch = IsPlayerInMatch(ch.Uid);
            long chotLuc = GetNextResetMs(nowMs);

            var cache = Cache.Gi();
            int myRank = 0;
            int totalSlots = 0;
            string deNhatName = "";
            var bangRows = new List<object>();
            List<object> lichSuRows;

            lock (_boardLock)
            {
                var list = _boards[viewBranch];
                totalSlots = list.Count;
                if (isMyBranch)
                {
                    myRank = list.FirstOrDefault(s => s.UserId == ch.UserId)?.Hang ?? 0;
                }
                else
                {
                    myRank = _boards[myBranch].FirstOrDefault(s => s.UserId == ch.UserId)?.Hang ?? 0;
                }

                var hist = _history[viewBranch];
                if (hist.Count > 0)
                    deNhatName = hist[0].Name;
                else if (list.Count > 0 && list[0].IsRealPlayer)
                    deNhatName = list[0].Name;

                lichSuRows = hist.Select(x => (object)new { ngay = x.Ngay, ten = x.Name, laNguoi = x.LaNguoi }).ToList();

                var pickIndices = new SortedSet<int>();
                int topShow = Math.Min(10, list.Count);
                for (int i = 0; i < topShow; i++) pickIndices.Add(i);

                if (isMyBranch)
                {
                    if (myRank > 0)
                    {
                        int from = Math.Max(0, myRank - 1 - KHIEU_CHIEN_TOI_DA);
                        int to = Math.Min(list.Count - 1, myRank + 2);
                        for (int i = from; i <= to; i++) pickIndices.Add(i);
                    }
                    else
                    {
                        int from = Math.Max(0, list.Count - KHIEU_CHIEN_TOI_DA - 1);
                        for (int i = from; i < list.Count; i++) pickIndices.Add(i);
                    }
                }

                foreach (int idx in pickIndices)
                {
                    var s = list[idx];
                    bool laToi = s.IsRealPlayer && s.UserId == ch.UserId;
                    bool danhDuoc = isMyBranch && !laToi && CanChallengeRank(myRank, s.Hang, totalSlots);
                    bool dangBiDanh = _lockedSlots.ContainsKey(SlotKey(viewBranch, s.Hang))
                                      || (s.UserId > 0 && _lockedDefenderUsers.ContainsKey(s.UserId));
                    var rTpl = cache.GetRealm(s.RealmId);
                    bangRows.Add(new
                    {
                        hang = s.Hang,
                        ten = s.Name,
                        canhGioi = rTpl?.Name ?? s.RealmId,
                        realmId = s.RealmId,
                        laToi,
                        laNguoi = s.IsRealPlayer,
                        danhDuoc,
                        dangBiDanh
                    });
                }
            }

            var dsNhanh = Branches.Select(b => new { id = b, ten = BranchNames[b] }).ToArray();
            var extra = new Dictionary<string, object>
            {
                ["nhanh"] = viewBranch,
                ["nhanhToi"] = myBranch,
                ["dsNhanh"] = dsNhanh,
                ["danhHieu"] = BranchTitles[viewBranch],
                ["deNhat"] = deNhatName,
                ["soDong"] = totalSlots,
                ["hangToi"] = myRank,
                ["luotCon"] = luotCon,
                ["luotMoiNgay"] = LUOT_MOI_NGAY,
                ["luotMua"] = luotMua,
                ["muaToiDa"] = MUA_TOI_DA_NGAY,
                ["giaMua"] = (luotMua < MUA_TOI_DA_NGAY) ? GIA_MUA_LUOT : 0,
                ["hoiSauMs"] = hoiSauMs,
                ["hoiLucDen"] = hoiLucDen,
                ["hoiChuKyMs"] = REGEN_INTERVAL_MS,
                ["bayGio"] = nowMs,
                ["chotLuc"] = chotLuc,
                ["dangTrongTran"] = inMatch,
                ["bang"] = bangRows,
                ["lichSu"] = lichSuRows
            };

            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: extra));
        }

        private static void HandleSoi(CharModel ch, int rid, JObject args)
        {
            int hang = args?.Value<int?>("hang") ?? 0;
            string reqBranch = args?.Value<string>("nhanh");
            string viewBranch = string.IsNullOrWhiteSpace(reqBranch) ? GetPlayerBranch(ch) : NormalizeBranch(reqBranch);

            BoardSlot slot;
            lock (_boardLock)
            {
                slot = _boards[viewBranch].FirstOrDefault(s => s.Hang == hang);
            }
            if (slot == null)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "Không tìm thấy suất hạng này."));
                return;
            }

            object inspect;
            if (slot.IsRealPlayer)
            {
                var target = ClientManager.Gi().GetCharacter(slot.UserId.ToString()) ?? CharacterDB.GetByUserId(slot.UserId);
                if (target == null)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "Không tải được dữ liệu tu sĩ này."));
                    return;
                }
                target.RecalculateStats(refill: false);
                object tongObj = null;
                if (target.SectId.HasValue && SectManager.Gi().Sects.TryGetValue(target.SectId.Value, out var sect))
                    tongObj = new { id = sect.Id, ten = sect.Name, phe = sect.Phe, cap = sect.Level, chuc = target.SectRole ?? "member" };
                var tr = Cache.Gi().GetRealm(target.RealmId);
                inspect = new
                {
                    id = target.Uid,
                    name = target.Name,
                    realm = target.RealmId,
                    cfg = target.Appearance ?? new JObject(),
                    equipment = target.SaveData?["equipment"] ?? new JObject(),
                    tong = tongObj,
                    stats = new
                    {
                        hp = target.HpMax,
                        hpMax = target.HpMax,
                        mp = target.MpMax,
                        mpMax = target.MpMax,
                        sp = tr.SpMax,
                        spMax = tr.SpMax,
                        bp = target.BpMax,
                        bpMax = target.BpMax,
                        atk = target.GetAttackPower(),
                        exp = target.Exp,
                        kills = target.Kills
                    }
                };
            }
            else
            {
                var bot = BuildBotSpec(Math.Max(0, slot.BotIndex));
                var br = Cache.Gi().GetRealm(bot.RealmId);
                inspect = new
                {
                    id = $"cb-bot-{slot.BotIndex}",
                    name = bot.Name,
                    realm = bot.RealmId,
                    cfg = bot.Appearance,
                    equipment = bot.Equipment,
                    tong = (object)null,
                    stats = new
                    {
                        hp = bot.HpMax,
                        hpMax = bot.HpMax,
                        mp = bot.MpMax,
                        mpMax = bot.MpMax,
                        sp = br.SpMax,
                        spMax = br.SpMax,
                        bp = bot.BpMax,
                        bpMax = bot.BpMax,
                        atk = bot.Atk,
                        exp = 0L,
                        kills = 0
                    }
                };
            }

            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
            {
                ["inspect"] = inspect
            }));
        }

        private static void HandleMuaLuot(CharModel ch, int rid, long nowMs)
        {
            var h = ch.CharacterHandler;

            if (_lastBuyReqMs.TryGetValue(ch.Uid, out var lastBuy) && nowMs - lastBuy < BUY_SPAM_CD_MS)
            {
                h.SendMessage(Service.Ack(rid, false, why: "Thao tác quá nhanh, vui lòng chờ giây lát."));
                return;
            }
            _lastBuyReqMs[ch.Uid] = nowMs;

            int newLuotCon;
            int newLuotMua;
            long hoiSauMs;
            long hoiLucDen;

            lock (ch.InventoryLock)
            {
                var (luotCon, luotMua, _, _) = SyncAndGetTurns(ch, nowMs);
                if (luotMua >= MUA_TOI_DA_NGAY)
                {
                    h.SendMessage(Service.Ack(rid, false, why: $"Hôm nay đã mua tối đa {MUA_TOI_DA_NGAY} lượt."));
                    return;
                }
                if (ch.Stones < GIA_MUA_LUOT && ch.Player?.IsAdmin != true)
                {
                    h.SendMessage(Service.Ack(rid, false, why: $"Cần {GIA_MUA_LUOT:N0} Linh Thạch để mua thêm 1 lượt."));
                    return;
                }
                if (ch.Stones >= GIA_MUA_LUOT)
                    ch.Stones -= GIA_MUA_LUOT;

                var cb = ItemHandler.EnsureObj(ch.SaveData, "chienBang");
                newLuotCon = luotCon + 1;
                newLuotMua = luotMua + 1;
                cb["luot"] = newLuotCon;
                cb["daMua"] = newLuotMua;
                if (newLuotCon >= LUOT_MOI_NGAY)
                    cb["hoiLuc"] = 0;
                ch.Dirty = true;

                long hoiLuc = cb.Value<long?>("hoiLuc") ?? 0;
                hoiLucDen = (newLuotCon < LUOT_MOI_NGAY && hoiLuc > 0) ? (hoiLuc + REGEN_INTERVAL_MS) : 0;
                hoiSauMs = hoiLucDen > 0 ? Math.Max(0, hoiLucDen - nowMs) : 0;
            }

            CharacterDB.Update(ch);
            h.PushState("chienbang_mua");
            h.SendMessage(Service.Ack(rid, true,
                toast: $"Đã mua thêm 1 lượt Chiến Bảng (-{GIA_MUA_LUOT:N0} Linh Thạch). Hiện có {newLuotCon} lượt!",
                extra: new Dictionary<string, object>
                {
                    ["luotCon"] = newLuotCon,
                    ["luotMua"] = newLuotMua,
                    ["giaMua"] = (newLuotMua < MUA_TOI_DA_NGAY) ? GIA_MUA_LUOT : 0,
                    ["hoiSauMs"] = hoiSauMs,
                    ["hoiLucDen"] = hoiLucDen
                }));
        }

        // ==================== KHỞI TẠO TRẬN ĐẤU NHÂN BẢN (CHỐNG BUG & CHỐNG TRÙNG) ====================
        private static void HandleStartBattle(CharModel ch, int rid, JObject args, long nowMs)
        {
            var h = ch.CharacterHandler;
            int targetRank = args?.Value<int?>("hang") ?? 0;
            if (targetRank <= 0)
            {
                h.SendMessage(Service.Ack(rid, false, why: "Hạng khiêu chiến không hợp lệ."));
                return;
            }

            if (ch.Downed || ch.Hp <= 0)
            {
                h.SendMessage(Service.Ack(rid, false, why: "Đang trọng thương, chưa thể lên đài."));
                return;
            }
            if (IsChienBangMap(ch.MapId) || TamKiepHandler.IsTamCanhMap(ch.MapId) || DuelManager.Gi().IsInDuel(ch.Uid))
            {
                h.SendMessage(Service.Ack(rid, false, why: "Đạo hữu đang ở trong một trận đấu khác."));
                return;
            }

            string myBranch = GetPlayerBranch(ch);
            MatchSession match;
            BoardSlot defenderSlot;
            int myRank;

            // KHÓA NGUYÊN TỬ 3 TẦNG: chống spam click, chống đánh liên tục, chống 2 người đánh trùng 1 suất
            lock (_matchLock)
            {
                if (_matchesByChallenger.ContainsKey(ch.Uid))
                {
                    h.SendMessage(Service.Ack(rid, false, why: "Đạo hữu đang trong một trận Chiến Bảng khác!"));
                    return;
                }
                if (_lastChallengeReqMs.TryGetValue(ch.Uid, out var lastReq) && nowMs - lastReq < CHALLENGE_SPAM_CD_MS)
                {
                    h.SendMessage(Service.Ack(rid, false, why: "Đang xử lý yêu cầu trước đó, vui lòng chờ giây lát."));
                    return;
                }
                if (_postMatchCooldownUntilMs.TryGetValue(ch.Uid, out var cdUntil) && nowMs < cdUntil)
                {
                    int sec = Math.Max(1, (int)Math.Ceiling((cdUntil - nowMs) / 1000.0));
                    h.SendMessage(Service.Ack(rid, false, why: $"Vui lòng nghỉ {sec} giây trước khi khiêu chiến trận tiếp theo."));
                    return;
                }

                string slotKey = SlotKey(myBranch, targetRank);

                lock (_boardLock)
                {
                    var list = _boards[myBranch];
                    myRank = list.FirstOrDefault(s => s.UserId == ch.UserId)?.Hang ?? 0;
                    if (!CanChallengeRank(myRank, targetRank, list.Count))
                    {
                        h.SendMessage(Service.Ack(rid, false, why: "Chỉ có thể khiêu chiến tối đa 5 hạng phía trên trong nhánh của bạn."));
                        return;
                    }
                    defenderSlot = list[targetRank - 1];
                    if (defenderSlot.IsRealPlayer && defenderSlot.UserId == ch.UserId)
                    {
                        h.SendMessage(Service.Ack(rid, false, why: "Không thể tự khiêu chiến chính mình."));
                        return;
                    }
                }

                if (_lockedSlots.ContainsKey(slotKey) ||
                    (defenderSlot.UserId > 0 && _lockedDefenderUsers.ContainsKey(defenderSlot.UserId)))
                {
                    h.SendMessage(Service.Ack(rid, false, why: "Suất hạng này đang có đạo hữu khác khiêu chiến. Vui lòng thử lại sau!"));
                    return;
                }

                if (!TryConsumeOneTurn(ch, nowMs, out var turnErr))
                {
                    h.SendMessage(Service.Ack(rid, false, why: turnErr));
                    return;
                }

                _lastChallengeReqMs[ch.Uid] = nowMs;

                long matchId = Interlocked.Increment(ref _nextMatchId);
                var (clone, cloneAtk, copiedSkills) = BuildDefenderClone(matchId, defenderSlot);

                string retMap = IsChienBangMap(ch.MapId) ? "tan_vien" : ch.MapId;
                int retX = IsChienBangMap(ch.MapId) ? 14 * TILE : ch.X;
                int retY = IsChienBangMap(ch.MapId) ? 18 * TILE : ch.Y;

                match = new MatchSession
                {
                    MatchId = matchId,
                    ChallengerUid = ch.Uid,
                    ChallengerUserId = ch.UserId,
                    Nhanh = myBranch,
                    ChallengerOldRank = myRank,
                    TargetRank = targetRank,
                    DefenderUserId = defenderSlot.UserId,
                    DefenderBotIndex = defenderSlot.BotIndex,
                    DefenderName = defenderSlot.Name,
                    SlotLockKey = slotKey,
                    ArenaTheme = EpicBattleArenas[(int)((matchId - 1) % EpicBattleArenas.Length)],
                    Clone = clone,
                    CloneAtk = cloneAtk,
                    CopiedSkills = copiedSkills,
                    EnteredAtMs = nowMs,
                    FightStartAtMs = nowMs,
                    LastCloneAttackMs = nowMs + 450,
                    EndsAtMs = nowMs + TRAN_KEO_DAI_MS,
                    FightStarted = true,
                    ResolvedFlag = 0,
                    ReturnMap = retMap,
                    ReturnX = retX,
                    ReturnY = retY
                };

                _matchesByChallenger[ch.Uid] = match;
                _lockedSlots[slotKey] = ch.Uid;
                if (defenderSlot.UserId > 0)
                    _lockedDefenderUsers[defenderSlot.UserId] = ch.Uid;
            }

            CharacterDB.Update(ch);
            ch.Hp = ch.HpMax;
            ch.Mp = ch.MpMax;
            ch.Bp = ch.BpMax;
            ch.Sp = ch.SpMax;
            ch.Downed = false;
            ch.Fly = 0;

            MapManager.Gi().JoinMap(ch, MAP_DAI, 1, SPAWN_LEFT_X, SPAWN_Y, 2);
            if (ch.Zone != null)
            {
                lock (ch.Zone.Monsters) { ch.Zone.Monsters.Clear(); }
            }

            // Gửi nhân bản đối thủ VÀ kích hoạt ngay trạng thái Duel để client khóa mục tiêu, đánh tay, tung chiêu & bật Auto được ngay!
            h.SendMessage(Service.Join(match.Clone));
            h.SendMessage(Service.Duel(new
            {
                act = "start",
                id = match.Clone.Uid,
                name = match.Clone.Name,
                damage = 0,
                foeDamage = 0,
                endsAt = match.EndsAtMs,
                tournament = true
            }));
            h.PushState("chienbang_start");

            string tag = defenderSlot.IsRealPlayer ? "Nhân bản tu sĩ" : "Tán tu";
            h.SendMessage(Service.Ack(rid, true,
                toast: $"Khai chiến Hạng #{targetRank} [{match.DefenderName}] ({tag}) trên Chiến Bảng Đài!"));
            h.SendMessage(Service.Chat(ch.Uid, "Chiến Bảng Đài",
                $"Đối thủ Hạng #{targetRank}: [{match.DefenderName}] ({Cache.Gi().GetRealm(match.Clone.RealmId)?.Name}) — mang {match.CopiedSkills.Count} tuyệt học. Chiến đấu!"));
        }

        private static (CharModel clone, int atk, List<SkillTemplate> skills) BuildDefenderClone(long matchId, BoardSlot slot)
        {
            string cloneUid = $"cb_clone_{matchId}";

            if (slot.IsRealPlayer)
            {
                var target = ClientManager.Gi().GetCharacter(slot.UserId.ToString()) ?? CharacterDB.GetByUserId(slot.UserId);
                if (target != null)
                {
                    target.RecalculateStats(refill: false);
                    var skills = CollectCharacterSkills(target);
                    var clone = new CharModel
                    {
                        Uid = cloneUid,
                        Name = target.Name,
                        RealmId = target.RealmId,
                        Appearance = target.Appearance != null ? (JObject)target.Appearance.DeepClone() : new JObject(),
                        SaveData = target.SaveData != null ? (JObject)target.SaveData.DeepClone() : new JObject(),
                        SectId = target.SectId,
                        MapId = MAP_DAI,
                        ZoneId = 1,
                        X = SPAWN_RIGHT_X,
                        Y = SPAWN_Y,
                        Dir = 1,
                        State = "idle",
                        Fly = 0,
                        HpMax = Math.Max(150, target.HpMax),
                        MpMax = Math.Max(80, target.MpMax),
                        BpMax = Math.Max(0, target.BpMax),
                        Downed = false
                    };
                    clone.Hp = clone.HpMax;
                    clone.Mp = clone.MpMax;
                    clone.Bp = clone.BpMax;

                    int realAtk = Math.Max(16, (int)Math.Round(target.GetAttackPower() * 0.78));
                    return (clone, realAtk, skills);
                }
            }

            var bot = BuildBotSpec(Math.Max(0, slot.BotIndex));
            var botSave = new JObject
            {
                ["equipment"] = bot.Equipment.DeepClone(),
                ["bag"] = bot.Bag.DeepClone()
            };
            var botClone = new CharModel
            {
                Uid = cloneUid,
                Name = bot.Name,
                RealmId = bot.RealmId,
                Appearance = (JObject)bot.Appearance.DeepClone(),
                SaveData = botSave,
                MapId = MAP_DAI,
                ZoneId = 1,
                X = SPAWN_RIGHT_X,
                Y = SPAWN_Y,
                Dir = 1,
                State = "idle",
                Fly = 0,
                HpMax = bot.HpMax,
                MpMax = bot.MpMax,
                BpMax = bot.BpMax,
                Downed = false
            };
            botClone.Hp = botClone.HpMax;
            botClone.Mp = botClone.MpMax;
            botClone.Bp = botClone.BpMax;
            return (botClone, bot.Atk, bot.Skills);
        }

        private static List<SkillTemplate> CollectCharacterSkills(CharModel target)
        {
            var list = new List<SkillTemplate>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var cache = Cache.Gi();
            var bag = target.SaveData?["bag"] as JObject;
            var linhNgo = target.SaveData?["flags"]?["linhNgo"] as JObject;

            void TryAdd(string rawId)
            {
                if (string.IsNullOrWhiteSpace(rawId)) return;
                string skId = rawId.Trim();
                if (skId.StartsWith("bi_tich_", StringComparison.OrdinalIgnoreCase))
                    skId = skId.Substring("bi_tich_".Length);
                if (skId == "so_xich_chan") skId = "xich_chan";
                if (skId == "cuu_huyet_tran") skId = "cuu_huyet_kiem_tran";
                if (skId == "hoa_kim_thuong") skId = "kim_thuong_giang_the";
                if (skId == "ngu_kiem") skId = "ngu_kiem_thuat";

                if (seen.Contains(skId)) return;
                if (!cache.Skills.TryGetValue(skId, out var tpl)) return;
                if (string.Equals(tpl.Shape, "self", StringComparison.OrdinalIgnoreCase)) return;
                seen.Add(skId);
                list.Add(tpl);
            }

            if (bag != null)
            {
                foreach (var prop in bag.Properties())
                    if ((prop.Value.Value<int?>() ?? 0) > 0) TryAdd(prop.Name);
            }
            if (linhNgo != null)
            {
                foreach (var prop in linhNgo.Properties())
                    if ((prop.Value.Value<int?>() ?? 0) > 0) TryAdd(prop.Name);
            }
            if (target.SaveData?["skills"] is JArray skArr)
            {
                foreach (var t in skArr) TryAdd(t?.ToString());
            }

            // Luôn đảm bảo nhân bản có tối thiểu 2–3 chiêu thức mặc định nếu chủ nhân vật chưa học đủ bí tịch
            if (list.Count < 2)
            {
                foreach (var fid in FallbackSkills)
                {
                    if (list.Count >= 3) break;
                    if (!seen.Contains(fid) && cache.Skills.TryGetValue(fid, out var tpl))
                    {
                        seen.Add(fid);
                        list.Add(tpl);
                    }
                }
            }
            return list;
        }

        private sealed class BotSpec
        {
            public string Name;
            public string RealmId;
            public JObject Appearance;
            public JObject Equipment;
            public JObject Bag;
            public int HpMax;
            public int MpMax;
            public int BpMax;
            public int Atk;
            public List<SkillTemplate> Skills = new();
        }

        private static BotSpec BuildBotSpec(int idx)
        {
            idx = Math.Clamp(idx, 0, 49);
            string name = BotSurnames[(5 * idx + 2) % BotSurnames.Length] + " " + BotGivenNames[(11 * idx + 4) % BotGivenNames.Length];
            string gender = ((7 * idx + 3) % 5 < 2) ? "female" : "male";
            string[] outfits = { "bach_y", "hac_y", "lam_y", "tu_quang_y", "thanh_y" };
            string[] hairsM = { "dao_dong", "dao_ke", "ma_vi" };
            string[] hairsF = { "tien_tu", "bach_nguyet_tram" };
            string hair = gender == "female" ? hairsF[idx % hairsF.Length] : hairsM[idx % hairsM.Length];

            string realmId = idx switch
            {
                < 2  => "luyen_khi_11",
                < 5  => "luyen_khi_9",
                < 9  => "luyen_khi_7",
                < 14 => "luyen_khi_5",
                < 20 => "luyen_khi_3",
                _    => "luyen_khi_2"
            };
            string weapon = idx < 5 ? "huyet_kiem" : idx < 12 ? "thiet_kiem" : "truc_kiem";
            string armor = idx < 10 ? "giap_moc_tam" : "";

            var realmTpl = Cache.Gi().GetRealm(realmId);
            var equip = new JObject { ["vu_khi"] = weapon };
            if (!string.IsNullOrEmpty(armor)) equip["giap"] = armor;

            var bag = new JObject();
            var skills = new List<SkillTemplate>();
            var skillIds = idx < 5
                ? new[] { "hoa_cau", "dia_thich", "bang_thau" }
                : idx < 14
                    ? new[] { "hoa_cau", "phong_nhan" }
                    : new[] { "hoa_cau" };
            foreach (var sid in skillIds)
            {
                bag["bi_tich_" + sid] = 1;
                if (Cache.Gi().Skills.TryGetValue(sid, out var tpl)) skills.Add(tpl);
            }

            var app = new JObject
            {
                ["name"] = name,
                ["gender"] = gender,
                ["hair"] = hair,
                ["hairColor"] = (idx % 3 != 0) ? "hac" : "nau",
                ["beard"] = "none",
                ["outfit"] = outfits[(3 * idx) % outfits.Length],
                ["eyeColor"] = "brown",
                ["shoes"] = "cloth",
                ["accessory"] = (idx % 4 == 0) ? "jade" : "none",
                ["hat"] = "none",
                ["bag"] = "pouch",
                ["skin"] = "light",
                ["aura"] = "none",
                ["weapon"] = weapon
            };

            return new BotSpec
            {
                Name = name,
                RealmId = realmId,
                Appearance = app,
                Equipment = equip,
                Bag = bag,
                HpMax = Math.Max(140, realmTpl.HpMax),
                MpMax = Math.Max(80, realmTpl.MpMax),
                BpMax = Math.Max(20, realmTpl.BpMax),
                Atk = Math.Max(14, (int)Math.Round(Cache.Gi().GetBaseAttackForRealm(realmTpl.Index) * 0.72)),
                Skills = skills
            };
        }

        // ==================== CLONE SNAPSHOT, DAMAGE & COMBAT TICK ====================
        public static object GetCloneSnap(Zone zone)
        {
            if (zone == null || !IsChienBangMap(zone.Map.Id) || string.IsNullOrEmpty(zone.OwnerUid)) return null;
            if (!_matchesByChallenger.TryGetValue(zone.OwnerUid, out var match) || match.Finished || match.Clone == null) return null;
            return match.Clone.ToSnapObject();
        }

        public static CharModel GetActiveCloneFor(CharModel ch)
        {
            if (ch == null || !IsChienBangMap(ch.MapId)) return null;
            if (!_matchesByChallenger.TryGetValue(ch.Uid, out var match) || match.Finished || !match.FightStarted || match.Clone == null) return null;
            return match.Clone.Downed ? null : match.Clone;
        }

        public static bool ApplyDamageToClone(CharModel attacker, int dmg)
        {
            if (attacker == null || !IsChienBangMap(attacker.MapId)) return false;
            if (!_matchesByChallenger.TryGetValue(attacker.Uid, out var match) || match.Finished || !match.FightStarted || match.Clone == null) return false;
            var clone = match.Clone;
            if (clone.Downed) return false;

            dmg = Math.Max(1, dmg);
            int dealt = dmg;
            if (clone.Bp > 0)
            {
                int absorb = Math.Min(clone.Bp, dmg);
                clone.Bp -= absorb;
                dmg -= absorb;
            }
            if (dmg > 0)
                clone.Hp = Math.Max(0, clone.Hp - dmg);
            match.PlayerDamage += dealt;

            var h = attacker.CharacterHandler;
            h.SendMessage(Service.Hit(clone.Uid, dealt, isPlayer: true));
            h.SendMessage(Service.Duel(new
            {
                act = "progress",
                id = clone.Uid,
                name = clone.Name,
                damage = match.PlayerDamage,
                foeDamage = match.CloneDamage,
                endsAt = match.EndsAtMs
            }));

            if (clone.Hp <= 0)
            {
                clone.Downed = true;
                clone.State = "down";
                ResolveMatch(attacker, match, win: true, ServerUtils.CurrentTimeMillis(), "downed");
            }
            return true;
        }

        /// <summary>
        /// Chỉ xử thua khi nhân vật rời khỏi bản đồ `chien_bang_dai` (KHÔNG hủy trận lúc rời `tan_vien` để bước vào đài!).
        /// </summary>
        public static void OnLeaveZone(CharModel ch, Zone leftZone)
        {
            if (ch == null || leftZone == null || !IsChienBangMap(leftZone.Map.Id)) return;
            OnLeaveOrDisconnect(ch);
        }

        public static void OnLeaveOrDisconnect(CharModel ch)
        {
            if (ch == null) return;
            if (_matchesByChallenger.TryGetValue(ch.Uid, out var match) && !match.Finished)
            {
                ResolveMatch(ch, match, win: false, ServerUtils.CurrentTimeMillis(), "left", skipTeleport: true);
            }
        }

        public static void TickZone(Zone zone, long nowMs, double dtSec)
        {
            if (zone == null || !IsChienBangMap(zone.Map.Id) || string.IsNullOrEmpty(zone.OwnerUid)) return;
            if (!_matchesByChallenger.TryGetValue(zone.OwnerUid, out var match) || match.Finished) return;

            var ch = zone.Characters.Values.FirstOrDefault(c => c.Uid == match.ChallengerUid);
            if (ch == null)
            {
                ResolveMatch(ClientManager.Gi().GetCharacter(match.ChallengerUid), match, win: false, nowMs, "left", skipTeleport: true);
                return;
            }

            var clone = match.Clone;
            if (clone == null) return;

            if (!match.FightStarted && nowMs >= match.FightStartAtMs)
            {
                match.FightStarted = true;
                match.LastCloneAttackMs = nowMs;
                ch.CharacterHandler.SendMessage(Service.Duel(new
                {
                    act = "start",
                    id = clone.Uid,
                    name = clone.Name,
                    damage = 0,
                    foeDamage = 0,
                    endsAt = match.EndsAtMs
                }));
            }
            if (!match.FightStarted) return;

            double dx = ch.X - clone.X;
            double dy = ch.Y - clone.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            clone.Dir = Math.Abs(dx) >= Math.Abs(dy) ? (dx < 0 ? 1 : 2) : (dy < 0 ? 3 : 0);

            if (dist > 54)
            {
                double step = Math.Min(dist - 40, 118.0 * dtSec);
                clone.X = Math.Clamp(clone.X + (int)Math.Round(dx / dist * step), 10 * TILE, 24 * TILE);
                clone.Y = Math.Clamp(clone.Y + (int)Math.Round(dy / dist * step), 8 * TILE, 18 * TILE);
                clone.State = "walk";
            }
            else
            {
                clone.State = "idle";
            }

            if (dist <= 260 && nowMs - match.LastCloneAttackMs >= 1150)
            {
                SkillTemplate pickedSkill = PickReadySkill(match, dist, nowMs);
                bool useSpell = pickedSkill != null && (dist > 110 || (match.CloneAttackCount % 3) != 2);

                if (useSpell || dist <= 135)
                {
                    match.LastCloneAttackMs = nowMs;
                    match.CloneAttackCount++;
                    clone.State = "attack";

                    int dmg;
                    if (useSpell)
                    {
                        long cdMs = (long)Math.Clamp(pickedSkill.Cd * 850.0, 2200.0, 7500.0);
                        match.SkillReadyAtMs[pickedSkill.Id] = nowMs + cdMs;
                        double skMul = Math.Clamp(pickedSkill.Power > 0 ? pickedSkill.Power : 1.18, 1.05, 1.38);
                        dmg = (int)Math.Round(match.CloneAtk * skMul * (0.94 + ServerUtils.RandomDouble() * 0.14));
                        if (ServerUtils.RandomNumber(0, 100) < 12)
                            dmg = (int)Math.Round(dmg * 1.25);

                        ch.CharacterHandler.SendMessage(Service.Act(new
                        {
                            id = clone.Uid,
                            k = "spell",
                            s = pickedSkill.Id,
                            d = clone.Dir,
                            x = clone.X,
                            y = clone.Y,
                            ax = ch.X,
                            ay = ch.Y,
                            t = ch.Uid
                        }));
                    }
                    else
                    {
                        dmg = (int)Math.Round(match.CloneAtk * (0.94 + ServerUtils.RandomDouble() * 0.12));
                        if (ServerUtils.RandomNumber(0, 100) < 10)
                            dmg = (int)Math.Round(dmg * 1.22);
                        ch.CharacterHandler.SendMessage(Service.Act(new { id = clone.Uid, k = "swing", dir = clone.Dir }));
                    }

                    dmg = Math.Max(8, dmg);
                    match.CloneDamage += dmg;
                    ch.CharacterHandler.TakeDamage(dmg, clone.Uid);
                    ch.CharacterHandler.SendMessage(Service.Duel(new
                    {
                        act = "progress",
                        id = clone.Uid,
                        name = clone.Name,
                        damage = match.PlayerDamage,
                        foeDamage = match.CloneDamage,
                        endsAt = match.EndsAtMs
                    }));
                }
            }

            if (ch.Downed || ch.Hp <= 0)
            {
                ResolveMatch(ch, match, win: false, nowMs, "downed");
                return;
            }
            if (nowMs >= match.EndsAtMs)
            {
                double myPct = ch.HpMax > 0 ? (double)ch.Hp / ch.HpMax : 0;
                double foePct = clone.HpMax > 0 ? (double)clone.Hp / clone.HpMax : 0;
                bool winByTimeout = myPct > foePct || (Math.Abs(myPct - foePct) < 0.0001 && match.PlayerDamage > match.CloneDamage);
                ResolveMatch(ch, match, win: winByTimeout, nowMs, "timeout");
            }
        }

        private static SkillTemplate PickReadySkill(MatchSession match, double dist, long nowMs)
        {
            if (match.CopiedSkills == null || match.CopiedSkills.Count == 0) return null;
            int n = match.CopiedSkills.Count;
            for (int step = 0; step < n; step++)
            {
                int idx = (match.NextSkillCursor + step) % n;
                var sk = match.CopiedSkills[idx];
                if (match.SkillReadyAtMs.TryGetValue(sk.Id, out var readyAt) && nowMs < readyAt) continue;
                double maxRange = Math.Clamp(sk.Range > 0 ? sk.Range : 170, 95, 320);
                if (dist <= maxRange + 28)
                {
                    match.NextSkillCursor = (idx + 1) % n;
                    return sk;
                }
            }
            return null;
        }

        private static void ReleaseMatchLocks(MatchSession match)
        {
            _matchesByChallenger.TryRemove(match.ChallengerUid, out _);
            if (!string.IsNullOrEmpty(match.SlotLockKey) &&
                _lockedSlots.TryGetValue(match.SlotLockKey, out var owner) &&
                owner == match.ChallengerUid)
            {
                _lockedSlots.TryRemove(match.SlotLockKey, out _);
            }
            if (match.DefenderUserId > 0 &&
                _lockedDefenderUsers.TryGetValue(match.DefenderUserId, out var defOwner) &&
                defOwner == match.ChallengerUid)
            {
                _lockedDefenderUsers.TryRemove(match.DefenderUserId, out _);
            }
            _postMatchCooldownUntilMs[match.ChallengerUid] = ServerUtils.CurrentTimeMillis() + POST_MATCH_CD_MS;
        }

        private static void ResolveMatch(CharModel ch, MatchSession match, bool win, long nowMs, string why, bool skipTeleport = false)
        {
            if (Interlocked.Exchange(ref match.ResolvedFlag, 1) != 0) return;

            int newRank = match.ChallengerOldRank;
            int winStones = 0;

            try
            {
                if (win && ch != null)
                {
                    lock (_boardLock)
                    {
                        var list = _boards[match.Nhanh];
                        int curMyIdx = list.FindIndex(s => s.UserId == match.ChallengerUserId);
                        int targetIdx = match.TargetRank - 1;
                        if (targetIdx >= 0 && targetIdx < list.Count)
                        {
                            var defenderAtTarget = list[targetIdx];
                            if (curMyIdx >= 0)
                            {
                                if (targetIdx < curMyIdx)
                                {
                                    var meSlot = list[curMyIdx];
                                    meSlot.Name = ch.Name;
                                    meSlot.RealmId = ch.RealmId;
                                    list[targetIdx] = meSlot;
                                    list[curMyIdx] = defenderAtTarget;
                                    meSlot.Hang = targetIdx + 1;
                                    defenderAtTarget.Hang = curMyIdx + 1;
                                    newRank = meSlot.Hang;
                                }
                                else
                                {
                                    newRank = curMyIdx + 1;
                                }
                            }
                            else
                            {
                                var newSlot = new BoardSlot
                                {
                                    Nhanh = match.Nhanh,
                                    Hang = targetIdx + 1,
                                    UserId = ch.UserId,
                                    BotIndex = -1,
                                    Name = ch.Name,
                                    RealmId = ch.RealmId
                                };
                                list[targetIdx] = newSlot;
                                if (defenderAtTarget.IsRealPlayer && list.Count < MAX_BOARD_SLOTS)
                                {
                                    defenderAtTarget.Hang = list.Count + 1;
                                    list.Add(defenderAtTarget);
                                }
                                newRank = targetIdx + 1;
                            }

                            for (int i = 0; i < list.Count; i++) list[i].Hang = i + 1;
                            PersistBranchBoard(match.Nhanh, list);
                        }
                    }

                    if (match.TargetRank <= 20)
                        winStones = 50 * DatabaseManager.Manager.gI().StoneUp;
                }
            }
            finally
            {
                ReleaseMatchLocks(match);
            }

            if (ch == null) return;

            var h = ch.CharacterHandler;
            if (match.Clone != null)
            {
                h.SendMessage(Service.Leave(match.Clone.Uid));
                h.SendMessage(Service.Duel(new
                {
                    act = "end",
                    id = match.Clone.Uid,
                    name = match.Clone.Name,
                    win,
                    why
                }));
            }

            bool wasDowned = ch.Downed;
            ch.Downed = false;
            ch.DownedUntilMs = 0;
            ch.Hp = ch.HpMax;
            ch.Mp = ch.MpMax;
            ch.Bp = ch.BpMax;
            ch.Sp = ch.SpMax;

            lock (ch.InventoryLock)
            {
                var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                if ((ch.SaveData.Value<int?>("stage") ?? 0) == 19)
                    flags["tan_tu_chien_bang_xong"] = true;
                if (win)
                {
                    if (winStones > 0) ch.Stones += winStones;
                    QuestHandler.TryCompleteAutoSeedQuest(ch, "chien_bang");
                }
                QuestHandler.TryAutoAdvance(ch);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);

            if (!skipTeleport && IsChienBangMap(ch.MapId))
            {
                MapManager.Gi().JoinMap(ch, match.ReturnMap, 1, match.ReturnX, match.ReturnY, 0);
            }
            if (wasDowned)
            {
                h.SendMessage(Service.Revived(ch.X, ch.Y, ch.Hp, ch.Mp, ch.Bp, ch.MapEpoch));
            }

            h.PushState(win ? "chienbang_win" : "chienbang_lose");

            if (win)
            {
                string stoneMsg = winStones > 0 ? $" (+{winStones} Linh Thạch)" : "";
                h.SendMessage(Service.Toast($"Chiến thắng nhân bản [{match.DefenderName}]! Lên Hạng #{newRank} nhánh {BranchNames[match.Nhanh]}{stoneMsg}!"));
                if (newRank == 1)
                {
                    ClientManager.Gi().SendMessageCharacter(Service.WorldChat("0", "[CHIẾN BẢNG]",
                        $"Đạo hữu {ch.Name} đã đánh bại nhân bản {match.DefenderName}, chiếm ngôi Hạng 1 nhánh {BranchNames[match.Nhanh]}!"));
                }
            }
            else
            {
                string reasonTxt = why == "left" ? "Rời đài trước khi kết thúc trận đấu." :
                                   why == "timeout" ? "Hết 90 giây, tỷ lệ Khí Huyết thấp hơn đối thủ." :
                                   $"Thất bại trước nhân bản [{match.DefenderName}].";
                h.SendMessage(Service.Toast($"Tán Tu Chiến Bảng: {reasonTxt}"));
            }
        }

        // ==================== CHỐT BẢNG & PHÁT THƯỞNG 22:00 HÀNG NGÀY ====================
        private static (int stones, List<RewardItemSpec> items) GetDailyRewardForRank(int rank)
        {
            var manh = new RewardItemSpec { Id = "manh_yeu_dan_cap_4", Qty = 1, Khoa = true };
            return rank switch
            {
                1 => (250, new List<RewardItemSpec> { new() { Id = "yeu_dan_cap_1", Qty = 1 }, manh }),
                2 => (150, new List<RewardItemSpec> { new() { Id = "phu_loi_dong", Qty = 1 }, manh }),
                3 => (100, new List<RewardItemSpec> { new() { Id = "phu_hoa", Qty = 1 }, manh }),
                4 => (75,  new List<RewardItemSpec> { new() { Id = "phu_kim_giap", Qty = 1 }, manh }),
                5 => (50,  new List<RewardItemSpec> { new() { Id = "phu_han_bang", Qty = 1 }, manh }),
                >= 6 and <= 10 => (30, new List<RewardItemSpec> { new() { Id = "phu_hoa", Qty = 1 } }),
                _ => (0, new List<RewardItemSpec>())
            };
        }

        public static void TickSettlement()
        {
            if (!_initialized) return;
            long nowMs = ServerUtils.CurrentTimeMillis();
            int curDay = GetChienBangDay(nowMs);
            int settleDay = curDay - 1;
            if (settleDay < 0) return;

            lock (_boardLock)
            {
                if (_settledDays.Contains(settleDay)) return;
            }

            try
            {
                using (var conn = DbContext.gI().OpenData())
                using (var chk = conn.CreateCommand())
                {
                    chk.CommandText = "SELECT COUNT(*) FROM `chienbang_history` WHERE `ngay`=@d;";
                    chk.Parameters.AddWithValue("@d", settleDay);
                    if (Convert.ToInt32(chk.ExecuteScalar()) >= Branches.Length)
                    {
                        lock (_boardLock) _settledDays.Add(settleDay);
                        return;
                    }
                }

                long titleUntilMs = GetNextResetMs(nowMs);
                var onlineRecipients = new List<int>();
                int totalWinners = 0;

                foreach (var br in Branches)
                {
                    List<BoardSlot> top10;
                    lock (_boardLock)
                    {
                        top10 = _boards[br].Take(10).Select(s => new BoardSlot
                        {
                            Nhanh = s.Nhanh,
                            Hang = s.Hang,
                            UserId = s.UserId,
                            BotIndex = s.BotIndex,
                            Name = s.Name,
                            RealmId = s.RealmId
                        }).ToList();
                    }

                    var top1 = top10.FirstOrDefault();
                    string top1Name = top1?.Name ?? "Chưa có ai";
                    bool top1Real = top1?.IsRealPlayer == true;

                    using var conn = DbContext.gI().OpenData();
                    using (var insH = conn.CreateCommand())
                    {
                        insH.CommandText = @"
                            INSERT IGNORE INTO `chienbang_history` (`nhanh`, `ngay`, `user_id`, `name`, `la_nguoi`)
                            VALUES (@nh, @ng, @uid, @name, @real);";
                        insH.Parameters.AddWithValue("@nh", br);
                        insH.Parameters.AddWithValue("@ng", settleDay);
                        insH.Parameters.AddWithValue("@uid", (top1?.UserId ?? 0) > 0 ? (object)top1.UserId : DBNull.Value);
                        insH.Parameters.AddWithValue("@name", top1Name);
                        insH.Parameters.AddWithValue("@real", top1Real ? 1 : 0);
                        insH.ExecuteNonQuery();
                    }

                    lock (_boardLock)
                    {
                        var hl = _history[br];
                        if (!hl.Any(x => x.Ngay == settleDay))
                        {
                            hl.Insert(0, new HistoryEntry { Ngay = settleDay, Name = top1Name, LaNguoi = top1Real });
                            if (hl.Count > 14) hl.RemoveAt(hl.Count - 1);
                        }
                    }

                    foreach (var s in top10)
                    {
                        if (!s.IsRealPlayer) continue;
                        var (stones, items) = GetDailyRewardForRank(s.Hang);
                        if (stones <= 0 && items.Count == 0) continue;
                        string titleId = s.Hang == 1 ? BranchTitles[br] : "";

                        using var insR = conn.CreateCommand();
                        insR.CommandText = @"
                            INSERT IGNORE INTO `chienbang_rewards`
                            (`user_id`, `ngay`, `nhanh`, `hang`, `stones`, `items_json`, `title_id`, `title_until_ms`, `claimed`)
                            VALUES (@uid, @ng, @nh, @h, @st, @ij, @tid, @tuntil, 0);";
                        insR.Parameters.AddWithValue("@uid", s.UserId);
                        insR.Parameters.AddWithValue("@ng", settleDay);
                        insR.Parameters.AddWithValue("@nh", br);
                        insR.Parameters.AddWithValue("@h", s.Hang);
                        insR.Parameters.AddWithValue("@st", stones);
                        insR.Parameters.AddWithValue("@ij", JsonConvert.SerializeObject(items));
                        insR.Parameters.AddWithValue("@tid", string.IsNullOrEmpty(titleId) ? (object)DBNull.Value : titleId);
                        insR.Parameters.AddWithValue("@tuntil", s.Hang == 1 ? titleUntilMs : 0);
                        if (insR.ExecuteNonQuery() > 0)
                        {
                            totalWinners++;
                            onlineRecipients.Add(s.UserId);
                        }
                    }
                }

                lock (_boardLock) _settledDays.Add(settleDay);

                foreach (int uid in onlineRecipients)
                {
                    var onlineCh = ClientManager.Gi().GetCharacter(uid.ToString());
                    if (onlineCh != null) DeliverPendingRewards(onlineCh);
                }

                if (totalWinners > 0)
                {
                    ClientManager.Gi().SendMessageCharacter(Service.WorldChat("0", "[CHIẾN BẢNG 22:00]",
                        $"Tán Tu Chiến Bảng đã chốt hạng 22:00! Đã phát thưởng Top 1–10 & danh hiệu Đệ Nhất cho {totalWinners} tu sĩ."));
                }
                Server.Gi().Logger.Print($"[ChienBang] Chốt hạng kỳ ngày #{settleDay} (22:00 VN) hoàn tất ({totalWinners} phần thưởng đã tạo).");
            }
            catch (Exception ex)
            {
                Server.Gi().Logger.Error("[ChienBang] TickSettlement error", ex);
            }
        }

        public static void DeliverPendingRewards(CharModel ch)
        {
            if (ch == null || ch.UserId <= 0) return;
            EnsureInitialized();
            try
            {
                var pending = new List<(int id, string nhanh, int hang, int stones, string itemsJson, string titleId, long titleUntil)>();
                using (var conn = DbContext.gI().OpenData())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        SELECT `id`, `nhanh`, `hang`, `stones`, `items_json`, `title_id`, `title_until_ms`
                        FROM `chienbang_rewards`
                        WHERE `user_id`=@uid AND `claimed`=0
                        ORDER BY `ngay` ASC;";
                    cmd.Parameters.AddWithValue("@uid", ch.UserId);
                    using var r = cmd.ExecuteReader();
                    while (r.Read())
                    {
                        pending.Add((
                            r.GetInt32(0),
                            r.GetString(1),
                            r.GetInt32(2),
                            r.GetInt32(3),
                            r.IsDBNull(4) ? "[]" : r.GetString(4),
                            r.IsDBNull(5) ? "" : r.GetString(5),
                            r.GetInt64(6)
                        ));
                    }
                }

                if (pending.Count == 0) return;

                long nowMs = ServerUtils.CurrentTimeMillis();
                foreach (var rw in pending)
                {
                    int affected;
                    using (var conn = DbContext.gI().OpenData())
                    using (var upd = conn.CreateCommand())
                    {
                        upd.CommandText = "UPDATE `chienbang_rewards` SET `claimed`=1 WHERE `id`=@id AND `claimed`=0;";
                        upd.Parameters.AddWithValue("@id", rw.id);
                        affected = upd.ExecuteNonQuery();
                    }
                    if (affected <= 0) continue;

                    lock (ch.InventoryLock)
                    {
                        if (rw.stones > 0) ch.Stones += rw.stones;
                        var items = JsonConvert.DeserializeObject<List<RewardItemSpec>>(rw.itemsJson) ?? new();
                        foreach (var it in items)
                        {
                            if (!string.IsNullOrEmpty(it.Id) && it.Qty > 0)
                                ItemHandler.AddBagItem(ch, it.Id, it.Qty, isBound: it.Khoa);
                        }
                        if (!string.IsNullOrEmpty(rw.titleId) && rw.titleUntil > nowMs)
                        {
                            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                            var dhHan = ItemHandler.EnsureObj(flags, "danh_hieu_han");
                            dhHan[rw.titleId] = rw.titleUntil;
                            ch.SaveData["danhHieu"] = rw.titleId;
                        }
                        ch.Dirty = true;
                    }

                    string brName = BranchNames.TryGetValue(rw.nhanh, out var bn) ? bn : rw.nhanh;
                    string titleSuffix = !string.IsNullOrEmpty(rw.titleId) ? $" + Danh hiệu Đệ Nhất {brName}" : "";
                    ch.Player?.Session?.SendMessage(Service.Toast(
                        $"[Chiến Bảng 22:00] Quà Hạng #{rw.hang} ({brName}): +{rw.stones} Linh Thạch & vật phẩm{titleSuffix}!"));
                }

                CharacterDB.Update(ch);
                ch.CharacterHandler?.PushState("chienbang_reward");
            }
            catch (Exception ex)
            {
                Server.Gi().Logger.Error($"[ChienBang] DeliverPendingRewards(uid={ch.UserId}) error", ex);
            }
        }
    }
}
