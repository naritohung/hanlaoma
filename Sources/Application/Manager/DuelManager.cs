using System;
using System.Collections.Concurrent;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Manager
{
    public class DuelInvite
    {
        public string FromUid { get; set; }
        public string ToUid { get; set; }
        public long ExpiresAtMs { get; set; }
    }

    public class DuelMatch
    {
        public string Id { get; set; }
        public string UidA { get; set; }
        public string UidB { get; set; }
        public int DamageA { get; set; }
        public int DamageB { get; set; }
        public long EndsAtMs { get; set; }
    }

    /// <summary>
    /// Quản lý tỉ thí PvP 90 giây hoàn toàn phía Server (chống gian lận tỉ số).
    /// </summary>
    public class DuelManager
    {
        private static DuelManager Instance;
        public static DuelManager Gi() => Instance ??= new DuelManager();

        private readonly ConcurrentDictionary<string, DuelInvite> _invites = new();
        private readonly ConcurrentDictionary<string, DuelMatch> _activeByUid = new();

        public bool IsInDuel(string uid) => !string.IsNullOrEmpty(uid) && _activeByUid.ContainsKey(uid);

        public bool AreInSameDuel(string uidA, string uidB)
        {
            return _activeByUid.TryGetValue(uidA, out var m) && (m.UidA == uidB || m.UidB == uidB);
        }

        public void HandleDuel(CharModel ch, string act, string targetId)
        {
            var session = ch.Player?.Session;
            if (session == null) return;
            long now = ServerUtils.CurrentTimeMillis();

            switch (act)
            {
                case "invite":
                    if (_activeByUid.ContainsKey(ch.Uid))
                    {
                        session.SendMessage(Service.Duel(new { act = "deny", why = "Ngươi đang trong trận tỉ thí." }));
                        return;
                    }
                    var foe = ClientManager.Gi().GetCharacter(targetId);
                    if (foe == null || foe.Uid == ch.Uid || foe.Zone != ch.Zone)
                    {
                        session.SendMessage(Service.Duel(new { act = "deny", why = "Đối thủ không ở gần đây." }));
                        return;
                    }
                    if (_activeByUid.ContainsKey(foe.Uid))
                    {
                        session.SendMessage(Service.Duel(new { act = "deny", why = "Đối thủ đang tỉ thí với người khác." }));
                        return;
                    }
                    var inv = new DuelInvite { FromUid = ch.Uid, ToUid = foe.Uid, ExpiresAtMs = now + 30000 };
                    _invites[$"{ch.Uid}->{foe.Uid}"] = inv;
                    session.SendMessage(Service.Duel(new { act = "sent", id = foe.Uid, name = foe.Name }));
                    foe.Player?.Session?.SendMessage(Service.Duel(new
                    {
                        act = "invite",
                        id = ch.Uid,
                        name = ch.Name,
                        expiresAt = inv.ExpiresAtMs
                    }));
                    break;

                case "accept":
                    var key = $"{targetId}->{ch.Uid}";
                    if (!_invites.TryRemove(key, out var accepted) || accepted.ExpiresAtMs < now)
                    {
                        session.SendMessage(Service.Duel(new { act = "expired", id = targetId }));
                        return;
                    }
                    var challenger = ClientManager.Gi().GetCharacter(accepted.FromUid);
                    if (challenger == null || challenger.Zone != ch.Zone)
                    {
                        session.SendMessage(Service.Duel(new { act = "deny", why = "Đối thủ đã rời đi." }));
                        return;
                    }
                    var match = new DuelMatch
                    {
                        Id = "duel_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                        UidA = challenger.Uid,
                        UidB = ch.Uid,
                        EndsAtMs = now + 90_000
                    };
                    _activeByUid[challenger.Uid] = match;
                    _activeByUid[ch.Uid] = match;

                    challenger.Player?.Session?.SendMessage(Service.Duel(new { act = "start", id = ch.Uid, name = ch.Name, damage = 0, foeDamage = 0, endsAt = match.EndsAtMs }));
                    session.SendMessage(Service.Duel(new { act = "start", id = challenger.Uid, name = challenger.Name, damage = 0, foeDamage = 0, endsAt = match.EndsAtMs }));
                    break;

                case "decline":
                    if (_invites.TryRemove($"{targetId}->{ch.Uid}", out _))
                    {
                        var sender = ClientManager.Gi().GetCharacter(targetId);
                        sender?.Player?.Session?.SendMessage(Service.Duel(new { act = "declined", id = ch.Uid, name = ch.Name }));
                    }
                    break;
            }
        }

        public void RecordDuelDamage(CharModel attacker, CharModel victim, int dmg)
        {
            if (!_activeByUid.TryGetValue(attacker.Uid, out var m)) return;
            if (m.UidA != victim.Uid && m.UidB != victim.Uid) return;

            lock (m)
            {
                if (m.UidA == attacker.Uid) m.DamageA += dmg;
                else m.DamageB += dmg;
            }
            var a = ClientManager.Gi().GetCharacter(m.UidA);
            var b = ClientManager.Gi().GetCharacter(m.UidB);
            a?.Player?.Session?.SendMessage(Service.Duel(new { act = "progress", damage = m.DamageA, foeDamage = m.DamageB }));
            b?.Player?.Session?.SendMessage(Service.Duel(new { act = "progress", damage = m.DamageB, foeDamage = m.DamageA }));
        }

        public void OnKnockDown(CharModel loser)
        {
            if (!_activeByUid.TryGetValue(loser.Uid, out var m)) return;
            var winnerUid = m.UidA == loser.Uid ? m.UidB : m.UidA;
            FinishMatch(m, winnerUid, "trọng thương");
        }

        public void OnLeaveMapOrDisconnect(CharModel leaver, string reason)
        {
            if (!_activeByUid.TryGetValue(leaver.Uid, out var m)) return;
            var winnerUid = m.UidA == leaver.Uid ? m.UidB : m.UidA;
            FinishMatch(m, winnerUid, reason);
        }

        public void Tick(long nowMs)
        {
            foreach (var kv in _activeByUid)
            {
                var m = kv.Value;
                if (nowMs >= m.EndsAtMs)
                {
                    string winner = m.DamageA >= m.DamageB ? m.UidA : m.UidB;
                    FinishMatch(m, winner, "hết giờ");
                }
            }
        }

        private void FinishMatch(DuelMatch m, string winnerUid, string why)
        {
            if (!_activeByUid.TryRemove(m.UidA, out _)) return;
            _activeByUid.TryRemove(m.UidB, out _);

            var a = ClientManager.Gi().GetCharacter(m.UidA);
            var b = ClientManager.Gi().GetCharacter(m.UidB);
            a?.Player?.Session?.SendMessage(Service.Duel(new { act = "end", won = winnerUid == m.UidA, damage = m.DamageA, foeDamage = m.DamageB, why }));
            b?.Player?.Session?.SendMessage(Service.Duel(new { act = "end", won = winnerUid == m.UidB, damage = m.DamageB, foeDamage = m.DamageA, why }));
        }
    }
}
