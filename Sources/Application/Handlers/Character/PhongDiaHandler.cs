using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.Model.Map;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Phong Địa Tranh Bia (`phongdia.*`, map `phong_dia`, 40 khu: Thượng 1–4 ×2 Đạo Hạnh, Trung 5–16 ×1.5, Hạ 17–40 ×1).
    /// </summary>
    public static class PhongDiaHandler
    {
        private const int TotalZones = 40;
        private const int MaxZonesPerSect = 2;

        private sealed class OwnerInfo
        {
            public string SectId;
            public string SectName;
            public long UntilMs;
        }

        private static readonly object LockObj = new object();
        private static readonly Dictionary<int, OwnerInfo> Owners = new Dictionary<int, OwnerInfo>();
        private static readonly Dictionary<int, HashSet<string>> Registered = new Dictionary<int, HashSet<string>>();
        private static readonly List<object> Logs = new List<object>();

        public static double GetDaoHanhMult(CharModel ch)
        {
            if (ch == null || !string.Equals(ch.MapId, "phong_dia", StringComparison.OrdinalIgnoreCase)) return 1.0;
            if (ch.ZoneId >= 1 && ch.ZoneId <= 4) return 2.0;
            if (ch.ZoneId >= 5 && ch.ZoneId <= 16) return 1.5;
            return 1.0;
        }

        public static bool TryHandle(CharModel ch, int rid, string cmd, JObject args)
        {
            var h = ch.CharacterHandler;
            long nowMs = ServerUtils.CurrentTimeMillis();
            string sectId = ch.SaveData["sect"]?["id"]?.Value<string>() ?? $"solo_{ch.Uid}";
            string sectName = ch.SaveData["sect"]?["name"]?.Value<string>() ?? ch.Name;

            switch (cmd)
            {
                case "phongdia.xem":
                    {
                        Dictionary<string, object> chuMap;
                        Dictionary<string, object> khuTranh;
                        object[] nhatKy;
                        lock (LockObj)
                        {
                            chuMap = Owners.Where(kv => kv.Value.UntilMs > nowMs)
                                .ToDictionary(kv => kv.Key.ToString(), kv => (object)new
                                {
                                    tongId = kv.Value.SectId,
                                    ten = kv.Value.SectName,
                                    den = kv.Value.UntilMs
                                });
                            khuTranh = Registered.ToDictionary(kv => kv.Key.ToString(), kv => (object)new
                            {
                                ds = kv.Value.ToArray()
                            });
                            nhatKy = Logs.TakeLast(40).ToArray();
                        }

                        h.SendMessage(Service.Ack(rid, true, extra: new Dictionary<string, object>
                        {
                            ["serverNow"] = nowMs,
                            ["chu"] = chuMap,
                            ["tranh"] = new
                            {
                                tranLuc = nowMs - 60_000,
                                tranHet = nowMs + 1800_000,
                                khu = khuTranh
                            },
                            ["nhatKy"] = nhatKy
                        }));
                        return true;
                    }

                case "phongdia.ghiDanh":
                    {
                        int khu = args.Value<int?>("khu") ?? 1;
                        if (khu < 1 || khu > TotalZones)
                        {
                            h.SendMessage(Service.Ack(rid, false, why: "khong_co", toast: "Không có khu ấy."));
                            return true;
                        }

                        lock (LockObj)
                        {
                            int myCount = Registered.Values.Count(s => s.Contains(sectId));
                            if (myCount >= MaxZonesPerSect)
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "du_khu", toast: "Mỗi tông chỉ ghi danh tối đa 2 khu."));
                                return true;
                            }
                            if (!Registered.TryGetValue(khu, out var set))
                            {
                                set = new HashSet<string>();
                                Registered[khu] = set;
                            }
                            if (!set.Add(sectId))
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "da_ghi", toast: "Đã ghi danh khu này rồi."));
                                return true;
                            }

                            // Nếu chưa ai tranh -> nhận quyền giữ khu tạm thời 7 ngày
                            if (!Owners.ContainsKey(khu) || Owners[khu].UntilMs <= nowMs)
                            {
                                Owners[khu] = new OwnerInfo
                                {
                                    SectId = sectId,
                                    SectName = sectName,
                                    UntilMs = nowMs + 7L * 24 * 3600 * 1000
                                };
                                Logs.Add(new { loai = "nhan", khu, ten = sectName, luc = nowMs });
                            }
                        }

                        h.SendMessage(Service.Ack(rid, true, toast: $"Đã ghi danh tranh Phong Địa Khu {khu}!"));
                        return true;
                    }

                case "phongdia.huy":
                    {
                        int khu = args.Value<int?>("khu") ?? 1;
                        lock (LockObj)
                        {
                            if (!Registered.TryGetValue(khu, out var set) || !set.Remove(sectId))
                            {
                                h.SendMessage(Service.Ack(rid, false, why: "chua_ghi", toast: "Chưa ghi danh khu này."));
                                return true;
                            }
                        }
                        h.SendMessage(Service.Ack(rid, true, toast: $"Đã hủy ghi danh Phong Địa Khu {khu}."));
                        return true;
                    }

                default:
                    return false;
            }
        }
    }
}
