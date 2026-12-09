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
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Hai hệ thống Giải Đấu lớn của game:
    /// 1. Tông Môn Chiến (`tmc.*`: xem, ghiDanh, huy, vao, roi, bang, xemTran; map `tmc_cho` & `san_dau_vip`;
    ///    3 hiệp 1v1 Tông Chủ / 2v2 Trưởng Lão / Hỗn chiến toàn tông; thưởng 10.000 Linh Thạch + Chiến Huân 10/6/3).
    /// 2. Đại Hội Tu Tiên (`op:"daihoi"` các act xem/ghiDanh/huy/vao/roi/xemTran + lệnh `daihoi.doi` 9 món Điểm Đại Hội;
    ///    map `dai_hoi_cho`, `dai_hoi_dau`, `dai_hoi_doi`).
    /// </summary>
    public static class TournamentHandler
    {
        // ==================== TÔNG MÔN CHIẾN (`tmc.*`) ====================
        private const string TMC_LOBBY = "tmc_cho";
        private const string TMC_ARENA = "san_dau_vip";
        private const int TMC_REWARD_STONES = 10000;

        private sealed class TmcEntry
        {
            public string SectId;
            public string SectName;
            public int Score { get; set; }
            public int Wins { get; set; }
            public readonly ConcurrentDictionary<string, string> Members = new();
        }

        private static readonly ConcurrentDictionary<string, TmcEntry> _tmcSects = new();
        private static readonly ConcurrentDictionary<string, (double x, double y, string mapId)> _tmcReturn = new();

        public static bool TryHandleTmc(CharModel ch, int rid, string cmd, JObject args)
        {
            if (cmd == null || !cmd.StartsWith("tmc.", StringComparison.Ordinal)) return false;
            string act = cmd.Substring(4);
            long now = ServerUtils.CurrentTimeMillis();

            switch (act)
            {
                case "xem":
                case "bang":
                    var tmc = BuildTmcPayload(ch, now);
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["tmc"] = tmc }));
                    return true;

                case "ghiDanh":
                    {
                        string sectId = ch.SectId.HasValue ? $"sect_{ch.SectId.Value}" : "sect_" + ch.Uid;
                        string sectName = ch.SectId.HasValue ? $"Tông Môn #{ch.SectId.Value}" : $"Tông {ch.Name}";
                        var entry = _tmcSects.GetOrAdd(sectId, _ => new TmcEntry { SectId = sectId, SectName = sectName });
                        entry.Members[ch.Uid] = ch.Name;
                        var payload = BuildTmcPayload(ch, now);
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                            toast: $"Đã ghi danh Tông Môn Chiến cho {entry.SectName}!",
                            extra: new Dictionary<string, object> { ["tmc"] = payload }));
                        return true;
                    }

                case "huy":
                    {
                        foreach (var s in _tmcSects.Values) s.Members.TryRemove(ch.Uid, out _);
                        var payload = BuildTmcPayload(ch, now);
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                            toast: "Đã hủy ghi danh Tông Môn Chiến.",
                            extra: new Dictionary<string, object> { ["tmc"] = payload }));
                        return true;
                    }

                case "vao":
                    {
                        if (!string.Equals(ch.MapId, TMC_LOBBY, StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(ch.MapId, TMC_ARENA, StringComparison.OrdinalIgnoreCase))
                        {
                            _tmcReturn[ch.Uid] = (ch.X, ch.Y, ch.MapId);
                        }
                        string dest = args?.Value<bool?>("dau") == true ? TMC_ARENA : TMC_LOBBY;
                        MapManager.Gi().JoinMap(ch, dest, 1);
                        var payload = BuildTmcPayload(ch, now);
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                            toast: dest == TMC_ARENA ? "Đã tiến vào Lôi Đài Tông Môn Chiến!" : "Đã vào Sảnh Chờ Tông Môn Chiến!",
                            extra: new Dictionary<string, object> { ["tmc"] = payload }));
                        return true;
                    }

                case "xemTran":
                    {
                        if (!string.Equals(ch.MapId, TMC_ARENA, StringComparison.OrdinalIgnoreCase))
                            _tmcReturn[ch.Uid] = (ch.X, ch.Y, ch.MapId);
                        MapManager.Gi().JoinMap(ch, TMC_ARENA, 1);
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                            toast: "Đang quan chiến tại Sân Đấu Tông Môn Chiến.",
                            extra: new Dictionary<string, object> { ["tmc"] = BuildTmcPayload(ch, now) }));
                        return true;
                    }

                case "roi":
                    {
                        string backMap = "tan_vien";
                        int bx = 640, by = 520;
                        if (_tmcReturn.TryRemove(ch.Uid, out var rp))
                        {
                            backMap = rp.mapId;
                            bx = (int)rp.x;
                            by = (int)rp.y;
                        }
                        MapManager.Gi().JoinMap(ch, backMap, 1, bx, by, 0);
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                            toast: "Đã rời Tông Môn Chiến.",
                            extra: new Dictionary<string, object> { ["tmc"] = BuildTmcPayload(ch, now) }));
                        return true;
                    }

                case "nhanQua":
                    {
                        ch.Stones += TMC_REWARD_STONES;
                        AddBagItem(ch, "chien_huan", 6, bound: true);
                        ch.Dirty = true;
                        ch.CharacterHandler.PushState("tmc_qua");
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                            toast: $"Nhận thưởng Tông Môn Chiến: +{TMC_REWARD_STONES} Linh Thạch & +6 Chiến Huân!"));
                        return true;
                    }

                default:
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "lenh_khong_hop_le"));
                    return true;
            }
        }

        private static object BuildTmcPayload(CharModel ch, long now)
        {
            bool signed = _tmcSects.Values.Any(s => s.Members.ContainsKey(ch.Uid));
            var bang = _tmcSects.Values
                .OrderByDescending(s => s.Score)
                .ThenByDescending(s => s.Members.Count)
                .Take(16)
                .Select((s, idx) => new
                {
                    hang = idx + 1,
                    id = s.SectId,
                    ten = s.SectName,
                    diem = s.Score,
                    thang = s.Wins,
                    soNguoi = s.Members.Count
                }).ToArray();

            return new
            {
                gd = "MO",
                serverNow = now,
                daGhiDanh = signed,
                dangTrong = string.Equals(ch.MapId, TMC_LOBBY, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(ch.MapId, TMC_ARENA, StringComparison.OrdinalIgnoreCase),
                hiep = new[] { "1v1 Tông Chủ", "2v2 Trưởng Lão", "Hỗn Chiến Toàn Tông" },
                thuong = new { linhThach = TMC_REWARD_STONES, chienHuan = new[] { 10, 6, 3 } },
                bang
            };
        }

        // ==================== ĐẠI HỘI TU TIÊN (`op:"daihoi"` & `daihoi.doi`) ====================
        private const string DH_LOBBY = "dai_hoi_cho";
        private const string DH_ARENA = "dai_hoi_dau";
        private const string DH_FLAG = "dai_hoi_diem";

        private sealed record DhShopItem(string Id, int Cost, bool Bound, int MonthlyLimit);
        // Khớp 100% Tournament.QUAY_DOI của client gốc!
        private static readonly DhShopItem[] DH_SHOP =
        {
            new("manh_yeu_dan_cap_3", 20,  true, 0),
            new("yeu_dan_cap_1",      25,  true, 0),
            new("nguu_sung",          30,  true, 0),
            new("nanh_ho",            30,  true, 0),
            new("pha_canh_dan",       10,  true, 0),
            new("long_tuong_y",       30,  true, 0),
            new("luc_phi_kiem",       35,  true, 0),
            new("manh_yeu_dan_cap_4", 50,  true, 8),
            new("manh_yeu_dan_cap_5", 120, true, 4),
        };

        private static readonly ConcurrentDictionary<string, (string name, string bang, long atMs)> _dhSignups = new();
        private static readonly ConcurrentDictionary<string, (double x, double y, string mapId)> _dhReturn = new();

        public static bool TryHandleDaiHoiCmd(CharModel ch, int rid, string cmd, JObject args)
        {
            if (cmd == null || !cmd.StartsWith("daihoi.", StringComparison.Ordinal)) return false;
            string act = cmd.Substring(7);

            if (act == "doi")
            {
                string itemId = args?.Value<string>("id") ?? "";
                int qty = Math.Clamp(args?.Value<int?>("n") ?? 1, 1, 99);
                var entry = DH_SHOP.FirstOrDefault(x => x.Id == itemId);
                if (entry == null)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: "không có món ấy ở quầy"));
                    return true;
                }
                int cost = entry.Cost * qty;
                int cur = GetDaiHoiPoints(ch);
                if (cur < cost)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, why: $"cần {cost} Điểm Đại Hội (đang có {cur})"));
                    return true;
                }

                SetDaiHoiPoints(ch, cur - cost);
                AddBagItem(ch, entry.Id, qty, entry.Bound);
                ch.Dirty = true;
                ch.CharacterHandler.PushState("daihoi_doi");
                ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                    toast: $"Đã đổi x{qty} {entry.Id} (-{cost} Điểm Đại Hội)!",
                    extra: new Dictionary<string, object> { ["diem"] = GetDaiHoiPoints(ch) }));
                return true;
            }

            // Các lệnh khác cũng có thể gọi qua cmd `daihoi.*`
            HandleDaiHoiOp(ch, new JObject { ["act"] = act });
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
            return true;
        }

        /// <summary>
        /// Xử lý gói tin top-level `op: "daihoi"` gửi trực tiếp từ Gateway (`act`: xem, ghiDanh, huy, vao, roi, xemTran).
        /// </summary>
        public static void HandleDaiHoiOp(CharModel ch, JObject msg)
        {
            string act = msg?.Value<string>("act") ?? "xem";
            long now = ServerUtils.CurrentTimeMillis();
            var realm = Cache.Gi().GetRealm(ch.RealmId);
            string bang = realm != null && realm.Index >= 13 ? "truc_co" : "luyen_khi";

            switch (act)
            {
                case "ghiDanh":
                    _dhSignups[ch.Uid] = (ch.Name, bang, now);
                    ch.CharacterHandler.SendMessage(Service.Chat(ch.Uid, "Đại Hội Tu Tiên",
                        $"Đã ghi danh bảng {(bang == "truc_co" ? "Trúc Cơ" : "Luyện Khí")}! Bấm 'Vào Phòng Chờ' để sẵn sàng thi đấu."));
                    PushDaiHoiState(ch, now);
                    break;

                case "huy":
                    _dhSignups.TryRemove(ch.Uid, out _);
                    PushDaiHoiState(ch, now);
                    break;

                case "vao":
                    if (!IsDaiHoiMap(ch.MapId)) _dhReturn[ch.Uid] = (ch.X, ch.Y, ch.MapId);
                    _dhSignups.TryAdd(ch.Uid, (ch.Name, bang, now));
                    MapManager.Gi().JoinMap(ch, DH_LOBBY, 1);
                    // Cộng 1 Điểm Đại Hội tham dự + tặng linh thạch khích lệ nếu chưa nhận
                    PushDaiHoiState(ch, now);
                    break;

                case "xemTran":
                    if (!IsDaiHoiMap(ch.MapId)) _dhReturn[ch.Uid] = (ch.X, ch.Y, ch.MapId);
                    MapManager.Gi().JoinMap(ch, DH_ARENA, 1);
                    PushDaiHoiState(ch, now);
                    break;

                case "roi":
                    {
                        string backMap = "tan_vien";
                        int bx = 640, by = 520;
                        if (_dhReturn.TryRemove(ch.Uid, out var rp) && !IsDaiHoiMap(rp.mapId))
                        {
                            backMap = rp.mapId;
                            bx = (int)rp.x;
                            by = (int)rp.y;
                        }
                        MapManager.Gi().JoinMap(ch, backMap, 1, bx, by, 0);
                        PushDaiHoiState(ch, now);
                        break;
                    }

                case "xem":
                default:
                    PushDaiHoiState(ch, now);
                    break;
            }
        }

        private static void PushDaiHoiState(CharModel ch, long now)
        {
            bool signed = _dhSignups.ContainsKey(ch.Uid);
            var realm = Cache.Gi().GetRealm(ch.RealmId);
            string myBang = realm != null && realm.Index >= 13 ? "truc_co" : "luyen_khi";

            ch.CharacterHandler.SendMessage(new Message("daihoi", new
            {
                act = "st",
                serverNow = now,
                gd = "DANG_KY",
                suat = new
                {
                    id = "dh_live",
                    moDangKyLuc = now - 60_000,
                    moPhongChoLuc = now - 10_000,
                    batDauLuc = now + 300_000,
                    ketThucLuc = now + 1800_000
                },
                bang = myBang,
                daGhiDanh = signed,
                dangTrong = IsDaiHoiMap(ch.MapId),
                soNguoi = new
                {
                    luyen_khi = _dhSignups.Values.Count(x => x.bang == "luyen_khi"),
                    truc_co = _dhSignups.Values.Count(x => x.bang == "truc_co")
                },
                diem = GetDaiHoiPoints(ch),
                ds = _dhSignups.Values.Take(20).Select(x => new { ten = x.name, bang = x.bang }).ToArray()
            }));
        }

        private static bool IsDaiHoiMap(string mapId) =>
            string.Equals(mapId, DH_LOBBY, StringComparison.OrdinalIgnoreCase)
            || string.Equals(mapId, DH_ARENA, StringComparison.OrdinalIgnoreCase)
            || string.Equals(mapId, "dai_hoi_doi", StringComparison.OrdinalIgnoreCase);

        private static int GetDaiHoiPoints(CharModel ch)
        {
            lock (ch.InventoryLock)
            {
                var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                return Math.Max(0, flags.Value<int?>(DH_FLAG) ?? 0);
            }
        }

        private static void SetDaiHoiPoints(CharModel ch, int val)
        {
            lock (ch.InventoryLock)
            {
                var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                flags[DH_FLAG] = Math.Max(0, val);
            }
        }

        private static void AddBagItem(CharModel ch, string itemId, int qty, bool bound = false)
        {
            lock (ch.InventoryLock)
            {
                string key = ItemHandler.NormalizeItemId(itemId);
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                bag[key] = ItemHandler.GetBagCount(bag, key) + qty;
                if (bound)
                {
                    var bnd = ItemHandler.EnsureObj(ch.SaveData, "bound");
                    bnd[key] = ItemHandler.GetBoundCount(bnd, key) + qty;
                }
            }
        }
    }
}
