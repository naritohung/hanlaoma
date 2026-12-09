using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Model.Data;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Quản lý Nông Trại / Dược Viên hoàn toàn phía Server.
    /// Khớp 100% tên ô đất (`plot_1`..`plot_10`), thời gian lứa đầu GĐ 8 (15 giây),
    /// tỉ lệ tưới nước `wet / grow` và khóa đồ (`khoa`) với client Farm.
    /// </summary>
    public static class FarmHandler
    {
        private static readonly string[] PlotIds =
        {
            "plot_1", "plot_2", "plot_3", "plot_4", "plot_5",
            "plot_6", "plot_7", "plot_8", "plot_9", "plot_10"
        };

        private static long CalcGrowDurationMs(CharModel ch, SeedTemplate seed)
        {
            int stage = ch.SaveData.Value<int?>("stage") ?? 0;
            // Giai đoạn 8 (lứa đầu tiên trong Dược Viên): client dùng GIAY_LUA_DAU = 15 giây cho Linh Diệp & Huyết Thảo
            if (stage == 8 && (seed.Seed == "hat_linh_diep" || seed.Seed == "hat_huyet_thao"))
            {
                return 15_000L;
            }
            return Math.Max(15, seed.GrowSec) * 1000L;
        }

        private static bool ApplyWaterToPlot(JObject plot, long now)
        {
            if (plot == null || plot.Value<bool?>("wet") == true) return false;
            var seedId = plot.Value<string>("seed") ?? "";
            double ratio = 0.2;
            if (Cache.Gi().Seeds.TryGetValue(seedId, out var seed) && seed.GrowSec > 0 && seed.WetSec > 0)
            {
                ratio = Math.Clamp((double)seed.WetSec / seed.GrowSec, 0.1, 0.9);
            }
            long plantedAt = plot.Value<long?>("at") ?? now;
            long curDur = plot.Value<long?>("dur") ?? 300_000L;
            long elapsed = Math.Max(0L, now - plantedAt);
            long remain = Math.Max(0L, curDur - elapsed);
            // Khớp chính xác công thức client: n.dur = elapsed + Math.round(remain * (wet / grow))
            plot["dur"] = elapsed + (long)Math.Round(remain * ratio);
            plot["wet"] = true;
            return true;
        }

        private static string NormalizePlotId(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            var s = raw.Trim();
            if (int.TryParse(s, out int n) && n >= 1 && n <= 10) return "plot_" + n;
            return s;
        }

        private static bool TryGetSeedDef(string seedId, out SeedTemplate seed)
        {
            if (Cache.Gi().Seeds.TryGetValue(seedId, out seed)) return true;
            if (string.Equals(seedId, "nam_linh_chi", StringComparison.OrdinalIgnoreCase))
            {
                seed = new SeedTemplate { Seed = "nam_linh_chi", Crop = "van_nien_linh_chi", GrowSec = 360_000, WetSec = 180_000, Tier = "Thiên phẩm" };
                return true;
            }
            seed = null;
            return false;
        }

        public static void HandleSow(CharModel ch, int rid, string plotId, string seedId)
        {
            plotId = NormalizePlotId(plotId);
            seedId = ItemHandler.NormalizeItemId(seedId);
            if (string.IsNullOrWhiteSpace(plotId) || string.IsNullOrWhiteSpace(seedId))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Thiếu thông tin ô đất hoặc hạt giống."));
                return;
            }
            if (!TryGetSeedDef(seedId, out var seed))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Hạt giống không hợp lệ."));
                return;
            }

            lock (ch.InventoryLock)
            {
                var farm = ItemHandler.EnsureObj(ch.SaveData, "farm");
                if (farm[plotId] is JObject existing && existing.HasValues)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ô đất này đang có cây."));
                    return;
                }

                var bound = ItemHandler.EnsureObj(ch.SaveData, "bound");
                int beforeBound = ItemHandler.GetBoundCount(bound, seedId);
                if (!ItemHandler.ConsumeBagItem(ch, seedId, 1, consumeBoundFirst: true))
                {
                    ch.CharacterHandler.PushState("farm_sync");
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ngươi không có hạt giống này trong túi."));
                    return;
                }
                bool wasBound = beforeBound > 0 && ItemHandler.GetBoundCount(bound, seedId) < beforeBound;

                long now = ServerUtils.CurrentTimeMillis();
                var plotObj = new JObject
                {
                    ["seed"] = seed.Seed,
                    ["at"] = now,
                    ["dur"] = CalcGrowDurationMs(ch, seed),
                    ["wet"] = false
                };
                if (wasBound) plotObj["khoa"] = true;
                farm[plotId] = plotObj;
                QuestHandler.TryAutoAdvance(ch);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("farm_sow");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        public static void HandleWater(CharModel ch, int rid, string plotId)
        {
            plotId = NormalizePlotId(plotId);
            bool watered = false;
            lock (ch.InventoryLock)
            {
                var farm = ItemHandler.EnsureObj(ch.SaveData, "farm");
                if (string.IsNullOrWhiteSpace(plotId) || farm[plotId] is not JObject plot)
                {
                    ch.CharacterHandler.PushState("farm_sync");
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ô đất trống."));
                    return;
                }
                watered = ApplyWaterToPlot(plot, ServerUtils.CurrentTimeMillis());
                if (watered) ch.Dirty = true;
            }

            if (watered) CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("farm_water");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        public static void HandleHarvest(CharModel ch, int rid, string plotId)
        {
            plotId = NormalizePlotId(plotId);
            lock (ch.InventoryLock)
            {
                var farm = ItemHandler.EnsureObj(ch.SaveData, "farm");
                if (string.IsNullOrWhiteSpace(plotId) || farm[plotId] is not JObject plot)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ô đất trống."));
                    return;
                }

                long now = ServerUtils.CurrentTimeMillis();
                long plantedAt = plot.Value<long?>("at") ?? now;
                long dur = plot.Value<long?>("dur") ?? 300_000L;
                if (now < plantedAt + dur - 2500)
                {
                    long remainSec = Math.Max(1, (plantedAt + dur - now) / 1000);
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cây chưa chín (còn {remainSec} giây)."));
                    return;
                }

                var seedId = plot.Value<string>("seed") ?? "";
                string cropId = TryGetSeedDef(seedId, out var seed) ? seed.Crop : "linh_diep";
                if (!ItemHandler.CanAddItem(ch, cropId, 1))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Túi đồ đã đầy."));
                    return;
                }

                bool isBound = plot.Value<bool?>("khoa") == true;
                farm.Remove(plotId);
                ItemHandler.AddBagItem(ch, cropId, 1, isBound: isBound);
                ch.Exp += 15 * DatabaseManager.Manager.gI().ExpUp;
                QuestHandler.TryAutoAdvance(ch);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("farm_harvest");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Thu hoạch dược thảo thành công!"));
        }

        public static void HandleHarvestAll(CharModel ch, int rid)
        {
            int harvestedCount = 0;
            lock (ch.InventoryLock)
            {
                var farm = ItemHandler.EnsureObj(ch.SaveData, "farm");
                long now = ServerUtils.CurrentTimeMillis();
                foreach (var prop in farm.Properties().ToArray())
                {
                    if (prop.Value is not JObject plot) continue;
                    long plantedAt = plot.Value<long?>("at") ?? now;
                    long dur = plot.Value<long?>("dur") ?? 300_000L;
                    if (now < plantedAt + dur - 2500) continue;

                    var seedId = plot.Value<string>("seed") ?? "";
                    string cropId = TryGetSeedDef(seedId, out var seed) ? seed.Crop : "linh_diep";
                    if (!ItemHandler.CanAddItem(ch, cropId, 1)) break;

                    bool isBound = plot.Value<bool?>("khoa") == true;
                    farm.Remove(prop.Name);
                    ItemHandler.AddBagItem(ch, cropId, 1, isBound: isBound);
                    ch.Exp += 15 * DatabaseManager.Manager.gI().ExpUp;
                    harvestedCount++;
                }
                if (harvestedCount > 0)
                {
                    QuestHandler.TryAutoAdvance(ch);
                    ch.Dirty = true;
                }
            }

            if (harvestedCount > 0)
            {
                CharacterDB.Update(ch);
                ch.CharacterHandler.PushState("farm_harvest_all");
            }
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: harvestedCount > 0 ? $"Đã thu hoạch {harvestedCount} ô dược thảo!" : null));
        }

        public static void HandleWaterAll(CharModel ch, int rid)
        {
            int count = 0;
            long now = ServerUtils.CurrentTimeMillis();
            lock (ch.InventoryLock)
            {
                var farm = ItemHandler.EnsureObj(ch.SaveData, "farm");
                foreach (var prop in farm.Properties())
                {
                    if (prop.Value is not JObject plot) continue;
                    if (ApplyWaterToPlot(plot, now)) count++;
                }
                if (count > 0) ch.Dirty = true;
            }
            if (count > 0)
            {
                CharacterDB.Update(ch);
                ch.CharacterHandler.PushState("farm_water_all");
            }
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        public static void HandleSowAll(CharModel ch, int rid, string preferredSeed)
        {
            preferredSeed = ItemHandler.NormalizeItemId(preferredSeed);
            int planted = 0;
            long now = ServerUtils.CurrentTimeMillis();

            lock (ch.InventoryLock)
            {
                var farm = ItemHandler.EnsureObj(ch.SaveData, "farm");
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                var bound = ItemHandler.EnsureObj(ch.SaveData, "bound");

                // Dọn ô đất lỗi kiểu số cũ "0".."8" nếu từng có
                for (int legacy = 0; legacy < 10; legacy++)
                {
                    string lk = legacy.ToString();
                    if (farm[lk] != null) farm.Remove(lk);
                }

                // Khớp 100% logic Farm.hatGieoHet() của client:
                // - Nếu có preferredSeed: CHỈ gieo đúng loại hạt đó (KHÔNG tự lấy hạt khác làm lệch túi!)
                // - Nếu không truyền preferredSeed ở GĐ 8: gieo đúng lượng cần cho nhiệm vụ (3 Linh Diệp + 3 Huyết Thảo)
                var seedQueue = new System.Collections.Generic.Queue<string>();
                int emptyCount = PlotIds.Count(pid => farm[pid] is not JObject ex || !ex.HasValues);

                if (!string.IsNullOrEmpty(preferredSeed) && TryGetSeedDef(preferredSeed, out _))
                {
                    int avail = Math.Min(emptyCount, ItemHandler.GetBagCount(bag, preferredSeed));
                    for (int k = 0; k < avail; k++) seedQueue.Enqueue(preferredSeed);
                }
                else
                {
                    int stage = ch.SaveData.Value<int?>("stage") ?? 0;
                    // - Nếu không truyền preferredSeed ở GĐ 8: gieo đúng lượng cần cho nhiệm vụ (5 Linh Diệp + 5 Huyết Thảo — khớp Farm.luaDau() & Quest.NEED_LINH_DIEP = 5!)
                    if (stage == 8)
                    {
                        foreach (var (sId, cropId, need) in new[] { ("hat_linh_diep", "linh_diep", 5), ("hat_huyet_thao", "huyet_thao", 5) })
                        {
                            int growing = PlotIds.Count(pid => farm[pid] is JObject p && string.Equals(p.Value<string>("seed"), sId, StringComparison.OrdinalIgnoreCase));
                            int haveCrop = ItemHandler.GetBagCount(bag, cropId);
                            int want = Math.Max(0, need - haveCrop - growing);
                            int can = Math.Min(want, Math.Min(ItemHandler.GetBagCount(bag, sId), emptyCount - seedQueue.Count));
                            for (int k = 0; k < can; k++) seedQueue.Enqueue(sId);
                        }
                    }
                    else
                    {
                        foreach (var s in Cache.Gi().Seeds.Keys)
                        {
                            int can = Math.Min(ItemHandler.GetBagCount(bag, s), emptyCount - seedQueue.Count);
                            for (int k = 0; k < can; k++) seedQueue.Enqueue(s);
                            if (seedQueue.Count >= emptyCount) break;
                        }
                    }
                }

                // Khớp chính xác 10 ô đất thật của client: plot_1 .. plot_10
                foreach (var plotId in PlotIds)
                {
                    if (seedQueue.Count == 0) break;
                    if (farm[plotId] is JObject ex && ex.HasValues) continue;

                    string seedToUse = seedQueue.Dequeue();
                    if (!TryGetSeedDef(seedToUse, out var def)) continue;

                    int beforeBound = ItemHandler.GetBoundCount(bound, seedToUse);
                    if (ItemHandler.ConsumeBagItem(ch, seedToUse, 1, consumeBoundFirst: true))
                    {
                        bool wasBound = beforeBound > 0 && ItemHandler.GetBoundCount(bound, seedToUse) < beforeBound;
                        var plotObj = new JObject
                        {
                            ["seed"] = def.Seed,
                            ["at"] = now,
                            ["dur"] = CalcGrowDurationMs(ch, def),
                            ["wet"] = false
                        };
                        if (wasBound) plotObj["khoa"] = true;
                        farm[plotId] = plotObj;
                        planted++;
                    }
                }
                if (planted > 0)
                {
                    QuestHandler.TryAutoAdvance(ch);
                    ch.Dirty = true;
                }
            }

            if (planted > 0)
            {
                CharacterDB.Update(ch);
            }
            ch.CharacterHandler.PushState("farm_sow_all");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }
    }
}
