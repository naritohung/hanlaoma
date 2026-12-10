using System;
using System.Collections.Generic;
using System.Linq;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.Model.Map;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Map
{
    /// <summary>
    /// Xử lý logic trong 1 khu vực (Zone): vào/ra map, di chuyển, đồng bộ snap 10Hz, cổng chuyển map.
    /// (Giống ZoneHandler.cs trong KHACHHANGVIP).
    /// </summary>
    public class ZoneHandler
    {
        private readonly Zone _zone;

        public ZoneHandler(Zone zone)
        {
            _zone = zone;
        }

        public void JoinZone(CharModel ch)
        {
            if (ch == null) return;
            _zone.Characters[ch.Uid] = ch;
            ch.Zone = _zone;

            var others = _zone.Characters.Values
                .Where(other => other.Uid != ch.Uid)
                .Select(other => other.ToRosterObject())
                .ToList();

            List<object> mobs;
            lock (_zone.Monsters)
            {
                mobs = _zone.Monsters
                    .Where(m => !_zone.MonsterHandler.IsMonsterLockedForZone(m))
                    .Select(m => m.ToSnapObject())
                    .ToList();
            }
            var loots = _zone.Loots.Values.Select(l => l.ToWireObject()).ToList();
            int totalZones = MapManager.Gi().GetMap(_zone.Map.Id)?.Zones.Count ?? 1;

            // Gửi gói `map` đầy đủ cho người vừa vào khu (kèm `hat` chọn cảnh Chiến Trường cho Chiến Bảng Đài)
            int? arenaHat = Character.ChienBangHandler.GetArenaThemeForZone(_zone);
            ch.Player?.Session?.SendMessage(Service.Map(
                _zone.Map.Id, _zone.Id, totalZones, ch.MapEpoch,
                ch.X, ch.Y, ch.Dir, others, mobs, loots, arenaHat
            ));

            // Báo `join` cho những người chơi khác cùng khu
            BroadcastExcept(ch.Uid, Service.Join(ch));

            // Đồng bộ Khôi Lỗi, Linh Sủng & Xe Tiêu (Vận Tiêu) đang hoạt động trong khu
            Character.KhoiLoiHandler.SendZonePuppetsTo(ch, _zone);
            Character.LinhSungHandler.OnJoinZone(ch, _zone);
            Character.WorldActivityHandler.OnJoinZone(ch, _zone);
        }

        public void LeaveZone(CharModel ch)
        {
            if (ch == null) return;
            Character.VanCanHandler.OnLeaveOrDisconnect(ch);
            Character.KhoiLoiHandler.OnLeaveOrDisconnect(ch, _zone);
            Character.LinhSungHandler.OnLeaveZone(ch, _zone);
            Character.WorldActivityHandler.OnLeaveZone(ch, _zone);
            Character.ChienBangHandler.OnLeaveZone(ch, _zone);
            Character.DaiPhuDuelHandler.OnLeaveZone(ch, _zone);
            Character.TournamentHandler.OnLeaveZone(ch, _zone);
            Character.YenLangHandler.OnLeaveZone(ch, _zone);
            Character.HuyetMaCocHandler.OnLeaveZone(ch, _zone);
            Character.HonBayHandler.OnLeaveOrDisconnect(ch);
            if (_zone.Characters.TryRemove(ch.Uid, out _))
            {
                BroadcastExcept(ch.Uid, Service.Leave(ch.Uid));
            }
            if (ch.Zone == _zone) ch.Zone = null;
        }

        public void Broadcast(Message message)
        {
            foreach (var ch in _zone.Characters.Values)
            {
                ch.Player?.Session?.SendMessage(message);
            }
        }

        public void BroadcastExcept(string excludeUid, Message message)
        {
            foreach (var ch in _zone.Characters.Values)
            {
                if (ch.Uid == excludeUid) continue;
                ch.Player?.Session?.SendMessage(message);
            }
        }

        public void HandleMove(CharModel ch, int seq, int x, int y, int dir, string state, string pose, int fly, bool fishing, int fishX, int fishY)
        {
            Character.PositionHandler.ValidateAndApplyMove(ch, seq, x, y, dir, state, pose, fly, fishing, fishX, fishY);
        }

        private long _lastIntegritySyncMs;
        private long _lastFoodRegenMs;

        public void Tick(long nowMs, double dtSec)
        {
            if (_zone.Characters.IsEmpty) return;

            // Định kỳ mỗi 12 giây đồng bộ lại state thật từ Server để chặn hiển thị ảo do sửa RAM client
            bool doIntegritySync = (nowMs - _lastIntegritySyncMs) >= 12_000;
            if (doIntegritySync) _lastIntegritySyncMs = nowMs;

            // Hồi Khí Huyết / Linh Lực / Giáp / Thần Thức mỗi giây từ buff Thức Ăn (Hồng Tỷ)
            bool doFoodRegen = (nowMs - _lastFoodRegenMs) >= 1_000;
            if (doFoodRegen) _lastFoodRegenMs = nowMs;

            // 1. Hồi phục nhẹ HP/MP/BP + hồi sinh nếu đang gục
            foreach (var ch in _zone.Characters.Values)
            {
                if (doIntegritySync)
                {
                    ch.CharacterHandler.PushState("integrity");
                }
                if (ch.Downed)
                {
                    if (ch.DownedUntilMs > 0 && nowMs >= ch.DownedUntilMs)
                    {
                        ch.CharacterHandler.Revive();
                    }
                    continue;
                }
                if (doFoodRegen && ch.SaveData["food"] is Newtonsoft.Json.Linq.JObject foodObj && foodObj.HasValues)
                {
                    double fHpPct = 0, fMp = 0, fSp = 0, fBp = 0;
                    if ((foodObj.Value<long?>("dan_ngu_hanh") ?? 0) > nowMs) { fHpPct = 0.015; fMp = 10; fSp = 2; fBp = 1.5; }
                    else if ((foodObj.Value<long?>("linh_ke_can") ?? 0) > nowMs) { fHpPct = 0.012; fMp = 6; fSp = 1; fBp = 1.2; }
                    else if ((foodObj.Value<long?>("bat_com_linh_me") ?? 0) > nowMs) { fHpPct = 0.010; fMp = 5; fSp = 1; fBp = 1.0; }

                    if (fHpPct > 0)
                    {
                        if (ch.Hp < ch.HpMax) ch.Hp = Math.Min(ch.HpMax, ch.Hp + Math.Max(1, (int)Math.Round(ch.HpMax * fHpPct)));
                        if (ch.Mp < ch.MpMax) ch.Mp = Math.Min(ch.MpMax, ch.Mp + Math.Max(1, (int)Math.Round(fMp)));
                        if (ch.Sp < ch.SpMax) ch.Sp = Math.Min(ch.SpMax, ch.Sp + Math.Max(1, (int)Math.Round(fSp)));
                        if (ch.Bp < ch.BpMax) ch.Bp = Math.Min(ch.BpMax, ch.Bp + Math.Max(1, (int)Math.Round(fBp)));
                    }
                }
                if (ch.IsMeditating && nowMs - ch.LastMeditateTickMs >= 3000)
                {
                    ch.LastMeditateTickMs = nowMs;
                    var realm = Cache.Gi().GetRealm(ch.RealmId);
                    ch.Hp = Math.Min(ch.HpMax, ch.Hp + Math.Max(6, ch.HpMax / 12));
                    ch.Mp = Math.Min(ch.MpMax, ch.Mp + Math.Max(6, ch.MpMax / 10));
                    ch.Bp = Math.Min(ch.BpMax, ch.Bp + Math.Max(4, ch.BpMax / 12));
                    if (realm.CanMeditate || realm.Index > 0)
                    {
                        ch.Exp += Math.Max(2, (realm.Index + 1) * 3) * DatabaseManager.Manager.gI().ExpUp;
                        ch.Dirty = true;
                        ch.CharacterHandler.PushState("meditate_tick");
                    }
                }
                string regenDao = Character.FeatureHandler.DetectCurrentDao(ch);
                double hpRegMul = regenDao == "thien" ? 1.25 : 1.0; // Thiền Tu (Từ Bi): hồi Khí Huyết +25%
                double mpRegMul = regenDao == "nho" ? 1.50 : 1.0;   // Nho Tu (Văn Khí): hồi Linh Lực & Thần Thức +50%
                if (ch.Hp < ch.HpMax && ServerUtils.RandomNumber(0, 20) == 0)
                    ch.Hp = Math.Min(ch.HpMax, ch.Hp + Math.Max(1, (int)Math.Round(ch.HpMax / 40.0 * hpRegMul)));
                if (ch.Mp < ch.MpMax && ServerUtils.RandomNumber(0, 12) == 0)
                    ch.Mp = Math.Min(ch.MpMax, ch.Mp + Math.Max(1, (int)Math.Round(ch.MpMax / 25.0 * mpRegMul)));
                if (ch.Bp < ch.BpMax && ServerUtils.RandomNumber(0, 10) == 0)
                    ch.Bp = Math.Min(ch.BpMax, ch.Bp + Math.Max(1, ch.BpMax / 20));
                if (ch.Sp < ch.SpMax && ServerUtils.RandomNumber(0, 8) == 0)
                    ch.Sp = Math.Min(ch.SpMax, ch.Sp + Math.Max(1, (int)Math.Round(ch.SpMax / 15.0 * mpRegMul)));
            }

            // 2. Xóa loot hết hạn
            foreach (var kv in _zone.Loots)
            {
                if (nowMs >= kv.Value.ExpireAtMs && _zone.Loots.TryRemove(kv.Key, out _))
                {
                    Broadcast(Service.LootGone(kv.Key, null));
                }
            }

            // 3. Cập nhật quái trong khu + Câu Cá Vạn Cân + Khôi Lỗi + Linh Sủng + Phó Bản & PvP
            _zone.MonsterHandler.Update(nowMs, dtSec);
            Character.VanCanHandler.TickZone(_zone, nowMs);
            Character.KhoiLoiHandler.TickZone(_zone, nowMs, dtSec);
            Character.LinhSungHandler.TickZone(_zone, nowMs);
            Character.HuThienHandler.TickZone(_zone, nowMs);
            Character.LamLangHandler.TickZone(_zone, nowMs);
            Character.YenLangHandler.TickZone(_zone, nowMs);
            Character.HuyetMaCocHandler.TickZone(_zone, nowMs);
            Character.LinhThuHandler.TickZone(_zone, nowMs);
            Character.TamLoHandler.TickZone(_zone, nowMs, dtSec);
            Character.ChienTruongHandler.TickZone(_zone, nowMs, dtSec);
            Character.TamKiepHandler.TickZone(_zone, nowMs, dtSec);
            Character.ChienBangHandler.TickZone(_zone, nowMs, dtSec);
            Character.DaiPhuDuelHandler.TickZone(_zone, nowMs, dtSec);
            Character.TournamentHandler.TickZone(_zone, nowMs, dtSec);
            Character.HonBayHandler.TickZone(_zone, nowMs);
            Character.WorldActivityHandler.TickVanTieuZone(_zone, nowMs, dtSec);

            // 4. Phát gói `snap` cho tất cả người chơi trong khu
            BroadcastSnap(nowMs);
        }

        public void BroadcastSnap(long nowMs)
        {
            var players = _zone.Characters.Values.ToArray();
            if (players.Length == 0) return;

            List<object> mobSnaps;
            lock (_zone.Monsters)
            {
                mobSnaps = _zone.Monsters
                    .Where(m => !_zone.MonsterHandler.IsMonsterLockedForZone(m))
                    .Select(m => m.ToSnapObject())
                    .ToList();
            }

            // Mỗi người chơi nhận danh sách người chơi khác + quái trong khu
            var allPlayerSnaps = players.Select(p => (uid: p.Uid, snap: p.ToSnapObject())).ToArray();
            var cloneSnap = Character.TamKiepHandler.GetCloneSnap(_zone)
                ?? Character.ChienBangHandler.GetCloneSnap(_zone)
                ?? Character.DaiPhuDuelHandler.GetCloneSnap(_zone)
                ?? Character.TournamentHandler.GetCloneSnap(_zone);
            foreach (var ch in players)
            {
                var others = new List<object>(allPlayerSnaps.Length + (cloneSnap != null ? 1 : 0));
                for (int i = 0; i < allPlayerSnaps.Length; i++)
                {
                    if (allPlayerSnaps[i].uid != ch.Uid) others.Add(allPlayerSnaps[i].snap);
                }
                if (cloneSnap != null) others.Add(cloneSnap);
                ch.Player?.Session?.SendMessage(Service.Snap(nowMs, others, mobSnaps));
            }
        }
    }
}
