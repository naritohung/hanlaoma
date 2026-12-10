using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using TuTien2D_Server.Application.Handlers.Skill;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Model.Map;
using TuTien2D_Server.Model.Monster;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Điều khiển bầy 1–5 linh vật tấn công tự động cho cả 8 Tín Vật Phái khi bật chế độ Tự Động (Auto):
    /// - Quỷ Tu (`ma`, `hon_phien` -> `am_hon`):        Âm Hồn xanh ngọc ma mị (mặc định)
    /// - Kiếm Tu (`chinh`, `kiem_hap` -> `kiem_linh`):  Kiếm Linh phi kiếm xanh (`k = 1`)
    /// - Thể Tu (`the`, `thiet_hoan` -> `quyen_anh`):   Quyền Ảnh nắm đấm kim quang (`q = 1`)
    /// - Mị Tu (`hop`, `hong_loan_ket` -> `mi_diep`):   Mị Điệp bướm hồng phấn hoa (`d = 1`)
    /// - Nho Tu (`nho`, `van_khuc_thu` -> `mac_tu`):    Mặc Tự chữ thư pháp mực xanh (`v = 1`)
    /// - Huyết Tu (`huyet`, `huyet_phach_chau` -> `huyet_hon`): Huyết Hồn huyết ảnh đỏ (`h = 1`)
    /// - Độc Tu (`doc`, `van_doc_ho_lo` -> `thuc_kim_trung`):   Thực Kim Trùng cổ trùng (`t = 1`)
    /// - Thiền Tu (`thien`, `bo_de_niem_chau` -> `bo_de_diep`): Bồ Đề Diệp lá vàng kim (`b = 1`)
    ///
    /// Chuẩn công thức gốc: 5 giây/nhát mỗi con (không tốn Linh Lực), sát thương 1.5 × Công lên quái/nhân bản
    /// và 0.75 × Công lên người chơi PvP, kèm hiệu ứng Đạo Tính riêng của từng phái.
    /// </summary>
    public static class HonBayHandler
    {
        private const double ATTACK_RANGE = 265.0;
        private const double PVE_DMG_MULT = 1.5;
        private const double PVP_DMG_MULT = 0.75;

        private sealed class SwarmState
        {
            public int AttackSeq;
            public long NextStrikeAtMs;
            public string LastTargetId;
            public int LastTargetIsChar;
            public string LastDaoKey;
            public int LastCount;
        }

        private static readonly ConcurrentDictionary<string, SwarmState> _states = new();

        public static void OnToggleAuto(CharModel ch)
        {
            if (ch == null) return;
            if (!ch.AutoOn)
            {
                _states.TryRemove(ch.Uid, out _);
                if (ch.Zone != null)
                    BroadcastZoneSwarm(ch.Zone);
            }
            else
            {
                var st = _states.GetOrAdd(ch.Uid, _ => new SwarmState());
                st.NextStrikeAtMs = Math.Min(st.NextStrikeAtMs, ServerUtils.CurrentTimeMillis() + 350);
            }
        }

        public static void OnLeaveOrDisconnect(CharModel ch)
        {
            if (ch == null) return;
            _states.TryRemove(ch.Uid, out _);
        }

        public static void TickZone(Zone zone, long nowMs)
        {
            if (zone == null || zone.Characters.IsEmpty) return;

            bool anyStrike = false;
            var players = zone.Characters.Values.ToArray();

            for (int i = 0; i < players.Length; i++)
            {
                var ch = players[i];
                if (ch == null || ch.Downed || ch.Hp <= 0 || !ch.AutoOn)
                    continue;

                var (daoKey, bayCount) = FeatureHandler.GetDaoKeyAndBayCount(ch);
                if (string.IsNullOrEmpty(daoKey) || bayCount <= 0)
                    continue;

                var st = _states.GetOrAdd(ch.Uid, _ => new SwarmState());
                st.LastDaoKey = daoKey;
                st.LastCount = bayCount;

                if (nowMs < st.NextStrikeAtMs)
                    continue;

                // 5 giây/nhát mỗi con -> n con đánh xen kẽ mỗi (5000 / n) ms
                long intervalMs = Math.Max(850L, 5000L / bayCount);

                if (TryStrikeTarget(ch, zone, daoKey, bayCount, nowMs, out string targetId, out int targetIsChar))
                {
                    st.AttackSeq++;
                    st.LastTargetId = targetId;
                    st.LastTargetIsChar = targetIsChar;
                    st.NextStrikeAtMs = nowMs + intervalMs;
                    anyStrike = true;
                }
                else
                {
                    st.NextStrikeAtMs = nowMs + 600L;
                }
            }

            if (anyStrike)
            {
                BroadcastZoneSwarm(zone);
            }
        }

        private static bool TryStrikeTarget(
            CharModel ch, Zone zone, string daoKey, int bayCount, long nowMs,
            out string targetId, out int targetIsChar)
        {
            targetId = null;
            targetIsChar = 0;

            int baseAtk = Math.Max(8, ch.GetAttackPower());
            double daoDmgMul = daoKey switch
            {
                "chinh" => 1.10, // Kiếm Tâm +10% sát thương
                "doc"   => 1.05, // Hủ Kim +5% sát thương độc
                "hop"   => 1.05, // Mị Tâm +5% sát thương mê hoặc
                _       => 1.00
            };

            // 1. Ưu tiên nhân bản đấu đài (Tâm Ma / Chiến Bảng / Đại Phu / Đại Hội Tu Tiên)
            var clone = TamKiepHandler.GetActiveCloneFor(ch)
                        ?? ChienBangHandler.GetActiveCloneFor(ch)
                        ?? DaiPhuDuelHandler.GetActiveCloneFor(ch)
                        ?? TournamentHandler.GetActiveCloneFor(ch);
            if (clone != null && !clone.Downed && Dist(ch.X, ch.Y, clone.X, clone.Y) <= ATTACK_RANGE)
            {
                int dmg = Math.Max(1, (int)Math.Round(baseAtk * PVE_DMG_MULT * daoDmgMul));
                if (TamKiepHandler.GetActiveCloneFor(ch) != null)
                    TamKiepHandler.ApplyDamageToClone(ch, dmg);
                else if (ChienBangHandler.GetActiveCloneFor(ch) != null)
                    ChienBangHandler.ApplyDamageToClone(ch, dmg);
                else if (DaiPhuDuelHandler.GetActiveCloneFor(ch) != null)
                    DaiPhuDuelHandler.ApplyDamageToClone(ch, dmg);
                else
                    TournamentHandler.ApplyDamageToClone(ch, dmg);

                ApplySectSwarmLifesteal(ch, daoKey, dmg, isPvp: false);
                targetId = clone.Uid;
                targetIsChar = 1;
                return true;
            }

            // 2. Đối thủ người chơi (Duel hoặc Đồ Sát hợp lệ)
            CharModel bestFoe = null;
            double bestFoeDist = double.MaxValue;
            foreach (var other in zone.Characters.Values)
            {
                if (other == null || other.Uid == ch.Uid || other.Downed || other.Hp <= 0) continue;
                if (!SkillHandler.CanAttackPlayer(ch, other, nowMs)) continue;
                double d = Dist(ch.X, ch.Y, other.X, other.Y);
                if (d <= ATTACK_RANGE && d < bestFoeDist)
                {
                    bestFoeDist = d;
                    bestFoe = other;
                }
            }
            if (bestFoe != null)
            {
                double pvpMul = daoKey == "ma" ? 1.15 : daoDmgMul;
                int dmg = Math.Max(1, (int)Math.Round(baseAtk * PVP_DMG_MULT * pvpMul));
                SkillHandler.ApplyPvpDamage(ch, bestFoe, dmg);
                ApplySectSwarmLifesteal(ch, daoKey, dmg, isPvp: true);
                targetId = bestFoe.Uid;
                targetIsChar = 1;
                return true;
            }

            // 3. Quái gần nhất còn sống trong tầm 265px
            var mobs = zone.MonsterHandler.FindMonstersInRange(ch.X, ch.Y, ATTACK_RANGE);
            MonsterMap bestMob = null;
            double bestMobDist = double.MaxValue;
            for (int i = 0; i < mobs.Count; i++)
            {
                var m = mobs[i];
                if (m == null || m.Dead) continue;
                double d = Dist(ch.X, ch.Y, m.X, m.Y);
                if (d < bestMobDist)
                {
                    bestMobDist = d;
                    bestMob = m;
                }
            }
            if (bestMob != null)
            {
                int dmg = Math.Max(1, (int)Math.Round(baseAtk * PVE_DMG_MULT * daoDmgMul));
                zone.MonsterHandler.DamageMonster(ch, bestMob, dmg);
                ApplySectSwarmLifesteal(ch, daoKey, dmg, isPvp: false);
                targetId = bestMob.Id;
                targetIsChar = 0;
                return true;
            }

            return false;
        }

        private static void ApplySectSwarmLifesteal(CharModel ch, string daoKey, int dmg, bool isPvp)
        {
            if (ch == null || ch.Downed || dmg <= 0) return;
            double rate = daoKey switch
            {
                "huyet" => 0.08,                  // Huyết Ma: hút 8% sát thương thành Khí Huyết
                "ma"    => isPvp ? 0.15 : 0.03,   // Phệ Hồn: hút 3% (15% PvP)
                _       => 0.0
            };
            if (rate <= 0) return;
            int heal = Math.Max(1, (int)Math.Round(dmg * rate));
            if (ch.Hp < ch.HpMax)
            {
                ch.Hp = Math.Min(ch.HpMax, ch.Hp + heal);
            }
        }

        private static void BroadcastZoneSwarm(Zone zone)
        {
            var entries = new List<object>();
            foreach (var ch in zone.Characters.Values)
            {
                if (ch == null || ch.Downed || !ch.AutoOn) continue;
                if (!_states.TryGetValue(ch.Uid, out var st) || st.LastCount <= 0 || string.IsNullOrEmpty(st.LastDaoKey))
                    continue;

                var item = new Dictionary<string, object>
                {
                    ["o"] = ch.Uid,
                    ["n"] = st.LastCount,
                    ["a"] = st.AttackSeq,
                    ["m"] = st.LastTargetId ?? "",
                    ["mc"] = st.LastTargetIsChar
                };

                // Gắn đúng cờ hiệu ứng thị giác trong AmHon.draw của client cho từng phái!
                switch (st.LastDaoKey)
                {
                    case "chinh": item["k"] = 1; break; // Kiếm Linh (Tụ Linh Kiếm Hạp)
                    case "the":   item["q"] = 1; break; // Quyền Ảnh (Trấn Thân Thiết Hoàn)
                    case "hop":   item["d"] = 1; break; // Mị Điệp (Hồng Loan Kết)
                    case "nho":   item["v"] = 1; break; // Mặc Tự (Văn Khúc Thư)
                    case "huyet": item["h"] = 1; break; // Huyết Hồn (Huyết Phách Châu)
                    case "doc":   item["t"] = 1; break; // Thực Kim Trùng (Vạn Độc Hồ Lô)
                    case "thien": item["b"] = 1; break; // Bồ Đề Diệp (Bồ Đề Niệm Châu)
                    // "ma" (Quỷ Phiên -> Âm Hồn): không cần cờ phụ, AmHon.draw vẽ mặc định Âm Hồn xanh ngọc ma mị
                }

                entries.Add(item);
            }

            zone.ZoneHandler.Broadcast(new Message("hon", new
            {
                act = "bay",
                l = Array.Empty<object>(),
                b = entries
            }));
        }

        private static double Dist(double x1, double y1, double x2, double y2)
        {
            double dx = x1 - x2;
            double dy = y1 - y2;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
