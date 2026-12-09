using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.DatabaseManager.Player;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Xử lý toàn bộ hệ thống Linh Căn phía Server:
    /// linhcan.xem, linhcan.chonDau, linhcan.tay, linhcan.boi,
    /// linhcan.tayCan, linhcan.tayChot, linhcan.dinhCan,
    /// linhcan.songMo, linhcan.songDoi, linhcan.honDo.
    /// </summary>
    public static class LinhCanHandler
    {
        private static readonly string[] DsHe =
        {
            "kim", "moc", "thuy", "hoa", "tho", "loi", "bang", "phong", "am", "quang"
        };

        private static readonly string[] NguHanh = { "kim", "moc", "thuy", "hoa", "tho" };

        private static readonly Dictionary<string, string> TenHe = new(StringComparer.OrdinalIgnoreCase)
        {
            ["kim"] = "Kim", ["moc"] = "Mộc", ["thuy"] = "Thủy", ["hoa"] = "Hỏa", ["tho"] = "Thổ",
            ["loi"] = "Lôi", ["bang"] = "Băng", ["phong"] = "Phong", ["am"] = "Ám", ["quang"] = "Quang",
            ["hon"] = "Hỗn Độn"
        };

        private static readonly Dictionary<string, Dictionary<string, double>> BaseStats = new(StringComparer.OrdinalIgnoreCase)
        {
            ["kim"] = new() { ["xuyenGiap"] = 0.042 },
            ["moc"] = new() { ["hpMax"] = 0.014, ["hutHuyet"] = 0.004 },
            ["thuy"] = new() { ["giamHoiChieu"] = 0.024, ["mpMax"] = 0.037 },
            ["hoa"] = new() { ["uyLuc"] = 0.004, ["chayTile"] = 0.006 },
            ["tho"] = new() { ["giamSatThuong"] = 0.008, ["bpMax"] = 0.015 },
            ["loi"] = new() { ["biKich"] = 0.035, ["satThuongBaoKich"] = 0.065 },
            ["bang"] = new() { ["khangKhongChe"] = 0.024, ["lamCham"] = 0.012 },
            ["phong"] = new() { ["tocChay"] = 0.015, ["tocDanh"] = 0.019, ["ne"] = 0.025 },
            ["am"] = new() { ["chemChet"] = 0.058, ["giamHoiMau"] = 0.12 },
            ["quang"] = new() { ["tamDanh"] = 0.029, ["khienPct"] = 0.019 }
        };

        private sealed record BoiTier(int Lt, int DhPct, double SuccessRate, string ReqRealm, string Chu, (string Id, int Qty)[] Binh);

        private static readonly BoiTier[] BoiTable =
        {
            null,
            new(2_000,   1,  0.90, "truc_co_1", "rất dễ",  Array.Empty<(string, int)>()),
            new(4_000,   2,  0.85, "truc_co_1", "rất dễ",  Array.Empty<(string, int)>()),
            new(8_000,   3,  0.80, "truc_co_1", "rất dễ",  Array.Empty<(string, int)>()),
            new(20_000,  5,  0.70, "truc_co_1", "dễ",      new[] { ("yeu_dan_cap_3", 2) }),
            new(32_000,  7,  0.60, "truc_co_2", "vừa",     Array.Empty<(string, int)>()),
            new(48_000,  10, 0.50, "truc_co_2", "vừa",     Array.Empty<(string, int)>()),
            new(120_000, 15, 0.42, "truc_co_2", "khó",     new[] { ("yeu_dan_cap_4", 2), ("linh_can_tinh_hoa", 1) }),
            new(180_000, 20, 0.35, "truc_co_3", "khó",     Array.Empty<(string, int)>()),
            new(400_000, 30, 0.28, "truc_co_3", "rất khó", new[] { ("yeu_dan_cap_5", 2), ("linh_can_tinh_hoa", 2) }),
            new(1_200_000, 50, 0.22, "truc_co_3", "rất khó", new[] { ("yeu_dan_cap_6", 2), ("linh_can_tinh_hoa", 3) })
        };

        private const int TangMax = 10;
        private const int BuDapMax = 5;
        private const int TayCanLt = 50_000;
        private const int TayCanBaoDam = 15;
        private const int TayCanLuotNgay = 10;
        private const int DinhCanLt = 400_000;
        private const int SongCanMoLt = 1_500_000;
        private const int SongCanDoiLt = 20_000;
        private const int HonDoLt = 8_000_000;
        private const int HonDoDoiLt = 1_000_000;
        private const long ChoDoiMs = 7L * 86_400_000L;
        private const long SongHoiMs = 86_400_000L;
        private const long HonDoDoiMs = 14L * 86_400_000L;
        private const long ChonDauMs = 30L * 86_400_000L;

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            switch (cmd)
            {
                case "linhcan.xem":
                    HandleXem(ch, rid);
                    return true;
                case "linhcan.chonDau":
                    HandleChonDau(ch, rid, args.Value<string>("he"));
                    return true;
                case "linhcan.tay":
                    HandleTayDan(ch, rid);
                    return true;
                case "linhcan.boi":
                    HandleBoi(ch, rid);
                    return true;
                case "linhcan.tayCan":
                    HandleTayCan(ch, rid, args.Value<int?>("o") ?? 1, args.Value<string>("mong"));
                    return true;
                case "linhcan.tayChot":
                    HandleTayChot(ch, rid, args.Value<bool?>("nhan") == true);
                    return true;
                case "linhcan.dinhCan":
                    HandleDinhCan(ch, rid, args.Value<int?>("o") ?? 1, args.Value<string>("he"));
                    return true;
                case "linhcan.songMo":
                    HandleSongMo(ch, rid);
                    return true;
                case "linhcan.songDoi":
                    HandleSongDoi(ch, rid);
                    return true;
                case "linhcan.honDo":
                    HandleHonDo(ch, rid, args.Value<string>("a"), args.Value<string>("b"));
                    return true;
                default:
                    return false;
            }
        }

        public static bool EnsureInitialized(CharModel ch)
        {
            if (ch == null) return false;
            if (!Cache.Gi().MeetsRealmRequirement(ch.RealmId, "truc_co_1")) return false;

            bool changed = false;
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var lc = flags["linh_can"] as JObject;
            if (lc == null)
            {
                lc = new JObject();
                flags["linh_can"] = lc;
                changed = true;
            }

            string curHe = (ch.SaveData.Value<string>("linhCan") ?? lc.Value<string>("he") ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(curHe) || (!DsHe.Contains(curHe) && curHe != "hon"))
            {
                curHe = DsHe[Math.Abs(ch.UserId * 31 + ch.Name.GetHashCode()) % DsHe.Length];
                ch.SaveData["linhCan"] = curHe;
                lc["he"] = curHe;
                changed = true;
            }
            else
            {
                if (ch.SaveData.Value<string>("linhCan") != curHe) { ch.SaveData["linhCan"] = curHe; changed = true; }
                if (lc.Value<string>("he") != curHe) { lc["he"] = curHe; changed = true; }
            }

            if (lc["t"] == null) { lc["t"] = 0; changed = true; }
            if (lc["h"] == null) { lc["h"] = 0; changed = true; }

            var an = lc["an"] as JArray;
            if (an == null)
            {
                an = new JArray();
                lc["an"] = an;
                changed = true;
            }
            if (RecordNguHanhAn(an, curHe)) changed = true;

            if (lc["dauDone"] == null && lc["dau"] == null)
            {
                var pool = DsHe.Where(x => x != curHe).OrderBy(_ => Random.Shared.Next()).Take(3).ToArray();
                lc["dau"] = new JObject
                {
                    ["kieu"] = "moi",
                    ["ds"] = new JArray(pool),
                    ["han"] = ServerUtils.CurrentTimeMillis() + ChonDauMs
                };
                changed = true;
            }

            if (changed) ch.Dirty = true;
            return changed;
        }

        private static bool RecordNguHanhAn(JArray an, string he)
        {
            if (an == null || string.IsNullOrEmpty(he) || !NguHanh.Contains(he)) return false;
            foreach (var tok in an)
            {
                if (string.Equals(tok.Value<string>(), he, StringComparison.OrdinalIgnoreCase)) return false;
            }
            an.Add(he);
            return true;
        }

        private static int GetMaxTierForRealm(string realmId)
        {
            var cache = Cache.Gi();
            if (cache.MeetsRealmRequirement(realmId, "truc_co_3")) return 10;
            if (cache.MeetsRealmRequirement(realmId, "truc_co_2")) return 5;
            if (cache.MeetsRealmRequirement(realmId, "truc_co_1")) return 4;
            return 0;
        }

        private static Dictionary<string, double> ComputeStats(string he, int tier, string[] hdPair = null)
        {
            var res = new Dictionary<string, double>();
            double mult = 1.0 + Math.Max(0, tier) * 0.18;

            if (he == "hon" && hdPair != null && hdPair.Length == 2)
            {
                foreach (var sub in hdPair)
                {
                    if (!BaseStats.TryGetValue(sub, out var b)) continue;
                    foreach (var kv in b)
                    {
                        double add = Math.Round(kv.Value * mult * 0.65, 4);
                        res[kv.Key] = Math.Round((res.TryGetValue(kv.Key, out var cur) ? cur : 0) + add, 4);
                    }
                }
            }
            else if (BaseStats.TryGetValue(he, out var b))
            {
                foreach (var kv in b)
                    res[kv.Key] = Math.Round(kv.Value * mult, 4);
            }

            // Các mốc tầng 7 / 8 / 9 / 10 (MOC)
            if (tier >= 7)
            {
                res["hpMax"] = Math.Round((res.TryGetValue("hpMax", out var v1) ? v1 : 0) + 0.04, 4);
                res["bpMax"] = Math.Round((res.TryGetValue("bpMax", out var v2) ? v2 : 0) + 0.04, 4);
            }
            if (tier >= 8)
                res["uyLuc"] = Math.Round((res.TryGetValue("uyLuc", out var v3) ? v3 : 0) + 0.04, 4);
            if (tier >= 9)
                res["mpMax"] = Math.Round((res.TryGetValue("mpMax", out var v4) ? v4 : 0) + 0.06, 4);
            if (tier >= 10)
            {
                res["uyLuc"] = Math.Round((res.TryGetValue("uyLuc", out var v5) ? v5 : 0) + 0.05, 4);
                res["hpMax"] = Math.Round((res.TryGetValue("hpMax", out var v6) ? v6 : 0) + 0.05, 4);
                res["bpMax"] = Math.Round((res.TryGetValue("bpMax", out var v7) ? v7 : 0) + 0.05, 4);
            }
            return res;
        }

        private static string TodayKey() => DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-dd");

        public static Dictionary<string, object> BuildLinhCanPayload(CharModel ch)
        {
            var cache = Cache.Gi();
            bool du = cache.MeetsRealmRequirement(ch.RealmId, "truc_co_1");
            if (!du)
            {
                return new Dictionary<string, object>
                {
                    ["ok"] = true,
                    ["du"] = false,
                    ["mo"] = false
                };
            }

            EnsureInitialized(ch);
            long nowMs = ServerUtils.CurrentTimeMillis();
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var lc = ItemHandler.EnsureObj(flags, "linh_can");
            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");

            string he = lc.Value<string>("he") ?? "kim";
            int tier = Math.Clamp(lc.Value<int?>("t") ?? 0, 0, TangMax);
            int failH = Math.Clamp(lc.Value<int?>("h") ?? 0, 0, BuDapMax);
            int tMax = GetMaxTierForRealm(ch.RealmId);

            string[] hdPair = null;
            if (lc["hd"] is JArray hdArr && hdArr.Count == 2)
                hdPair = new[] { hdArr[0].Value<string>(), hdArr[1].Value<string>() };

            bool moBoi = cache.MeetsRealmRequirement(ch.RealmId, "truc_co_1");
            bool moCaiTao = cache.MeetsRealmRequirement(ch.RealmId, "truc_co_2");
            bool moSong = cache.MeetsRealmRequirement(ch.RealmId, "ket_dan_1");
            bool moHonDo = cache.MeetsRealmRequirement(ch.RealmId, "ket_dan_1");

            // Tất cả 10 hệ preview
            var cacHe = new Dictionary<string, object>();
            foreach (var el in DsHe)
                cacHe[el] = ComputeStats(el, tier);

            double khac = Math.Round(0.03 + tier * 0.005, 4);
            double khacSau = tier < tMax ? Math.Round(0.03 + (tier + 1) * 0.005, 4) : khac;

            // Bồi dưỡng next tier
            object boiObj = null;
            if (tier < TangMax)
            {
                int nextT = tier + 1;
                var bt = BoiTable[nextT];
                var realm = cache.GetRealm(ch.RealmId);
                long dhNeed = Math.Max(10, (long)Math.Round(realm.ExpMax * (bt.DhPct / 100.0)));
                string why = "";
                if (nextT > tMax || !cache.MeetsRealmRequirement(ch.RealmId, bt.ReqRealm))
                    why = $"Cần đạt {cache.GetRealm(bt.ReqRealm).Name}";
                else if (ch.Stones < bt.Lt)
                    why = "Thiếu Linh Thạch";
                else if (ch.Exp < dhNeed)
                    why = "Thiếu Đạo Hạnh";
                else
                {
                    foreach (var (id, qty) in bt.Binh)
                    {
                        if (ItemHandler.GetBagCount(bag, id) < qty)
                        {
                            string nm = cache.Items.TryGetValue(id, out var it) ? it.Name : id;
                            why = $"Thiếu {nm}";
                            break;
                        }
                    }
                }

                boiObj = new
                {
                    lt = bt.Lt,
                    dh = dhNeed,
                    daoHanh = ch.Exp,
                    binh = bt.Binh.Select(b => new object[] { b.Id, b.Qty }).ToArray(),
                    chu = bt.Chu,
                    buDap = BuDapMax,
                    h = failH,
                    why
                };
            }

            // Lần chọn đầu
            object dauObj = null;
            if (lc["dauDone"] == null && lc["dau"] is JObject d)
            {
                long han = d.Value<long?>("han") ?? 0;
                if (han > nowMs && d["ds"] is JArray dArr && dArr.Count > 0)
                {
                    dauObj = new
                    {
                        kieu = d.Value<string>("kieu") ?? "moi",
                        ds = dArr.Select(x => x.Value<string>()).ToArray(),
                        han
                    };
                }
            }

            // Cooldown đổi hệ
            long choUntil = lc.Value<long?>("choUntil") ?? 0;
            long choRemain = Math.Max(0, choUntil - nowMs);

            // Tẩy Căn state
            string today = TodayKey();
            if (lc.Value<string>("tcNgay") != today)
            {
                lc["tcNgay"] = today;
                lc["tcLuot"] = 0;
            }
            int tcLuot = lc.Value<int?>("tcLuot") ?? 0;
            string tcMong = lc.Value<string>("tcMong") ?? "";
            int tcDem = lc.Value<int?>("tcDem") ?? 0;
            string tcRut = lc.Value<string>("tcRut") ?? "";
            int tcO = lc.Value<int?>("tcO") ?? 1;

            // Song Căn Ký
            bool songMo = (lc.Value<int?>("songMo") ?? 0) != 0;
            string songHe = lc.Value<string>("songHe") ?? "";
            long songUntil = lc.Value<long?>("songUntil") ?? 0;
            long songCon = Math.Max(0, songUntil - nowMs);

            // Ngũ Hành Ấn + Hỗn Độn
            var anList = (lc["an"] as JArray)?.Select(x => x.Value<string>()).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList() ?? new List<string>();
            bool honCo = he == "hon" && hdPair != null;
            long honUntil = lc.Value<long?>("honUntil") ?? 0;
            long honCon = Math.Max(0, honUntil - nowMs);
            bool honDu = tier >= TangMax && NguHanh.All(x => anList.Contains(x));

            // Sắp mở gợi ý
            object sapMo = null;
            if (!moSong)
            {
                sapMo = new
                {
                    canhGioi = cache.GetRealm("ket_dan_1").Name,
                    muc = new[] { "Song Căn Ký", "Hỗn Độn Linh Căn" }
                };
            }

            return new Dictionary<string, object>
            {
                ["ok"] = true,
                ["du"] = true,
                ["mo"] = true,
                ["moMuc"] = new { boi = moBoi ? 1 : 0, caiTao = moCaiTao ? 1 : 0, song = moSong ? 1 : 0, honDo = moHonDo ? 1 : 0 },
                ["he"] = he,
                ["hd"] = hdPair,
                ["t"] = tier,
                ["tMax"] = tMax,
                ["hien"] = ComputeStats(he, tier, hdPair),
                ["sau"] = tier < tMax ? ComputeStats(he, tier + 1, hdPair) : null,
                ["cacHe"] = cacHe,
                ["khac"] = khac,
                ["khacSau"] = khacSau,
                ["dau"] = dauObj,
                ["boi"] = boiObj,
                ["cho"] = choRemain,
                ["tc"] = new
                {
                    lt = TayCanLt,
                    vat = new[] { new object[] { "yeu_dan_cap_3", 1 } },
                    baoDam = TayCanBaoDam,
                    luotNgay = TayCanLuotNgay,
                    luot = tcLuot,
                    mong = string.IsNullOrEmpty(tcMong) ? null : tcMong,
                    dem = tcDem,
                    rut = string.IsNullOrEmpty(tcRut) ? null : tcRut,
                    o = tcO
                },
                ["dc"] = new
                {
                    lt = DinhCanLt,
                    vat = new[] { new object[] { "linh_can_tinh_hoa", 1 } }
                },
                ["song"] = new
                {
                    mo = songMo ? 1 : 0,
                    he = string.IsNullOrEmpty(songHe) ? null : songHe,
                    lt = SongCanMoLt,
                    vat = new[] { new object[] { "linh_can_tinh_hoa", 3 } },
                    doiLt = SongCanDoiLt,
                    con = songCon
                },
                ["an"] = anList,
                ["honDo"] = new
                {
                    co = honCo ? 1 : 0,
                    cap = hdPair,
                    lt = HonDoLt,
                    vat = new[] { new object[] { "linh_can_tinh_hoa", 10 }, new object[] { "yeu_dan_cap_6", 3 } },
                    doiLt = HonDoDoiLt,
                    doiVat = new[] { new object[] { "linh_can_tinh_hoa", 2 } },
                    du = honDu,
                    con = honCon
                },
                ["sapMo"] = sapMo
            };
        }

        private static void HandleXem(CharModel ch, int rid)
        {
            if (EnsureInitialized(ch))
            {
                CharacterDB.Update(ch);
                ch.CharacterHandler.PushState("linhcan_init");
                ch.BroadcastVisualUpdate();
            }
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
            {
                ["lc"] = BuildLinhCanPayload(ch)
            }));
        }

        private static void HandleChonDau(CharModel ch, int rid, string rawHe)
        {
            if (!Cache.Gi().MeetsRealmRequirement(ch.RealmId, "truc_co_1"))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cần đạt Trúc Cơ Sơ Kỳ."));
                return;
            }
            EnsureInitialized(ch);
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var lc = ItemHandler.EnsureObj(flags, "linh_can");
            if (lc["dauDone"] != null || lc["dau"] is not JObject dau)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đã dùng lượt chọn Linh Căn đầu tiên."));
                return;
            }

            string choice = (rawHe ?? "").Trim().ToLowerInvariant();
            string toast;
            string sang = null;

            lock (ch.InventoryLock)
            {
                if (choice == "giu" || string.IsNullOrEmpty(choice))
                {
                    ItemHandler.AddBagItem(ch, "linh_can_tinh_hoa", 1, isBound: true);
                    lc["dauDone"] = 1;
                    lc.Remove("dau");
                    toast = "Giữ nguyên Linh Căn — nhận 1 Linh Căn Tinh Hoa (khoá)!";
                }
                else
                {
                    var allowed = (dau["ds"] as JArray)?.Select(x => x.Value<string>()).ToList() ?? new List<string>();
                    if (!allowed.Contains(choice))
                    {
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Hệ không nằm trong 3 lựa chọn được ban."));
                        return;
                    }
                    lc["he"] = choice;
                    ch.SaveData["linhCan"] = choice;
                    RecordNguHanhAn(lc["an"] as JArray, choice);
                    lc["dauDone"] = 1;
                    lc.Remove("dau");
                    sang = choice;
                    toast = $"Đã chọn Linh Căn {TenHe.GetValueOrDefault(choice, choice)}!";
                }
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("linhcan_dau");
            ch.BroadcastVisualUpdate();
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: toast, extra: new Dictionary<string, object>
            {
                ["sang"] = sang,
                ["lc"] = BuildLinhCanPayload(ch)
            }));
        }

        private static void HandleTayDan(CharModel ch, int rid)
        {
            if (!Cache.Gi().MeetsRealmRequirement(ch.RealmId, "truc_co_1"))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cần đạt Trúc Cơ mới uống được Tẩy Linh Căn Đan."));
                return;
            }
            EnsureInitialized(ch);
            long nowMs = ServerUtils.CurrentTimeMillis();
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var lc = ItemHandler.EnsureObj(flags, "linh_can");
            long choUntil = lc.Value<long?>("choUntil") ?? 0;
            if (choUntil > nowMs && ch.Player?.IsAdmin != true)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đang trong thời gian hồi đổi Linh Căn."));
                return;
            }

            string oldHe = lc.Value<string>("he") ?? "kim";
            string newHe;
            lock (ch.InventoryLock)
            {
                if (!ItemHandler.ConsumeBagItem(ch, "tay_linh_can_dan", 1, consumeBoundFirst: true))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không có Tẩy Linh Căn Đan trong hành trang."));
                    return;
                }
                var pool = DsHe.Where(x => x != oldHe).ToArray();
                newHe = Random.Shared.NextDouble() < 0.02 ? "hon" : pool[Random.Shared.Next(pool.Length)];
                lc["he"] = newHe;
                ch.SaveData["linhCan"] = newHe;
                if (newHe != "hon") lc.Remove("hd");
                RecordNguHanhAn(lc["an"] as JArray, newHe);
                lc["choUntil"] = nowMs + ChoDoiMs;
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("linhcan_tay");
            ch.BroadcastVisualUpdate();
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: $"Tẩy Linh Căn thành công: {TenHe.GetValueOrDefault(newHe, newHe)} Linh Căn!",
                extra: new Dictionary<string, object>
                {
                    ["tayLinhCan"] = new { tu = oldHe, sang = newHe },
                    ["sang"] = newHe,
                    ["lc"] = BuildLinhCanPayload(ch)
                }));
        }

        private static void HandleBoi(CharModel ch, int rid)
        {
            if (!Cache.Gi().MeetsRealmRequirement(ch.RealmId, "truc_co_1"))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cần đạt Trúc Cơ Sơ Kỳ."));
                return;
            }
            EnsureInitialized(ch);
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var lc = ItemHandler.EnsureObj(flags, "linh_can");
            int curT = Math.Clamp(lc.Value<int?>("t") ?? 0, 0, TangMax);
            int tMax = GetMaxTierForRealm(ch.RealmId);
            if (curT >= TangMax)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đã đạt Thiên Linh Căn (tầng tối đa)."));
                return;
            }
            int nextT = curT + 1;
            var bt = BoiTable[nextT];
            if (nextT > tMax || !Cache.Gi().MeetsRealmRequirement(ch.RealmId, bt.ReqRealm))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần đạt {Cache.Gi().GetRealm(bt.ReqRealm).Name}."));
                return;
            }

            var realm = Cache.Gi().GetRealm(ch.RealmId);
            long dhNeed = Math.Max(10, (long)Math.Round(realm.ExpMax * (bt.DhPct / 100.0)));
            bool success;

            lock (ch.InventoryLock)
            {
                if (ch.Stones < bt.Lt)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Thiếu Linh Thạch."));
                    return;
                }
                if (ch.Exp < dhNeed)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Thiếu Đạo Hạnh."));
                    return;
                }
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                foreach (var (id, qty) in bt.Binh)
                {
                    if (ItemHandler.GetBagCount(bag, id) < qty)
                    {
                        string nm = Cache.Gi().Items.TryGetValue(id, out var it) ? it.Name : id;
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Thiếu {nm}."));
                        return;
                    }
                }

                ch.Stones -= bt.Lt;
                int failH = Math.Clamp(lc.Value<int?>("h") ?? 0, 0, BuDapMax);
                success = failH >= BuDapMax - 1 || Random.Shared.NextDouble() < bt.SuccessRate;

                if (success)
                {
                    ch.Exp = Math.Max(0, ch.Exp - dhNeed);
                    foreach (var (id, qty) in bt.Binh)
                        ItemHandler.ConsumeBagItem(ch, id, qty, consumeBoundFirst: true);
                    lc["t"] = nextT;
                    lc["h"] = 0;
                }
                else
                {
                    ch.Exp = Math.Max(0, ch.Exp - Math.Max(1, dhNeed / 4));
                    lc["h"] = Math.Min(BuDapMax, failH + 1);
                }
                ch.RecalculateStats(refill: false);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("linhcan_boi");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: success
                    ? $"Bồi dưỡng thành công! Linh Căn lên tầng {nextT}/{TangMax}!"
                    : "Bồi dưỡng thất bại (Thiên Đạo Bù Đắp +1, không tụt tầng).",
                extra: new Dictionary<string, object>
                {
                    ["thanh"] = success,
                    ["lc"] = BuildLinhCanPayload(ch)
                }));
        }

        private static void HandleTayCan(CharModel ch, int rid, int slot, string mongRaw)
        {
            if (!Cache.Gi().MeetsRealmRequirement(ch.RealmId, "truc_co_2"))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cần đạt Trúc Cơ Trung Kỳ."));
                return;
            }
            EnsureInitialized(ch);
            long nowMs = ServerUtils.CurrentTimeMillis();
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var lc = ItemHandler.EnsureObj(flags, "linh_can");
            bool songMo = (lc.Value<int?>("songMo") ?? 0) != 0;
            slot = (slot == 2 && songMo) ? 2 : 1;

            long choUntil = lc.Value<long?>("choUntil") ?? 0;
            if (choUntil > nowMs && ch.Player?.IsAdmin != true)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đang trong thời gian chờ đổi Linh Căn."));
                return;
            }

            string today = TodayKey();
            if (lc.Value<string>("tcNgay") != today)
            {
                lc["tcNgay"] = today;
                lc["tcLuot"] = 0;
            }
            int used = lc.Value<int?>("tcLuot") ?? 0;
            if (used >= TayCanLuotNgay && ch.Player?.IsAdmin != true)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Đã hết {TayCanLuotNgay} lượt Tẩy Căn hôm nay."));
                return;
            }

            string cur1 = lc.Value<string>("he") ?? "";
            string cur2 = lc.Value<string>("songHe") ?? "";
            string mong = (mongRaw ?? "").Trim().ToLowerInvariant();
            if (!DsHe.Contains(mong) || mong == cur1 || mong == cur2) mong = "";

            string rolled;
            lock (ch.InventoryLock)
            {
                if (ch.Stones < TayCanLt)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Thiếu Linh Thạch."));
                    return;
                }
                if (!ItemHandler.ConsumeBagItem(ch, "yeu_dan_cap_3", 1, consumeBoundFirst: true))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Thiếu Yêu Đan Cấp 3."));
                    return;
                }
                ch.Stones -= TayCanLt;

                string prevMong = lc.Value<string>("tcMong") ?? "";
                int dem = (mong == prevMong && !string.IsNullOrEmpty(mong)) ? (lc.Value<int?>("tcDem") ?? 0) : 0;

                var pool = DsHe.Where(x => x != cur1 && x != cur2).ToArray();
                if (!string.IsNullOrEmpty(mong) && dem >= TayCanBaoDam - 1)
                {
                    rolled = mong;
                    dem = 0;
                }
                else
                {
                    rolled = pool[Random.Shared.Next(pool.Length)];
                    if (!string.IsNullOrEmpty(mong))
                        dem = rolled == mong ? 0 : dem + 1;
                    else
                        dem = 0;
                }

                lc["tcMong"] = mong;
                lc["tcDem"] = dem;
                lc["tcLuot"] = used + 1;
                lc["tcRut"] = rolled;
                lc["tcO"] = slot;
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("linhcan_taycan");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: $"Tẩy Căn rút được {TenHe.GetValueOrDefault(rolled, rolled)} Linh Căn!",
                extra: new Dictionary<string, object>
                {
                    ["rut"] = rolled,
                    ["lc"] = BuildLinhCanPayload(ch)
                }));
        }

        private static void HandleTayChot(CharModel ch, int rid, bool accept)
        {
            EnsureInitialized(ch);
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var lc = ItemHandler.EnsureObj(flags, "linh_can");
            string rut = lc.Value<string>("tcRut") ?? "";
            if (string.IsNullOrEmpty(rut))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không có kết quả Tẩy Căn đang chờ."));
                return;
            }

            int slot = lc.Value<int?>("tcO") ?? 1;
            string sang = null;
            string toast;
            if (accept)
            {
                if (slot == 2 && (lc.Value<int?>("songMo") ?? 0) != 0)
                {
                    lc["songHe"] = rut;
                }
                else
                {
                    lc["he"] = rut;
                    ch.SaveData["linhCan"] = rut;
                    lc.Remove("hd");
                }
                RecordNguHanhAn(lc["an"] as JArray, rut);
                lc["choUntil"] = ServerUtils.CurrentTimeMillis() + ChoDoiMs;
                sang = rut;
                toast = $"Đã nhận Linh Căn {TenHe.GetValueOrDefault(rut, rut)}!";
            }
            else
            {
                toast = "Đã giữ nguyên Linh Căn cũ.";
            }

            lc.Remove("tcRut");
            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("linhcan_chot");
            if (accept) ch.BroadcastVisualUpdate();

            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: toast, extra: new Dictionary<string, object>
            {
                ["sang"] = sang,
                ["lc"] = BuildLinhCanPayload(ch)
            }));
        }

        private static void HandleDinhCan(CharModel ch, int rid, int slot, string targetRaw)
        {
            if (!Cache.Gi().MeetsRealmRequirement(ch.RealmId, "truc_co_2"))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cần đạt Trúc Cơ Trung Kỳ."));
                return;
            }
            EnsureInitialized(ch);
            long nowMs = ServerUtils.CurrentTimeMillis();
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var lc = ItemHandler.EnsureObj(flags, "linh_can");
            long choUntil = lc.Value<long?>("choUntil") ?? 0;
            if (choUntil > nowMs && ch.Player?.IsAdmin != true)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đang trong thời gian chờ đổi Linh Căn."));
                return;
            }

            string target = (targetRaw ?? "").Trim().ToLowerInvariant();
            if (!DsHe.Contains(target))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Hãy chọn hệ muốn Định Căn."));
                return;
            }
            bool songMo = (lc.Value<int?>("songMo") ?? 0) != 0;
            slot = (slot == 2 && songMo) ? 2 : 1;

            lock (ch.InventoryLock)
            {
                if (ch.Stones < DinhCanLt)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Thiếu Linh Thạch."));
                    return;
                }
                if (!ItemHandler.ConsumeBagItem(ch, "linh_can_tinh_hoa", 1, consumeBoundFirst: true))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Thiếu Linh Căn Tinh Hoa."));
                    return;
                }
                ch.Stones -= DinhCanLt;
                if (slot == 2)
                {
                    lc["songHe"] = target;
                }
                else
                {
                    lc["he"] = target;
                    ch.SaveData["linhCan"] = target;
                    lc.Remove("hd");
                }
                RecordNguHanhAn(lc["an"] as JArray, target);
                lc["choUntil"] = nowMs + ChoDoiMs;
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("linhcan_dinh");
            ch.BroadcastVisualUpdate();
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: $"Định Căn thành công sang {TenHe.GetValueOrDefault(target, target)} Linh Căn!",
                extra: new Dictionary<string, object>
                {
                    ["sang"] = target,
                    ["lc"] = BuildLinhCanPayload(ch)
                }));
        }

        private static void HandleSongMo(CharModel ch, int rid)
        {
            if (!Cache.Gi().MeetsRealmRequirement(ch.RealmId, "ket_dan_1"))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cần đạt Kết Đan Sơ Kỳ."));
                return;
            }
            EnsureInitialized(ch);
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var lc = ItemHandler.EnsureObj(flags, "linh_can");
            if ((lc.Value<int?>("songMo") ?? 0) != 0)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đã mở Song Căn Ký."));
                return;
            }

            lock (ch.InventoryLock)
            {
                if (ch.Stones < SongCanMoLt)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Thiếu Linh Thạch."));
                    return;
                }
                if (!ItemHandler.ConsumeBagItem(ch, "linh_can_tinh_hoa", 3, consumeBoundFirst: true))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Thiếu 3 Linh Căn Tinh Hoa."));
                    return;
                }
                ch.Stones -= SongCanMoLt;
                lc["songMo"] = 1;
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("linhcan_songmo");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: "Đã khai mở Song Căn Ký (ô Linh Căn thứ hai)!",
                extra: new Dictionary<string, object> { ["lc"] = BuildLinhCanPayload(ch) }));
        }

        private static void HandleSongDoi(CharModel ch, int rid)
        {
            EnsureInitialized(ch);
            long nowMs = ServerUtils.CurrentTimeMillis();
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var lc = ItemHandler.EnsureObj(flags, "linh_can");
            if ((lc.Value<int?>("songMo") ?? 0) == 0)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Chưa mở Song Căn Ký."));
                return;
            }
            string he1 = lc.Value<string>("he") ?? "";
            string he2 = lc.Value<string>("songHe") ?? "";
            if (string.IsNullOrEmpty(he2))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ô thứ hai đang trống."));
                return;
            }
            long songUntil = lc.Value<long?>("songUntil") ?? 0;
            if (songUntil > nowMs && ch.Player?.IsAdmin != true)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đang trong thời gian hồi đổi Song Căn."));
                return;
            }

            lock (ch.InventoryLock)
            {
                if (ch.Stones < SongCanDoiLt)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Thiếu Linh Thạch."));
                    return;
                }
                ch.Stones -= SongCanDoiLt;
                lc["he"] = he2;
                lc["songHe"] = he1;
                ch.SaveData["linhCan"] = he2;
                lc["songUntil"] = nowMs + SongHoiMs;
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("linhcan_songdoi");
            ch.BroadcastVisualUpdate();
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: $"Đã chuyển sang {TenHe.GetValueOrDefault(he2, he2)} Linh Căn!",
                extra: new Dictionary<string, object>
                {
                    ["sang"] = he2,
                    ["lc"] = BuildLinhCanPayload(ch)
                }));
        }

        private static void HandleHonDo(CharModel ch, int rid, string rawA, string rawB)
        {
            if (!Cache.Gi().MeetsRealmRequirement(ch.RealmId, "ket_dan_1"))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cần đạt Kết Đan Sơ Kỳ."));
                return;
            }
            EnsureInitialized(ch);
            long nowMs = ServerUtils.CurrentTimeMillis();
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var lc = ItemHandler.EnsureObj(flags, "linh_can");

            string a = (rawA ?? "").Trim().ToLowerInvariant();
            string b = (rawB ?? "").Trim().ToLowerInvariant();
            if (!DsHe.Contains(a) || !DsHe.Contains(b) || a == b)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Hãy chọn 2 hệ gốc khác nhau."));
                return;
            }

            bool isChange = lc.Value<string>("he") == "hon" && lc["hd"] is JArray;
            if (isChange)
            {
                long honUntil = lc.Value<long?>("honUntil") ?? 0;
                if (honUntil > nowMs && ch.Player?.IsAdmin != true)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đang hồi đổi cặp Hỗn Độn."));
                    return;
                }
            }
            else
            {
                int tier = lc.Value<int?>("t") ?? 0;
                var anList = (lc["an"] as JArray)?.Select(x => x.Value<string>()).ToHashSet() ?? new HashSet<string>();
                if (tier < TangMax || !NguHanh.All(x => anList.Contains(x)))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cần đạt Thiên Linh Căn (tầng 10) và đủ 5 Ngũ Hành Ấn."));
                    return;
                }
            }

            lock (ch.InventoryLock)
            {
                int costLt = isChange ? HonDoDoiLt : HonDoLt;
                if (ch.Stones < costLt)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Thiếu Linh Thạch."));
                    return;
                }
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                int needTinhHoa = isChange ? 2 : 10;
                int needYeuDan6 = isChange ? 0 : 3;
                if (ItemHandler.GetBagCount(bag, "linh_can_tinh_hoa") < needTinhHoa)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Thiếu {needTinhHoa} Linh Căn Tinh Hoa."));
                    return;
                }
                if (needYeuDan6 > 0 && ItemHandler.GetBagCount(bag, "yeu_dan_cap_6") < needYeuDan6)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Thiếu {needYeuDan6} Yêu Đan Cấp 6."));
                    return;
                }

                ch.Stones -= costLt;
                ItemHandler.ConsumeBagItem(ch, "linh_can_tinh_hoa", needTinhHoa, consumeBoundFirst: true);
                if (needYeuDan6 > 0) ItemHandler.ConsumeBagItem(ch, "yeu_dan_cap_6", needYeuDan6, consumeBoundFirst: true);

                lc["he"] = "hon";
                lc["hd"] = new JArray(a, b);
                ch.SaveData["linhCan"] = "hon";
                lc["honUntil"] = nowMs + HonDoDoiMs;
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("linhcan_hondo");
            ch.BroadcastVisualUpdate();
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: $"Ngưng tụ thành công Hỗn Độn Linh Căn ({TenHe.GetValueOrDefault(a, a)} + {TenHe.GetValueOrDefault(b, b)})!",
                extra: new Dictionary<string, object>
                {
                    ["sang"] = "hon",
                    ["lc"] = BuildLinhCanPayload(ch)
                }));
        }
    }
}
