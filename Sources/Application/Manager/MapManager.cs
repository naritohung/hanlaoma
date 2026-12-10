using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using TuTien2D_Server.Application.Threading;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.Model.Map;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Manager
{
    /// <summary>
    /// Quản lý toàn bộ 44 bản đồ và các khu (Zone) (giống MapManager.cs trong KHACHHANGVIP).
    /// </summary>
    public class MapManager
    {
        private static MapManager Instance;
        public static MapManager Gi() => Instance ??= new MapManager();

        public ConcurrentDictionary<string, Map> Maps { get; } = new();

        public void InitMaps()
        {
            Maps.Clear();
            int defaultZones = DatabaseManager.Manager.gI().ZonesPerMap;
            foreach (var kv in Cache.Gi().Maps)
            {
                int zoneCount = Math.Max(1, kv.Value.Zones > 0 ? Math.Min(kv.Value.Zones, 10) : defaultZones);
                Maps[kv.Key] = new Map(kv.Value, zoneCount);
            }
            Server.Gi().Logger.Print($"MapManager initialized {Maps.Count} maps.");
        }

        public Map GetMap(string mapId)
        {
            if (!string.IsNullOrEmpty(mapId) && Maps.TryGetValue(mapId, out var m)) return m;
            return Maps.TryGetValue("tan_vien", out var tv) ? tv : Maps.Values.FirstOrDefault();
        }

        public Zone GetZone(string mapId, int zoneId = 1)
        {
            var map = GetMap(mapId);
            if (map == null) return null;
            return map.GetZone(zoneId);
        }

        public void JoinMap(CharModel ch, string mapId, int zoneId = 0, int? customX = null, int? customY = null, int? customDir = null, bool forcePrivateSolo = false)
        {
            var map = GetMap(mapId);
            if (map == null) return;

            var targetZone = (map.IsPrivateSolo || forcePrivateSolo)
                ? map.GetOrCreatePrivateZone(ch.Uid)
                : (zoneId > 0 ? map.GetZone(zoneId) : map.GetBestZone());
            if (targetZone == null) return;

            // Rời khu cũ nếu đang ở khu khác
            ch.Zone?.ZoneHandler.LeaveZone(ch);

            int tile = Cache.Gi().TileSize;
            int spawnX = customX ?? ((map.Template.Spawn?.Tx ?? 8) * tile + tile / 2);
            int spawnY = customY ?? ((map.Template.Spawn?.Ty ?? 26) * tile + tile - 4);
            int maxW = Math.Max(tile * 4, map.Template.Cols * tile - tile);
            int maxH = Math.Max(tile * 4, map.Template.Rows * tile - tile);

            ch.MapId = map.Template.Id;
            ch.ZoneId = targetZone.Id;
            ch.MapEpoch++;
            ch.LastMapJoinAtMs = IO.ServerUtils.CurrentTimeMillis();
            ch.LastMoveAtMs = ch.LastMapJoinAtMs;
            ch.X = Math.Clamp(spawnX, tile, maxW);
            ch.Y = Math.Clamp(spawnY, tile, maxH);
            if (customDir.HasValue) ch.Dir = customDir.Value;
            ch.State = "idle";
            ch.Dirty = true;

            // Giai đoạn 20: tự ghi nhận cờ đã bước vào Hang Động Cổ (`hang_dong_vao`) đồng bộ 100% với Quest.enterHangDong()
            if (string.Equals(ch.MapId, "hang_dong_co", StringComparison.OrdinalIgnoreCase))
            {
                var fl = Handlers.Item.ItemHandler.EnsureObj(ch.SaveData, "flags");
                if (fl.Value<bool?>("hang_dong_da_nhan") == true
                    && fl.Value<bool?>("hang_dong_da_lay_ruong") != true
                    && fl.Value<bool?>("hang_dong_vao") != true)
                {
                    fl["hang_dong_vao"] = true;
                    ch.CharacterHandler?.PushState("enter_hang_dong");
                }
            }

            targetZone.ZoneHandler.JoinZone(ch);
        }

        public (int[] dem, int[] tran, int toiDa) GetZoneCounts(string mapId)
        {
            var map = GetMap(mapId);
            if (map != null && map.IsPrivateSolo)
                return (new[] { 1 }, new[] { 1 }, 1);
            int maxP = DatabaseManager.Manager.gI().MaxPlayersPerZone;
            if (map == null || map.Zones.Count == 0)
                return (new[] { 0 }, new[] { maxP }, maxP);
            var dem = map.Zones.Select(z => z.Characters.Count).ToArray();
            var tran = map.Zones.Select(_ => maxP).ToArray();
            return (dem, tran, maxP);
        }

        public List<object> GetZoneListPayload(string mapId)
        {
            var map = GetMap(mapId);
            if (map == null) return new List<object>();
            int maxP = DatabaseManager.Manager.gI().MaxPlayersPerZone;
            return map.Zones.Select(z => (object)new
            {
                khu = z.Id,
                n = z.Characters.Count,
                max = maxP
            }).ToList();
        }
    }
}
