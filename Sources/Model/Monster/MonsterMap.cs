using System;
using TuTien2D_Server.Model.Data;

namespace TuTien2D_Server.Model.Monster
{
    /// <summary>
    /// Thực thể quái trên bản đồ (giống MonsterMap.cs trong KHACHHANGVIP).
    /// </summary>
    public class MonsterMap
    {
        public string Id { get; set; }
        public string Type { get; set; }
        public EnemyTemplate Template { get; set; }

        public double HomeX { get; set; }
        public double HomeY { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double TargetX { get; set; }
        public double TargetY { get; set; }
        public int Dir { get; set; } = 1;
        public string State { get; set; } = "idle";

        public int Hp { get; set; }
        public int HpMax { get; set; }
        public bool Dead { get; set; }
        public long RespawnAtMs { get; set; }
        public long NextMoveAtMs { get; set; }
        public long LastHitAtMs { get; set; }
        public bool AttackTelegraph { get; set; }
        public long AttackTelegraphUntilMs { get; set; }
        public string AggroUid { get; set; }
        public int AtkVariant { get; set; }

        // Native Boss & Monster Skill Runtime State (khớp 100% gói `snap` của client Ce())
        public int PounceSeq { get; set; }
        public long PounceWindEndMs { get; set; }
        public int PounceX { get; set; }
        public int PounceY { get; set; }
        public long PounceCooldownUntilMs { get; set; }
        public double PounceRadius { get; set; } = 46;

        public int BaoKichSeq { get; set; }
        public long BaoKichCooldownUntilMs { get; set; }

        public int NovaSeq { get; set; }
        public long NovaWindEndMs { get; set; }
        public int NovaX { get; set; }
        public int NovaY { get; set; }
        public long NovaCooldownUntilMs { get; set; }
        public double NovaRadius { get; set; } = 72;

        public int TcSeq { get; set; }
        public long TcWindEndMs { get; set; }
        public int TcX { get; set; }
        public int TcY { get; set; }
        public long TcCooldownUntilMs { get; set; }
        public double TcRadius { get; set; } = 160;
        public string TcType { get; set; } // "vo_cao" | "mua_lua"

        // BossTactics (Xích Mãng Vương, Thạch Mạch Vương, U Minh Cự Mãng)
        public int CtMove { get; set; } // 1 or 2
        public long CtWindEndMs { get; set; }
        public long CtRecoverEndMs { get; set; }
        public int CtX { get; set; }
        public int CtY { get; set; }
        public int CtAngleMrad { get; set; }
        public long CtCooldownUntilMs { get; set; }

        // Timed Boss / Mob Special Skills (Lưu Tinh, Phún Tơ, Phun Băng, Phun Độc, Signature VFX)
        public long LuuTinhCooldownUntilMs { get; set; }
        public int LuuTinhWavesLeft { get; set; }
        public long LuuTinhNextWaveMs { get; set; }
        public long SpecialCooldownUntilMs { get; set; }
        public int SpecialSkillCursor { get; set; }
        public long NextAnySkillAtMs { get; set; }
        public long ActiveSkillEndMs { get; set; }
        public long NextHopAtMs { get; set; }
        public int LastPoseIdx { get; set; }
        public string LastSkillKey { get; set; }
        public System.Collections.Generic.Dictionary<string, long> SkillCooldowns { get; } = new();
        public System.Collections.Generic.HashSet<string> Damagers { get; } = new(StringComparer.Ordinal);
        public bool EnragedTriggered { get; set; }
        public long PoisonCooldownUntilMs { get; set; }
        public long IceBreathCooldownUntilMs { get; set; }
        public int IceBreathSeq { get; set; }

        // Tam Lộ Tranh Phong (5v5 MOBA) optional metadata
        public int? TamLoTeam { get; set; } // 0 = Thanh Long, 1 = Xích Phụng, 2 = Neutral
        public int TamLoAttackSeq { get; set; }
        public int TamLoAttackX { get; set; }
        public int TamLoAttackY { get; set; }
        public bool TamLoInvuln { get; set; }
        public int TamLoLane { get; set; } = -1;
        public int TamLoWaypoint { get; set; }
        public string TamLoRole { get; set; } // "tru", "nha", "linh", "rong", "baron", "rung"

        // Vận Tiêu (Escort Cart) metadata
        public bool IsEscortCart { get; set; }
        public string EscortOwnerUid { get; set; }

        // Quái Biến Dị (vd: Xuyên Sơn Giáp · Biến Dị, Thạch Quy · Biến Dị)
        public bool BienDi { get; set; }
        public bool PendingBienDi { get; set; }

        public void ResetSkillState()
        {
            AttackTelegraph = false;
            AttackTelegraphUntilMs = 0;
            PounceWindEndMs = 0;
            NovaWindEndMs = 0;
            TcWindEndMs = 0;
            CtMove = 0;
            CtWindEndMs = 0;
            CtRecoverEndMs = 0;
            LuuTinhWavesLeft = 0;
            SpecialSkillCursor = 0;
            NextAnySkillAtMs = 0;
            ActiveSkillEndMs = 0;
            NextHopAtMs = 0;
            LastPoseIdx = 0;
            LastSkillKey = null;
            SkillCooldowns.Clear();
            Damagers.Clear();
            EnragedTriggered = false;
        }

        public object ToSnapObject()
        {
            if (TamLoTeam.HasValue)
            {
                return new
                {
                    id = Id,
                    t = Type,
                    x = (int)Math.Round(X),
                    y = (int)Math.Round(Y),
                    dir = Dir < 0 ? -1 : 1,
                    st = Dead ? "dead" : State,
                    tg = (!Dead && AttackTelegraph) ? 1 : 0,
                    hp = Math.Max(0, Hp),
                    hm = HpMax,
                    d = Dead ? 1 : 0,
                    tm = TamLoTeam.Value,
                    @as = TamLoAttackSeq,
                    ax = TamLoAttackX,
                    ay = TamLoAttackY,
                    kh = TamLoInvuln ? 1 : 0
                };
            }

            long now = TuTien2D_Server.Application.IO.ServerUtils.CurrentTimeMillis();
            bool hasBossState = !Dead && (
                TuTien2D_Server.Application.Handlers.Monster.BossSkillEngine.IsTrueBoss(Type) ||
                PounceSeq > 0 || PounceWindEndMs > now ||
                NovaSeq > 0 || NovaWindEndMs > now ||
                TcSeq > 0 || TcWindEndMs > now ||
                BaoKichSeq > 0 ||
                CtWindEndMs > now || CtRecoverEndMs > now ||
                AtkVariant > 0);

            if (!hasBossState)
            {
                return new
                {
                    id = Id,
                    t = Type,
                    x = Math.Round(X, 1),
                    y = Math.Round(Y, 1),
                    dir = Dir < 0 ? -1 : 1,
                    st = Dead ? "dead" : State,
                    tg = (!Dead && AttackTelegraph) ? 1 : 0,
                    hp = Math.Max(0, Hp),
                    hm = HpMax,
                    d = Dead ? 1 : 0,
                    bd = BienDi ? 1 : 0
                };
            }

            var d = new System.Collections.Generic.Dictionary<string, object>(24)
            {
                ["id"] = Id,
                ["t"] = Type,
                ["x"] = Math.Round(X, 1),
                ["y"] = Math.Round(Y, 1),
                ["dir"] = Dir < 0 ? -1 : 1,
                ["st"] = Dead ? "dead" : State,
                ["tg"] = (!Dead && AttackTelegraph) ? 1 : 0,
                ["hp"] = Math.Max(0, Hp),
                ["hm"] = HpMax,
                ["d"] = Dead ? 1 : 0,
                ["bd"] = BienDi ? 1 : 0,
                ["av"] = AtkVariant
            };

            if (PounceSeq > 0 || PounceWindEndMs > now)
            {
                d["js"] = PounceSeq;
                d["jw"] = PounceWindEndMs > now ? (int)Math.Ceiling((PounceWindEndMs - now) / 10.0) : 0;
                d["jx"] = PounceX;
                d["jy"] = PounceY;
            }
            if (NovaSeq > 0 || NovaWindEndMs > now)
            {
                d["ns"] = NovaSeq;
                d["nw"] = NovaWindEndMs > now ? (int)Math.Ceiling((NovaWindEndMs - now) / 10.0) : 0;
                d["nx"] = NovaX;
                d["ny"] = NovaY;
            }
            if (TcSeq > 0 || TcWindEndMs > now)
            {
                d["hs"] = TcSeq;
                d["hw"] = TcWindEndMs > now ? (int)Math.Ceiling((TcWindEndMs - now) / 10.0) : 0;
                d["hx"] = TcX;
                d["hy"] = TcY;
            }
            if (BaoKichSeq > 0)
            {
                d["bs"] = BaoKichSeq;
            }
            if (CtWindEndMs > now && CtMove > 0)
            {
                d["ct"] = CtMove;
                d["cw"] = (int)Math.Ceiling((CtWindEndMs - now) / 10.0);
                d["cx"] = CtX;
                d["cy"] = CtY;
                d["ca"] = CtAngleMrad;
            }
            else if (CtRecoverEndMs > now)
            {
                d["cr"] = (int)Math.Ceiling((CtRecoverEndMs - now) / 10.0);
            }

            return d;
        }
    }
}
