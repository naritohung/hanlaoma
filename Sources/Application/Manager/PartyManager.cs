using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.DatabaseManager.Player;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Manager
{
    public class PartyGroup
    {
        public string Id { get; set; }
        public string LeaderUid { get; set; }
        public List<string> MemberUids { get; } = new();
    }

    public class PartyInvite
    {
        public string Id { get; set; }
        public string FromUid { get; set; }
        public string ToUid { get; set; }
        public long ExpiresAtMs { get; set; }
    }

    public class HuyetDungeonRun
    {
        public string Id { get; set; }
        public long ExpiresAtMs { get; set; }
        public HashSet<string> Harvested { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> MemberUids { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public class PartyManager
    {
        private static PartyManager Instance;
        public static PartyManager Gi() => Instance ??= new PartyManager();

        private const int HUYET_DAILY_LIMIT = 5;
        private const long HUYET_DURATION_MS = 15L * 60L * 1000L;

        private static readonly HashSet<string> HuyetMaps = new(StringComparer.OrdinalIgnoreCase)
        {
            "rung_mang_xa", "mach_dat_dong", "dam_lay_boss"
        };

        private readonly ConcurrentDictionary<string, PartyGroup> _parties = new();
        private readonly ConcurrentDictionary<string, PartyInvite> _invites = new();
        private readonly ConcurrentDictionary<string, HuyetDungeonRun> _huyetRunsByUid = new();

        public PartyGroup GetPartyOf(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return null;
            foreach (var kv in _parties.Values)
            {
                lock (kv.MemberUids)
                {
                    if (kv.MemberUids.Contains(uid)) return kv;
                }
            }
            return null;
        }

        public void HandleParty(CharModel ch, JObject p)
        {
            if (ch == null || p == null) return;
            HandleParty(
                ch,
                p.Value<string>("act"),
                p.Value<string>("targetId"),
                p.Value<string>("memberId"),
                p.Value<string>("inviteId"),
                p.Value<string>("dungeonId"),
                p.Value<string>("propId")
            );
        }

        public void HandleParty(CharModel ch, string act, string targetId, string memberId, string inviteId,
            string dungeonId = null, string propId = null)
        {
            var session = ch.Player?.Session;
            if (session == null) return;

            switch (act)
            {
                case "invite":
                    var target = ClientManager.Gi().GetCharacter(targetId);
                    if (target == null || target.Uid == ch.Uid)
                    {
                        session.SendMessage(Service.Party(new { act = "deny", why = "Không tìm thấy đạo hữu này." }));
                        return;
                    }
                    var inv = new PartyInvite
                    {
                        Id = Guid.NewGuid().ToString("N").Substring(0, 10),
                        FromUid = ch.Uid,
                        ToUid = target.Uid,
                        ExpiresAtMs = ServerUtils.CurrentTimeMillis() + 45000
                    };
                    _invites[inv.Id] = inv;
                    session.SendMessage(Service.Party(new { act = "sent", name = target.Name }));
                    target.Player?.Session?.SendMessage(Service.Party(new
                    {
                        act = "invite",
                        inviteId = inv.Id,
                        fromId = ch.Uid,
                        name = ch.Name,
                        expiresAt = inv.ExpiresAtMs
                    }));
                    break;

                case "accept":
                    if (string.IsNullOrEmpty(inviteId) || !_invites.TryRemove(inviteId, out var accepted))
                    {
                        session.SendMessage(Service.Party(new { act = "deny", why = "Lời mời tổ đội đã hết hiệu lực." }));
                        return;
                    }
                    var host = ClientManager.Gi().GetCharacter(accepted.FromUid);
                    if (host == null)
                    {
                        session.SendMessage(Service.Party(new { act = "expired", why = "offline" }));
                        return;
                    }
                    PartyGroup grp;
                    if (string.IsNullOrEmpty(host.PartyId) || !_parties.TryGetValue(host.PartyId, out grp))
                    {
                        grp = new PartyGroup { Id = "pt_" + Guid.NewGuid().ToString("N").Substring(0, 8), LeaderUid = host.Uid };
                        grp.MemberUids.Add(host.Uid);
                        _parties[grp.Id] = grp;
                        host.PartyId = grp.Id;
                    }
                    lock (grp.MemberUids)
                    {
                        if (grp.MemberUids.Count >= 6)
                        {
                            session.SendMessage(Service.Party(new { act = "deny", why = "Tổ đội đã đủ 6 người." }));
                            return;
                        }
                        if (!grp.MemberUids.Contains(ch.Uid)) grp.MemberUids.Add(ch.Uid);
                    }
                    ch.PartyId = grp.Id;
                    BroadcastPartyState(grp);
                    BroadcastPartyEvent(grp, new { act = "joined", name = ch.Name });
                    break;

                case "decline":
                    if (!string.IsNullOrEmpty(inviteId) && _invites.TryRemove(inviteId, out var dec))
                    {
                        var inviter = ClientManager.Gi().GetCharacter(dec.FromUid);
                        inviter?.Player?.Session?.SendMessage(Service.Party(new { act = "declined", name = ch.Name }));
                    }
                    break;

                case "leave":
                    LeaveParty(ch, "left");
                    break;

                case "kick":
                    if (!string.IsNullOrEmpty(ch.PartyId) && _parties.TryGetValue(ch.PartyId, out var pg) && pg.LeaderUid == ch.Uid)
                    {
                        var kicked = ClientManager.Gi().GetCharacter(memberId);
                        if (kicked != null && kicked.PartyId == pg.Id && kicked.Uid != ch.Uid)
                        {
                            LeaveParty(kicked, "kicked");
                        }
                    }
                    break;

                case "promote":
                    if (!string.IsNullOrEmpty(ch.PartyId) && _parties.TryGetValue(ch.PartyId, out var pp) && pp.LeaderUid == ch.Uid)
                    {
                        lock (pp.MemberUids)
                        {
                            if (!string.IsNullOrEmpty(memberId) && pp.MemberUids.Contains(memberId))
                                pp.LeaderUid = memberId;
                        }
                        BroadcastPartyState(pp);
                    }
                    break;

                case "huyet_status":
                    SendHuyetState(ch);
                    break;

                case "enter_dungeon":
                    HandleEnterDungeon(ch, dungeonId);
                    break;

                case "huyet_harvest":
                    HandleHuyetHarvest(ch, propId);
                    break;

                case "leave_dungeon":
                    HandleLeaveDungeon(ch);
                    break;

                case "tuyen":
                    {
                        string dId = string.IsNullOrWhiteSpace(dungeonId) ? "rung_mang_xa" : dungeonId.Trim();
                        string dName = string.Equals(dId, "yen_lang_son", StringComparison.OrdinalIgnoreCase)
                            ? "Yên Lãng Sơn"
                            : string.Equals(dId, "hac_sat_giao", StringComparison.OrdinalIgnoreCase)
                                ? "Hắc Sát Giáo"
                                : "Huyết Xích Cấm Địa";
                        ClientManager.Gi().SendMessageCharacter(Service.Toast($"[Chiêu Mộ] {ch.Name} đang chiêu mộ tổ đội vào {dName} tại Miếu Hoang!"));
                        session.SendMessage(Service.Party(new { act = "notice", text = $"Đã đăng chiêu mộ tổ đội {dName}!" }));
                        break;
                    }
            }
        }

        private static string TodayVn() => DateTime.UtcNow.AddHours(7).ToString("yyyy-MM-dd");

        private static int GetHuyetUsedToday(CharModel ch)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            string today = TodayVn();
            if (!string.Equals(flags.Value<string>("huyet_ngay"), today, StringComparison.Ordinal))
                return 0;
            return Math.Max(0, flags.Value<int?>("huyet_luot") ?? 0);
        }

        private static void IncrementHuyetUsedToday(CharModel ch)
        {
            var flags = ItemHandler.EnsureObj(ch.SaveData, "flags");
            string today = TodayVn();
            int used = GetHuyetUsedToday(ch);
            flags["huyet_ngay"] = today;
            flags["huyet_luot"] = used + 1;
            ch.Dirty = true;
        }

        public void SendHuyetState(CharModel ch)
        {
            if (ch == null) return;
            long now = ServerUtils.CurrentTimeMillis();
            long expiresAt = 0;
            string[] harvested = Array.Empty<string>();

            if (_huyetRunsByUid.TryGetValue(ch.Uid, out var run))
            {
                if (run.ExpiresAtMs > now)
                {
                    expiresAt = run.ExpiresAtMs;
                    lock (run.Harvested) harvested = run.Harvested.ToArray();
                }
                else
                {
                    _huyetRunsByUid.TryRemove(ch.Uid, out _);
                }
            }

            ch.Player?.Session?.SendMessage(Service.Party(new
            {
                act = "huyet_state",
                used = GetHuyetUsedToday(ch),
                expiresAt,
                serverNow = now,
                harvested
            }));
        }

        private void HandleEnterDungeon(CharModel ch, string dungeonId)
        {
            var session = ch.Player?.Session;
            if (session == null) return;

            string rawId = (dungeonId ?? "").Trim();
            if (string.Equals(rawId, "yen_lang_son", StringComparison.OrdinalIgnoreCase))
            {
                PartyGroup ylParty = null;
                if (!string.IsNullOrEmpty(ch.PartyId))
                    _parties.TryGetValue(ch.PartyId, out ylParty);
                Handlers.Character.YenLangHandler.HandleEnter(ch, ylParty);
                if (ylParty != null) BroadcastPartyState(ylParty);
                return;
            }

            string targetMap = string.IsNullOrWhiteSpace(rawId) ? "rung_mang_xa" : rawId;
            if (!string.Equals(targetMap, "rung_mang_xa", StringComparison.OrdinalIgnoreCase))
                targetMap = "rung_mang_xa";

            bool isAdmin = ch.Player?.IsAdmin == true;
            if (!isAdmin && !string.Equals(ch.MapId, "mieu_hoang", StringComparison.OrdinalIgnoreCase))
            {
                session.SendMessage(Service.Party(new { act = "deny", why = "Hãy đứng tại Miếu Hoang gặp Nữ Tu Trông Miếu để mở Huyết Xích Cấm Địa." }));
                return;
            }

            var entrants = new List<CharModel> { ch };
            if (!string.IsNullOrEmpty(ch.PartyId) && _parties.TryGetValue(ch.PartyId, out var grp))
            {
                if (grp.LeaderUid != ch.Uid)
                {
                    session.SendMessage(Service.Party(new { act = "deny", why = "Chỉ đội trưởng mới có thể mở Huyết Xích Cấm Địa cho tổ đội." }));
                    return;
                }
                string[] uids;
                lock (grp.MemberUids) uids = grp.MemberUids.ToArray();
                foreach (var uid in uids)
                {
                    if (uid == ch.Uid) continue;
                    var member = ClientManager.Gi().GetCharacter(uid);
                    if (member != null && string.Equals(member.MapId, "mieu_hoang", StringComparison.OrdinalIgnoreCase))
                        entrants.Add(member);
                }
            }

            if (!isAdmin && GetHuyetUsedToday(ch) >= HUYET_DAILY_LIMIT)
            {
                session.SendMessage(Service.Party(new { act = "deny", why = $"Hôm nay đạo hữu đã dùng hết {HUYET_DAILY_LIMIT}/{HUYET_DAILY_LIMIT} lượt Huyết Xích Cấm Địa." }));
                return;
            }

            long now = ServerUtils.CurrentTimeMillis();
            var run = new HuyetDungeonRun
            {
                Id = "hx_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                ExpiresAtMs = now + HUYET_DURATION_MS
            };

            var dstMap = MapManager.Gi().GetMap(targetMap);
            int sharedZoneId = dstMap?.GetBestZone()?.Id ?? 1;

            foreach (var m in entrants)
            {
                bool mAdmin = m.Player?.IsAdmin == true;
                if (!mAdmin && GetHuyetUsedToday(m) >= HUYET_DAILY_LIMIT) continue;

                IncrementHuyetUsedToday(m);
                lock (run.MemberUids) run.MemberUids.Add(m.Uid);
                _huyetRunsByUid[m.Uid] = run;
                CharacterDB.Update(m);
                MapManager.Gi().JoinMap(m, targetMap, sharedZoneId);
                SendHuyetState(m);
                m.CharacterHandler?.SendMessage(Service.Toast("Đã tiến vào Huyết Xích Cấm Địa — Rừng Mãng Xà (15 phút)!"));
            }
        }

        private static string ResolveHuyetHarvestItem(string propId)
        {
            if (string.IsNullOrWhiteSpace(propId)) return null;
            var id = propId.Trim().ToLowerInvariant();
            if (id.StartsWith("bich_chop") || id.Contains("bich_ngoc") || id.Contains("co_bich_moc")) return "co_bich_moc";
            if (id.StartsWith("ore_") || id.Contains("tran_than_thach")) return "tran_than_thach";
            if (id.StartsWith("fruit_") || id.Contains("dia_linh_qua")) return "dia_linh_qua";
            if (id.StartsWith("tct_") || id.Contains("truc_co_thao")) return "truc_co_thao";
            if (id.StartsWith("phong_thao") || id.Contains("phong_linh_thao")) return "phong_linh_thao";
            return null;
        }

        private void HandleHuyetHarvest(CharModel ch, string propId)
        {
            var session = ch.Player?.Session;
            if (session == null) return;

            if (Handlers.Character.YenLangHandler.IsYenLangMap(ch.MapId))
            {
                Handlers.Character.YenLangHandler.HandleHarvest(ch, propId);
                return;
            }

            if (!HuyetMaps.Contains(ch.MapId ?? ""))
            {
                session.SendMessage(Service.Party(new { act = "huyet_thu_huy", why = "Chỉ có thể thu hoạch trong Huyết Xích Cấm Địa." }));
                return;
            }

            string itemId = ResolveHuyetHarvestItem(propId);
            if (string.IsNullOrEmpty(itemId))
            {
                session.SendMessage(Service.Party(new { act = "huyet_thu_huy", why = "Không thể thu hoạch khóm linh thảo này." }));
                return;
            }

            long now = ServerUtils.CurrentTimeMillis();
            if (!_huyetRunsByUid.TryGetValue(ch.Uid, out var run) || run.ExpiresAtMs <= now)
            {
                run = new HuyetDungeonRun
                {
                    Id = "hx_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                    ExpiresAtMs = now + HUYET_DURATION_MS
                };
                run.MemberUids.Add(ch.Uid);
                _huyetRunsByUid[ch.Uid] = run;
            }

            string key = $"{ch.MapId}:{propId.Trim()}";
            lock (run.Harvested)
            {
                if (run.Harvested.Contains(key))
                {
                    session.SendMessage(Service.Party(new { act = "huyet_thu_huy", why = "Linh thảo này đã được thu hoạch rồi." }));
                    return;
                }
                if (!ItemHandler.AddBagItem(ch, itemId, 1))
                {
                    session.SendMessage(Service.Party(new { act = "huyet_thu_huy", why = "Túi đồ đã đầy." }));
                    return;
                }
                run.Harvested.Add(key);
            }

            ch.Dirty = true;
            CharacterDB.Update(ch);
            ch.CharacterHandler?.PushState("huyet_harvest", "huyet_harvest");

            string[] uids;
            lock (run.MemberUids) uids = run.MemberUids.ToArray();
            foreach (var uid in uids)
            {
                var m = ClientManager.Gi().GetCharacter(uid);
                if (m != null) SendHuyetState(m);
            }
        }

        private void HandleLeaveDungeon(CharModel ch)
        {
            if (ch == null) return;
            if (Handlers.Character.YenLangHandler.IsYenLangMap(ch.MapId))
            {
                Handlers.Character.YenLangHandler.HandleLeave(ch);
                return;
            }
            if (_huyetRunsByUid.TryRemove(ch.Uid, out var run))
            {
                lock (run.MemberUids) run.MemberUids.Remove(ch.Uid);
            }
            SendHuyetState(ch);
            if (HuyetMaps.Contains(ch.MapId ?? ""))
            {
                MapManager.Gi().JoinMap(ch, "mieu_hoang", 0);
            }
        }

        public void BroadcastPartyChat(CharModel ch, string text)
        {
            if (string.IsNullOrEmpty(ch.PartyId) || !_parties.TryGetValue(ch.PartyId, out var grp)) return;
            BroadcastPartyEvent(grp, new { act = "chat", id = ch.Uid, name = ch.Name, text });
        }

        public void OnDisconnect(CharModel ch)
        {
            if (ch != null && _huyetRunsByUid.TryRemove(ch.Uid, out var run))
            {
                lock (run.MemberUids) run.MemberUids.Remove(ch.Uid);
            }
            LeaveParty(ch, "offline");
        }

        public void LeaveParty(CharModel ch, string why)
        {
            if (string.IsNullOrEmpty(ch.PartyId) || !_parties.TryGetValue(ch.PartyId, out var grp))
            {
                ch.PartyId = null;
                return;
            }
            ch.PartyId = null;
            ch.Player?.Session?.SendMessage(Service.Party(new { act = "clear", why }));
            lock (grp.MemberUids)
            {
                grp.MemberUids.Remove(ch.Uid);
                if (grp.MemberUids.Count <= 1)
                {
                    foreach (var uid in grp.MemberUids.ToArray())
                    {
                        var last = ClientManager.Gi().GetCharacter(uid);
                        if (last != null)
                        {
                            last.PartyId = null;
                            last.Player?.Session?.SendMessage(Service.Party(new { act = "clear", why = "solo_end" }));
                        }
                    }
                    grp.MemberUids.Clear();
                    _parties.TryRemove(grp.Id, out _);
                    return;
                }
                if (grp.LeaderUid == ch.Uid) grp.LeaderUid = grp.MemberUids[0];
            }
            BroadcastPartyState(grp);
        }

        private void BroadcastPartyState(PartyGroup grp)
        {
            List<object> members;
            lock (grp.MemberUids)
            {
                members = grp.MemberUids.Select(uid =>
                {
                    var m = ClientManager.Gi().GetCharacter(uid);
                    return (object)new
                    {
                        id = uid,
                        name = m?.Name ?? "Đạo hữu",
                        realm = m?.RealmId ?? "pham_nhan",
                        mapId = m?.MapId ?? "tan_vien",
                        hp = m != null && m.HpMax > 0 ? (int)Math.Round(100.0 * m.Hp / m.HpMax) : 100,
                        leader = uid == grp.LeaderUid
                    };
                }).ToList();
            }
            string activeRunId = Handlers.Character.YenLangHandler.GetActiveRunIdForParty(grp.Id, grp.LeaderUid);
            BroadcastPartyEvent(grp, new { act = "state", id = grp.Id, partyId = grp.Id, leader = grp.LeaderUid, leaderId = grp.LeaderUid, activeRunId, members });
        }

        private void BroadcastPartyEvent(PartyGroup grp, object payload)
        {
            var msg = Service.Party(payload);
            string[] uids;
            lock (grp.MemberUids) uids = grp.MemberUids.ToArray();
            foreach (var uid in uids)
            {
                ClientManager.Gi().GetCharacter(uid)?.Player?.Session?.SendMessage(msg);
            }
        }
    }
}
