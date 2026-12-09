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
    /// Vết Nứt Không Gian (`vetnut.*`) chuẩn theo `VetNut` & `VetNutUI`:
    /// - Mua Hư Không Lệnh (`vetnut.muaVe`, 300 LT/vé, gói 1 hoặc 5)
    /// - Mở / vào / rời Vết Nứt (`vetnut.xem`, `vetnut.vao`, `vetnut.roi`), 3 mạng sống
    /// - Mở Hòm Hư Không (`vetnut.hom` / `vetnut.nhat`) rớt bảng thưởng `HOM_CONG_BO` chính xác của bản gốc.
    /// </summary>
    public static class VetNutHandler
    {
        private const string TicketItemId = "hu_khong_lenh";
        private const int TicketPrice = 300;
        private const int MaxLives = 3;

        private static readonly string[] ChestRareRewards =
        {
            "xich_long_huyet", "yeu_huyet_cap_4", "phong_song_duc", "bao_menh_phu",
            "luc_phi_kiem", "thu_tuong_giap", "ngua_hac_tho", "tay_linh_can_dan",
            "truc_co_dan", "tay_niem_phu", "linh_can_tinh_hoa", "toai_khong_linh_chi",
            "van_xich_nhat_tuyen"
        };

        private static readonly string[] ChestCommonRewards =
        {
            "pha_canh_dan", "yeu_dan_cap_2", "manh_yeu_dan_cap_3", "phu_kim_o",
            "phu_kim_giap", "luc_tinh_thach", "han_tinh_thach", "tu_tinh_thach",
            "phong_tinh_thach", "tran_ban_loan_loi_hoa"
        };

        private sealed class PlayerVetNutState
        {
            public string Uid;
            public int Lives = MaxLives;
            public bool ChestOpened;
            public long EnteredAtMs;
        }

        private static readonly ConcurrentDictionary<string, PlayerVetNutState> ActivePlayers = new ConcurrentDictionary<string, PlayerVetNutState>();

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            var h = ch.CharacterHandler;
            long nowMs = ServerUtils.CurrentTimeMillis();

            switch (cmd)
            {
                case "vetnut.muaVe":
                    {
                        int n = args.Value<int?>("n") ?? 1;
                        if (n != 1 && n != 5)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Gói vé không hợp lệ."));
                            return true;
                        }
                        int cost = TicketPrice * n;
                        if (ch.Stones < cost)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: $"Không đủ {cost} Linh Thạch."));
                            return true;
                        }
                        ch.Stones -= cost;
                        AddBagItem(ch, TicketItemId, n, bound: true);
                        ch.Dirty = true;
                        h.PushState("vetnut_muave");
                        h.SendMessage(Service.Ack(rid, true, toast: $"Đã mua {n} Hư Không Lệnh!", extra: new Dictionary<string, object>
                        {
                            ["n"] = n,
                            ["cost"] = cost,
                            ["stones"] = ch.Stones
                        }));
                        return true;
                    }

                case "vetnut.xem":
                    {
                        h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
                        {
                            ["st"] = new
                            {
                                act = "st",
                                serverNow = nowMs,
                                tt = "MO",
                                map = "long_uyen",
                                so = ActivePlayers.Count,
                                den = nowMs + 20 * 60_000L
                            }
                        }));
                        return true;
                    }

                case "vetnut.vao":
                    {
                        var realm = Cache.Gi().GetRealm(ch.RealmId);
                        var minRealm = Cache.Gi().GetRealm("luyen_khi_13");
                        if (realm.Index < minRealm.Index && ch.Player?.IsAdmin != true)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "canh_gioi", toast: "Cần Luyện Khí tầng 13 trở lên."));
                            return true;
                        }
                        if (!RemoveBagItem(ch, TicketItemId, 1) && ch.Player?.IsAdmin != true)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "thieu_ve", toast: "Cần một Hư Không Lệnh (mua ở Hồng Tỷ)."));
                            return true;
                        }

                        var st = new PlayerVetNutState { Uid = ch.Uid, Lives = MaxLives, EnteredAtMs = nowMs };
                        ActivePlayers[ch.Uid] = st;
                        h.PushState("vetnut_vao");
                        // Đưa vào map chiến đấu Vết Nứt (hoặc Long Uyên khu đặc biệt nếu map vet_nut_1 không tồn tại trong DB)
                        string targetMap = Cache.Gi().Maps.ContainsKey("vet_nut_1") ? "vet_nut_1" : "long_uyen";
                        MapManager.Gi().JoinMap(ch, targetMap, 1);

                        h.SendMessage(Service.Ack(rid, true, toast: "Đã bước vào Vết Nứt Không Gian!"));
                        h.SendMessage(new Message("vetnut", new
                        {
                            act = "vao",
                            map = targetMap,
                            tt = "DANG",
                            t0 = nowMs,
                            den = nowMs + 20 * 60_000L,
                            homDen = nowMs + 30 * 60_000L,
                            moDen = nowMs + 10 * 60_000L,
                            mang = st.Lives,
                            vao = ActivePlayers.Count,
                            cua = new { sanh = new[] { 1, 1, 1, 1, 1 }, an = new[] { 1, 1, 1, 1, 1 }, lo = new[] { 1, 1, 1, 1, 1 } }
                        }));
                        return true;
                    }

                case "vetnut.hom":
                case "vetnut.nhat":
                    {
                        if (!ActivePlayers.TryGetValue(ch.Uid, out var st))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "khong_o_day"));
                            return true;
                        }
                        if (st.ChestOpened)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "hom_da_mo", toast: "Hòm Hư Không đã mở rồi."));
                            return true;
                        }
                        st.ChestOpened = true;
                        string rare = ChestRareRewards[ServerUtils.RandomNumber(0, ChestRareRewards.Length)];
                        string common = ChestCommonRewards[ServerUtils.RandomNumber(0, ChestCommonRewards.Length)];
                        AddBagItem(ch, rare, 1, bound: false);
                        AddBagItem(ch, common, 2, bound: false);
                        ch.Stones += 500;
                        ch.Dirty = true;
                        h.PushState("vetnut_hom");

                        string rareName = Cache.Gi().Items.TryGetValue(rare, out var t1) ? t1.Name : rare;
                        string commonName = Cache.Gi().Items.TryGetValue(common, out var t2) ? t2.Name : common;
                        h.SendMessage(Service.Ack(rid, true));
                        h.SendMessage(new Message("vetnut", new
                        {
                            act = "nhat",
                            lon = true,
                            text = $"Hòm Hư Không: {rareName} ×1, {commonName} ×2, +500 Linh Thạch!"
                        }));
                        return true;
                    }

                case "vetnut.roi":
                    {
                        ActivePlayers.TryRemove(ch.Uid, out _);
                        MapManager.Gi().JoinMap(ch, "tan_vien", 1);
                        h.SendMessage(new Message("vetnut", new { act = "ra", why = "roi" }));
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã rời khỏi Vết Nứt Không Gian."));
                        return true;
                    }

                default:
                    return false;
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
