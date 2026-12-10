using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Model.Monster;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Quản lý toàn bộ tuyến 41 Giai Đoạn Nhiệm Vụ Chính Tuyến, Hái Thảo Dược, Nghi Thức Tẩy Tuỷ,
    /// Tụ Khí, Hạt Giống, Động Phủ, Bí Tịch, Câu Cá, Đả Tọa, Điểm Danh & Linh Căn phía Server.
    /// Đồng bộ 100% logic autoAdvances / stageComplete / flags / phần thưởng với client.
    /// </summary>
    public static class QuestHandler
    {
        private static readonly HashSet<string> AllowedTalkFlags = new(StringComparer.OrdinalIgnoreCase)
        {
            "doc_bia_da", "hoi_dao_dong", "nhan_viec_ly_thanh", "bai_kien_dai_phu", "nhan_phuong_dan"
        };

        /// <summary>
        /// 9 giai đoạn yêu cầu trả nhiệm vụ tại NPC (client gửi quest.turnIn).
        /// 32 giai đoạn còn lại tự động chuyển tiếp (autoAdvances = true).
        /// </summary>
        private static readonly HashSet<int> TurnInStages = new() { 6, 13, 15, 16, 23, 28, 29, 36, 39 };

        private static readonly string[] ClueIds = { "clue_1", "clue_2", "clue_3", "clue_4", "clue_5", "clue_6", "clue_7" };

        private static readonly string[] TranBanItems =
        {
            "tran_ban_liet_hoa", "tran_ban_tu_linh", "tran_ban_loan_loi_hoa",
            "tran_ban_tu_tuong", "tran_ban_dao_gia", "tran_ban_ma_dao"
        };

        private static readonly string[] DaoCoreItems =
        {
            "kiem_hap", "hon_phien", "thiet_hoan", "van_khuc_thu",
            "bo_de_niem_chau", "hong_loan_ket", "huyet_phach_chau", "van_doc_ho_lo"
        };

        private static readonly Dictionary<string, string> ValidBiTichSkillMap = new(StringComparer.OrdinalIgnoreCase)
        {
            ["bi_tich_hoa_cau"] = "hoa_cau",
            ["bi_tich_phong_nhan"] = "phong_nhan",
            ["bi_tich_bang_thau"] = "bang_thau",
            ["bi_tich_dia_thich"] = "dia_thich",
            ["bi_tich_so_xich_chan"] = "so_xich_chan",
            ["bi_tich_kim_mang"] = "kim_mang",
            ["bi_tich_thanh_dang"] = "thanh_dang",
            ["bi_tich_thuy_tien"] = "thuy_tien",
            ["bi_tich_loi_xa"] = "loi_xa",
            ["bi_tich_ngu_kiem_thuat"] = "ngu_kiem_thuat",
            ["bi_tich_dinh_than"] = "dinh_than"
        };

        private static readonly HashSet<string> HumanMobTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            "tieu_phu", "thuong_nhan", "tieu_su", "son_tac", "kiep_tac", "nong_phu",
            "chap_phap_tuan_ve", "phuc_kich_ta_tu", "hac_y_ta_tu_1", "hac_y_ta_tu_2", "hac_y_ta_tu_3"
        };

        private static bool IsHumanMob(string type) =>
            !string.IsNullOrEmpty(type) && HumanMobTypes.Contains(type);

        private static bool HasTranBan(CharModel ch)
        {
            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
            var bound = ItemHandler.EnsureObj(ch.SaveData, "bound");
            foreach (var id in TranBanItems)
                if (ItemHandler.GetBagCount(bag, id) > 0 || ItemHandler.GetBoundCount(bound, id) > 0) return true;
            foreach (var prop in bag.Properties())
                if (prop.Name.StartsWith("tran_ban_", StringComparison.OrdinalIgnoreCase) && (prop.Value?.Value<int?>() ?? 0) > 0)
                    return true;
            foreach (var prop in bound.Properties())
                if (prop.Name.StartsWith("tran_ban_", StringComparison.OrdinalIgnoreCase) && (prop.Value?.Value<int?>() ?? 0) > 0)
                    return true;
            return false;
        }

        private static bool HasUsedDanNguHanh(CharModel ch)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            if (flags.Value<bool?>("dung_dan_ngu_hanh") == true)
                return true;
            if (ch.SaveData["food"] is JObject food)
            {
                long expMs = food.Value<long?>("dan_ngu_hanh") ?? 0;
                if (expMs > ServerUtils.CurrentTimeMillis())
                    return true;
            }
            return false;
        }

        private static bool HasBrewedOrHasDanNguHanh(CharModel ch)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            return flags.Value<bool?>("luyen_dan_ngu_hanh") == true
                   || HasUsedDanNguHanh(ch)
                   || OwnsOrEquipped(ch, "dan_ngu_hanh");
        }

        private static bool HasChosenDao(CharModel ch)
        {
            if (!string.IsNullOrWhiteSpace(ch.SaveData.Value<string>("dao")))
                return true;
            if (!string.IsNullOrEmpty(FeatureHandler.DetectCurrentDao(ch)))
                return true;
            foreach (var id in DaoCoreItems)
                if (OwnsOrEquipped(ch, id)) return true;
            return false;
        }

        public static int GetMaxSkillBreakthroughTier(CharModel ch)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            int best = 0;
            if (flags["dot_pha_chieu"] is JObject dpc && dpc["c"] is JObject dpcC)
            {
                foreach (var prop in dpcC.Properties())
                {
                    int t = prop.Value is JObject e ? (e.Value<int?>("t") ?? 0) : 0;
                    if (t > best) best = t;
                }
            }
            if (ch.SaveData["skillTiers"] is JObject st)
            {
                foreach (var prop in st.Properties())
                {
                    int t = prop.Value?.Value<int?>() ?? 0;
                    if (t > best) best = t;
                }
            }
            if (best == 0 && flags.Value<bool?>("dot_pha_chieu_1") == true)
                best = 1;
            return best;
        }

        private static int GetMaxNguPhoWeight(CharModel ch)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            int best = 0;
            if (flags["nguPho"] is JObject np)
            {
                foreach (var prop in np.Properties())
                {
                    int w = prop.Value?.Value<int?>() ?? 0;
                    if (w > best) best = w;
                }
            }
            return best;
        }

        private static bool HasGieoLinhChi(CharModel ch)
        {
            if (RealmIdx(ch.RealmId) >= RealmIdx("gia_dan")) return true;
            if (OwnsOrEquipped(ch, "van_nien_linh_chi")) return true;
            if (ch.SaveData["farm"] is JObject farm)
            {
                foreach (var prop in farm.Properties())
                {
                    if (prop.Value is JObject plot &&
                        string.Equals(plot.Value<string>("seed"), "nam_linh_chi", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }

        private static bool IsBiTichGachaExhausted(CharModel ch)
        {
            var pools = RatesConfigStore.Get().GachaPools;
            foreach (var poolKey in new[] { "so_cap", "trung_cap", "bi_dong" })
            {
                if (!pools.TryGetValue(poolKey, out var pool) || pool.Entries == null) continue;
                foreach (var e in pool.Entries)
                {
                    if (!OwnsBiTich(ch, e.Id)) return false;
                }
            }
            return true;
        }

        public static bool IsAutoAdvanceStage(int stage) => !TurnInStages.Contains(stage);

        private static int RealmIdx(string realmId) => Cache.Gi().GetRealm(realmId).Index;

        private static bool OwnsOrEquipped(CharModel ch, string itemId)
        {
            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
            var bound = ItemHandler.EnsureObj(ch.SaveData, "bound");
            if (ItemHandler.GetBagCount(bag, itemId) > 0 || ItemHandler.GetBoundCount(bound, itemId) > 0)
                return true;
            if (ch.SaveData["equipment"] is JObject eq)
            {
                foreach (var p in eq.Properties())
                {
                    if (string.Equals(p.Value?.ToString(), itemId, StringComparison.Ordinal))
                        return true;
                }
            }
            return false;
        }

        private static bool IsEquipped(CharModel ch, string itemId)
        {
            if (ch.SaveData["equipment"] is JObject eq)
            {
                foreach (var p in eq.Properties())
                {
                    if (string.Equals(p.Value?.ToString(), itemId, StringComparison.Ordinal))
                        return true;
                }
            }
            return false;
        }

        private static int CountClues(CharModel ch)
        {
            var harvested = ItemHandler.EnsureObj(ch.SaveData, "harvested");
            int cnt = 0;
            foreach (var id in ClueIds)
            {
                var tok = harvested[id];
                if (tok != null && tok.Type != JTokenType.Null &&
                    !(tok.Type == JTokenType.Boolean && !tok.Value<bool>()))
                    cnt++;
            }
            return Math.Min(cnt, 3);
        }

        /// <summary>
        /// Đánh giá điều kiện hoàn thành giai đoạn hiện tại (khớp chính xác Quest.stageComplete() phía client).
        /// </summary>
        public static bool IsStageComplete(CharModel ch, int stage)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
            int rIdx = RealmIdx(ch.RealmId);

            switch (stage)
            {
                case 0:
                case 1:
                    return flags.Value<bool?>("doc_bia_da") == true || flags.Value<bool?>("hoi_dao_dong") == true;
                case 2:
                    return ItemHandler.GetBagCount(bag, "tay_ue_thao") >= 3;
                case 3:
                    return ItemHandler.GetBagCount(bag, "tay_tuy_thang") >= 1 || flags.Value<bool?>("tay_tuy_xong") == true;
                case 4:
                    return flags.Value<bool?>("tay_tuy_xong") == true || rIdx >= RealmIdx("luyen_khi_1");
                case 5:
                    {
                        if (flags.Value<bool?>("nhan_viec_ly_thanh") != true) return false;
                        // Client daCamTrucKiem() = isEquipped("truc_kiem") || !owns("truc_kiem")
                        bool camKiem = IsEquipped(ch, "truc_kiem") || !OwnsOrEquipped(ch, "truc_kiem");
                        int stageKills = ch.SaveData.Value<int?>("kills") ?? 0;
                        return camKiem && stageKills >= 5;
                    }
                case 6:
                    return CountClues(ch) >= 3;
                case 7:
                    return flags.Value<bool?>("bai_kien_dai_phu") == true;
                case 8:
                    return ItemHandler.GetBagCount(bag, "linh_diep") >= 5 && ItemHandler.GetBagCount(bag, "huyet_thao") >= 5;
                case 9:
                    return ItemHandler.GetBagCount(bag, "tu_khi_duoc") >= 1 || flags.Value<bool?>("dung_tu_khi_duoc") == true;
                case 10:
                    return flags.Value<bool?>("dung_tu_khi_duoc") == true && rIdx >= RealmIdx("luyen_khi_2");
                case 11:
                    return flags.Value<bool?>("du_linh_thuy") == true
                           || ItemHandler.GetBagCount(bag, "linh_thuy") >= 2
                           || flags.Value<bool?>("luyen_tu_khi_dan") == true
                           || ItemHandler.GetBagCount(bag, "tu_khi_dan") >= 1
                           || rIdx >= RealmIdx("luyen_khi_3");
                case 12:
                    return flags.Value<bool?>("luyen_tu_khi_dan") == true
                           || ItemHandler.GetBagCount(bag, "tu_khi_dan") >= 1
                           || rIdx >= RealmIdx("luyen_khi_3");
                case 13:
                    return rIdx >= RealmIdx("luyen_khi_3");
                case 14:
                    {
                        bool hasBinhKhi = !string.IsNullOrEmpty(flags.Value<string>("dai_phu_binh_khi"))
                                          || flags.Value<bool?>("binh_khi_da_nhan") == true;
                        bool biTichDone = flags.Value<bool?>("bi_tich_hoan_thanh") == true;
                        return hasBinhKhi && rIdx >= RealmIdx("luyen_khi_4") && biTichDone;
                    }
                case 15:
                    return ItemHandler.GetBagCount(bag, "yeu_cot") >= 10;
                case 16:
                    return ItemHandler.GetBagCount(bag, "doc_dang_doc_dich") >= 10
                           && (flags.Value<int?>("linh_ngu_cau_duoc") ?? 0) >= 1;
                case 17:
                    return (flags.Value<int?>("bach_khoa_17_1_progress") ?? 0) >= 5
                           && (flags.Value<bool?>("rut_bi_tich_17_2") == true || IsBiTichGachaExhausted(ch));
                case 18:
                    return rIdx >= RealmIdx("luyen_khi_6");
                case 19:
                    return flags.Value<bool?>("tan_tu_chien_bang_xong") == true
                           && ItemHandler.GetBagCount(bag, "phong_linh_thao") >= 10
                           && ItemHandler.GetBagCount(bag, "nam_linh_chi") >= 5;
                case 20:
                    return rIdx >= RealmIdx("luyen_khi_7")
                           && (flags.Value<bool?>("qua_hang_dong") == true || flags.Value<bool?>("hang_dong_da_lay_ruong") == true)
                           && flags.Value<bool?>("ren_vu_khi_chinh") == true;
                case 21:
                    {
                        bool bossOk = flags.Value<bool?>("huyet_sac_boss") == true;
                        bool dhWin = flags.Value<bool?>("dai_hoi_thang") == true;
                        int dhJoin = flags.Value<int?>("dai_hoi_tham_gia") ?? 0;
                        return bossOk && (dhWin || dhJoin >= 2);
                    }
                case 22:
                    return rIdx >= RealmIdx("luyen_khi_10")
                           && (flags.Value<bool?>("thang_dai_phu") == true || flags.Value<bool?>("dai_phu_dau_xong") == true);
                case 23:
                    return flags.Value<bool?>("ha_xich_long") == true;
                case 24:
                    // GĐ 24 yêu cầu hoàn thành đủ 4 bước:
                    // 1) Đạt Trúc Cơ Sơ Kỳ, 2) Luyện/có Đan Ngũ Hành, 3) Dùng Đan Ngũ Hành, 4) Sở hữu Trận Bàn
                    return rIdx >= RealmIdx("truc_co_1")
                           && HasBrewedOrHasDanNguHanh(ch)
                           && HasUsedDanNguHanh(ch)
                           && HasTranBan(ch);
                case 25:
                    return rIdx >= RealmIdx("truc_co_1")
                           && (flags.Value<int?>("van_tieu_giao") ?? 0) >= 3;
                case 26:
                    return (ch.SectId.HasValue || flags.Value<bool?>("co_tong_mon") == true)
                           && HasChosenDao(ch);
                case 27:
                    return GetMaxSkillBreakthroughTier(ch) >= 1;
                case 28:
                    {
                        int xsgCount = Math.Max(flags.Value<int?>("ha_xsg_bien_di") ?? 0, flags.Value<int?>("xsg_bien_di") ?? 0);
                        return ItemHandler.GetBagCount(bag, "xuyen_son_giap_phien") >= 10 && xsgCount >= 5;
                    }
                case 29:
                    return ItemHandler.GetBagCount(bag, "tay_tam_dan") >= 3
                           && (GetMaxNguPhoWeight(ch) >= 10000 || flags.Value<bool?>("ca_van_can") == true);
                case 30:
                    return flags.Value<bool?>("ha_toc_truong") == true;
                case 31:
                    return flags.Value<bool?>("ha_hoang_cuu_bao") == true;
                case 32:
                    return rIdx >= RealmIdx("truc_co_1")
                           && (flags.Value<bool?>("doc_am_hieu") == true || OwnsOrEquipped(ch, "quy_dien"));
                case 33:
                    return flags.Value<bool?>("giao_chuyen_dau") == true
                           && (flags.Value<int?>("hac_phuc_kich") ?? 0) >= 3;
                case 34:
                    {
                        bool hasChi = rIdx >= RealmIdx("truc_co_2")
                                      || flags.Value<bool?>("doi_huyet_ngoc_chi") == true
                                      || OwnsOrEquipped(ch, "huyet_ngoc_chi")
                                      || OwnsOrEquipped(ch, "ngung_nguyen_dan");
                        bool haLinhHo = rIdx >= RealmIdx("truc_co_2")
                                        || flags.Value<bool?>("ha_linh_ho") == true
                                        || flags.Value<bool?>("ha_ma_bao") == true;
                        return hasChi && haLinhHo;
                    }
                case 35:
                    return rIdx >= RealmIdx("truc_co_2");
                case 36:
                    {
                        bool duLenh = ItemHandler.GetBagCount(bag, "tru_ma_lenh") >= 50
                                      || ItemHandler.GetBagCount(bag, "tu_si_hon") >= 50;
                        return (flags.Value<int?>("tieu_do_giao") ?? 0) >= 3
                               && (flags.Value<int?>("ha_tq_bien_di") ?? 0) >= 50
                               && duLenh
                               && ItemHandler.GetBagCount(bag, "thuy_mach_bi_phien") >= 5
                               && ItemHandler.GetBagCount(bag, "xich_diem_quy_dan") >= 2;
                    }
                case 37:
                    return rIdx >= RealmIdx("truc_co_3") || OwnsOrEquipped(ch, "dinh_co_dan");
                case 38:
                    return rIdx >= RealmIdx("truc_co_3");
                case 39:
                    return HasGieoLinhChi(ch)
                           && ItemHandler.GetBagCount(bag, "nguu_sung") >= 3
                           && ItemHandler.GetBagCount(bag, "nanh_ho") >= 3;
                case 40:
                    return rIdx >= RealmIdx("gia_dan")
                           || OwnsOrEquipped(ch, "hang_tran_dan");
                case 41:
                    return rIdx >= RealmIdx("ket_dan_1");
                default:
                    return false;
            }
        }

        private static int CalcStageStones(int stage)
        {
            int raw = 10 + 2 * Math.Max(0, stage);
            return Math.Clamp(raw, 10, 50) * DatabaseManager.Manager.gI().StoneUp;
        }

        /// <summary>
        /// Tự động chuyển tiếp các giai đoạn autoAdvances = true khi điều kiện đã đủ (khớp Quest.tuChuyen() phía client).
        /// Ngăn tình trạng server đẩy stage cũ làm reset nhiệm vụ trên client.
        /// </summary>
        public static int TryAutoAdvance(CharModel ch)
        {
            int advanced = 0;
            int maxStage = Math.Max(41, Cache.Gi().QuestMeta.StageCount);
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");

            // Khởi động chuẩn tại Giai đoạn 1 (khớp hướng dẫn GĐ 1 — Lĩnh ngộ cổ pháp, tránh kẹt stage 0 bị mất hướng dẫn/mục tiêu)
            int curStage = ch.SaveData.Value<int?>("stage") ?? 0;
            if (curStage <= 0)
            {
                ch.SaveData["stage"] = 1;
                curStage = 1;
                ch.Dirty = true;
            }

            // Đánh dấu tự động du_linh_thuy CHỈ từ GĐ 11 trở đi (tránh nhảy cóc GĐ 11 khi có sẵn linh_thuy sớm)
            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
            if (curStage >= 11 && flags.Value<bool?>("du_linh_thuy") != true && ItemHandler.GetBagCount(bag, "linh_thuy") >= 2)
            {
                flags["du_linh_thuy"] = true;
                ch.Dirty = true;
            }

            // Đồng bộ cờ dung_dan_ngu_hanh khi nhân vật đang có buff Đan Ngũ Hành hiệu lực (khớp client Quest.daDungNguHanh)
            if (curStage >= 24 && flags.Value<bool?>("dung_dan_ngu_hanh") != true && HasUsedDanNguHanh(ch))
            {
                flags["dung_dan_ngu_hanh"] = true;
                ch.Dirty = true;
            }

            // Đồng bộ cờ GĐ 32: client gửi buoc="gap_an_may" nhưng kiểm tra HacThi.CO.GAP_AN_MAY = "gap_an_may_gu"
            if (flags.Value<bool?>("gap_an_may") == true && flags.Value<bool?>("gap_an_may_gu") != true)
            {
                flags["gap_an_may_gu"] = true;
                ch.Dirty = true;
            }

            // Đồng bộ cờ hoi_hang_tran_dan nếu nhân vật đã có Hàng Trần Đan (khớp client Quest.daHoiHangTranDan)
            if (curStage >= 40 && flags.Value<bool?>("hoi_hang_tran_dan") != true && OwnsOrEquipped(ch, "hang_tran_dan"))
            {
                flags["hoi_hang_tran_dan"] = true;
                ch.Dirty = true;
            }

            while (advanced < 20)
            {
                int stage = ch.SaveData.Value<int?>("stage") ?? 0;
                if (stage < 1 || stage > maxStage) break;
                if (!IsAutoAdvanceStage(stage)) break;
                if (!IsStageComplete(ch, stage)) break;

                ch.SaveData["stage"] = stage + 1;
                ch.Stones += CalcStageStones(stage);
                ch.Exp += (12 + stage * 4) * DatabaseManager.Manager.gI().ExpUp;
                ch.Dirty = true;
                advanced++;

                // Quà mở màn khi vừa qua giai đoạn 7 -> 8 (nhận hạt giống trồng vườn)
                if (stage == 7)
                {
                    GrantStage8SeedsIfNeeded(ch);
                }
                // Quà mở màn khi vừa tới giai đoạn 18 (khớp Quest.traoHatGd18() phía client!)
                if (stage == 17)
                {
                    GrantStage18SeedsIfNeeded(ch);
                }
            }

            if ((ch.SaveData.Value<int?>("stage") ?? 0) == 18)
                GrantStage18SeedsIfNeeded(ch);

            return advanced;
        }

        private static void GrantStage8SeedsIfNeeded(CharModel ch)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            if (flags.Value<bool?>("rw_hat_gd8") == true) return;
            flags["rw_hat_gd8"] = true;
            ItemHandler.AddBagItem(ch, "hat_linh_diep", 5);
            ItemHandler.AddBagItem(ch, "hat_huyet_thao", 5);
            ch.Dirty = true;
        }

        private static void GrantStage18SeedsIfNeeded(CharModel ch)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            if (flags.Value<bool?>("qua_hat_gd18") == true) return;
            if (RealmIdx(ch.RealmId) >= RealmIdx("luyen_khi_6")) return;
            flags["qua_hat_gd18"] = true;
            bool isBound = RealmIdx(ch.RealmId) < RealmIdx("luyen_khi_13");
            ItemHandler.AddBagItem(ch, "hat_linh_ngoc", 3, isBound: isBound);
            ItemHandler.AddBagItem(ch, "hat_xich_duong", 3, isBound: isBound);
            ch.Dirty = true;
        }

        public static void HandleTalk(CharModel ch, int rid, string flag)
        {
            if (string.IsNullOrWhiteSpace(flag) || !AllowedTalkFlags.Contains(flag))
            {
                AntiCheatDB.Log(ch, "invalid_talk_flag", $"Tried setting unauthorized flag `{flag}`");
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cờ đối thoại không hợp lệ."));
                return;
            }

            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            bool already = flags.Value<bool?>(flag) == true;
            flags[flag] = true;

            int stage = ch.SaveData.Value<int?>("stage") ?? 0;

            // Khởi động mạch nhiệm vụ khi đọc Bia Đá hoặc hỏi Thầy Ông Nội ở Giai đoạn 0
            if ((flag == "doc_bia_da" || flag == "hoi_dao_dong") && stage == 0)
            {
                ch.SaveData["stage"] = 1;
            }

            // Gặp Huấn Sư Huynh (Rừng Trúc) ở Giai đoạn 5 -> trao Trúc Kiếm + Bát Cơm Linh Mễ, reset bộ đếm quái GĐ 5 về 0
            if (flag == "nhan_viec_ly_thanh" && !already)
            {
                ch.SaveData["kills"] = 0;
                if (!OwnsOrEquipped(ch, "truc_kiem"))
                    ItemHandler.AddBagItem(ch, "truc_kiem", 1);
                ItemHandler.AddBagItem(ch, "bat_com_linh_me", 1);
                flags["rw_truc_kiem"] = true;
            }

            // Bái kiến Đại Phu ở Giai đoạn 7 -> trao 5 Hạt Linh Diệp + 5 Hạt Huyết Thảo
            if (flag == "bai_kien_dai_phu")
            {
                GrantStage8SeedsIfNeeded(ch);
            }

            TryAutoAdvance(ch);
            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("talk");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        public static void HandleTurnIn(CharModel ch, int rid)
        {
            long now = ServerUtils.CurrentTimeMillis();
            if (now - ch.LastQuestTurnInMs < 800)
            {
                AntiCheatDB.Log(ch, "quest_turnin_spam", $"dt={now - ch.LastQuestTurnInMs}ms");
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Thao tác quá nhanh."));
                return;
            }

            // Đảm bảo auto-advance trước nếu người chơi đã đạt sẵn điều kiện
            TryAutoAdvance(ch);

            int stage = ch.SaveData.Value<int?>("stage") ?? 0;
            int maxStage = Math.Max(41, Cache.Gi().QuestMeta.StageCount);
            if (stage > maxStage)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đã hoàn tất toàn bộ tuyến nhiệm vụ hiện tại."));
                return;
            }

            if (!TurnInStages.Contains(stage))
            {
                ch.CharacterHandler.PushState("quest_sync");
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Giai đoạn này tự chuyển khi đủ điều kiện, không cần trả NPC."));
                return;
            }

            if (!IsStageComplete(ch, stage))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Chưa hoàn thành đủ điều kiện nhiệm vụ."));
                return;
            }

            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");

            // Khấu trừ vật phẩm nộp & trao thưởng chính xác theo a.STAGE_REWARD của client
            switch (stage)
            {
                case 6:
                    flags["bao_cong_3"] = true;
                    if (flags.Value<bool?>("bao_cong_2") != true && !OwnsOrEquipped(ch, "truc_diep_boi"))
                        ItemHandler.AddBagItem(ch, "truc_diep_boi", 1);
                    break;
                case 13:
                    flags["bao_cong_4"] = true;
                    if (!OwnsOrEquipped(ch, "duoc_y_boi"))
                        ItemHandler.AddBagItem(ch, "duoc_y_boi", 1);
                    ItemHandler.AddBagItem(ch, "hat_linh_diep", 3);
                    ItemHandler.AddBagItem(ch, "hat_huyet_thao", 3);
                    break;
                case 15:
                    flags["bao_cong_yeu_cot"] = true;
                    ItemHandler.ConsumeBagItem(ch, "yeu_cot", 10);
                    ItemHandler.AddBagItem(ch, "phu_thanh_tam", 2);
                    ItemHandler.AddBagItem(ch, "phu_toc_hanh", 1);
                    ItemHandler.AddBagItem(ch, "hat_linh_diep", 2);
                    ItemHandler.AddBagItem(ch, "hat_huyet_thao", 2);
                    break;
                case 16:
                    flags["bao_cong_doc_dang"] = true;
                    ItemHandler.ConsumeBagItem(ch, "doc_dang_doc_dich", 10);
                    ItemHandler.AddBagItem(ch, "phu_kim_giap", 2);
                    ItemHandler.AddBagItem(ch, "phu_hoa", 1);
                    ItemHandler.AddBagItem(ch, "hat_thanh_tam", 2);
                    ItemHandler.AddBagItem(ch, "hat_linh_diep", 2);
                    break;
                case 23:
                    flags["bao_cong_xich_long"] = true;
                    ItemHandler.AddBagItem(ch, "co_bich_moc", 3);
                    ItemHandler.AddBagItem(ch, "tran_than_thach", 3);
                    break;
                case 28:
                    flags["bao_cong_xuyen_son"] = true;
                    ItemHandler.ConsumeBagItem(ch, "xuyen_son_giap_phien", 10);
                    break;
                case 29:
                    flags["bao_cong_tay_tam"] = true;
                    ItemHandler.ConsumeBagItem(ch, "tay_tam_dan", 3);
                    break;
                case 36:
                    flags["bao_cong_lap_cong_hau_ky"] = true;
                    ItemHandler.ConsumeBagItem(ch, "thuy_mach_bi_phien", 5);
                    ItemHandler.ConsumeBagItem(ch, "xich_diem_quy_dan", 2);
                    {
                        var bag36 = ItemHandler.EnsureObj(ch.SaveData, "bag");
                        string phe = (ch.SaveData.Value<string>("phe") ?? "").Trim();
                        string firstLenh = string.Equals(phe, "ma_dao", StringComparison.OrdinalIgnoreCase) ? "tu_si_hon" : "tru_ma_lenh";
                        string secondLenh = firstLenh == "tru_ma_lenh" ? "tu_si_hon" : "tru_ma_lenh";
                        if (ItemHandler.GetBagCount(bag36, firstLenh) >= 50)
                            ItemHandler.ConsumeBagItem(ch, firstLenh, 50);
                        else if (ItemHandler.GetBagCount(bag36, secondLenh) >= 50)
                            ItemHandler.ConsumeBagItem(ch, secondLenh, 50);
                    }
                    break;
                case 39:
                    flags["bao_cong_nop_le_ket_dan"] = true;
                    ItemHandler.ConsumeBagItem(ch, "nguu_sung", 3);
                    ItemHandler.ConsumeBagItem(ch, "nanh_ho", 3);
                    break;
            }

            ch.LastQuestTurnInMs = now;
            ch.SaveData["stage"] = stage + 1;
            int expGain = (25 + stage * 10) * DatabaseManager.Manager.gI().ExpUp;
            int stoneGain = CalcStageStones(stage);
            ch.Exp += expGain;
            ch.Stones += stoneGain;

            // Kiểm tra luôn xem giai đoạn kế tiếp có tự chuyển tiếp không
            TryAutoAdvance(ch);

            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("quest_turnin");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Hoàn thành nhiệm vụ (+{expGain} Đạo Hạnh, +{stoneGain} Linh Thạch)!"));
        }

        public static void HandleChooseBinhKhi(CharModel ch, int rid, string itemId)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            if (!string.IsNullOrEmpty(flags.Value<string>("dai_phu_binh_khi")) || flags.Value<bool?>("binh_khi_da_nhan") == true)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ngươi đã chọn binh khí tân thủ rồi."));
                return;
            }
            var allowed = Cache.Gi().QuestMeta.BinhKhiChoices;
            if (string.IsNullOrWhiteSpace(itemId) || (allowed.Count > 0 && !allowed.Contains(itemId)))
            {
                AntiCheatDB.Log(ch, "illegal_binhkhi_choice", $"Tried claiming `{itemId}` as starter weapon", 2);
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Binh khí tân thủ không hợp lệ."));
                return;
            }

            // Cờ chính xác của client: Quest.BINH_KHI_FLAG = "dai_phu_binh_khi", cộng thẳng vào túi khớp Inventory.add(t, 1)
            flags["dai_phu_binh_khi"] = itemId;
            flags["binh_khi_da_nhan"] = true;
            ItemHandler.AddBagItem(ch, itemId, 1);
            TryAutoAdvance(ch);
            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("quest_binhkhi");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Đã nhận binh khí tân thủ!"));
        }

        /// <summary>
        /// Ánh xạ chính xác propId ngoài bản đồ -> vật phẩm cộng vào túi + cooldown + có lưu harvested vĩnh viễn hay không.
        /// </summary>
        private static (string itemId, int regrowSec, bool permanentHarvest, int maxCap) ResolveGatherProp(string propId)
        {
            var id = propId.ToLowerInvariant();
            if (id.StartsWith("thao_")) return ("tay_ue_thao", 10, false, 3);
            if (id.StartsWith("clue_")) return (null, 0, true, 0);
            if (id == "manh_bi_tich_thuong") return ("manh_bi_tich_thuong", 0, true, 1);
            if (id.StartsWith("mang_")) return ("mang_truc", 20, false, 99);
            if (id.StartsWith("linh_chi_")) return ("nam_linh_chi", 10, false, 99);
            if (id.StartsWith("phong_thao_") || id.Contains("phong_linh_thao")) return ("phong_linh_thao", 15, false, 99);
            if (id.StartsWith("phong_tinh_")) return ("phong_tinh_thach", 20, false, 99);
            if (id.Contains("han_tinh")) return ("han_tinh_thach", 30, false, 99);
            if (id.Contains("tu_tinh")) return ("tu_tinh_thach", 30, false, 99);
            if (id.Contains("luc_tinh")) return ("luc_tinh_thach", 60, false, 99);
            if (id.StartsWith("linh_tuyen")) return ("linh_tuyen_thuy", 10, false, 99);
            if (id.StartsWith("truc_gia_")) return ("truc_tam", 20, false, 99);
            if (id.StartsWith("canh_kho_") || id == "co_thu_linh_moc") return ("canh_kho", 20, false, 99);
            return (null, 10, true, 0);
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> _lastGatherByUid = new();

        public static void HandleGather(CharModel ch, int rid, string propId)
        {
            if (string.IsNullOrWhiteSpace(propId))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không thể thu thập lúc này."));
                return;
            }

            long now = ServerUtils.CurrentTimeMillis();
            if (_lastGatherByUid.TryGetValue(ch.Uid, out var prevG) && now - prevG < 1100)
            {
                AntiCheatDB.Log(ch, "gather_spam", $"prop={propId} dt={now - prevG}ms");
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Thao tác quá nhanh."));
                return;
            }

            var (itemId, regrowSec, permanentHarvest, maxCap) = ResolveGatherProp(propId);
            bool isKnownClue = propId.StartsWith("clue_", StringComparison.OrdinalIgnoreCase) ||
                               propId.StartsWith("manh_bi_tich", StringComparison.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(itemId) && !isKnownClue)
            {
                AntiCheatDB.Log(ch, "forged_gather_prop", $"Unknown propId `{propId}` on map `{ch.MapId}`", 2);
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không thể thu thập lúc này."));
                return;
            }
            _lastGatherByUid[ch.Uid] = now;

            // Kiểm tra cooldown hồi mọc ngắn cho vật phẩm tái sinh
            if (regrowSec > 0 && ch.GatherCooldowns.TryGetValue(propId, out var readyAt) && now < readyAt)
            {
                int retryAfter = Math.Max(1, (int)Math.Ceiling((readyAt - now) / 1000.0));
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Linh thảo này chưa mọc lại.",
                    extra: new Dictionary<string, object> { ["retryAfter"] = retryAfter }));
                return;
            }

            var harvested = ItemHandler.EnsureObj(ch.SaveData, "harvested");
            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
            int curStage = ch.SaveData.Value<int?>("stage") ?? 0;
            var curFlags = ItemHandler.EnsureObj(ch.SaveData, "flags");

            // Khớp điều kiện giai đoạn hái của client: tránh nhặt manh mối GĐ 6 hay Tẩy Uế Thảo trước lúc mở giai đoạn
            if (propId.StartsWith("clue_", StringComparison.OrdinalIgnoreCase) && curStage != 6)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Chưa tới lúc điều tra manh mối này."));
                return;
            }
            if (propId.StartsWith("thao_", StringComparison.OrdinalIgnoreCase) && curStage < 2)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Hãy đọc Bia Đá hoặc hỏi Thầy Ông Nội trước khi hái Tẩy Uế Thảo."));
                return;
            }
            if (string.Equals(propId, "manh_bi_tich_thuong", StringComparison.OrdinalIgnoreCase)
                && curFlags.Value<bool?>("bi_tich_nhan_viec") != true
                && curFlags.Value<bool?>("bi_tich_start") != true
                && curStage != 14)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Hãy gặp Tàng Kinh Lão Nhân nhận việc Bí Tịch trước."));
                return;
            }

            // Nếu là vật phẩm một lần (clue_*, manh_bi_tich_thuong) đã nhặt rồi -> trả ok luôn để không lỗi
            if (permanentHarvest && harvested[propId] != null && harvested[propId].Type != JTokenType.Null)
            {
                if (string.Equals(propId, "manh_bi_tich_thuong", StringComparison.OrdinalIgnoreCase))
                {
                    var flagsCheck = ItemHandler.EnsureObj(ch.SaveData, "flags");
                    bool biTichDone = flagsCheck.Value<bool?>("bi_tich_hoan_thanh") == true || flagsCheck.Value<bool?>("bi_tich_done") == true;
                    if (!biTichDone && ItemHandler.GetBagCount(bag, "manh_bi_tich_thuong") < 1)
                    {
                        ItemHandler.AddBagItem(ch, "manh_bi_tich_thuong", 1);
                        ch.Dirty = true;
                        CharacterDB.Update(ch);
                    }
                }
                TryAutoAdvance(ch);
                ch.CharacterHandler.PushState("gather");
                ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
                return;
            }

            // Cộng vật phẩm thực vào túi đồ (fix lỗi gốc: trước đây server KHÔNG cộng tay_ue_thao vào bag!)
            if (!string.IsNullOrEmpty(itemId))
            {
                int curCount = ItemHandler.GetBagCount(bag, itemId);
                if (maxCap > 0 && curCount >= maxCap && itemId == "tay_ue_thao")
                {
                    TryAutoAdvance(ch);
                    ch.CharacterHandler.PushState("gather");
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                        extra: new Dictionary<string, object> { ["regrowAfter"] = regrowSec, ["du"] = true }));
                    return;
                }
                if (!ItemHandler.AddBagItem(ch, itemId, 1))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Túi đồ đã đầy."));
                    return;
                }
            }

            if (regrowSec > 0)
                ch.GatherCooldowns[propId] = now + regrowSec * 1000L;

            if (permanentHarvest)
                harvested[propId] = true;

            ch.Exp += 5 * DatabaseManager.Manager.gI().ExpUp;
            ch.Stones += 2 * DatabaseManager.Manager.gI().StoneUp;

            // Quan trọng: Tự chuyển giai đoạn (ví dụ đủ 3 Tẩy Uế Thảo -> Stage 2 -> Stage 3!)
            TryAutoAdvance(ch);

            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("gather");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                extra: new Dictionary<string, object>
                {
                    ["regrowAfter"] = Math.Max(10, regrowSec),
                    ["itemId"] = itemId ?? ""
                }));
        }

        /// <summary>
        /// Giai đoạn 4: Uống Tẩy Tuỷ Thang & Đả Tọa tại đài đá bên suối (client gửi cmd "ritual.tayTuy").
        /// </summary>
        public static void HandleRitualTayTuy(CharModel ch, int rid)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            int stage = ch.SaveData.Value<int?>("stage") ?? 0;
            bool isAdmin = ch.Player?.IsAdmin == true;

            if (flags.Value<bool?>("tay_tuy_xong") == true && RealmIdx(ch.RealmId) >= RealmIdx("luyen_khi_1"))
            {
                TryAutoAdvance(ch);
                ch.CharacterHandler.PushState("ritual_taytuy");
                ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
                return;
            }

            if (!isAdmin && stage != 4 && RealmIdx(ch.RealmId) >= RealmIdx("luyen_khi_1"))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ngươi đã vượt qua nghi thức Tẩy Tuỷ rồi."));
                return;
            }

            // Yêu cầu & khấu trừ Tẩy Tuỷ Thang
            if (!ItemHandler.ConsumeBagItem(ch, "tay_tuy_thang", 1) && !isAdmin)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cần 1 bát Tẩy Tuỷ Thang trong túi để tiến hành nghi thức."));
                return;
            }

            flags["tay_tuy_xong"] = true;
            flags.Remove("tay_tuy_that_bai");
            if (RealmIdx(ch.RealmId) < RealmIdx("luyen_khi_1"))
            {
                ch.RealmId = "luyen_khi_1";
                ch.SaveData["lenCanhLuc"] = ServerUtils.CurrentTimeMillis();
                ch.RecalculateStats(refill: true);
            }

            TryAutoAdvance(ch);
            ch.Dirty = true;
            CharacterDB.Update(ch);

            ch.CharacterHandler.SendMessage(Service.Cs(ch));
            ch.CharacterHandler.PushState("ritual_taytuy");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Tẩy Tuỷ thành công — đột phá Luyện Khí Tầng 1!"));
        }

        /// <summary>
        /// Giai đoạn 10: Uống Linh Dược (tu_khi_duoc) tại đài đá trong vườn (client gửi cmd "qi.surge").
        /// </summary>
        public static void HandleQiSurge(CharModel ch, int rid)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            int stage = ch.SaveData.Value<int?>("stage") ?? 0;
            bool isAdmin = ch.Player?.IsAdmin == true;

            if (!isAdmin && stage != 10 && flags.Value<bool?>("dung_tu_khi_duoc") == true)
            {
                TryAutoAdvance(ch);
                ch.CharacterHandler.PushState("qi_surge");
                ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
                return;
            }

            if (!ItemHandler.ConsumeBagItem(ch, "tu_khi_duoc", 1) && !isAdmin)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cần 1 bình Linh Dược trong túi để dẫn khí."));
                return;
            }

            flags["dung_tu_khi_duoc"] = true;
            var curRealm = Cache.Gi().GetRealm(ch.RealmId);
            if (curRealm.ExpMax > 0 && ch.Exp < curRealm.ExpMax)
            {
                ch.Exp = curRealm.ExpMax;
            }

            TryAutoAdvance(ch);
            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("qi_surge");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Tụ Khí thành công — Đạo Hạnh đã viên mãn, hãy phá quan!"));
        }

        /// <summary>
        /// Giai đoạn 8: Múc nước tại Hồ Bích Thủy mở nguồn nước tưới vĩnh viễn (client gửi cmd "lake.scoop").
        /// </summary>
        public static void HandleLakeScoop(CharModel ch, int rid)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            flags["ho_bich_thuy_da_muc"] = true;
            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("lake_scoop");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Đã mở nguồn nước tưới vĩnh viễn!"));
        }

        /// <summary>
        /// Giai đoạn 17: Trả lời Bách Khoa tại Thầy Ông Nội (đủ 5 câu thưởng 300 Linh Thạch + cờ bao_cong_bach_khoa).
        /// </summary>
        public static void HandleBachKhoaAnswer(CharModel ch, int rid, bool correct)
        {
            if (correct && (ch.SaveData.Value<int?>("stage") ?? 0) == 17)
            {
                var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                int cur = flags.Value<int?>("bach_khoa_17_1_progress") ?? 0;
                if (cur < 5)
                {
                    cur++;
                    flags["bach_khoa_17_1_progress"] = cur;
                    if (cur >= 5 && flags.Value<bool?>("bao_cong_bach_khoa") != true)
                    {
                        flags["bao_cong_bach_khoa"] = true;
                        ch.Stones += 300 * DatabaseManager.Manager.gI().StoneUp;
                    }
                }
                ch.Exp += 15 * DatabaseManager.Manager.gI().ExpUp;
                TryAutoAdvance(ch);
                ch.Dirty = true;
                ch.CharacterHandler.PushState("bachkhoa");
            }
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        private static void GiveOrDropLoot(CharModel ch, MonsterMap mob, string itemId, int qty = 1)
        {
            if (ItemHandler.AddBagItem(ch, itemId, qty)) return;
            if (ch.Zone == null) return;
            var loot = new Model.Map.GroundLoot
            {
                Id = "lt_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                ItemId = itemId,
                Qty = qty,
                X = (int)Math.Round(mob.X),
                Y = (int)Math.Round(mob.Y),
                OwnerUid = ch.Uid,
                ExpireAtMs = ServerUtils.CurrentTimeMillis() + 60000
            };
            ch.Zone.Loots[loot.Id] = loot;
            ch.Zone.ZoneHandler.Broadcast(Service.Loot(new[] { loot.ToWireObject() }));
        }

        /// <summary>
        /// Thả vật phẩm chìa khóa nhiệm vụ trực tiếp xuống mặt đất kèm hiệu ứng bay rơi (ox/oy + hào quang vàng boss)
        /// để người chơi nhìn thấy rõ hiệu ứng rớt chìa khóa và tự lại gần nhặt vào túi.
        /// </summary>
        private static void DropQuestKeyOnGround(CharModel ch, MonsterMap mob, string itemId, string toastMsg)
        {
            if (ch == null || mob == null) return;
            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
            if (ItemHandler.GetBagCount(bag, itemId) >= 1) return;

            if (ch.Zone == null)
            {
                ItemHandler.AddBagItem(ch, itemId, 1);
                return;
            }

            // Chống rớt trùng nhiều chìa khóa cùng lúc trên mặt đất cho cùng một người chơi
            foreach (var existing in ch.Zone.Loots.Values)
            {
                if (existing.ItemId == itemId && existing.OwnerUid == ch.Uid)
                    return;
            }

            int ox = (int)Math.Round(mob.X);
            int oy = (int)Math.Round(mob.Y);
            int dx = ServerUtils.RandomNumber(-26, 27);
            int dy = ServerUtils.RandomNumber(10, 28);
            var loot = new Model.Map.GroundLoot
            {
                Id = "lt_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                ItemId = itemId,
                Qty = 1,
                OriginX = ox,
                OriginY = oy,
                X = Math.Max(32, ox + dx),
                Y = Math.Max(32, oy + dy),
                IsBoss = true,
                OwnerUid = ch.Uid,
                ExpireAtMs = ServerUtils.CurrentTimeMillis() + 120_000
            };
            ch.Zone.Loots[loot.Id] = loot;
            ch.Zone.ZoneHandler.Broadcast(Service.Loot(new[] { loot.ToWireObject() }));
            if (!string.IsNullOrEmpty(toastMsg))
                ch.CharacterHandler?.SendMessage(Service.Toast(toastMsg));
        }

        /// <summary>
        /// Ghi nhận nhiệm vụ "gây sát thương lên Boss (không cần hạ)" ngay khi đánh trúng (GĐ 21 Huyết Xích Cấm Địa + Mảnh Xích Long).
        /// </summary>
        public static void OnMonsterDamaged(CharModel ch, MonsterMap mob)
        {
            if (ch == null || mob == null) return;
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            int stage = ch.SaveData.Value<int?>("stage") ?? 0;
            string type = (mob.Type ?? "").ToLowerInvariant();
            bool changed = false;

            // GĐ 21: Gây sát thương lên Boss Huyết Xích Cấm Địa (Xích Mãng Vương / Thạch Mạch Vương / U Minh Cự Mãng) — KHÔNG cần hạ!
            if (stage == 21
                && flags.Value<bool?>("huyet_sac_boss") != true
                && (type == "xich_mang_vuong" || type == "u_minh_cu_mang" || type == "thach_mach_vuong" || type.Contains("xich_mang")))
            {
                flags["huyet_sac_boss"] = true;
                TryAutoAdvance(ch);
                changed = true;
                ch.CharacterHandler?.SendMessage(Service.Toast("Đã vượt qua thử thách Huyết Xích Cấm Địa!"));
            }

            // Đánh trúng Thần Thú Xích Long -> trao Mảnh Yêu Đan Cấp 3 (tối đa 3 mảnh, cách nhau 2.5 giờ — khớp Quest.traoManhXichLong!)
            if (type == "than_thu_xich_long")
            {
                int count = flags.Value<int?>("manh_yd3_xich_long") ?? 0;
                long lastAt = flags.Value<long?>("manh_yd3_xich_long_t") ?? 0;
                long now = ServerUtils.CurrentTimeMillis();
                if (count < 3 && now - lastAt >= 9_000_000L)
                {
                    if (ItemHandler.AddBagItem(ch, "manh_yeu_dan_cap_3", 1, isBound: true))
                    {
                        flags["manh_yd3_xich_long"] = count + 1;
                        flags["manh_yd3_xich_long_t"] = now;
                        changed = true;
                        ch.CharacterHandler?.SendMessage(Service.Toast($"Đánh trúng Xích Long — nhận Mảnh Yêu Đan Cấp 3 ({count + 1}/3)."));
                    }
                }
            }

            if (changed)
            {
                ch.Dirty = true;
                ch.CharacterHandler?.PushState("quest_hit");
            }
        }

        /// <summary>
        /// Chia công nhiệm vụ cho mọi người chơi cùng góp sức đánh Boss/Quái đặc biệt (không cần last-hit!).
        /// </summary>
        public static void OnBossAssistKilled(CharModel ch, MonsterMap mob)
        {
            if (ch == null || mob == null) return;
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
            int stage = ch.SaveData.Value<int?>("stage") ?? 0;
            string type = (mob.Type ?? "").ToLowerInvariant();
            bool changed = false;

            switch (type)
            {
                case "than_thu_xich_long":
                    // Khớp client Quest.recordXichLongKill(): chỉ bật cờ ở GĐ 23
                    if (stage == 23 && flags.Value<bool?>("ha_xich_long") != true)
                    {
                        flags["ha_xich_long"] = true;
                        changed = true;
                    }
                    break;
                case "linh_ho_tran_son":
                case "song_duc_ma_bao":
                    if (stage >= 24 && stage <= 34 && flags.Value<bool?>("ha_linh_ho") != true)
                    {
                        flags["ha_linh_ho"] = true;
                        changed = true;
                    }
                    break;
                case "xuyen_son_giap":
                    if (mob.BienDi)
                    {
                        if (ServerUtils.RandomNumber(0, 100) < 10)
                        {
                            GiveOrDropLoot(ch, mob, "xuyen_son_giap_phien", 1);
                            ch.CharacterHandler?.SendMessage(Service.Toast("Hạ Xuyên Sơn Giáp Biến Dị — nhận Xuyên Sơn Giáp Phiến ×1!"));
                            changed = true;
                        }
                        if (stage == 28)
                        {
                            int curXsg = Math.Max(flags.Value<int?>("ha_xsg_bien_di") ?? 0, flags.Value<int?>("xsg_bien_di") ?? 0);
                            if (curXsg < 5)
                            {
                                int nextXsg = curXsg + 1;
                                flags["ha_xsg_bien_di"] = nextXsg;
                                flags["xsg_bien_di"] = nextXsg;
                                ch.CharacterHandler?.SendMessage(Service.Toast($"Đã hạ Xuyên Sơn Giáp Biến Dị ({nextXsg}/5)!"));
                                changed = true;
                            }
                        }
                    }
                    break;
                case "thach_quy":
                    if (mob.BienDi)
                    {
                        // Chuẩn tỉ lệ Thạch Quy Biến Dị: Mảnh Bia Thủy Mạch 10%, Xích Diễm Quy Đan 5%, Quy Tức Thủy Châu 5%
                        if (ServerUtils.RandomNumber(0, 100) < 10)
                        {
                            GiveOrDropLoot(ch, mob, "thuy_mach_bi_phien", 1);
                            ch.CharacterHandler?.SendMessage(Service.Toast("Hạ Thạch Quy Biến Dị — nhận Mảnh Bia Thủy Mạch ×1!"));
                            changed = true;
                        }
                        if (ServerUtils.RandomNumber(0, 100) < 5)
                        {
                            GiveOrDropLoot(ch, mob, "xich_diem_quy_dan", 1);
                            ch.CharacterHandler?.SendMessage(Service.Toast("Hạ Thạch Quy Biến Dị — nhận Xích Diễm Quy Đan ×1!"));
                            changed = true;
                        }
                        if (ServerUtils.RandomNumber(0, 100) < 5)
                        {
                            GiveOrDropLoot(ch, mob, "quy_tuc_thuy_chau", 1);
                            ch.CharacterHandler?.SendMessage(Service.Toast("Hạ Thạch Quy Biến Dị — nhận Quy Tức Thủy Châu ×1!"));
                            changed = true;
                        }
                        if (stage == 36)
                        {
                            int curTq = flags.Value<int?>("ha_tq_bien_di") ?? 0;
                            if (curTq < 50)
                            {
                                flags["ha_tq_bien_di"] = curTq + 1;
                                ch.CharacterHandler?.SendMessage(Service.Toast($"Đã hạ Thạch Quy Biến Dị ({curTq + 1}/50)!"));
                                changed = true;
                            }
                        }
                    }
                    break;
                case "hsg_thiet_thu":
                case "hsg_xa_thi":
                case "hsg_bang_thi":
                case "hsg_giao_chu":
                case "hsg_van_dien":
                    if (TryGrantHacSatOrb(ch, mob, type, stage))
                        changed = true;
                    break;
                case "hoang_cuu_bao":
                    // Khớp client Quest.ghiHaBiCanh("hoang_cuu_bao"): chỉ bật cờ ở GĐ 31
                    if (stage == 31 && flags.Value<bool?>("ha_hoang_cuu_bao") != true)
                    {
                        flags["ha_hoang_cuu_bao"] = true;
                        changed = true;
                    }
                    break;
                case "yl_toc_truong":
                    // Khớp client Quest.ghiHaBiCanh("toc_truong"): chỉ bật cờ ở GĐ 30
                    if (stage == 30 && flags.Value<bool?>("ha_toc_truong") != true)
                    {
                        flags["ha_toc_truong"] = true;
                        changed = true;
                    }
                    break;
                case "thach_giap_yeu":
                    if (flags.Value<bool?>("hang_dong_da_nhan") == true
                        && flags.Value<bool?>("hang_dong_da_lay_ruong") != true
                        && ItemHandler.GetBagCount(bag, "thach_giap_tinh_hach") < 1)
                    {
                        DropQuestKeyOnGround(ch, mob, "thach_giap_tinh_hach",
                            "Thạch Giáp Yêu vừa rớt Chìa Khoá Hang Động (Thạch Giáp Tinh Hạch) — hãy lại gần nhặt!");
                        changed = true;
                    }
                    break;
                case "hac_y_ta_tu_1":
                case "hac_y_ta_tu_2":
                case "hac_y_ta_tu_3":
                    if (TryGrantHacThiAmHieuPiece(ch, mob, type, stage, flags, bag))
                        changed = true;
                    break;
                case "phuc_kich_ta_tu":
                    if (stage == 33 && flags.Value<bool?>("giao_chuyen_dau") == true)
                    {
                        int curPk = flags.Value<int?>("hac_phuc_kich") ?? 0;
                        if (curPk < 3)
                        {
                            flags["hac_phuc_kich"] = curPk + 1;
                            ch.CharacterHandler?.SendMessage(Service.Toast($"Đã tiêu diệt Tà Tu Phục Kích ({curPk + 1}/3)!"));
                            changed = true;
                        }
                    }
                    break;
            }

            if (stage == 21 && (type.Contains("xich_mang") || type == "u_minh_cu_mang" || type == "thach_mach_vuong"))
            {
                if (flags.Value<bool?>("huyet_sac_boss") != true)
                {
                    flags["huyet_sac_boss"] = true;
                    changed = true;
                }
            }
            if (stage == 30 && type.Contains("toc_truong") && flags.Value<bool?>("ha_toc_truong") != true)
            {
                flags["ha_toc_truong"] = true;
                changed = true;
            }

            if (changed)
            {
                TryAutoAdvance(ch);
                ch.Dirty = true;
                ch.CharacterHandler?.PushState("boss_assist");
            }
        }

        private static bool TryGrantHacThiAmHieuPiece(CharModel ch, MonsterMap mob, string mobType, int stage, JObject flags, JObject bag)
        {
            if (flags.Value<bool?>("gap_an_may") == true && flags.Value<bool?>("gap_an_may_gu") != true)
                flags["gap_an_may_gu"] = true;

            if (stage != 32 || flags.Value<bool?>("gap_an_may_gu") != true || flags.Value<bool?>("doc_am_hieu") == true)
                return false;

            string manh = mobType switch
            {
                "hac_y_ta_tu_1" => "manh_giay_am_hieu_1",
                "hac_y_ta_tu_2" => "manh_giay_am_hieu_2",
                "hac_y_ta_tu_3" => "manh_giay_am_hieu_3",
                _ => null
            };
            if (string.IsNullOrEmpty(manh) || ItemHandler.GetBagCount(bag, manh) >= 1)
                return false;

            GiveOrDropLoot(ch, mob, manh, 1);
            int have = (ItemHandler.GetBagCount(bag, "manh_giay_am_hieu_1") > 0 ? 1 : 0)
                     + (ItemHandler.GetBagCount(bag, "manh_giay_am_hieu_2") > 0 ? 1 : 0)
                     + (ItemHandler.GetBagCount(bag, "manh_giay_am_hieu_3") > 0 ? 1 : 0);
            string pieceName = manh == "manh_giay_am_hieu_1" ? "Thượng"
                             : manh == "manh_giay_am_hieu_2" ? "Trung" : "Hạ";
            string msg = have >= 3
                ? $"Đã thu đủ 3/3 Mảnh Giấy Ám Hiệu ({pieceName}) — về gặp Lão Ăn Mày Gù ở Ma Động nhận Quỷ Diện!"
                : $"Đã thu được Mảnh Giấy Ám Hiệu · {pieceName} ({have}/3)!";
            ch.CharacterHandler?.SendMessage(Service.Toast(msg));
            return true;
        }

        private static readonly string[] FiveElementOrbs =
        {
            "huyet_ngung_kim", "huyet_ngung_moc", "huyet_ngung_thuy", "huyet_ngung_hoa", "huyet_ngung_tho"
        };

        /// <summary>
        /// GĐ 40 (Hàng Trần Đan): Rơi 5 viên Huyết Ngưng Ngũ Hành từ 5 Boss Hắc Sát Giáo.
        /// </summary>
        private static bool TryGrantHacSatOrb(CharModel ch, MonsterMap mob, string mobType, int stage)
        {
            string primaryOrb = mobType switch
            {
                "hsg_thiet_thu" => "huyet_ngung_kim",
                "hsg_xa_thi"    => "huyet_ngung_moc",
                "hsg_bang_thi"  => "huyet_ngung_thuy",
                "hsg_giao_chu"  => "huyet_ngung_hoa",
                "hsg_van_dien"  => "huyet_ngung_tho",
                _ => null
            };
            if (string.IsNullOrEmpty(primaryOrb)) return false;

            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
            string orbToDrop = primaryOrb;
            // Giáo Chủ Hắc Sát ưu tiên rơi viên ngũ hành người chơi còn thiếu nếu đã có Hỏa!
            if (mobType == "hsg_giao_chu" && ItemHandler.GetBagCount(bag, primaryOrb) > 0)
            {
                foreach (var candidate in FiveElementOrbs)
                {
                    if (ItemHandler.GetBagCount(bag, candidate) < 1) { orbToDrop = candidate; break; }
                }
            }

            bool guarantee = stage >= 39 && ItemHandler.GetBagCount(bag, orbToDrop) < 1;
            if (!guarantee && ServerUtils.RandomNumber(0, 100) >= 50) return false;

            GiveOrDropLoot(ch, mob, orbToDrop, 1);
            string orbName = Cache.Gi().Items.TryGetValue(orbToDrop, out var it) ? it.Name : orbToDrop;
            ch.CharacterHandler?.SendMessage(Service.Toast($"Đoạt được {orbName}!"));
            return true;
        }

        /// <summary>
        /// Cập nhật rơi vật phẩm nhiệm vụ & cờ hạ Boss/quái khi người chơi tiêu diệt quái.
        /// Được gọi từ CharacterHandler.OnKillMonster trước khi PushState("kill").
        /// </summary>
        public static void OnMonsterKilled(CharModel ch, MonsterMap mob)
        {
            if (ch == null || mob == null) return;
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
            int stage = ch.SaveData.Value<int?>("stage") ?? 0;
            string type = (mob.Type ?? "").ToLowerInvariant();
            string mapId = (ch.MapId ?? "").ToLowerInvariant();

            // 0. Bộ đếm quái nhiệm vụ GĐ 5 & GĐ 6 (khớp chính xác Quest.addKill() phía client — KHÔNG dùng tổng ch.Kills suốt đời!)
            if (!IsHumanMob(type))
            {
                if (stage == 5 && flags.Value<bool?>("nhan_viec_ly_thanh") == true)
                {
                    int curQ5 = ch.SaveData.Value<int?>("kills") ?? 0;
                    if (curQ5 < 5)
                        ch.SaveData["kills"] = curQ5 + 1;
                }
                else if (stage == 6)
                {
                    int curQ6 = ch.SaveData.Value<int?>("patrolKills") ?? 0;
                    if (curQ6 < 5)
                        ch.SaveData["patrolKills"] = curQ6 + 1;
                }
            }

            // 1. Vật phẩm nhiệm vụ theo từng loại quái (nếu túi đầy tự rớt ra mặt đất tránh mất đồ!)
            switch (type)
            {
                case "duoc_linh_thu":
                    if (stage == 11 || ServerUtils.RandomNumber(0, 100) < 60)
                    {
                        GiveOrDropLoot(ch, mob, "linh_thuy", 1);
                        if (stage >= 11 && ItemHandler.GetBagCount(bag, "linh_thuy") >= 2)
                            flags["du_linh_thuy"] = true;
                    }
                    break;

                case "yeu_quai_ha_pham":
                    {
                        bool biTichDone = flags.Value<bool?>("bi_tich_hoan_thanh") == true
                                          || flags.Value<bool?>("bi_tich_done") == true;
                        bool canDropBiTichHa = !biTichDone
                                               && ItemHandler.GetBagCount(bag, "manh_bi_tich_ha") < 1
                                               && (flags.Value<bool?>("bi_tich_nhan_viec") == true
                                                   || flags.Value<bool?>("bi_tich_start") == true
                                                   || flags.Value<bool?>("phi_diep_da_trao") == true
                                                   || flags.Value<bool?>("bi_tich_dai_phu_chi") == true
                                                   || stage == 14
                                                   || RealmIdx(ch.RealmId) >= RealmIdx("luyen_khi_4"));
                        if (canDropBiTichHa)
                        {
                            if (ItemHandler.AddBagItem(ch, "manh_bi_tich_ha", 1))
                            {
                                ch.CharacterHandler.SendMessage(Service.Toast("Đã đoạt được Mảnh Bí Tịch · Hạ! Mang về cho Tàng Kinh Lão Nhân."));
                            }
                            else
                            {
                                GiveOrDropLoot(ch, mob, "manh_bi_tich_ha", 1);
                                ch.CharacterHandler.SendMessage(Service.Toast("Túi đồ đã đầy — Mảnh Bí Tịch · Hạ rơi dưới đất, hãy dọn túi rồi nhặt!"));
                            }
                        }
                        if (stage == 15 || ServerUtils.RandomNumber(0, 100) < 70)
                        {
                            GiveOrDropLoot(ch, mob, "yeu_cot", 1);
                        }
                        if (ServerUtils.RandomNumber(0, 100) < 35)
                            GiveOrDropLoot(ch, mob, "huyen_thiet_khoang", 1);
                        break;
                    }

                case "doc_dang_yeu":
                    if (stage == 16 || ServerUtils.RandomNumber(0, 100) < 75)
                    {
                        GiveOrDropLoot(ch, mob, "doc_dang_doc_dich", 1);
                    }
                    break;

                case "thach_giap_yeu":
                    if (flags.Value<bool?>("hang_dong_da_nhan") == true
                        && flags.Value<bool?>("hang_dong_da_lay_ruong") != true
                        && ItemHandler.GetBagCount(bag, "thach_giap_tinh_hach") < 1)
                    {
                        DropQuestKeyOnGround(ch, mob, "thach_giap_tinh_hach",
                            "Thạch Giáp Yêu vừa rớt Chìa Khoá Hang Động (Thạch Giáp Tinh Hạch) — hãy lại gần nhặt!");
                    }
                    GiveOrDropLoot(ch, mob, "huyen_thiet_khoang", 1);
                    break;

                case "thach_yeu":
                case "thach_ma":
                case "htd_thach_ma":
                    if (ServerUtils.RandomNumber(0, 100) < 55)
                        GiveOrDropLoot(ch, mob, "huyen_thiet_khoang", 1);
                    break;

                case "xuyen_son_giap":
                    // Chỉ Xuyên Sơn Giáp Biến Dị mới tính GĐ 28 (cần 5 con) và có 10% tỉ lệ rớt Xuyên Sơn Giáp Phiến!
                    if (mob.BienDi)
                    {
                        if (ServerUtils.RandomNumber(0, 100) < 10)
                        {
                            GiveOrDropLoot(ch, mob, "xuyen_son_giap_phien", 1);
                            ch.CharacterHandler?.SendMessage(Service.Toast("Hạ Xuyên Sơn Giáp Biến Dị — rơi Xuyên Sơn Giáp Phiến ×1!"));
                        }
                        if (stage == 28)
                        {
                            int curXsg = Math.Max(flags.Value<int?>("ha_xsg_bien_di") ?? 0, flags.Value<int?>("xsg_bien_di") ?? 0);
                            if (curXsg < 5)
                            {
                                int nextXsg = curXsg + 1;
                                // Cờ chính xác của client: Quest.XSG_FLAG = "ha_xsg_bien_di" (cần 5)
                                flags["ha_xsg_bien_di"] = nextXsg;
                                flags["xsg_bien_di"] = nextXsg;
                                ch.CharacterHandler?.SendMessage(Service.Toast($"Đã hạ Xuyên Sơn Giáp Biến Dị ({nextXsg}/5)!"));
                            }
                        }
                    }
                    break;

                case "thach_quy":
                    // Chuẩn tỉ lệ khi hạ Thạch Quy Biến Dị:
                    // - Mảnh Bia Thủy Mạch (`thuy_mach_bi_phien`): 10%
                    // - Xích Diễm Quy Đan (`xich_diem_quy_dan`): 5%
                    // - Quy Tức Thủy Châu (`quy_tuc_thuy_chau`): 5%
                    // - Tiến độ GĐ 36 (`ha_tq_bien_di`): +1 (tối đa 50)
                    if (mob.BienDi)
                    {
                        if (ServerUtils.RandomNumber(0, 100) < 10)
                        {
                            GiveOrDropLoot(ch, mob, "thuy_mach_bi_phien", 1);
                            ch.CharacterHandler?.SendMessage(Service.Toast("Hạ Thạch Quy Biến Dị — rơi Mảnh Bia Thủy Mạch ×1!"));
                        }
                        if (ServerUtils.RandomNumber(0, 100) < 5)
                        {
                            GiveOrDropLoot(ch, mob, "xich_diem_quy_dan", 1);
                            ch.CharacterHandler?.SendMessage(Service.Toast("Hạ Thạch Quy Biến Dị — rơi Xích Diễm Quy Đan ×1!"));
                        }
                        if (ServerUtils.RandomNumber(0, 100) < 5)
                        {
                            GiveOrDropLoot(ch, mob, "quy_tuc_thuy_chau", 1);
                            ch.CharacterHandler?.SendMessage(Service.Toast("Hạ Thạch Quy Biến Dị — rơi Quy Tức Thủy Châu ×1!"));
                        }
                        if (stage == 36)
                        {
                            int curTq = flags.Value<int?>("ha_tq_bien_di") ?? 0;
                            if (curTq < 50)
                            {
                                flags["ha_tq_bien_di"] = curTq + 1;
                                ch.CharacterHandler?.SendMessage(Service.Toast($"Đã hạ Thạch Quy Biến Dị ({curTq + 1}/50)!"));
                            }
                        }
                    }
                    break;

                case "xich_nhan_nguu":
                case "xich_nhan_nguu_ngang":
                    if (stage == 39 || ServerUtils.RandomNumber(0, 100) < 45)
                        GiveOrDropLoot(ch, mob, "nguu_sung", 1);
                    break;

                case "bach_ho_tuyet":
                case "yl_tinh_son_ho":
                    if (stage == 39 || ServerUtils.RandomNumber(0, 100) < 45)
                        GiveOrDropLoot(ch, mob, "nanh_ho", 1);
                    break;

                case "hsg_thiet_thu":
                case "hsg_xa_thi":
                case "hsg_bang_thi":
                case "hsg_giao_chu":
                case "hsg_van_dien":
                    TryGrantHacSatOrb(ch, mob, type, stage);
                    break;

                case "phuc_kich_ta_tu":
                    if (stage == 33)
                    {
                        if (flags.Value<bool?>("giao_chuyen_dau") == true)
                        {
                            int curPk = flags.Value<int?>("hac_phuc_kich") ?? 0;
                            if (curPk < 3)
                            {
                                flags["hac_phuc_kich"] = curPk + 1;
                                ch.CharacterHandler?.SendMessage(Service.Toast($"Đã tiêu diệt Tà Tu Phục Kích ({curPk + 1}/3)!"));
                            }
                        }
                        else
                        {
                            ch.CharacterHandler?.SendMessage(Service.Toast("Hãy đóng 5 Yêu Đan Cấp 1 vào Tay Nải và giao cho Quỷ Nha Lão Nhân trước khi hạ Tà Tu Phục Kích!"));
                        }
                    }
                    break;

                case "chap_phap_tuan_ve":
                    if (flags.Value<bool?>("nhan_so_sach") == true && string.IsNullOrEmpty(flags.Value<string>("gd28_nhanh")))
                    {
                        int curTv = flags.Value<int?>("hac_tuan_ve") ?? 0;
                        if (curTv < 3) flags["hac_tuan_ve"] = curTv + 1;
                    }
                    break;

                case "than_thu_xich_long":
                    if (stage == 23)
                        flags["ha_xich_long"] = true;
                    break;

                case "hoang_cuu_bao":
                    if (stage == 31)
                        flags["ha_hoang_cuu_bao"] = true;
                    break;

                case "linh_ho_tran_son":
                case "song_duc_ma_bao":
                    if (stage >= 24 && stage <= 34)
                        flags["ha_linh_ho"] = true;
                    break;
            }

            // GĐ 32 (Hắc Thị): hạ 3 Hắc Y Tà Tu ở Rừng Mãng Xà, Đầm Lầy, Bãi Đá Hang Gió lấy 3 mảnh giấy ám hiệu
            if (flags.Value<bool?>("gap_an_may") == true && flags.Value<bool?>("gap_an_may_gu") != true)
                flags["gap_an_may_gu"] = true;

            if (type == "hac_y_ta_tu_1" || type == "hac_y_ta_tu_2" || type == "hac_y_ta_tu_3")
            {
                TryGrantHacThiAmHieuPiece(ch, mob, type, stage, flags, bag);
            }

            if (stage == 21 && (type.Contains("xich_mang") || type == "u_minh_cu_mang" || type == "thach_mach_vuong"))
                flags["huyet_sac_boss"] = true;
            if (stage == 30 && type.Contains("toc_truong"))
                flags["ha_toc_truong"] = true;

            // Rơi nguyên liệu luyện bầy cho người chơi mang Tín Vật 8 Phái (Chính Đạo: Chính Khí / Hiệp Nghĩa Lệnh; Ma Đạo: Phàm Hồn / Oán Hồn; Boss: Thú Hồn Cấp 3/4/6)
            string curDaoDrop = FeatureHandler.DetectCurrentDao(ch);
            if (!string.IsNullOrEmpty(curDaoDrop))
            {
                bool isMaDaoDrop = curDaoDrop == "ma" || curDaoDrop == "hop" || curDaoDrop == "huyet" || curDaoDrop == "doc";
                bool isBossOrElite = type.Contains("boss") || type == "than_thu_xich_long" || type == "linh_ho_tran_son"
                    || type == "song_duc_ma_bao" || type == "nhen_bach_ngoc" || type == "hac_a_cau"
                    || type == "kiep_tac" || type == "thach_giap_yeu" || type == "xuyen_son_giap" || type == "hoang_cuu_bao";

                if (isMaDaoDrop)
                {
                    if (ServerUtils.RandomNumber(0, 100) < 48)
                        GiveOrDropLoot(ch, mob, "pham_hon", 1);
                    if (isBossOrElite && ServerUtils.RandomNumber(0, 100) < 42)
                        GiveOrDropLoot(ch, mob, "oan_hon", 1);
                }
                else
                {
                    if (type == "son_tac" || ServerUtils.RandomNumber(0, 100) < 48)
                        GiveOrDropLoot(ch, mob, "chinh_khi", 1);
                    if (isBossOrElite && ServerUtils.RandomNumber(0, 100) < 42)
                        GiveOrDropLoot(ch, mob, "hiep_nghia_lenh", 1);
                }

                if (type == "than_thu_xich_long")
                    GiveOrDropLoot(ch, mob, "thu_hon_3", 1);
                else if (type == "linh_ho_tran_son" || type == "song_duc_ma_bao" || type == "nhen_bach_ngoc")
                    GiveOrDropLoot(ch, mob, "thu_hon_4", 1);
                else if (type == "hac_a_cau")
                    GiveOrDropLoot(ch, mob, "thu_hon_6", 1);
            }

            // Kiểm tra auto-advance (GĐ 5 đủ 5 quái, GĐ 11 đủ 2 Linh Thúy, GĐ 21/30/31/34 hạ Boss...)
            TryAutoAdvance(ch);
        }

        public static void HandleMeditate(CharModel ch, int rid, int? onFlag = null)
        {
            long now = ServerUtils.CurrentTimeMillis();
            if (onFlag.HasValue)
            {
                ch.IsMeditating = onFlag.Value != 0;
                ch.LastMeditateTickMs = now;
                ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
                return;
            }

            if (now - ch.LastMeditateMs < 2500)
            {
                if (now - ch.LastMeditateMs < 500)
                    AntiCheatDB.Log(ch, "meditate_spam", $"dt={now - ch.LastMeditateMs}ms");
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đả tọa quá nhanh."));
                return;
            }

            var realm = Cache.Gi().GetRealm(ch.RealmId);
            if (!realm.CanMeditate && realm.Index == 0)
            {
                ch.LastMeditateMs = now;
                ch.Hp = Math.Min(ch.HpMax, ch.Hp + 5);
                ch.Mp = Math.Min(ch.MpMax, ch.Mp + 5);
                ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
                return;
            }

            ch.LastMeditateMs = now;
            int gain = Math.Max(2, (realm.Index + 1) * 3) * DatabaseManager.Manager.gI().ExpUp;
            ch.Exp += gain;
            ch.Hp = Math.Min(ch.HpMax, ch.Hp + Math.Max(6, ch.HpMax / 12));
            ch.Mp = Math.Min(ch.MpMax, ch.Mp + Math.Max(6, ch.MpMax / 10));
            ch.Dirty = true;
            ch.CharacterHandler.PushState("meditate");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        private static readonly Dictionary<string, (string name, int cost, (string id, int qty)[] seeds)> DefaultSeedPacks =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["pham"]     = ("Gói Hạt Tụ Khí Đan",    2,  new[] { ("hat_linh_diep", 4), ("hat_huyet_thao", 4) }),
                ["linh"]     = ("Gói Hạt Luyện Khí Đan", 5,  new[] { ("hat_linh_ngoc", 3), ("hat_xich_duong", 3) }),
                ["huyen"]    = ("Gói Hạt Phá Cảnh Đan",  10, new[] { ("hat_bich_van", 3), ("hat_long_huyet", 3) }),
                ["dia"]      = ("Gói Hạt Trúc Cơ Đan",   20, new[] { ("hat_truc_co_thao", 2), ("hat_dia_linh_qua", 1) }),
                ["ngu_hanh"] = ("Hạt Ngũ Hành Thảo",     20, new[] { ("hat_ngu_hanh_thao", 1), ("hat_thanh_tam", 3) })
            };

        public static void HandleBuySeedPack(CharModel ch, int rid, string packId)
        {
            if (string.IsNullOrWhiteSpace(packId))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Gói hạt giống không tồn tại."));
                return;
            }
            packId = packId.Trim();
            Cache.Gi().SeedPacks.TryGetValue(packId, out var pack);
            bool hasDefault = DefaultSeedPacks.TryGetValue(packId, out var defPack);
            if (pack == null && !hasDefault)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Gói hạt giống không tồn tại."));
                return;
            }

            string packName = !string.IsNullOrWhiteSpace(pack?.Name) ? pack.Name : defPack.name;
            int cost = pack != null && pack.Cost > 0 ? pack.Cost : defPack.cost;

            lock (ch.InventoryLock)
            {
                int curDc = ch.SaveData.Value<int?>("duocCong") ?? 0;
                if (curDc < cost && ch.Player?.IsAdmin != true)
                {
                    ch.CharacterHandler.PushState("seed_pack_sync");
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Không đủ Dược Công (cần {cost}, đang có {curDc})."));
                    return;
                }

                ch.SaveData["duocCong"] = Math.Max(0, curDc - cost);

                if (pack != null && pack.Seeds != null && pack.Seeds.Count > 0)
                {
                    foreach (var kv in pack.Seeds)
                        ItemHandler.AddBagItem(ch, kv.Key, Math.Max(1, kv.Value));
                }
                else if (hasDefault)
                {
                    foreach (var (sId, qty) in defPack.seeds)
                        ItemHandler.AddBagItem(ch, sId, qty);
                }

                ch.Dirty = true;
            }

            DatabaseManager.Player.CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("seed_pack");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Đã đổi {packName}!"));
        }

        public static void HandleDailyCheckIn(CharModel ch, int rid)
        {
            string todayVn = DateTime.UtcNow.AddHours(7).ToString("yyyy-MM-dd");
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var lastDay = flags.Value<string>("diem_danh_ngay") ?? "";
            if (lastDay == todayVn)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Hôm nay đạo hữu đã điểm danh rồi."));
                return;
            }
            int streak = (flags.Value<int?>("diem_danh_so_ngay") ?? 0) + 1;
            flags["diem_danh_ngay"] = todayVn;
            flags["diem_danh_so_ngay"] = streak;

            int stones = (50 + Math.Min(30, streak) * 10) * DatabaseManager.Manager.gI().StoneUp;
            int exp = (30 + Math.Min(30, streak) * 5) * DatabaseManager.Manager.gI().ExpUp;
            ch.Stones += stones;
            ch.Exp += exp;
            ch.Dirty = true;
            CharacterDB.Update(ch);

            ch.CharacterHandler.PushState("diemdanh");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Điểm danh ngày {streak} thành công (+{stones} Linh Thạch, +{exp} Đạo Hạnh)!"));
        }

        public static void HandleLinhCan(CharModel ch, int rid, bool wash)
        {
            var list = Cache.Gi().LinhCanList;
            if (list.Count == 0) list = new List<string> { "kim", "moc", "thuy", "hoa", "tho", "loi", "phong", "bang" };

            if (!wash)
            {
                if (ch.SaveData["linhCan"] == null || ch.SaveData["linhCan"].Type == JTokenType.Null)
                {
                    var picked = list[ServerUtils.RandomNumber(0, list.Count)];
                    ch.SaveData["linhCan"] = picked;
                    ch.Dirty = true;
                    ch.CharacterHandler.PushState("linhcan");
                }
                ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["linhCan"] = ch.SaveData["linhCan"] }));
                return;
            }

            const int washCost = 200;
            if (ch.Stones < washCost)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần {washCost} Linh Thạch để tẩy Linh Căn."));
                return;
            }
            ch.Stones -= washCost;
            var newRoot = list[ServerUtils.RandomNumber(0, list.Count)];
            ch.SaveData["linhCan"] = newRoot;
            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("linhcan_tay");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: $"Tẩy Linh Căn thành công: {newRoot}!", extra: new Dictionary<string, object> { ["linhCan"] = newRoot }));
        }

        private sealed record SeedTaskDef(string Id, string Kind, int Reward, int Stones, int DailyLimit, string ItemId, int Need, string[] FishIds);

        // Khớp 100% bảng Việc Dược Công `k` của client & Hướng dẫn bản gốc!
        private static readonly Dictionary<string, SeedTaskDef> SeedTaskDefs = new(StringComparer.OrdinalIgnoreCase)
        {
            ["linh_chi"]     = new("linh_chi",     "collect",    1,  10, 3, "nam_linh_chi", 3, null),
            ["truc_gia"]     = new("truc_gia",     "collect",    1,  15, 3, "truc_tam",     4, null),
            ["ho_tong_chau"] = new("ho_tong_chau", "escort",     2,  25, 3, null,           0, null),
            ["chien_bang"]   = new("chien_bang",   "chien_bang", 2,  10, 3, null,           0, null),
            ["duoc_moc"]     = new("duoc_moc",     "collect",    3,  20, 3, "canh_kho",     5, null),
            ["van_tieu"]     = new("van_tieu",     "convoy",     3,  10, 3, null,           0, null),
            ["cau_ca"]       = new("cau_ca",       "fishing",    4,  30, 3, null,           3, new[] { "ca_song", "linh_ngu" }),
            ["dai_hoi"]      = new("dai_hoi",      "tournament", 10, 100, 1, null,          0, null)
        };

        private static string TodayVnString() => DateTime.UtcNow.AddHours(7).ToString("yyyy-MM-dd");

        private static int CalcSeedTaskReward(CharModel ch, SeedTaskDef def, out int tanThuBonus)
        {
            int baseR = def?.Reward ?? 1;
            tanThuBonus = 0;
            // Khớp 100% Quest.seedTaskReward() của client: x2 Dược Công tân thủ (tối đa +50) khi dưới Luyện Khí Tầng 10!
            if (RealmIdx(ch.RealmId) < RealmIdx("luyen_khi_10"))
            {
                int used = Math.Max(0, ch.SaveData.Value<int?>("dcTanThu") ?? 0);
                int left = Math.Max(0, 50 - used);
                if (left > 0)
                {
                    tanThuBonus = Math.Min(baseR, left);
                    return baseR + tanThuBonus;
                }
            }
            return baseR;
        }

        private static void GrantSeedTaskFinish(CharModel ch, JObject sq, SeedTaskDef def)
        {
            int rewardDc = CalcSeedTaskReward(ch, def, out int bonus);
            int rewardStones = (def?.Stones ?? 15) * DatabaseManager.Manager.gI().StoneUp;
            if (bonus > 0)
                ch.SaveData["dcTanThu"] = (ch.SaveData.Value<int?>("dcTanThu") ?? 0) + bonus;
            ch.SaveData["duocCong"] = (ch.SaveData.Value<int?>("duocCong") ?? 0) + rewardDc;
            ch.Stones += rewardStones;
            ch.Exp += 25 * DatabaseManager.Manager.gI().ExpUp;

            sq["active"] = false;
            sq["task"] = null;
            sq["collected"] = new JObject();
            sq["round"] = (sq.Value<int?>("round") ?? 0) + 1;
            ch.Dirty = true;
        }

        /// <summary>
        /// Tự động hoàn thành việc Dược Công dạng tự ghi công (`van_tieu`, `chien_bang`, `dai_hoi`).
        /// </summary>
        public static bool TryCompleteAutoSeedQuest(CharModel ch, string taskId)
        {
            if (ch == null || string.IsNullOrEmpty(taskId)) return false;
            var sq = ItemHandler.EnsureObj(ch.SaveData, "seedQuest");
            if (sq.Value<bool?>("active") != true) return false;
            var curTask = sq.Value<string>("task") ?? "";
            if (!string.Equals(curTask, taskId, StringComparison.OrdinalIgnoreCase)) return false;
            if (!SeedTaskDefs.TryGetValue(taskId, out var def)) return false;

            if (string.Equals(taskId, "dai_hoi", StringComparison.OrdinalIgnoreCase))
            {
                var daily = ItemHandler.EnsureObj(sq, "daily");
                daily["dai_hoi"] = new JObject { ["day"] = TodayVnString(), ["n"] = 1 };
            }
            GrantSeedTaskFinish(ch, sq, def);
            return true;
        }

        public static void HandleSeedQuest(CharModel ch, int rid, string subCmd, JObject args)
        {
            var sq = ItemHandler.EnsureObj(ch.SaveData, "seedQuest");
            var daily = ItemHandler.EnsureObj(sq, "daily");
            string today = TodayVnString();

            switch (subCmd)
            {
                case "seed.start":
                    if (sq.Value<bool?>("active") == true)
                    {
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đang có nhiệm vụ dược công."));
                        return;
                    }
                    {
                        string taskId = (args.Value<string>("taskId") ?? "linh_chi").Trim();
                        if (!SeedTaskDefs.TryGetValue(taskId, out var def))
                        {
                            ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Việc Dược Công không hợp lệ."));
                            return;
                        }
                        int runsToday = 0;
                        if (daily[taskId] is JObject dj && string.Equals(dj.Value<string>("day"), today, StringComparison.Ordinal))
                            runsToday = dj.Value<int?>("n") ?? 0;
                        if (runsToday >= def.DailyLimit && ch.Player?.IsAdmin != true)
                        {
                            ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Hôm nay đã hết lượt nhận việc này."));
                            return;
                        }
                        sq["active"] = true;
                        sq["task"] = def.Id;
                        sq["collected"] = new JObject();
                        daily[def.Id] = new JObject { ["day"] = today, ["n"] = runsToday + 1 };
                    }
                    break;

                case "seed.collect":
                    if (sq.Value<bool?>("active") != true)
                    {
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Chưa nhận nhiệm vụ dược công."));
                        return;
                    }
                    {
                        var curTask = sq.Value<string>("task") ?? "";
                        var propId = (args.Value<string>("propId") ?? "m1").Trim();
                        var col = ItemHandler.EnsureObj(sq, "collected");
                        if (col.Value<bool?>(propId) == true) break;

                        col[propId] = true;
                        // Quan trọng: Cộng thực vật phẩm Dược Công vào túi đồ (fix lỗi gốc: trước đây server KHÔNG cộng vật phẩm khiến client bị xóa đồ!)
                        if (SeedTaskDefs.TryGetValue(curTask, out var def) && !string.IsNullOrEmpty(def.ItemId))
                        {
                            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                            if (ItemHandler.GetBagCount(bag, def.ItemId) < def.Need)
                                ItemHandler.AddBagItem(ch, def.ItemId, 1);
                        }
                    }
                    break;

                case "seed.complete":
                case "seed.escortComplete":
                    if (sq.Value<bool?>("active") != true)
                    {
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Chưa nhận nhiệm vụ dược công."));
                        return;
                    }
                    {
                        var completedTask = sq.Value<string>("task") ?? "";
                        SeedTaskDefs.TryGetValue(completedTask, out var def);
                        if (def != null && def.Kind == "collect" && !string.IsNullOrEmpty(def.ItemId))
                        {
                            if (!ItemHandler.ConsumeBagItem(ch, def.ItemId, def.Need, consumeBoundFirst: true) && ch.Player?.IsAdmin != true)
                            {
                                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Chưa gom đủ nguyên liệu Dược Công."));
                                return;
                            }
                        }
                        else if (def != null && def.Kind == "fishing" && def.FishIds != null)
                        {
                            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                            int totalFish = 0;
                            foreach (var fid in def.FishIds) totalFish += ItemHandler.GetBagCount(bag, fid);
                            if (totalFish < def.Need && ch.Player?.IsAdmin != true)
                            {
                                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần đủ {def.Need} cá để giao Đại Phu."));
                                return;
                            }
                            int left = def.Need;
                            foreach (var fid in def.FishIds)
                            {
                                if (left <= 0) break;
                                int have = ItemHandler.GetBagCount(bag, fid);
                                int take = Math.Min(have, left);
                                if (take > 0)
                                {
                                    ItemHandler.ConsumeBagItem(ch, fid, take, consumeBoundFirst: true);
                                    left -= take;
                                }
                            }
                        }

                        GrantSeedTaskFinish(ch, sq, def);
                        if (completedTask.Contains("convoy") || completedTask.Contains("van_tieu"))
                        {
                            var fl = ItemHandler.EnsureObj(ch.SaveData, "flags");
                            fl["van_tieu_giao"] = Math.Min(3, (fl.Value<int?>("van_tieu_giao") ?? 0) + 1);
                            TryAutoAdvance(ch);
                        }
                    }
                    break;

                case "seed.cancel":
                    {
                        var cancelTask = sq.Value<string>("task") ?? "";
                        if (!string.IsNullOrEmpty(cancelTask) && daily[cancelTask] is JObject dj &&
                            string.Equals(dj.Value<string>("day"), today, StringComparison.Ordinal))
                        {
                            int n = Math.Max(0, (dj.Value<int?>("n") ?? 0) - 1);
                            if (n > 0) dj["n"] = n;
                            else daily.Remove(cancelTask);
                        }
                        sq["active"] = false;
                        sq["task"] = null;
                        sq["collected"] = new JObject();
                    }
                    break;
            }
            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState(subCmd);
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        public static void HandleCave(CharModel ch, int rid, string subCmd)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            if (subCmd == "cave.start")
            {
                flags["hang_dong_da_nhan"] = true;
                flags["hang_dong_bat_dau"] = true;
            }
            else if (subCmd == "cave.chest")
            {
                if (flags.Value<bool?>("qua_hang_dong") == true)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ngươi đã mở rương hang động rồi."));
                    return;
                }
                lock (ch.InventoryLock)
                {
                    if (ch.Player?.IsAdmin != true && !ItemHandler.ConsumeBagItem(ch, "thach_giap_tinh_hach", 1, consumeBoundFirst: true))
                    {
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cần Chìa Khoá (Thạch Giáp Tinh Hạch từ Thạch Giáp Yêu) để mở Linh Dược Rương."));
                        return;
                    }
                    // Xóa sạch chìa khóa (cả thường và khóa) khỏi túi đồ sau khi mở rương để biến mất hoàn toàn
                    var bagChest = ItemHandler.EnsureObj(ch.SaveData, "bag");
                    var boundChest = ItemHandler.EnsureObj(ch.SaveData, "bound");
                    bagChest.Remove("thach_giap_tinh_hach");
                    boundChest.Remove("thach_giap_tinh_hach");

                    flags["hang_dong_da_lay_ruong"] = true;
                    flags["qua_hang_dong"] = true;
                    ItemHandler.AddBagItem(ch, "bich_van_diep", 3);
                    ItemHandler.AddBagItem(ch, "long_huyet_thao", 3);
                    ItemHandler.AddBagItem(ch, "linh_thuy", 5);
                    ch.Stones += 80 * DatabaseManager.Manager.gI().StoneUp;
                    ch.Exp += 60 * DatabaseManager.Manager.gI().ExpUp;
                    TryAutoAdvance(ch);
                }
                ch.CharacterHandler.SendMessage(Service.Toast("Đã mở Linh Dược Rương! Chìa Khoá đã tan biến · Nhận Bích Vân Diệp ×3, Long Huyết Thảo ×3, Linh Thúy ×5."));
            }
            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState(subCmd);
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        public static void HandleBiTich(CharModel ch, int rid, string subCmd, JObject args)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            switch (subCmd)
            {
                case "bitich.point":
                    flags["bi_tich_dai_phu_chi"] = true;
                    flags["bi_tich_point"] = true;
                    if (flags.Value<bool?>("phi_diep_da_trao") != true)
                    {
                        flags["phi_diep_da_trao"] = true;
                        if (!OwnsOrEquipped(ch, "phi_diep"))
                            ItemHandler.AddBagItem(ch, "phi_diep", 1);
                    }
                    break;
                case "bitich.equipTask":
                    flags["phi_diep_da_trao"] = true;
                    flags["bi_tich_equip_task"] = true;
                    if (!OwnsOrEquipped(ch, "phi_diep"))
                        ItemHandler.AddBagItem(ch, "phi_diep", 1);
                    if (IsEquipped(ch, "phi_diep"))
                        flags["da_trang_bi_phi_diep"] = true;
                    if (IsEquipped(ch, "truc_kiem"))
                        flags["da_trang_bi_truc_kiem"] = true;
                    break;
                case "bitich.start":
                    flags["bi_tich_nhan_viec"] = true;
                    flags["bi_tich_start"] = true;
                    flags["phi_diep_da_trao"] = true;
                    flags["da_trang_bi_phi_diep"] = true;
                    if (!OwnsOrEquipped(ch, "phi_diep"))
                        ItemHandler.AddBagItem(ch, "phi_diep", 1);
                    break;
                case "bitich.finish":
                    if (flags.Value<bool?>("bi_tich_hoan_thanh") == true)
                    {
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đã hoàn thành nhiệm vụ bí tịch rồi."));
                        return;
                    }
                    {
                        var bagBt = ItemHandler.EnsureObj(ch.SaveData, "bag");
                        if (ch.Player?.IsAdmin != true &&
                            (ItemHandler.GetBagCount(bagBt, "manh_bi_tich_thuong") < 1 || ItemHandler.GetBagCount(bagBt, "manh_bi_tich_ha") < 1))
                        {
                            ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cần đủ Mảnh Bí Tịch · Thượng và Mảnh Bí Tịch · Hạ."));
                            return;
                        }
                        var choice = (args.Value<string>("choiceId") ?? "").Trim();
                        if (string.IsNullOrWhiteSpace(choice) || !ValidBiTichSkillMap.TryGetValue(choice, out var skillId))
                        {
                            choice = "bi_tich_hoa_cau";
                            skillId = "hoa_cau";
                        }
                        ItemHandler.ConsumeBagItem(ch, "manh_bi_tich_thuong", 1);
                        ItemHandler.ConsumeBagItem(ch, "manh_bi_tich_ha", 1);
                        flags["bi_tich_hoan_thanh"] = true;
                        flags["bi_tich_done"] = true;
                        flags["bi_tich_chon"] = choice;
                        flags["phap_thuat_dung"] = skillId;
                        ItemHandler.AddBagItem(ch, choice, 1);
                        TryAutoAdvance(ch);
                    }
                    break;
                case "bitich.linhNgo":
                    var bookId = ItemHandler.NormalizeItemId(args.Value<string>("itemId") ?? "");
                    var linhNgoMap = ItemHandler.EnsureObj(flags, "linhNgo");
                    if ((linhNgoMap.Value<int?>(bookId) ?? 0) == 1)
                    {
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Đạo hữu đã lĩnh ngộ quyển bí tịch này rồi."));
                        return;
                    }
                    if (!ItemHandler.ConsumeBagItem(ch, bookId, 1))
                    {
                        ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không có quyển bí tịch này trong túi."));
                        return;
                    }
                    // Khớp chính xác Inventory.LINH_NGO_FLAG = "linhNgo" của client (flags.linhNgo[bookId] = 1)
                    linhNgoMap[bookId] = 1;
                    break;
                case "bitich.gacha":
                    HandleBiTichGacha(ch, rid, args);
                    return;
            }
            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState(subCmd);
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true));
        }

        private static bool OwnsBiTich(CharModel ch, string bookId)
        {
            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
            if (ItemHandler.GetBagCount(bag, bookId) > 0) return true;
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            var linhNgo = flags["linhNgo"] as JObject;
            return linhNgo != null && (linhNgo.Value<int?>(bookId) ?? 0) == 1;
        }

        private static void HandleBiTichGacha(CharModel ch, int rid, JObject args)
        {
            var pools = RatesConfigStore.Get().GachaPools;
            string poolId = (args.Value<string>("poolId") ?? "so_cap").Trim();
            if (!pools.TryGetValue(poolId, out var pool) && !pools.TryGetValue("so_cap", out pool))
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không tìm thấy tủ sách này."));
                return;
            }
            if (pool.Entries == null || pool.Entries.Count == 0)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Tủ sách hiện đang trống."));
                return;
            }

            int count = args.Value<int?>("n") ?? 1;
            if (count != 1 && count != pool.Bulk)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không có gói rút ấy."));
                return;
            }

            var vaoTuiSet = (pool.VaoTuiTiers != null && pool.VaoTuiTiers.Count > 0)
                ? new HashSet<string>(pool.VaoTuiTiers, StringComparer.OrdinalIgnoreCase)
                : null;

            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            // Kiểm tra đã rút sạch tủ chưa (với các tủ không vào túi trùng)
            if (vaoTuiSet == null)
            {
                bool hasMissing = false;
                foreach (var e in pool.Entries)
                {
                    if (!OwnsBiTich(ch, e.Id)) { hasMissing = true; break; }
                }
                if (!hasMissing)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cả tủ sách đã về tay ngươi rồi."));
                    return;
                }
            }

            // Kiểm tra lượt miễn phí hằng ngày (giờ VN: Math.floor((nowMs + 25200000) / 86400000))
            long ngayVn = (ServerUtils.CurrentTimeMillis() + 25200000L) / 86400000L;
            var freeMap = ItemHandler.EnsureObj(flags, "gacha_mien_phi");
            bool isFree = count == 1 && pool.FreeDaily && (freeMap.Value<long?>(pool.Id) ?? -1) != ngayVn;
            int cost = isFree ? 0 : (count == pool.Bulk ? pool.BulkCost : pool.Cost);

            if (cost > 0 && ch.Stones < cost)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Không đủ Linh Thạch (cần {cost:N0})."));
                return;
            }

            if (isFree)
                freeMap[pool.Id] = ngayVn;
            else
                ch.Stones -= cost;

            int totalWeight = 0;
            foreach (var e in pool.Entries) totalWeight += Math.Max(1, e.Weight);

            var draws = new List<object>(count);
            int totalRefund = 0;
            GachaEntryCfg bestEntry = null;
            bool gotNew = false;

            for (int i = 0; i < count; i++)
            {
                int roll = ServerUtils.RandomNumber(0, Math.Max(1, totalWeight));
                GachaEntryCfg picked = pool.Entries[pool.Entries.Count - 1];
                int acc = 0;
                foreach (var e in pool.Entries)
                {
                    acc += Math.Max(1, e.Weight);
                    if (roll < acc) { picked = e; break; }
                }

                bool dup = OwnsBiTich(ch, picked.Id);
                bool vaoTui = dup && vaoTuiSet != null && vaoTuiSet.Contains(picked.Tier ?? "");
                int refund = 0;

                if (vaoTui)
                {
                    ItemHandler.AddBagItem(ch, picked.Id, 1);
                }
                else if (dup)
                {
                    refund = pool.DupRefund;
                    totalRefund += refund;
                }
                else
                {
                    ItemHandler.AddBagItem(ch, picked.Id, 1);
                    gotNew = true;
                }

                draws.Add(new { id = picked.Id, dup, refund, tui = vaoTui });
                if (bestEntry == null || picked.Weight < bestEntry.Weight)
                    bestEntry = picked;
            }

            if (totalRefund > 0)
                ch.Stones += totalRefund;

            if ((gotNew || IsBiTichGachaExhausted(ch)) && (ch.SaveData.Value<int?>("stage") ?? 0) == 17)
            {
                flags["rut_bi_tich_17_2"] = true;
                TryAutoAdvance(ch);
            }

            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("bitich_gacha");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
            {
                ["draws"] = draws,
                ["spent"] = cost,
                ["refunded"] = totalRefund,
                ["stones"] = ch.Stones,
                ["best"] = bestEntry?.Id ?? pool.Entries[0].Id,
                ["poolId"] = pool.Id,
                ["free"] = isFree
            }));
        }

        private static readonly HashSet<string> FishingMaps = new(StringComparer.OrdinalIgnoreCase)
        {
            "tan_vien", "duoc_vien", "van_can", "vuon_ca_nhan", "bat_quai_thach_phan", "long_uyen"
        };

        public static void HandleFishingCatch(CharModel ch, int rid)
        {
            if (ch == null || ch.Downed || !FishingMaps.Contains(ch.MapId ?? ""))
            {
                AntiCheatDB.Log(ch, "fishing_invalid_map", $"Tried fishing on map `{ch?.MapId}`", 2);
                ch?.CharacterHandler.SendMessage(Service.Ack(rid, false, "Không thể câu cá tại khu vực này."));
                return;
            }
            long now = ServerUtils.CurrentTimeMillis();
            if (now - ch.LastFishMs < 3800)
            {
                AntiCheatDB.Log(ch, "fishing_spam", $"dt={now - ch.LastFishMs}ms");
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Chưa thể giật cần lúc này."));
                return;
            }
            ch.LastFishMs = now;
            int stage = ch.SaveData.Value<int?>("stage") ?? 0;
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");

            int weightGram = stage == 29 && ServerUtils.RandomNumber(0, 100) < 35
                ? ServerUtils.RandomNumber(10200, 14500)
                : ServerUtils.RandomNumber(400, 3500);

            // Giai đoạn 16: ưu tiên câu ra Linh Ngư để không kẹt RNG; ngoài ra 25% Linh Ngư / 75% Cá Sông (cả hai đều tính cho việc Dược Công Câu Cá!)
            bool needStage16Fish = stage == 16 && (flags.Value<int?>("linh_ngu_cau_duoc") ?? 0) < 1;
            string caughtItem = (needStage16Fish || ServerUtils.RandomNumber(0, 100) < 25) ? "linh_ngu" : "ca_song";
            ItemHandler.AddBagItem(ch, caughtItem, 1);

            // Giai đoạn 16: câu 1 Linh Ngư (chỉ cá câu trong giai đoạn này mới tính!)
            if (stage == 16 && caughtItem == "linh_ngu")
            {
                flags["linh_ngu_cau_duoc"] = (flags.Value<int?>("linh_ngu_cau_duoc") ?? 0) + 1;
            }
            // Giai đoạn 29: câu 1 con trên 1 vạn cân (10,000g) — đồng bộ cả flags.nguPho để khớp client Quest.daCauVanCan()!
            if (weightGram >= 10000)
            {
                flags["ca_van_can"] = true;
                var nguPho = ItemHandler.EnsureObj(flags, "nguPho");
                int prevW = nguPho.Value<int?>(caughtItem) ?? 0;
                if (weightGram > prevW) nguPho[caughtItem] = weightGram;
            }

            string fishLabel = caughtItem == "linh_ngu" ? "Linh Ngư" : "Cá Sông";
            int expGain = (10 + weightGram / 200) * DatabaseManager.Manager.gI().ExpUp;
            int stoneGain = (5 + weightGram / 300) * DatabaseManager.Manager.gI().StoneUp;
            ch.Exp += expGain;
            ch.Stones += stoneGain;
            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler.PushState("fishing");
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true,
                toast: $"Câu được {fishLabel} {weightGram / 1000.0:F1}kg (+{expGain} Đạo Hạnh, +{stoneGain} Linh Thạch)!",
                extra: new Dictionary<string, object> { ["itemId"] = caughtItem, ["weight"] = weightGram, ["exp"] = expGain, ["stones"] = stoneGain }));
        }

        public static void HandleNghiep(CharModel ch, int rid, string subCmd)
        {
            int sat = ch.SaveData.Value<int?>("satNghiep") ?? 0;
            if (sat <= 0)
            {
                ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Ngươi không có sát nghiệp."));
                return;
            }
            if (subCmd == "nghiep.cung")
            {
                const int cost = 100;
                if (ch.Stones < cost)
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, $"Cần {cost} Linh Thạch để giải nghiệp."));
                    return;
                }
                ch.Stones -= cost;
                ch.SaveData["satNghiep"] = Math.Max(0, sat - 1);
            }
            else
            {
                if (!ItemHandler.ConsumeBagItem(ch, "thanh_tam_dan", 1))
                {
                    ch.CharacterHandler.SendMessage(Service.Ack(rid, false, "Cần 1 Thanh Tâm Đan."));
                    return;
                }
                ch.SaveData["satNghiep"] = Math.Max(0, sat - 2);
            }
            ch.Dirty = true;
            ch.CharacterHandler.PushState(subCmd);
            ch.CharacterHandler.SendMessage(Service.Ack(rid, true, toast: "Sát nghiệp đã giảm bớt."));
        }
    }
}
