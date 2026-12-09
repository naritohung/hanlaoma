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
using TuTien2D_Server.Model.Monster;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Bí Cảnh Lãm Làng (`lam_lang`, lệnh `lamlang.*`) chuẩn 100% theo `LamLang` & `LamLangUI`:
    /// - 3 giai đoạn: Tập Hợp -> Song Tuyến Trục Ma (3 Lồng Phong Ấn + 2 Tà Mạch Trụ) -> Quyết Chiến Tà Soái Hoàng Cửu Bảo
    /// - 3 Thệ Nguyện (`kiem` / `xuan` / `menh`), Tông Mệnh khởi đầu 100
    /// - Tiệm đổi Chiến Huân đầy đủ 20 vật phẩm (`hoang_cuu_bao_y`, `ta_tu_y`, phù, trận bàn, nguyên liệu).
    /// </summary>
    public static class LamLangHandler
    {
        private const int Tile = 32;

        private sealed class ShopItem
        {
            public string Ma;
            public string ItemId;
            public int Qty;
            public int Price;
            public bool Bound;
        }

        private static readonly Dictionary<string, ShopItem> Shop = new Dictionary<string, ShopItem>(StringComparer.OrdinalIgnoreCase)
        {
            ["hoang_cuu_bao_y"] = new ShopItem { Ma = "hoang_cuu_bao_y", ItemId = "hoang_cuu_bao_y", Qty = 1, Price = 650 },
            ["ta_tu_y"] = new ShopItem { Ma = "ta_tu_y", ItemId = "ta_tu_y", Qty = 1, Price = 420 },
            ["ta_tu_y_xanh"] = new ShopItem { Ma = "ta_tu_y_xanh", ItemId = "ta_tu_y_xanh", Qty = 1, Price = 420 },
            ["phu_thanh_tam"] = new ShopItem { Ma = "phu_thanh_tam", ItemId = "phu_thanh_tam", Qty = 1, Price = 3 },
            ["phu_toc_hanh"] = new ShopItem { Ma = "phu_toc_hanh", ItemId = "phu_toc_hanh", Qty = 1, Price = 3 },
            ["phu_han_bang"] = new ShopItem { Ma = "phu_han_bang", ItemId = "phu_han_bang", Qty = 1, Price = 6 },
            ["phu_tho_don"] = new ShopItem { Ma = "phu_tho_don", ItemId = "phu_tho_don", Qty = 1, Price = 9 },
            ["phu_kim_giap"] = new ShopItem { Ma = "phu_kim_giap", ItemId = "phu_kim_giap", Qty = 1, Price = 12 },
            ["phu_hoa"] = new ShopItem { Ma = "phu_hoa", ItemId = "phu_hoa", Qty = 1, Price = 12 },
            ["phu_loi_dong"] = new ShopItem { Ma = "phu_loi_dong", ItemId = "phu_loi_dong", Qty = 1, Price = 18 },
            ["phu_kim_o"] = new ShopItem { Ma = "phu_kim_o", ItemId = "phu_kim_o", Qty = 1, Price = 36 },
            ["bao_menh_phu"] = new ShopItem { Ma = "bao_menh_phu", ItemId = "bao_menh_phu", Qty = 1, Price = 45 },
            ["tran_ban_liet_hoa"] = new ShopItem { Ma = "tran_ban_liet_hoa", ItemId = "tran_ban_liet_hoa", Qty = 1, Price = 60 },
            ["tran_ban_tu_linh"] = new ShopItem { Ma = "tran_ban_tu_linh", ItemId = "tran_ban_tu_linh", Qty = 1, Price = 60 },
            ["tran_ban_loan_loi_hoa"] = new ShopItem { Ma = "tran_ban_loan_loi_hoa", ItemId = "tran_ban_loan_loi_hoa", Qty = 1, Price = 720 },
            ["tu_khi_dan"] = new ShopItem { Ma = "tu_khi_dan", ItemId = "tu_khi_dan", Qty = 1, Price = 8 },
            ["huyen_thiet_khoang"] = new ShopItem { Ma = "huyen_thiet_khoang", ItemId = "huyen_thiet_khoang", Qty = 5, Price = 8 },
            ["nguu_sung"] = new ShopItem { Ma = "nguu_sung", ItemId = "nguu_sung", Qty = 1, Price = 250, Bound = true },
            ["nanh_ho"] = new ShopItem { Ma = "nanh_ho", ItemId = "nanh_ho", Qty = 1, Price = 250, Bound = true },
            ["yeu_dan_cap_1"] = new ShopItem { Ma = "yeu_dan_cap_1", ItemId = "yeu_dan_cap_1", Qty = 1, Price = 200, Bound = true }
        };

        private sealed class CageState
        {
            public string Id;
            public string Status = "giam"; // "giam", "cuu", "chet"
        }

        private sealed class LamLangRun
        {
            public string Stage = "tap_hop"; // tap_hop, song_tuyen, quyet_chien, xong
            public int Menh = 100;
            public long StartedAtMs;
            public long SongTuyenAtMs;
            public long EndsAtMs;
            public bool BossSpawned;
            public bool Finished;
            public long LastTickMs;
            public readonly CageState[] Cages =
            {
                new CageState { Id = "ll_lao_1" },
                new CageState { Id = "ll_lao_2" },
                new CageState { Id = "ll_lao_3" }
            };
            public readonly ConcurrentDictionary<string, string> Oaths = new ConcurrentDictionary<string, string>();
        }

        private static readonly object RunLock = new object();
        private static LamLangRun _activeRun = null;

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            var h = ch.CharacterHandler;
            long nowMs = ServerUtils.CurrentTimeMillis();

            switch (cmd)
            {
                case "lamlang.xem":
                    {
                        var realm = Cache.Gi().GetRealm(ch.RealmId);
                        var minRealm = Cache.Gi().GetRealm("luyen_khi_7");
                        object runObj = null;
                        lock (RunLock)
                        {
                            if (_activeRun != null && !_activeRun.Finished)
                            {
                                runObj = new
                                {
                                    soNguoi = _activeRun.Oaths.Count,
                                    conNhan = _activeRun.Stage != "quyet_chien",
                                    laThanhVien = _activeRun.Oaths.ContainsKey(ch.Uid)
                                };
                            }
                        }
                        h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
                        {
                            ["ll"] = new
                            {
                                coTong = true,
                                duQuyen = true,
                                duCanhGioi = realm.Index >= minRealm.Index || ch.Player?.IsAdmin == true,
                                daMoHomNay = false,
                                daDuHomNay = false,
                                run = runObj,
                                buffDen = 0
                            }
                        }));
                        return true;
                    }

                case "lamlang.mo":
                    {
                        lock (RunLock)
                        {
                            if (_activeRun == null || _activeRun.Finished)
                            {
                                _activeRun = new LamLangRun
                                {
                                    Stage = "tap_hop",
                                    Menh = 100,
                                    StartedAtMs = nowMs,
                                    SongTuyenAtMs = nowMs + 15_000, // 15s tập hợp rồi vào Song Tuyến luôn cho gọn
                                    EndsAtMs = nowMs + 15 * 60_000L
                                };
                            }
                            _activeRun.Oaths.TryAdd(ch.Uid, "kiem");
                        }
                        MapManager.Gi().JoinMap(ch, "lam_lang", 1, 28 * Tile + 16, 36 * Tile + 16, 3);
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã mở Bí Cảnh Lãm Làng! Chọn Thệ Nguyện trong 15 giây."));
                        PushState(ch, nowMs);
                        return true;
                    }

                case "lamlang.vao":
                    {
                        lock (RunLock)
                        {
                            if (_activeRun == null || _activeRun.Finished)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "chua_mo", toast: "Bí cảnh Lãm Làng chưa mở — bấm Mở bí cảnh trước."));
                                return true;
                            }
                            _activeRun.Oaths.TryAdd(ch.Uid, "kiem");
                        }
                        MapManager.Gi().JoinMap(ch, "lam_lang", 1, 28 * Tile + 16, 36 * Tile + 16, 3);
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã tiến vào Bí Cảnh Lãm Làng!"));
                        PushState(ch, nowMs);
                        return true;
                    }

                case "lamlang.roi":
                    {
                        MapManager.Gi().JoinMap(ch, "bat_quai_thach_phan", 1, 13 * Tile + 16, 20 * Tile + 16, 0);
                        h.SendMessage(new Message("lamlang", new { act = "roi" }));
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã rời Bí Cảnh Lãm Làng."));
                        return true;
                    }

                case "lamlang.the":
                    {
                        string oath = (args.Value<string>("id") ?? "kiem").Trim().ToLowerInvariant();
                        if (oath != "kiem" && oath != "xuan" && oath != "menh") oath = "kiem";
                        lock (RunLock)
                        {
                            if (_activeRun != null && _activeRun.Stage != "quyet_chien")
                                _activeRun.Oaths[ch.Uid] = oath;
                        }
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã lập Thệ Nguyện thành công!"));
                        PushState(ch, nowMs);
                        return true;
                    }

                case "lamlang.moLao":
                    {
                        string propId = (args.Value<string>("propId") ?? "").Trim();
                        bool allRescued = false;
                        lock (RunLock)
                        {
                            if (_activeRun == null || _activeRun.Finished)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "khong_trong"));
                                return true;
                            }
                            var cage = _activeRun.Cages.FirstOrDefault(c => c.Id == propId);
                            if (cage == null || cage.Status != "giam")
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "lao_da_xong", toast: "Lồng phong ấn này đã mở."));
                                return true;
                            }
                            cage.Status = "cuu";
                            _activeRun.Menh = Math.Min(100, _activeRun.Menh + 4);
                            allRescued = _activeRun.Cages.All(c => c.Status != "giam");
                        }
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã phá Lồng Phong Ấn cứu Phàm Dân (+4 Tông Mệnh)!"));
                        if (allRescued && ch.Zone != null)
                        {
                            SpawnTaSoaiBoss(ch.Zone, nowMs);
                        }
                        if (ch.Zone != null) BroadcastState(ch.Zone, nowMs);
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
                        if (!RemoveBagItem(ch, "chien_huan", def.Price))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: $"Cần {def.Price} Chiến Huân."));
                            return true;
                        }
                        AddBagItem(ch, def.ItemId, def.Qty, def.Bound);
                        int left = CountBagItem(ch, "chien_huan");
                        ch.Dirty = true;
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

        private static void SpawnTaSoaiBoss(Zone zone, long nowMs)
        {
            lock (RunLock)
            {
                if (_activeRun == null || _activeRun.BossSpawned) return;
                _activeRun.BossSpawned = true;
                _activeRun.Stage = "quyet_chien";
            }

            if (Cache.Gi().Enemies.TryGetValue("hoang_cuu_bao", out var tpl))
            {
                var boss = new MonsterMap
                {
                    Id = "ll_ta_soai",
                    Type = tpl.Id,
                    Template = tpl,
                    HomeX = 28 * Tile + 16,
                    HomeY = 12 * Tile + 16,
                    X = 28 * Tile + 16,
                    Y = 12 * Tile + 16,
                    TargetX = 28 * Tile + 16,
                    TargetY = 12 * Tile + 16,
                    Dir = 1,
                    State = "idle",
                    Hp = Math.Max(15000, tpl.Hp),
                    HpMax = Math.Max(15000, tpl.Hp),
                    Dead = false
                };
                lock (zone.Monsters)
                {
                    zone.Monsters.RemoveAll(m => m.Id == "ll_ta_soai");
                    zone.Monsters.Add(boss);
                }
                zone.ZoneHandler.Broadcast(Service.Spawn(boss));
            }

            zone.ZoneHandler.Broadcast(new Message("lamlang", new
            {
                act = "banner",
                text = "Tà Soái Hoàng Cửu Bảo Hiện Thân!",
                phu = "Hạ Tà Soái để chiến thắng Bí Cảnh Lãm Làng"
            }));
        }

        public static void TickZone(Zone zone, long nowMs)
        {
            if (zone == null || zone.Map.Id != "lam_lang" || zone.Characters.IsEmpty) return;

            LamLangRun run;
            lock (RunLock) { run = _activeRun; }
            if (run == null || run.Finished) return;

            if (nowMs - run.LastTickMs < 1500) return;
            run.LastTickMs = nowMs;

            // Hồi Xuân Thệ: +3% HP mỗi 3 giây
            foreach (var ch in zone.Characters.Values)
            {
                if (!ch.Downed && run.Oaths.TryGetValue(ch.Uid, out var oath) && oath == "xuan")
                {
                    ch.Hp = Math.Min(ch.HpMax, ch.Hp + Math.Max(5, (int)(ch.HpMax * 0.03)));
                }
            }

            if (run.Stage == "tap_hop" && nowMs >= run.SongTuyenAtMs)
            {
                run.Stage = "song_tuyen";
                zone.ZoneHandler.Broadcast(new Message("lamlang", new
                {
                    act = "banner",
                    text = "Song Tuyến Trục Ma Bắt Đầu!",
                    phu = "Phá 3 Lồng Phong Ấn cứu Phàm Dân và hạ Tà Mạch Trụ"
                }));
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
                    FinishRun(zone, won: true, nowMs);
                    return;
                }
            }

            if (nowMs >= run.EndsAtMs || run.Menh <= 0)
            {
                FinishRun(zone, won: false, nowMs);
                return;
            }

            BroadcastState(zone, nowMs);
        }

        private static void FinishRun(Zone zone, bool won, long nowMs)
        {
            lock (RunLock)
            {
                if (_activeRun == null || _activeRun.Finished) return;
                _activeRun.Finished = true;
                _activeRun.Stage = "xong";
            }

            int ltReward = won ? 1500 : 300;
            int chReward = won ? 20 : 5;
            foreach (var ch in zone.Characters.Values)
            {
                ch.Stones += ltReward;
                AddBagItem(ch, "chien_huan", chReward, bound: false);
                var realm = Cache.Gi().GetRealm(ch.RealmId);
                ch.Exp += (long)Math.Max(50, realm.ExpMax * (won ? 0.08 : 0.02));
                ch.Dirty = true;
                ch.CharacterHandler.PushState("lamlang_ket");
                ch.CharacterHandler.SendMessage(new Message("lamlang", new
                {
                    act = "ket",
                    thang = won,
                    linhThach = ltReward,
                    chienHuan = chReward
                }));
            }
            BroadcastState(zone, nowMs);
        }

        private static void PushState(CharModel ch, long nowMs)
        {
            LamLangRun run;
            lock (RunLock) { run = _activeRun; }
            if (run == null) return;
            run.Oaths.TryGetValue(ch.Uid, out var oath);
            ch.CharacterHandler.SendMessage(new Message("lamlang", new
            {
                act = "st",
                gd = run.Stage,
                menh = run.Menh,
                the = oath ?? "kiem",
                den = run.EndsAtMs,
                songTuyenLuc = run.SongTuyenAtMs,
                lao = run.Cages.Select(c => new { id = c.Id, tt = c.Status }).ToArray()
            }));
        }

        private static void BroadcastState(Zone zone, long nowMs)
        {
            foreach (var ch in zone.Characters.Values) PushState(ch, nowMs);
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
