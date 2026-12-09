using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.IO;

namespace TuTien2D_Server.DatabaseManager
{
    public sealed class GachaEntryCfg
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("weight")] public int Weight { get; set; } = 10;
        [JsonProperty("tier")] public string Tier { get; set; } = "Thường";
    }

    public sealed class GachaPoolCfg
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("label")] public string Label { get; set; } = "";
        [JsonProperty("cost")] public int Cost { get; set; } = 100;
        [JsonProperty("bulk")] public int Bulk { get; set; } = 10;
        [JsonProperty("bulkCost")] public int BulkCost { get; set; } = 1000;
        [JsonProperty("dupRefund")] public int DupRefund { get; set; } = 40;
        [JsonProperty("freeDaily")] public bool FreeDaily { get; set; }
        [JsonProperty("hideRates")] public bool HideRates { get; set; }
        [JsonProperty("vaoTuiTiers")] public List<string> VaoTuiTiers { get; set; } = new();
        [JsonProperty("entries")] public List<GachaEntryCfg> Entries { get; set; } = new();
    }

    public sealed class ThanBinhEntryCfg
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("bac")] public string Bac { get; set; } = "so";
        [JsonProperty("weight")] public int Weight { get; set; } = 10;
    }

    public sealed class WeightedItemCfg
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("weight")] public int Weight { get; set; } = 10;
        [JsonProperty("minQty")] public int MinQty { get; set; } = 1;
        [JsonProperty("maxQty")] public int MaxQty { get; set; } = 1;
    }

    public sealed class ThanBinhCfg
    {
        [JsonProperty("cost")] public int Cost { get; set; } = 10000;
        [JsonProperty("pityMax")] public int PityMax { get; set; } = 50;
        [JsonProperty("dupRefund")] public int DupRefund { get; set; } = 3000;
        [JsonProperty("biAnRefund")] public int BiAnRefund { get; set; } = 1000;
        [JsonProperty("requireRealm")] public string RequireRealm { get; set; } = "truc_co_1";
        [JsonProperty("entries")] public List<ThanBinhEntryCfg> Entries { get; set; } = new();
        [JsonProperty("biAnPool")] public List<WeightedItemCfg> BiAnPool { get; set; } = new();
    }

    public sealed class BoxSlotCfg
    {
        [JsonProperty("ten")] public string Ten { get; set; } = "";
        [JsonProperty("khoa")] public bool Khoa { get; set; } = true;
        [JsonProperty("items")] public List<WeightedItemCfg> Items { get; set; } = new();
    }

    public sealed class BoxCfg
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("slots")] public List<BoxSlotCfg> Slots { get; set; } = new();
    }

    public sealed class MatReqCfg
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("qty")] public int Qty { get; set; } = 1;
    }

    public sealed class SkillTierCfg
    {
        [JsonProperty("tier")] public int Tier { get; set; } = 1;
        [JsonProperty("costStones")] public int CostStones { get; set; } = 500;
        [JsonProperty("successRatePct")] public double SuccessRatePct { get; set; } = 100;
        [JsonProperty("requireRealm")] public string RequireRealm { get; set; } = "truc_co_1";
        [JsonProperty("materials")] public List<MatReqCfg> Materials { get; set; } = new();
    }

    public sealed class SkillUpgradeCfg
    {
        [JsonProperty("maxOpenTier")] public int MaxOpenTier { get; set; } = 6;
        [JsonProperty("pityMax")] public int PityMax { get; set; } = 5;
        [JsonProperty("requireRealm")] public string RequireRealm { get; set; } = "truc_co_1";
        [JsonProperty("consumeMaterials")] public bool ConsumeMaterials { get; set; } = false;
        [JsonProperty("tiers")] public List<SkillTierCfg> Tiers { get; set; } = new();
    }

    public sealed class BrewMergeRowCfg
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("outputId")] public string OutputId { get; set; } = "";
        [JsonProperty("normalRatePct")] public double NormalRatePct { get; set; } = 70;
        [JsonProperty("phuRatePct")] public double PhuRatePct { get; set; } = 100;
        [JsonProperty("phuQty")] public int PhuQty { get; set; } = 3;
    }

    public sealed class ForgeOverrideCfg
    {
        [JsonProperty("id")] public string Id { get; set; } = "";
        [JsonProperty("name")] public string Name { get; set; } = "";
        [JsonProperty("stones")] public int Stones { get; set; } = 50;
        [JsonProperty("ore")] public int Ore { get; set; } = 2;
        [JsonProperty("successRatePct")] public double SuccessRatePct { get; set; } = 100;
    }

    public sealed class ForgeCfg
    {
        [JsonProperty("globalSuccessRatePct")] public double GlobalSuccessRatePct { get; set; } = 100;
        [JsonProperty("stoneMultiplier")] public double StoneMultiplier { get; set; } = 1.0;
        [JsonProperty("oreMultiplier")] public double OreMultiplier { get; set; } = 1.0;
        [JsonProperty("consumeOreOnFail")] public bool ConsumeOreOnFail { get; set; } = false;
        [JsonProperty("overrides")] public List<ForgeOverrideCfg> Overrides { get; set; } = new();
    }

    public sealed class BreakthroughRatesCfg
    {
        [JsonProperty("trucCoNormalPct")] public double TrucCoNormalPct { get; set; } = 70;
        [JsonProperty("trucCoPhuPct")] public double TrucCoPhuPct { get; set; } = 100;
        [JsonProperty("trucCoPhuQty")] public int TrucCoPhuQty { get; set; } = 5;
        [JsonProperty("hauKyNormalPct")] public double HauKyNormalPct { get; set; } = 70;
        [JsonProperty("hauKyPhuPct")] public double HauKyPhuPct { get; set; } = 100;
        [JsonProperty("hauKyPhuQty")] public int HauKyPhuQty { get; set; } = 10;
        [JsonProperty("ketDanNormalPct")] public double KetDanNormalPct { get; set; } = 60;
        [JsonProperty("ketDanPhuPct")] public double KetDanPhuPct { get; set; } = 100;
        [JsonProperty("ketDanPhuQty")] public int KetDanPhuQty { get; set; } = 10;
    }

    public sealed class RatesConfigRoot
    {
        [JsonProperty("version")] public int Version { get; set; } = 1;
        [JsonProperty("gachaPools")] public Dictionary<string, GachaPoolCfg> GachaPools { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        [JsonProperty("thanBinh")] public ThanBinhCfg ThanBinh { get; set; } = new();
        [JsonProperty("boxes")] public Dictionary<string, BoxCfg> Boxes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        [JsonProperty("skillUpgrade")] public SkillUpgradeCfg SkillUpgrade { get; set; } = new();
        [JsonProperty("brewMerge")] public List<BrewMergeRowCfg> BrewMerge { get; set; } = new();
        [JsonProperty("forge")] public ForgeCfg Forge { get; set; } = new();
        [JsonProperty("breakthrough")] public BreakthroughRatesCfg Breakthrough { get; set; } = new();
    }

    /// <summary>
    /// Lưu trữ bền vững & nạp nóng (hot-reload) cấu hình Vòng Quay (Tàng Kinh Các, Thần Binh Luân, Mở Hộp)
    /// và Đập Đồ / Đột Phá (Bí Tịch Tầng 1-10, Ghép Yêu Đan, Rèn Thợ Rèn, Đột Phá Cảnh Giới) trong RES/rates-config.json.
    /// Tuyệt đối không đụng tới config.json!
    /// </summary>
    public static class RatesConfigStore
    {
        private static readonly object _lock = new();
        private static RatesConfigRoot _cached;

        private static string FilePath() => ServerUtils.ProjectDir(Path.Combine("RES", "rates-config.json"));

        public static RatesConfigRoot Get()
        {
            lock (_lock)
            {
                if (_cached != null) return _cached;
                _cached = LoadOrCreateLocked();
                return _cached;
            }
        }

        public static RatesConfigRoot Reload()
        {
            lock (_lock)
            {
                _cached = LoadOrCreateLocked();
                return _cached;
            }
        }

        public static (bool ok, string error, RatesConfigRoot saved) Save(JObject incoming)
        {
            if (incoming == null) return (false, "Dữ liệu cấu hình rỗng.", null);
            lock (_lock)
            {
                try
                {
                    var parsed = incoming.ToObject<RatesConfigRoot>();
                    if (parsed == null) return (false, "Không đọc được cấu trúc cấu hình.", null);
                    var clean = Sanitize(parsed);
                    WriteFileLocked(clean);
                    _cached = clean;
                    return (true, null, clean);
                }
                catch (Exception ex)
                {
                    return (false, ex.Message, null);
                }
            }
        }

        public static RatesConfigRoot ResetToDefaults()
        {
            lock (_lock)
            {
                var def = CreateDefaults();
                WriteFileLocked(def);
                _cached = def;
                return def;
            }
        }

        private static RatesConfigRoot LoadOrCreateLocked()
        {
            var path = FilePath();
            try
            {
                if (File.Exists(path))
                {
                    var raw = File.ReadAllText(path, Encoding.UTF8);
                    var loaded = JsonConvert.DeserializeObject<RatesConfigRoot>(raw);
                    if (loaded != null)
                        return Sanitize(loaded);
                }
            }
            catch { }

            var def = CreateDefaults();
            try { WriteFileLocked(def); } catch { }
            return def;
        }

        private static void WriteFileLocked(RatesConfigRoot cfg)
        {
            var path = FilePath();
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonConvert.SerializeObject(cfg, Formatting.Indented), new UTF8Encoding(false));
        }

        private static RatesConfigRoot Sanitize(RatesConfigRoot cfg)
        {
            var def = CreateDefaults();
            cfg.Version = Math.Max(1, cfg.Version);

            // Gacha Pools
            if (cfg.GachaPools == null || cfg.GachaPools.Count == 0)
                cfg.GachaPools = def.GachaPools;
            else
            {
                var normPools = new Dictionary<string, GachaPoolCfg>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in cfg.GachaPools)
                {
                    if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value == null) continue;
                    var p = kv.Value;
                    p.Id = kv.Key.Trim();
                    p.Label = string.IsNullOrWhiteSpace(p.Label) ? p.Id : p.Label.Trim();
                    p.Cost = Math.Clamp(p.Cost, 0, 10_000_000);
                    p.Bulk = Math.Clamp(p.Bulk <= 0 ? 10 : p.Bulk, 1, 50);
                    p.BulkCost = Math.Clamp(p.BulkCost, 0, 100_000_000);
                    p.DupRefund = Math.Clamp(p.DupRefund, 0, 10_000_000);
                    p.VaoTuiTiers ??= new List<string>();
                    p.Entries = (p.Entries ?? new List<GachaEntryCfg>())
                        .Where(e => e != null && !string.IsNullOrWhiteSpace(e.Id))
                        .Select(e => new GachaEntryCfg
                        {
                            Id = e.Id.Trim(),
                            Weight = Math.Clamp(e.Weight, 1, 1_000_000),
                            Tier = string.IsNullOrWhiteSpace(e.Tier) ? "Thường" : e.Tier.Trim()
                        })
                        .ToList();
                    normPools[p.Id] = p;
                }
                foreach (var dk in def.GachaPools)
                {
                    if (!normPools.ContainsKey(dk.Key))
                        normPools[dk.Key] = dk.Value;
                }
                cfg.GachaPools = normPools;
            }

            // Than Binh
            if (cfg.ThanBinh == null)
                cfg.ThanBinh = def.ThanBinh;
            else
            {
                cfg.ThanBinh.Cost = Math.Clamp(cfg.ThanBinh.Cost, 0, 10_000_000);
                cfg.ThanBinh.PityMax = Math.Clamp(cfg.ThanBinh.PityMax <= 0 ? 50 : cfg.ThanBinh.PityMax, 1, 500);
                cfg.ThanBinh.DupRefund = Math.Clamp(cfg.ThanBinh.DupRefund, 0, 10_000_000);
                cfg.ThanBinh.BiAnRefund = Math.Clamp(cfg.ThanBinh.BiAnRefund, 0, 10_000_000);
                if (string.IsNullOrWhiteSpace(cfg.ThanBinh.RequireRealm)) cfg.ThanBinh.RequireRealm = "truc_co_1";
                cfg.ThanBinh.Entries = (cfg.ThanBinh.Entries ?? new List<ThanBinhEntryCfg>())
                    .Where(e => e != null && !string.IsNullOrWhiteSpace(e.Id))
                    .Select(e => new ThanBinhEntryCfg
                    {
                        Id = e.Id.Trim(),
                        Bac = string.IsNullOrWhiteSpace(e.Bac) ? "so" : e.Bac.Trim().ToLowerInvariant(),
                        Weight = Math.Clamp(e.Weight, 1, 1_000_000)
                    })
                    .ToList();
                if (cfg.ThanBinh.Entries.Count == 0) cfg.ThanBinh.Entries = def.ThanBinh.Entries;

                cfg.ThanBinh.BiAnPool = (cfg.ThanBinh.BiAnPool ?? new List<WeightedItemCfg>())
                    .Where(e => e != null && !string.IsNullOrWhiteSpace(e.Id))
                    .Select(e =>
                    {
                        int minQ = Math.Clamp(e.MinQty <= 0 ? 1 : e.MinQty, 1, 1_000_000);
                        int maxQ = Math.Clamp(e.MaxQty < minQ ? minQ : e.MaxQty, minQ, 1_000_000);
                        return new WeightedItemCfg
                        {
                            Id = e.Id.Trim(),
                            Weight = Math.Clamp(e.Weight, 1, 1_000_000),
                            MinQty = minQ,
                            MaxQty = maxQ
                        };
                    })
                    .ToList();
                if (cfg.ThanBinh.BiAnPool.Count == 0) cfg.ThanBinh.BiAnPool = def.ThanBinh.BiAnPool;
            }

            // Boxes
            if (cfg.Boxes == null || cfg.Boxes.Count == 0)
                cfg.Boxes = def.Boxes;
            else
            {
                var normBoxes = new Dictionary<string, BoxCfg>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in cfg.Boxes)
                {
                    if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value == null) continue;
                    var b = kv.Value;
                    b.Id = kv.Key.Trim();
                    b.Name = string.IsNullOrWhiteSpace(b.Name) ? b.Id : b.Name.Trim();
                    b.Slots = (b.Slots ?? new List<BoxSlotCfg>())
                        .Where(s => s != null)
                        .Select(s => new BoxSlotCfg
                        {
                            Ten = string.IsNullOrWhiteSpace(s.Ten) ? "Phần thưởng" : s.Ten.Trim(),
                            Khoa = s.Khoa,
                            Items = (s.Items ?? new List<WeightedItemCfg>())
                                .Where(it => it != null && !string.IsNullOrWhiteSpace(it.Id))
                                .Select(it =>
                                {
                                    int minQ = Math.Clamp(it.MinQty <= 0 ? 1 : it.MinQty, 1, 1_000_000);
                                    int maxQ = Math.Clamp(it.MaxQty < minQ ? minQ : it.MaxQty, minQ, 1_000_000);
                                    return new WeightedItemCfg
                                    {
                                        Id = it.Id.Trim(),
                                        Weight = Math.Clamp(it.Weight, 1, 1_000_000),
                                        MinQty = minQ,
                                        MaxQty = maxQ
                                    };
                                }).ToList()
                        })
                        .Where(s => s.Items.Count > 0)
                        .ToList();
                    if (b.Slots.Count > 0) normBoxes[b.Id] = b;
                }
                foreach (var dk in def.Boxes)
                {
                    if (!normBoxes.ContainsKey(dk.Key))
                        normBoxes[dk.Key] = dk.Value;
                }
                cfg.Boxes = normBoxes;
            }

            // Skill Upgrade
            if (cfg.SkillUpgrade == null)
                cfg.SkillUpgrade = def.SkillUpgrade;
            else
            {
                cfg.SkillUpgrade.MaxOpenTier = Math.Clamp(cfg.SkillUpgrade.MaxOpenTier <= 0 ? 6 : cfg.SkillUpgrade.MaxOpenTier, 1, 10);
                cfg.SkillUpgrade.PityMax = Math.Clamp(cfg.SkillUpgrade.PityMax <= 0 ? 5 : cfg.SkillUpgrade.PityMax, 1, 100);
                if (string.IsNullOrWhiteSpace(cfg.SkillUpgrade.RequireRealm)) cfg.SkillUpgrade.RequireRealm = "truc_co_1";
                var tierMap = new Dictionary<int, SkillTierCfg>();
                foreach (var t in cfg.SkillUpgrade.Tiers ?? new List<SkillTierCfg>())
                {
                    if (t == null || t.Tier < 1 || t.Tier > 10) continue;
                    t.CostStones = Math.Clamp(t.CostStones, 0, 50_000_000);
                    t.SuccessRatePct = Math.Clamp(t.SuccessRatePct, 1, 100);
                    if (string.IsNullOrWhiteSpace(t.RequireRealm)) t.RequireRealm = "truc_co_1";
                    t.Materials = (t.Materials ?? new List<MatReqCfg>())
                        .Where(m => m != null && !string.IsNullOrWhiteSpace(m.Id) && m.Qty > 0)
                        .Select(m => new MatReqCfg { Id = m.Id.Trim(), Qty = Math.Clamp(m.Qty, 1, 9999) })
                        .ToList();
                    tierMap[t.Tier] = t;
                }
                var fullTiers = new List<SkillTierCfg>(10);
                foreach (var dt in def.SkillUpgrade.Tiers)
                    fullTiers.Add(tierMap.TryGetValue(dt.Tier, out var custom) ? custom : dt);
                cfg.SkillUpgrade.Tiers = fullTiers;
            }

            // Brew Merge
            if (cfg.BrewMerge == null || cfg.BrewMerge.Count == 0)
                cfg.BrewMerge = def.BrewMerge;
            else
            {
                foreach (var row in cfg.BrewMerge)
                {
                    row.NormalRatePct = Math.Clamp(row.NormalRatePct, 1, 100);
                    row.PhuRatePct = Math.Clamp(row.PhuRatePct, 1, 100);
                    row.PhuQty = Math.Clamp(row.PhuQty, 1, 99);
                }
            }

            // Forge
            if (cfg.Forge == null)
                cfg.Forge = def.Forge;
            else
            {
                cfg.Forge.GlobalSuccessRatePct = Math.Clamp(cfg.Forge.GlobalSuccessRatePct <= 0 ? 100 : cfg.Forge.GlobalSuccessRatePct, 1, 100);
                cfg.Forge.StoneMultiplier = Math.Clamp(cfg.Forge.StoneMultiplier <= 0 ? 1.0 : cfg.Forge.StoneMultiplier, 0.1, 10.0);
                cfg.Forge.OreMultiplier = Math.Clamp(cfg.Forge.OreMultiplier <= 0 ? 1.0 : cfg.Forge.OreMultiplier, 0.1, 10.0);
                cfg.Forge.Overrides = (cfg.Forge.Overrides ?? new List<ForgeOverrideCfg>())
                    .Where(o => o != null && !string.IsNullOrWhiteSpace(o.Id))
                    .Select(o => new ForgeOverrideCfg
                    {
                        Id = o.Id.Trim(),
                        Name = (o.Name ?? "").Trim(),
                        Stones = Math.Clamp(o.Stones, 0, 50_000_000),
                        Ore = Math.Clamp(o.Ore, 0, 9999),
                        SuccessRatePct = Math.Clamp(o.SuccessRatePct <= 0 ? 100 : o.SuccessRatePct, 1, 100)
                    })
                    .ToList();
            }

            // Breakthrough Rates
            if (cfg.Breakthrough == null)
                cfg.Breakthrough = def.Breakthrough;
            else
            {
                cfg.Breakthrough.TrucCoNormalPct = Math.Clamp(cfg.Breakthrough.TrucCoNormalPct, 1, 100);
                cfg.Breakthrough.TrucCoPhuPct = Math.Clamp(cfg.Breakthrough.TrucCoPhuPct, 1, 100);
                cfg.Breakthrough.TrucCoPhuQty = Math.Clamp(cfg.Breakthrough.TrucCoPhuQty, 0, 99);
                cfg.Breakthrough.HauKyNormalPct = Math.Clamp(cfg.Breakthrough.HauKyNormalPct, 1, 100);
                cfg.Breakthrough.HauKyPhuPct = Math.Clamp(cfg.Breakthrough.HauKyPhuPct, 1, 100);
                cfg.Breakthrough.HauKyPhuQty = Math.Clamp(cfg.Breakthrough.HauKyPhuQty, 0, 99);
                cfg.Breakthrough.KetDanNormalPct = Math.Clamp(cfg.Breakthrough.KetDanNormalPct, 1, 100);
                cfg.Breakthrough.KetDanPhuPct = Math.Clamp(cfg.Breakthrough.KetDanPhuPct, 1, 100);
                cfg.Breakthrough.KetDanPhuQty = Math.Clamp(cfg.Breakthrough.KetDanPhuQty, 0, 99);
            }

            return cfg;
        }

        /// <summary>
        /// Tạo gói tin gọn gửi xuống Client (`op: "rates_cfg"`) để đồng bộ realtime danh sách vật phẩm, giá và tỉ lệ
        /// cho Tàng Kinh Các, Thần Binh Luân, Mở Hộp và Đột Phá Kỹ Năng!
        /// </summary>
        public static object BuildClientPayload()
        {
            var cfg = Get();
            var gachaObj = new Dictionary<string, object>();
            foreach (var kv in cfg.GachaPools)
            {
                var p = kv.Value;
                gachaObj[p.Id] = new
                {
                    id = p.Id,
                    label = p.Label,
                    cost = p.Cost,
                    bulk = p.Bulk,
                    bulkCost = p.BulkCost,
                    dupRefund = p.DupRefund,
                    free = p.FreeDaily,
                    giauTiLe = p.HideRates,
                    vaoTui = p.VaoTuiTiers,
                    pool = p.Entries.Select(e => new { id = e.Id, weight = e.Weight, tier = e.Tier }).ToArray()
                };
            }

            var boxesObj = new Dictionary<string, object>();
            foreach (var kv in cfg.Boxes)
            {
                boxesObj[kv.Key] = kv.Value.Slots.Select(s => new
                {
                    ten = s.Ten,
                    khoa = s.Khoa,
                    pool = s.Items.Select(i => i.Id).ToArray()
                }).ToArray();
            }

            return new
            {
                gacha = gachaObj,
                thanBinh = new
                {
                    cost = cfg.ThanBinh.Cost,
                    pityMax = cfg.ThanBinh.PityMax,
                    dupRefund = cfg.ThanBinh.DupRefund,
                    biAnRefund = cfg.ThanBinh.BiAnRefund,
                    requireRealm = cfg.ThanBinh.RequireRealm,
                    entries = cfg.ThanBinh.Entries.Select(e => new { id = e.Id, bac = e.Bac, weight = e.Weight }).ToArray(),
                    biAn = cfg.ThanBinh.BiAnPool.Select(b => b.Id).ToArray()
                },
                boxes = boxesObj,
                skillUpgrade = new
                {
                    maxOpenTier = cfg.SkillUpgrade.MaxOpenTier,
                    pityMax = cfg.SkillUpgrade.PityMax,
                    requireRealm = cfg.SkillUpgrade.RequireRealm,
                    tiers = cfg.SkillUpgrade.Tiers.Select(t => new
                    {
                        tier = t.Tier,
                        lt = t.CostStones,
                        tl = Math.Round(t.SuccessRatePct / 100.0, 4),
                        thanh = t.RequireRealm,
                        materials = t.Materials.Select(m => new object[] { m.Id, m.Qty }).ToArray()
                    }).ToArray()
                },
                brewMerge = cfg.BrewMerge.Select(b => new
                {
                    id = b.Id,
                    normalPct = b.NormalRatePct,
                    phuPct = b.PhuRatePct,
                    phuQty = b.PhuQty
                }).ToArray()
            };
        }

        public static RatesConfigRoot CreateDefaults()
        {
            static GachaEntryCfg GE(string id, int w, string tier) => new() { Id = id, Weight = w, Tier = tier };
            static ThanBinhEntryCfg TB(string id, string bac, int w) => new() { Id = id, Bac = bac, Weight = w };
            static WeightedItemCfg WI(string id, int w = 10, int minQ = 1, int maxQ = 1) => new() { Id = id, Weight = w, MinQty = minQ, MaxQty = maxQ };

            var root = new RatesConfigRoot { Version = 1 };

            // 1. Tàng Kinh Các (4 tủ — Thượng Phẩm đủ toàn bộ 8 phái, mỗi phái 6 quyển + 4 Mọi đạo + 11 Trung cấp = 63 quyển!)
            root.GachaPools["so_cap"] = new GachaPoolCfg
            {
                Id = "so_cap",
                Label = "Tàng Kinh Sơ Cấp",
                Cost = 100,
                Bulk = 10,
                BulkCost = 1000,
                DupRefund = 40,
                FreeDaily = true,
                HideRates = false,
                VaoTuiTiers = new List<string>(),
                Entries = new List<GachaEntryCfg>
                {
                    GE("bi_tich_dan_linh", 100, "Nền tảng"),
                    GE("bi_tich_hoa_cau", 150, "Chủ động"),
                    GE("bi_tich_phong_nhan", 150, "Chủ động"),
                    GE("bi_tich_bang_thau", 150, "Chủ động"),
                    GE("bi_tich_dia_thich", 150, "Chủ động"),
                    GE("bi_tich_so_xich_chan", 150, "Chủ động"),
                    GE("bi_tich_kim_mang", 150, "Chủ động"),
                    GE("bi_tich_thanh_dang", 150, "Chủ động"),
                    GE("bi_tich_thuy_tien", 150, "Chủ động"),
                    GE("bi_tich_loi_xa", 150, "Chủ động"),
                    GE("bi_tich_ngu_kiem_thuat", 150, "Chủ động"),
                    GE("bi_tich_dinh_than", 150, "Chủ động"),
                    GE("bi_tich_kim_chung_trao", 150, "Chủ động"),
                    GE("bi_tich_su_tu_hong", 150, "Chủ động"),
                    GE("bi_tich_loi_chuong", 70, "Cấp trung")
                }
            };

            root.GachaPools["trung_cap"] = new GachaPoolCfg
            {
                Id = "trung_cap",
                Label = "Tàng Kinh Trung Cấp",
                Cost = 1000,
                Bulk = 10,
                BulkCost = 10000,
                DupRefund = 40,
                FreeDaily = false,
                HideRates = false,
                VaoTuiTiers = new List<string>(),
                Entries = new List<GachaEntryCfg>
                {
                    GE("bi_tich_loi_chuong", 220, "Trung cấp"),
                    GE("bi_tich_ngu_kiem_sat", 165, "Trung cấp"),
                    GE("bi_tich_huyet_kiem_tran", 165, "Trung cấp"),
                    GE("bi_tich_cuu_huyet_tran", 70, "Trung cấp"),
                    GE("bi_tich_bang_kiem_tran", 70, "Trung cấp"),
                    GE("bi_tich_tien_vu", 60, "Khá"),
                    GE("bi_tich_anh_ky_phu", 60, "Khá"),
                    GE("bi_tich_thanh_lam_kiem_tru", 50, "Hiếm"),
                    GE("bi_tich_kim_thuong_giang_the", 50, "Hiếm"),
                    GE("bi_tich_bang_kiem_luan", 45, "Hiếm"),
                    GE("bi_tich_tram_ma", 45, "Hiếm")
                }
            };

            root.GachaPools["thuong_pham"] = new GachaPoolCfg
            {
                Id = "thuong_pham",
                Label = "Tàng Kinh Thượng Phẩm",
                Cost = 5000,
                Bulk = 10,
                BulkCost = 45000,
                DupRefund = 2000,
                FreeDaily = false,
                HideRates = false,
                VaoTuiTiers = new List<string> { "Chính Đạo", "Ma Đạo", "Theo đạo", "Thể Tu", "Mị Tu", "Nho Tu", "Huyết Tu", "Độc Tu", "Thiền Tu", "Mọi đạo" },
                Entries = new List<GachaEntryCfg>
                {
                    // Trung cấp (11)
                    GE("bi_tich_loi_chuong", 70, "Trung cấp"),
                    GE("bi_tich_ngu_kiem_sat", 70, "Trung cấp"),
                    GE("bi_tich_huyet_kiem_tran", 70, "Trung cấp"),
                    GE("bi_tich_cuu_huyet_tran", 65, "Trung cấp"),
                    GE("bi_tich_bang_kiem_tran", 65, "Trung cấp"),
                    GE("bi_tich_tien_vu", 60, "Trung cấp"),
                    GE("bi_tich_anh_ky_phu", 60, "Trung cấp"),
                    GE("bi_tich_thanh_lam_kiem_tru", 55, "Trung cấp"),
                    GE("bi_tich_kim_thuong_giang_the", 55, "Trung cấp"),
                    GE("bi_tich_bang_kiem_luan", 55, "Trung cấp"),
                    GE("bi_tich_tram_ma", 55, "Trung cấp"),
                    // Mọi đạo (4)
                    GE("bi_tich_loi_thuong_quan_dia", 18, "Mọi đạo"),
                    GE("bi_tich_bich_nguc_giang_dao", 18, "Mọi đạo"),
                    GE("bi_tich_ngu_loi_thuong_vu", 18, "Mọi đạo"),
                    GE("bi_tich_ngu_hoa_thuong_vu", 18, "Mọi đạo"),
                    // 1. Chính Đạo / Kiếm Tu (6)
                    GE("bi_tich_van_kiem_quy_tong", 24, "Chính Đạo"),
                    GE("bi_tich_phi_long_tai_thien", 24, "Chính Đạo"),
                    GE("bi_tich_kim_quang_cu_kiem", 24, "Chính Đạo"),
                    GE("bi_tich_nguyet_quang", 15, "Chính Đạo"),
                    GE("bi_tich_ngu_sac_than_chuong", 15, "Chính Đạo"),
                    GE("bi_tich_tieu_canh_kiem_tran", 15, "Chính Đạo"),
                    // 2. Ma Đạo / Quỷ Tu (6)
                    GE("bi_tich_ma_bao_an", 24, "Ma Đạo"),
                    GE("bi_tich_ma_hon_phe", 24, "Ma Đạo"),
                    GE("bi_tich_cuu_u_ma_trao", 24, "Ma Đạo"),
                    GE("bi_tich_huyet_nguyet_am_thuc", 15, "Ma Đạo"),
                    GE("bi_tich_am_huyet_ma_chuong", 15, "Ma Đạo"),
                    GE("bi_tich_huyet_nguyet_luan_liem", 15, "Ma Đạo"),
                    // 3. Thể Tu (6)
                    GE("bi_tich_cu_thach_thien_giang", 24, "Thể Tu"),
                    GE("bi_tich_ham_thien_thu", 24, "Thể Tu"),
                    GE("bi_tich_bang_son_quyen", 24, "Thể Tu"),
                    GE("bi_tich_xich_nhat_quyen_an", 15, "Thể Tu"),
                    GE("bi_tich_khai_bi_chuong", 15, "Thể Tu"),
                    GE("bi_tich_kim_long_phap_tuong", 15, "Thể Tu"),
                    // 4. Mị Tu / Hợp Hoan (6)
                    GE("bi_tich_mong_diep_me_tran", 24, "Mị Tu"),
                    GE("bi_tich_hong_tu_doat_menh", 24, "Mị Tu"),
                    GE("bi_tich_thien_ma_lien_vu", 24, "Mị Tu"),
                    GE("bi_tich_ho_diep_phe_tam", 15, "Mị Tu"),
                    GE("bi_tich_diep_anh_bo", 15, "Mị Tu"),
                    GE("bi_tich_anh_dao_phong_tran", 15, "Mị Tu"),
                    // 5. Nho Tu (6)
                    GE("bi_tich_truc_gian_tam_tinh", 24, "Nho Tu"),
                    GE("bi_tich_thien_thu_giang_the", 24, "Nho Tu"),
                    GE("bi_tich_thanh_long_ngam_nho", 24, "Nho Tu"),
                    GE("bi_tich_chu_phe_dinh_toi", 15, "Nho Tu"),
                    GE("bi_tich_hao_nhien_thuan", 15, "Nho Tu"),
                    GE("bi_tich_thien_dia_vi_ky", 15, "Nho Tu"),
                    // 6. Huyết Tu (6)
                    GE("bi_tich_huyet_chu_phe_mach", 24, "Huyết Tu"),
                    GE("bi_tich_huyet_te_ma_dong", 24, "Huyết Tu"),
                    GE("bi_tich_huyet_hai_phien_thien", 24, "Huyết Tu"),
                    GE("bi_tich_huyet_nguyet_am_thuc_huyet", 15, "Huyết Tu"),
                    GE("bi_tich_am_huyet_ma_chuong_huyet", 15, "Huyết Tu"),
                    GE("bi_tich_huyet_nguyet_luan_liem_huyet", 15, "Huyết Tu"),
                    // 7. Độc Tu (6)
                    GE("bi_tich_doan_truong_doc_trach", 24, "Độc Tu"),
                    GE("bi_tich_van_xa_quat_dia", 24, "Độc Tu"),
                    GE("bi_tich_thanh_xa_tho_tin", 24, "Độc Tu"),
                    GE("bi_tich_loan_kinh_co", 15, "Độc Tu"),
                    GE("bi_tich_ngu_doc_trieu_tong", 15, "Độc Tu"),
                    GE("bi_tich_cuu_doc_on_dich", 15, "Độc Tu"),
                    // 8. Thiền Tu (6)
                    GE("bi_tich_hang_ma_tich_truong", 24, "Thiền Tu"),
                    GE("bi_tich_phap_luan_toan_chuong", 24, "Thiền Tu"),
                    GE("bi_tich_bach_bat_niem_chau", 24, "Thiền Tu"),
                    GE("bi_tich_van_phat_trieu_tong", 15, "Thiền Tu"),
                    GE("bi_tich_tran_ma_phan_chung", 15, "Thiền Tu"),
                    GE("bi_tich_dai_nhat_kim_cuong", 15, "Thiền Tu")
                }
            };

            root.GachaPools["bi_dong"] = new GachaPoolCfg
            {
                Id = "bi_dong",
                Label = "Tàng Kinh Bị Động",
                Cost = 500,
                Bulk = 10,
                BulkCost = 5000,
                DupRefund = 40,
                FreeDaily = true,
                HideRates = false,
                VaoTuiTiers = new List<string>(),
                Entries = new List<GachaEntryCfg>
                {
                    GE("bi_tich_kim_quang_chao", 110, "Thường"),
                    GE("bi_tich_moc_xuan", 110, "Thường"),
                    GE("bi_tich_tu_linh", 100, "Thường"),
                    GE("bi_tich_phong_hanh", 100, "Thường"),
                    GE("bi_tich_bang_tam", 100, "Thường"),
                    GE("bi_tich_moc_sinh", 100, "Thường"),
                    GE("bi_tich_ho_tam", 70, "Khá"),
                    GE("bi_tich_kiem_y", 70, "Khá"),
                    GE("bi_tich_hoa_mach", 70, "Khá"),
                    GE("bi_tich_tinh_tam", 70, "Khá"),
                    GE("bi_tich_tho_thuan", 50, "Hiếm"),
                    GE("bi_tich_ma_khi", 50, "Hiếm")
                }
            };

            // 2. Vòng Quay Thần Binh Luân
            root.ThanBinh = new ThanBinhCfg
            {
                Cost = 10000,
                PityMax = 50,
                DupRefund = 3000,
                BiAnRefund = 1000,
                RequireRealm = "truc_co_1",
                Entries = new List<ThanBinhEntryCfg>
                {
                    TB("thanh_minh_kiem", "hau", 2),
                    TB("dan_hon_dang", "hau", 2),
                    TB("hang_ma_xu", "hau", 2),
                    TB("hong_lang", "hau", 2),
                    TB("bach_van_phat_tran", "hau", 2),
                    TB("huyet_dao", "hau", 2),
                    TB("phi_thuy_doc_ho", "hau", 2),
                    TB("o_kim_phat_chau", "hau", 2),
                    TB("bich_viem_tram_dao", "hau", 2),
                    TB("hoa_kim_thuong", "trung", 6),
                    TB("hac_vu_ma_phien", "trung", 6),
                    TB("bang_linh_kiem", "trung", 6),
                    TB("thanh_tieu_ngoc_cam", "trung", 6),
                    TB("hoang_loi_thuong", "trung", 6),
                    TB("pha_son_chuy", "trung", 6),
                    TB("huyet_kiem", "trung", 6),
                    TB("tung_van_dai_dao", "trung", 6),
                    TB("huyet_lien_tram", "trung", 6),
                    TB("dao_hoa_cham", "trung", 6),
                    TB("hao_nhien_truc_gian", "trung", 6),
                    TB("huyet_kich", "trung", 6),
                    TB("xa_nha_phi_dao", "trung", 6),
                    TB("kim_hoan_tich_truong", "trung", 6),
                    TB("bich_nguc_ta_dao", "trung", 6),
                    TB("luc_tinh_kiem", "so", 14),
                    TB("huyet_ma_liem", "so", 14),
                    TB("ma_tri_mac", "so", 14),
                    TB("phi_dao", "so", 14),
                    TB("tu_van_phien", "so", 14),
                    TB("sao_ngoc_luu", "so", 14),
                    TB("man_tuong_quyen_sao", "so", 14),
                    TB("huyen_thiet_trong_kiem", "so", 14),
                    TB("bach_loi_tien", "so", 14),
                    TB("mi_huong_linh", "so", 14),
                    TB("thanh_xa_truong", "so", 14),
                    TB("tu_kim_bat", "so", 14),
                    TB("huyet_ma_phu", "so", 14),
                    TB("cung_linh", "so", 14),
                    TB("huyen_thiet_phu", "so", 14),
                    TB("bi_an", "lk", 35)
                },
                BiAnPool = new List<WeightedItemCfg>
                {
                    WI("quat_phong", 10), WI("thiet_cot_nha_no", 10), WI("luc_doc_cham", 10),
                    WI("truc_tieu", 10), WI("xich_viem_song_kich", 10), WI("nhuyen_tien", 10)
                }
            };

            // 3. Mở Hộp / Rương
            var outfitItems = new[] { "nam_luyen_khi_huyet_anh", "nam_luyen_khi_bach_y", "nam_luyen_khi_tu_quang", "nu_luyen_khi_hac_y", "nu_luyen_khi_thanh_y", "nu_luyen_khi_y_nu" };
            var tc1Weapons = new[] { "luc_tinh_kiem", "cung_linh", "huyet_ma_liem", "phi_dao", "sao_ngoc_luu", "bach_loi_tien", "huyen_thiet_phu", "huyet_ma_phu", "ma_tri_mac", "man_tuong_quyen_sao", "mi_huong_linh", "huyen_thiet_trong_kiem", "thanh_xa_truong", "tu_kim_bat" };
            var lk10Weapons = new[] { "quat_phong", "thiet_cot_nha_no", "luc_doc_cham", "truc_tieu", "xich_viem_song_kich", "nhuyen_tien" };

            root.Boxes["hop_van_bao"] = new BoxCfg
            {
                Id = "hop_van_bao",
                Name = "Hộp Vạn Bảo",
                Slots = new List<BoxSlotCfg>
                {
                    new() { Ten = "Y bào", Khoa = true, Items = outfitItems.Select(x => WI(x, 10)).ToList() },
                    new() { Ten = "Vũ khí Trúc Cơ Sơ Kỳ", Khoa = true, Items = tc1Weapons.Select(x => WI(x, 10)).ToList() },
                    new() { Ten = "Vũ khí Luyện Khí tầng 10", Khoa = true, Items = lk10Weapons.Select(x => WI(x, 10)).ToList() }
                }
            };
            root.Boxes["ruong_khoi_loi"] = new BoxCfg
            {
                Id = "ruong_khoi_loi",
                Name = "Rương Khôi Lỗi",
                Slots = new List<BoxSlotCfg>
                {
                    new() { Ten = "Khôi lỗi", Khoa = false, Items = new[] { "khoi_loi_bich_moc", "khoi_loi_huyen_thiet", "khoi_loi_yeu_cot", "thi_khoi_thanh", "thi_khoi_dong", "thi_khoi_bach" }.Select(x => WI(x, 10)).ToList() }
                }
            };
            root.Boxes["ruong_phi_hanh"] = new BoxCfg
            {
                Id = "ruong_phi_hanh",
                Name = "Rương Phi Hành",
                Slots = new List<BoxSlotCfg>
                {
                    new() { Ten = "Pháp khí phi hành", Khoa = false, Items = new[] { "kim_phi_kiem", "tham_than", "huyet_nguyet_ung" }.Select(x => WI(x, 10)).ToList() }
                }
            };
            root.Boxes["hop_qua_tan_thu"] = new BoxCfg
            {
                Id = "hop_qua_tan_thu",
                Name = "Hộp Quà Tân Thủ",
                Slots = new List<BoxSlotCfg>
                {
                    new()
                    {
                        Ten = "Quà tân thủ",
                        Khoa = true,
                        Items = new List<WeightedItemCfg>
                        {
                            WI("nguu_sung", 25, 1, 1),
                            WI("nanh_ho", 25, 1, 1),
                            WI("manh_yeu_dan_cap_3", 25, 1, 1),
                            WI("linh_thach", 25, 2000, 3000)
                        }
                    }
                }
            };
            root.Boxes["hop_y_phuc"] = new BoxCfg
            {
                Id = "hop_y_phuc",
                Name = "Hộp Y Phục",
                Slots = new List<BoxSlotCfg> { new() { Ten = "Y bào", Khoa = true, Items = outfitItems.Select(x => WI(x, 10)).ToList() } }
            };
            root.Boxes["hop_ngoai_trang"] = new BoxCfg
            {
                Id = "hop_ngoai_trang",
                Name = "Hộp Ngoại Trang",
                Slots = new List<BoxSlotCfg> { new() { Ten = "Ngoại Trang", Khoa = false, Items = outfitItems.Select(x => WI(x, 10)).ToList() } }
            };
            root.Boxes["hop_bi_tich_hau_ky"] = new BoxCfg
            {
                Id = "hop_bi_tich_hau_ky",
                Name = "Hộp Bí Tịch Hậu Kỳ (Đủ 8 Phái)",
                Slots = new List<BoxSlotCfg>
                {
                    new()
                    {
                        Ten = "Bí tịch Hậu Kỳ",
                        Khoa = true,
                        Items = new[]
                        {
                            "bi_tich_tieu_canh_kiem_tran", "bi_tich_huyet_nguyet_luan_liem",
                            "bi_tich_anh_dao_phong_tran", "bi_tich_kim_long_phap_tuong",
                            "bi_tich_thien_dia_vi_ky", "bi_tich_huyet_nguyet_luan_liem_huyet",
                            "bi_tich_cuu_doc_on_dich", "bi_tich_dai_nhat_kim_cuong"
                        }.Select(x => WI(x, 10)).ToList()
                    }
                }
            };

            // 4. Đập Bí Tịch / Đột Phá Kỹ Năng (Tầng 1 -> 10, khớp chuẩn DotPhaChieu.BANG phía client!)
            static List<MatReqCfg> Mats(params (string id, int qty)[] arr) => arr.Select(x => new MatReqCfg { Id = x.id, Qty = x.qty }).ToList();
            root.SkillUpgrade = new SkillUpgradeCfg
            {
                MaxOpenTier = 6,
                PityMax = 5,
                RequireRealm = "truc_co_1",
                ConsumeMaterials = false,
                Tiers = new List<SkillTierCfg>
                {
                    new() { Tier = 1,  CostStones = 500,    SuccessRatePct = 100, RequireRealm = "truc_co_1", Materials = Mats() },
                    new() { Tier = 2,  CostStones = 1000,   SuccessRatePct = 95,  RequireRealm = "truc_co_1", Materials = Mats() },
                    new() { Tier = 3,  CostStones = 2000,   SuccessRatePct = 90,  RequireRealm = "truc_co_1", Materials = Mats() },
                    new() { Tier = 4,  CostStones = 5000,   SuccessRatePct = 80,  RequireRealm = "truc_co_1", Materials = Mats(("yeu_dan_cap_3", 1), ("thu_hon_3", 1)) },
                    new() { Tier = 5,  CostStones = 8000,   SuccessRatePct = 70,  RequireRealm = "truc_co_1", Materials = Mats() },
                    new() { Tier = 6,  CostStones = 12000,  SuccessRatePct = 60,  RequireRealm = "truc_co_1", Materials = Mats() },
                    new() { Tier = 7,  CostStones = 30000,  SuccessRatePct = 50,  RequireRealm = "truc_co_2", Materials = Mats(("yeu_dan_cap_4", 1), ("yeu_huyet_cap_4", 1)) },
                    new() { Tier = 8,  CostStones = 45000,  SuccessRatePct = 40,  RequireRealm = "truc_co_2", Materials = Mats() },
                    new() { Tier = 9,  CostStones = 80000,  SuccessRatePct = 30,  RequireRealm = "truc_co_3", Materials = Mats(("yeu_dan_cap_5", 1), ("ngu_hanh_thao", 1)) },
                    new() { Tier = 10, CostStones = 250000, SuccessRatePct = 25,  RequireRealm = "truc_co_3", Materials = Mats(("yeu_dan_cap_6", 1), ("yeu_huyet_cap_6", 1), ("thu_hon_6", 1)) }
                }
            };

            // 5. Ghép Yêu Đan (Đan Lô)
            root.BrewMerge = new List<BrewMergeRowCfg>
            {
                new() { Id = "ghep_yeu_dan",   Name = "Ghép Yêu Đan Cấp 3", OutputId = "yeu_dan_cap_3", NormalRatePct = 70, PhuRatePct = 100, PhuQty = 3 },
                new() { Id = "ghep_yeu_dan_4", Name = "Ghép Yêu Đan Cấp 4", OutputId = "yeu_dan_cap_4", NormalRatePct = 70, PhuRatePct = 100, PhuQty = 3 },
                new() { Id = "ghep_yeu_dan_5", Name = "Ghép Yêu Đan Cấp 5", OutputId = "yeu_dan_cap_5", NormalRatePct = 70, PhuRatePct = 100, PhuQty = 3 }
            };

            // 6. Rèn Binh Khí Thợ Rèn
            root.Forge = new ForgeCfg
            {
                GlobalSuccessRatePct = 100,
                StoneMultiplier = 1.0,
                OreMultiplier = 1.0,
                ConsumeOreOnFail = false,
                Overrides = new List<ForgeOverrideCfg>()
            };

            // 7. Đột Phá Cảnh Giới
            root.Breakthrough = new BreakthroughRatesCfg
            {
                TrucCoNormalPct = 70, TrucCoPhuPct = 100, TrucCoPhuQty = 5,
                HauKyNormalPct = 70,  HauKyPhuPct = 100,  HauKyPhuQty = 10,
                KetDanNormalPct = 60, KetDanPhuPct = 100, KetDanPhuQty = 10
            };

            return root;
        }
    }
}
