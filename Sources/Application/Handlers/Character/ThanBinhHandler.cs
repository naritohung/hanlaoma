using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.DatabaseManager;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Hệ thống Thần Binh Luân (`thanbinh.quay`) đọc cấu hình nóng từ `RatesConfigStore` (`RES/rates-config.json`):
    /// - Phí quay, yêu cầu cảnh giới, bảo đảm (Pity), hoàn trùng, hoàn Bí Ẩn đều chỉnh trực tiếp từ Admin Panel
    /// - Hỗ trợ trọng số cho từng ô trên vòng quay (`entries`) và kho Ô Bí Ẩn (`biAnPool` kèm số lượng min..max & Linh Thạch).
    /// </summary>
    public static class ThanBinhHandler
    {
        private const int PityHauMin = 70;
        private const int PityHauMax = 100;

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            if (cmd != "thanbinh.quay") return false;
            HandleSpin(ch, rid);
            return true;
        }

        private static void HandleSpin(CharModel ch, int rid)
        {
            var h = ch.CharacterHandler;
            var cfg = RatesConfigStore.Get().ThanBinh;
            int spinCost = Math.Max(0, cfg.Cost);
            int pityTrung = Math.Max(1, cfg.PityMax);
            int refundNormal = Math.Max(0, cfg.DupRefund);
            int refundBiAn = Math.Max(0, cfg.BiAnRefund);
            bool isAdmin = ch.Player?.IsAdmin == true;

            if (!isAdmin && !string.IsNullOrWhiteSpace(cfg.RequireRealm) && !Cache.Gi().MeetsRealmRequirement(ch.RealmId, cfg.RequireRealm))
            {
                var minRealm = Cache.Gi().GetRealm(cfg.RequireRealm);
                h.SendMessage(Service.Ack(rid, false, why: $"Cần {minRealm.Name} trở lên"));
                return;
            }
            if (!isAdmin && spinCost > 0 && ch.Stones < spinCost)
            {
                h.SendMessage(Service.Ack(rid, false, why: $"Không đủ {spinCost:N0} Linh Thạch"));
                return;
            }

            var validItems = Cache.Gi().Items;
            var pool = (cfg.Entries ?? new List<ThanBinhEntryCfg>())
                .Where(s => s != null && !string.IsNullOrWhiteSpace(s.Id) &&
                            (string.Equals(s.Id, "bi_an", StringComparison.OrdinalIgnoreCase) || validItems.ContainsKey(s.Id)))
                .ToList();

            if (pool.Count == 0)
            {
                h.SendMessage(Service.Ack(rid, false, why: "Vòng quay Thần Binh chưa có vật phẩm."));
                return;
            }

            if (spinCost > 0 && ch.Stones >= spinCost)
                ch.Stones -= spinCost;

            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var tb = flags["than_binh"] as JObject;
            if (tb == null)
            {
                tb = new JObject { ["bd"] = 0, ["n"] = 0, ["hk"] = 0 };
                flags["than_binh"] = tb;
            }
            int bd = Math.Max(0, tb.Value<int?>("bd") ?? 0);
            int totalSpins = Math.Max(0, tb.Value<int?>("n") ?? 0);
            int hk = Math.Max(0, tb.Value<int?>("hk") ?? 0);

            var hauPool = pool.Where(s => string.Equals(s.Bac, "hau", StringComparison.OrdinalIgnoreCase)).ToList();
            var trungPool = pool.Where(s => string.Equals(s.Bac, "trung", StringComparison.OrdinalIgnoreCase)).ToList();

            int nextHk = hk + 1;
            bool hitHau = hauPool.Count > 0 && nextHk >= PityHauMin &&
                          (nextHk >= PityHauMax || ServerUtils.RandomDouble() * (PityHauMax - nextHk + 1) < 1.0);
            bool hitBaoDam = !hitHau && bd >= pityTrung - 1 && (trungPool.Count > 0 || hauPool.Count > 0);

            ThanBinhEntryCfg picked;
            if (hitHau)
            {
                var unowned = hauPool.Where(s => !OwnsItem(ch, s.Id)).ToList();
                var list = unowned.Count > 0 ? unowned : hauPool;
                picked = PickWeightedEntry(list);
            }
            else if (hitBaoDam)
            {
                var pityCandidates = trungPool.Count > 0 ? trungPool : hauPool;
                var unowned = pityCandidates.Where(s => !OwnsItem(ch, s.Id)).ToList();
                var list = unowned.Count > 0 ? unowned : pityCandidates;
                picked = PickWeightedEntry(list);
            }
            else
            {
                picked = PickWeightedEntry(pool);
            }

            bool isBiAn = string.Equals(picked.Id, "bi_an", StringComparison.OrdinalIgnoreCase);
            string rewardItemId = picked.Id;
            int rewardQty = 1;
            int refundAmt = refundNormal;

            if (isBiAn)
            {
                refundAmt = refundBiAn;
                var validBiAn = (cfg.BiAnPool ?? new List<WeightedItemCfg>())
                    .Where(b => b != null && !string.IsNullOrWhiteSpace(b.Id) &&
                                (string.Equals(b.Id, "linh_thach", StringComparison.OrdinalIgnoreCase) || validItems.ContainsKey(b.Id)))
                    .ToList();
                if (validBiAn.Count > 0)
                {
                    var chosenBiAn = PickWeightedItem(validBiAn);
                    rewardItemId = chosenBiAn.Id;
                    int minQ = Math.Max(1, chosenBiAn.MinQty);
                    int maxQ = Math.Max(minQ, chosenBiAn.MaxQty);
                    rewardQty = minQ == maxQ ? minQ : ServerUtils.RandomNumber(minQ, maxQ + 1);
                }
                else
                {
                    var fallback = pool.FirstOrDefault(s => !string.Equals(s.Id, "bi_an", StringComparison.OrdinalIgnoreCase));
                    rewardItemId = fallback?.Id ?? "quat_phong";
                }
            }

            bool isLinhThach = string.Equals(rewardItemId, "linh_thach", StringComparison.OrdinalIgnoreCase);
            bool isEquipment = !isLinhThach && validItems.TryGetValue(rewardItemId, out var rTpl) && !string.IsNullOrEmpty(rTpl.Slot);
            bool isDup = !isLinhThach && !hitHau && isEquipment && OwnsItem(ch, rewardItemId);
            bool isBound = !hitHau && !isLinhThach;

            if (isLinhThach)
            {
                ch.Stones += rewardQty;
            }
            else if (isDup)
            {
                ch.Stones += refundAmt;
            }
            else
            {
                lock (ch.InventoryLock)
                {
                    var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                    string key = ItemHandler.NormalizeItemId(rewardItemId);
                    bag[key] = ItemHandler.GetBagCount(bag, key) + rewardQty;
                    if (isBound)
                    {
                        var bound = ItemHandler.EnsureObj(ch.SaveData, "bound");
                        bound[key] = ItemHandler.GetBoundCount(bound, key) + rewardQty;
                    }
                }
            }

            totalSpins++;
            bool isHighTier = string.Equals(picked.Bac, "trung", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(picked.Bac, "hau", StringComparison.OrdinalIgnoreCase);
            bd = isHighTier ? 0 : bd + 1;
            hk = hitHau || string.Equals(picked.Bac, "hau", StringComparison.OrdinalIgnoreCase) ? 0 : nextHk;

            tb["n"] = totalSpins;
            tb["bd"] = bd;
            tb["hk"] = hk;
            ch.Dirty = true;
            h.PushState("thanbinh_quay");

            h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
            {
                ["id"] = rewardItemId,
                ["qty"] = rewardQty,
                ["o"] = picked.Id,
                ["an"] = isBiAn,
                ["bac"] = picked.Bac,
                ["dup"] = isDup,
                ["refund"] = isDup ? refundAmt : 0,
                ["baoDam"] = hitBaoDam,
                ["khoa"] = isBound,
                ["bd"] = bd,
                ["n"] = totalSpins,
                ["spent"] = spinCost,
                ["stones"] = ch.Stones,
                ["be"] = pool.Select(s => s.Id).ToArray()
            }));
        }

        private static ThanBinhEntryCfg PickWeightedEntry(List<ThanBinhEntryCfg> list)
        {
            int totalW = list.Sum(s => Math.Max(1, s.Weight));
            int roll = ServerUtils.RandomNumber(0, Math.Max(1, totalW));
            foreach (var s in list)
            {
                roll -= Math.Max(1, s.Weight);
                if (roll < 0) return s;
            }
            return list[list.Count - 1];
        }

        private static WeightedItemCfg PickWeightedItem(List<WeightedItemCfg> list)
        {
            int totalW = list.Sum(s => Math.Max(1, s.Weight));
            int roll = ServerUtils.RandomNumber(0, Math.Max(1, totalW));
            foreach (var s in list)
            {
                roll -= Math.Max(1, s.Weight);
                if (roll < 0) return s;
            }
            return list[list.Count - 1];
        }

        private static bool OwnsItem(CharModel ch, string itemId)
        {
            string key = ItemHandler.NormalizeItemId(itemId);
            lock (ch.InventoryLock)
            {
                var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                if (ItemHandler.GetBagCount(bag, key) > 0) return true;
                var equip = ch.SaveData["equipment"] as JObject;
                if (equip != null)
                {
                    foreach (var prop in equip.Properties())
                    {
                        if (string.Equals(prop.Value?.Value<string>(), key, StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                }
            }
            return false;
        }
    }
}
