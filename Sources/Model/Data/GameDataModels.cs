using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TuTien2D_Server.Model.Data
{
    public class GameDataRoot
    {
        [JsonProperty("tileSize")] public int TileSize { get; set; } = 32;
        [JsonProperty("maps")] public Dictionary<string, MapTemplate> Maps { get; set; } = new();
        [JsonProperty("enemies")] public Dictionary<string, EnemyTemplate> Enemies { get; set; } = new();
        [JsonProperty("realms")] public List<RealmTemplate> Realms { get; set; } = new();
        [JsonProperty("items")] public Dictionary<string, ItemTemplate> Items { get; set; } = new();
        [JsonProperty("skills")] public Dictionary<string, SkillTemplate> Skills { get; set; } = new();
        [JsonProperty("seeds")] public Dictionary<string, SeedTemplate> Seeds { get; set; } = new();
        [JsonProperty("foodShop")] public Dictionary<string, FoodShopItem> FoodShop { get; set; } = new();
        [JsonProperty("talismans")] public Dictionary<string, TalismanTemplate> Talismans { get; set; } = new();
        [JsonProperty("seedPacks")] public Dictionary<string, SeedPackTemplate> SeedPacks { get; set; } = new();
        [JsonProperty("brewRecipes")] public Dictionary<string, BrewRecipeTemplate> BrewRecipes { get; set; } = new();
        [JsonProperty("forgeRecipes")] public Dictionary<string, ForgeRecipeTemplate> ForgeRecipes { get; set; } = new();
        [JsonProperty("questMeta")] public QuestMetaData QuestMeta { get; set; } = new();
        [JsonProperty("rules")] public GameRulesConfig Rules { get; set; } = new();
        [JsonProperty("dailyRewards")] public List<JToken> DailyRewards { get; set; } = new();
        [JsonProperty("linhCanList")] public List<string> LinhCanList { get; set; } = new();
    }

    public class SpawnPoint
    {
        [JsonProperty("tx")] public int Tx { get; set; }
        [JsonProperty("ty")] public int Ty { get; set; }
    }

    public class PortalTemplate
    {
        [JsonProperty("tx")] public int Tx { get; set; }
        [JsonProperty("ty")] public int Ty { get; set; }
        [JsonProperty("w")] public int W { get; set; } = 1;
        [JsonProperty("h")] public int H { get; set; } = 1;
        [JsonProperty("to")] public string To { get; set; } = "";
        [JsonProperty("toTx")] public int? ToTx { get; set; }
        [JsonProperty("toTy")] public int? ToTy { get; set; }
        [JsonProperty("label")] public string Label { get; set; } = "";
    }

    public class MapEnemySpawn
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("type")] public string Type { get; set; } = "";
        [JsonProperty("tx")] public int Tx { get; set; }
        [JsonProperty("ty")] public int Ty { get; set; }
        [JsonProperty("count")] public int Count { get; set; } = 1;
    }

    public class MapTemplate
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("cols")] public int Cols { get; set; } = 40;
        [JsonProperty("rows")] public int Rows { get; set; } = 30;
        [JsonProperty("tileSize")] public int TileSize { get; set; } = 32;
        [JsonProperty("zones")] public int Zones { get; set; } = 3;
        [JsonProperty("spawn")] public SpawnPoint Spawn { get; set; } = new() { Tx = 8, Ty = 26 };
        [JsonProperty("safe")] public bool Safe { get; set; }
        [JsonProperty("portals")] public List<PortalTemplate> Portals { get; set; } = new();
        [JsonProperty("enemies")] public List<MapEnemySpawn> Enemies { get; set; } = new();
    }

    public class EnemyTemplate
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("level")] public int Level { get; set; } = 1;
        [JsonProperty("hp")] public int Hp { get; set; } = 30;
        [JsonProperty("exp")] public int Exp { get; set; } = 5;
        [JsonProperty("speed")] public double Speed { get; set; } = 40;
        [JsonProperty("aggro")] public double Aggro { get; set; } = 0;
        [JsonProperty("wanderRadius")] public double WanderRadius { get; set; } = 24;
        [JsonProperty("contactDmg")] public int ContactDmg { get; set; } = 4;
        [JsonProperty("respawnSec")] public int RespawnSec { get; set; } = 12;
        [JsonProperty("isBoss")] public bool IsBoss { get; set; }
    }

    public class RealmTemplate
    {
        [JsonProperty("index")] public int Index { get; set; }
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("hpMax")] public int HpMax { get; set; } = 100;
        [JsonProperty("mpMax")] public int MpMax { get; set; } = 100;
        [JsonProperty("spMax")] public int SpMax { get; set; } = 30;
        [JsonProperty("bpMax")] public int BpMax { get; set; } = 50;
        [JsonProperty("expMax")] public long ExpMax { get; set; } = 100;
        [JsonProperty("canMeditate")] public bool CanMeditate { get; set; }
    }

    public class ItemTemplate
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("slot")] public string Slot { get; set; } = "";
        [JsonProperty("type")] public string Type { get; set; } = "";
        [JsonProperty("requireRealm")] public string RequireRealm { get; set; } = "";
        [JsonProperty("price")] public int Price { get; set; }
        [JsonProperty("sell")] public int Sell { get; set; }
        [JsonProperty("atkBonus")] public int AtkBonus { get; set; }
        [JsonProperty("hpBonus")] public int HpBonus { get; set; }
        [JsonProperty("mpBonus")] public int MpBonus { get; set; }
        [JsonProperty("bpBonus")] public int BpBonus { get; set; }
        [JsonProperty("healHp")] public int HealHp { get; set; }
        [JsonProperty("healMp")] public int HealMp { get; set; }
        [JsonProperty("optionsJson")] public string OptionsJson { get; set; } = "";
    }

    public class SkillTemplate
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("mpCost")] public int MpCost { get; set; } = 10;
        [JsonProperty("cd")] public double Cd { get; set; } = 2.0;
        [JsonProperty("range")] public double Range { get; set; } = 160;
        [JsonProperty("power")] public double Power { get; set; } = 1.4;
        [JsonProperty("shape")] public string Shape { get; set; } = "single";
    }

    public class SeedTemplate
    {
        [JsonProperty("seed")] public string Seed { get; set; } = "";
        [JsonProperty("crop")] public string Crop { get; set; } = "";
        [JsonProperty("growSec")] public int GrowSec { get; set; } = 300;
        [JsonProperty("wetSec")] public int WetSec { get; set; } = 60;
        [JsonProperty("tier")] public string Tier { get; set; } = "";
    }

    public class FoodShopItem
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("cost")] public int Cost { get; set; } = 100;
        [JsonProperty("perDay")] public int PerDay { get; set; }
    }

    public class TalismanTemplate
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("item")] public string Item { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("sp")] public int Sp { get; set; }
        [JsonProperty("cooldown")] public double Cooldown { get; set; } = 10;
        [JsonProperty("restoreMp")] public int RestoreMp { get; set; }
        [JsonProperty("shield")] public int Shield { get; set; }
        [JsonProperty("speedMult")] public double SpeedMult { get; set; } = 1.0;
        [JsonProperty("duration")] public double Duration { get; set; }
        [JsonProperty("cost")] public int Cost { get; set; } = 50;
    }

    public class SeedPackTemplate
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("cost")] public int Cost { get; set; } = 50;
        [JsonProperty("duocCong")] public int DuocCong { get; set; }
        [JsonProperty("seeds")] public Dictionary<string, int> Seeds { get; set; } = new();
    }

    public class BrewRecipeTemplate
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("stones")] public int Stones { get; set; }
        [JsonProperty("ingredients")] public Dictionary<string, int> Ingredients { get; set; } = new();
    }

    public class ForgeRecipeTemplate
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("stones")] public int Stones { get; set; }
        [JsonProperty("ore")] public int Ore { get; set; }
        [JsonProperty("requireRealm")] public string RequireRealm { get; set; } = "";
        [JsonProperty("slot")] public string Slot { get; set; } = "";
    }

    public class QuestMetaData
    {
        [JsonProperty("stageCount")] public int StageCount { get; set; } = 35;
        [JsonProperty("binhKhiChoices")] public List<string> BinhKhiChoices { get; set; } = new();
        [JsonProperty("biTichChoices")] public List<string> BiTichChoices { get; set; } = new();
        [JsonProperty("stageRewards")] public Dictionary<string, JToken> StageRewards { get; set; } = new();
    }

    public class GameRulesConfig
    {
        [JsonProperty("playerSpeed")] public double PlayerSpeed { get; set; } = 68;
        [JsonProperty("runMult")] public double RunMult { get; set; } = 1.65;
        [JsonProperty("attackTime")] public double AttackTime { get; set; } = 0.8;
        [JsonProperty("baseSlots")] public int BaseSlots { get; set; } = 90;
        [JsonProperty("slotPriceBase")] public int SlotPriceBase { get; set; } = 500;
        [JsonProperty("slotPriceGrowth")] public double SlotPriceGrowth { get; set; } = 1.1;
        [JsonProperty("maxExtraSlots")] public int MaxExtraSlots { get; set; } = 210;
        [JsonProperty("maxStack")] public int MaxStack { get; set; } = 9999;
    }
}
