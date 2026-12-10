using System;
using System.Linq;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Main;
using TuTien2D_Server.Application.Manager;
using TuTien2D_Server.DatabaseManager;
using TuTien2D_Server.DatabaseManager.Player;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Handlers.Character
{
    /// <summary>
    /// Kiểm soát vị trí, chống hack tốc độ (speedhack), chống dịch chuyển xuyên map (teleport hack)
    /// — đúng chuẩn PositionHandler.cs của KHACHHANGVIP.
    /// </summary>
    public static class PositionHandler
    {
        public static void ValidateAndApplyMove(
            CharModel ch, int seq, int reqX, int reqY, int dir,
            string state, string pose, int fly, bool fishing, int fishX, int fishY, int? reqEp = null)
        {
            if (ch == null || ch.Zone == null || ch.Downed) return;

            // Chặn tuyệt đối gói `move` cũ còn trễ trên mạng từ map trước (khác MapEpoch) — nguyên nhân chính gây kẹt vách đá khi qua cổng!
            if (reqEp.HasValue && reqEp.Value != ch.MapEpoch)
                return;

            long now = ServerUtils.CurrentTimeMillis();
            var rules = Cache.Gi().Rules;
            int tile = Cache.Gi().TileSize;
            int maxW = Math.Max(tile * 4, ch.Zone.Map.Cols * tile - 4);
            int maxH = Math.Max(tile * 4, ch.Zone.Map.Rows * tile - 4);

            int clampedX = Math.Clamp(reqX, 4, maxW);
            int clampedY = Math.Clamp(reqY, 4, maxH);

            // Trong 2.5 giây đầu sau khi chuyển map: bỏ qua gói tọa độ trễ từ map cũ (chỉ kéo nhẹ về spawn, không ghi oan Anti-Cheat)
            if (ch.LastMapJoinAtMs > 0 && (now - ch.LastMapJoinAtMs) < 2500)
            {
                double jumpDist = Math.Sqrt(Math.Pow(clampedX - ch.X, 2) + Math.Pow(clampedY - ch.Y, 2));
                if (jumpDist > 240.0)
                {
                    ch.Player?.Session?.SendMessage(Service.You(seq, ch.X, ch.Y, ch.MapEpoch, fix: true));
                    return;
                }
            }

            // Kiểm tra tốc độ di chuyển hợp lệ trên Server (chừa biên độ đủ rộng cho lag mạng, chiêu lướt, hoạt cảnh)
            if (AntiCheatDB.Enabled && ch.LastMoveAtMs > 0 && (now - ch.LastMapJoinAtMs) >= 2500)
            {
                double dtSec = Math.Clamp((now - ch.LastMoveAtMs) / 1000.0, 0.08, 2.0);
                double baseSpeed = Math.Max(75, rules.PlayerSpeed) * Math.Max(1.6, rules.RunMult);
                if (fly > 0 || ch.Fly > 0) baseSpeed *= 2.5;
                if (ch.SpeedBuffUntilMs > now && ch.SpeedBuffMult > 1.0) baseSpeed *= ch.SpeedBuffMult;

                // Siết biên tốc độ hợp lệ (đủ đệm cho cánh/thú cưỡi cấp cao + lag mạng, vẫn chặn speedhack/tele tool)
                double maxAllowedDist = baseSpeed * dtSec * 1.95 + 110.0;
                double dx = clampedX - ch.X;
                double dy = clampedY - ch.Y;
                double actualDist = Math.Sqrt(dx * dx + dy * dy);

                if (actualDist > maxAllowedDist)
                {
                    // Kéo nhân vật về đúng tọa độ hợp lệ, nhưng chỉ ghi Anti-Cheat tối đa 1 lần / 2 giây để tránh 1 lần lag đẻ ra 10 strike oan
                    if (now - ch.LastSpeedWarnMs >= 2000)
                    {
                        ch.LastSpeedWarnMs = now;
                        AntiCheatDB.Log(ch, "speed_or_teleport_hack",
                            $"map={ch.MapId} from=({ch.X},{ch.Y}) to=({clampedX},{clampedY}) dist={actualDist:F1} max={maxAllowedDist:F1} dt={dtSec:F2}s");
                    }
                    ch.Player?.Session?.SendMessage(Service.You(seq, ch.X, ch.Y, ch.MapEpoch, fix: true));
                    ch.LastMoveAtMs = now;
                    return;
                }
            }

            // Kiểm tra quyền bay (phi hành): phải có pháp bảo phi hành trong equipment["phi_hanh"] hoặc là admin
            bool canFly = ch.Player?.IsAdmin == true ||
                          (ch.SaveData["equipment"]?["phi_hanh"] != null &&
                           !string.IsNullOrEmpty(ch.SaveData["equipment"]["phi_hanh"].ToString()));
            int legalFly = (fly > 0 && canFly) ? 1 : 0;

            // Di chuyển thì tự dừng đả tọa
            if (Math.Abs(clampedX - ch.X) > 2 || Math.Abs(clampedY - ch.Y) > 2)
                ch.IsMeditating = false;

            ch.LastMoveAtMs = now;
            ch.LastMoveSeq = seq;
            ch.X = clampedX;
            ch.Y = clampedY;
            ch.Dir = dir;
            ch.State = string.IsNullOrEmpty(state) ? "idle" : state;
            ch.Pose = pose ?? "";
            ch.Fly = legalFly;
            ch.Fishing = fishing;
            ch.FishX = fishX;
            ch.FishY = fishY;
            ch.Dirty = true;

            ch.Player?.Session?.SendMessage(Service.You(seq, ch.X, ch.Y, ch.MapEpoch, fix: false));
        }

        public static void ValidateAndEnterMap(CharModel ch, string targetMapId, int targetKhu)
        {
            if (ch == null || ch.Zone == null) return;
            long now = ServerUtils.CurrentTimeMillis();

            // 1. Yêu cầu danh sách khu của map hiện tại
            if (string.IsNullOrEmpty(targetMapId))
            {
                var (dem, tran, toiDa) = MapManager.Gi().GetZoneCounts(ch.MapId);
                ch.Player?.Session?.SendMessage(Service.KhuList(ch.MapId, ch.ZoneId, dem, tran, toiDa));
                return;
            }

            if (!Cache.Gi().Maps.ContainsKey(targetMapId))
            {
                ch.Player?.Session?.SendMessage(Service.Toast("Bản đồ không tồn tại."));
                return;
            }

            // 2. Đổi khu trên cùng map (chống spam đổi khu < 1.5s)
            if (string.Equals(targetMapId, ch.MapId, StringComparison.OrdinalIgnoreCase))
            {
                if (now - ch.LastZoneChangeMs < 1500)
                {
                    ch.Player?.Session?.SendMessage(Service.Toast("Chờ giây lát trước khi đổi khu."));
                    return;
                }
                ch.LastZoneChangeMs = now;
                DuelManager.Gi().OnLeaveMapOrDisconnect(ch, "đổi khu");
                MapManager.Gi().JoinMap(ch, targetMapId, targetKhu, ch.X, ch.Y, ch.Dir);
                return;
            }

            // 3. Chuyển sang map khác: kiểm tra cổng dịch chuyển hợp lệ quanh vị trí nhân vật!
            int tile = Cache.Gi().TileSize;
            var portals = ch.Zone.Map.Portals;
            var matchingPortals = portals?.Where(pt => string.Equals(pt.To, targetMapId, StringComparison.OrdinalIgnoreCase)).ToList();

            bool isPersonalGardenShortcut = targetMapId == "vuon_ca_nhan" || (ch.MapId == "vuon_ca_nhan" && targetMapId == "tan_vien");
            bool isAdmin = ch.Player?.IsAdmin == true;

            int? destX = null, destY = null;
            if (AntiCheatDB.Enabled && !isAdmin && !isPersonalGardenShortcut)
            {
                if (matchingPortals == null || matchingPortals.Count == 0)
                {
                    AntiCheatDB.Log(ch, "illegal_map_warp", $"Tried entering `{targetMapId}` from `{ch.MapId}` with no connecting portal.", 2);
                    ch.Player?.Session?.SendMessage(Service.Toast("Không có lối thông sang bản đồ này từ đây."));
                    return;
                }

                // Tìm cổng gần nhất dẫn tới targetMapId và kiểm tra khoảng cách (đủ đệm cho phi hành & độ trễ gói move 10Hz)
                var nearest = matchingPortals
                    .Select(pt =>
                    {
                        double px = (pt.Tx + Math.Max(1, pt.W) * 0.5) * tile;
                        double py = (pt.Ty + Math.Max(1, pt.H) * 0.5) * tile;
                        double d = Math.Sqrt(Math.Pow(px - ch.X, 2) + Math.Pow(py - ch.Y, 2));
                        return (portal: pt, dist: d);
                    })
                    .OrderBy(x => x.dist)
                    .First();

                if (nearest.dist > 360.0)
                {
                    AntiCheatDB.Log(ch, "portal_distance_hack",
                        $"Tried entering `{targetMapId}` from `{ch.MapId}` at dist={nearest.dist:F1}px (>360px).");
                    ch.Player?.Session?.SendMessage(Service.Toast("Ngươi đứng quá xa cổng chuyển cảnh."));
                    return;
                }

                if (nearest.portal.ToTx.HasValue && nearest.portal.ToTy.HasValue)
                {
                    destX = nearest.portal.ToTx.Value * tile + tile / 2;
                    destY = nearest.portal.ToTy.Value * tile + tile - 4;
                }
            }
            else if (matchingPortals != null && matchingPortals.Count > 0)
            {
                var pt = matchingPortals
                    .OrderBy(p =>
                    {
                        double px = (p.Tx + Math.Max(1, p.W) * 0.5) * tile;
                        double py = (p.Ty + Math.Max(1, p.H) * 0.5) * tile;
                        return Math.Pow(px - ch.X, 2) + Math.Pow(py - ch.Y, 2);
                    })
                    .First();
                if (pt.ToTx.HasValue && pt.ToTy.HasValue)
                {
                    destX = pt.ToTx.Value * tile + tile / 2;
                    destY = pt.ToTy.Value * tile + tile - 4;
                }
            }

            DuelManager.Gi().OnLeaveMapOrDisconnect(ch, "rời bản đồ");
            MapManager.Gi().JoinMap(ch, targetMapId, targetKhu, destX, destY);
        }
    }
}
