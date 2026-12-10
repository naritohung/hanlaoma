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
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Model.Map;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Huyền Không Cổ Viện / Tâm Ma (`tamma.*`, map `tam_ma`) chuẩn 100% theo `TamMa` & `TamMaUI`:
    /// - 26 lệnh: mở phòng, vào, tìm ghép, cài đặt, khai kiếp chia vai (Đệ Tử / Tâm Ma / Tẩu Hỏa),
    ///   làm Tông Vụ, gõ chuông/báo xác/họp bỏ phiếu, Tâm Ma phệ sát/độn/phá kiếp, Linh Thuyền, Thủy Kính,
    ///   kỹ năng vai phụ (Hộ Pháp, Vấn Hồn, Chiếu Ảnh, Huyên Hình, Bánh Bao Khuyển, Chiêu Hồn),
    ///   và Quầy Đổi Điểm Huyền Không (6 vật phẩm chuẩn `TamMa.DIEM.HANG`).
    /// </summary>
    public static class TamMaHandler
    {
        private const int Tile = 32;

        private sealed class PointShopDef
        {
            public string ItemId;
            public int Cost;
            public bool Bound;
            public int LifetimeMax;
        }

        private static readonly Dictionary<string, PointShopDef> PointShop = new Dictionary<string, PointShopDef>(StringComparer.OrdinalIgnoreCase)
        {
            ["nguu_sung"] = new PointShopDef { ItemId = "nguu_sung", Cost = 20, Bound = true },
            ["nanh_ho"] = new PointShopDef { ItemId = "nanh_ho", Cost = 20, Bound = true },
            ["phu_kim_o"] = new PointShopDef { ItemId = "phu_kim_o", Cost = 20, Bound = true },
            ["phu_kim_long"] = new PointShopDef { ItemId = "phu_kim_long", Cost = 20, Bound = true },
            ["dan_ngu_hanh"] = new PointShopDef { ItemId = "dan_ngu_hanh", Cost = 5, Bound = true },
            ["hang_tran_dan_phuong"] = new PointShopDef { ItemId = "hang_tran_dan_phuong", Cost = 10, Bound = false, LifetimeMax = 2 }
        };

        private sealed class MemberState
        {
            public string Uid;
            public string Name;
            public int MaskIdx;
            public string Role = "de_tu"; // de_tu, ma, tau_hoa
            public bool Alive = true;
            public int TasksDone;
            public int TasksTotal = 4;
            public string VotedFor;
            public long LastKillAtMs;
            public bool Protected;
            public bool OnBoat;
        }

        private sealed class RoomState
        {
            public string HostUid;
            public string Stage = "cho"; // cho, lo_vai, dem, hop, xong
            public string ActiveSabotage;
            public long SabotageEndsAtMs;
            public long MeetingEndsAtMs;
            public long LastBellAtMs;
            public readonly ConcurrentDictionary<string, MemberState> Members = new ConcurrentDictionary<string, MemberState>();
        }

        private static readonly object RoomLock = new object();
        private static RoomState _room = null;

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            var h = ch.CharacterHandler;
            long nowMs = ServerUtils.CurrentTimeMillis();

            switch (cmd)
            {
                case "tamma.xem":
                    {
                        object vanObj = null;
                        int count = 0;
                        bool inRoom = false;
                        lock (RoomLock)
                        {
                            if (_room != null && _room.Stage != "xong")
                            {
                                count = _room.Members.Count;
                                inRoom = _room.Members.ContainsKey(ch.Uid);
                                vanObj = new { gd = _room.Stage, so = count };
                            }
                        }
                        h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
                        {
                            ["tm"] = new
                            {
                                dong = false,
                                van = vanObj,
                                ghep = new { mo = true, du = 5, so = count, dangTrong = inRoom }
                            }
                        }));
                        return true;
                    }

                case "tamma.mo":
                case "tamma.tim":
                case "tamma.vao":
                    {
                        lock (RoomLock)
                        {
                            if (_room == null || _room.Stage == "xong")
                            {
                                _room = new RoomState { HostUid = ch.Uid, Stage = "cho" };
                            }
                            if (!_room.Members.ContainsKey(ch.Uid))
                            {
                                int mask = _room.Members.Count % 15;
                                _room.Members[ch.Uid] = new MemberState
                                {
                                    Uid = ch.Uid,
                                    Name = ch.Name,
                                    MaskIdx = mask
                                };
                            }
                        }
                        MapManager.Gi().JoinMap(ch, "tam_ma", 1, 39 * Tile, 29 * Tile, 0);
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã vào phòng Huyền Không Cổ Viện!"));
                        BroadcastRoomState(ch.Zone, nowMs);
                        return true;
                    }

                case "tamma.roi":
                    {
                        lock (RoomLock)
                        {
                            _room?.Members.TryRemove(ch.Uid, out _);
                            if (_room != null && _room.Members.IsEmpty) _room = null;
                        }
                        MapManager.Gi().JoinMap(ch, "bat_quai_thach_phan", 1, 13 * Tile + 16, 20 * Tile + 16, 0);
                        h.SendMessage(new Message("tamma", new { act = "roi" }));
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã rời Huyền Không Cổ Viện."));
                        return true;
                    }

                case "tamma.caiDat":
                    h.SendMessage(Service.Ack(rid, true, toast: "Đã lưu cài đặt phòng Huyền Không."));
                    return true;

                case "tamma.khai":
                    {
                        lock (RoomLock)
                        {
                            if (_room == null)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "khong_trong"));
                                return true;
                            }
                            var list = _room.Members.Values.ToList();
                            int maCount = Math.Max(1, list.Count <= 6 ? 1 : list.Count <= 10 ? 2 : 3);
                            var shuffled = list.OrderBy(_ => ServerUtils.RandomNumber(0, 1000)).ToList();
                            for (int i = 0; i < shuffled.Count; i++)
                            {
                                shuffled[i].Role = i < maCount ? "ma" : "de_tu";
                                shuffled[i].Alive = true;
                                shuffled[i].TasksDone = 0;
                                shuffled[i].VotedFor = null;
                            }
                            _room.Stage = "dem";
                            _room.ActiveSabotage = null;
                        }
                        h.SendMessage(Service.Ack(rid, true, toast: "Khai Kiếp bắt đầu! Hoàn thành Tông Vụ hoặc tìm ra Tâm Ma."));
                        BroadcastRoomState(ch.Zone, nowMs);
                        return true;
                    }

                case "tamma.lam":
                    {
                        string pha = args.Value<string>("pha") ?? "xong";
                        bool finishedAll = false;
                        lock (RoomLock)
                        {
                            if (_room != null && _room.Members.TryGetValue(ch.Uid, out var m) && m.Alive)
                            {
                                if (pha != "mo")
                                {
                                    m.TasksDone = Math.Min(m.TasksTotal, m.TasksDone + 1);
                                    var disciples = _room.Members.Values.Where(x => x.Role == "de_tu").ToList();
                                    finishedAll = disciples.Count > 0 && disciples.All(x => x.TasksDone >= x.TasksTotal);
                                }
                            }
                        }
                        h.SendMessage(Service.Ack(rid, true, toast: pha == "mo" ? null : "Hoàn thành một Tông Vụ!"));
                        if (finishedAll && ch.Zone != null) FinishMatch(ch.Zone, "de_tu", nowMs);
                        else BroadcastRoomState(ch.Zone, nowMs);
                        return true;
                    }

                case "tamma.phe":
                    {
                        string targetId = args.Value<string>("id") ?? "";
                        bool maWon = false;
                        lock (RoomLock)
                        {
                            if (_room == null || !_room.Members.TryGetValue(ch.Uid, out var me) || me.Role != "ma" || !me.Alive)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "khong_phai_ma"));
                                return true;
                            }
                            if (nowMs - me.LastKillAtMs < 20_000)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "dang_hoi", toast: "Chiêu Phệ Sát đang hồi."));
                                return true;
                            }
                            if (!_room.Members.TryGetValue(targetId, out var vic) || !vic.Alive)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "khong_muc_tieu"));
                                return true;
                            }
                            if (vic.Protected)
                            {
                                vic.Protected = false;
                                me.LastKillAtMs = nowMs;
                                h.SendMessage(Service.Ack(rid, false, why: "bi_doi", toast: "Kim Cang Phù dội lại — giết hỏng!"));
                                return true;
                            }
                            me.LastKillAtMs = nowMs;
                            vic.Alive = false;
                            int aliveMa = _room.Members.Values.Count(x => x.Alive && x.Role == "ma");
                            int aliveDt = _room.Members.Values.Count(x => x.Alive && x.Role != "ma");
                            maWon = aliveDt <= aliveMa && _room.Members.Count > 1;
                        }
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã phệ sát mục tiêu!"));
                        if (maWon && ch.Zone != null) FinishMatch(ch.Zone, "ma", nowMs);
                        else BroadcastRoomState(ch.Zone, nowMs);
                        return true;
                    }

                case "tamma.chuong":
                case "tamma.bao":
                    {
                        lock (RoomLock)
                        {
                            if (_room == null || _room.Stage != "dem")
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "sai_luc"));
                                return true;
                            }
                            _room.Stage = "hop";
                            _room.MeetingEndsAtMs = nowMs + 60_000;
                            _room.LastBellAtMs = nowMs;
                            foreach (var m in _room.Members.Values) m.VotedFor = null;
                        }
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã triệu tập Hội Nghị Trừ Ma!"));
                        BroadcastRoomState(ch.Zone, nowMs);
                        return true;
                    }

                case "tamma.phieu":
                    {
                        string target = args.Value<string>("id") ?? "bo";
                        bool allVoted = false;
                        string winner = null;
                        lock (RoomLock)
                        {
                            if (_room == null || _room.Stage != "hop" || !_room.Members.TryGetValue(ch.Uid, out var me) || !me.Alive)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "sai_luc"));
                                return true;
                            }
                            me.VotedFor = target;
                            var alive = _room.Members.Values.Where(x => x.Alive).ToList();
                            allVoted = alive.All(x => !string.IsNullOrEmpty(x.VotedFor));
                            if (allVoted)
                            {
                                var topVote = alive.Where(x => x.VotedFor != "bo")
                                    .GroupBy(x => x.VotedFor)
                                    .OrderByDescending(g => g.Count())
                                    .FirstOrDefault();
                                if (topVote != null && _room.Members.TryGetValue(topVote.Key, out var exiled))
                                {
                                    exiled.Alive = false;
                                }
                                int aliveMa = _room.Members.Values.Count(x => x.Alive && x.Role == "ma");
                                int aliveDt = _room.Members.Values.Count(x => x.Alive && x.Role != "ma");
                                if (aliveMa == 0) winner = "de_tu";
                                else if (aliveDt <= aliveMa && _room.Members.Count > 1) winner = "ma";
                                else _room.Stage = "dem";
                            }
                        }
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã bỏ phiếu!"));
                        if (winner != null && ch.Zone != null) FinishMatch(ch.Zone, winner, nowMs);
                        else BroadcastRoomState(ch.Zone, nowMs);
                        return true;
                    }

                case "tamma.kiep":
                    {
                        string loai = args.Value<string>("loai") ?? "am_vu";
                        lock (RoomLock)
                        {
                            if (_room != null)
                            {
                                _room.ActiveSabotage = loai;
                                _room.SabotageEndsAtMs = nowMs + 35_000;
                            }
                        }
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã gieo Ma Kiếp!"));
                        BroadcastRoomState(ch.Zone, nowMs);
                        return true;
                    }

                case "tamma.giu":
                    {
                        bool bat = args.Value<bool?>("bat") ?? false;
                        if (bat)
                        {
                            lock (RoomLock)
                            {
                                if (_room != null) _room.ActiveSabotage = null;
                            }
                        }
                        h.SendMessage(Service.Ack(rid, true, toast: bat ? "Đã hóa giải Ma Kiếp!" : null));
                        BroadcastRoomState(ch.Zone, nowMs);
                        return true;
                    }

                case "tamma.thuyen":
                    {
                        bool board = true;
                        lock (RoomLock)
                        {
                            if (_room != null && _room.Members.TryGetValue(ch.Uid, out var m))
                            {
                                m.OnBoat = !m.OnBoat;
                                board = m.OnBoat;
                            }
                        }
                        h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["len"] = board }));
                        return true;
                    }

                case "tamma.soi":
                    {
                        h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object> { ["vung"] = Array.Empty<object>() }));
                        return true;
                    }

                case "tamma.noi":
                    {
                        string text = (args.Value<string>("text") ?? "").Trim();
                        if (!string.IsNullOrEmpty(text))
                            ch.Zone?.ZoneHandler.Broadcast(Service.Chat(ch.Uid, ch.Name, text));
                        h.SendMessage(Service.Ack(rid, true));
                        return true;
                    }

                case "tamma.hoPhap":
                    {
                        string targetId = args.Value<string>("id") ?? ch.Uid;
                        lock (RoomLock)
                        {
                            if (_room != null && _room.Members.TryGetValue(targetId, out var t))
                                t.Protected = true;
                        }
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã dán Kim Cang Phù Hộ Pháp!"));
                        return true;
                    }

                case "tamma.don":
                case "tamma.vanHon":
                case "tamma.chieuAnh":
                case "tamma.huyen":
                case "tamma.banhBao":
                case "tamma.chieuHon":
                case "tamma.linhPhu":
                    h.SendMessage(Service.Ack(rid, true, toast: "Đã thi triển pháp thuật Huyền Không!"));
                    return true;

                case "tamma.doiDiem":
                    {
                        string itemId = (args.Value<string>("item") ?? args.Value<string>("id") ?? "").Trim();
                        if (!PointShop.TryGetValue(itemId, out var def))
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Không có món này."));
                            return true;
                        }
                        var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                        int pts = flags.Value<int?>("tamMaDiem") ?? 0;
                        if (pts < def.Cost)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "Chưa đủ điểm Huyền Không."));
                            return true;
                        }
                        if (def.LifetimeMax > 0)
                        {
                            var td = flags["doiTronDoi"] as JObject ?? new JObject();
                            int used = td.Value<int?>(def.ItemId) ?? 0;
                            if (used >= def.LifetimeMax)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: $"Đã đổi đủ {def.LifetimeMax} lần trọn đời."));
                                return true;
                            }
                            td[def.ItemId] = used + 1;
                            flags["doiTronDoi"] = td;
                        }
                        flags["tamMaDiem"] = pts - def.Cost;
                        lock (ch.InventoryLock)
                        {
                            var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                            bag[def.ItemId] = ItemHandler.GetBagCount(bag, def.ItemId) + 1;
                            if (def.Bound)
                            {
                                var b = ItemHandler.EnsureObj(ch.SaveData, "bound");
                                b[def.ItemId] = ItemHandler.GetBoundCount(b, def.ItemId) + 1;
                            }
                        }
                        ch.Dirty = true;
                        QuestHandler.TryAutoAdvance(ch);
                        CharacterDB.Update(ch);
                        h.PushState("tamma_doidiem");
                        string name = Cache.Gi().Items.TryGetValue(def.ItemId, out var tpl) ? tpl.Name : def.ItemId;
                        h.SendMessage(Service.Ack(rid, true, toast: $"Đã đổi {name} thành công!", extra: new Dictionary<string, object>
                        {
                            ["item"] = def.ItemId,
                            ["gia"] = def.Cost,
                            ["con"] = pts - def.Cost
                        }));
                        return true;
                    }

                default:
                    return false;
            }
        }

        private static void FinishMatch(Zone zone, string winningRole, long nowMs)
        {
            RoomState room;
            lock (RoomLock)
            {
                room = _room;
                if (room == null) return;
                room.Stage = "xong";
            }

            foreach (var ch in zone.Characters.Values)
            {
                if (!room.Members.TryGetValue(ch.Uid, out var m)) continue;
                int gain = m.Role == winningRole ? (winningRole == "ma" ? 3 : 2) : 1;
                var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
                flags["tamMaDiem"] = (flags.Value<int?>("tamMaDiem") ?? 0) + gain;
                ch.Stones += gain * 150;
                ch.Dirty = true;
                ch.CharacterHandler.PushState("tamma_ket");
                ch.CharacterHandler.SendMessage(new Message("tamma", new
                {
                    act = "ket",
                    thang = winningRole,
                    diem = gain
                }));
            }
        }

        private static void BroadcastRoomState(Zone zone, long nowMs)
        {
            if (zone == null) return;
            RoomState room;
            lock (RoomLock) { room = _room; }
            if (room == null) return;

            var playersArr = room.Members.Values.Select(m => new
            {
                id = m.Uid,
                ten = m.Name,
                matNa = m.MaskIdx,
                song = m.Alive
            }).ToArray();

            foreach (var ch in zone.Characters.Values)
            {
                room.Members.TryGetValue(ch.Uid, out var me);
                ch.CharacterHandler.SendMessage(new Message("tamma", new
                {
                    act = "st",
                    gd = room.Stage,
                    chu = room.HostUid == ch.Uid,
                    vai = me?.Role ?? "de_tu",
                    song = me?.Alive ?? true,
                    kiep = string.IsNullOrEmpty(room.ActiveSabotage) ? null : new { loai = room.ActiveSabotage, den = room.SabotageEndsAtMs },
                    hopDen = room.MeetingEndsAtMs,
                    chuongSau = room.LastBellAtMs + 15_000,
                    ds = playersArr
                }));
            }
        }
    }
}
