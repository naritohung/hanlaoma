using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.IO;
using TuTien2D_Server.Model.Monster;
using CharModel = TuTien2D_Server.Model.Character.Character;

namespace TuTien2D_Server.Application.Main
{
    /// <summary>
    /// Xây dựng các gói tin Server -> Client theo chuẩn WebSocket Gateway PROTOCOL 28.
    /// (Tương đương Service.cs trong KHACHHANGVIP).
    /// </summary>
    public static class Service
    {
        public static Message Welcome(string selfId, bool hasChar, JObject appearance, int mapEpoch)
        {
            return new Message(CMD.SV_WELCOME, new
            {
                selfId,
                serverTime = ServerUtils.CurrentTimeMillis(),
                hasChar,
                appearance,
                snap = 1,
                ep = mapEpoch,
                features = new { hsg = 1 }
            });
        }

        public static Message State(JObject save, string reason = "sync", string act = null)
        {
            var body = new JObject
            {
                ["save"] = save,
                ["reason"] = reason
            };
            if (!string.IsNullOrEmpty(act)) body["act"] = act;
            return new Message(CMD.SV_STATE, body);
        }

        public static Message Cs(CharModel ch)
        {
            var cache = DatabaseManager.Cache.Gi();
            var realm = cache.GetRealm(ch.RealmId);
            var em = new Dictionary<string, long>();
            foreach (var r in cache.Realms) em[r.Id] = r.ExpMax;
            int idx = Math.Max(0, realm.Index);
            double spRegen = Math.Round(0.8 + idx * 0.25, 2);
            double medMult = Math.Round(1.0 + idx * 0.25, 2);
            double medVit = Math.Round(1.0 + idx * 0.2, 2);

            return new Message("cs", new
            {
                r = realm.Id,
                cg = new
                {
                    hpMax = realm.HpMax,
                    mpMax = realm.MpMax,
                    spMax = realm.SpMax,
                    bpMax = realm.BpMax,
                    expMax = realm.ExpMax,
                    spRegen,
                    meditateMult = medMult,
                    meditateVitalsMult = medVit
                },
                // Lưu ý: Client tự cộng BASE_ATK + Inventory.bonus("atkBonus"), nên t.atk chỉ truyền Công cơ bản theo cảnh giới
                atk = cache.GetBaseAttackForRealm(idx),
                td = new
                {
                    MP_PER_SEC = Math.Max(4, (int)Math.Round(realm.MpMax * 0.03)),
                    HP_PER_SEC = Math.Max(4, (int)Math.Round(realm.HpMax * 0.03)),
                    SP_PER_SEC = Math.Max(2, (int)Math.Round(realm.SpMax * 0.04)),
                    BP_PER_SEC = Math.Max(4, (int)Math.Round(realm.BpMax * 0.04)),
                    EXP_PER_SEC = Math.Max(2, (idx + 1) * 2) * DatabaseManager.Manager.gI().ExpUp
                },
                tn = new
                {
                    SP_PER_SEC = spRegen,
                    BP_REGEN_DELAY = 3
                },
                sp = Math.Round(cache.GetSkillPowerForRealm(idx), 2),
                lc = 1.8,
                em
            });
        }

        public static Message SoAll()
        {
            var so = DatabaseManager.Cache.Gi().SoStats;
            return new Message(CMD.OP_SO, so ?? new JObject { ["v"] = "1", ["d"] = new JObject(), ["c"] = new JObject(), ["b"] = new JObject() });
        }

        public static Message SoQuery(JArray x)
        {
            var so = DatabaseManager.Cache.Gi().SoStats;
            if (so == null)
                return new Message(CMD.OP_SO, new { v = "1", d = new { }, c = new { }, b = new { } });

            var res = new JObject { ["v"] = so.Value<string>("v") ?? "1" };
            if (x == null || x.Count == 0)
            {
                res["d"] = so["d"] ?? new JObject();
                res["c"] = so["c"] ?? new JObject();
                res["b"] = so["b"] ?? new JObject();
                return new Message(CMD.OP_SO, res);
            }

            foreach (var item in x)
            {
                if (item is not JArray pair || pair.Count < 2) continue;
                var kind = pair[0]?.Value<string>() ?? "";
                var id = pair[1]?.Value<string>() ?? "";
                if (kind != "d" && kind != "c" && kind != "b") continue;
                if (string.IsNullOrEmpty(id)) continue;

                var srcBucket = so[kind] as JObject;
                var val = srcBucket?[id];
                var dstBucket = res[kind] as JObject;
                if (dstBucket == null)
                {
                    dstBucket = new JObject();
                    res[kind] = dstBucket;
                }
                dstBucket[id] = val != null ? val.DeepClone() : new JObject();
            }
            return new Message(CMD.OP_SO, res);
        }

        public static Message Map(string mapId, int khu, int soKhu, int ep, int x, int y, int dir,
            List<object> players, List<object> mobs, List<object> loots, int? hat = null)
        {
            var body = new JObject
            {
                ["mapId"] = mapId,
                ["khu"] = khu,
                ["soKhu"] = soKhu,
                ["ep"] = ep,
                ["x"] = x,
                ["y"] = y,
                ["dir"] = dir,
                ["p"] = JToken.FromObject(players ?? new List<object>()),
                ["e"] = JToken.FromObject(mobs ?? new List<object>()),
                ["l"] = JToken.FromObject(loots ?? new List<object>())
            };
            if (hat.HasValue) body["hat"] = hat.Value;
            return new Message(CMD.SV_MAP, body);
        }

        public static Message Snap(long serverTimeMs, List<object> players, List<object> mobs)
        {
            return new Message(CMD.SV_SNAP, new
            {
                t = serverTimeMs,
                p = players,
                e = mobs
            });
        }

        public static Message You(int seq, int x, int y, int ep, bool fix)
        {
            return new Message(CMD.SV_YOU, new { seq, x, y, ep, fix });
        }

        public static Message Join(CharModel ch) => new Message(CMD.SV_JOIN, ch.ToRosterObject());
        public static Message Leave(string uid) => new Message(CMD.SV_LEAVE, new { id = uid });
        public static Message Spawn(MonsterMap mob) => new Message(CMD.SV_SPAWN, new { e = mob.ToSnapObject() });
        public static Message Hit(string targetId, int dmg, bool isPlayer) => new Message(CMD.SV_HIT, new { id = targetId, dmg, pl = isPlayer });
        public static Message Kill(string mobId, string byUid, int exp) => new Message(CMD.SV_KILL, new { id = mobId, by = byUid, exp });
        public static Message Hurt(int hp, int mp, int bp, int dmg, string byId) => new Message(CMD.SV_HURT, new { hp, mp, bp, dmg, byId });
        public static Message Down(int leftSec, int lostExp) => new Message(CMD.SV_DOWN, new { left = leftSec, lostExp });
        public static Message Revived(int x, int y, int hp, int mp, int bp, int ep) => new Message(CMD.SV_REVIVED, new { x, y, hp, mp, bp, ep });
        public static Message Loot(object items) => new Message(CMD.SV_LOOT, new { l = items });
        public static Message LootGone(string lootId, string byUid) => new Message(CMD.SV_LOOT_GONE, new { id = lootId, by = byUid });
        public static Message Act(object payload) => new Message(CMD.SV_ACT, payload);
        public static Message SkillRes(string skillId, int ok, int hits) => new Message(CMD.SV_SKILL_RES, new { s = skillId, ok, n = hits });
        public static Message Chat(string uid, string name, string text) => new Message(CMD.SV_CHAT, new { id = uid, name, text });
        public static Message WorldChat(string uid, string name, string text) => new Message(CMD.SV_WORLD_CHAT, new { id = uid, name, text });
        public static Message Whisper(object payload) => new Message(CMD.SV_WHISPER, payload);
        public static Message Party(object payload) => new Message(CMD.SV_PARTY, payload);
        public static Message Sect(object payload) => new Message(CMD.SV_SECT, payload);
        public static Message Duel(object payload) => new Message(CMD.SV_DUEL, payload);
        public static Message DoSat(object payload) => new Message(CMD.SV_DOSAT, payload);
        public static Message Bosses(object boards) => new Message("bosses", new { boards });
        public static Message RatesConfig(object payload) => new Message("rates_cfg", payload);
        public static Message KhuList(string mapId, int currentKhu, int[] dem, int[] tran, int toiDa) =>
            new Message(CMD.SV_KHU, new { mapId, khu = currentKhu, dem, tran, toiDa });
        public static Message Toast(string text) => new Message(CMD.SV_TOAST, new { text });
        public static Message Pong(long clientT) => new Message(CMD.SV_PONG, new { t = clientT, s = ServerUtils.CurrentTimeMillis() });
        public static Message Err(string code, string msg) => new Message(CMD.SV_ERR, new { code, msg });

        public static Message Ack(int rid, bool ok, string why = null, string toast = null, Dictionary<string, object> extra = null)
        {
            var obj = new JObject
            {
                ["rid"] = rid,
                ["ok"] = ok
            };
            if (!string.IsNullOrEmpty(why)) obj["why"] = why;
            if (!string.IsNullOrEmpty(toast)) obj["toast"] = toast;
            if (extra != null)
            {
                foreach (var kv in extra) obj[kv.Key] = kv.Value != null ? JToken.FromObject(kv.Value) : JValue.CreateNull();
            }
            return new Message(CMD.SV_ACK, obj);
        }
    }
}
