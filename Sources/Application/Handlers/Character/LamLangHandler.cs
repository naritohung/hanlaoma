using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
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
    /// Bí Cảnh Tông Môn — Lãm Làng (`lam_lang`, NPC Tông Môn Quản Sự ở Thành Thăng Long).
    /// Đồng bộ 100% giao thức (`k: state | mo | banner | ket | roi | dong`) với `LamLang`, `LamLangUI` & `MapData.LAM_LANG`:
    /// - Điểm tập hợp: Giếng Làng (`12, 25`), chọn Thệ Nguyện (`kiem` +15% dmg / `xuan` hồi 3% HP / `menh` giảm mất Tông Mệnh).
    /// - Song Tuyến Trục Ma:
    ///   + Tuyến 1 (Cổng Đông): hạ 3 Tà Tu canh mỗi lồng để phá 3 Lồng Phong Ấn (`ll_lao_1..3`), cứu Phàm Dân (`ll_dan_1..3`).
    ///   + Tuyến 2 (Đài Đá): hạ 2 Tà Mạch Trụ (`ll_tru_1`, `ll_tru_2`) & 6 Tà Vệ để phá giáp & Kết Giới Tà Khí (+20% dmg).
    /// - Quyết Chiến Tà Soái Hoàng Cửu Bảo (`ll_ta_soai`, `hoang_cuu_bao`) tại Tế Đàn Tà Khí (`28, 26`)!
    /// - Tiệm Chiến Huân đầy đủ 20 vật phẩm.
    /// </summary>
    public static class LamLangHandler
    {
        public const string MapId = "lam_lang";
        private const int Tile = 32;
        private const long TapHopRealMs = 25_000L;      // 25s tập hợp chọn Thệ Nguyện rồi vào Song Tuyến
        private const long ClientTapHopMs = 60_000L;    // Client tính đếm ngược tap_hop = moLuc + 60_000
        private const long BossLatestMs = 420_000L;     // 7 phút tối đa Tà Soái tự hiện
        private const long BossWarnMs = 5_000L;         // Xong sớm cả hai tuyến -> báo trước 5 giây rồi Tà Soái hiện thân
        private const long TongMs = 900_000L;           // 15 phút tổng
        private const long CloseAfterMs = 20_000L;      // 20s sau kết thúc mới đẩy ra Thành Thăng Long

        /// <summary>
        /// Client Gateway định tuyến `LamLangUI.onGoi` qua `op: "sect", act: "lamlang", k: ...`!
        /// </summary>
        private static Message LamLangMsg(object payload)
        {
            var jo = Newtonsoft.Json.Linq.JObject.FromObject(payload);
            jo["act"] = "lamlang";
            return new Message("sect", jo);
        }

        public static void BroadcastPhaseBanner(Zone zone, string text, string phu, long nowMs)
        {
            if (zone == null) return;
            zone.ZoneHandler.Broadcast(LamLangMsg(new
            {
                k = "banner",
                text,
                phu,
                serverNow = nowMs
            }));
        }

        private sealed class ShopItem
        {
            public string Ma;
            public string ItemId;
            public int Qty;
            public int Price;
            public bool Bound;
        }

        private static readonly Dictionary<string, ShopItem> Shop = new(StringComparer.OrdinalIgnoreCase)
        {
            ["hoang_cuu_bao_y"]       = new() { Ma = "hoang_cuu_bao_y",       ItemId = "hoang_cuu_bao_y",       Qty = 1, Price = 650 },
            ["ta_tu_y"]               = new() { Ma = "ta_tu_y",               ItemId = "ta_tu_y",               Qty = 1, Price = 420 },
            ["ta_tu_y_xanh"]          = new() { Ma = "ta_tu_y_xanh",          ItemId = "ta_tu_y_xanh",          Qty = 1, Price = 420 },
            ["phu_thanh_tam"]         = new() { Ma = "phu_thanh_tam",         ItemId = "phu_thanh_tam",         Qty = 1, Price = 3 },
            ["phu_toc_hanh"]          = new() { Ma = "phu_toc_hanh",          ItemId = "phu_toc_hanh",          Qty = 1, Price = 3 },
            ["phu_han_bang"]          = new() { Ma = "phu_han_bang",          ItemId = "phu_han_bang",          Qty = 1, Price = 6 },
            ["phu_tho_don"]           = new() { Ma = "phu_tho_don",           ItemId = "phu_tho_don",           Qty = 1, Price = 9 },
            ["phu_kim_giap"]          = new() { Ma = "phu_kim_giap",          ItemId = "phu_kim_giap",          Qty = 1, Price = 12 },
            ["phu_hoa"]               = new() { Ma = "phu_hoa",               ItemId = "phu_hoa",               Qty = 1, Price = 12 },
            ["phu_loi_dong"]          = new() { Ma = "phu_loi_dong",          ItemId = "phu_loi_dong",          Qty = 1, Price = 18 },
            ["phu_kim_o"]             = new() { Ma = "phu_kim_o",             ItemId = "phu_kim_o",             Qty = 1, Price = 36 },
            ["bao_menh_phu"]          = new() { Ma = "bao_menh_phu",          ItemId = "bao_menh_phu",          Qty = 1, Price = 45 },
            ["tran_ban_liet_hoa"]     = new() { Ma = "tran_ban_liet_hoa",     ItemId = "tran_ban_liet_hoa",     Qty = 1, Price = 60 },
            ["tran_ban_tu_linh"]      = new() { Ma = "tran_ban_tu_linh",      ItemId = "tran_ban_tu_linh",      Qty = 1, Price = 60 },
            ["tran_ban_loan_loi_hoa"] = new() { Ma = "tran_ban_loan_loi_hoa", ItemId = "tran_ban_loan_loi_hoa", Qty = 1, Price = 720 },
            ["tu_khi_dan"]            = new() { Ma = "tu_khi_dan",            ItemId = "tu_khi_dan",            Qty = 1, Price = 8 },
            ["huyen_thiet_khoang"]    = new() { Ma = "huyen_thiet_khoang",    ItemId = "huyen_thiet_khoang",    Qty = 5, Price = 8 },
            ["nguu_sung"]             = new() { Ma = "nguu_sung",             ItemId = "nguu_sung",             Qty = 1, Price = 250, Bound = true },
            ["nanh_ho"]               = new() { Ma = "nanh_ho",               ItemId = "nanh_ho",               Qty = 1, Price = 250, Bound = true },
            ["yeu_dan_cap_1"]         = new() { Ma = "yeu_dan_cap_1",         ItemId = "yeu_dan_cap_1",         Qty = 1, Price = 200, Bound = true }
        };

        private static readonly (string Id, string Type, int Tx, int Ty, string Group)[] SongTuyenSpawns =
        {
            // Tuyến 1: Cổng Đông — 3 Lồng Phong Ấn + 9 Tà Tu canh lồng
            ("ll_q_l1a", "lam_lang_ta_tu", 45, 16, "ll_lao_1"),
            ("ll_q_l1b", "lam_lang_ta_tu", 49, 16, "ll_lao_1"),
            ("ll_q_l1c", "lam_lang_ta_tu", 47, 19, "ll_lao_1"),
            ("ll_q_l2a", "lam_lang_ta_tu", 48, 24, "ll_lao_2"),
            ("ll_q_l2b", "lam_lang_ta_tu", 52, 24, "ll_lao_2"),
            ("ll_q_l2c", "lam_lang_ta_tu", 50, 27, "ll_lao_2"),
            ("ll_q_l3a", "lam_lang_ta_tu", 44, 32, "ll_lao_3"),
            ("ll_q_l3b", "lam_lang_ta_tu", 48, 32, "ll_lao_3"),
            ("ll_q_l3c", "lam_lang_ta_tu", 46, 35, "ll_lao_3"),
            // Tuyến 2: Đài Đá — 2 Tà Mạch Trụ + 6 Tà Vệ Binh
            ("ll_tru_1", "ta_mach_tru",    21, 6,  "tru_1"),
            ("ll_q_t1a", "lam_lang_ta_ve", 19, 8,  "tru_1"),
            ("ll_q_t1b", "lam_lang_ta_ve", 23, 8,  "tru_1"),
            ("ll_q_t1c", "lam_lang_ta_ve", 21, 9,  "tru_1"),
            ("ll_tru_2", "ta_mach_tru",    34, 6,  "tru_2"),
            ("ll_q_t2a", "lam_lang_ta_ve", 32, 8,  "tru_2"),
            ("ll_q_t2b", "lam_lang_ta_ve", 36, 8,  "tru_2"),
            ("ll_q_t2c", "lam_lang_ta_ve", 34, 9,  "tru_2"),
            // Quái tinh anh giữa làng
            ("ll_xich_ma",          "xich_ma",            30, 24, "extra"),
            ("ll_huyet_nguyet_ung", "ll_huyet_nguyet_ung",28, 22, "extra")
        };

        private static readonly (int Tx, int Ty)[] PlayerSpawns =
        {
            (12, 25), (10, 25), (14, 25), (9, 24), (15, 24),
            (11, 26), (13, 26), (9, 22), (15, 22), (10, 20)
        };

        private sealed class CageState
        {
            public string Id;
            public int Tx;
            public int Ty;
            public long HuyetTeOffsetMs;
            public long HuyetTeAtMs;
            public string Status = "giam"; // giam, cuu, chet
        }

        private sealed class PillarState
        {
            public string Id;
            public bool Vo;
        }

        private sealed class LamLangRun
        {
            public string RunId;
            public int ZoneId;
            public int? SectId;
            public string Stage = "tap_hop"; // tap_hop, song_tuyen, quyet_chien, xong
            public string KetQua = "";       // "", "thang", "thua", "huy"
            public int Menh = 100;
            public long StartedAtMs;
            public long MoLucForClient;      // moLuc sao cho moLuc + 60_000 == SongTuyenAtMs
            public long SongTuyenAtMs;
            public long BossLatestAtMs;
            public long BossPendingAtMs;
            public long EndsAtMs;
            public long CloseAtMs;
            public bool MonstersSpawned;
            public bool BossSpawned;
            public bool Tuyen1Done;
            public bool Tuyen2Done;
            public bool Finished;
            public bool Closed;
            public long LastTickMs;
            public long LastXuanHealMs;
            public readonly CageState[] Cages =
            {
                new() { Id = "ll_lao_1", Tx = 47, Ty = 17, HuyetTeOffsetMs = 150_000 },
                new() { Id = "ll_lao_2", Tx = 50, Ty = 25, HuyetTeOffsetMs = 240_000 },
                new() { Id = "ll_lao_3", Tx = 46, Ty = 33, HuyetTeOffsetMs = 330_000 }
            };
            public readonly PillarState[] Pillars =
            {
                new() { Id = "ll_tru_1" },
                new() { Id = "ll_tru_2" }
            };
            public readonly ConcurrentDictionary<string, string> Oaths = new(StringComparer.OrdinalIgnoreCase);
            public readonly HashSet<string> MemberUids = new(StringComparer.OrdinalIgnoreCase);
            public readonly ConcurrentDictionary<string, (string PropId, long StartMs)> OpeningCages = new(StringComparer.OrdinalIgnoreCase);
        }

        private static readonly object RunLock = new();
        private static LamLangRun _activeRun;
        private static readonly ConcurrentDictionary<int, long> _sectBuffUntilMs = new();

        public static bool IsLamLangMap(string mapId) =>
            string.Equals(mapId, MapId, StringComparison.OrdinalIgnoreCase);

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            var h = ch.CharacterHandler;
            long nowMs = ServerUtils.CurrentTimeMillis();
            bool isAdmin = ch.Player?.IsAdmin == true;

            switch (cmd)
            {
                case "lamlang.xem":
                    {
                        var llInfo = BuildOverviewInfo(ch, nowMs);
                        h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["ll"] = llInfo }));
                        return true;
                    }

                case "lamlang.mo":
                    {
                        if (!isAdmin && !Cache.Gi().MeetsRealmRequirement(ch.RealmId, "luyen_khi_7"))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Cần đạt Luyện Khí Tầng 7 mới vào được Lãm Làng."));
                            return true;
                        }
                        if (!isAdmin && !ch.SectId.HasValue)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Đạo hữu chưa thuộc tông môn nào — hãy lập hoặc gia nhập tông môn trước."));
                            return true;
                        }

                        Zone targetZone = MapManager.Gi().GetMap(MapId)?.GetZone(1) ?? MapManager.Gi().GetMap(MapId)?.GetBestZone();
                        if (targetZone == null)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không tìm thấy bản đồ Lãm Làng."));
                            return true;
                        }

                        LamLangRun run;
                        bool newlyCreated = false;
                        int slotIdx = 0;
                        lock (RunLock)
                        {
                            if (_activeRun == null || _activeRun.Closed || (_activeRun.Finished && nowMs >= _activeRun.CloseAtMs))
                            {
                                long songTuyenAt = nowMs + TapHopRealMs;
                                _activeRun = new LamLangRun
                                {
                                    RunId = "ll-" + Guid.NewGuid().ToString("N").Substring(0, 8),
                                    ZoneId = targetZone.Id,
                                    SectId = ch.SectId,
                                    Stage = "tap_hop",
                                    Menh = 100,
                                    StartedAtMs = nowMs,
                                    MoLucForClient = songTuyenAt - ClientTapHopMs,
                                    SongTuyenAtMs = songTuyenAt,
                                    BossLatestAtMs = nowMs + BossLatestMs,
                                    EndsAtMs = nowMs + TongMs
                                };
                                foreach (var c in _activeRun.Cages)
                                    c.HuyetTeAtMs = songTuyenAt + c.HuyetTeOffsetMs;
                                newlyCreated = true;
                            }
                            run = _activeRun;
                            run.MemberUids.Add(ch.Uid);
                            slotIdx = run.MemberUids.Count - 1;
                        }

                        if (newlyCreated)
                        {
                            lock (targetZone.Monsters)
                            {
                                targetZone.Monsters.Clear();
                                targetZone.Loots.Clear();
                            }
                            // Thông báo mời các đồng môn trực tuyến vào Bí Cảnh Lãm Làng
                            if (ch.SectId.HasValue && SectManager.Gi().Sects.TryGetValue(ch.SectId.Value, out var sect))
                            {
                                var inviteMsg = LamLangMsg(new
                                {
                                    k = "mo",
                                    tongTen = sect.Name,
                                    moBoi = ch.Name,
                                    moLuc = nowMs,
                                    serverNow = nowMs
                                });
                                foreach (var m in sect.Members.ToArray())
                                {
                                    if (m.Uid == ch.Uid) continue;
                                    ClientManager.Gi().GetCharacter(m.Uid)?.Player?.Session?.SendMessage(inviteMsg);
                                }
                            }
                        }

                        JoinLamLangSpawn(ch, targetZone.Id, slotIdx);
                        h.SendMessage(Service.Ack(rid, true,
                            toast: "Đã mở Bí Cảnh Lãm Làng! Hãy chọn 1 Thệ Nguyện trong lúc Tập Hợp.",
                            extra: new Dictionary<string, object> { ["ll"] = BuildOverviewInfo(ch, nowMs) }));
                        PushState(ch, nowMs);
                        return true;
                    }

                case "lamlang.vao":
                    {
                        if (!isAdmin && !Cache.Gi().MeetsRealmRequirement(ch.RealmId, "luyen_khi_7"))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Cần đạt Luyện Khí Tầng 7 mới vào được Lãm Làng."));
                            return true;
                        }

                        LamLangRun run;
                        int slotIdx;
                        lock (RunLock)
                        {
                            if (_activeRun == null || _activeRun.Closed || _activeRun.Finished)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Tông môn chưa mở Bí Cảnh Lãm Làng — hãy bấm Mở bí cảnh."));
                                return true;
                            }
                            bool isMember = _activeRun.MemberUids.Contains(ch.Uid);
                            if (!isMember && _activeRun.Stage == "quyet_chien")
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Tà Soái đã hiện — bí cảnh không nhận thêm người."));
                                return true;
                            }
                            if (!isMember && _activeRun.MemberUids.Count >= 15)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Bí cảnh đã đủ 15 người."));
                                return true;
                            }
                            _activeRun.MemberUids.Add(ch.Uid);
                            slotIdx = _activeRun.MemberUids.Count - 1;
                            run = _activeRun;
                        }

                        JoinLamLangSpawn(ch, run.ZoneId, slotIdx);
                        h.SendMessage(Service.Ack(rid, true,
                            toast: "Đã tiến vào Bí Cảnh Lãm Làng!",
                            extra: new Dictionary<string, object> { ["ll"] = BuildOverviewInfo(ch, nowMs) }));
                        PushState(ch, nowMs);
                        return true;
                    }

                case "lamlang.roi":
                    {
                        MapManager.Gi().JoinMap(ch, "bat_quai_thach_phan", 1, 13 * Tile + 16, 20 * Tile + 16, 0);
                        h.SendMessage(LamLangMsg(new { k = "roi", serverNow = nowMs }));
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã rời Bí Cảnh Lãm Làng."));
                        return true;
                    }

                case "lamlang.the":
                    {
                        string oath = (args.Value<string>("id") ?? "kiem").Trim().ToLowerInvariant();
                        if (oath != "kiem" && oath != "xuan" && oath != "menh")
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không có Thệ Nguyện ấy."));
                            return true;
                        }
                        lock (RunLock)
                        {
                            if (_activeRun == null || _activeRun.Finished)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Đạo hữu không ở trong Lãm Làng."));
                                return true;
                            }
                            if (_activeRun.Stage == "quyet_chien")
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Thệ Nguyện đã chốt — Tà Soái đã hiện."));
                                return true;
                            }
                            _activeRun.Oaths[ch.Uid] = oath;
                        }
                        string oathName = oath == "xuan" ? "Hồi Xuân Thệ" : oath == "menh" ? "Hộ Mệnh Thệ" : "Liệt Kiếm Thệ";
                        h.SendMessage(Service.Ack(rid, true, toast: $"Đã lập {oathName}!"));
                        PushState(ch, nowMs);
                        return true;
                    }

                case "lamlang.batDauMoLao":
                    {
                        string propId = (args.Value<string>("propId") ?? "").Trim();
                        Zone zone = ch.Zone;
                        if (zone == null || !IsLamLangMap(ch.MapId))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Đạo hữu không ở trong Lãm Làng."));
                            return true;
                        }

                        int cageX = 0, cageY = 0;
                        lock (RunLock)
                        {
                            if (_activeRun == null || _activeRun.Finished)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Đạo hữu không ở trong Lãm Làng."));
                                return true;
                            }
                            if (_activeRun.Stage == "tap_hop")
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Chưa tới lúc — Song Tuyến chưa bắt đầu."));
                                return true;
                            }
                            var cage = _activeRun.Cages.FirstOrDefault(c => c.Id == propId);
                            if (cage == null || cage.Status != "giam")
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Lồng này đã xong."));
                                return true;
                            }
                            cageX = cage.Tx * Tile + 16;
                            cageY = cage.Ty * Tile + 16;
                            double dist = Math.Sqrt(Math.Pow(ch.X - cageX, 2) + Math.Pow(ch.Y - cageY, 2));
                            if (dist > 190)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Đứng sát lồng phong ấn mới phá được."));
                                return true;
                            }

                            bool hasAliveGuard;
                            lock (zone.Monsters)
                            {
                                var guardIds = SongTuyenSpawns.Where(s => s.Group == cage.Id).Select(s => s.Id).ToHashSet();
                                hasAliveGuard = zone.Monsters.Any(m => !m.Dead && guardIds.Contains(m.Id));
                            }
                            if (hasAliveGuard)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Tà Tu canh lồng còn đứng — hạ hết rồi mới phá được phong ấn."));
                                return true;
                            }

                            _activeRun.OpeningCages[ch.Uid] = (propId, nowMs);
                        }

                        h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
                        {
                            ["propId"] = propId,
                            ["durationMs"] = 3000,
                            ["x"] = cageX,
                            ["y"] = cageY
                        }));
                        return true;
                    }

                case "lamlang.moLao":
                    {
                        string propId = (args.Value<string>("propId") ?? "").Trim();
                        bool spawnBossNow = false;
                        bool allCagesRescued = false;
                        Zone zone = ch.Zone;
                        if (zone == null || !IsLamLangMap(ch.MapId))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Đạo hữu không ở trong Lãm Làng."));
                            return true;
                        }

                        lock (RunLock)
                        {
                            if (_activeRun == null || _activeRun.Finished)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Đạo hữu không ở trong Lãm Làng."));
                                return true;
                            }
                            if (_activeRun.Stage == "tap_hop")
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Chưa tới lúc — Song Tuyến chưa bắt đầu."));
                                return true;
                            }
                            var cage = _activeRun.Cages.FirstOrDefault(c => c.Id == propId);
                            if (cage == null || cage.Status != "giam")
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Lồng này đã xong."));
                                return true;
                            }
                            double dist = Math.Sqrt(Math.Pow(ch.X - (cage.Tx * Tile + 16), 2) + Math.Pow(ch.Y - (cage.Ty * Tile + 16), 2));
                            if (dist > 190)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Đứng sát lồng phong ấn mới phá được."));
                                return true;
                            }

                            // Kiểm tra 3 Tà Tu canh lồng này đã hạ hết chưa
                            bool hasAliveGuard;
                            lock (zone.Monsters)
                            {
                                var guardIds = SongTuyenSpawns.Where(s => s.Group == cage.Id).Select(s => s.Id).ToHashSet();
                                hasAliveGuard = zone.Monsters.Any(m => !m.Dead && guardIds.Contains(m.Id));
                            }
                            if (hasAliveGuard)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Tà Tu canh lồng còn đứng — hạ hết rồi mới phá được phong ấn."));
                                return true;
                            }

                            // Bắt buộc mở lồng đủ 3 giây (cho phép sai số mạng ~400ms)
                            if (!_activeRun.OpeningCages.TryGetValue(ch.Uid, out var opening)
                                || !string.Equals(opening.PropId, propId, StringComparison.OrdinalIgnoreCase)
                                || nowMs - opening.StartMs < 2500)
                            {
                                _activeRun.OpeningCages[ch.Uid] = (propId, nowMs);
                                h.SendMessage(Service.Ack(rid, false, why: "Cần giữ mở lồng trong 3 giây để phá phong ấn!"));
                                return true;
                            }
                            _activeRun.OpeningCages.TryRemove(ch.Uid, out _);

                            cage.Status = "cuu";
                            _activeRun.Menh = Math.Min(100, _activeRun.Menh + 4);
                            if (_activeRun.Cages.All(c => c.Status != "giam") && !_activeRun.Tuyen1Done)
                            {
                                _activeRun.Tuyen1Done = true;
                                if (_activeRun.Cages.All(c => c.Status == "cuu"))
                                {
                                    _activeRun.Menh = Math.Min(100, _activeRun.Menh + 20);
                                    allCagesRescued = true;
                                }
                                if (_activeRun.Tuyen2Done && !_activeRun.BossSpawned && _activeRun.BossPendingAtMs == 0)
                                {
                                    _activeRun.BossPendingAtMs = nowMs + BossWarnMs;
                                    _activeRun.BossLatestAtMs = _activeRun.BossPendingAtMs;
                                    spawnBossNow = true;
                                }
                            }
                        }

                        h.SendMessage(Service.Ack(rid, true, toast: allCagesRescued
                            ? "Đã cứu trọn cả 3 Phàm Dân Cổng Đông (+24 Tông Mệnh)!"
                            : "Đã phá Lồng Phong Ấn cứu Phàm Dân (+4 Tông Mệnh)!"));
                        if (spawnBossNow)
                        {
                            zone.ZoneHandler.Broadcast(LamLangMsg(new
                            {
                                k = "banner",
                                text = "Song Tuyến Hoàn Tất!",
                                phu = "Tà Soái Hoàng Cửu Bảo sẽ hiện thân tại Tế Đàn sau 5 giây!",
                                serverNow = nowMs
                            }));
                        }
                        BroadcastState(zone, nowMs);
                        return true;
                    }

                case "lamlang.doi":
                    {
                        string ma = (args.Value<string>("ma") ?? "").Trim();
                        if (!Shop.TryGetValue(ma, out var def))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Tiệm không có món ấy."));
                            return true;
                        }
                        lock (ch.InventoryLock)
                        {
                            if (!ItemHandler.ConsumeBagItem(ch, "chien_huan", def.Price, consumeBoundFirst: true))
                            {
                                h.SendMessage(Service.Ack(rid, false, why: $"Cần {def.Price} Chiến Huân."));
                                return true;
                            }
                            if (!ItemHandler.AddBagItem(ch, def.ItemId, def.Qty, isBound: def.Bound))
                            {
                                ItemHandler.AddBagItem(ch, "chien_huan", def.Price);
                                h.SendMessage(Service.Ack(rid, false, why: "Túi đồ đã đầy."));
                                return true;
                            }
                            ch.Dirty = true;
                        }
                        int left = CountBagItem(ch, "chien_huan");
                        CharacterDB.Update(ch);
                        h.PushState("lamlang_doi");
                        string name = Cache.Gi().Items.TryGetValue(def.ItemId, out var tpl) ? tpl.Name : def.ItemId;
                        h.SendMessage(Service.Ack(rid, true, toast: $"Đã đổi {name} ×{def.Qty}!", extra: new Dictionary<string, object>
                        {
                            ["chienHuan"] = left
                        }));
                        return true;
                    }

                default:
                    return false;
            }
        }

        private static object BuildOverviewInfo(CharModel ch, long nowMs)
        {
            bool isAdmin = ch.Player?.IsAdmin == true;
            bool duCanh = isAdmin || Cache.Gi().MeetsRealmRequirement(ch.RealmId, "luyen_khi_7");
            bool coTong = isAdmin || ch.SectId.HasValue;
            long buffDen = 0;
            if (ch.SectId.HasValue && _sectBuffUntilMs.TryGetValue(ch.SectId.Value, out var bEnd) && bEnd > nowMs)
                buffDen = bEnd;

            object runObj = null;
            lock (RunLock)
            {
                if (_activeRun != null && !_activeRun.Finished && !_activeRun.Closed)
                {
                    runObj = new
                    {
                        soNguoi = _activeRun.MemberUids.Count,
                        conNhan = _activeRun.Stage != "quyet_chien" && _activeRun.MemberUids.Count < 15,
                        laThanhVien = _activeRun.MemberUids.Contains(ch.Uid)
                    };
                }
            }
            return new
            {
                coTong,
                duQuyen = coTong,
                duCanhGioi = duCanh,
                daMoHomNay = false,
                daDuHomNay = false,
                run = runObj,
                buffDen,
                serverNow = nowMs
            };
        }

        private static void JoinLamLangSpawn(CharModel ch, int zoneId, int slotIdx)
        {
            var (tx, ty) = PlayerSpawns[Math.Abs(slotIdx) % PlayerSpawns.Length];
            MapManager.Gi().JoinMap(ch, MapId, zoneId, tx * Tile + 16, ty * Tile + 16, 0);
        }

        private static void SpawnSongTuyenMonsters(Zone zone, int playerCount, long nowMs)
        {
            double hpScale = Math.Clamp(Math.Max(3, playerCount) / 8.0, 0.375, 1.875);
            lock (zone.Monsters)
            {
                zone.Monsters.Clear();
                foreach (var (id, type, tx, ty, _) in SongTuyenSpawns)
                {
                    if (!Cache.Gi().Enemies.TryGetValue(type, out var tpl)) continue;
                    bool isPillar = type == "ta_mach_tru";
                    var runTpl = new EnemyTemplate
                    {
                        Id = tpl.Id,
                        Name = tpl.Name,
                        Level = tpl.Level,
                        Hp = Math.Max(300, (int)Math.Round(tpl.Hp * hpScale)),
                        Exp = tpl.Exp,
                        Speed = isPillar ? 0 : tpl.Speed,
                        Aggro = isPillar ? 0 : Math.Max(140, tpl.Aggro),
                        ContactDmg = isPillar ? 0 : Math.Max(15, tpl.ContactDmg),
                        WanderRadius = isPillar ? 0 : Math.Min(42, Math.Max(18, tpl.WanderRadius)),
                        RespawnSec = 0,
                        IsBoss = tpl.IsBoss
                    };
                    double hx = tx * Tile + 16;
                    double hy = ty * Tile + 16;
                    var mob = new MonsterMap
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
                        NextMoveAtMs = nowMs + ServerUtils.RandomNumber(600, 1800)
                    };
                    zone.Monsters.Add(mob);
                    zone.ZoneHandler.Broadcast(Service.Spawn(mob));
                }
            }
        }

        private static void SpawnTaSoaiBoss(Zone zone, long nowMs)
        {
            int memberCount;
            lock (RunLock)
            {
                if (_activeRun == null || _activeRun.BossSpawned || _activeRun.Finished) return;
                _activeRun.BossSpawned = true;
                _activeRun.Stage = "quyet_chien";
                memberCount = Math.Max(1, Math.Max(_activeRun.MemberUids.Count, zone.Characters.Count));
            }

            if (Cache.Gi().Enemies.TryGetValue("hoang_cuu_bao", out var tpl))
            {
                // Cân chuẩn theo số người (LamLang.heSo: 3..15 / 8; đảm bảo đi ít người vẫn hạ được)
                double scale = Math.Clamp(Math.Max(2.5, memberCount) / 8.0, 0.32, 1.85);
                int bossHp = Math.Max(24_000, (int)Math.Round(Math.Max(96_000, tpl.Hp) * scale));
                var bossTpl = new EnemyTemplate
                {
                    Id = tpl.Id,
                    Name = tpl.Name,
                    Level = tpl.Level,
                    Hp = bossHp,
                    Exp = tpl.Exp,
                    Speed = Math.Max(64, tpl.Speed),
                    Aggro = 360,
                    ContactDmg = Math.Max(55, (int)Math.Round(tpl.ContactDmg * Math.Min(1.0, 0.55 + scale * 0.45))),
                    WanderRadius = 36,
                    RespawnSec = 0,
                    IsBoss = true
                };

                // Tế Đàn Tà Khí = (28, 26) khớp MapData.LAM_LANG.lamLangTeDan!
                double bx = 28 * Tile + 16;
                double by = 26 * Tile + 16;
                var boss = new MonsterMap
                {
                    Id = "ll_ta_soai",
                    Type = bossTpl.Id,
                    Template = bossTpl,
                    HomeX = bx,
                    HomeY = by,
                    X = bx,
                    Y = by,
                    TargetX = bx,
                    TargetY = by,
                    Dir = -1,
                    State = "idle",
                    Hp = bossHp,
                    HpMax = bossHp,
                    Dead = false,
                    NextMoveAtMs = nowMs + 1000
                };
                lock (zone.Monsters)
                {
                    zone.Monsters.RemoveAll(m => m.Id == "ll_ta_soai");
                    zone.Monsters.Add(boss);
                }
                zone.ZoneHandler.Broadcast(Service.Spawn(boss));
            }

            // Chốt mặc định Liệt Kiếm Thệ cho ai chưa chọn khi Tà Soái hiện thân
            lock (RunLock)
            {
                if (_activeRun != null)
                {
                    foreach (var uid in _activeRun.MemberUids)
                        _activeRun.Oaths.TryAdd(uid, "kiem");
                }
            }

            zone.ZoneHandler.Broadcast(LamLangMsg(new
            {
                k = "banner",
                text = "Tà Soái Hoàng Cửu Bảo Hiện Thân!",
                phu = "Quyết chiến tại Tế Đàn Tà Khí — coi chừng Lôi Quang Trảm & Gáy Ò Ó O!",
                serverNow = nowMs
            }));
        }

        public static int ModifyDamage(Zone zone, CharModel attacker, MonsterMap mob, int dmg)
        {
            if (zone == null || mob == null || !IsLamLangMap(zone.Map?.Id)) return dmg;
            LamLangRun run;
            lock (RunLock) { run = _activeRun; }
            if (run == null || run.Finished) return dmg;

            double mult = 1.0;
            // Liệt Kiếm Thệ: +15% sát thương lên tà vật
            if (attacker != null && run.Oaths.TryGetValue(attacker.Uid, out var oath) && oath == "kiem")
                mult += 0.15;

            if (mob.Id == "ll_ta_soai" || mob.Type == "hoang_cuu_bao")
            {
                int intactPillars;
                bool tuyen2;
                lock (RunLock)
                {
                    intactPillars = run.Pillars.Count(p => !p.Vo);
                    tuyen2 = run.Tuyen2Done;
                }
                // Giáp từ Tà Mạch Trụ còn đứng: 0 -> 0%, 1 -> 50%, 2 -> 80%
                double armor = intactPillars >= 2 ? 0.80 : intactPillars == 1 ? 0.50 : 0.0;
                mult *= (1.0 - armor);
                // Kết Giới vỡ (+20% sát thương) khi cả 2 trụ đã sập
                if (tuyen2) mult *= 1.20;
            }

            return Math.Max(1, (int)Math.Round(dmg * mult));
        }

        public static void OnMonsterKilled(Zone zone, CharModel killer, MonsterMap mob)
        {
            if (zone == null || mob == null || !IsLamLangMap(zone.Map?.Id)) return;
            long nowMs = ServerUtils.CurrentTimeMillis();
            bool spawnBossNow = false;
            bool pillarBroke = false;
            bool bothPillarsBroke = false;
            bool bossKilled = false;

            lock (RunLock)
            {
                if (_activeRun == null || _activeRun.Finished) return;
                if (mob.Id == "ll_tru_1" || mob.Id == "ll_tru_2")
                {
                    var p = _activeRun.Pillars.FirstOrDefault(x => x.Id == mob.Id);
                    if (p != null && !p.Vo)
                    {
                        p.Vo = true;
                        pillarBroke = true;
                        _activeRun.Menh = Math.Min(100, _activeRun.Menh + 5);
                        if (_activeRun.Pillars.All(x => x.Vo) && !_activeRun.Tuyen2Done)
                        {
                            _activeRun.Tuyen2Done = true;
                            bothPillarsBroke = true;
                            if (_activeRun.Tuyen1Done && !_activeRun.BossSpawned && _activeRun.BossPendingAtMs == 0)
                            {
                                _activeRun.BossPendingAtMs = nowMs + BossWarnMs;
                                _activeRun.BossLatestAtMs = _activeRun.BossPendingAtMs;
                                spawnBossNow = true;
                            }
                        }
                    }
                }
                else if (mob.Id == "ll_ta_soai" || mob.Type == "hoang_cuu_bao")
                {
                    bossKilled = true;
                }
            }

            if (bothPillarsBroke)
            {
                zone.ZoneHandler.Broadcast(LamLangMsg(new
                {
                    k = "banner",
                    text = spawnBossNow ? "Kết Giới Vỡ — Tà Soái Sắp Hiện Thân!" : "Kết Giới Tà Khí Đã Vỡ!",
                    phu = spawnBossNow
                        ? "Song Tuyến hoàn tất — Tà Soái Hoàng Cửu Bảo xuất hiện tại Tế Đàn sau 5 giây!"
                        : "Cả 2 Tà Mạch Trụ đã sập — giáp Tà Soái về 0% và nhận +20% sát thương!",
                    serverNow = nowMs
                }));
            }
            else if (pillarBroke)
            {
                zone.ZoneHandler.Broadcast(LamLangMsg(new
                {
                    k = "banner",
                    text = "Một Tà Mạch Trụ Đã Sập (+5 Tông Mệnh)!",
                    phu = "Giáp Tà Soái giảm còn 50% — hạ nốt trụ còn lại để phá Kết Giới!",
                    serverNow = nowMs
                }));
            }

            if (bossKilled)
            {
                FinishRun(zone, won: true, lyDo: "Tà Soái Hoàng Cửu Bảo đã bị đánh bại, Linh Mạch Lãm Làng được bảo toàn", nowMs);
                return;
            }

            BroadcastState(zone, nowMs);
        }

        public static void TickZone(Zone zone, long nowMs)
        {
            if (zone == null || !IsLamLangMap(zone.Map?.Id)) return;

            LamLangRun run;
            lock (RunLock) { run = _activeRun; }
            if (run == null || run.Closed) return;

            // Sau khi kết thúc 20 giây -> đóng bí cảnh và đưa mọi người về Thành Thăng Long
            if (run.Finished)
            {
                if (run.CloseAtMs > 0 && nowMs >= run.CloseAtMs)
                {
                    lock (RunLock) { run.Closed = true; }
                    foreach (var ch in zone.Characters.Values.ToArray())
                    {
                        ch.Player?.Session?.SendMessage(LamLangMsg(new { k = "dong", serverNow = nowMs }));
                        MapManager.Gi().JoinMap(ch, "bat_quai_thach_phan", 1, 13 * Tile + 16, 20 * Tile + 16, 0);
                    }
                }
                return;
            }

            if (zone.Characters.IsEmpty) return;
            if (nowMs - run.LastTickMs < 1000) return;
            run.LastTickMs = nowMs;

            // Hồi Xuân Thệ: +3% HP mỗi 3 giây
            if (nowMs - run.LastXuanHealMs >= 3000)
            {
                run.LastXuanHealMs = nowMs;
                foreach (var ch in zone.Characters.Values)
                {
                    if (!ch.Downed && run.Oaths.TryGetValue(ch.Uid, out var oath) && oath == "xuan")
                        ch.Hp = Math.Min(ch.HpMax, ch.Hp + Math.Max(5, (int)Math.Round(ch.HpMax * 0.03)));
                }
            }

            // Chuyển giai đoạn: tap_hop -> song_tuyen (spawn đủ 19 quái & 2 Tà Mạch Trụ)
            if (run.Stage == "tap_hop" && nowMs >= run.SongTuyenAtMs)
            {
                bool needSpawn = false;
                int playerCount;
                lock (RunLock)
                {
                    if (run.Stage == "tap_hop")
                    {
                        run.Stage = "song_tuyen";
                        if (!run.MonstersSpawned)
                        {
                            run.MonstersSpawned = true;
                            needSpawn = true;
                        }
                    }
                    playerCount = Math.Max(1, Math.Max(run.MemberUids.Count, zone.Characters.Count));
                }
                if (needSpawn)
                    SpawnSongTuyenMonsters(zone, playerCount, nowMs);

                zone.ZoneHandler.Broadcast(LamLangMsg(new
                {
                    k = "banner",
                    text = "Song Tuyến Trục Ma Bắt Đầu!",
                    phu = "Cổng Đông: hạ Tà Tu phá 3 Lồng Phong Ấn · Đài Đá: phá 2 Tà Mạch Trụ",
                    serverNow = nowMs
                }));
            }
            else if (run.Stage == "song_tuyen")
            {
                // Kiểm tra hạn huyết tế của 3 lồng & đồng hồ 5s triệu hồi Tà Soái
                bool spawnBossNow = false;
                lock (RunLock)
                {
                    foreach (var c in run.Cages)
                    {
                        if (c.Status == "giam" && c.HuyetTeAtMs > 0 && nowMs >= c.HuyetTeAtMs)
                        {
                            c.Status = "chet";
                            run.Menh = Math.Max(0, run.Menh - 10);
                        }
                    }
                    if (!run.Tuyen1Done && run.Cages.All(c => c.Status != "giam"))
                        run.Tuyen1Done = true;
                    if (!run.BossSpawned)
                    {
                        if (run.BossPendingAtMs > 0 && nowMs >= run.BossPendingAtMs)
                            spawnBossNow = true;
                        else if (nowMs >= run.BossLatestAtMs)
                            spawnBossNow = true;
                        else if (run.Tuyen1Done && run.Tuyen2Done && run.BossPendingAtMs == 0)
                        {
                            run.BossPendingAtMs = nowMs + BossWarnMs;
                            run.BossLatestAtMs = run.BossPendingAtMs;
                        }
                    }
                }
                if (spawnBossNow)
                    SpawnTaSoaiBoss(zone, nowMs);
            }
            else if (run.Stage == "quyet_chien" && run.BossSpawned)
            {
                bool bossDead;
                lock (zone.Monsters)
                {
                    var boss = zone.Monsters.FirstOrDefault(m => m.Id == "ll_ta_soai");
                    bossDead = boss == null || boss.Dead;
                }
                if (bossDead)
                {
                    FinishRun(zone, won: true, lyDo: "Tà Soái Hoàng Cửu Bảo đã gục ngã", nowMs);
                    return;
                }
            }

            if (nowMs >= run.EndsAtMs || run.Menh <= 0)
            {
                string reason = run.Menh <= 0 ? "Tông Mệnh cạn kiệt — Linh Mạch thất thủ" : "Đã hết 15 phút bảo vệ Lãm Làng";
                FinishRun(zone, won: false, lyDo: reason, nowMs);
                return;
            }

            BroadcastState(zone, nowMs);
        }

        private static void FinishRun(Zone zone, bool won, string lyDo, long nowMs)
        {
            int? sectId;
            lock (RunLock)
            {
                if (_activeRun == null || _activeRun.Finished) return;
                _activeRun.Finished = true;
                _activeRun.Stage = "xong";
                _activeRun.KetQua = won ? "thang" : "thua";
                _activeRun.CloseAtMs = nowMs + CloseAfterMs;
                sectId = _activeRun.SectId;
            }

            if (won && sectId.HasValue)
                _sectBuffUntilMs[sectId.Value] = nowMs + 24L * 3600_000L;

            int ltReward = won ? 1500 : 300;
            int chReward = won ? 20 : 5;
            int congHien = won ? 60 : 15;

            foreach (var ch in zone.Characters.Values)
            {
                var realm = Cache.Gi().GetRealm(ch.RealmId);
                long tuViGain = Math.Max(50, (long)Math.Floor(realm.ExpMax * (won ? 0.08 : 0.02)));

                lock (ch.InventoryLock)
                {
                    ch.Stones += ltReward;
                    ch.Exp += tuViGain;
                    ItemHandler.AddBagItem(ch, "chien_huan", chReward);
                    var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                    if (won && (ch.SaveData.Value<int?>("stage") ?? 0) == 31 && flags.Value<bool?>("ha_hoang_cuu_bao") != true)
                        flags["ha_hoang_cuu_bao"] = true;
                    QuestHandler.TryAutoAdvance(ch);
                    ch.Dirty = true;
                }

                CharacterDB.Update(ch);
                ch.CharacterHandler.PushState("lamlang_ket");
                ch.CharacterHandler.SendMessage(LamLangMsg(new
                {
                    k = "ket",
                    kq = won ? "thang" : "thua",
                    lyDo,
                    daNhan = false,
                    thuong = new { linhThach = ltReward, chienHuan = chReward, tuVi = tuViGain, congHien },
                    buff = won ? new { exp = 0.05, drop = 0.01, gio = 24 } : null,
                    serverNow = nowMs
                }));
            }
            BroadcastState(zone, nowMs);
        }

        private static void PushState(CharModel ch, long nowMs)
        {
            LamLangRun run;
            lock (RunLock) { run = _activeRun; }
            if (run == null) return;

            var zone = MapManager.Gi().GetMap(MapId)?.GetZone(run.ZoneId);
            object bossObj = null;
            if (zone != null && run.BossSpawned)
            {
                lock (zone.Monsters)
                {
                    var b = zone.Monsters.FirstOrDefault(m => m.Id == "ll_ta_soai");
                    if (b != null)
                        bossObj = new { hp = b.Hp, hpMax = b.HpMax, dead = b.Dead, suyYeuDen = 0L, cucHan = b.HpMax > 0 && b.Hp * 10 <= b.HpMax * 3 };
                }
            }

            run.Oaths.TryGetValue(ch.Uid, out var oath);
            int intactPillars;
            object[] laoArr;
            object[] truArr;
            lock (RunLock)
            {
                intactPillars = run.Pillars.Count(p => !p.Vo);
                laoArr = run.Cages.Select(c => (object)new { id = c.Id, tt = c.Status, het = c.HuyetTeAtMs }).ToArray();
                truArr = run.Pillars.Select(p => (object)new { id = p.Id, vo = p.Vo }).ToArray();
            }
            double giap = intactPillars >= 2 ? 0.80 : intactPillars == 1 ? 0.50 : 0.0;

            ch.CharacterHandler.SendMessage(LamLangMsg(new
            {
                k = "state",
                trongBiCanh = IsLamLangMap(ch.MapId),
                runId = run.RunId,
                gd = run.Stage,
                ketQua = run.KetQua,
                moLuc = run.MoLucForClient,
                bossLuc = run.BossLatestAtMs,
                hetLuc = run.EndsAtMs,
                dongLuc = run.CloseAtMs,
                menh = run.Menh,
                the = oath ?? "",
                lao = laoArr,
                tru = truArr,
                tuyen1 = run.Tuyen1Done,
                tuyen2 = run.Tuyen2Done,
                giap,
                khang = 0.0,
                bongTan = 0,
                boss = bossObj,
                serverNow = nowMs
            }));
        }

        private static void BroadcastState(Zone zone, long nowMs)
        {
            foreach (var ch in zone.Characters.Values)
                PushState(ch, nowMs);
        }

        private static int CountBagItem(CharModel ch, string itemId)
        {
            lock (ch.InventoryLock)
            {
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                return ItemHandler.GetBagCount(bag, itemId);
            }
        }
    }
}
