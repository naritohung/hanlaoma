using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TuTien2D_Server.Application.IO;

namespace TuTien2D_Server.DatabaseManager
{
    public static class SiteConfigStore
    {
        private static readonly object _lock = new();

        public static JObject DefaultWebsite()
        {
            return new JObject
            {
                ["brandName"] = "Tu Tiên Origin",
                ["brandTagline"] = "ONLINE MMORPG PIXEL",
                ["domain"] = "tutienorigin.site",
                ["noticeBanner"] = "Tu Tiên Origin — Máy chủ vận hành bởi BEAR DEV. Chúc đạo hữu tu luyện thuận lợi, vui lòng không sử dụng tool/auto gian lận.",
                ["fanpageUrl"] = "https://www.facebook.com/tutienorigin",
                ["communityGroupUrl"] = "https://www.facebook.com/groups/tutienorigin",
                ["discordUrl"] = "https://discord.gg/tutienorigin",
                ["zaloBoxes"] = new JArray
                {
                    new JObject { ["name"] = "Box 1", ["url"] = "https://zalo.me/g/box1" },
                    new JObject { ["name"] = "Box 2", ["url"] = "https://zalo.me/g/box2" },
                    new JObject { ["name"] = "Box 3", ["url"] = "https://zalo.me/g/box3" }
                }
            };
        }

        public static JObject ReadWebsite()
        {
            lock (_lock)
            {
                try
                {
                    var path = ServerUtils.ProjectDir("config.json");
                    if (File.Exists(path))
                    {
                        var root = JObject.Parse(File.ReadAllText(path, Encoding.UTF8));
                        if (root["website"] is JObject web)
                            return (JObject)web.DeepClone();
                    }
                }
                catch { }
                return DefaultWebsite();
            }
        }

        public static (bool ok, string error, JObject saved) SaveWebsite(JObject incoming)
        {
            if (incoming == null) return (false, "Dữ liệu website rỗng.", null);
            lock (_lock)
            {
                try
                {
                    var path = ServerUtils.ProjectDir("config.json");
                    var root = File.Exists(path) ? JObject.Parse(File.ReadAllText(path, Encoding.UTF8)) : new JObject();
                    var clean = DefaultWebsite();

                    foreach (var key in new[] { "brandName", "brandTagline", "domain", "noticeBanner", "fanpageUrl", "communityGroupUrl", "discordUrl" })
                    {
                        var val = incoming.Value<string>(key);
                        if (val != null) clean[key] = val.Trim();
                    }

                    if (incoming["zaloBoxes"] is JArray arr)
                    {
                        var boxes = new JArray();
                        foreach (var item in arr)
                        {
                            if (item is not JObject o) continue;
                            var name = (o.Value<string>("name") ?? "").Trim();
                            var url = (o.Value<string>("url") ?? "").Trim();
                            if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(url))
                                boxes.Add(new JObject { ["name"] = name, ["url"] = url });
                        }
                        clean["zaloBoxes"] = boxes;
                    }

                    root["website"] = clean;
                    File.WriteAllText(path, root.ToString(Formatting.Indented), new UTF8Encoding(false));
                    return (true, null, clean);
                }
                catch (Exception ex)
                {
                    return (false, ex.Message, null);
                }
            }
        }

        public static (bool ok, string error) SaveServerBool(string key, bool value)
        {
            if (string.IsNullOrWhiteSpace(key)) return (false, "Khóa cấu hình rỗng.");
            lock (_lock)
            {
                try
                {
                    var path = ServerUtils.ProjectDir("config.json");
                    var root = File.Exists(path) ? JObject.Parse(File.ReadAllText(path, Encoding.UTF8)) : new JObject();
                    if (root["server"] is not JObject sv)
                    {
                        sv = new JObject();
                        root["server"] = sv;
                    }
                    sv[key] = value;
                    File.WriteAllText(path, root.ToString(Formatting.Indented), new UTF8Encoding(false));
                    return (true, null);
                }
                catch (Exception ex)
                {
                    return (false, ex.Message);
                }
            }
        }
    }
}
