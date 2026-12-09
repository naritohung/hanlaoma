using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.Model.Map;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Toàn bộ hệ thống Linh Sủng v2 chuẩn theo `LinhSung`, `LinhSungUI` & `LinhSungFX` trong client gốc:
    /// - 24 hình thái (8 dòng × 3 bậc tiến hóa: Linh Hồ, Linh Quy, Kim Hổ, Phong Báo, Thanh Loan, Lôi Oa, Đề Hồn, Thủy Xà)
    /// - 40 chiêu thức (`CHIEU`) tự động thi triển khi xuất chiến, phát VFX chuẩn `op:"linhsung", act:"cast"`
    /// - Ấp Linh Noãn (`linhsung.ap`/`no`), Khai Linh từ túi (`linhsung.khai`), Cho ăn (`linhsung.an`), Tiến hóa (`linhsung.tienHoa`),
    ///   Xuất chiến/Thu hồi (`linhsung.goi`/`thu`), Hồi sức (`linhsung.hoi`), Khóa/Thả (`linhsung.khoa`/`tha`), Chế độ (`linhsung.cheDo`).
    /// </summary>
    public static class LinhSungHandler
    {
        private const int MaxPetSlots = 8;
        private const int HatchDurationSec = 60;
        private const string FoodItemId = "linh_sung_dan";
        private const string EvolveStoneId = "hoa_hinh_thach";
        private const string EggItemId = "linh_noan";

        private sealed class PetDef
        {
            public string Id;
            public int Ky;
            public string Dong;
            public int Cap;
            public string Name;
            public string NextId;
            public int[] SkillIndices;
        }

        private static readonly PetDef[] PetDefs =
        {
            new PetDef { Id = "linh_ho_xich_diem", Ky = 0, Dong = "linh_ho", Cap = 1, Name = "Xích Diễm Linh Hồ", NextId = "linh_ho_thien_hoa", SkillIndices = new[] { 0 } },
            new PetDef { Id = "linh_ho_thien_hoa", Ky = 1, Dong = "linh_ho", Cap = 2, Name = "Thiên Hỏa Linh Hồ", NextId = "linh_ho_cuu_duong", SkillIndices = new[] { 0, 1, 2 } },
            new PetDef { Id = "linh_ho_cuu_duong", Ky = 2, Dong = "linh_ho", Cap = 3, Name = "Cửu Dương Linh Hồ", NextId = null, SkillIndices = new[] { 0, 1, 2, 3, 4 } },

            new PetDef { Id = "linh_quy_thach_boi", Ky = 3, Dong = "linh_quy", Cap = 1, Name = "Thạch Bối Linh Quy", NextId = "linh_quy_hoang_nham", SkillIndices = new[] { 5 } },
            new PetDef { Id = "linh_quy_hoang_nham", Ky = 4, Dong = "linh_quy", Cap = 2, Name = "Hoàng Nham Huyền Quy", NextId = "linh_quy_tran_nhac", SkillIndices = new[] { 5, 6, 7 } },
            new PetDef { Id = "linh_quy_tran_nhac", Ky = 5, Dong = "linh_quy", Cap = 3, Name = "Trấn Nhạc Thần Quy", NextId = null, SkillIndices = new[] { 5, 6, 7, 8, 9 } },

            new PetDef { Id = "kim_ho_thiet_tich", Ky = 6, Dong = "kim_ho", Cap = 1, Name = "Thiết Tích Hổ", NextId = "kim_ho_huyen_thiet", SkillIndices = new[] { 10 } },
            new PetDef { Id = "kim_ho_huyen_thiet", Ky = 7, Dong = "kim_ho", Cap = 2, Name = "Huyền Thiết Linh Hổ", NextId = "kim_ho_canh_kim", SkillIndices = new[] { 10, 11, 12 } },
            new PetDef { Id = "kim_ho_canh_kim", Ky = 8, Dong = "kim_ho", Cap = 3, Name = "Canh Kim Bạch Hổ", NextId = null, SkillIndices = new[] { 10, 11, 12, 13, 14 } },

            new PetDef { Id = "phong_bao_hac_bao", Ky = 9, Dong = "phong_bao", Cap = 1, Name = "Hắc Báo", NextId = "phong_bao_u_phong", SkillIndices = new[] { 15 } },
            new PetDef { Id = "phong_bao_u_phong", Ky = 10, Dong = "phong_bao", Cap = 2, Name = "U Phong Linh Báo", NextId = "phong_bao_thien_anh", SkillIndices = new[] { 15, 16, 17 } },
            new PetDef { Id = "phong_bao_thien_anh", Ky = 11, Dong = "phong_bao", Cap = 3, Name = "Thiên Ảnh Báo Vương", NextId = null, SkillIndices = new[] { 15, 16, 17, 18, 19 } },

            new PetDef { Id = "thanh_loan_so_loan", Ky = 12, Dong = "thanh_loan", Cap = 1, Name = "Thanh Loan", NextId = "thanh_loan_bich_vu", SkillIndices = new[] { 20 } },
            new PetDef { Id = "thanh_loan_bich_vu", Ky = 13, Dong = "thanh_loan", Cap = 2, Name = "Bích Vũ Linh Loan", NextId = "thanh_loan_thien_vu", SkillIndices = new[] { 20, 21, 22 } },
            new PetDef { Id = "thanh_loan_thien_vu", Ky = 14, Dong = "thanh_loan", Cap = 3, Name = "Thiên Vũ Thanh Loan", NextId = null, SkillIndices = new[] { 20, 21, 22, 23, 24 } },

            new PetDef { Id = "loi_oa_loi_van", Ky = 15, Dong = "loi_oa", Cap = 1, Name = "Lôi Văn Oa", NextId = "loi_oa_tu_dien", SkillIndices = new[] { 25 } },
            new PetDef { Id = "loi_oa_tu_dien", Ky = 16, Dong = "loi_oa", Cap = 2, Name = "Tử Điện Linh Oa", NextId = "loi_oa_thien_loi", SkillIndices = new[] { 25, 26, 27 } },
            new PetDef { Id = "loi_oa_thien_loi", Ky = 17, Dong = "loi_oa", Cap = 3, Name = "Thiên Lôi Thần Oa", NextId = null, SkillIndices = new[] { 25, 26, 27, 28, 29 } },

            new PetDef { Id = "de_hon_thu", Ky = 18, Dong = "de_hon", Cap = 1, Name = "Đề Hồn Thú", NextId = "de_hon_huyen_vien", SkillIndices = new[] { 30 } },
            new PetDef { Id = "de_hon_huyen_vien", Ky = 19, Dong = "de_hon", Cap = 2, Name = "Huyền Hồn Viên", NextId = "de_hon_cu_vien", SkillIndices = new[] { 30, 31, 32 } },
            new PetDef { Id = "de_hon_cu_vien", Ky = 20, Dong = "de_hon", Cap = 3, Name = "Đề Hồn Cự Viên", NextId = null, SkillIndices = new[] { 30, 31, 32, 33, 34 } },

            new PetDef { Id = "thuy_xa_phi_thuy", Ky = 21, Dong = "thuy_xa", Cap = 1, Name = "Phi Thủy Xà", NextId = "thuy_xa_bich_lan", SkillIndices = new[] { 35 } },
            new PetDef { Id = "thuy_xa_bich_lan", Ky = 22, Dong = "thuy_xa", Cap = 2, Name = "Bích Lân Linh Xà", NextId = "thuy_xa_doc_giao", SkillIndices = new[] { 35, 36, 37 } },
            new PetDef { Id = "thuy_xa_doc_giao", Ky = 23, Dong = "thuy_xa", Cap = 3, Name = "Thủy Lôi Độc Giao", NextId = null, SkillIndices = new[] { 35, 36, 37, 38, 39 } }
        };

        private static readonly Dictionary<string, PetDef> PetById = PetDefs.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
        private static readonly PetDef[] Tier1Pets = PetDefs.Where(p => p.Cap == 1).ToArray();

        private sealed class ActivePetRuntime
        {
            public string OwnerUid;
            public CharModel Owner;
            public string PetInstId;
            public PetDef Def;
            public int Level;
            public string Mode; // "cong", "thu", "di"
            public long LastCastMs;
            public int SkillCursor;
        }

        private static readonly ConcurrentDictionary<string, ActivePetRuntime> ActivePets = new ConcurrentDictionary<string, ActivePetRuntime>();

        private static JObject EnsureStore(CharModel ch)
        {
            var ls = ch.SaveData["linhSung"] as JObject;
            if (ls == null)
            {
                ls = new JObject
                {
                    ["v2"] = true,
                    ["o"] = MaxPetSlots,
                    ["che"] = "cong",
                    ["ra"] = "",
                    ["ds"] = new JArray(),
                    ["ap"] = new JArray()
                };
                ch.SaveData["linhSung"] = ls;
            }
            ls["v2"] = true;
            if ((ls.Value<int?>("o") ?? 0) < MaxPetSlots) ls["o"] = MaxPetSlots;
            if (string.IsNullOrEmpty(ls.Value<string>("che"))) ls["che"] = "cong";
            if (ls["ds"] is not JArray) ls["ds"] = new JArray();
            if (ls["ap"] is not JArray) ls["ap"] = new JArray();
            return ls;
        }

        private static JObject BuildClientSnapshot(CharModel ch, long nowMs)
        {
            var ls = EnsureStore(ch);
            var dsOut = new JArray();
            foreach (var tok in (JArray)ls["ds"])
            {
                if (tok is not JObject p) continue;
                string kind = p.Value<string>("k") ?? "";
                if (!PetById.TryGetValue(kind, out var def)) continue;
                int cap = Math.Max(1, p.Value<int?>("cap") ?? 1);
                int exp = Math.Max(0, p.Value<int?>("exp") ?? 0);
                int expMax = cap * 100;
                int evoNeed = def.Cap == 1 ? 5 : 10;
                int evoProg = Math.Max(0, p.Value<int?>("hh") ?? 0);
                int evoMax = def.Cap == 1 ? 100 : 200;
                long gucDenMs = p.Value<long?>("gucDenMs") ?? 0;
                int gucSec = gucDenMs > nowMs ? (int)Math.Ceiling((gucDenMs - nowMs) / 1000.0) : 0;

                dsOut.Add(new JObject
                {
                    ["id"] = p.Value<string>("id"),
                    ["k"] = def.Id,
                    ["ht"] = def.Cap,
                    ["cap"] = cap,
                    ["exp"] = exp,
                    ["expMax"] = expMax,
                    ["tran"] = cap >= 30,
                    ["hh"] = evoProg,
                    ["hhMax"] = evoMax,
                    ["du"] = def.NextId != null && evoProg >= evoMax,
                    ["da"] = evoNeed,
                    ["ph"] = p.Value<int?>("ph") ?? 1,
                    ["khoa"] = p.Value<bool?>("khoa") ?? false,
                    ["guc"] = gucSec,
                    ["hp"] = 100,
                    ["hpMax"] = 100
                });
            }

            var apOut = new JArray();
            foreach (var tok in (JArray)ls["ap"])
            {
                if (tok is not JObject egg) continue;
                long readyAt = egg.Value<long?>("readyAtMs") ?? 0;
                int leftSec = Math.Max(0, (int)Math.Ceiling((readyAt - nowMs) / 1000.0));
                apOut.Add(new JObject
                {
                    ["id"] = egg.Value<string>("id"),
                    ["con"] = leftSec
                });
            }

            return new JObject
            {
                ["v2"] = true,
                ["o"] = ls.Value<int?>("o") ?? MaxPetSlots,
                ["che"] = ls.Value<string>("che") ?? "cong",
                ["ra"] = ls.Value<string>("ra") ?? "",
                ["ds"] = dsOut,
                ["ap"] = apOut,
                ["hoi"] = 0
            };
        }

        public static void OnJoinZone(CharModel ch, Zone zone)
        {
            if (ch == null || zone == null) return;
            long nowMs = ServerUtils.CurrentTimeMillis();
            var ls = EnsureStore(ch);
            string raId = ls.Value<string>("ra") ?? "";
            if (!string.IsNullOrEmpty(raId))
            {
                var p = ((JArray)ls["ds"]).OfType<JObject>().FirstOrDefault(x => x.Value<string>("id") == raId);
                if (p != null && PetById.TryGetValue(p.Value<string>("k") ?? "", out var def))
                {
                    ActivePets[ch.Uid] = new ActivePetRuntime
                    {
                        OwnerUid = ch.Uid,
                        Owner = ch,
                        PetInstId = raId,
                        Def = def,
                        Level = Math.Max(1, p.Value<int?>("cap") ?? 1),
                        Mode = ls.Value<string>("che") ?? "cong",
                        LastCastMs = nowMs
                    };
                    zone.ZoneHandler.BroadcastExcept(ch.Uid, new Message("linhsung", new { act = "ra", o = ch.Uid, k = def.Ky }));
                }
            }

            // Gửi danh sách Linh Sủng đang xuất chiến trong khu cho người vừa vào
            var list = new List<object[]>();
            foreach (var other in zone.Characters.Values)
            {
                if (ActivePets.TryGetValue(other.Uid, out var rt))
                    list.Add(new object[] { other.Uid, rt.Def.Ky });
            }
            if (list.Count > 0)
            {
                ch.CharacterHandler.SendMessage(new Message("linhsung", new { act = "ds", l = list }));
            }
        }

        public static void OnLeaveZone(CharModel ch, Zone oldZone)
        {
            if (ch == null || oldZone == null) return;
            if (ActivePets.TryRemove(ch.Uid, out _))
            {
                oldZone.ZoneHandler.BroadcastExcept(ch.Uid, new Message("linhsung", new { act = "ve", o = ch.Uid }));
            }
        }

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            var h = ch.CharacterHandler;
            long nowMs = ServerUtils.CurrentTimeMillis();
            var ls = EnsureStore(ch);
            var ds = (JArray)ls["ds"];
            var ap = (JArray)ls["ap"];

            switch (cmd)
            {
                case "linhsung.xem":
                    h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["ls"] = BuildClientSnapshot(ch, nowMs) }));
                    return true;

                case "linhsung.cheDo":
                    {
                        string che = (args.Value<string>("che") ?? "cong").Trim();
                        if (che != "cong" && che != "thu" && che != "di") che = "cong";
                        ls["che"] = che;
                        if (ActivePets.TryGetValue(ch.Uid, out var rt)) rt.Mode = che;
                        ch.Dirty = true;
                        SendSnapAck(ch, rid, nowMs, "Đã đổi chế độ Linh Sủng.");
                        return true;
                    }

                case "linhsung.ap":
                    {
                        if (ap.Count >= 3)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Chỉ ấp tối đa 3 Linh Noãn cùng lúc."));
                            return true;
                        }
                        if (!RemoveBagItem(ch, EggItemId, 1))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không có Linh Noãn trong túi."));
                            return true;
                        }
                        ap.Add(new JObject
                        {
                            ["id"] = "egg_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                            ["readyAtMs"] = nowMs + HatchDurationSec * 1000L
                        });
                        ch.Dirty = true;
                        h.PushState("linhsung_ap");
                        SendSnapAck(ch, rid, nowMs, $"Bắt đầu ấp Linh Noãn ({HatchDurationSec} giây sẽ nở)!");
                        return true;
                    }

                case "linhsung.no":
                    {
                        string eggId = args.Value<string>("id") ?? "";
                        var egg = ap.OfType<JObject>().FirstOrDefault(x => x.Value<string>("id") == eggId) ?? ap.OfType<JObject>().FirstOrDefault();
                        if (egg == null)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không tìm thấy Linh Noãn đang ấp."));
                            return true;
                        }
                        if (ds.Count >= MaxPetSlots)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Linh Thú Đại đã đầy."));
                            return true;
                        }
                        long readyAt = egg.Value<long?>("readyAtMs") ?? 0;
                        if (nowMs < readyAt && ch.Player?.IsAdmin != true)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Linh Noãn chưa nở."));
                            return true;
                        }
                        ap.Remove(egg);
                        var pick = Tier1Pets[ServerUtils.RandomNumber(0, Tier1Pets.Length)];
                        int pham = ServerUtils.RandomNumber(0, 100) < 12 ? 3 : ServerUtils.RandomNumber(0, 100) < 35 ? 2 : 1;
                        ds.Add(new JObject
                        {
                            ["id"] = "pet_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                            ["k"] = pick.Id,
                            ["cap"] = 1,
                            ["exp"] = 0,
                            ["hh"] = 0,
                            ["ph"] = pham,
                            ["khoa"] = false
                        });
                        ch.Dirty = true;
                        h.PushState("linhsung_no");
                        SendSnapAck(ch, rid, nowMs, $"Linh Noãn nở ra {pick.Name}!");
                        return true;
                    }

                case "linhsung.khai":
                    {
                        string kind = (args.Value<string>("id") ?? args.Value<string>("k") ?? "").Trim();
                        if (!PetById.TryGetValue(kind, out var def))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không có Linh Sủng này."));
                            return true;
                        }
                        if (ds.Count >= MaxPetSlots)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Linh Thú Đại đã đầy."));
                            return true;
                        }
                        if (!RemoveBagItem(ch, def.Id, 1))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: $"Không có {def.Name} trong túi."));
                            return true;
                        }
                        ds.Add(new JObject
                        {
                            ["id"] = "pet_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                            ["k"] = def.Id,
                            ["cap"] = 1,
                            ["exp"] = 0,
                            ["hh"] = 0,
                            ["ph"] = def.Cap,
                            ["khoa"] = false
                        });
                        ch.Dirty = true;
                        h.PushState("linhsung_khai");
                        SendSnapAck(ch, rid, nowMs, $"Đã khai linh {def.Name} vào Linh Thú Đại!");
                        return true;
                    }

                case "linhsung.goi":
                    {
                        string id = (args.Value<string>("id") ?? "").Trim();
                        var p = ds.OfType<JObject>().FirstOrDefault(x => x.Value<string>("id") == id);
                        // Nếu gửi thẳng item id từ túi đồ -> tự khai linh rồi xuất chiến luôn!
                        if (p == null && PetById.TryGetValue(id, out var bagDef))
                        {
                            if (RemoveBagItem(ch, bagDef.Id, 1))
                            {
                                p = new JObject
                                {
                                    ["id"] = "pet_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                                    ["k"] = bagDef.Id,
                                    ["cap"] = 1,
                                    ["exp"] = 0,
                                    ["hh"] = 0,
                                    ["ph"] = bagDef.Cap,
                                    ["khoa"] = false
                                };
                                ds.Add(p);
                                id = p.Value<string>("id");
                            }
                        }
                        if (p == null || !PetById.TryGetValue(p.Value<string>("k") ?? "", out var def))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không tìm thấy Linh Sủng."));
                            return true;
                        }

                        ls["ra"] = id;
                        ActivePets[ch.Uid] = new ActivePetRuntime
                        {
                            OwnerUid = ch.Uid,
                            Owner = ch,
                            PetInstId = id,
                            Def = def,
                            Level = Math.Max(1, p.Value<int?>("cap") ?? 1),
                            Mode = ls.Value<string>("che") ?? "cong",
                            LastCastMs = nowMs
                        };
                        ch.Dirty = true;
                        ch.Zone?.ZoneHandler.Broadcast(new Message("linhsung", new { act = "ra", o = ch.Uid, k = def.Ky }));
                        SendSnapAck(ch, rid, nowMs, $"{def.Name} xuất chiến!");
                        return true;
                    }

                case "linhsung.thu":
                    {
                        ls["ra"] = "";
                        ActivePets.TryRemove(ch.Uid, out _);
                        ch.Dirty = true;
                        ch.Zone?.ZoneHandler.Broadcast(new Message("linhsung", new { act = "ve", o = ch.Uid }));
                        SendSnapAck(ch, rid, nowMs, "Đã thu hồi Linh Sủng.");
                        return true;
                    }

                case "linhsung.an":
                    {
                        string id = args.Value<string>("id") ?? "";
                        var p = ds.OfType<JObject>().FirstOrDefault(x => x.Value<string>("id") == id);
                        if (p == null || !PetById.TryGetValue(p.Value<string>("k") ?? "", out var def))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không tìm thấy Linh Sủng."));
                            return true;
                        }
                        if (!RemoveBagItem(ch, FoodItemId, 1))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không có Linh Sủng Đan trong túi."));
                            return true;
                        }
                        int cap = Math.Max(1, p.Value<int?>("cap") ?? 1);
                        int exp = (p.Value<int?>("exp") ?? 0) + 45;
                        while (cap < 30 && exp >= cap * 100)
                        {
                            exp -= cap * 100;
                            cap++;
                        }
                        p["cap"] = cap;
                        p["exp"] = exp;
                        int evoMax = def.Cap == 1 ? 100 : 200;
                        if (def.NextId != null)
                        {
                            p["hh"] = Math.Min(evoMax, (p.Value<int?>("hh") ?? 0) + 25);
                        }
                        if (ActivePets.TryGetValue(ch.Uid, out var rt) && rt.PetInstId == id) rt.Level = cap;
                        ch.Dirty = true;
                        h.PushState("linhsung_an");
                        SendSnapAck(ch, rid, nowMs, $"Đã cho {def.Name} ăn Linh Sủng Đan (Cấp {cap})!");
                        return true;
                    }

                case "linhsung.tienHoa":
                    {
                        string id = args.Value<string>("id") ?? "";
                        var p = ds.OfType<JObject>().FirstOrDefault(x => x.Value<string>("id") == id);
                        if (p == null || !PetById.TryGetValue(p.Value<string>("k") ?? "", out var def) || string.IsNullOrEmpty(def.NextId))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Linh Sủng đã đạt hình thái tối đa."));
                            return true;
                        }
                        int evoMax = def.Cap == 1 ? 100 : 200;
                        int needStone = def.Cap == 1 ? 5 : 10;
                        if ((p.Value<int?>("hh") ?? 0) < evoMax)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Chưa đầy độ Hóa Hình."));
                            return true;
                        }
                        if (!RemoveBagItem(ch, EvolveStoneId, needStone))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: $"Cần {needStone} Hóa Hình Thạch."));
                            return true;
                        }
                        var nextDef = PetById[def.NextId];
                        p["k"] = nextDef.Id;
                        p["hh"] = 0;
                        if (ActivePets.TryGetValue(ch.Uid, out var rt) && rt.PetInstId == id)
                        {
                            rt.Def = nextDef;
                            ch.Zone?.ZoneHandler.Broadcast(new Message("linhsung", new { act = "ra", o = ch.Uid, k = nextDef.Ky }));
                        }
                        ch.Dirty = true;
                        h.PushState("linhsung_evo");
                        SendSnapAck(ch, rid, nowMs, $"Chúc mừng! Tiến hóa thành {nextDef.Name}!");
                        return true;
                    }

                case "linhsung.hoi":
                    {
                        string id = args.Value<string>("id") ?? "";
                        var p = ds.OfType<JObject>().FirstOrDefault(x => x.Value<string>("id") == id);
                        if (p == null)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không tìm thấy Linh Sủng."));
                            return true;
                        }
                        if (!RemoveBagItem(ch, FoodItemId, 1))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Cần 1 Linh Sủng Đan để hồi sức."));
                            return true;
                        }
                        p["gucDenMs"] = 0;
                        ch.Dirty = true;
                        h.PushState("linhsung_hoi");
                        SendSnapAck(ch, rid, nowMs, "Linh Sủng đã hồi phục hoàn toàn!");
                        return true;
                    }

                case "linhsung.khoa":
                    {
                        string id = args.Value<string>("id") ?? "";
                        var p = ds.OfType<JObject>().FirstOrDefault(x => x.Value<string>("id") == id);
                        if (p != null)
                        {
                            p["khoa"] = args.Value<bool?>("bat") ?? true;
                            ch.Dirty = true;
                        }
                        SendSnapAck(ch, rid, nowMs, null);
                        return true;
                    }

                case "linhsung.tha":
                    {
                        string id = args.Value<string>("id") ?? "";
                        var p = ds.OfType<JObject>().FirstOrDefault(x => x.Value<string>("id") == id);
                        if (p == null)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không tìm thấy Linh Sủng."));
                            return true;
                        }
                        if (p.Value<bool?>("khoa") == true)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Linh Sủng đang khóa."));
                            return true;
                        }
                        if (ls.Value<string>("ra") == id)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Hãy thu hồi Linh Sủng trước khi thả."));
                            return true;
                        }
                        ds.Remove(p);
                        ch.Dirty = true;
                        SendSnapAck(ch, rid, nowMs, "Đã phóng sinh Linh Sủng.");
                        return true;
                    }

                default:
                    return false;
            }
        }

        public static void TickZone(Zone zone, long nowMs)
        {
            if (zone == null || zone.Characters.IsEmpty) return;

            foreach (var ch in zone.Characters.Values)
            {
                if (ch.Downed) continue;
                if (!ActivePets.TryGetValue(ch.Uid, out var rt)) continue;
                if (rt.Mode == "di") continue; // Chế độ đi theo, không đánh
                if (nowMs - rt.LastCastMs < 3800) continue;

                double searchRange = rt.Mode == "thu" ? 160.0 : 250.0;
                var mob = zone.MonsterHandler.FindMonstersInRange(ch.X, ch.Y, searchRange)
                    .OrderBy(m => (m.X - ch.X) * (m.X - ch.X) + (m.Y - ch.Y) * (m.Y - ch.Y))
                    .FirstOrDefault();
                if (mob == null) continue;

                rt.LastCastMs = nowMs;
                int skillIdx = rt.Def.SkillIndices[rt.SkillCursor % rt.Def.SkillIndices.Length];
                rt.SkillCursor++;

                int petX = ch.X + (ch.Dir == 1 ? 24 : -24);
                int petY = ch.Y + 6;
                double dx = mob.X - petX, dy = mob.Y - petY;
                double angle = Math.Atan2(dy, dx);
                int dir4 = Math.Abs(dx) > Math.Abs(dy) ? (dx >= 0 ? 2 : 1) : (dy >= 0 ? 0 : 3);

                zone.ZoneHandler.Broadcast(new Message("linhsung", new
                {
                    act = "cast",
                    o = ch.Uid,
                    s = skillIdx,
                    x = petX,
                    y = petY,
                    tx = (int)Math.Round(mob.X),
                    ty = (int)Math.Round(mob.Y),
                    d = dir4,
                    a = Math.Round(angle, 3),
                    r = 180
                }));

                int realmIdx = Cache.Gi().GetRealm(ch.RealmId).Index;
                int dmg = Math.Max(12, (int)Math.Round((14 + realmIdx * 8 + rt.Level * 3) * (0.8 + rt.Def.Cap * 0.45)));
                zone.MonsterHandler.DamageMonster(ch, mob, dmg);
            }
        }

        private static void SendSnapAck(CharModel ch, int rid, long nowMs, string toast)
        {
            var snap = BuildClientSnapshot(ch, nowMs);
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: toast, extra: new Dictionary<string, object> { ["ls"] = snap }));
        }

        private static bool RemoveBagItem(CharModel ch, string itemId, int qty)
        {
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
