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
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Toàn bộ hệ thống Hắc Thị (`hacthi.*`) và Đấu Giá Thế Giới (`daugia.*`) chuẩn theo `HacThi`, `HacThiUI` & `DauGiaUI`:
    /// - Chuỗi nhập môn Hắc Thị (Lão Ăn Mày Gù -> 3 mảnh ám hiệu -> Quỷ Diện -> Chuyến đầu 5 Yêu Đan -> Quỷ Nha Lão Nhân)
    /// - Tay Nải hàng lậu (6 loại / tối đa 40 món), đóng gói (`hacthi.dongGoi`), gỡ hàng (`hacthi.goRa`), bán/giao (`hacthi.ban`, `hacthi.giaoChuyen`)
    /// - Quy đổi Hắc Phiếu (80% Hắc Phiếu + 20% LT, trần 600 phiếu/ngày), 4 bậc Hắc Danh, 11 món Quầy Đổi (`hacthi.doi`)
    /// - Nhiệm vụ Khám Chợ Chấp Pháp / Tố Giác (`hacthi.giaoSo`) & Đấu Giá Thế Giới luân phiên (`daugia.xem`, `daugia.tra`, `daugia.nhan`).
    /// </summary>
    public static class HacThiHandler
    {
        private const int TayNaiMaxTypes = 6;
        private const int TayNaiMaxItems = 40;
        private const int DailyPhieuCap = 600;
        private const long VnOffsetMs = 7L * 3600L * 1000L;
        private const long DayMs = 24L * 3600L * 1000L;

        private sealed class ThuMuaDef
        {
            public string Id;
            public int BaseLtValue;
            public int ReqBac;
            public int DailyQuota;
        }

        private sealed class DoiDef
        {
            public string Ma;
            public string ItemId;
            public int Qty;
            public int PricePhieu;
            public int ReqBac;
            public bool Bound;
            public bool OneTime;
        }

        private static readonly Dictionary<string, ThuMuaDef> ThuMua = new Dictionary<string, ThuMuaDef>(StringComparer.OrdinalIgnoreCase)
        {
            ["linh_ngu"] = new ThuMuaDef { Id = "linh_ngu", BaseLtValue = 40, ReqBac = 1, DailyQuota = 150 },
            ["linh_ke_can"] = new ThuMuaDef { Id = "linh_ke_can", BaseLtValue = 60, ReqBac = 1, DailyQuota = 120 },
            ["tran_than_thach"] = new ThuMuaDef { Id = "tran_than_thach", BaseLtValue = 120, ReqBac = 1, DailyQuota = 80 },
            ["co_bich_moc"] = new ThuMuaDef { Id = "co_bich_moc", BaseLtValue = 80, ReqBac = 1, DailyQuota = 100 },
            ["pha_canh_dan"] = new ThuMuaDef { Id = "pha_canh_dan", BaseLtValue = 300, ReqBac = 1, DailyQuota = 40 },
            ["ngu_hanh_thao"] = new ThuMuaDef { Id = "ngu_hanh_thao", BaseLtValue = 100, ReqBac = 1, DailyQuota = 100 },
            ["nguu_sung"] = new ThuMuaDef { Id = "nguu_sung", BaseLtValue = 150, ReqBac = 1, DailyQuota = 80 },
            ["nanh_ho"] = new ThuMuaDef { Id = "nanh_ho", BaseLtValue = 150, ReqBac = 1, DailyQuota = 80 },
            ["yeu_dan_cap_1"] = new ThuMuaDef { Id = "yeu_dan_cap_1", BaseLtValue = 100, ReqBac = 1, DailyQuota = 120 }
        };

        private static readonly object QuotaLock = new object();
        private static int _quotaDayIndex = -1;
        private static readonly Dictionary<string, int> _dailyBoughtByItem = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private static int GetRemainingItemQuota(string itemId, long nowMs)
        {
            if (!ThuMua.TryGetValue(itemId, out var def)) return 0;
            int day = GetVnDayIndex(nowMs);
            lock (QuotaLock)
            {
                if (_quotaDayIndex != day)
                {
                    _quotaDayIndex = day;
                    _dailyBoughtByItem.Clear();
                }
                int used = _dailyBoughtByItem.TryGetValue(def.Id, out var u) ? u : 0;
                return Math.Max(0, def.DailyQuota - used);
            }
        }

        private static bool TryConsumeItemQuota(string itemId, int qty, long nowMs, out int remainingAfter)
        {
            remainingAfter = 0;
            if (!ThuMua.TryGetValue(itemId, out var def)) return false;
            int day = GetVnDayIndex(nowMs);
            lock (QuotaLock)
            {
                if (_quotaDayIndex != day)
                {
                    _quotaDayIndex = day;
                    _dailyBoughtByItem.Clear();
                }
                int used = _dailyBoughtByItem.TryGetValue(def.Id, out var u) ? u : 0;
                int rem = Math.Max(0, def.DailyQuota - used);
                if (qty > rem)
                {
                    remainingAfter = rem;
                    return false;
                }
                _dailyBoughtByItem[def.Id] = used + qty;
                remainingAfter = Math.Max(0, def.DailyQuota - (used + qty));
                return true;
            }
        }

        private static readonly Dictionary<string, DoiDef> QuayDoi = new Dictionary<string, DoiDef>(StringComparer.OrdinalIgnoreCase)
        {
            ["huyet_ngoc_chi"] = new DoiDef { Ma = "huyet_ngoc_chi", ItemId = "huyet_ngoc_chi", Qty = 1, PricePhieu = 200, ReqBac = 1 },
            ["bao_menh_phu"] = new DoiDef { Ma = "bao_menh_phu", ItemId = "bao_menh_phu", Qty = 1, PricePhieu = 80, ReqBac = 1 },
            ["phu_kim_o"] = new DoiDef { Ma = "phu_kim_o", ItemId = "phu_kim_o", Qty = 1, PricePhieu = 45, ReqBac = 1 },
            ["luc_tinh_thach"] = new DoiDef { Ma = "luc_tinh_thach", ItemId = "luc_tinh_thach", Qty = 1, PricePhieu = 40, ReqBac = 1 },
            ["hat_ngu_hanh"] = new DoiDef { Ma = "hat_ngu_hanh", ItemId = "hat_ngu_hanh_thao", Qty = 1, PricePhieu = 50, ReqBac = 2 },
            ["loan_loi_hoa"] = new DoiDef { Ma = "loan_loi_hoa", ItemId = "tran_ban_loan_loi_hoa", Qty = 1, PricePhieu = 250, ReqBac = 3 },
            ["vay_con_bang"] = new DoiDef { Ma = "vay_con_bang", ItemId = "vc_vay_con_bang", Qty = 1, PricePhieu = 100, ReqBac = 1, Bound = true },
            ["rau_con_bang"] = new DoiDef { Ma = "rau_con_bang", ItemId = "vc_rau_con_bang", Qty = 1, PricePhieu = 200, ReqBac = 1, Bound = true },
            ["phong_song_duc"] = new DoiDef { Ma = "phong_song_duc", ItemId = "phong_song_duc", Qty = 1, PricePhieu = 300, ReqBac = 1, Bound = true },
            ["vay_giao_long"] = new DoiDef { Ma = "vay_giao_long", ItemId = "giao_long_vay", Qty = 1, PricePhieu = 300, ReqBac = 1, Bound = true },
            ["toai_khong_linh_chi"] = new DoiDef { Ma = "toai_khong_linh_chi", ItemId = "toai_khong_linh_chi", Qty = 1, PricePhieu = 200, ReqBac = 1, Bound = true, OneTime = true },
            ["van_hoang_huyet_lan"] = new DoiDef { Ma = "van_hoang_huyet_lan", ItemId = "van_hoang_huyet_lan", Qty = 1, PricePhieu = 150, ReqBac = 1, Bound = true }
        };

        // ============================================================
        // ĐẤU GIÁ THẾ GIỚI (daugia.*) — Phiên luân phiên 30 phút
        // ============================================================
        private sealed class AuctionLot
        {
            public string Ma;
            public string ItemId;
            public int Qty;
            public int StartPrice;
            public int StepPrice;
            public int CurrentPrice;
            public string LeaderUid;
            public string LeaderName;
            public int BidCount;
            public long OpenAtMs;
            public long CloseAtMs;
            public bool Settled;
        }

        private sealed class PendingClaim
        {
            public int Stones;
            public readonly Dictionary<string, int> Items = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }

        private static readonly object AuctionLock = new object();
        private static readonly List<AuctionLot> Lots = new List<AuctionLot>();
        private static readonly ConcurrentDictionary<string, PendingClaim> Claims = new ConcurrentDictionary<string, PendingClaim>();
        private static int _lotSeq = 1;

        private static readonly (string itemId, int qty, int startPrice, int step)[] AuctionCatalog =
        {
            ("huyet_ngoc_chi", 1, 1500, 150),
            ("yeu_dan_cap_3", 1, 2000, 200),
            ("pha_canh_dan", 2, 1200, 100),
            ("vc_can_ngoc", 1, 1800, 150),
            ("linh_noan", 1, 2500, 250),
            ("hoa_hinh_thach", 5, 1600, 150),
            ("phu_kim_long", 2, 1400, 100),
            ("tay_niem_phu", 1, 2200, 200)
        };

        private static void EnsureAuctionLots(long nowMs)
        {
            lock (AuctionLock)
            {
                // Chốt các phiên đã hết giờ
                foreach (var lot in Lots.Where(l => !l.Settled && nowMs >= l.CloseAtMs))
                {
                    lot.Settled = true;
                    if (!string.IsNullOrEmpty(lot.LeaderUid))
                    {
                        var claim = Claims.GetOrAdd(lot.LeaderUid, _ => new PendingClaim());
                        lock (claim)
                        {
                            claim.Items[lot.ItemId] = (claim.Items.TryGetValue(lot.ItemId, out var c) ? c : 0) + lot.Qty;
                        }
                    }
                }
                Lots.RemoveAll(l => l.Settled && nowMs >= l.CloseAtMs + 60_000);

                // Luôn duy trì 3 phiên đấu giá đang mở
                while (Lots.Count(l => !l.Settled) < 3)
                {
                    var pick = AuctionCatalog[ServerUtils.RandomNumber(0, AuctionCatalog.Length)];
                    int seq = System.Threading.Interlocked.Increment(ref _lotSeq);
                    Lots.Add(new AuctionLot
                    {
                        Ma = $"dg_{seq}",
                        ItemId = pick.itemId,
                        Qty = pick.qty,
                        StartPrice = pick.startPrice,
                        StepPrice = pick.step,
                        CurrentPrice = 0,
                        LeaderUid = null,
                        LeaderName = null,
                        BidCount = 0,
                        OpenAtMs = nowMs,
                        CloseAtMs = nowMs + 30 * 60_000L,
                        Settled = false
                    });
                }
            }
        }

        private static JObject EnsureHacThiStore(CharModel ch)
        {
            var ht = ch.SaveData["hacThi"] as JObject;
            if (ht == null)
            {
                ht = new JObject
                {
                    ["tayNai"] = new JObject(),
                    ["tayNaiKhoa"] = new JObject(),
                    ["danh"] = 0,
                    ["phieuNgay"] = new JObject { ["ngay"] = 0, ["n"] = 0 },
                    ["cuopNgay"] = new JObject { ["ngay"] = 0, ["n"] = 0 },
                    ["congNgay"] = new JObject { ["ngay"] = 0, ["mon"] = new JObject() },
                    ["giamDen"] = 0,
                    ["phatTu"] = 0,
                    ["an"] = 0,
                    ["soChuyen"] = 0,
                    ["ho"] = new JObject(),
                    ["le"] = 0,
                    ["daDoi"] = new JObject()
                };
                ch.SaveData["hacThi"] = ht;
            }
            if (ht["tayNai"] is not JObject) ht["tayNai"] = new JObject();
            if (ht["tayNaiKhoa"] is not JObject) ht["tayNaiKhoa"] = new JObject();
            if (ht["daDoi"] is not JObject) ht["daDoi"] = new JObject();
            if (ht["phieuNgay"] is not JObject) ht["phieuNgay"] = new JObject { ["ngay"] = 0, ["n"] = 0 };
            return ht;
        }

        private static int GetBacDanh(JObject ht)
        {
            double danh = ht.Value<double?>("danh") ?? 0;
            if (danh >= 1500) return 3;
            if (danh >= 500) return 2;
            if (danh >= 100) return 1;
            return 0;
        }

        private static string GetTenBac(int bac) => bac switch
        {
            >= 3 => "Tâm Phúc",
            2 => "Người Nhà",
            1 => "Khách Quen",
            _ => "Mặt Lạ"
        };

        private static int? GetMocKe(int bac) => bac switch
        {
            0 => 100,
            1 => 500,
            2 => 1500,
            _ => null
        };

        /// <summary>
        /// Tạo payload chuẩn 100% theo `HacThiUI` (Hắc Thị Tam Giới — Quỷ Nha Lão Nhân):
        /// gồm `bac`, `tenBac`, `danh`, `mocKe`, `phieu`, `phieuNgay`, `tranNgay`, `tayNai`, `bang` (`id`, `gia`, `bac`, `khoa`, `con`, `co`).
        /// </summary>
        private static Dictionary<string, object> BuildShopSnapshot(CharModel ch, JObject ht, long nowMs)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            if (flags.Value<bool?>("giao_chuyen_dau") == true && (ht.Value<double?>("danh") ?? 0) < 100)
                ht["danh"] = 100;

            int bac = GetBacDanh(ht);
            double danh = Math.Round(ht.Value<double?>("danh") ?? 0, 2);
            int phieu = CountBagItem(ch, "hac_phieu");
            int today = GetVnDayIndex(nowMs);
            var pn = (JObject)ht["phieuNgay"];
            double usedToday = (pn.Value<int?>("ngay") ?? 0) == today ? Math.Round(pn.Value<double?>("n") ?? 0, 2) : 0;
            var tayNai = (JObject)ht["tayNai"];

            var bang = ThuMua.Values.Select(t => new
            {
                id = t.Id,
                gia = t.BaseLtValue,
                bac = t.ReqBac,
                khoa = bac < t.ReqBac,
                con = GetRemainingItemQuota(t.Id, nowMs),
                co = tayNai.Value<int?>(t.Id) ?? 0
            }).ToArray();

            object choObj = null;
            if (Claims.TryGetValue(ch.Uid, out var claim))
            {
                lock (claim)
                {
                    if (claim.Stones > 0 || claim.Items.Count > 0)
                    {
                        choObj = new
                        {
                            phieu = 0,
                            stones = claim.Stones,
                            items = claim.Items.Select(kv => new { id = kv.Key, qty = kv.Value }).ToArray()
                        };
                    }
                }
            }

            return new Dictionary<string, object>
            {
                ["ht"] = ht,
                ["bac"] = bac,
                ["tenBac"] = GetTenBac(bac),
                ["danh"] = danh,
                ["mocKe"] = GetMocKe(bac),
                ["phieu"] = phieu,
                ["phieuNgay"] = usedToday,
                ["tranNgay"] = DailyPhieuCap,
                ["tayNai"] = tayNai,
                ["bang"] = bang,
                ["kham"] = null,
                ["cho"] = choObj,
                ["bayGio"] = nowMs
            };
        }

        private static int GetVnDayIndex(long nowMs) => (int)((nowMs + VnOffsetMs) / DayMs);

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            long nowMs = ServerUtils.CurrentTimeMillis();
            if (cmd.StartsWith("daugia.", StringComparison.OrdinalIgnoreCase))
                return HandleDauGia(ch, rid, cmd, args, nowMs);
            if (cmd.StartsWith("hacthi.", StringComparison.OrdinalIgnoreCase))
                return HandleHacThi(ch, rid, cmd, args, nowMs);
            return false;
        }

        private static bool HandleHacThi(CharModel ch, int rid, string cmd, JObject args, long nowMs)
        {
            var h = ch.CharacterHandler;
            var ht = EnsureHacThiStore(ch);
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");

            switch (cmd)
            {
                case "hacthi.xem":
                case "hacthi.tayNai":
                    {
                        h.SendMessage(Service.Ack(rid, true, extra: BuildShopSnapshot(ch, ht, nowMs)));
                        return true;
                    }

                case "hacthi.noi":
                    {
                        string buoc = (args.Value<string>("buoc") ?? "").Trim();
                        if (!string.IsNullOrEmpty(buoc)) flags[buoc] = true;
                        // Khớp chính xác HacThi.CO.GAP_AN_MAY = "gap_an_may_gu" trên client!
                        if (buoc == "gap_an_may" || buoc == "gap_an_may_gu")
                        {
                            flags["gap_an_may"] = true;
                            flags["gap_an_may_gu"] = true;
                            flags["hoi_trung_ky"] = true;
                        }
                        if (buoc == "hoi_hang_tran") flags["hoi_hang_tran_dan"] = true;
                        if (buoc == "nhan_so_sach")
                        {
                            if (CountBagItem(ch, "so_sach_quy_nha") < 1)
                                AddBagItem(ch, "so_sach_quy_nha", 1, bound: true);
                        }
                        QuestHandler.TryAutoAdvance(ch);
                        ch.Dirty = true;
                        CharacterDB.Update(ch);
                        h.PushState("hacthi_noi");
                        string noiToast = (buoc == "gap_an_may" || buoc == "gap_an_may_gu")
                            ? "Đã nhận việc từ Lão Ăn Mày Gù — hãy hạ 3 Hắc Y Tà Tu ở Rừng Mãng Xà, Đầm Lầy và Bãi Đá Hang Gió!"
                            : "Đã ghi nhớ tin tức Hắc Thị.";
                        h.SendMessage(Service.Ack(rid, true, toast: noiToast));
                        return true;
                    }

                case "hacthi.amHieu":
                    {
                        string[] pieces = { "manh_giay_am_hieu_1", "manh_giay_am_hieu_2", "manh_giay_am_hieu_3" };
                        bool hasAllPieces = pieces.All(p => CountBagItem(ch, p) >= 1);
                        if (!hasAllPieces && ch.Player?.IsAdmin != true)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Cần đủ 3 mảnh giấy ám hiệu (Thượng, Trung, Hạ)."));
                            return true;
                        }
                        foreach (var p in pieces) RemoveBagItem(ch, p, 1);

                        flags["gap_an_may"] = true;
                        flags["gap_an_may_gu"] = true;
                        flags["doc_am_hieu"] = true;
                        if (CountBagItem(ch, "quy_dien") < 1)
                            AddBagItem(ch, "quy_dien", 1, bound: true);
                        QuestHandler.TryAutoAdvance(ch);
                        ch.Dirty = true;
                        CharacterDB.Update(ch);
                        h.PushState("hacthi_amhieu");
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã đọc ám hiệu và nhận Quỷ Diện — cửa Hắc Thị đã mở!"));
                        return true;
                    }

                case "hacthi.dongGoi":
                    {
                        string itemId = ItemHandler.NormalizeItemId(args.Value<string>("itemId") ?? "");
                        int qty = args.Value<int?>("qty") ?? 1;
                        if (string.IsNullOrEmpty(itemId) || qty < 1 || qty > TayNaiMaxItems)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Số lượng không hợp lệ."));
                            return true;
                        }
                        if (ch.MapId == "hac_phong_linh" || ch.MapId == "hac_thi" || ch.MapId == "tam_canh")
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Chỉ đóng hàng vào Tay Nải ở ngoài đèo."));
                            return true;
                        }
                        var tayNai = (JObject)ht["tayNai"];
                        int curTotal = tayNai.Properties().Sum(p => p.Value.Value<int?>() ?? 0);
                        int curTypes = tayNai.Properties().Count(p => (p.Value.Value<int?>() ?? 0) > 0);
                        int curItem = tayNai.Value<int?>(itemId) ?? 0;
                        if (curItem == 0 && curTypes >= TayNaiMaxTypes)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: $"Tay nải chỉ chứa tối đa {TayNaiMaxTypes} loại hàng."));
                            return true;
                        }
                        if (curTotal + qty > TayNaiMaxItems)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: $"Tay nải chỉ còn chỗ cho {Math.Max(0, TayNaiMaxItems - curTotal)} món."));
                            return true;
                        }
                        if (!RemoveBagItem(ch, itemId, qty))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không có đủ món này trong túi."));
                            return true;
                        }
                        tayNai[itemId] = curItem + qty;
                        ch.Dirty = true;
                        CharacterDB.Update(ch);
                        h.PushState("hacthi_donggoi");
                        h.SendMessage(Service.Ack(rid, true, toast: $"Đã đóng ×{qty} vào Tay Nải.", extra: BuildShopSnapshot(ch, ht, nowMs)));
                        return true;
                    }

                case "hacthi.goRa":
                    {
                        string itemId = ItemHandler.NormalizeItemId(args.Value<string>("itemId") ?? "");
                        int qty = args.Value<int?>("qty") ?? 1;
                        if (ch.MapId == "hac_phong_linh" || ch.MapId == "hac_thi" || ch.MapId == "tam_canh")
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không thể gỡ hàng trong đèo hay trong chợ."));
                            return true;
                        }
                        var tayNai = (JObject)ht["tayNai"];
                        int cur = tayNai.Value<int?>(itemId) ?? 0;
                        if (qty < 1 || cur < qty)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Trong Tay Nải không có đủ món này."));
                            return true;
                        }
                        if (cur == qty) tayNai.Remove(itemId);
                        else tayNai[itemId] = cur - qty;
                        AddBagItem(ch, itemId, qty, bound: false);
                        ch.Dirty = true;
                        CharacterDB.Update(ch);
                        h.PushState("hacthi_gora");
                        h.SendMessage(Service.Ack(rid, true, toast: $"Đã gỡ ×{qty} về túi.", extra: BuildShopSnapshot(ch, ht, nowMs)));
                        return true;
                    }

                case "hacthi.giaoChuyen":
                    {
                        var tayNai = (JObject)ht["tayNai"];
                        int cur = tayNai.Value<int?>("yeu_dan_cap_1") ?? 0;
                        if (cur < 5)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Cần 5 Yêu Đan Cấp 1 trong Tay Nải để giao chuyến đầu."));
                            return true;
                        }
                        if (cur == 5) tayNai.Remove("yeu_dan_cap_1");
                        else tayNai["yeu_dan_cap_1"] = cur - 5;

                        flags["giao_chuyen_dau"] = true;
                        ht["danh"] = Math.Max(100, (ht.Value<double?>("danh") ?? 0) + 100);
                        ht["soChuyen"] = (ht.Value<int?>("soChuyen") ?? 0) + 1;
                        AddBagItem(ch, "hac_phieu", 12, bound: false);
                        int curPk = flags.Value<int?>("hac_phuc_kich") ?? 0;
                        QuestHandler.TryAutoAdvance(ch);
                        ch.Dirty = true;
                        CharacterDB.Update(ch);
                        h.PushState("hacthi_giaochuyen");
                        string msgGiao = curPk < 3
                            ? $"Đã giao 5 Yêu Đan Cấp 1 cho Quỷ Nha (+12 Hắc Phiếu, lên Khách Quen)! Bây giờ hãy ra Hắc Phong Lĩnh tiêu diệt 3 Tà Tu Phục Kích ({curPk}/3)."
                            : "Giao chuyến đầu thành công! Nhận +12 Hắc Phiếu & lên Khách Quen.";
                        h.SendMessage(Service.Ack(rid, true, toast: msgGiao, extra: BuildShopSnapshot(ch, ht, nowMs)));
                        return true;
                    }

                case "hacthi.ban":
                case "hacthi.cong":
                    {
                        string itemId = ItemHandler.NormalizeItemId(args.Value<string>("itemId") ?? args.Value<string>("id") ?? "");
                        int qty = Math.Max(1, args.Value<int?>("qty") ?? args.Value<int?>("n") ?? 1);
                        if (!ThuMua.TryGetValue(itemId, out var def))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Quỷ Nha không thu mua món này."));
                            return true;
                        }
                        if (GetBacDanh(ht) < def.ReqBac)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: $"Cần đạt {GetTenBac(def.ReqBac)} (giao chuyến đầu trước) mới bán được món này."));
                            return true;
                        }
                        var tayNai = (JObject)ht["tayNai"];
                        int cur = tayNai.Value<int?>(itemId) ?? 0;
                        if (cur < qty)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Tay Nải không đủ hàng."));
                            return true;
                        }

                        if (cmd == "hacthi.ban" && !TryConsumeItemQuota(itemId, qty, nowMs, out int remQuota))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: remQuota > 0
                                ? $"Quỷ Nha hôm nay chỉ còn nhận tối đa {remQuota} món này."
                                : "Quỷ Nha hôm nay đã nhận đủ món này."));
                            return true;
                        }

                        int today = GetVnDayIndex(nowMs);
                        var pn = (JObject)ht["phieuNgay"];
                        double usedToday = (pn.Value<int?>("ngay") ?? 0) == today ? (pn.Value<double?>("n") ?? 0) : 0;
                        double remaining = Math.Max(0, DailyPhieuCap - usedToday);

                        int totalLtVal = def.BaseLtValue * qty;
                        double rawPhieu = Math.Floor(totalLtVal * 0.8 / 20.0 * 100.0) / 100.0;
                        double grantedPhieu = cmd == "hacthi.cong" ? 0 : Math.Min(remaining, rawPhieu);
                        int ltGain = cmd == "hacthi.cong" ? 0 : (int)Math.Floor(totalLtVal * 0.2);

                        if (cur == qty) tayNai.Remove(itemId);
                        else tayNai[itemId] = cur - qty;

                        // Cộng Hắc Phiếu + phần lẻ
                        int leTotal = (ht.Value<int?>("le") ?? 0) + (int)Math.Round(grantedPhieu * 100.0);
                        int wholePhieu = leTotal / 100;
                        ht["le"] = leTotal % 100;
                        if (wholePhieu > 0) AddBagItem(ch, "hac_phieu", wholePhieu, bound: false);
                        if (ltGain > 0) ch.Stones += ltGain;

                        pn["ngay"] = today;
                        pn["n"] = Math.Round(usedToday + grantedPhieu, 2);
                        ht["danh"] = Math.Round((ht.Value<double?>("danh") ?? 0) + Math.Max(1.0, rawPhieu * 2.0), 2);
                        ht["soChuyen"] = (ht.Value<int?>("soChuyen") ?? 0) + 1;
                        ch.Dirty = true;
                        CharacterDB.Update(ch);
                        h.PushState("hacthi_ban");
                        string banToast = cmd == "hacthi.cong"
                            ? $"Đã cống ×{qty} lấy điểm Hắc Thị!"
                            : $"Bán thành công! +{grantedPhieu:0.##} Hắc Phiếu, +{ltGain} Linh Thạch.";
                        h.SendMessage(Service.Ack(rid, true, toast: banToast, extra: BuildShopSnapshot(ch, ht, nowMs)));
                        return true;
                    }

                case "hacthi.doi":
                    {
                        string ma = (args.Value<string>("ma") ?? "").Trim();
                        if (!QuayDoi.TryGetValue(ma, out var def))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Quầy không có món ấy."));
                            return true;
                        }
                        var daDoi = (JObject)ht["daDoi"];
                        if (def.OneTime && (daDoi.Value<int?>(ma) ?? 0) > 0)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Món này chỉ đổi 1 lần."));
                            return true;
                        }
                        if (GetBacDanh(ht) < def.ReqBac && ch.Player?.IsAdmin != true)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Chưa đủ Hắc Danh để đổi món này."));
                            return true;
                        }
                        if (!RemoveBagItem(ch, "hac_phieu", def.PricePhieu))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: $"Cần {def.PricePhieu} Hắc Phiếu."));
                            return true;
                        }
                        AddBagItem(ch, def.ItemId, def.Qty, bound: def.Bound);
                        if (def.OneTime) daDoi[ma] = 1;
                        if (ma == "huyet_ngoc_chi") flags["doi_huyet_ngoc_chi"] = true;
                        QuestHandler.TryAutoAdvance(ch);
                        ch.Dirty = true;
                        CharacterDB.Update(ch);
                        h.PushState("hacthi_doi");
                        string name = Cache.Gi().Items.TryGetValue(def.ItemId, out var tpl) ? tpl.Name : def.ItemId;
                        h.SendMessage(Service.Ack(rid, true, toast: $"Đã đổi thành công {name} ×{def.Qty}!", extra: BuildShopSnapshot(ch, ht, nowMs)));
                        return true;
                    }

                case "hacthi.giaoSo":
                    {
                        string nhanh = (args.Value<string>("nhanh") ?? "A").Trim().ToUpperInvariant();
                        if (!RemoveBagItem(ch, "so_sach_quy_nha", 1) && ch.Player?.IsAdmin != true)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không có sổ sách Quỷ Nha trong túi."));
                            return true;
                        }
                        flags["gd28_nhanh"] = nhanh;
                        if (nhanh == "B")
                        {
                            ch.Stones += 1500;
                            flags["danh_hieu_thiet_dien"] = true;
                            ht["giamDen"] = nowMs + 60_000; // Giam ngắn 1 phút cho nhẹ nhàng
                            ch.Dirty = true;
                            h.PushState("hacthi_togiac");
                            h.SendMessage(Service.Ack(rid, true, toast: "Tố giác thành công! Nhận +1.500 Linh Thạch & danh hiệu Thiết Diện."));
                        }
                        else
                        {
                            flags["danh_hieu_khong_mat"] = true;
                            ht["danh"] = (ht.Value<double?>("danh") ?? 0) + 150;
                            ch.Dirty = true;
                            h.PushState("hacthi_giaoso");
                            h.SendMessage(Service.Ack(rid, true, toast: "Giao sổ cho Lão Ăn Mày thành công! Nhận danh hiệu Kẻ Không Mặt & +150 Hắc Danh."));
                        }
                        return true;
                    }

                case "hacthi.tamKiep":
                    {
                        TamKiepHandler.HandleStartTamKiep(ch, rid, args);
                        return true;
                    }

                case "hacthi.dauGia":
                case "hacthi.boPhieu":
                case "hacthi.nhan":
                    {
                        if (cmd == "hacthi.boPhieu") flags["bo_phieu_dau_gia"] = true;
                        ch.Dirty = true;
                        h.PushState(cmd.Replace('.', '_'));
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã xử lý lệnh Hắc Thị."));
                        return true;
                    }

                default:
                    return false;
            }
        }

        private static bool HandleDauGia(CharModel ch, int rid, string cmd, JObject args, long nowMs)
        {
            var h = ch.CharacterHandler;
            EnsureAuctionLots(nowMs);

            switch (cmd)
            {
                case "daugia.xem":
                    {
                        object[] phien;
                        lock (AuctionLock)
                        {
                            phien = Lots.Where(l => !l.Settled).Select(l =>
                            {
                                int minBid = l.BidCount == 0 ? l.StartPrice : l.CurrentPrice + l.StepPrice;
                                return (object)new
                                {
                                    ma = l.Ma,
                                    itemId = l.ItemId,
                                    n = l.Qty,
                                    khoa = false,
                                    trangThai = "mo",
                                    giaKhoi = l.StartPrice,
                                    buoc = l.StepPrice,
                                    toiThieu = minBid,
                                    soLan = l.BidCount,
                                    cuaToi = l.LeaderUid == ch.Uid,
                                    moLuc = l.OpenAtMs,
                                    dongLuc = l.CloseAtMs,
                                    dan = l.BidCount > 0 ? new { ten = l.LeaderName, gia = l.CurrentPrice } : null
                                };
                            }).ToArray();
                        }

                        object cho = null;
                        if (Claims.TryGetValue(ch.Uid, out var c))
                        {
                            lock (c)
                            {
                                if (c.Stones > 0 || c.Items.Count > 0)
                                {
                                    cho = new
                                    {
                                        stones = c.Stones,
                                        items = c.Items.Select(kv => new object[] { kv.Key, kv.Value }).ToArray()
                                    };
                                }
                            }
                        }

                        h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
                        {
                            ["bayGio"] = nowMs,
                            ["phien"] = phien,
                            ["cho"] = cho
                        }));
                        return true;
                    }

                case "daugia.tra":
                    {
                        string ma = (args.Value<string>("ma") ?? "").Trim();
                        int bid = args.Value<int?>("gia") ?? 0;

                        lock (AuctionLock)
                        {
                            var lot = Lots.FirstOrDefault(l => l.Ma == ma && !l.Settled);
                            if (lot == null || nowMs >= lot.CloseAtMs)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Phiên đấu giá đã kết thúc."));
                                return true;
                            }
                            int minBid = lot.BidCount == 0 ? lot.StartPrice : lot.CurrentPrice + lot.StepPrice;
                            if (bid < minBid)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: $"Giá tối thiểu là {minBid:N0} Linh Thạch."));
                                return true;
                            }
                            if (lot.LeaderUid == ch.Uid)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Ngươi đang dẫn giá cao nhất phiên này rồi."));
                                return true;
                            }
                            if (ch.Stones < bid)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "Không đủ Linh Thạch."));
                                return true;
                            }

                            // Hoàn tiền cho người giữ giá trước đó vào hộp chờ nhận (`cho`)
                            if (!string.IsNullOrEmpty(lot.LeaderUid) && lot.CurrentPrice > 0)
                            {
                                var prevClaim = Claims.GetOrAdd(lot.LeaderUid, _ => new PendingClaim());
                                lock (prevClaim) { prevClaim.Stones += lot.CurrentPrice; }
                            }

                            ch.Stones -= bid;
                            lot.CurrentPrice = bid;
                            lot.LeaderUid = ch.Uid;
                            lot.LeaderName = ch.Name;
                            lot.BidCount++;
                            // Nếu còn dưới 30s -> tự động gia hạn thêm 30s tránh snipe
                            if (lot.CloseAtMs - nowMs < 30_000) lot.CloseAtMs = nowMs + 30_000;

                            ch.Dirty = true;
                            h.PushState("daugia_tra");
                            var updated = new
                            {
                                ma = lot.Ma,
                                itemId = lot.ItemId,
                                n = lot.Qty,
                                khoa = false,
                                trangThai = "mo",
                                giaKhoi = lot.StartPrice,
                                buoc = lot.StepPrice,
                                toiThieu = lot.CurrentPrice + lot.StepPrice,
                                soLan = lot.BidCount,
                                cuaToi = true,
                                moLuc = lot.OpenAtMs,
                                dongLuc = lot.CloseAtMs,
                                dan = new { ten = lot.LeaderName, gia = lot.CurrentPrice }
                            };
                            h.SendMessage(Service.Ack(rid, true, toast: $"Trả giá {bid:N0} Linh Thạch thành công!", extra: new Dictionary<string, object>
                            {
                                ["phien"] = updated
                            }));
                            return true;
                        }
                    }

                case "daugia.nhan":
                    {
                        if (!Claims.TryGetValue(ch.Uid, out var claim))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không có vật phẩm hay Linh Thạch nào chờ nhận."));
                            return true;
                        }
                        int stones = 0;
                        var items = new List<(string id, int qty)>();
                        lock (claim)
                        {
                            stones = claim.Stones;
                            claim.Stones = 0;
                            foreach (var kv in claim.Items) items.Add((kv.Key, kv.Value));
                            claim.Items.Clear();
                        }
                        if (stones <= 0 && items.Count == 0)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không có gì để nhận."));
                            return true;
                        }
                        if (stones > 0) ch.Stones += stones;
                        foreach (var it in items) AddBagItem(ch, it.id, it.qty, bound: false);
                        ch.Dirty = true;
                        h.PushState("daugia_nhan");
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã nhận toàn bộ vật phẩm & Linh Thạch từ Đấu Giá!"));
                        return true;
                    }

                default:
                    return false;
            }
        }

        private static int CountBagItem(CharModel ch, string itemId)
        {
            lock (ch.InventoryLock)
            {
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                return ItemHandler.GetBagCount(bag, itemId);
            }
        }

        private static void AddBagItem(CharModel ch, string itemId, int qty, bool bound)
        {
            if (qty <= 0) return;
            lock (ch.InventoryLock)
            {
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                string key = ItemHandler.NormalizeItemId(itemId);
                bag[key] = ItemHandler.GetBagCount(bag, key) + qty;
                if (bound)
                {
                    var b = ItemHandler.EnsureObj(ch.SaveData, "bound");
                    b[key] = ItemHandler.GetBoundCount(b, key) + qty;
                }
                ch.Dirty = true;
            }
        }

        private static bool RemoveBagItem(CharModel ch, string itemId, int qty)
        {
            if (qty <= 0) return false;
            lock (ch.InventoryLock)
            {
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                string key = ItemHandler.NormalizeItemId(itemId);
                int cur = ItemHandler.GetBagCount(bag, key);
                if (cur < qty) return false;
                if (cur == qty) bag.Remove(key);
                else bag[key] = cur - qty;
                ch.Dirty = true;
                return true;
            }
        }
    }
}
