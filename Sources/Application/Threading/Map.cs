using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using TuTien2D_Server.Model.Data;
using TuTien2D_Server.Model.Map;

namespace TuTien2D_Server.Application.Threading
{
    /// <summary>
    /// Đại diện một bản đồ chứa nhiều Zone (Khu) — giống Map.cs trong KHACHHANGVIP.
    /// Hỗ trợ bản đồ cá nhân tách biệt hoàn toàn cho từng người chơi (ví dụ `vuon_ca_nhan` giống map Nhà trong Ngọc Rồng).
    /// </summary>
    public class Map
    {
        public MapTemplate Template { get; }
        public List<Zone> Zones { get; } = new();
        public ConcurrentDictionary<string, Zone> PrivateZones { get; } = new();

        public bool IsPrivateSolo =>
            string.Equals(Template.Id, "vuon_ca_nhan", StringComparison.OrdinalIgnoreCase)
            || string.Equals(Template.Id, "tam_canh", StringComparison.OrdinalIgnoreCase)
            || string.Equals(Template.Id, "chien_bang_dai", StringComparison.OrdinalIgnoreCase);

        public Map(MapTemplate template, int zoneCount)
        {
            Template = template;
            if (!IsPrivateSolo)
            {
                for (int i = 1; i <= zoneCount; i++)
                {
                    Zones.Add(new Zone(i, template));
                }
            }
        }

        public Zone GetOrCreatePrivateZone(string ownerUid)
        {
            if (string.IsNullOrEmpty(ownerUid)) ownerUid = "solo";
            var zone = PrivateZones.GetOrAdd(ownerUid, uid => new Zone(1, Template) { OwnerUid = uid });
            zone.LastEmptyAtMs = 0;
            return zone;
        }

        public Zone GetZone(int zoneId)
        {
            if (zoneId >= 1 && zoneId <= Zones.Count) return Zones[zoneId - 1];
            return Zones.FirstOrDefault();
        }

        public Zone GetBestZone()
        {
            int maxP = DatabaseManager.Manager.gI().MaxPlayersPerZone;
            var available = Zones.FirstOrDefault(z => z.Characters.Count < maxP);
            return available ?? Zones.OrderBy(z => z.Characters.Count).FirstOrDefault();
        }

        public void Tick(long nowMs, double dtSec)
        {
            for (int i = 0; i < Zones.Count; i++)
            {
                Zones[i].ZoneHandler.Tick(nowMs, dtSec);
            }

            if (!PrivateZones.IsEmpty)
            {
                foreach (var kv in PrivateZones)
                {
                    var z = kv.Value;
                    if (!z.Characters.IsEmpty)
                    {
                        z.LastEmptyAtMs = 0;
                        z.ZoneHandler.Tick(nowMs, dtSec);
                    }
                    else
                    {
                        if (z.LastEmptyAtMs == 0) z.LastEmptyAtMs = nowMs;
                        else if (nowMs - z.LastEmptyAtMs > 180_000L)
                        {
                            PrivateZones.TryRemove(kv.Key, out _);
                        }
                    }
                }
            }
        }
    }
}
