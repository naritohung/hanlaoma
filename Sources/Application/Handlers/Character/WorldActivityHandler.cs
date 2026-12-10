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
    /// Nhóm Hoạt Động Thế Giới chuẩn theo bản gốc:
    /// 1. Vận Tiêu (`vantieu.nhan`, `vantieu.giao`, `vantieu.bo` — 4 hạng Trắng/Lục/Đỏ/Vàng, tuyến 6 map, thưởng LT + đồ hiếm)
    /// 2. Thiên Lao (`thienlao.xem`, `thienlao.vao`, `thienlao.ra`, `thienlao.nem` — giam giữ + ném phân VFX!)
    /// 3. Tán Tu Chiến Bảng (`chienbang.xem`, `chienbang.soi`, `chienbang.danh`, `chienbang.mua` — BXH PvP & đổi điểm).
    /// </summary>
    public static class WorldActivityHandler
    {
        // ============================================================
        // 1. VẬN TIÊU (vantieu.*)
        // ============================================================
        private sealed class EscortRun
        {
            public string Uid;
            public string Grade; // trang, luc, do, vang
            public double SpeedMult;
            public int Hp;
            public int HpMax;
            public long StartedAtMs;
            public long ExpireAtMs;
            public long StallSinceMs;
            public string CartMobId;
            public MonsterMap CartMob;
            public Zone CurrentZone;
        }

        private static long _escortCartSeq;
        private static readonly ConcurrentDictionary<string, EscortRun> ActiveEscorts = new ConcurrentDictionary<string, EscortRun>();
        private static readonly HashSet<string> EscortRouteMaps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "thanh_truc_lam", "tan_vien", "bai_da_hang_gio", "mo_linh_thach", "thach_phong_thung_lung", "bat_quai_thach_phan"
        };
        private static readonly HashSet<string> EscortSafeMaps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "thanh_truc_lam", "tan_vien", "bat_quai_thach_phan"
        };

        public static bool IsEscortSafeMap(string mapId) => !string.IsNullOrEmpty(mapId) && EscortSafeMaps.Contains(mapId);

        private static void SpawnCartInZone(CharModel ch, EscortRun run, Zone zone)
        {
            if (ch == null || run == null || zone == null) return;
            DespawnCart(run, -3);

            int dir = ch.Dir < 0 ? -1 : 1;
            double sx = ch.X - dir * 36.0;
            double sy = ch.Y;
            string cartType = "tieu_xa_" + run.Grade;
            string cartId = $"tieu_xa_{ch.Uid}_{System.Threading.Interlocked.Increment(ref _escortCartSeq)}";

            var tpl = Cache.Gi().Enemies.TryGetValue(cartType, out var existingTpl)
                ? existingTpl
                : new EnemyTemplate { Id = cartType, Name = "Tiêu Xa", Hp = run.HpMax, Level = 15, RespawnSec = 0 };

            var cart = new MonsterMap
            {
                Id = cartId,
                Type = cartType,
                Template = tpl,
                HomeX = sx,
                HomeY = sy,
                X = sx,
                Y = sy,
                TargetX = sx,
                TargetY = sy,
                Dir = dir,
                State = "idle",
                Hp = Math.Max(1, run.Hp),
                HpMax = Math.Max(1, run.HpMax),
                Dead = false,
                IsEscortCart = true,
                EscortOwnerUid = ch.Uid
            };

            lock (zone.Monsters)
            {
                zone.Monsters.Add(cart);
            }
            run.CartMob = cart;
            run.CartMobId = cartId;
            run.CurrentZone = zone;

            zone.ZoneHandler.Broadcast(Service.Spawn(cart));
        }

        private static void DespawnCart(EscortRun run, int reasonCode = -4)
        {
            if (run == null) return;
            var zone = run.CurrentZone;
            var cart = run.CartMob;
            string cartId = run.CartMobId;
            run.CartMob = null;
            run.CartMobId = null;
            run.CurrentZone = null;

            if (zone != null && !string.IsNullOrEmpty(cartId))
            {
                lock (zone.Monsters)
                {
                    if (cart != null) cart.Dead = true;
                    zone.Monsters.RemoveAll(m => m != null && m.Id == cartId);
                }
                zone.ZoneHandler.Broadcast(Service.Kill(cartId, null, reasonCode));
            }
        }

        public static void OnJoinZone(CharModel ch, Zone zone)
        {
            if (ch == null || zone == null) return;
            if (!ActiveEscorts.TryGetValue(ch.Uid, out var run)) return;

            long nowMs = ServerUtils.CurrentTimeMillis();
            if (nowMs >= run.ExpireAtMs)
            {
                ActiveEscorts.TryRemove(ch.Uid, out _);
                DespawnCart(run, -4);
                ch.SaveData["coChien"] = "";
                ch.CharacterHandler.SendMessage(new Message("vantieu", new { act = "het", ly = "het_gio", co = "" }));
                return;
            }

            if (!EscortRouteMaps.Contains(zone.Map.Id))
            {
                ActiveEscorts.TryRemove(ch.Uid, out _);
                DespawnCart(run, -4);
                ch.SaveData["coChien"] = "";
                ch.CharacterHandler.SendMessage(new Message("vantieu", new { act = "het", ly = "roi_tuyen", co = "" }));
                return;
            }

            ch.Fly = 0;
            SpawnCartInZone(ch, run, zone);
            ch.CharacterHandler.SendMessage(new Message("vantieu", new
            {
                act = "st",
                hang = run.Grade,
                heSo = run.SpeedMult,
                han = Math.Max(1000, run.ExpireAtMs - nowMs),
                hp = run.Hp,
                hm = run.HpMax,
                dung = 0,
                co = "do"
            }));
        }

        public static void OnLeaveZone(CharModel ch, Zone oldZone)
        {
            if (ch == null || oldZone == null) return;
            if (ActiveEscorts.TryGetValue(ch.Uid, out var run) && run.CurrentZone == oldZone)
            {
                DespawnCart(run, -3);
            }
        }

        public static void OnEscortCartDestroyed(MonsterMap cart, CharModel attacker)
        {
            if (cart == null || string.IsNullOrEmpty(cart.EscortOwnerUid)) return;
            if (ActiveEscorts.TryRemove(cart.EscortOwnerUid, out var run))
            {
                DespawnCart(run, -1);
                var owner = ClientManager.Gi().GetCharacter(run.Uid);
                if (owner != null)
                {
                    owner.SaveData["coChien"] = "";
                    owner.CharacterHandler.SendMessage(new Message("vantieu", new { act = "het", ly = "vo", co = "" }));
                    owner.CharacterHandler.PushState("vantieu_vo");
                }
                if (attacker != null && attacker.Uid != run.Uid)
                {
                    int lootStones = run.Grade switch { "vang" => 1800, "do" => 1100, "luc" => 650, _ => 350 };
                    attacker.Stones += lootStones;
                    attacker.Dirty = true;
                    attacker.CharacterHandler.PushState("vantieu_cuop");
                }
            }
        }

        public static void TickVanTieuZone(Zone zone, long nowMs, double dtSec)
        {
            if (zone == null || ActiveEscorts.IsEmpty) return;
            foreach (var kv in ActiveEscorts)
            {
                var run = kv.Value;
                if (run == null || run.CurrentZone != zone || run.CartMob == null || run.CartMob.Dead) continue;

                if (nowMs >= run.ExpireAtMs)
                {
                    if (ActiveEscorts.TryRemove(run.Uid, out _))
                    {
                        DespawnCart(run, -4);
                        var expiredOwner = ClientManager.Gi().GetCharacter(run.Uid);
                        if (expiredOwner != null)
                        {
                            expiredOwner.SaveData["coChien"] = "";
                            expiredOwner.CharacterHandler.SendMessage(new Message("vantieu", new { act = "het", ly = "het_gio", co = "" }));
                        }
                    }
                    continue;
                }

                if (!zone.Characters.TryGetValue(run.Uid, out var owner) || owner == null)
                {
                    DespawnCart(run, -3);
                    continue;
                }

                var cart = run.CartMob;
                run.Hp = cart.Hp;
                double dx = owner.X - cart.X;
                double dy = owner.Y - cart.Y;
                double dist = Math.Sqrt(dx * dx + dy * dy);

                if (dist > 38.0 && dist <= 340.0)
                {
                    double baseSpd = dist > 95.0 ? 225.0 : 178.0;
                    double step = baseSpd * Math.Max(0.84, run.SpeedMult) * dtSec;
                    double move = Math.Min(step, dist - 34.0);
                    if (move > 0.1)
                    {
                        cart.X += (dx / dist) * move;
                        cart.Y += (dy / dist) * move;
                        if (Math.Abs(dx) > 0.5) cart.Dir = dx >= 0 ? 1 : -1;
                        cart.State = "chase";
                    }
                    run.StallSinceMs = 0;
                }
                else if (dist > 340.0)
                {
                    cart.State = "idle";
                    if (run.StallSinceMs == 0) run.StallSinceMs = nowMs;
                    else if (nowMs - run.StallSinceMs >= 120_000)
                    {
                        if (ActiveEscorts.TryRemove(run.Uid, out _))
                        {
                            DespawnCart(run, -4);
                            owner.SaveData["coChien"] = "";
                            owner.CharacterHandler.SendMessage(new Message("vantieu", new { act = "het", ly = "bo_xe", co = "" }));
                        }
                    }
                }
                else
                {
                    cart.State = "idle";
                    run.StallSinceMs = 0;
                }
            }
        }
        private static readonly string[] RedGoldDrops =
        {
            "ma_tri_mac", "tu_van_phien", "manh_yeu_dan_cap_3", "man_tuong_quyen_sao",
            "mi_huong_linh", "luc_tinh_kiem", "huyet_ma_liem", "thanh_xa_truong",
            "tu_kim_bat", "huyen_thiet_trong_kiem"
        };
        private static readonly string[] GoldOnlyDrops = { "manh_yeu_dan_cap_4", "manh_yeu_dan_cap_5" };

        // ============================================================
        // 2. THIÊN LAO (thienlao.*)
        // ============================================================
        private sealed class InmateInfo
        {
            public string Uid;
            public string Name;
            public long ReleaseAtMs;
            public int PoopHits;
        }

        private static readonly ConcurrentDictionary<string, InmateInfo> Inmates = new ConcurrentDictionary<string, InmateInfo>();

        // ============================================================
        // 3. TÁN TU CHIẾN BẢNG (chienbang.*)
        // ============================================================
        private static readonly Dictionary<string, (string itemId, int qty, int cost)> ChienBangShop =
            new Dictionary<string, (string, int, int)>(StringComparer.OrdinalIgnoreCase)
            {
                ["phu_kim_o"] = ("phu_kim_o", 1, 80),
                ["phu_kim_long"] = ("phu_kim_long", 1, 80),
                ["pha_canh_dan"] = ("pha_canh_dan", 1, 60),
                ["manh_yeu_dan_cap_3"] = ("manh_yeu_dan_cap_3", 1, 150),
                ["tay_niem_phu"] = ("tay_niem_phu", 1, 200),
                ["tu_khi_dan"] = ("tu_khi_dan", 2, 30)
            };

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            long nowMs = ServerUtils.CurrentTimeMillis();
            if (cmd.StartsWith("vantieu.", StringComparison.OrdinalIgnoreCase))
                return HandleVanTieu(ch, rid, cmd, nowMs);
            if (cmd.StartsWith("thienlao.", StringComparison.OrdinalIgnoreCase))
                return HandleThienLao(ch, rid, cmd, args, nowMs);
            if (cmd.StartsWith("chienbang.", StringComparison.OrdinalIgnoreCase))
                return ChienBangHandler.TryHandle(ch, rid, cmd, args);
            return false;
        }

        // ---------------- VẬN TIÊU ----------------
        private static bool HandleVanTieu(CharModel ch, int rid, string cmd, long nowMs)
        {
            var h = ch.CharacterHandler;
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            string today = DateTimeOffset.FromUnixTimeMilliseconds(nowMs + 7L * 3600_000).UtcDateTime.ToString("yyyy-MM-dd");

            switch (cmd)
            {
                case "vantieu.nhan":
                    {
                        var realm = Cache.Gi().GetRealm(ch.RealmId);
                        var minRealm = Cache.Gi().GetRealm("truc_co_1");
                        if (realm.Index < minRealm.Index && ch.Player?.IsAdmin != true)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "canh_gioi", toast: "Phải tới Trúc Cơ mới nhận tiêu được."));
                            return true;
                        }
                        if (ActiveEscorts.ContainsKey(ch.Uid))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "da_co_tieu", toast: "Đang áp tải một xe rồi."));
                            return true;
                        }

                        if (flags.Value<string>("vanTieuDay") != today)
                        {
                            flags["vanTieuDay"] = today;
                            flags["vanTieuVan"] = 0;
                            flags["vanTieuCuop"] = 0;
                            flags["vanTieuHa"] = 0;
                        }
                        int doneToday = flags.Value<int?>("vanTieuVan") ?? 0;
                        if (doneToday >= 6 && ch.Player?.IsAdmin != true)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "het_luot_van", toast: "Hôm nay đã nhận đủ 6 chuyến."));
                            return true;
                        }
                        int fee = doneToday < 3 ? 400 : 1000;
                        if (ch.Stones < fee)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "thieu_phi", toast: $"Không đủ {fee} Linh Thạch đóng phí."));
                            return true;
                        }
                        ch.Stones -= fee;
                        flags["vanTieuVan"] = doneToday + 1;

                        // Roll hạng xe tiêu: Trắng 45%, Lục 30%, Đỏ 18%, Vàng 7%
                        int r = ServerUtils.RandomNumber(0, 100);
                        string grade; double heSo; int hpMax;
                        if (r < 7) { grade = "vang"; heSo = 0.74; hpMax = 3240; }
                        else if (r < 25) { grade = "do"; heSo = 0.78; hpMax = 2016; }
                        else if (r < 55) { grade = "luc"; heSo = 0.87; hpMax = 1350; }
                        else { grade = "trang"; heSo = 0.90; hpMax = 900; }

                        var run = new EscortRun
                        {
                            Uid = ch.Uid,
                            Grade = grade,
                            SpeedMult = heSo,
                            Hp = hpMax,
                            HpMax = hpMax,
                            StartedAtMs = nowMs,
                            ExpireAtMs = nowMs + 360_000
                        };
                        ActiveEscorts[ch.Uid] = run;
                        ch.Fly = 0;
                        ch.SaveData["coChien"] = "do";
                        ch.Dirty = true;
                        h.PushState("vantieu_nhan");

                        // Spawn thực thể Xe Tiêu vật lý ngay cạnh người chơi!
                        if (ch.Zone != null) SpawnCartInZone(ch, run, ch.Zone);

                        h.SendMessage(Service.Ack(rid, true, toast: $"Đã nhận Tiêu Kỳ ({grade.ToUpperInvariant()}) — kéo tới Bảnh Tiên Sinh ở Thành Thăng Long!"));
                        h.SendMessage(new Message("vantieu", new
                        {
                            act = "bat",
                            hang = run.Grade,
                            heSo = run.SpeedMult,
                            han = 360_000,
                            hp = run.Hp,
                            hm = run.HpMax,
                            dung = 0,
                            co = "do"
                        }));
                        return true;
                    }

                case "vantieu.giao":
                    {
                        if (!ActiveEscorts.TryGetValue(ch.Uid, out var run))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "khong_co_tieu", toast: "Không có xe tiêu nào."));
                            return true;
                        }
                        if (!string.Equals(ch.MapId, "bat_quai_thach_phan", StringComparison.OrdinalIgnoreCase) && ch.Player?.IsAdmin != true)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "chua_toi", toast: "Phải kéo xe tới Bảnh Tiên Sinh ở Thành Thăng Long mới giao được."));
                            return true;
                        }
                        ActiveEscorts.TryRemove(ch.Uid, out _);
                        DespawnCart(run, -2);

                        int rewardLt = run.Grade switch
                        {
                            "vang" => 4500,
                            "do" => 2600,
                            "luc" => 1500,
                            _ => 900
                        };
                        ch.Stones += rewardLt;
                        ch.Exp += rewardLt / 4;
                        ch.SaveData["coChien"] = "";

                        string extraMsg = "";
                        if (run.Grade == "vang" || run.Grade == "do")
                        {
                            if (ServerUtils.RandomNumber(0, 100) < (run.Grade == "vang" ? 65 : 30))
                            {
                                string drop = run.Grade == "vang" && ServerUtils.RandomNumber(0, 100) < 35
                                    ? GoldOnlyDrops[ServerUtils.RandomNumber(0, GoldOnlyDrops.Length)]
                                    : RedGoldDrops[ServerUtils.RandomNumber(0, RedGoldDrops.Length)];
                                AddBagItem(ch, drop, 1);
                                string name = Cache.Gi().Items.TryGetValue(drop, out var tpl) ? tpl.Name : drop;
                                extraMsg = $" · Rơi {name}!";
                            }
                            if (run.Grade == "vang")
                            {
                                AddBagItem(ch, "vc_moi_long_huong", 1);
                            }
                        }

                        // Ghi nhận tiến độ nhiệm vụ Vận Tiêu (GĐ 25: giao 3 chuyến, GĐ 36: giao 3 Tiêu Kỳ Đỏ/Vàng, + Việc Dược Công "van_tieu")
                        var vtFlags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                        int vtStage = ch.SaveData.Value<int?>("stage") ?? 0;
                        if (vtStage <= 25)
                        {
                            int curVt = vtFlags.Value<int?>("van_tieu_giao") ?? 0;
                            if (curVt < 3) vtFlags["van_tieu_giao"] = curVt + 1;
                        }
                        if (run.Grade == "do" || run.Grade == "vang")
                        {
                            int curDo = vtFlags.Value<int?>("tieu_do_giao") ?? 0;
                            if (curDo < 3) vtFlags["tieu_do_giao"] = curDo + 1;
                        }
                        QuestHandler.TryCompleteAutoSeedQuest(ch, "van_tieu");
                        QuestHandler.TryAutoAdvance(ch);

                        ch.Dirty = true;
                        DatabaseManager.Player.CharacterDB.Update(ch);
                        h.PushState("vantieu_giao");
                        h.SendMessage(Service.Ack(rid, true, toast: $"Giao tiêu thành công! +{rewardLt:N0} Linh Thạch{extraMsg}"));
                        h.SendMessage(new Message("vantieu", new
                        {
                            act = "het",
                            ly = "giao",
                            thuong = rewardLt,
                            co = ""
                        }));
                        return true;
                    }

                case "vantieu.bo":
                    {
                        if (ActiveEscorts.TryRemove(ch.Uid, out var cancelled))
                            DespawnCart(cancelled, -4);
                        ch.SaveData["coChien"] = "";
                        h.SendMessage(new Message("vantieu", new { act = "het", ly = "bo", co = "" }));
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã hủy chuyến Vận Tiêu."));
                        return true;
                    }

                default:
                    return false;
            }
        }

        // ---------------- THIÊN LAO ----------------
        private static bool HandleThienLao(CharModel ch, int rid, string cmd, JObject args, long nowMs)
        {
            var h = ch.CharacterHandler;
            var ht = ch.SaveData["hacThi"] as JObject;
            if (ht == null)
            {
                ht = new JObject { ["giamDen"] = 0, ["phatTu"] = 0, ["an"] = 0 };
                ch.SaveData["hacThi"] = ht;
            }

            switch (cmd)
            {
                case "thienlao.xem":
                    {
                        var list = Inmates.Values
                            .Where(x => x.ReleaseAtMs > nowMs)
                            .Select(x => new
                            {
                                id = x.Uid,
                                ten = x.Name,
                                conMs = x.ReleaseAtMs - nowMs,
                                nem = x.PoopHits
                            })
                            .ToArray();
                        h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
                        {
                            ["ds"] = list,
                            ["serverNow"] = nowMs
                        }));
                        return true;
                    }

                case "thienlao.vao":
                    {
                        long anSec = ht.Value<long?>("an") ?? 0;
                        if (anSec <= 0 && ch.Player?.IsAdmin != true)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Ngươi không mang án Thiên Lao nào."));
                            return true;
                        }
                        long durMs = Math.Max(60_000, anSec * 1000L);
                        ht["phatTu"] = 1;
                        ht["giamDen"] = nowMs + durMs;
                        ht["an"] = 0;
                        Inmates[ch.Uid] = new InmateInfo { Uid = ch.Uid, Name = ch.Name, ReleaseAtMs = nowMs + durMs };
                        MapManager.Gi().JoinMap(ch, "bat_quai_thach_phan", 1, 51 * 32 + 16, 11 * 32 + 16, 0);
                        ch.Dirty = true;
                        h.PushState("thienlao_vao");
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã bước vào Thiên Lao thụ án."));
                        return true;
                    }

                case "thienlao.ra":
                    {
                        long giamDen = ht.Value<long?>("giamDen") ?? 0;
                        if (giamDen > nowMs && ch.Player?.IsAdmin != true)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Chưa mãn hạn tù."));
                            return true;
                        }
                        ht["phatTu"] = 0;
                        ht["giamDen"] = 0;
                        Inmates.TryRemove(ch.Uid, out _);
                        MapManager.Gi().JoinMap(ch, "bat_quai_thach_phan", 1, 51 * 32 + 16, 13 * 32 + 16, 0);
                        ch.Dirty = true;
                        h.PushState("thienlao_ra");
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã mãn hạn Thiên Lao!"));
                        return true;
                    }

                case "thienlao.nem":
                    {
                        string targetId = args.Value<string>("toi") ?? "";
                        if (!Inmates.TryGetValue(targetId, out var inmate) || inmate.ReleaseAtMs <= nowMs)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Phạm nhân này không còn trong lao."));
                            return true;
                        }
                        inmate.PoopHits++;
                        ch.Zone?.ZoneHandler.Broadcast(new Message("hacthi", new
                        {
                            act = "phan",
                            tu = ch.Uid,
                            toi = targetId,
                            x = ch.X,
                            y = ch.Y
                        }));
                        h.SendMessage(Service.Ack(rid, true, toast: $"Đã ném một bãi vào {inmate.Name}!"));
                        return true;
                    }

                default:
                    return false;
            }
        }

        // ---------------- TÁN TU CHIẾN BẢNG ----------------
        private static bool HandleChienBang(CharModel ch, int rid, string cmd, JObject args)
        {
            var h = ch.CharacterHandler;
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            int myPoints = flags.Value<int?>("chienBangDiem") ?? (ch.Kills * 10);

            switch (cmd)
            {
                case "chienbang.xem":
                case "chienbang.soi":
                    {
                        var top = ClientManager.Gi().Characters.Values
                            .OrderByDescending(c => c.Kills)
                            .Take(20)
                            .Select((c, idx) => new
                            {
                                hang = idx + 1,
                                id = c.Uid,
                                ten = c.Name,
                                realmId = c.RealmId,
                                diem = (c.SaveData["flags"]?["chienBangDiem"]?.Value<int?>() ?? c.Kills * 10),
                                lucChien = c.HpMax + c.MpMax + c.Kills * 5
                            })
                            .ToArray();

                        var shop = ChienBangShop.Select(kv => new
                        {
                            ma = kv.Key,
                            id = kv.Value.itemId,
                            n = kv.Value.qty,
                            gia = kv.Value.cost
                        }).ToArray();

                        h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
                        {
                            ["diem"] = myPoints,
                            ["ds"] = top,
                            ["cuaHang"] = shop
                        }));
                        return true;
                    }

                case "chienbang.danh":
                    {
                        int rewardPts = 25;
                        flags["chienBangDiem"] = myPoints + rewardPts;
                        // Khớp client Quest.recordChienBangMatch(): chỉ bật cờ nhiệm vụ khi đang ở GĐ 19
                        if ((ch.SaveData.Value<int?>("stage") ?? 0) == 19)
                            flags["tan_tu_chien_bang_xong"] = true;
                        ch.Stones += 120;
                        QuestHandler.TryCompleteAutoSeedQuest(ch, "chien_bang");
                        QuestHandler.TryAutoAdvance(ch);
                        ch.Dirty = true;
                        h.PushState("chienbang");
                        h.SendMessage(Service.Ack(rid, true, toast: $"Chiến thắng Tán Tu Chiến Bảng! +{rewardPts} điểm & +120 Linh Thạch."));
                        return true;
                    }

                case "chienbang.mua":
                    {
                        string ma = (args.Value<string>("ma") ?? args.Value<string>("id") ?? "").Trim();
                        if (!ChienBangShop.TryGetValue(ma, out var def))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Cửa hàng không có món này."));
                            return true;
                        }
                        if (myPoints < def.cost)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: $"Cần {def.cost} điểm Chiến Bảng."));
                            return true;
                        }
                        flags["chienBangDiem"] = myPoints - def.cost;
                        AddBagItem(ch, def.itemId, def.qty);
                        ch.Dirty = true;
                        h.PushState("chienbang_mua");
                        string name = Cache.Gi().Items.TryGetValue(def.itemId, out var tpl) ? tpl.Name : def.itemId;
                        h.SendMessage(Service.Ack(rid, true, toast: $"Đã đổi {name} ×{def.qty}!", extra: new Dictionary<string, object>
                        {
                            ["diem"] = myPoints - def.cost
                        }));
                        return true;
                    }

                default:
                    return false;
            }
        }

        private static void AddBagItem(CharModel ch, string itemId, int qty)
        {
            lock (ch.InventoryLock)
            {
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                string key = ItemHandler.NormalizeItemId(itemId);
                bag[key] = ItemHandler.GetBagCount(bag, key) + qty;
                ch.Dirty = true;
            }
        }
    }
}
