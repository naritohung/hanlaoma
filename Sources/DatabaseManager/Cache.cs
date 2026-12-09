using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Model.Data;

namespace TuTien2D_Server.DatabaseManager
{
    /// <summary>
    /// Bộ nhớ đệm dữ liệu chuẩn phía Server (single source of truth chống client gian lận).
    /// </summary>
    public class Cache
    {
        private static Cache _instance;
        public static Cache Gi() => _instance ??= new Cache();

        public int TileSize { get; set; } = 32;
        public Dictionary<string, MapTemplate> Maps { get; set; } = new();
        public Dictionary<string, EnemyTemplate> Enemies { get; set; } = new();
        public List<RealmTemplate> Realms { get; set; } = new();
        public Dictionary<string, RealmTemplate> RealmsById { get; set; } = new();
        public Dictionary<string, ItemTemplate> Items { get; set; } = new();
        public Dictionary<string, SkillTemplate> Skills { get; set; } = new();
        public Dictionary<string, SeedTemplate> Seeds { get; set; } = new();
        public Dictionary<string, FoodShopItem> FoodShop { get; set; } = new();
        public Dictionary<string, TalismanTemplate> Talismans { get; set; } = new();
        public Dictionary<string, SeedPackTemplate> SeedPacks { get; set; } = new();
        public Dictionary<string, BrewRecipeTemplate> BrewRecipes { get; set; } = new();
        public Dictionary<string, ForgeRecipeTemplate> ForgeRecipes { get; set; } = new();
        public QuestMetaData QuestMeta { get; set; } = new();
        public GameRulesConfig Rules { get; set; } = new();
        public List<JToken> DailyRewards { get; set; } = new();
        public List<string> LinhCanList { get; set; } = new();
        public JObject SoStats { get; set; } = new JObject { ["v"] = "1", ["d"] = new JObject(), ["c"] = new JObject(), ["b"] = new JObject() };

        public int GetBaseAttackForRealm(int realmIndex)
        {
            // Tăng đều theo cảnh giới (Phàm Nhân = 6 -> Luyện Khí 13 = 45 -> Trúc Cơ 3 = 60 -> Giả Đan = 72 -> Kết Đan Sơ Kỳ = 88)
            int idx = Math.Max(0, realmIndex);
            if (idx <= 13) return 6 + idx * 3;
            return idx switch
            {
                14 => 50,
                15 => 55,
                16 => 60,
                17 => 72,
                _ => 88 + (idx - 18) * 16
            };
        }

        public double GetSkillPowerForRealm(int realmIndex)
        {
            // Uy lực chiêu tăng theo cảnh giới (client tính dmg = coef * skillPower)
            int idx = Math.Max(0, realmIndex);
            if (idx == 0) return 6.0;
            if (idx <= 13) return 6.0 + idx * 2.3;
            return idx switch
            {
                14 => 48.0,
                15 => 58.0,
                16 => 70.0,
                17 => 90.0,
                _ => 115.0 + (idx - 18) * 25.0
            };
        }

        public int GetItemSpBonus(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return 0;
            var d = SoStats?["d"] as JObject;
            var it = d?[itemId] as JObject;
            return it?.Value<int?>("spBonus") ?? 0;
        }

        public RealmTemplate GetRealm(string realmId)
        {
            if (!string.IsNullOrEmpty(realmId) && RealmsById.TryGetValue(realmId, out var r)) return r;
            return Realms.Count > 0 ? Realms[0] : new RealmTemplate { Id = "pham_nhan", Name = "Phàm Nhân" };
        }

        public int GetRealmIndex(string realmId) => GetRealm(realmId).Index;

        public bool MeetsRealmRequirement(string currentRealmId, string requiredRealmId)
        {
            if (string.IsNullOrWhiteSpace(requiredRealmId)) return true;
            return GetRealmIndex(currentRealmId) >= GetRealmIndex(requiredRealmId);
        }

        public RealmTemplate GetNextRealm(string realmId)
        {
            var cur = GetRealm(realmId);
            if (cur.Index + 1 < Realms.Count) return Realms[cur.Index + 1];
            return null;
        }

        public MapTemplate GetMap(string mapId)
        {
            if (!string.IsNullOrEmpty(mapId) && Maps.TryGetValue(mapId, out var m)) return m;
            return Maps.TryGetValue("tan_vien", out var tv) ? tv : null;
        }
    }
}
