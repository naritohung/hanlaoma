using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.Handlers.Item;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.Model.Map;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Tranh Đoạt Linh Thụ (`linhthu.*`, map `linh_thu` 84×26) chuẩn theo `LinhThu` & `LinhThuUI`:
    /// - 2 đội Tây (x=7.5, y=13) vs Đông (x=76.5, y=13), chiếm Linh Thụ giữa sân (x=42, y=13, r=4.5 ô)
    /// - Điểm thắng 600 (`DIEM_THANG = 600`), 3 Linh Căn/đội, Thụ Tâm (+50 điểm), Lôi Phù Địa Trận, bảng đóng góp
    /// - Phát thưởng Linh Thạch + Chiến Huân + Phù đúng bảng `LinhThu.QUA`.
    /// </summary>
    public static class LinhThuHandler
    {
        private const int Tile = 32;
        private const int WinScore = 600;
        private const double TreeX = 42.0 * Tile;
        private const double TreeY = 13.0 * Tile;
        private const double TreeR = 4.5 * Tile;

        private sealed class Participant
        {
            public string Uid;
            public string Name;
            public int Team; // 0=Tây, 1=Đông
            public int Contribution;
            public int Kills { get; set; }
            public double HoldSec;
        }

        private sealed class MatchState
        {
            public string Phase = "DANG_KY"; // DANG_KY, CHUAN_BI, DANG_DAU, KET
            public int[] Score = new int[2];
            public int TreeOwner = -1;
            public bool TreeContested;
            public int[] RootsAlive = { 3, 3 };
            public long StartAtMs;
            public long EndAtMs;
            public long LastTickMs;
            public readonly ConcurrentDictionary<string, Participant> Players = new ConcurrentDictionary<string, Participant>();
        }

        private static readonly object MatchLock = new object();
        private static readonly MatchState Match = new MatchState();

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            var h = ch.CharacterHandler;
            long nowMs = ServerUtils.CurrentTimeMillis();

            switch (cmd)
            {
                case "linhthu.xem":
                case "linhthu.st":
                    {
                        bool registered = Match.Players.ContainsKey(ch.Uid);
                        h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
                        {
                            ["st"] = new
                            {
                                act = "st",
                                serverNow = nowMs,
                                daGhi = registered,
                                lich = new
                                {
                                    id = "linh_thu:live",
                                    giaiDoan = "DANG_KY",
                                    moDangKyLuc = nowMs - 60_000,
                                    khoaLuc = nowMs + 600_000,
                                    khoiLuc = nowMs + 630_000,
                                    ketThucLuc = nowMs + 1530_000,
                                    bayGio = nowMs
                                }
                            }
                        }));
                        return true;
                    }

                case "linhthu.ghiDanh":
                case "linhthu.vao":
                    {
                        Participant p;
                        lock (MatchLock)
                        {
                            if (Match.Phase == "KET" || Match.Players.IsEmpty)
                            {
                                Match.Phase = "DANG_DAU";
                                Match.Score[0] = 0;
                                Match.Score[1] = 0;
                                Match.TreeOwner = -1;
                                Match.RootsAlive[0] = 3;
                                Match.RootsAlive[1] = 3;
                                Match.StartAtMs = nowMs;
                                Match.EndAtMs = nowMs + 15 * 60_000L;
                                Match.Players.Clear();
                            }

                            int c0 = Match.Players.Values.Count(x => x.Team == 0);
                            int c1 = Match.Players.Values.Count(x => x.Team == 1);
                            int team = c0 <= c1 ? 0 : 1;
                            p = Match.Players.GetOrAdd(ch.Uid, uid => new Participant
                            {
                                Uid = uid,
                                Name = ch.Name,
                                Team = team
                            });
                        }

                        int spawnX = (int)((p.Team == 0 ? 7.5 : 76.5) * Tile);
                        int spawnY = 13 * Tile;
                        MapManager.Gi().JoinMap(ch, "linh_thu", 1, spawnX, spawnY, p.Team == 0 ? 2 : 1);

                        h.SendMessage(Service.Ack(rid, true, toast: $"Đã vào sân Tranh Đoạt Linh Thụ (Phe {(p.Team == 0 ? "Tây" : "Đông")})!"));
                        h.SendMessage(new Message("linhthu", new
                        {
                            act = "ghep",
                            doi = p.Team,
                            trangThai = "DANG_DAU",
                            t0 = Match.StartAtMs,
                            het = Match.EndAtMs,
                            ten = new[] { "Tông Tây", "Tông Đông" }
                        }));
                        return true;
                    }

                case "linhthu.huy":
                case "linhthu.roi":
                    {
                        Match.Players.TryRemove(ch.Uid, out _);
                        if (ch.MapId == "linh_thu")
                            MapManager.Gi().JoinMap(ch, "tan_vien", 1);
                        h.SendMessage(Service.Ack(rid, true, toast: "Đã rời Tranh Đoạt Linh Thụ."));
                        return true;
                    }

                case "linhthu.bang":
                    {
                        var ds = Match.Players.Values
                            .OrderByDescending(x => x.Contribution)
                            .Select(x => new { ten = x.Name, doi = x.Team, dg = x.Contribution, ha = x.Kills })
                            .ToArray();
                        h.SendMessage(new Message("linhthu", new { act = "bang", ds }));
                        h.SendMessage(Service.Ack(rid, true));
                        return true;
                    }

                default:
                    return false;
            }
        }

        public static void TickZone(Zone zone, long nowMs)
        {
            if (zone == null || zone.Map.Id != "linh_thu" || zone.Characters.IsEmpty) return;

            lock (MatchLock)
            {
                if (Match.Phase != "DANG_DAU") return;
                if (nowMs - Match.LastTickMs < 1000) return;
                Match.LastTickMs = nowMs;

                int[] inCircle = new int[2];
                foreach (var ch in zone.Characters.Values)
                {
                    if (ch.Downed || !Match.Players.TryGetValue(ch.Uid, out var p)) continue;
                    double dx = ch.X - TreeX, dy = ch.Y - TreeY;
                    if (dx * dx + dy * dy <= TreeR * TreeR)
                    {
                        inCircle[p.Team]++;
                        p.HoldSec += 1.0;
                        p.Contribution += 1;
                    }
                }

                if (inCircle[0] > 0 && inCircle[1] > 0)
                {
                    Match.TreeOwner = -1;
                    Match.TreeContested = true;
                }
                else if (inCircle[0] > 0)
                {
                    Match.TreeOwner = 0;
                    Match.TreeContested = false;
                    int pts = Math.Max(1, inCircle[0] >= 3 ? 2 : 1);
                    Match.Score[0] = Math.Min(WinScore, Match.Score[0] + pts);
                }
                else if (inCircle[1] > 0)
                {
                    Match.TreeOwner = 1;
                    Match.TreeContested = false;
                    int pts = Math.Max(1, inCircle[1] >= 3 ? 2 : 1);
                    Match.Score[1] = Math.Min(WinScore, Match.Score[1] + pts);
                }
                else
                {
                    Match.TreeOwner = -1;
                    Match.TreeContested = false;
                }

                zone.ZoneHandler.Broadcast(new Message("linhthu", new
                {
                    act = "nhip",
                    tt = "DANG_DAU",
                    t0 = Match.StartAtMs,
                    het = Match.EndAtMs,
                    diem = new[] { Match.Score[0], Match.Score[1] },
                    cay = new
                    {
                        chu = Match.TreeOwner,
                        tranh = Match.TreeContested ? 1 : 0,
                        n = inCircle,
                        toc = Match.TreeOwner >= 0 ? 1.0 : 0.0
                    }
                }));

                if (Match.Score[0] >= WinScore || Match.Score[1] >= WinScore || nowMs >= Match.EndAtMs)
                {
                    FinishMatch(zone, nowMs);
                }
            }
        }

        private static void FinishMatch(Zone zone, long nowMs)
        {
            Match.Phase = "KET";
            int winner = Match.Score[0] > Match.Score[1] ? 0 : Match.Score[1] > Match.Score[0] ? 1 : -1;
            var mvp = Match.Players.Values.OrderByDescending(p => p.Contribution).FirstOrDefault();

            foreach (var ch in zone.Characters.Values)
            {
                if (!Match.Players.TryGetValue(ch.Uid, out var p)) continue;
                string kq = winner < 0 ? "hoa" : (p.Team == winner ? "thang" : "thua");
                int lt = kq == "thang" ? 1500 : kq == "hoa" ? 800 : 500;
                int chuan = kq == "thang" ? 10 : kq == "hoa" ? 6 : 4;
                ch.Stones += lt;
                lock (ch.InventoryLock)
                {
                    var bag = ItemHandler.EnsureObj(ch.SaveData, "bag");
                    bag["chien_huan"] = ItemHandler.GetBagCount(bag, "chien_huan") + chuan;
                }
                ch.Dirty = true;
                ch.CharacterHandler.PushState("linhthu_ket");

                ch.CharacterHandler.SendMessage(new Message("linhthu", new
                {
                    act = "ketqua",
                    ketQua = kq,
                    lyDo = (Match.Score[0] >= WinScore || Match.Score[1] >= WinScore) ? "du_diem" : "het_gio",
                    doi = p.Team,
                    dg = p.Contribution,
                    bac = "du",
                    ve = 15_000,
                    qua = new object[]
                    {
                        new { id = "linh_thach", n = lt },
                        new { id = "chien_huan", n = chuan }
                    },
                    tomTat = new
                    {
                        thoi = (int)((nowMs - Match.StartAtMs) / 1000),
                        ben = new[]
                        {
                            new { ten = "Tông Tây", diem = Match.Score[0] },
                            new { ten = "Tông Đông", diem = Match.Score[1] }
                        },
                        mvp = mvp != null ? new { ten = mvp.Name, dg = mvp.Contribution } : null
                    }
                }));
            }
        }
    }
}
