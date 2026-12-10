using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Model.Data;
using TuTien2D_Server.Model.Map;
using TuTien2D_Server.Model.Monster;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Phó bản tổ đội Yên Lãng Sơn (`yen_lang_son`, đăng ký tại Nữ Tu Trông Miếu ở Miếu Hoang).
    /// Khớp 100% giao thức & cơ chế với `YenLang`, `YenLangUI`, `MapData.YEN_LANG_SON` phía client:
    /// - 24 quái đúng từng khu: Sơn Đạo (8 Tộc Binh + 2 Nhím Tộc Tuần Vệ + Tĩnh Sơn Hổ),
    ///   Vọng Nguyệt Đài (6 Tộc Binh + Hạc Tiên + 3 Trấn Sơn Bia), Tế Đàn (Tộc Trưởng + 2 Hộ Vệ).
    /// - Hạ 2 Tuần Vệ mở phong ấn 3 bụi Linh Thảo (`yl_thao_1..3`).
    /// - Phá 3 Trấn Sơn Bia đánh thức Tộc Trưởng (và phá hộ thể).
    /// - Cơ chế Lệnh Chuông (`yl_lenh`: Tĩnh = đứng yên + buff Âm Phá; Động = chạy; phạm lệnh -> Thạch Hóa `yl_hoa`).
    /// - Hạ Tộc Trưởng: hoàn thành GĐ 30 (`ha_toc_truong`), mở Rương Tế Đàn (`yl_ruong`), đếm ngược 60s sụp núi.
    /// </summary>
    public static class YenLangHandler
    {
        public const string MapId = "yen_lang_son";
        private const int Tile = 32;
        private const long TapHopMs = 5_000L;
        private const long TocTruongMuonMs = 390_000L; // 6m30s tự thức nếu chưa phá đủ 3 bia
        private const long TongMs = 720_000L;          // 12 phút tổng
        private const long SupMs = 60_000L;            // 60s nhặt rương trước khi núi sụp
        private const long LenhBaoMs = 2_000L;
        private const long LenhMoMs = 2_500L;
        private const long AmPhaMs = 3_000L;
        private const double LenhMoveThresholdPx = 24.0;

        private sealed class BiaInfo
        {
            public string Id;
            public bool Vo;
        }

        private sealed class LenhState
        {
            public string Kieu; // "tinh" hoặc "dao"
            public string Loai; // "bia" hoặc "toc_truong"
            public string Nid;
            public int X;
            public int Y;
            public string Gd;   // "bao", "mo", "xong"
            public long MoLuc;
            public long DongLuc;
            public long AmPhaDen;
            public readonly Dictionary<string, (int X, int Y)> AnchorPos = new(StringComparer.OrdinalIgnoreCase);
            public readonly HashSet<string> Moved = new(StringComparer.OrdinalIgnoreCase);
            public readonly HashSet<string> Punished = new(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class PendingBossSkill
        {
            public string Key;
            public long HitAtMs;
            public int Radius;
            public int Damage;
            public List<(int X, int Y)> Points;
        }

        private sealed class YenLangRun
        {
            public string Id;
            public int ZoneId;
            public string PartyId;
            public string Gd = "tap_hop"; // tap_hop, chay, toc_truong, xong
            public string KetQua = "";    // "", "thang", "thua"
            public long TaoLuc;
            public long HetLuc;
            public long SupLuc;
            public long TocTruongLuc;
            public bool TocTruongHien;
            public bool LinhThaoMo;
            public int TuanVeAlive = 2;
            public bool Finished;
            public long LastStatePushMs;
            public long NextLenhAtMs;
            public long NextBossSkillAtMs;
            public int LenhSeq;
            public LenhState ActiveLenh;
            public readonly List<PendingBossSkill> PendingSkills = new();
            public readonly List<BiaInfo> Bias = new()
            {
                new BiaInfo { Id = "yl_bia_1" },
                new BiaInfo { Id = "yl_bia_2" },
                new BiaInfo { Id = "yl_bia_3" }
            };
            public readonly HashSet<string> MemberUids = new(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, HashSet<string>> HarvestedByUid = new(StringComparer.OrdinalIgnoreCase);
            public readonly object Sync = new();
        }

        private static readonly ConcurrentDictionary<int, YenLangRun> _runsByZone = new();
        private static readonly ConcurrentDictionary<string, YenLangRun> _runsByUid = new(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, YenLangRun> _runsByParty = new(StringComparer.OrdinalIgnoreCase);

        private static readonly (string Id, string Type, int Tx, int Ty)[] DungeonSpawns =
        {
            // Sơn Đạo (8 Tộc Binh + 2 Nhím Tộc Tuần Vệ)
            ("yl_ty_1",  "yl_xa_no",       15, 39),
            ("yl_ty_2",  "yl_hau_con",     18, 40),
            ("yl_ty_3",  "yl_nhim_thuong", 14, 42),
            ("yl_ty_4",  "yl_xa_cham",     19, 44),
            ("yl_ty_5",  "yl_hau_kiem",    21, 50),
            ("yl_ty_6",  "yl_nhim_dao",    27, 51),
            ("yl_ty_7",  "yl_xa_no",       23, 53),
            ("yl_ty_8",  "yl_hau_con",     24, 54),
            ("yl_tv_1",  "yl_tuan_ve",     16, 42),
            ("yl_tv_2",  "yl_tuan_ve",     25, 52),
            // Quái hiếm Sơn Đạo
            ("yl_son_ho_1", "yl_tinh_son_ho", 13, 53),
            // Vọng Nguyệt Đài (6 Tộc Binh + Hạc Tiên + 3 Trấn Sơn Bia)
            ("yl_ty_9",  "yl_xa_no",       11, 23),
            ("yl_ty_10", "yl_hau_con",     29, 23),
            ("yl_ty_11", "yl_nhim_thuong", 14, 28),
            ("yl_ty_12", "yl_xa_cham",     26, 28),
            ("yl_ty_13", "yl_hau_kiem",    17, 32),
            ("yl_ty_14", "yl_nhim_dao",    23, 32),
            ("yl_hac_tien_1", "yl_hac_tien", 20, 26),
            ("yl_bia_1", "yl_tran_son_bia", 8, 24),
            ("yl_bia_2", "yl_tran_son_bia", 32, 24),
            ("yl_bia_3", "yl_tran_son_bia", 20, 29),
            // Tế Đàn (Tộc Trưởng + 2 Xà Tộc Hộ Vệ)
            ("yl_boss",  "yl_toc_truong",  20, 10),
            ("yl_hv_1",  "yl_ho_ve",       16, 11),
            ("yl_hv_2",  "yl_ho_ve",       24, 11)
        };

        private static readonly string[] HerbIds = { "yl_thao_1", "yl_thao_2", "yl_thao_3" };
        private static readonly string[] HerbDrops = { "bich_van_diep", "long_huyet_thao", "linh_thuy" };

        private static readonly (string Key, string Name, int Radius, int DelayMs, double Mult)[] BossMaSkills =
        {
            ("ma_bao_an",      "Ma Bạo Ấn",      74, 1600, 1.35),
            ("tram_ma",        "Trầm Ma",        86, 1500, 1.40),
            ("nguyet_quang",   "Nguyệt Quang",   56, 1300, 1.25),
            ("cuu_u_ma_trao",  "Cửu U Ma Trảo",  52, 1900, 1.45),
            ("huyet_liem_tram","Huyết Liêm Trảm",56, 1500, 1.35),
        };

        private static readonly string[] RuongRarePool =
        {
            "pha_canh_dan", "giay_lang_phong", "giay_tat_phong", "nhan_lang_tam",
            "lang_hon_duong_than_boi", "tran_ban_tu_linh", "tran_ban_liet_hoa",
            "bi_tich_huyet_buc_chuong", "xich_viem_song_kich", "toc_truong_y",
            "phu_kim_o", "phu_kim_long", "phu_loi_dong", "tui_can_khon"
        };

        private static readonly string[] RuongCommonPool =
        {
            "bich_van_diep", "long_huyet_thao", "linh_thuy", "vc_moi_van_khau",
            "phu_thanh_tam", "phu_toc_hanh", "phu_tho_don", "phu_kim_giap", "phu_han_bang", "phu_hoa"
        };

        private static readonly HashSet<string> SpecialMapsBlocked = new(StringComparer.OrdinalIgnoreCase)
        {
            "rung_mang_xa", "mach_dat_dong", "dam_lay_boss", "yen_lang_son",
            "dai_hoi_dau", "chien_bang_dai", "san_dau_vip", "tam_canh",
            "chien_truong", "tam_lo", "lam_lang", "tam_ma",
            "hu_thien_1", "hu_thien_2", "hu_thien_3", "hu_thien_4",
            "hac_sat_giao", "hac_sat_giao_ngoai", "hac_sat_giao_lao", "hac_sat_giao_dia", "hac_sat_giao_tran"
        };

        private static string TodayVn() => DateTime.UtcNow.AddHours(7).ToString("yyyy-MM-dd");

        public static int GetDailyLimit(string realmId)
        {
            return !string.IsNullOrEmpty(realmId) && realmId.StartsWith("truc_co", StringComparison.OrdinalIgnoreCase) ? 2 : 3;
        }

        public static int GetUsedToday(CharModel ch)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            if (!string.Equals(flags.Value<string>("yenLangDay"), TodayVn(), StringComparison.Ordinal))
                return 0;
            return Math.Max(0, flags.Value<int?>("yenLangCount") ?? 0);
        }

        private static void IncrementUsedToday(CharModel ch)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            string today = TodayVn();
            int used = GetUsedToday(ch);
            flags["yenLangDay"] = today;
            flags["yenLangCount"] = used + 1;
            ch.Dirty = true;
        }

        public static string GetActiveRunIdForParty(string partyId, string uid = null)
        {
            long now = ServerUtils.CurrentTimeMillis();
            if (!string.IsNullOrEmpty(partyId) && _runsByParty.TryGetValue(partyId, out var pr) && !pr.Finished && pr.HetLuc > now)
                return pr.Id;
            if (!string.IsNullOrEmpty(uid) && _runsByUid.TryGetValue(uid, out var ur) && !ur.Finished && ur.HetLuc > now)
                return ur.Id;
            return null;
        }

        public static bool IsYenLangMap(string mapId) =>
            string.Equals(mapId, MapId, StringComparison.OrdinalIgnoreCase);

        public static void HandleEnter(CharModel ch, PartyGroup party)
        {
            var session = ch?.Player?.Session;
            if (session == null) return;

            bool isAdmin = ch.Player?.IsAdmin == true;
            if (!isAdmin && !Cache.Gi().MeetsRealmRequirement(ch.RealmId, "luyen_khi_7"))
            {
                session.SendMessage(Service.Party(new { act = "deny", why = "Cần đạt Luyện Khí Tầng 7 trở lên để vào Yên Lãng Sơn." }));
                return;
            }
            if (!isAdmin && !string.Equals(ch.MapId, "mieu_hoang", StringComparison.OrdinalIgnoreCase))
            {
                session.SendMessage(Service.Party(new { act = "deny", why = "Hãy đứng cạnh Nữ Tu Trông Miếu ở Miếu Hoang để mở Yên Lãng Sơn." }));
                return;
            }

            long now = ServerUtils.CurrentTimeMillis();

            // 1. Nếu đội hoặc bản thân đang có lượt Yên Lãng Sơn chưa kết thúc -> cho vào lại không tốn lượt
            YenLangRun existingRun = null;
            if (party != null && _runsByParty.TryGetValue(party.Id, out var pr) && !pr.Finished && pr.HetLuc > now)
                existingRun = pr;
            else if (_runsByUid.TryGetValue(ch.Uid, out var ur) && !ur.Finished && ur.HetLuc > now)
                existingRun = ur;

            if (existingRun != null)
            {
                lock (existingRun.Sync) existingRun.MemberUids.Add(ch.Uid);
                _runsByUid[ch.Uid] = existingRun;
                JoinYenLangSpawn(ch, existingRun.ZoneId, 0);
                SendStateToMember(ch, existingRun, now);
                session.SendMessage(Service.Toast("Đã trở lại Yên Lãng Sơn (không tốn thêm lượt)!"));
                return;
            }

            // 2. Gom danh sách thành viên vào phó bản (hỗ trợ cả tổ đội 2-6 người lẫn đi 1 mình)
            var entrants = new List<CharModel> { ch };
            if (party != null)
            {
                if (!string.Equals(party.LeaderUid, ch.Uid, StringComparison.Ordinal))
                {
                    session.SendMessage(Service.Party(new { act = "deny", why = "Chỉ đội trưởng mới có thể đăng ký Yên Lãng Sơn cho tổ đội." }));
                    return;
                }
                string[] memberUids;
                lock (party.MemberUids) memberUids = party.MemberUids.ToArray();
                foreach (var uid in memberUids)
                {
                    if (uid == ch.Uid) continue;
                    var member = ClientManager.Gi().GetCharacter(uid);
                    if (member == null || member.Downed) continue;
                    if (SpecialMapsBlocked.Contains(member.MapId ?? "")) continue;
                    bool mAdmin = member.Player?.IsAdmin == true;
                    if (!mAdmin && !Cache.Gi().MeetsRealmRequirement(member.RealmId, "luyen_khi_7")) continue;
                    if (!mAdmin && GetUsedToday(member) >= GetDailyLimit(member.RealmId)) continue;
                    entrants.Add(member);
                }
            }

            if (!isAdmin && GetUsedToday(ch) >= GetDailyLimit(ch.RealmId))
            {
                session.SendMessage(Service.Party(new { act = "deny", why = $"Hôm nay đạo hữu đã dùng đủ {GetDailyLimit(ch.RealmId)}/{GetDailyLimit(ch.RealmId)} lượt Yên Lãng Sơn." }));
                return;
            }

            // 3. Chọn zone trống (hoặc tạo run mới trên zone ít người nhất của map yen_lang_son)
            var ylsMap = MapManager.Gi().GetMap(MapId);
            if (ylsMap == null)
            {
                session.SendMessage(Service.Party(new { act = "deny", why = "Không tìm thấy bản đồ Yên Lãng Sơn trên máy chủ." }));
                return;
            }

            Zone chosenZone = null;
            foreach (var z in ylsMap.Zones)
            {
                if (!_runsByZone.TryGetValue(z.Id, out var zRun) || zRun.Finished || zRun.HetLuc <= now || z.Characters.IsEmpty)
                {
                    chosenZone = z;
                    break;
                }
            }
            if (chosenZone == null)
            {
                chosenZone = ylsMap.GetBestZone();
            }
            if (chosenZone == null)
            {
                session.SendMessage(Service.Party(new { act = "deny", why = "Không thể khởi tạo khu Yên Lãng Sơn." }));
                return;
            }

            // 4. Tạo lượt Yên Lãng Sơn mới & spawn đầy đủ 24 quái chuẩn Yên Lãng Sơn
            var run = new YenLangRun
            {
                Id = "yl-" + Guid.NewGuid().ToString("N").Substring(0, 8),
                ZoneId = chosenZone.Id,
                PartyId = party?.Id,
                Gd = "tap_hop",
                TaoLuc = now,
                HetLuc = now + TongMs,
                TocTruongLuc = now + TocTruongMuonMs,
                NextLenhAtMs = now + 22_000L,
                NextBossSkillAtMs = now + 15_000L
            };

            SpawnDungeonMonsters(chosenZone, entrants.Count);
            _runsByZone[chosenZone.Id] = run;
            if (!string.IsNullOrEmpty(run.PartyId)) _runsByParty[run.PartyId] = run;

            for (int idx = 0; idx < entrants.Count; idx++)
            {
                var m = entrants[idx];
                IncrementUsedToday(m);
                lock (run.Sync) run.MemberUids.Add(m.Uid);
                _runsByUid[m.Uid] = run;
                CharacterDB.Update(m);
                JoinYenLangSpawn(m, chosenZone.Id, idx);
                m.CharacterHandler?.PushState("yen_lang_enter");
                SendStateToMember(m, run, now);
                m.Player?.Session?.SendMessage(Service.Party(new
                {
                    act = "yl_notice",
                    banner = true,
                    text = "YÊN LÃNG SƠN",
                    phu = "Hạ 2 Tuần Vệ mở Linh Thảo · Phá 3 Trấn Sơn Bia gọi Tộc Trưởng · Chuông ngân đứng yên, núi gào chạy!"
                }));
            }
        }

        private static void JoinYenLangSpawn(CharModel ch, int zoneId, int slotIdx)
        {
            int[,] spawns = { { 20, 61 }, { 22, 61 }, { 18, 61 }, { 21, 62 }, { 19, 62 }, { 23, 62 } };
            int s = Math.Clamp(slotIdx % 6, 0, 5);
            int px = spawns[s, 0] * Tile + Tile / 2;
            int py = spawns[s, 1] * Tile + Tile - 4;
            MapManager.Gi().JoinMap(ch, MapId, zoneId, px, py, 3);
        }

        private static void SpawnDungeonMonsters(Zone zone, int playerCount)
        {
            double hpScale = 1.0 + Math.Max(0, playerCount - 2) * 0.25;
            long now = ServerUtils.CurrentTimeMillis();
            lock (zone.Monsters)
            {
                zone.Monsters.Clear();
                zone.Loots.Clear();

                foreach (var (id, type, tx, ty) in DungeonSpawns)
                {
                    if (!Cache.Gi().Enemies.TryGetValue(type, out var tpl)) continue;
                    // Tạo bản sao template để đảm bảo RespawnSec = 0 (không tự hồi sinh trong phó bản) và Trấn Sơn Bia đứng yên
                    var runTpl = new EnemyTemplate
                    {
                        Id = tpl.Id,
                        Name = tpl.Name,
                        Level = tpl.Level,
                        Hp = Math.Max(50, (int)Math.Round(tpl.Hp * hpScale)),
                        Exp = tpl.Exp,
                        Speed = type == "yl_tran_son_bia" ? 0 : tpl.Speed,
                        Aggro = type == "yl_tran_son_bia" ? 0 : Math.Max(140, tpl.Aggro),
                        ContactDmg = type == "yl_tran_son_bia" ? 0 : Math.Max(10, tpl.ContactDmg),
                        WanderRadius = type == "yl_tran_son_bia" ? 0 : Math.Min(48, Math.Max(20, tpl.WanderRadius)),
                        RespawnSec = 0,
                        IsBoss = tpl.IsBoss
                    };

                    double hx = tx * Tile + Tile / 2.0;
                    double hy = ty * Tile + Tile / 2.0;
                    zone.Monsters.Add(new MonsterMap
                    {
                        Id = id,
                        Type = type,
                        Template = runTpl,
                        HomeX = hx,
                        HomeY = hy,
                        X = hx,
                        Y = hy,
                        TargetX = hx,
                        TargetY = hy,
                        Dir = 1,
                        State = "idle",
                        Hp = runTpl.Hp,
                        HpMax = runTpl.Hp,
                        Dead = false,
                        NextMoveAtMs = now + ServerUtils.RandomNumber(600, 1800)
                    });
                }
            }
        }

        public static bool IsMonsterLocked(Zone zone, MonsterMap mob)
        {
            if (zone == null || mob == null || !IsYenLangMap(zone.Map?.Id)) return false;
            if (!_runsByZone.TryGetValue(zone.Id, out var run)) return false;
            if (mob.Id == "yl_boss" || mob.Id == "yl_hv_1" || mob.Id == "yl_hv_2")
                return !run.TocTruongHien;
            return false;
        }

        public static int ModifyDamage(Zone zone, CharModel attacker, MonsterMap mob, int dmg)
        {
            if (zone == null || mob == null || !IsYenLangMap(zone.Map?.Id)) return dmg;
            if (!_runsByZone.TryGetValue(zone.Id, out var run)) return dmg;

            long now = ServerUtils.CurrentTimeMillis();
            lock (run.Sync)
            {
                // Tộc Trưởng được hộ thể nếu còn bất kỳ Trấn Sơn Bia nào chưa đổ (-70% sát thương)
                if (mob.Id == "yl_boss")
                {
                    int biaCon = run.Bias.Count(b => !b.Vo);
                    if (biaCon > 0)
                        dmg = Math.Max(1, (int)Math.Round(dmg * 0.30));
                }

                // Buff Âm Phá (+30% sát thương) sau khi tuân lệnh Tĩnh
                if (run.ActiveLenh != null && run.ActiveLenh.Gd == "xong" && now < run.ActiveLenh.AmPhaDen)
                {
                    if (attacker == null || !run.ActiveLenh.Punished.Contains(attacker.Uid))
                        dmg = Math.Max(1, (int)Math.Round(dmg * 1.30));
                }

                // Nếu đánh trong lúc lệnh Tĩnh đang mở -> đánh dấu phạm lệnh!
                if (attacker != null && run.ActiveLenh != null && run.ActiveLenh.Gd == "mo" && run.ActiveLenh.Kieu == "tinh")
                {
                    run.ActiveLenh.Moved.Add(attacker.Uid);
                }
            }
            return dmg;
        }

        public static void OnMonsterKilled(Zone zone, CharModel killer, MonsterMap mob)
        {
            if (zone == null || mob == null || !IsYenLangMap(zone.Map?.Id)) return;
            if (!_runsByZone.TryGetValue(zone.Id, out var run) || run.Finished) return;

            long now = ServerUtils.CurrentTimeMillis();
            bool unlockHerbs = false;
            bool wakeBoss = false;
            bool bossKilled = false;

            lock (run.Sync)
            {
                if (mob.Type == "yl_tuan_ve")
                {
                    run.TuanVeAlive = Math.Max(0, run.TuanVeAlive - 1);
                    if (run.TuanVeAlive == 0 && !run.LinhThaoMo)
                    {
                        run.LinhThaoMo = true;
                        unlockHerbs = true;
                    }
                }
                else if (mob.Type == "yl_tran_son_bia")
                {
                    var bia = run.Bias.FirstOrDefault(b => string.Equals(b.Id, mob.Id, StringComparison.OrdinalIgnoreCase));
                    if (bia != null) bia.Vo = true;
                    int remain = run.Bias.Count(b => !b.Vo);
                    if (remain == 0 && !run.TocTruongHien)
                    {
                        run.TocTruongHien = true;
                        run.Gd = "toc_truong";
                        run.NextBossSkillAtMs = now + 7_000L;
                        wakeBoss = true;
                    }
                }
                else if (mob.Id == "yl_boss" || mob.Type == "yl_toc_truong")
                {
                    run.TocTruongHien = true;
                    run.Gd = "xong";
                    run.KetQua = "thang";
                    run.SupLuc = now + SupMs;
                    run.ActiveLenh = null;
                    run.PendingSkills.Clear();
                    bossKilled = true;
                }
            }

            // Rơi đồ đặc thù cho Hạc Tiên và Tĩnh Sơn Hổ
            if (killer != null && mob.Type == "yl_hac_tien")
            {
                if (ServerUtils.RandomNumber(0, 100) < 25)
                {
                    ItemHandler.AddBagItem(killer, "hac_tien", 1);
                    killer.CharacterHandler?.SendMessage(Service.Toast("Hạc Tiên rơi tọa kỵ hiếm: Hạc Tiên!"));
                }
                else
                {
                    string[] phus = { "phu_kim_o", "phu_kim_long", "phu_loi_dong", "phu_hoa" };
                    string pId = phus[ServerUtils.RandomNumber(0, phus.Length)];
                    ItemHandler.AddBagItem(killer, pId, 1);
                }
                killer.CharacterHandler?.PushState("yl_drop");
            }
            else if (killer != null && mob.Type == "yl_tinh_son_ho")
            {
                ItemHandler.AddBagItem(killer, "nanh_ho", 1);
                killer.CharacterHandler?.SendMessage(Service.Toast("Hạ Tĩnh Sơn Hổ — nhận +1 Nanh Hổ!"));
                killer.CharacterHandler?.PushState("yl_drop");
            }

            if (unlockHerbs)
            {
                BroadcastParty(zone, new
                {
                    act = "yl_notice",
                    banner = true,
                    text = "Phong ấn Linh Thảo đã tan!",
                    phu = "Hai Nhím Tộc Tuần Vệ đã gục — có thể hái 3 bụi Linh Thảo dọc Sơn Đạo."
                });
            }

            if (wakeBoss)
            {
                BroadcastParty(zone, new
                {
                    act = "yl_notice",
                    banner = true,
                    text = "Tộc Trưởng đã tỉnh giấc!",
                    phu = "Ba Trấn Sơn Bia đã đổ — hộ thể tan vỡ, tiến lên Tế Đàn quyết chiến!"
                });
            }

            if (bossKilled)
            {
                HandleBossVictory(zone, run, now);
            }

            BroadcastState(zone, run, now);
        }

        private static void HandleBossVictory(Zone zone, YenLangRun run, long now)
        {
            BroadcastParty(zone, new
            {
                act = "yl_notice",
                banner = true,
                text = "Tộc Trưởng đã gục — núi sắp sụp!",
                phu = "Rương Tế Đàn đã mở — nhận bảo vật trước khi núi sụp sau 60 giây."
            });

            foreach (var ch in zone.Characters.Values)
            {
                if (ch == null) continue;
                var rewards = new List<object>();

                lock (ch.InventoryLock)
                {
                    // Ghi nhận hoàn thành nhiệm vụ GĐ 30 cho mọi thành viên có mặt
                    var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                    int stage = ch.SaveData.Value<int?>("stage") ?? 0;
                    if (stage == 30 && flags.Value<bool?>("ha_toc_truong") != true)
                        flags["ha_toc_truong"] = true;

                    // 1. Linh Thạch
                    int lt = ServerUtils.RandomNumber(180, 360) * DatabaseManager.Manager.gI().StoneUp;
                    ch.Stones += lt;
                    rewards.Add(new { id = "linh_thach", ten = "Linh Thạch", n = lt });

                    // 2. 2-3 món nguyên liệu / phù chú
                    int commonRolls = ServerUtils.RandomNumber(2, 4);
                    for (int i = 0; i < commonRolls; i++)
                    {
                        string itemId = RuongCommonPool[ServerUtils.RandomNumber(0, RuongCommonPool.Length)];
                        int qty = itemId is "bich_van_diep" or "long_huyet_thao" or "linh_thuy" ? ServerUtils.RandomNumber(1, 3) : 1;
                        if (ItemHandler.AddBagItem(ch, itemId, qty))
                        {
                            string itemName = Cache.Gi().Items.TryGetValue(itemId, out var it) ? it.Name : itemId;
                            rewards.Add(new { id = itemId, ten = itemName, n = qty });
                        }
                    }

                    // 3. 1 món hiếm Yên Lãng Sơn (55% tỉ lệ nhận trang bị / bí tịch / đan quý)
                    if (ServerUtils.RandomNumber(0, 100) < 55)
                    {
                        string rareId = RuongRarePool[ServerUtils.RandomNumber(0, RuongRarePool.Length)];
                        if (ItemHandler.AddBagItem(ch, rareId, 1))
                        {
                            string rareName = Cache.Gi().Items.TryGetValue(rareId, out var it) ? it.Name : rareId;
                            rewards.Add(new { id = rareId, ten = rareName, n = 1 });
                        }
                    }

                    QuestHandler.TryAutoAdvance(ch);
                    ch.Dirty = true;
                }

                CharacterDB.Update(ch);
                ch.CharacterHandler?.PushState("yl_ruong");
                ch.Player?.Session?.SendMessage(Service.Party(new
                {
                    act = "yl_ruong",
                    dat = false,
                    ds = rewards
                }));
            }
        }

        public static void HandleHarvest(CharModel ch, string propId)
        {
            var session = ch?.Player?.Session;
            if (session == null) return;
            if (!IsYenLangMap(ch.MapId) || ch.Zone == null)
            {
                session.SendMessage(Service.Party(new { act = "yl_notice", text = "Chỉ có thể hái Linh Thảo này trong Yên Lãng Sơn." }));
                return;
            }
            if (!_runsByZone.TryGetValue(ch.Zone.Id, out var run) || run.Finished) return;

            string pid = (propId ?? "").Trim();
            if (!HerbIds.Contains(pid, StringComparer.OrdinalIgnoreCase)) return;

            if (!run.LinhThaoMo)
            {
                session.SendMessage(Service.Party(new { act = "yl_notice", text = "Phong ấn còn đó — hạ hai Nhím Tộc Tuần Vệ trước." }));
                return;
            }

            lock (run.Sync)
            {
                if (!run.HarvestedByUid.TryGetValue(ch.Uid, out var set))
                {
                    set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    run.HarvestedByUid[ch.Uid] = set;
                }
                if (set.Contains(pid))
                {
                    session.SendMessage(Service.Party(new { act = "yl_notice", text = "Bụi Linh Thảo này ngươi đã hái rồi." }));
                    return;
                }
                set.Add(pid);
            }

            string dropId = HerbDrops[ServerUtils.RandomNumber(0, HerbDrops.Length)];
            int qty = ServerUtils.RandomNumber(1, 3);
            string dropName = Cache.Gi().Items.TryGetValue(dropId, out var it) ? it.Name : dropId;

            lock (ch.InventoryLock)
            {
                if (!ItemHandler.AddBagItem(ch, dropId, qty))
                {
                    session.SendMessage(Service.Party(new { act = "yl_notice", text = "Túi đồ đã đầy." }));
                    return;
                }
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler?.PushState("huyet_harvest", "huyet_harvest");
            session.SendMessage(Service.Toast($"Hái được {dropName} ×{qty}!"));
            SendStateToMember(ch, run, ServerUtils.CurrentTimeMillis());
        }

        public static void HandleLeave(CharModel ch)
        {
            if (ch == null) return;
            if (_runsByUid.TryGetValue(ch.Uid, out var run))
            {
                // Giữ lại run nếu còn thành viên khác hoặc chưa hết giờ (cho phép vào lại)
                if (run.Finished) _runsByUid.TryRemove(ch.Uid, out _);
            }
            ch.Player?.Session?.SendMessage(Service.Party(new { act = "yl_state", ra = true }));
            if (IsYenLangMap(ch.MapId))
                MapManager.Gi().JoinMap(ch, "mieu_hoang", 0);
        }

        public static void OnLeaveZone(CharModel ch, Zone zone)
        {
            if (ch == null || zone == null || !IsYenLangMap(zone.Map?.Id)) return;
            ch.Player?.Session?.SendMessage(Service.Party(new { act = "yl_state", ra = true }));
        }

        public static void TickZone(Zone zone, long nowMs)
        {
            if (zone == null || !IsYenLangMap(zone.Map?.Id)) return;
            if (!_runsByZone.TryGetValue(zone.Id, out var run) || run.Finished) return;

            var players = zone.Characters.Values.ToArray();

            // 1. Hết giờ sụp núi sau thắng hoặc hết giờ 12 phút -> đóng phó bản
            if (run.KetQua == "thang" && run.SupLuc > 0 && nowMs >= run.SupLuc)
            {
                CloseRun(zone, run, "yl_sup");
                return;
            }
            if (string.IsNullOrEmpty(run.KetQua) && nowMs >= run.HetLuc)
            {
                run.KetQua = "thua";
                run.Gd = "xong";
                CloseRun(zone, run, "yl_thua");
                return;
            }

            // 2. Chuyển giai đoạn tap_hop -> chay sau 5s
            if (run.Gd == "tap_hop" && nowMs >= run.TaoLuc + TapHopMs)
            {
                run.Gd = "chay";
                BroadcastState(zone, run, nowMs);
            }

            // 3. Tự thức giấc Tộc Trưởng nếu quá TOC_TRUONG_MUON_MS mà chưa phá hết 3 bia
            if (!run.TocTruongHien && string.IsNullOrEmpty(run.KetQua) && nowMs >= run.TocTruongLuc)
            {
                lock (run.Sync)
                {
                    if (!run.TocTruongHien)
                    {
                        run.TocTruongHien = true;
                        run.Gd = "toc_truong";
                        run.NextBossSkillAtMs = nowMs + 7_000L;
                    }
                }
                BroadcastParty(zone, new
                {
                    act = "yl_notice",
                    banner = true,
                    text = "Tộc Trưởng đã tỉnh giấc!",
                    phu = "Trấn Sơn Bia vẫn còn đứng — Tộc Trưởng được hộ thể, hãy phá bia trước!"
                });
                BroadcastState(zone, run, nowMs);
            }

            // 4. Cơ chế Lệnh Chuông (yl_lenh: Tĩnh / Động) khi người chơi lên Vọng Nguyệt Đài hoặc Tế Đàn (y <= 35*32)
            if (string.IsNullOrEmpty(run.KetQua) && players.Length > 0)
            {
                TickLenhChuong(zone, run, players, nowMs);
                if (run.TocTruongHien)
                    TickBossMaSkills(zone, run, players, nowMs);
            }

            // 5. Đồng bộ HUD Yên Lãng Sơn định kỳ mỗi 1.5s
            if (nowMs - run.LastStatePushMs >= 1500)
            {
                run.LastStatePushMs = nowMs;
                BroadcastState(zone, run, nowMs);
            }
        }

        private static void TickLenhChuong(Zone zone, YenLangRun run, CharModel[] players, long nowMs)
        {
            var aliveHigh = players.Where(p => !p.Downed && p.Y <= 36 * Tile).ToArray();
            LenhState cur;
            lock (run.Sync) cur = run.ActiveLenh;

            if (cur == null)
            {
                if (aliveHigh.Length == 0 || nowMs < run.NextLenhAtMs) return;

                // Chọn nguồn phát lệnh (Tộc Trưởng nếu đã tỉnh, ngược lại là 1 Trấn Sơn Bia còn sống)
                MonsterMap source = null;
                lock (zone.Monsters)
                {
                    if (run.TocTruongHien)
                        source = zone.Monsters.FirstOrDefault(m => m.Id == "yl_boss" && !m.Dead);
                    source ??= zone.Monsters.FirstOrDefault(m => m.Type == "yl_tran_son_bia" && !m.Dead);
                }
                if (source == null) return;

                run.LenhSeq++;
                string kieu = (run.LenhSeq % 2 == 1) ? "tinh" : "dao";
                var lenh = new LenhState
                {
                    Kieu = kieu,
                    Loai = source.Id == "yl_boss" ? "toc_truong" : "bia",
                    Nid = source.Id + "_" + run.LenhSeq,
                    X = (int)Math.Round(source.X),
                    Y = (int)Math.Round(source.Y),
                    Gd = "bao",
                    MoLuc = nowMs + LenhBaoMs,
                    DongLuc = nowMs + LenhBaoMs + LenhMoMs
                };
                lock (run.Sync) run.ActiveLenh = lenh;

                BroadcastParty(zone, new
                {
                    act = "yl_lenh",
                    k = "bao",
                    kieu = lenh.Kieu,
                    loai = lenh.Loai,
                    nid = lenh.Nid,
                    x = lenh.X,
                    y = lenh.Y,
                    moLuc = lenh.MoLuc,
                    dongLuc = lenh.DongLuc,
                    serverNow = nowMs
                });
                return;
            }

            if (cur.Gd == "bao" && nowMs >= cur.MoLuc)
            {
                lock (run.Sync)
                {
                    cur.Gd = "mo";
                    cur.AnchorPos.Clear();
                    foreach (var p in aliveHigh)
                        cur.AnchorPos[p.Uid] = (p.X, p.Y);
                }
                BroadcastParty(zone, new
                {
                    act = "yl_lenh",
                    k = "mo",
                    kieu = cur.Kieu,
                    loai = cur.Loai,
                    nid = cur.Nid,
                    x = cur.X,
                    y = cur.Y,
                    moLuc = cur.MoLuc,
                    dongLuc = cur.DongLuc,
                    serverNow = nowMs
                });
                return;
            }

            if (cur.Gd == "mo")
            {
                // Theo dõi di chuyển của người chơi trong cửa sổ lệnh
                foreach (var p in aliveHigh)
                {
                    if (!cur.AnchorPos.TryGetValue(p.Uid, out var anc)) continue;
                    double dist = Math.Sqrt(Math.Pow(p.X - anc.X, 2) + Math.Pow(p.Y - anc.Y, 2));
                    if (dist >= LenhMoveThresholdPx)
                    {
                        lock (run.Sync) cur.Moved.Add(p.Uid);
                        if (cur.Kieu == "tinh" && !cur.Punished.Contains(p.Uid))
                        {
                            lock (run.Sync) cur.Punished.Add(p.Uid);
                            PunishLenh(zone, p, cur.Loai, "di chuyển");
                        }
                    }
                }

                if (nowMs >= cur.DongLuc)
                {
                    // Kết thúc cửa sổ lệnh: nếu là lệnh Động ("dao"), phạt người đứng yên!
                    if (cur.Kieu == "dao")
                    {
                        foreach (var p in aliveHigh)
                        {
                            if (cur.AnchorPos.ContainsKey(p.Uid) && !cur.Moved.Contains(p.Uid) && !cur.Punished.Contains(p.Uid))
                            {
                                lock (run.Sync) cur.Punished.Add(p.Uid);
                                PunishLenh(zone, p, cur.Loai, "đứng yên");
                            }
                        }
                    }
                    else
                    {
                        // Lệnh Tĩnh: phạt ai đã đánh trong lúc lệnh mở
                        foreach (var p in aliveHigh)
                        {
                            if (cur.Moved.Contains(p.Uid) && !cur.Punished.Contains(p.Uid))
                            {
                                lock (run.Sync) cur.Punished.Add(p.Uid);
                                PunishLenh(zone, p, cur.Loai, "đánh trong lúc núi nín thở");
                            }
                        }
                    }

                    long amPhaDen = cur.Kieu == "tinh" ? nowMs + AmPhaMs : 0;
                    lock (run.Sync)
                    {
                        cur.Gd = "xong";
                        cur.AmPhaDen = amPhaDen;
                        run.NextLenhAtMs = nowMs + ServerUtils.RandomNumber(22_000, 28_000);
                        if (amPhaDen == 0) run.ActiveLenh = null;
                    }
                    BroadcastParty(zone, new
                    {
                        act = "yl_lenh",
                        k = "dong",
                        amPhaDen,
                        serverNow = nowMs
                    });
                }
                return;
            }

            if (cur.Gd == "xong" && nowMs >= cur.AmPhaDen)
            {
                lock (run.Sync) run.ActiveLenh = null;
            }
        }

        private static void PunishLenh(Zone zone, CharModel p, string loai, string lyDo)
        {
            double pct = loai == "toc_truong" ? 0.15 : 0.10;
            int dmg = Math.Max(15, (int)Math.Round(p.HpMax * pct));
            p.CharacterHandler?.TakeDamage(dmg, "yl_lenh");
            BroadcastParty(zone, new { act = "yl_hoa", id = p.Uid, ms = 3000, ly = lyDo });
        }

        private static void TickBossMaSkills(Zone zone, YenLangRun run, CharModel[] players, long nowMs)
        {
            // 1. Kích nổ các chiêu Ma đã hết thời gian cảnh báo
            List<PendingBossSkill> ready = null;
            lock (run.Sync)
            {
                for (int i = run.PendingSkills.Count - 1; i >= 0; i--)
                {
                    if (nowMs >= run.PendingSkills[i].HitAtMs)
                    {
                        ready ??= new List<PendingBossSkill>();
                        ready.Add(run.PendingSkills[i]);
                        run.PendingSkills.RemoveAt(i);
                    }
                }
            }
            if (ready != null)
            {
                foreach (var sk in ready)
                {
                    foreach (var p in players)
                    {
                        if (p.Downed) continue;
                        if (sk.Points.Any(pt => Math.Sqrt(Math.Pow(p.X - pt.X, 2) + Math.Pow(p.Y - pt.Y, 2)) <= sk.Radius))
                            p.CharacterHandler?.TakeDamage(sk.Damage, "yl_boss");
                    }
                }
            }

            if (nowMs < run.NextBossSkillAtMs) return;

            MonsterMap boss = null;
            lock (zone.Monsters) boss = zone.Monsters.FirstOrDefault(m => m.Id == "yl_boss" && !m.Dead);
            if (boss == null) return;

            var targets = players.Where(p => !p.Downed && Math.Sqrt(Math.Pow(p.X - boss.X, 2) + Math.Pow(p.Y - boss.Y, 2)) <= 360).ToArray();
            if (targets.Length == 0) return;

            var pick = BossMaSkills[ServerUtils.RandomNumber(0, BossMaSkills.Length)];
            var pts = new List<(int X, int Y)>();
            foreach (var t in targets.Take(3))
                pts.Add((t.X, t.Y));

            int dmg = Math.Max(35, (int)Math.Round(boss.Template.ContactDmg * pick.Mult));
            lock (run.Sync)
            {
                run.PendingSkills.Add(new PendingBossSkill
                {
                    Key = pick.Key,
                    HitAtMs = nowMs + pick.DelayMs,
                    Radius = pick.Radius,
                    Damage = dmg,
                    Points = pts
                });
                run.NextBossSkillAtMs = nowMs + ServerUtils.RandomNumber(9_000, 14_000);
            }

            BroadcastParty(zone, new
            {
                act = "yl_ma",
                k = pick.Key,
                w = pick.DelayMs,
                r = pick.Radius,
                bx = (int)Math.Round(boss.X),
                by = (int)Math.Round(boss.Y),
                pts = pts.Select(pt => new { x = pt.X, y = pt.Y }).ToArray()
            });
        }

        private static void CloseRun(Zone zone, YenLangRun run, string why)
        {
            run.Finished = true;
            _runsByZone.TryRemove(zone.Id, out _);
            if (!string.IsNullOrEmpty(run.PartyId)) _runsByParty.TryRemove(run.PartyId, out _);
            string[] uids;
            lock (run.Sync) uids = run.MemberUids.ToArray();
            foreach (var uid in uids) _runsByUid.TryRemove(uid, out _);

            foreach (var ch in zone.Characters.Values.ToArray())
            {
                ch.Player?.Session?.SendMessage(Service.Party(new { act = "dungeon_closed", why }));
                MapManager.Gi().JoinMap(ch, "mieu_hoang", 0);
            }
        }

        private static void BroadcastParty(Zone zone, object payload)
        {
            var msg = Service.Party(payload);
            foreach (var ch in zone.Characters.Values)
                ch.Player?.Session?.SendMessage(msg);
        }

        private static void BroadcastState(Zone zone, YenLangRun run, long nowMs)
        {
            foreach (var ch in zone.Characters.Values)
                SendStateToMember(ch, run, nowMs);
        }

        private static void SendStateToMember(CharModel ch, YenLangRun run, long nowMs)
        {
            if (ch?.Player?.Session == null || run == null) return;
            var ylsMap = MapManager.Gi().GetMap(MapId);
            var zone = ylsMap?.Zones.FirstOrDefault(z => z.Id == run.ZoneId);

            object bossObj = null;
            if (zone != null && run.TocTruongHien)
            {
                lock (zone.Monsters)
                {
                    var boss = zone.Monsters.FirstOrDefault(m => m.Id == "yl_boss" && !m.Dead);
                    if (boss != null)
                        bossObj = new { hp = boss.Hp, hpMax = boss.HpMax };
                }
            }

            string[] hai;
            object[] biaArr;
            object lenhObj = null;
            long amPhaDen = 0;

            lock (run.Sync)
            {
                hai = run.HarvestedByUid.TryGetValue(ch.Uid, out var hset) ? hset.ToArray() : Array.Empty<string>();
                biaArr = run.Bias.Select(b => (object)new { id = b.Id, vo = b.Vo }).ToArray();
                if (run.ActiveLenh != null)
                {
                    amPhaDen = run.ActiveLenh.AmPhaDen;
                    if (run.ActiveLenh.Gd != "xong")
                    {
                        lenhObj = new
                        {
                            kieu = run.ActiveLenh.Kieu,
                            loai = run.ActiveLenh.Loai,
                            nid = run.ActiveLenh.Nid,
                            x = run.ActiveLenh.X,
                            y = run.ActiveLenh.Y,
                            gd = run.ActiveLenh.Gd,
                            moLuc = run.ActiveLenh.MoLuc,
                            dongLuc = run.ActiveLenh.DongLuc
                        };
                    }
                }
            }

            ch.Player.Session.SendMessage(Service.Party(new
            {
                act = "yl_state",
                id = run.Id,
                gd = run.Gd,
                ketQua = run.KetQua,
                tao = run.TaoLuc,
                hetLuc = run.HetLuc,
                supLuc = run.SupLuc,
                tocTruongLuc = run.TocTruongLuc,
                tocTruongHien = run.TocTruongHien,
                linhThaoMo = run.LinhThaoMo,
                tuanVe = run.TuanVeAlive,
                bia = biaArr,
                boss = bossObj,
                hai,
                lenh = lenhObj,
                amPhaDen,
                used = GetUsedToday(ch),
                serverNow = nowMs
            }));
        }
    }
}
