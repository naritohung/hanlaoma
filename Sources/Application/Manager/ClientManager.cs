using System;
using System.Collections.Concurrent;
using System.Linq;
using TuTien2D_Server.Application.Handlers.Client;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Application.Threading;
using TuTien2D_Server.DatabaseManager.Player;
using TuTien2D_Server.Model.Character;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Manager
{
    /// <summary>
    /// Quản lý toàn bộ session, player và character đang online (giống ClientManager.cs trong KHACHHANGVIP).
    /// </summary>
    public class ClientManager
    {
        private static ClientManager Instance;
        public static ClientManager Gi() => Instance ??= new ClientManager();

        public ConcurrentDictionary<int, Session_ME> Sessions { get; } = new();
        public ConcurrentDictionary<string, Player> Players { get; } = new();
        public ConcurrentDictionary<string, CharModel> Characters { get; } = new();
        private readonly ConcurrentDictionary<string, int> _sessionCountByIp = new();

        public int CurrentPlayers => Players.Count;

        public int GetSessionCountByIp(string ip)
        {
            if (string.IsNullOrEmpty(ip)) return 0;
            return _sessionCountByIp.TryGetValue(ip, out var c) ? c : 0;
        }

        public void AddSession(Session_ME session)
        {
            if (Sessions.TryAdd(session.Id, session) && !string.IsNullOrEmpty(session.IpAddress))
            {
                _sessionCountByIp.AddOrUpdate(session.IpAddress, 1, (_, old) => old + 1);
            }
        }

        public void RegisterPlayer(Session_ME session, Player player)
        {
            // Nếu tài khoản đang đăng nhập ở nơi khác -> kick phiên cũ trước
            if (Players.TryGetValue(player.Uid, out var existing) && existing.Session != null && existing.Session.Id != session.Id)
            {
                existing.Session.SendMessage(Main.Service.Err("kicked", "Tài khoản vừa đăng nhập ở nơi khác."));
                KickSession(existing.Session);
            }
            session.Player = player;
            player.Session = session;
            Players[player.Uid] = player;
            UserDB.SetOnline(player.Id, true);
        }

        public void RegisterCharacter(CharModel ch)
        {
            if (ch == null) return;
            Characters[ch.Uid] = ch;
        }

        public CharModel GetCharacter(string uid)
        {
            return !string.IsNullOrEmpty(uid) && Characters.TryGetValue(uid, out var c) ? c : null;
        }

        public CharModel GetCharacterByName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            return Characters.Values.FirstOrDefault(c => string.Equals(c.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        public void SendMessage(Message message)
        {
            foreach (var session in Sessions.Values)
            {
                session.SendMessage(message);
            }
        }

        public void SendMessageCharacter(Message message)
        {
            foreach (var ch in Characters.Values)
            {
                ch.Player?.Session?.SendMessage(message);
            }
        }

        public void KickSession(Session_ME session)
        {
            if (session == null) return;
            if (Sessions.TryRemove(session.Id, out _))
            {
                if (!string.IsNullOrEmpty(session.IpAddress))
                {
                    _sessionCountByIp.AddOrUpdate(session.IpAddress, 0, (_, old) => Math.Max(0, old - 1));
                }
            }

            var player = session.Player;
            if (player != null)
            {
                var ch = player.Character;
                if (ch != null)
                {
                    try
                    {
                        ch.Zone?.ZoneHandler.LeaveZone(ch);
                        PartyManager.Gi().OnDisconnect(ch);
                        DuelManager.Gi().OnLeaveMapOrDisconnect(ch, "thoát game");
                        Handlers.Character.ChienBangHandler.OnLeaveOrDisconnect(ch);
                        Handlers.Character.DaiPhuDuelHandler.OnLeaveOrDisconnect(ch);
                        Handlers.Character.TournamentHandler.OnLeaveOrDisconnect(ch);
                        Handlers.Character.HonBayHandler.OnLeaveOrDisconnect(ch);
                        CharacterDB.Update(ch);
                    }
                    catch (Exception ex)
                    {
                        Server.Gi().Logger.Error($"Save on disconnect failed for {ch.Name}", ex);
                    }
                    Characters.TryRemove(ch.Uid, out _);
                }

                if (Players.TryGetValue(player.Uid, out var cur) && cur.Session?.Id == session.Id)
                {
                    Players.TryRemove(player.Uid, out _);
                    UserDB.SetOnline(player.Id, false);
                }
                session.Player = null;
            }

            session.CloseMessage();
        }

        public void SaveAllCharacters(bool forceAll = false)
        {
            int saved = 0;
            foreach (var ch in Characters.Values.ToArray())
            {
                if (forceAll || ch.Dirty)
                {
                    CharacterDB.Update(ch);
                    saved++;
                }
            }
            if (saved > 0)
            {
                Server.Gi().Logger.Debug($"AutoSave: saved {saved} characters to MySQL.");
            }
        }

        public void ClearSessionNull()
        {
            foreach (var s in Sessions.Values.ToArray())
            {
                KickSession(s);
            }
        }
    }
}
