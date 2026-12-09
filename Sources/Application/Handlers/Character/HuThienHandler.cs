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
using TuTien2D_Server.Model.Map;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Phó Bản Hư Thiên Điện / Sỹ Sách Điện 4 tầng (`hu_thien_1`..`hu_thien_4`, lệnh `huthien.*`):
    /// - Ải 1 Dược Viên: nhặt 3 Sỹ Sách Ngọc Phù (`htd_ngoc_phu`) mở cửa sang Ải 2
    /// - Ải 2 Băng Hỏa Trận: phá Trụ Băng + Trụ Hỏa mở hàng rào + Vòng Xoáy vào Ải 3/4
    /// - Ải 3 Nội Điện & Ải 4 Mật Thất: săn bảo vật `DO_CONG_BO` + phá Hư Thiên Đỉnh (`htd_dinh`).
    /// </summary>
    public static class HuThienHandler
    {
        private const int Tile = 32;
        private const int NeedNgocPhu = 3;

        private static readonly string[] KhoRewards =
        {
            "truc_co_dan", "manh_yeu_dan_cap_3", "tran_ban_loan_loi_hoa", "tran_ban_tu_tuong",
            "bi_tich_xich_ma_hoa_than", "bi_tich_kim_cuong_hoa_than", "than_kiem_y", "tuyet_son_kiem_y",
            "xich_viem_song_kich", "bach_loi_tien", "sao_ngoc_luu", "phi_dao", "huyet_ma_liem",
            "luc_phi_kiem", "dong_hoang_chung", "hac_tien", "luc_tinh_kiem", "tu_van_phien"
        };

        private static readonly string[] DinhRewards =
        {
            "bi_tich_loi_thuong_quan_dia", "bi_tich_ngu_loi_thuong_vu", "thu_tuong_giap",
            "hoang_lan_giap", "phong_song_duc", "quy_tuc_thuy_chau", "hang_tran_dan", "dinh_co_dan",
            "hoa_kim_thuong", "hoang_loi_thuong", "bich_linh_ho", "huyen_bang_kinh"
        };

        private static readonly string[] MapIds = { "hu_thien_1", "hu_thien_2", "hu_thien_3", "hu_thien_4" };

        private sealed class RunState
        {
            public int NgocPhuCollected;
            public bool Ai1Open;
            public bool RaoOpen;
            public long StartedAtMs;
            public long EndsAtMs;
            public long LastTickMs;
            public readonly ConcurrentDictionary<string, int> Kills = new ConcurrentDictionary<string, int>();
            public readonly ConcurrentDictionary<string, int> LootCount = new ConcurrentDictionary<string, int>();
        }

        private static readonly object StateLock = new object();
        private static readonly RunState CurrentRun = new RunState
        {
            StartedAtMs = ServerUtils.CurrentTimeMillis(),
            EndsAtMs = ServerUtils.CurrentTimeMillis() + 3600_000L
        };

        public static bool IsHuThienMap(string mapId) =>
            !string.IsNullOrEmpty(mapId) && MapIds.Contains(mapId, StringComparer.OrdinalIgnoreCase);

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            var h = ch.CharacterHandler;
            long nowMs = ServerUtils.CurrentTimeMillis();

            switch (cmd)
            {
                case "huthien.xem":
                    {
                        var st = BuildStatusObject(ch, nowMs);
                        h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["ht"] = st }));
                        return true;
                    }

                case "huthien.vao":
                    {
                        var realm = Cache.Gi().GetRealm(ch.RealmId);
                        var minRealm = Cache.Gi().GetRealm("luyen_khi_7");
                        if (realm.Index < minRealm.Index && ch.Player?.IsAdmin != true)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "chua_du_canh_gioi", toast: "Cần Luyện Khí tầng 7 trở lên."));
                            return true;
                        }

                        lock (StateLock)
                        {
                            if (nowMs >= CurrentRun.EndsAtMs)
                            {
                                CurrentRun.NgocPhuCollected = 0;
                                CurrentRun.Ai1Open = false;
                                CurrentRun.RaoOpen = false;
                                CurrentRun.StartedAtMs = nowMs;
                                CurrentRun.EndsAtMs = nowMs + 30 * 60_000L;
                                CurrentRun.Kills.Clear();
                                CurrentRun.LootCount.Clear();
                            }
                        }

                        MapManager.Gi().JoinMap(ch, "hu_thien_1", 1, 6 * Tile + 16, 20 * Tile + 16, 2);
                        SpawnStage1Drops(ch.Zone, nowMs);
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã bước vào Hư Thiên Điện · Ải 1 Dược Viên!"));
                        PushStatus(ch, nowMs);
                        return true;
                    }

                case "huthien.roi":
                    {
                        MapManager.Gi().JoinMap(ch, "dong_mach_ngam", 1, 21 * Tile + 16, 15 * Tile + 16, 0);
                        h.SendMessage(new Message("huthien", new { act = "roi" }));
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã rời khỏi Hư Thiên Điện."));
                        return true;
                    }

                case "huthien.nhat":
                    {
                        HandlePickTreasure(ch, rid, args.Value<string>("id"), nowMs);
                        return true;
                    }

                default:
                    return false;
            }
        }

        private static void SpawnStage1Drops(Zone zone, long nowMs)
        {
            if (zone == null || zone.Map.Id != "hu_thien_1") return;
            if (zone.Loots.Values.Any(l => l.ItemId == "htd_ngoc_phu")) return;

            var spots = new[] { (18, 12), (34, 18), (48, 26), (26, 28), (42, 10) };
            foreach (var (tx, ty) in spots)
            {
                var loot = new GroundLoot
                {
                    Id = "ht_np_" + Guid.NewGuid().ToString("N").Substring(0, 6),
                    ItemId = "htd_ngoc_phu",
                    Qty = 1,
                    X = tx * Tile + 16,
                    Y = ty * Tile + 16,
                    ExpireAtMs = nowMs + 1800_000L
                };
                zone.Loots[loot.Id] = loot;
                zone.ZoneHandler.Broadcast(Service.Loot(new[] { loot.ToWireObject() }));
            }
        }

        private static void HandlePickTreasure(CharModel ch, int rid, string lootId, long nowMs)
        {
            var h = ch.CharacterHandler;
            if (ch.Zone == null || !IsHuThienMap(ch.MapId))
            {
                h.SendMessage(Service.Ack(rid, false, why: "khong_trong", toast: "Không ở trong Hư Thiên Điện."));
                return;
            }

            if (!string.IsNullOrEmpty(lootId) && ch.Zone.Loots.TryRemove(lootId, out var loot))
            {
                ch.Zone.ZoneHandler.Broadcast(Service.LootGone(loot.Id, ch.Uid));
                if (loot.ItemId == "htd_ngoc_phu")
                {
                    bool justOpened = false;
                    int count;
                    lock (StateLock)
                    {
                        CurrentRun.NgocPhuCollected++;
                        count = CurrentRun.NgocPhuCollected;
                        if (!CurrentRun.Ai1Open && count >= NeedNgocPhu)
                        {
                            CurrentRun.Ai1Open = true;
                            justOpened = true;
                        }
                    }

                    AddItem(ch, "htd_ngoc_phu", 1);
                    h.PushState("huthien_ngocphu");
                    h.SendMessage(Service.Ack(rid, true));
                    h.SendMessage(new Message("huthien", new
                    {
                        act = "nhat",
                        hiem = false,
                        text = $"Nhặt Sỹ Sách Ngọc Phù ({count}/{NeedNgocPhu})"
                    }));
                    if (justOpened)
                    {
                        ch.Zone.ZoneHandler.Broadcast(new Message("huthien", new
                        {
                            act = "banner",
                            text = "Cửa Ải 1 Đã Mở!",
                            phu = "Tiến sang Ải 2 · Băng Hỏa Trận"
                        }));
                    }
                    BroadcastStatusToZone(ch.Zone, nowMs);
                    return;
                }

                AddItem(ch, loot.ItemId, loot.Qty);
                h.PushState("huthien_nhat");
                string itemName = Cache.Gi().Items.TryGetValue(loot.ItemId, out var tpl) ? tpl.Name : loot.ItemId;
                h.SendMessage(Service.Ack(rid, true));
                h.SendMessage(new Message("huthien", new { act = "nhat", hiem = true, text = $"{itemName} ×{loot.Qty}" }));
                return;
            }

            // Nhặt bảo vật ngẫu nhiên theo tầng (Ải 3 / Ải 4)
            string[] pool = ch.MapId == "hu_thien_4" ? DinhRewards : KhoRewards;
            string rewardId = pool[ServerUtils.RandomNumber(0, pool.Length)];
            AddItem(ch, rewardId, 1);
            ch.Stones += 150;
            ch.Dirty = true;
            h.PushState("huthien_kho");
            string name = Cache.Gi().Items.TryGetValue(rewardId, out var t2) ? t2.Name : rewardId;
            h.SendMessage(Service.Ack(rid, true));
            h.SendMessage(new Message("huthien", new { act = "nhat", hiem = ch.MapId == "hu_thien_4", text = $"{name} + 150 Linh Thạch" }));
        }

        public static void TickZone(Zone zone, long nowMs)
        {
            if (zone == null || !IsHuThienMap(zone.Map.Id) || zone.Characters.IsEmpty) return;

            lock (StateLock)
            {
                if (nowMs - CurrentRun.LastTickMs < 2000) return;
                CurrentRun.LastTickMs = nowMs;

                // Kiểm tra Trụ Băng & Trụ Hỏa ở Ải 2
                if (zone.Map.Id == "hu_thien_2" && !CurrentRun.RaoOpen)
                {
                    bool bangAlive, hoaAlive;
                    lock (zone.Monsters)
                    {
                        bangAlive = zone.Monsters.Any(m => !m.Dead && m.Type == "htd_tru_bang");
                        hoaAlive = zone.Monsters.Any(m => !m.Dead && m.Type == "htd_tru_hoa");
                    }
                    if (!bangAlive && !hoaAlive)
                    {
                        CurrentRun.RaoOpen = true;
                        zone.ZoneHandler.Broadcast(new Message("huthien", new
                        {
                            act = "banner",
                            text = "Hàng Rào Băng Hỏa Đã Sụp!",
                            phu = "Vòng Xoáy dẫn sang Nội Điện đã mở"
                        }));
                    }
                }
            }

            BroadcastStatusToZone(zone, nowMs);
        }

        private static object BuildStatusObject(CharModel ch, long nowMs)
        {
            int np;
            bool ai1, rao;
            long start, end;
            lock (StateLock)
            {
                np = CurrentRun.NgocPhuCollected;
                ai1 = CurrentRun.Ai1Open;
                rao = CurrentRun.RaoOpen;
                start = CurrentRun.StartedAtMs;
                end = CurrentRun.EndsAtMs;
            }
            return new
            {
                act = "st",
                serverNow = nowMs,
                gd = "MO",
                coBang = true,
                dangTrong = IsHuThienMap(ch.MapId),
                ky = new
                {
                    id = "htd:live",
                    baoLuc = start - 60_000,
                    batDauLuc = start,
                    dongCuaLuc = end,
                    ketThucLuc = end
                },
                doi = new { moAi1 = ai1, ngocPhu = np, can = NeedNgocPhu },
                ai2 = new
                {
                    rao,
                    tru = new[]
                    {
                        new { song = !rao, hp = rao ? 0 : 100 },
                        new { song = !rao, hp = rao ? 0 : 100 }
                    },
                    xoay = rao ? new { tx = 48, ty = 18, den = end } : null
                },
                luat = new { canNgocPhu = NeedNgocPhu },
                bang = Array.Empty<object>(),
                cam = new { },
                toi = new { hoiSinhDen = 0 }
            };
        }

        private static void PushStatus(CharModel ch, long nowMs) =>
            ch.CharacterHandler.SendMessage(new Message("huthien", BuildStatusObject(ch, nowMs)));

        private static void BroadcastStatusToZone(Zone zone, long nowMs)
        {
            foreach (var ch in zone.Characters.Values)
                PushStatus(ch, nowMs);
        }

        private static void AddItem(CharModel ch, string itemId, int qty)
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
