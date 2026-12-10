using System.Collections.Concurrent;
using System.Collections.Generic;
using TuTien2D_Server.Application.Handlers.Map;
using TuTien2D_Server.Application.Handlers.Monster;
using TuTien2D_Server.Model.Data;
using TuTien2D_Server.Model.Monster;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Model.Map
{
    public class GroundLoot
    {
        public string Id { get; set; }
        public string ItemId { get; set; }
        public int Qty { get; set; } = 1;
        public int X { get; set; }
        public int Y { get; set; }
        public int OriginX { get; set; }
        public int OriginY { get; set; }
        public bool IsBoss { get; set; }
        public string OwnerUid { get; set; }
        public long ExpireAtMs { get; set; }

        public object ToWireObject() => new
        {
            id = Id,
            item = ItemId,
            itemId = ItemId,
            n = Qty,
            x = X,
            y = Y,
            ox = OriginX > 0 ? (object)OriginX : null,
            oy = OriginY > 0 ? (object)OriginY : null,
            boss = IsBoss ? 1 : 0,
            owner = OwnerUid
        };
    }

    /// <summary>
    /// Khu vực (Zone / Khu) trong một bản đồ (giống Zone.cs trong KHACHHANGVIP).
    /// </summary>
    public class Zone
    {
        public int Id { get; set; }
        public string OwnerUid { get; set; }
        public long LastEmptyAtMs { get; set; }
        public MapTemplate Map { get; set; }
        public ConcurrentDictionary<string, CharModel> Characters { get; } = new();
        public List<MonsterMap> Monsters { get; } = new();
        public ConcurrentDictionary<string, GroundLoot> Loots { get; } = new();
        public ZoneHandler ZoneHandler { get; }
        public MonsterMapHandler MonsterHandler { get; }

        public Zone(int id, MapTemplate map)
        {
            Id = id;
            Map = map;
            ZoneHandler = new ZoneHandler(this);
            MonsterHandler = new MonsterMapHandler(this);
            MonsterHandler.InitMonsters();
        }
    }
}
