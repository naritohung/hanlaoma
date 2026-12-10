using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Character;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.Model.Map;

namespace TuTien2D_Server.Model.Character
{
    /// <summary>
    /// Nhân vật tu sĩ đang hoạt động trong thế giới (giống Character.cs trong KHACHHANGVIP).
    /// </summary>
    public class Character
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public string Uid { get; set; }
        public string Name { get; set; }
        public Player Player { get; set; }
        public Zone Zone { get; set; }
        public CharacterHandler CharacterHandler { get; set; }

        public JObject Appearance { get; set; } = new();
        public JObject SaveData { get; set; } = CreateDefaultSave();
        public readonly object InventoryLock = new();

        public string MapId { get; set; } = "tan_vien";
        public int ZoneId { get; set; } = 1;
        public int MapEpoch { get; set; } = 1;
        public long LastMapJoinAtMs { get; set; }
        public long LastSpeedWarnMs { get; set; }
        public int X { get; set; } = 272;
        public int Y { get; set; } = 860;
        public int Dir { get; set; } = 0;
        public string State { get; set; } = "idle";
        public string Pose { get; set; } = "";
        public int Fly { get; set; } = 0;
        public bool Fishing { get; set; }
        public int FishX { get; set; }
        public int FishY { get; set; }
        public int LastMoveSeq { get; set; }

        // Combat & realm stats
        public string RealmId { get; set; } = "pham_nhan";
        public long Exp { get; set; }
        public long Stones { get; set; }
        public int Kills { get; set; }

        public int Hp { get; set; } = 100;
        public int HpMax { get; set; } = 100;
        public int Mp { get; set; } = 100;
        public int MpMax { get; set; } = 100;
        public int Sp { get; set; } = 30;
        public int SpMax { get; set; } = 30;
        public int Bp { get; set; } = 50;
        public int BpMax { get; set; } = 50;
        public bool Downed { get; set; }
        public long DownedUntilMs { get; set; }
        public long DoSatUntilMs { get; set; }
        public bool IsMeditating { get; set; }
        public long LastMeditateTickMs { get; set; }
        public long LastFishMs { get; set; }
        public long LastAttackMs { get; set; }
        public Dictionary<string, long> SkillCooldowns { get; } = new();
        public Dictionary<string, long> TalismanCooldowns { get; } = new();
        public Dictionary<string, long> GatherCooldowns { get; } = new();

        // Buffs & Server-Authoritative Anti-Cheat state
        public int ShieldHp { get; set; }
        public long ShieldUntilMs { get; set; }
        public double SpeedBuffMult { get; set; } = 1.0;
        public long SpeedBuffUntilMs { get; set; }
        public long LastMoveAtMs { get; set; }
        public long LastZoneChangeMs { get; set; }
        public long LastMeditateMs { get; set; }
        public long LastQuestTurnInMs { get; set; }
        public int AntiCheatStrikes { get; set; }
        public long PacketWindowStartMs { get; set; }
        public int PacketCountInWindow { get; set; }

        public int? SectId { get; set; }
        public string SectRole { get; set; }
        public string PartyId { get; set; }
        public bool Dirty { get; set; }
        public long LastSaveMs { get; set; }
        public bool AutoOn { get; set; }

        public Character()
        {
            CharacterHandler = new CharacterHandler(this);
        }

        public void RecalculateStats(bool refill = false)
        {
            var realm = Cache.Gi().GetRealm(RealmId);
            int hpBonus = 0, mpBonus = 0, spBonus = 0, bpBonus = 0;
            if (SaveData["equipment"] is JObject eq)
            {
                foreach (var prop in eq.Properties())
                {
                    var itemId = prop.Value?.Type == JTokenType.String ? prop.Value.Value<string>() : null;
                    if (!string.IsNullOrEmpty(itemId))
                    {
                        if (Cache.Gi().Items.TryGetValue(itemId, out var it))
                        {
                            hpBonus += it.HpBonus;
                            mpBonus += it.MpBonus;
                            bpBonus += it.BpBonus;
                        }
                        spBonus += Cache.Gi().GetItemSpBonus(itemId);
                    }
                }
            }
            HpMax = Math.Max(50, realm.HpMax + hpBonus);
            MpMax = Math.Max(0, realm.MpMax + mpBonus);
            SpMax = Math.Max(20, realm.SpMax + spBonus);
            BpMax = Math.Max(20, realm.BpMax + bpBonus);

            // Đạo Tính bị động từ Tín Vật 8 Phái (khớp ChinhDao.DAO_TINH phía client)
            string curDao = Application.Handlers.Character.FeatureHandler.DetectCurrentDao(this);
            if (curDao == "the")
            {
                // Thể Tu — Trấn Thân Thiết Hoàn (Kim Thân): Khí Huyết +3%, Giáp +3%
                HpMax = (int)Math.Round(HpMax * 1.03);
                BpMax = (int)Math.Round(BpMax * 1.03);
            }
            else if (curDao == "nho")
            {
                // Nho Tu — Văn Khúc Thư (Văn Khí): Linh Lực +20%, Thần Thức +20%
                MpMax = (int)Math.Round(MpMax * 1.20);
                SpMax = (int)Math.Round(SpMax * 1.20);
            }
            if (refill || Hp <= 0)
            {
                Hp = HpMax;
                Mp = MpMax;
                Bp = BpMax;
            }
            else
            {
                Hp = Math.Min(Hp, HpMax);
                Mp = Math.Min(Mp, MpMax);
                Bp = Math.Min(Bp, BpMax);
            }
        }

        public int GetAttackPower()
        {
            var realm = Cache.Gi().GetRealm(RealmId);
            int baseAtk = Cache.Gi().GetBaseAttackForRealm(realm.Index);
            if (SaveData["equipment"] is JObject eq)
            {
                foreach (var prop in eq.Properties())
                {
                    var itemId = prop.Value?.Type == JTokenType.String ? prop.Value.Value<string>() : null;
                    if (!string.IsNullOrEmpty(itemId) && Cache.Gi().Items.TryGetValue(itemId, out var it))
                    {
                        baseAtk += it.AtkBonus;
                    }
                }
            }
            return baseAtk;
        }

        public void SyncFieldsToSaveData()
        {
            lock (InventoryLock)
            {
                SaveData["realm"] = RealmId;
                SaveData["exp"] = Exp;
                SaveData["stones"] = Stones;
                // Lưu ý: SaveData["kills"] là bộ đếm quái của Nhiệm Vụ GĐ 5 (0..5), TUYỆT ĐỐI KHÔNG ghi đè bằng tổng Kills suốt đời!
                if (SaveData["kills"] == null) SaveData["kills"] = 0;
                if (SaveData["patrolKills"] == null) SaveData["patrolKills"] = 0;
                if ((SaveData.Value<int?>("questVersion") ?? 0) < 12)
                    SaveData["questVersion"] = 12;
                if (SaveData["flags"] is not JObject syncFl)
                {
                    syncFl = new JObject();
                    SaveData["flags"] = syncFl;
                }
                if (syncFl["so_v8"] == null) syncFl["so_v8"] = true;
                if (syncFl["so_v9"] == null) syncFl["so_v9"] = true;
                if (syncFl["so_v10"] == null) syncFl["so_v10"] = true;
                if (syncFl["so_v11"] == null) syncFl["so_v11"] = true;
                if (syncFl["so_v12"] == null) syncFl["so_v12"] = true;
                if (SectId.HasValue && syncFl.Value<bool?>("co_tong_mon") != true)
                    syncFl["co_tong_mon"] = true;
                Appearance["name"] = Name;
                Appearance["realmId"] = RealmId;
                Appearance["realm"] = Cache.Gi().GetRealm(RealmId).Name;

                // Dọn sạch mọi mục <= 0 trong bag và đảm bảo bound <= bag (không bao giờ lệch số lượng)
                if (SaveData["bag"] is JObject bag)
                {
                    var zeroKeys = new List<string>();
                    foreach (var prop in bag.Properties())
                    {
                        int v = prop.Value?.Type == JTokenType.Integer ? prop.Value.Value<int>() : (int)(prop.Value?.Value<long?>() ?? 0);
                        if (v <= 0) zeroKeys.Add(prop.Name);
                    }
                    foreach (var k in zeroKeys) bag.Remove(k);

                    if (SaveData["bound"] is JObject bound)
                    {
                        var badBound = new List<string>();
                        foreach (var prop in bound.Properties())
                        {
                            int bv = prop.Value?.Value<int?>() ?? 0;
                            int bagQty = bag.Value<int?>(prop.Name) ?? 0;
                            int clamped = Math.Min(bv, bagQty);
                            if (clamped <= 0) badBound.Add(prop.Name);
                            else if (clamped != bv) prop.Value = clamped;
                        }
                        foreach (var k in badBound) bound.Remove(k);
                    }
                }
            }
        }

        public void SyncFieldsFromSaveData()
        {
            if (SaveData == null) SaveData = CreateDefaultSave();
            RealmId = SaveData.Value<string>("realm") ?? RealmId ?? "pham_nhan";
            Exp = SaveData.Value<long?>("exp") ?? Exp;
            Stones = SaveData.Value<long?>("stones") ?? Stones;
        }

        private static readonly Dictionary<string, string> HatArtMap = new(StringComparer.OrdinalIgnoreCase)
        {
            ["non_la"] = "straw",
            ["mu_bach_van"] = "white_sage",
            ["mu_tieu_dao"] = "tieu_dao",
            ["mu_tieu_dao_linh"] = "tieu_dao",
            ["mu_tu_lien"] = "tu_lien",
            ["mu_nguyet_bach"] = "nguyet_bach",
            ["lan_thanh_trum_dau"] = "lan_thanh_trum_dau",
            ["dong_hoang_chung"] = "none",
            ["bich_linh_ho"] = "none",
            ["huyen_bang_kinh"] = "none"
        };

        private static readonly HashSet<string> LucTinhWeapons = new(StringComparer.OrdinalIgnoreCase)
        {
            "thiet_kiem", "luc_tinh_kiem", "bang_linh_kiem", "huyet_kiem"
        };

        private static readonly HashSet<string> HuyenAnhExcludedWeapons = new(StringComparer.OrdinalIgnoreCase)
        {
            "cung_linh", "thiet_cot_nha_no", "luc_doc_cham", "phi_dao", "sao_ngoc_luu", "truc_tieu"
        };

        /// <summary>
        /// Tạo bản sao cfg ngoại hình đầy đủ cho người chơi khác nhìn thấy chính xác:
        /// cánh / hồ lô / ngựa / hạc / phi thuyền / hư ảnh / độn quang / vũ khí / áo / mũ / hào quang / linh căn.
        /// </summary>
        public JObject BuildVisualCfg()
        {
            var cfg = Appearance != null ? (JObject)Appearance.DeepClone() : new JObject();
            var eq = SaveData?["equipment"] as JObject;
            var bag = SaveData?["bag"] as JObject;

            string GetEq(string slot)
            {
                var tok = eq?[slot];
                return tok != null && tok.Type == JTokenType.String ? (tok.Value<string>() ?? "").Trim() : "";
            }

            string weaponId = GetEq("vu_khi");
            string flyId = GetEq("phi_hanh");
            string huAnhId = GetEq("hu_anh");
            string hatId = GetEq("mu");
            string aoId = GetEq("ao");

            cfg["weapon"] = string.IsNullOrEmpty(weaponId) ? "none" : weaponId;

            if (string.IsNullOrEmpty(flyId))
            {
                cfg["fly"] = "none";
                cfg.Remove("huAnh");
            }
            else if (string.Equals(huAnhId, "hu_anh_phi_hanh", StringComparison.OrdinalIgnoreCase))
            {
                cfg["fly"] = "phong_loi_si";
                cfg["huAnh"] = 0.9;
            }
            else
            {
                cfg["fly"] = flyId;
                cfg.Remove("huAnh");
            }

            if (string.Equals(huAnhId, "van_xich_nhat_tuyen", StringComparison.OrdinalIgnoreCase))
                cfg["donQuang"] = 2;
            else
                cfg.Remove("donQuang");

            if (string.IsNullOrEmpty(hatId))
                cfg["hat"] = "none";
            else
                cfg["hat"] = HatArtMap.TryGetValue(hatId, out var mappedHat) ? mappedHat : "straw";

            if (!string.IsNullOrEmpty(aoId))
                cfg["outfit"] = aoId;
            else
                cfg["outfit"] = "quan_dui";

            var realm = Cache.Gi().GetRealm(RealmId);
            cfg["realmId"] = realm.Id;
            cfg["realm"] = realm.Name;
            cfg["aura"] = Cache.Gi().MeetsRealmRequirement(RealmId, "truc_co_1") ? "qi_ring" : "none";

            string linhCan = SaveData?.Value<string>("linhCan");
            if (!string.IsNullOrEmpty(linhCan))
                cfg["linhCan"] = linhCan;

            bool hasLucTinh = (bag?.Value<int?>("bi_tich_luc_tinh_truc_kiem") ?? 0) > 0 && LucTinhWeapons.Contains(weaponId);
            bool hasHuyenAnh = (bag?.Value<int?>("bi_tich_huyen_anh_ma_tram") ?? 0) > 0 &&
                               !string.IsNullOrEmpty(weaponId) && !HuyenAnhExcludedWeapons.Contains(weaponId);
            cfg["lucTinh"] = hasLucTinh ? 1 : 0;
            cfg["huyenAnh"] = hasHuyenAnh ? 1 : 0;

            return cfg;
        }

        public void BroadcastVisualUpdate()
        {
            Zone?.ZoneHandler.BroadcastExcept(Uid, Application.Main.Service.Join(this));
        }

        public object ToRosterObject()
        {
            return new
            {
                id = Uid,
                name = Name,
                cfg = BuildVisualCfg(),
                realm = RealmId,
                dh = SaveData?.Value<string>("danhHieu") ?? "",
                tong = SectId.HasValue ? new { id = SectId.Value } : null,
                pos = ToSnapObject()
            };
        }

        public object ToSnapObject()
        {
            int hpPct = HpMax > 0 ? (int)Math.Round(100.0 * Hp / HpMax) : 100;
            int bpPct = BpMax > 0 ? (int)Math.Round(100.0 * Bp / BpMax) : 100;
            return new
            {
                id = Uid,
                x = X,
                y = Y,
                dir = Dir,
                state = Downed ? "down" : (string.IsNullOrEmpty(State) ? "idle" : State),
                ps = Pose ?? "",
                fly = Fly,
                hp = hpPct,
                bp = bpPct,
                dn = Downed ? 1 : 0,
                ds = DoSatUntilMs > ServerUtils.CurrentTimeMillis() ? 1 : 0,
                fs = Fishing ? 1 : 0,
                fx = Fishing ? FishX : 0,
                fy = Fishing ? FishY : 0
            };
        }

        public static JObject CreateDefaultSave(string outfitId = null)
        {
            var equipment = new JObject
            {
                ["vu_khi"] = null,
                ["phi_hanh"] = null,
                ["mu"] = null,
                ["ao"] = string.IsNullOrEmpty(outfitId) ? null : outfitId,
                ["giap"] = null,
                ["giay"] = null,
                ["phap_boi"] = null,
                ["nhan"] = null,
                ["hu_anh"] = null
            };
            return new JObject
            {
                ["questVersion"] = 12,
                ["stage"] = 1,
                ["flags"] = new JObject
                {
                    ["ao_tan_thu_va_1411"] = true,
                    ["ao_tan_thu_da_trao"] = !string.IsNullOrEmpty(outfitId),
                    ["so_v8"] = true,
                    ["so_v9"] = true,
                    ["so_v10"] = true,
                    ["so_v11"] = true,
                    ["so_v12"] = true,
                    ["mo_khoa_huyet_kiem"] = true,
                    ["mo_khoa_ngoc_luu_huyet_liem"] = true
                },
                ["kills"] = 0,
                ["patrolKills"] = 0,
                ["seedQuest"] = new JObject
                {
                    ["active"] = false,
                    ["task"] = null,
                    ["collected"] = new JObject(),
                    ["round"] = 0,
                    ["daily"] = new JObject()
                },
                ["duocCong"] = 0,
                ["dcTanThu"] = 0,
                ["stones"] = 0,
                ["satNghiep"] = 0,
                ["satNghiepDu"] = 0,
                ["coDen"] = false,
                ["hacThi"] = null,
                ["keThu"] = new JArray(),
                ["linhCan"] = null,
                ["linhSung"] = null,
                ["bag"] = new JObject(),
                ["equipment"] = equipment,
                ["bound"] = new JObject(),
                ["realm"] = "pham_nhan",
                ["exp"] = 0,
                ["lenCanhLuc"] = 0,
                ["harvested"] = new JObject(),
                ["farm"] = new JObject(),
                ["food"] = new JObject()
            };
        }
    }
}
