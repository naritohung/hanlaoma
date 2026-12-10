using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Character;
using TuTien2D_Server.Application.Handlers.Skill;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Model.Data;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Item
{
    /// <summary>
    /// Quản lý Túi đồ, Trang bị (tháo/mặc nguyên tử), Mở rộng túi, Mở Hộp, Thức ăn,
    /// Phù chú, Luyện Đan (Brew), Rèn (Forge), Bán & Tẩy Niệm hoàn toàn phía Server.
    /// Khớp 100% dữ liệu & công thức với client Inventory / Food / HopUI, an toàn đa luồng qua InventoryLock.
    /// </summary>
    public static class ItemHandler
    {
        private static readonly Dictionary<string, string> ItemAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["nu_luyen_khi_hong_van"] = "nu_luyen_khi_y_nu_vang_cam",
            ["nu_luyen_khi_lam_chi"] = "nu_luyen_khi_y_nu_xanh_ngoc",
            ["nu_luyen_khi_lieu_thanh"] = "nu_luyen_khi_y_nu_kem_reu",
            ["man_ho_tu_bao"] = "man_ho_tu_y"
        };

        private static readonly HashSet<string> ValidEquipmentSlots = new(StringComparer.OrdinalIgnoreCase)
        {
            "vu_khi", "phi_hanh", "mu", "ao", "giap", "giay", "phap_boi", "nhan", "hu_anh"
        };

        private static readonly Dictionary<string, int> BagExpansionValues = new(StringComparer.OrdinalIgnoreCase)
        {
            ["tui_can_khon"] = 5
        };

        public static string NormalizeItemId(string itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId)) return "";
            var key = itemId.Trim();
            return ItemAliases.TryGetValue(key, out var mapped) ? mapped : key;
        }

        public static JObject EnsureObj(JObject root, string key)
        {
            if (root[key] is JObject jo) return jo;
            var created = new JObject();
            root[key] = created;
            return created;
        }

        public static int GetBagCount(JObject bag, string itemId)
        {
            itemId = NormalizeItemId(itemId);
            return !string.IsNullOrEmpty(itemId) ? Math.Max(0, bag.Value<int?>(itemId) ?? 0) : 0;
        }

        public static int GetBoundCount(JObject bound, string itemId)
        {
            itemId = NormalizeItemId(itemId);
            return !string.IsNullOrEmpty(itemId) ? Math.Max(0, bound.Value<int?>(itemId) ?? 0) : 0;
        }

        private static void ClampBound(CharModel ch, string itemId)
        {
            itemId = NormalizeItemId(itemId);
            if (string.IsNullOrEmpty(itemId)) return;
            var bag = EnsureObj(ch.SaveData, "bag");
            var bound = EnsureObj(ch.SaveData, "bound");
            int bagQty = GetBagCount(bag, itemId);
            int curBound = GetBoundCount(bound, itemId);
            int clamped = Math.Min(curBound, bagQty);
            if (clamped <= 0) bound.Remove(itemId);
            else bound[itemId] = clamped;
        }

        public static int GetBoughtSlots(CharModel ch)
        {
            var rules = Cache.Gi().Rules;
            var flags = EnsureObj(ch.SaveData, "flags");
            int fromFlags = flags.Value<int?>("oTuiThem") ?? 0;
            int legacy = ch.SaveData.Value<int?>("boughtSlots") ?? 0;
            return Math.Clamp(Math.Max(fromFlags, legacy), 0, rules.MaxExtraSlots);
        }

        public static int GetExtraItemSlots(CharModel ch)
        {
            var rules = Cache.Gi().Rules;
            var flags = EnsureObj(ch.SaveData, "flags");
            return Math.Clamp(flags.Value<int?>("oTuiVatPham") ?? 0, 0, rules.MaxExtraSlots);
        }

        public static int GetCapacity(CharModel ch)
        {
            var rules = Cache.Gi().Rules;
            int extra = Math.Clamp(GetBoughtSlots(ch) + GetExtraItemSlots(ch), 0, rules.MaxExtraSlots);
            return rules.BaseSlots + extra;
        }

        public static bool CanAddItem(CharModel ch, string itemId, int qty)
        {
            itemId = NormalizeItemId(itemId);
            if (string.IsNullOrEmpty(itemId) || qty <= 0) return false;
            if (itemId == "linh_thach") return true;
            lock (ch.InventoryLock)
            {
                var bag = EnsureObj(ch.SaveData, "bag");
                int cur = GetBagCount(bag, itemId);
                if (cur > 0) return cur + qty <= Cache.Gi().Rules.MaxStack;
                int used = 0;
                foreach (var prop in bag.Properties())
                {
                    if ((prop.Value?.Value<int?>() ?? 0) > 0) used++;
                }
                return used < GetCapacity(ch);
            }
        }

        public static bool AddBagItem(CharModel ch, string itemId, int qty, bool isBound = false)
        {
            itemId = NormalizeItemId(itemId);
            if (string.IsNullOrEmpty(itemId) || qty <= 0) return false;
            if (itemId == "linh_thach")
            {
                ch.Stones += qty;
                ch.Dirty = true;
                return true;
            }
            lock (ch.InventoryLock)
            {
                if (!CanAddItem(ch, itemId, qty)) return false;
                var bag = EnsureObj(ch.SaveData, "bag");
                int before = GetBagCount(bag, itemId);
                int after = Math.Min(Cache.Gi().Rules.MaxStack, before + qty);
                bag[itemId] = after;
                if (isBound && after > before)
                {
                    var bound = EnsureObj(ch.SaveData, "bound");
                    bound[itemId] = GetBoundCount(bound, itemId) + (after - before);
                    ClampBound(ch, itemId);
                }
                ch.Dirty = true;
                return true;
            }
        }

        public static bool ConsumeBagItem(CharModel ch, string itemId, int qty, bool consumeBoundFirst = true)
        {
            itemId = NormalizeItemId(itemId);
            if (string.IsNullOrEmpty(itemId) || qty <= 0) return false;
            lock (ch.InventoryLock)
            {
                var bag = EnsureObj(ch.SaveData, "bag");
                int cur = GetBagCount(bag, itemId);
                if (cur < qty) return false;
                if (consumeBoundFirst)
                {
                    var bound = EnsureObj(ch.SaveData, "bound");
                    int b = GetBoundCount(bound, itemId);
                    if (b > 0)
                    {
                        int nextB = Math.Max(0, b - qty);
                        if (nextB <= 0) bound.Remove(itemId);
                        else bound[itemId] = nextB;
                    }
                }
                if (cur == qty) bag.Remove(itemId);
                else bag[itemId] = cur - qty;
                ClampBound(ch, itemId);
                ch.Dirty = true;
                return true;
            }
        }

        public static void HandleEquip(CharModel ch, int rid, string rawItemId)
        {
            string itemId = NormalizeItemId(rawItemId);
            if (string.IsNullOrWhiteSpace(itemId) || !Cache.Gi().Items.TryGetValue(itemId, out var it))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Vật phẩm không tồn tại."));
                return;
            }

            if (string.IsNullOrWhiteSpace(it.Slot) || !ValidEquipmentSlots.Contains(it.Slot))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Vật phẩm này không thể trang bị."));
                return;
            }

            if (!Cache.Gi().MeetsRealmRequirement(ch.RealmId, it.RequireRealm))
            {
                var reqRealm = Cache.Gi().GetRealm(it.RequireRealm);
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần đạt cảnh giới {reqRealm.Name} mới dùng được."));
                return;
            }

            lock (ch.InventoryLock)
            {
                var bag = EnsureObj(ch.SaveData, "bag");
                var bound = EnsureObj(ch.SaveData, "bound");
                var equipment = EnsureObj(ch.SaveData, "equipment");

                if (GetBagCount(bag, itemId) <= 0)
                {
                    AntiCheatDB.Log(ch, "illegal_equip", $"Tried equipping unowned item `{itemId}`", 2);
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ngươi không có trang bị này trong hành trang."));
                    return;
                }

                string slot = it.Slot;
                string prevId = equipment[slot]?.Type == JTokenType.String
                    ? NormalizeItemId(equipment[slot].Value<string>())
                    : null;

                // Nếu đang mặc đúng món này rồi và bấm mặc thêm bản sao -> không mất đồ, không đổi số lượng
                if (string.Equals(prevId, itemId, StringComparison.Ordinal))
                {
                    ch.CharacterHandler.PushState("equip");
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
                    return;
                }

                // 1. Rút 1 món mới khỏi túi đồ (và giảm bound tương ứng)
                ConsumeBagItem(ch, itemId, 1, consumeBoundFirst: true);

                // 2. Nếu ô đang có đồ cũ -> trả 1 món cũ về lại túi (và đánh dấu bound như client)
                if (!string.IsNullOrEmpty(prevId))
                {
                    int prevBag = GetBagCount(bag, prevId);
                    bag[prevId] = Math.Min(Cache.Gi().Rules.MaxStack, prevBag + 1);
                    bound[prevId] = GetBoundCount(bound, prevId) + 1;
                    ClampBound(ch, prevId);
                }

                // 3. Đặt món mới vào ô trang bị
                equipment[slot] = itemId;
                if (string.Equals(slot, "ao", StringComparison.OrdinalIgnoreCase))
                {
                    ch.Appearance ??= new JObject();
                    ch.Appearance["outfit"] = itemId;
                }
                if (string.Equals(itemId, "phi_diep", StringComparison.OrdinalIgnoreCase))
                {
                    var flags = EnsureObj(ch.SaveData, "flags");
                    flags["phi_diep_da_trao"] = true;
                    flags["da_trang_bi_phi_diep"] = true;
                }
                else if (string.Equals(itemId, "truc_kiem", StringComparison.OrdinalIgnoreCase))
                {
                    var flags = EnsureObj(ch.SaveData, "flags");
                    flags["da_trang_bi_truc_kiem"] = true;
                }

                ch.RecalculateStats();
                QuestHandler.TryAutoAdvance(ch);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("equip");
            ch.BroadcastVisualUpdate();
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        public static void HandleUnequip(CharModel ch, int rid, string slotId)
        {
            if (string.IsNullOrWhiteSpace(slotId) || !ValidEquipmentSlots.Contains(slotId))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ô trang bị không hợp lệ."));
                return;
            }

            lock (ch.InventoryLock)
            {
                var equipment = EnsureObj(ch.SaveData, "equipment");
                string prevId = equipment[slotId]?.Type == JTokenType.String
                    ? NormalizeItemId(equipment[slotId].Value<string>())
                    : null;
                if (string.IsNullOrEmpty(prevId))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ô trang bị đang trống."));
                    return;
                }
                if (!CanAddItem(ch, prevId, 1))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Túi đồ đã đầy, không thể tháo trang bị."));
                    return;
                }

                equipment[slotId] = null;
                var bag = EnsureObj(ch.SaveData, "bag");
                var bound = EnsureObj(ch.SaveData, "bound");
                bag[prevId] = Math.Min(Cache.Gi().Rules.MaxStack, GetBagCount(bag, prevId) + 1);
                bound[prevId] = GetBoundCount(bound, prevId) + 1;
                ClampBound(ch, prevId);

                ch.RecalculateStats();
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("unequip");
            ch.BroadcastVisualUpdate();
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        private static bool IsProtectedItem(string itemId, ItemTemplate it)
        {
            if (it == null) return true;
            var t = (it.Type ?? "").ToLowerInvariant();
            if (t == "bi_tich" || t == "tien_te" || t.Contains("nhiem_vu")) return true;
            return false;
        }

        public static void HandleSell(CharModel ch, int rid, string rawItemId, int qty)
        {
            string itemId = NormalizeItemId(rawItemId);
            qty = Math.Clamp(qty <= 0 ? 1 : qty, 1, 999);
            if (string.IsNullOrEmpty(itemId) || !Cache.Gi().Items.TryGetValue(itemId, out var it))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Vật phẩm không hợp lệ."));
                return;
            }
            if (IsProtectedItem(itemId, it))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Vật phẩm này không thể bán."));
                return;
            }

            long earned;
            lock (ch.InventoryLock)
            {
                if (!ConsumeBagItem(ch, itemId, qty, consumeBoundFirst: true))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không đủ vật phẩm trong túi."));
                    return;
                }
                int unitSell = it.Sell > 0 ? it.Sell : (string.IsNullOrEmpty(it.Slot) ? 1 : 3);
                earned = (long)unitSell * qty;
                ch.Stones += earned;
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("sell");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Đã bán x{qty} (+{earned} Linh Thạch)."));
        }

        public static void HandleDiscard(CharModel ch, int rid, string rawItemId, int qty = 1)
        {
            string itemId = NormalizeItemId(rawItemId);
            qty = Math.Clamp(qty <= 0 ? 1 : qty, 1, 999);
            lock (ch.InventoryLock)
            {
                if (!ConsumeBagItem(ch, itemId, qty, consumeBoundFirst: true))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không có đủ vật phẩm này trong túi."));
                    return;
                }
            }
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("discard");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        public static void HandleExpandBag(CharModel ch, int rid)
        {
            var rules = Cache.Gi().Rules;
            lock (ch.InventoryLock)
            {
                int bought = GetBoughtSlots(ch);
                int totalExtra = bought + GetExtraItemSlots(ch);
                if (totalExtra >= rules.MaxExtraSlots)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Túi đồ đã mở rộng tối đa."));
                    return;
                }

                long price = (long)Math.Round(rules.SlotPriceBase * Math.Pow(rules.SlotPriceGrowth, bought));
                if (ch.Stones < price)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần {price} Linh Thạch để mở thêm 1 ô túi."));
                    return;
                }

                ch.Stones -= price;
                var flags = EnsureObj(ch.SaveData, "flags");
                flags["oTuiThem"] = bought + 1;
                ch.SaveData["boughtSlots"] = bought + 1;
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("bag_expand");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Đã mở rộng túi lên {GetCapacity(ch)} ô!"));
        }

        public static void HandleUseBagItem(CharModel ch, int rid, string rawItemId)
        {
            string itemId = NormalizeItemId(rawItemId);
            if (string.IsNullOrEmpty(itemId) || !Cache.Gi().Items.TryGetValue(itemId, out var it))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Vật phẩm không hợp lệ."));
                return;
            }

            if (string.Equals(itemId, "tong_mon_lenh", StringComparison.OrdinalIgnoreCase))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false,
                    "Hãy gặp Tông Môn Quản Sự hoặc bấm 'Lập Tông' để dùng Tông Môn Lệnh sáng lập tông môn (cần đạt Trúc Cơ Sơ Kỳ)."));
                return;
            }
            if (itemId.StartsWith("tran_ban_", StringComparison.OrdinalIgnoreCase))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false,
                    "Trận Bàn dùng bằng cách gán vào ô phím nhanh H J K L rồi kéo thả ra bản đồ để dựng trận."));
                return;
            }

            string toastMsg = null;
            lock (ch.InventoryLock)
            {
                // Vật phẩm mở rộng túi đồ (Túi Càn Khôn: moTui = 5)
                if (BagExpansionValues.TryGetValue(itemId, out int addSlots))
                {
                    var rules = Cache.Gi().Rules;
                    int curExtra = GetBoughtSlots(ch) + GetExtraItemSlots(ch);
                    int gain = Math.Min(addSlots, rules.MaxExtraSlots - curExtra);
                    if (gain <= 0)
                    {
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Túi đồ đã mở rộng tối đa."));
                        return;
                    }
                    if (!ConsumeBagItem(ch, itemId, 1))
                    {
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không có vật phẩm này trong túi."));
                        return;
                    }
                    var flags = EnsureObj(ch.SaveData, "flags");
                    flags["oTuiVatPham"] = GetExtraItemSlots(ch) + gain;
                    toastMsg = $"Đã dùng {it.Name}: mở thêm {gain} ô túi ({GetCapacity(ch)} ô)!";
                }
                else
                {
                    if (!ConsumeBagItem(ch, itemId, 1))
                    {
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không có vật phẩm này trong túi."));
                        return;
                    }
                    if (it.HealHp > 0) ch.Hp = Math.Min(ch.HpMax, ch.Hp + it.HealHp);
                    if (it.HealMp > 0) ch.Mp = Math.Min(ch.MpMax, ch.Mp + it.HealMp);
                    if (it.HealHp == 0 && it.HealMp == 0)
                    {
                        ch.Hp = Math.Min(ch.HpMax, ch.Hp + Math.Max(15, ch.HpMax / 4));
                        ch.Mp = Math.Min(ch.MpMax, ch.Mp + Math.Max(15, ch.MpMax / 4));
                    }
                    if (string.Equals(itemId, "dan_ngu_hanh", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(itemId, "ngu_hanh_dan", StringComparison.OrdinalIgnoreCase))
                    {
                        var flags = EnsureObj(ch.SaveData, "flags");
                        flags["dung_dan_ngu_hanh"] = true;
                    }
                }
                QuestHandler.TryAutoAdvance(ch);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("use_item");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: toastMsg));
        }

        private static long CurrentVnDay() => (ServerUtils.CurrentTimeMillis() + 25_200_000L) / 86_400_000L;

        private sealed record FoodDef(string ItemId, string Name, int Cost, int PerDay, int Hours, string MinRealm);

        private static readonly Dictionary<string, FoodDef> BuiltinFoodDefs = new(StringComparer.OrdinalIgnoreCase)
        {
            ["bat_com_linh_me"] = new("bat_com_linh_me", "Bát Cơm Linh Mễ", 300,   0, 36, null),
            ["linh_ke_can"]     = new("linh_ke_can",     "Linh Kê Can",     3_000, 1, 36, null),
            ["dan_ngu_hanh"]    = new("dan_ngu_hanh",    "Đan Ngũ Hành",    8_000, 1, 72, "truc_co_1"),
        };

        public sealed record TalismanShopDef(string ShortId, string ItemId, string Name, int Cost, int CooldownSec, int SpCost, string MinRealm);

        private static readonly Dictionary<string, TalismanShopDef> BuiltinTalismanDefs = BuildTalismanLookup();

        private static Dictionary<string, TalismanShopDef> BuildTalismanLookup()
        {
            var list = new TalismanShopDef[]
            {
                new("thanh_tam", "phu_thanh_tam", "Thanh Tâm Phù",  50,   10, 2, null),
                new("toc_hanh",  "phu_toc_hanh",  "Tốc Hành Phù",   80,   15, 2, null),
                new("han_bang",  "phu_han_bang",  "Hàn Băng Phù",   120,  8,  3, null),
                new("tho_don",   "phu_tho_don",   "Thổ Độn Phù",    200,  12, 2, null),
                new("kim_giap",  "phu_kim_giap",  "Kim Giáp Phù",   250,  20, 3, null),
                new("hoa_phu",   "phu_hoa",       "Hoả Phù",        300,  6,  3, null),
                new("loi_dong",  "phu_loi_dong",  "Lôi Động Phù",   500,  10, 3, null),
                new("kim_o",     "phu_kim_o",     "Kim Ô Phù",      2000, 60, 3, "truc_co_1"),
                new("kim_long",  "phu_kim_long",  "Kim Long Phù",   2000, 60, 3, "truc_co_1"),
            };
            var dict = new Dictionary<string, TalismanShopDef>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in list)
            {
                dict[d.ShortId] = d;
                dict[d.ItemId] = d;
            }
            return dict;
        }

        public static bool TryResolveTalisman(string rawId, out TalismanShopDef def)
        {
            string key = NormalizeItemId(rawId);
            if (!string.IsNullOrEmpty(key) && BuiltinTalismanDefs.TryGetValue(key, out def))
                return true;
            def = null;
            return false;
        }

        public static void HandleFoodBuy(CharModel ch, int rid, string rawItemId, int qty)
        {
            string itemId = NormalizeItemId(rawItemId);
            qty = Math.Clamp(qty <= 0 ? 1 : qty, 1, 99);
            int unitCost = 0;
            int perDay = 0;
            string displayName = itemId;

            if (!string.IsNullOrEmpty(itemId) && Cache.Gi().FoodShop.TryGetValue(itemId, out var shopItem))
            {
                unitCost = shopItem.Cost;
                perDay = shopItem.PerDay;
            }
            if (BuiltinFoodDefs.TryGetValue(itemId, out var builtin))
            {
                if (unitCost <= 0) unitCost = builtin.Cost;
                if (perDay <= 0) perDay = builtin.PerDay;
                displayName = builtin.Name;
            }
            if (string.IsNullOrEmpty(itemId) || unitCost <= 0)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Món ăn không có trong tiệm."));
                return;
            }

            lock (ch.InventoryLock)
            {
                if (!CanAddItem(ch, itemId, qty))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Túi đồ đã đầy."));
                    return;
                }

                long cost = (long)unitCost * qty;
                if (ch.Stones < cost)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Không đủ Linh Thạch (cần {cost:N0})."));
                    return;
                }

                if (perDay > 0)
                {
                    var flags = EnsureObj(ch.SaveData, "flags");
                    long day = CurrentVnDay();
                    var lim = flags["food_mua_ngay"] as JObject;
                    if (lim == null || (lim.Value<long?>("ngay") ?? -1) != day)
                    {
                        lim = new JObject { ["ngay"] = day, ["da"] = new JObject() };
                        flags["food_mua_ngay"] = lim;
                    }
                    var da = EnsureObj(lim, "da");
                    int boughtToday = da.Value<int?>(itemId) ?? 0;
                    if (boughtToday + qty > perDay)
                    {
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Món này chỉ mua tối đa {perDay} lần mỗi ngày."));
                        return;
                    }
                    da[itemId] = boughtToday + qty;
                }

                ch.Stones -= cost;
                // Client Food.buy thêm món ăn vào Inventory.bag (save.food chỉ lưu buff đang hiệu lực!)
                AddBagItem(ch, itemId, qty);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("food_buy");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Đã mua {displayName} ×{qty}!"));
        }

        public static void HandleFoodEat(CharModel ch, int rid, string rawItemId)
        {
            string itemId = NormalizeItemId(rawItemId);
            if (string.IsNullOrEmpty(itemId) || !BuiltinFoodDefs.TryGetValue(itemId, out var fdef))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Món ăn không hợp lệ."));
                return;
            }

            if (!string.IsNullOrEmpty(fdef.MinRealm) && !Cache.Gi().MeetsRealmRequirement(ch.RealmId, fdef.MinRealm))
            {
                string reqName = Cache.Gi().GetRealm(fdef.MinRealm)?.Name ?? fdef.MinRealm;
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần đạt {reqName} mới chịu nổi dược lực {fdef.Name}."));
                return;
            }

            lock (ch.InventoryLock)
            {
                // Tiêu thụ từ bag (fallback kiểm tra save.food cũ cho nhân vật mua trước bản sửa)
                bool consumed = ConsumeBagItem(ch, itemId, 1, consumeBoundFirst: true);
                if (!consumed)
                {
                    var legacyFood = EnsureObj(ch.SaveData, "food");
                    long legacyVal = legacyFood.Value<long?>(itemId) ?? 0;
                    if (legacyVal > 0 && legacyVal < 1_000_000_000L)
                    {
                        if (legacyVal == 1) legacyFood.Remove(itemId);
                        else legacyFood[itemId] = legacyVal - 1;
                        consumed = true;
                    }
                }
                if (!consumed)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Trong túi không còn phần thức ăn này."));
                    return;
                }

                long now = ServerUtils.CurrentTimeMillis();
                long durMs = (long)fdef.Hours * 3600_000L;
                var foodActive = EnsureObj(ch.SaveData, "food");
                // Khớp client Food.eat: ăn món mới thay thế buff thức ăn khác đang có
                foreach (var otherKey in BuiltinFoodDefs.Keys)
                {
                    if (!string.Equals(otherKey, itemId, StringComparison.OrdinalIgnoreCase))
                        foodActive.Remove(otherKey);
                }
                long curExp = foodActive.Value<long?>(itemId) ?? 0;
                long baseT = curExp > now ? curExp : now;
                long maxCap = Math.Max(durMs, 72L * 3600_000L);
                foodActive[itemId] = Math.Min(now + maxCap, baseT + durMs);

                if (string.Equals(itemId, "dan_ngu_hanh", StringComparison.OrdinalIgnoreCase))
                {
                    var flags = EnsureObj(ch.SaveData, "flags");
                    flags["dung_dan_ngu_hanh"] = true;
                }

                ch.Hp = Math.Min(ch.HpMax, ch.Hp + ch.HpMax / 2);
                ch.Mp = Math.Min(ch.MpMax, ch.Mp + ch.MpMax / 2);
                ch.Bp = Math.Min(ch.BpMax, ch.Bp + ch.BpMax / 2);
                QuestHandler.TryAutoAdvance(ch);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.SendMessage(Service.Cs(ch));
            ch.CharacterHandler.PushState("food_eat");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Đã dùng {fdef.Name} — hiệu lực {fdef.Hours} giờ!"));
        }

        public static void HandleTalismanBuy(CharModel ch, int rid, string talId, int qty)
        {
            qty = Math.Clamp(qty <= 0 ? 1 : qty, 1, 99);
            if (!TryResolveTalisman(talId, out var tdef))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Quầy không có lá phù ấy."));
                return;
            }

            if (!string.IsNullOrEmpty(tdef.MinRealm) && !Cache.Gi().MeetsRealmRequirement(ch.RealmId, tdef.MinRealm))
            {
                string reqName = Cache.Gi().GetRealm(tdef.MinRealm)?.Name ?? tdef.MinRealm;
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần đạt {reqName} mới mua được {tdef.Name}."));
                return;
            }

            long total = (long)tdef.Cost * qty;

            lock (ch.InventoryLock)
            {
                if (ch.Stones < total)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Không đủ Linh Thạch (cần {total:N0})."));
                    return;
                }
                if (!AddBagItem(ch, tdef.ItemId, qty))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Túi đồ đã đầy."));
                    return;
                }
                ch.Stones -= total;
                QuestHandler.TryAutoAdvance(ch);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("talisman_buy");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Đã mua {tdef.Name} ×{qty} (-{total:N0} LT)!"));
        }

        public static void HandleTalismanUse(CharModel ch, int rid, JObject args)
        {
            string rawId = args?.Value<string>("itemId") ?? args?.Value<string>("id") ?? "";
            if (!TryResolveTalisman(rawId, out var tdef))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Phù chú không hợp lệ."));
                return;
            }

            double? aimX = args?["aimX"] != null && double.TryParse(args["aimX"].ToString(), out var ax) ? ax : null;
            double? aimY = args?["aimY"] != null && double.TryParse(args["aimY"].ToString(), out var ay) ? ay : null;
            double? dirX = args?["dirX"] != null && double.TryParse(args["dirX"].ToString(), out var dx) ? dx : null;
            double? dirY = args?["dirY"] != null && double.TryParse(args["dirY"].ToString(), out var dy) ? dy : null;

            object fxObj;
            object warpObj;
            string toastMsg;

            lock (ch.InventoryLock)
            {
                var bag = EnsureObj(ch.SaveData, "bag");
                if (GetBagCount(bag, tdef.ItemId) <= 0)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Trong túi không còn {tdef.Name}."));
                    return;
                }
                if (!SkillHandler.UseTalisman(ch, tdef, aimX, aimY, dirX, dirY, out fxObj, out warpObj, out toastMsg, out var err))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, err));
                    return;
                }
                ConsumeBagItem(ch, tdef.ItemId, 1, consumeBoundFirst: true);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.SendMessage(Service.Cs(ch));
            ch.CharacterHandler.PushState("talisman_use");
            var extra = new Dictionary<string, object> { ["sp"] = ch.Sp };
            if (fxObj != null) extra["fx"] = fxObj;
            if (warpObj != null) extra["warp"] = warpObj;
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: toastMsg, extra: extra));
        }

        private static readonly Dictionary<string, (string OutputId, string DisplayName, Dictionary<string, int> Ingredients)> BuiltinBrewRecipes =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["tay_tuy_thang"] = ("tay_tuy_thang", "Tẩy Tuỷ Thang", new Dictionary<string, int> { ["tay_ue_thao"] = 3 }),
                ["tu_khi_duoc"] = ("tu_khi_duoc", "Linh Dược", new Dictionary<string, int> { ["linh_diep"] = 2, ["huyet_thao"] = 2 }),
                ["tu_khi_dan"] = ("tu_khi_dan", "Tụ Khí Đan", new Dictionary<string, int> { ["linh_diep"] = 3, ["huyet_thao"] = 3, ["linh_thuy"] = 2 }),
                ["luyen_khi_dan"] = ("luyen_khi_dan", "Luyện Khí Đan", new Dictionary<string, int> { ["linh_ngoc_diep"] = 3, ["xich_duong_thao"] = 3, ["linh_thuy"] = 4 }),
                ["pha_canh_dan"] = ("pha_canh_dan", "Phá Cảnh Đan", new Dictionary<string, int> { ["bich_van_diep"] = 3, ["long_huyet_thao"] = 3, ["linh_thuy"] = 5 }),
                ["dan_ngu_hanh"] = ("dan_ngu_hanh", "Đan Ngũ Hành", new Dictionary<string, int> { ["ngu_hanh_thao"] = 1, ["yeu_dan_cap_1"] = 1, ["yeu_dan_cap_2"] = 2 }),
                ["ngu_hanh_dan"] = ("dan_ngu_hanh", "Đan Ngũ Hành", new Dictionary<string, int> { ["ngu_hanh_thao"] = 1, ["yeu_dan_cap_1"] = 1, ["yeu_dan_cap_2"] = 2 }),
                ["tay_tam_dan"] = ("tay_tam_dan", "Tẩy Tâm Đan", new Dictionary<string, int> { ["phong_linh_thao"] = 20, ["thanh_tam_hoa"] = 3, ["ngu_hanh_thao"] = 1, ["nam_linh_chi"] = 20 }),
                ["ngung_nguyen_dan"] = ("ngung_nguyen_dan", "Ngưng Nguyên Đan", new Dictionary<string, int> { ["huyet_ngoc_chi"] = 1, ["yeu_dan_cap_2"] = 20, ["tay_tam_dan"] = 1, ["truc_co_thao"] = 10 }),
                ["truc_co_dan"] = ("truc_co_dan", "Trúc Cơ Đan", new Dictionary<string, int> { ["truc_co_thao"] = 1, ["dia_linh_qua"] = 1, ["yeu_dan_cap_3"] = 1 }),
                ["dan_khi_dan"] = ("dan_khi_dan", "Đan Khí Đan", new Dictionary<string, int> { ["tay_ue_thao"] = 2, ["linh_tuyen_thuy"] = 1 }),
                ["dinh_co_dan"] = ("dinh_co_dan", "Định Cơ Đan", new Dictionary<string, int>
                {
                    ["dinh_co_dan_phuong"] = 1, ["toai_khong_linh_chi"] = 1, ["van_hoang_huyet_lan"] = 1,
                    ["yeu_dan_cap_5"] = 1, ["yeu_dan_cap_2"] = 30, ["huyet_ngoc_chi"] = 1, ["pha_canh_dan"] = 10
                }),
                ["huyet_ngung_ngu_hanh"] = ("huyet_ngung_ngu_hanh", "Huyết Ngưng Ngũ Hành", new Dictionary<string, int>
                {
                    ["huyet_ngung_kim"] = 1, ["huyet_ngung_moc"] = 1, ["huyet_ngung_thuy"] = 1,
                    ["huyet_ngung_hoa"] = 1, ["huyet_ngung_tho"] = 1
                }),
                ["hang_tran_dan"] = ("hang_tran_dan", "Hàng Trần Đan", new Dictionary<string, int>
                {
                    ["hang_tran_dan_phuong"] = 1, ["quy_tuc_thuy_chau"] = 1, ["tuyet_linh_thuy"] = 1,
                    ["huyet_ngung_ngu_hanh"] = 1, ["toai_khong_linh_chi"] = 1, ["yeu_dan_cap_2"] = 50
                }),
                ["ghep_yeu_dan"] = ("yeu_dan_cap_3", "Yêu Đan Cấp 3", new Dictionary<string, int> { ["manh_yeu_dan_cap_3"] = 3 }),
                ["ghep_yeu_dan_4"] = ("yeu_dan_cap_4", "Yêu Đan Cấp 4", new Dictionary<string, int> { ["manh_yeu_dan_cap_4"] = 3 }),
                ["ghep_yeu_dan_5"] = ("yeu_dan_cap_5", "Yêu Đan Cấp 5", new Dictionary<string, int> { ["manh_yeu_dan_cap_5"] = 3 })
            };

        private static readonly string[] YeuDanCap2Plus = { "yeu_dan_cap_2", "yeu_dan_cap_3", "yeu_dan_cap_4", "yeu_dan_cap_5", "yeu_dan_cap_6" };
        private static readonly string[] YeuDanCap5Plus = { "yeu_dan_cap_5", "yeu_dan_cap_6" };

        private static int CountIngredientFlexible(JObject bag, string key, bool allowHigherYeuDan)
        {
            if (allowHigherYeuDan && string.Equals(key, "yeu_dan_cap_2", StringComparison.OrdinalIgnoreCase))
            {
                int sum = 0;
                foreach (var k in YeuDanCap2Plus) sum += GetBagCount(bag, k);
                return sum;
            }
            if (allowHigherYeuDan && string.Equals(key, "yeu_dan_cap_5", StringComparison.OrdinalIgnoreCase))
            {
                int sum = 0;
                foreach (var k in YeuDanCap5Plus) sum += GetBagCount(bag, k);
                return sum;
            }
            return GetBagCount(bag, key);
        }

        private static void ConsumeIngredientFlexible(CharModel ch, JObject bag, string key, int qty, bool allowHigherYeuDan)
        {
            if (allowHigherYeuDan && (string.Equals(key, "yeu_dan_cap_2", StringComparison.OrdinalIgnoreCase)
                || string.Equals(key, "yeu_dan_cap_5", StringComparison.OrdinalIgnoreCase)))
            {
                var pool = string.Equals(key, "yeu_dan_cap_5", StringComparison.OrdinalIgnoreCase) ? YeuDanCap5Plus : YeuDanCap2Plus;
                int left = qty;
                foreach (var k in pool)
                {
                    if (left <= 0) break;
                    int have = GetBagCount(bag, k);
                    int take = Math.Min(have, left);
                    if (take > 0)
                    {
                        ConsumeBagItem(ch, k, take);
                        left -= take;
                    }
                }
                return;
            }
            ConsumeBagItem(ch, key, qty);
        }

        public static void HandleBrew(CharModel ch, int rid, string recipeId)
        {
            if (string.IsNullOrWhiteSpace(recipeId))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đan phương không tồn tại."));
                return;
            }

            bool isPhuMerge = recipeId.EndsWith("_phu", StringComparison.OrdinalIgnoreCase);
            string baseMergeId = isPhuMerge ? recipeId.Substring(0, recipeId.Length - 4) : recipeId;
            var mergeRow = RatesConfigStore.Get().BrewMerge
                .FirstOrDefault(m => string.Equals(m.Id, baseMergeId, StringComparison.OrdinalIgnoreCase));

            Cache.Gi().BrewRecipes.TryGetValue(recipeId, out var dbRecipe);
            bool hasBuiltin = BuiltinBrewRecipes.TryGetValue(recipeId, out var builtin);
            if (dbRecipe == null && isPhuMerge && Cache.Gi().BrewRecipes.TryGetValue(baseMergeId, out var baseDbRecipe))
            {
                dbRecipe = baseDbRecipe;
            }
            if (!hasBuiltin && isPhuMerge && BuiltinBrewRecipes.TryGetValue(baseMergeId, out var baseBuiltin))
            {
                hasBuiltin = true;
                var ingCopy = new Dictionary<string, int>(baseBuiltin.Ingredients, StringComparer.OrdinalIgnoreCase);
                ingCopy["bao_menh_phu"] = mergeRow?.PhuQty ?? 3;
                builtin = (baseBuiltin.OutputId, baseBuiltin.DisplayName, ingCopy);
            }
            if (dbRecipe == null && !hasBuiltin)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đan phương không tồn tại."));
                return;
            }

            string outputId = hasBuiltin ? builtin.OutputId : dbRecipe.Id;
            string displayName = hasBuiltin ? builtin.DisplayName : dbRecipe.Name;
            int stoneCost = dbRecipe?.Stones ?? 0;
            var rawIngs = (dbRecipe != null && dbRecipe.Ingredients != null && dbRecipe.Ingredients.Count > 0)
                ? dbRecipe.Ingredients
                : (hasBuiltin ? builtin.Ingredients : new Dictionary<string, int>());
            var ingredients = new Dictionary<string, int>(rawIngs, StringComparer.OrdinalIgnoreCase);
            if (isPhuMerge && mergeRow != null)
            {
                ingredients["bao_menh_phu"] = Math.Max(1, mergeRow.PhuQty);
            }

            bool brewSuccess = true;
            lock (ch.InventoryLock)
            {
                if (stoneCost > 0 && ch.Stones < stoneCost)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần {stoneCost} Linh Thạch để luyện đan."));
                    return;
                }

                var bag = EnsureObj(ch.SaveData, "bag");
                bool flexYeuDan = string.Equals(outputId, "dinh_co_dan", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(outputId, "hang_tran_dan", StringComparison.OrdinalIgnoreCase);
                foreach (var ing in ingredients)
                {
                    if (CountIngredientFlexible(bag, ing.Key, flexYeuDan) < ing.Value)
                    {
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Thiếu nguyên liệu `{ing.Key}` (cần {ing.Value})."));
                        return;
                    }
                }
                if (!CanAddItem(ch, outputId, 1))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Túi đồ đã đầy."));
                    return;
                }

                if (stoneCost > 0) ch.Stones -= stoneCost;
                foreach (var ing in ingredients) ConsumeIngredientFlexible(ch, bag, ing.Key, ing.Value, flexYeuDan);

                if (mergeRow != null && ch.Player?.IsAdmin != true)
                {
                    double ratePct = isPhuMerge ? mergeRow.PhuRatePct : mergeRow.NormalRatePct;
                    brewSuccess = ServerUtils.RandomDouble() * 100.0 < Math.Clamp(ratePct, 1, 100);
                }

                if (brewSuccess)
                {
                    AddBagItem(ch, outputId, 1);

                    if (string.Equals(outputId, "tu_khi_dan", StringComparison.OrdinalIgnoreCase))
                    {
                        var flags = EnsureObj(ch.SaveData, "flags");
                        flags["luyen_tu_khi_dan"] = true;
                    }
                    else if (string.Equals(outputId, "dan_ngu_hanh", StringComparison.OrdinalIgnoreCase))
                    {
                        var flags = EnsureObj(ch.SaveData, "flags");
                        flags["luyen_dan_ngu_hanh"] = true;
                    }
                    else if (string.Equals(outputId, "ngung_nguyen_dan", StringComparison.OrdinalIgnoreCase))
                    {
                        var flags = EnsureObj(ch.SaveData, "flags");
                        flags["luyen_ngung_nguyen"] = true;
                    }
                    else if (string.Equals(outputId, "hang_tran_dan", StringComparison.OrdinalIgnoreCase))
                    {
                        var flags = EnsureObj(ch.SaveData, "flags");
                        flags["hoi_hang_tran_dan"] = true;
                    }

                    QuestHandler.TryAutoAdvance(ch);
                }
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("brew");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: brewSuccess ? $"Luyện thành công {displayName}!" : $"Ghép {displayName} thất bại — mảnh đan tan biến!",
                extra: new Dictionary<string, object> { ["success"] = brewSuccess, ["itemId"] = brewSuccess ? outputId : "" }));
        }

        private sealed record FormationShopEntry(string FormationId, string ItemId, string Name, int Cost, string RequireRealm);

        private static readonly Dictionary<string, FormationShopEntry> FormationShop = new(StringComparer.OrdinalIgnoreCase)
        {
            ["liet_hoa"]     = new("liet_hoa",     "tran_ban_liet_hoa",     "Liệt Hỏa Trận Bàn",     2_000,   "truc_co_1"),
            ["tu_linh"]      = new("tu_linh",      "tran_ban_tu_linh",      "Tụ Linh Trận Bàn",      2_000,   "truc_co_1"),
            ["loan_loi_hoa"] = new("loan_loi_hoa", "tran_ban_loan_loi_hoa", "Loạn Lôi Hỏa Trận Bàn", 20_000,  "truc_co_1"),
            ["tu_tuong"]     = new("tu_tuong",     "tran_ban_tu_tuong",     "Tứ Tượng Trận Bàn",     100_000, "ket_dan_1"),
        };

        /// <summary>
        /// Mua Trận Bàn tại NPC Trận Pháp Sư Mặc Huyền (Thành Thăng Long).
        /// </summary>
        public static void HandleFormationBuy(CharModel ch, int rid, string rawFormationId)
        {
            string key = (rawFormationId ?? "").Trim().ToLowerInvariant();
            if (key.StartsWith("tran_ban_")) key = key.Substring("tran_ban_".Length);
            if (string.IsNullOrEmpty(key) || !FormationShop.TryGetValue(key, out var entry))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Quầy không có Trận bàn ấy."));
                return;
            }

            if (!Cache.Gi().MeetsRealmRequirement(ch.RealmId, entry.RequireRealm))
            {
                string reqName = Cache.Gi().GetRealm(entry.RequireRealm)?.Name ?? entry.RequireRealm;
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần đạt {reqName} mới mua được {entry.Name}."));
                return;
            }

            lock (ch.InventoryLock)
            {
                var bag = EnsureObj(ch.SaveData, "bag");
                if (GetBagCount(bag, entry.ItemId) >= 1)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đã có Trận bàn này — dựng bao nhiêu lần cũng không mất."));
                    return;
                }
                if (ch.Stones < entry.Cost)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Không đủ Linh Thạch (cần {entry.Cost:N0} LT)."));
                    return;
                }
                if (!AddBagItem(ch, entry.ItemId, 1))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Túi đồ đã đầy."));
                    return;
                }
                ch.Stones -= entry.Cost;
                QuestHandler.TryAutoAdvance(ch);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("formation_buy");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: $"Đã mua {entry.Name} (-{entry.Cost:N0} Linh Thạch)!",
                extra: new Dictionary<string, object>
                {
                    ["id"] = entry.FormationId,
                    ["itemId"] = entry.ItemId,
                    ["n"] = 1,
                    ["cost"] = entry.Cost,
                    ["stones"] = ch.Stones
                }));
        }

        public static void HandleShopBuyGeneric(CharModel ch, int rid, string rawItemId, int qty)
        {
            string itemId = NormalizeItemId(rawItemId);
            qty = Math.Clamp(qty <= 0 ? 1 : qty, 1, 99);
            if (!string.IsNullOrWhiteSpace(itemId) && !Cache.Gi().Items.ContainsKey(itemId))
            {
                string bookCandidate = "bi_tich_" + itemId;
                string tranCandidate = "tran_ban_" + itemId;
                if (Cache.Gi().Items.ContainsKey(bookCandidate))
                    itemId = bookCandidate;
                else if (Cache.Gi().Items.ContainsKey(tranCandidate))
                    itemId = tranCandidate;
            }
            if (string.IsNullOrWhiteSpace(itemId) || !Cache.Gi().Items.TryGetValue(itemId, out var it))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Vật phẩm không tồn tại."));
                return;
            }
            int price = Math.Max(10, it.Price);
            long total = (long)price * qty;

            lock (ch.InventoryLock)
            {
                if (ch.Stones < total)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Không đủ Linh Thạch (cần {total})."));
                    return;
                }
                if (!AddBagItem(ch, itemId, qty))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Túi đồ đã đầy."));
                    return;
                }
                ch.Stones -= total;
                QuestHandler.TryAutoAdvance(ch);
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("shop_buy");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: $"Đã mua {it.Name} x{qty}.",
                extra: new Dictionary<string, object>
                {
                    ["itemId"] = itemId,
                    ["cost"] = total,
                    ["stones"] = ch.Stones
                }));
        }

        public static void HandleOpenBox(CharModel ch, int rid, string rawBoxId)
        {
            string boxId = NormalizeItemId(rawBoxId);
            if (string.IsNullOrEmpty(boxId))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Hộp vật phẩm không hợp lệ."));
                return;
            }

            var ketList = new List<object>();
            var toastParts = new List<string>();

            lock (ch.InventoryLock)
            {
                if (!ConsumeBagItem(ch, boxId, 1, consumeBoundFirst: true))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không có hộp vật phẩm này trong túi."));
                    return;
                }

                var boxesCfg = RatesConfigStore.Get().Boxes;
                if (boxesCfg.TryGetValue(boxId, out var boxDef) && boxDef.Slots != null && boxDef.Slots.Count > 0)
                {
                    var itemsDb = Cache.Gi().Items;
                    foreach (var s in boxDef.Slots)
                    {
                        var valid = (s.Items ?? new List<WeightedItemCfg>())
                            .Where(it => it.Id == "linh_thach" || itemsDb.ContainsKey(it.Id))
                            .ToList();
                        if (valid.Count == 0)
                            valid.Add(new WeightedItemCfg { Id = "linh_thach", Weight = 10, MinQty = 1000, MaxQty = 2000 });

                        int totalW = valid.Sum(x => Math.Max(1, x.Weight));
                        int roll = ServerUtils.RandomNumber(0, Math.Max(1, totalW));
                        var pickedObj = valid[valid.Count - 1];
                        foreach (var cand in valid)
                        {
                            roll -= Math.Max(1, cand.Weight);
                            if (roll < 0) { pickedObj = cand; break; }
                        }

                        string picked = pickedObj.Id;
                        int minQ = Math.Max(1, pickedObj.MinQty);
                        int maxQ = Math.Max(minQ, pickedObj.MaxQty);
                        int qty = maxQ > minQ ? ServerUtils.RandomNumber(minQ, maxQ + 1) : minQ;

                        if (picked == "linh_thach")
                        {
                            ch.Stones += qty;
                            toastParts.Add($"{qty:N0} Linh Thạch");
                        }
                        else
                        {
                            AddBagItem(ch, picked, qty, isBound: s.Khoa);
                            string nm = itemsDb.TryGetValue(picked, out var t) ? t.Name : picked;
                            toastParts.Add(qty > 1 ? $"{nm} x{qty}" : nm);
                        }

                        ketList.Add(new
                        {
                            ten = s.Ten,
                            item = picked,
                            trung = false,
                            pool = valid.Select(v => v.Id).ToArray(),
                            khoa = picked != "linh_thach" && s.Khoa,
                            n = qty
                        });
                    }
                }
                else
                {
                    int rewardStones = ServerUtils.RandomNumber(50, 200) * DatabaseManager.Manager.gI().StoneUp;
                    ch.Stones += rewardStones;
                    toastParts.Add($"{rewardStones} Linh Thạch");
                    ketList.Add(new
                    {
                        ten = "Phần thưởng",
                        item = "linh_thach",
                        trung = false,
                        pool = new[] { "linh_thach" },
                        khoa = false,
                        n = rewardStones
                    });
                }

                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("hop_mo");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: "Mở hộp nhận: " + string.Join(", ", toastParts) + "!",
                extra: new Dictionary<string, object> { ["ket"] = ketList }));
        }

        public static void HandleForge(CharModel ch, int rid, string rawRecipeId)
        {
            string recipeId = NormalizeItemId(rawRecipeId);
            if (string.IsNullOrWhiteSpace(recipeId))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Công thức rèn không tồn tại."));
                return;
            }

            Cache.Gi().ForgeRecipes.TryGetValue(recipeId, out var recipe);
            Cache.Gi().Items.TryGetValue(recipeId, out var itemTpl);
            if (recipe == null && itemTpl == null)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Công thức rèn không tồn tại."));
                return;
            }

            var forgeCfg = RatesConfigStore.Get().Forge;
            var ov = forgeCfg.Overrides?.FirstOrDefault(o => string.Equals(o.Id, recipeId, StringComparison.OrdinalIgnoreCase));

            string reqRealm = recipe?.RequireRealm ?? itemTpl?.RequireRealm;
            int baseStones = ov != null ? ov.Stones : (recipe?.Stones ?? Math.Max(20, itemTpl?.Price ?? 50));
            int baseOre = ov != null ? ov.Ore : (recipe?.Ore ?? 2);
            int stoneCost = ov != null ? baseStones : Math.Max(0, (int)Math.Round(baseStones * forgeCfg.StoneMultiplier));
            int oreCost = ov != null ? baseOre : Math.Max(0, (int)Math.Round(baseOre * forgeCfg.OreMultiplier));
            double successRatePct = ov != null ? ov.SuccessRatePct : forgeCfg.GlobalSuccessRatePct;
            string displayName = recipe?.Name ?? itemTpl?.Name ?? recipeId;

            if (!string.IsNullOrEmpty(reqRealm) && !Cache.Gi().MeetsRealmRequirement(ch.RealmId, reqRealm))
            {
                var req = Cache.Gi().GetRealm(reqRealm);
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần đạt cảnh giới {req.Name} để rèn món này."));
                return;
            }

            bool forgeSuccess = true;
            lock (ch.InventoryLock)
            {
                if (ch.Stones < stoneCost)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Không đủ Linh Thạch (cần {stoneCost})."));
                    return;
                }
                var bag = EnsureObj(ch.SaveData, "bag");
                string oreKey = GetBagCount(bag, "huyen_thiet_khoang") >= oreCost ? "huyen_thiet_khoang" : "huyen_thiet";
                if (oreCost > 0 && GetBagCount(bag, oreKey) < oreCost)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Thiếu Huyền Thiết Khoáng (cần {oreCost})."));
                    return;
                }
                if (!CanAddItem(ch, recipeId, 1))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Túi đồ đã đầy."));
                    return;
                }

                forgeSuccess = ch.Player?.IsAdmin == true || successRatePct >= 100 || (ServerUtils.RandomDouble() * 100.0 < Math.Clamp(successRatePct, 1, 100));

                ch.Stones -= stoneCost;
                if (oreCost > 0 && (forgeSuccess || forgeCfg.ConsumeOreOnFail))
                    ConsumeBagItem(ch, oreKey, oreCost);

                if (forgeSuccess)
                {
                    AddBagItem(ch, recipeId, 1);

                    // Chỉ ghi nhận hoàn thành rèn vũ khí khi đang ở GĐ 20 (khớp client Forge.make: Quest.stage === FORGE_STAGE && u.slot === "vu_khi")
                    int curStage = ch.SaveData.Value<int?>("stage") ?? 0;
                    if (curStage == 20 && itemTpl != null && string.Equals(itemTpl.Slot, "vu_khi", StringComparison.OrdinalIgnoreCase))
                    {
                        var flags = EnsureObj(ch.SaveData, "flags");
                        flags["ren_vu_khi_chinh"] = true;
                    }

                    QuestHandler.TryAutoAdvance(ch);
                }
                ch.Dirty = true;
            }

            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("forge");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, forgeSuccess,
                why: forgeSuccess ? null : $"Rèn {displayName} thất bại (tỉ lệ {successRatePct:0.#}%)!",
                toast: forgeSuccess ? $"Rèn thành công {displayName}!" : $"Rèn {displayName} thất bại!",
                extra: new Dictionary<string, object> { ["success"] = forgeSuccess, ["itemId"] = forgeSuccess ? recipeId : "" }));
        }

        public static void HandleTayNiem(CharModel ch, int rid, string rawItemId)
        {
            string itemId = NormalizeItemId(rawItemId);
            lock (ch.InventoryLock)
            {
                var bound = EnsureObj(ch.SaveData, "bound");
                int bCount = GetBoundCount(bound, itemId);
                if (bCount <= 0)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Vật phẩm không bị khóa niệm."));
                    return;
                }
                if (!ConsumeBagItem(ch, "tay_niem_phu", 1))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cần 1 Tẩy Niệm Phù."));
                    return;
                }
                if (bCount == 1) bound.Remove(itemId);
                else bound[itemId] = bCount - 1;
                ClampBound(ch, itemId);
                ch.Dirty = true;
            }
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("tay_niem");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Đã tẩy niệm thành công!"));
        }

        public static void HandleBuyFixedItem(CharModel ch, int rid, string rawItemId, int unitCost, int qty, string label, bool isBound = false)
        {
            string itemId = NormalizeItemId(rawItemId);
            qty = Math.Clamp(qty <= 0 ? 1 : qty, 1, 50);
            long total = (long)Math.Max(1, unitCost) * qty;
            lock (ch.InventoryLock)
            {
                if (ch.Stones < total)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Không đủ Linh Thạch (cần {total:N0})."));
                    return;
                }
                if (!AddBagItem(ch, itemId, qty, isBound: isBound))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Túi đồ đã đầy."));
                    return;
                }
                ch.Stones -= total;
                QuestHandler.TryAutoAdvance(ch);
                ch.Dirty = true;
            }
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("shop_buy");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Đã mua {label} ×{qty} (-{total:N0} LT)!"));
        }
    }
}
