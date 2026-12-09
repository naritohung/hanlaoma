using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace TuTien2D_Server.Application.IO
{
    public static class ServerUtils
    {
        private static readonly Random _rand = new Random();
        private static readonly object _randLock = new object();

        public static long CurrentTimeMillis()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        public static DateTime TimeNow()
        {
            return DateTime.Now;
        }

        public static int RandomNumber(int min, int max)
        {
            lock (_randLock)
            {
                return _rand.Next(min, max);
            }
        }

        public static double RandomDouble()
        {
            lock (_randLock)
            {
                return _rand.NextDouble();
            }
        }

        public static string ProjectDir(string subPath)
        {
            // Hỗ trợ chạy cả bằng `dotnet run` lẫn chạy trực tiếp từ `bin/Debug/net8.0/`
            var dir = Directory.GetCurrentDirectory();
            if (!File.Exists(Path.Combine(dir, "config.json")))
            {
                var baseDir = AppContext.BaseDirectory;
                var cur = new DirectoryInfo(baseDir);
                for (int i = 0; i < 6 && cur != null; i++)
                {
                    if (File.Exists(Path.Combine(cur.FullName, "config.json")))
                    {
                        dir = cur.FullName;
                        break;
                    }
                    cur = cur.Parent;
                }
            }
            return string.IsNullOrEmpty(subPath) ? dir : Path.Combine(dir, subPath);
        }

        public static string Base64UrlEncode(byte[] input)
        {
            return Convert.ToBase64String(input).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        public static string CreateJwt(string uid, string email, string username, string secret, long expiresUnixSec)
        {
            var headerJson = JsonConvert.SerializeObject(new { alg = "HS256", typ = "JWT" });
            var payloadJson = JsonConvert.SerializeObject(new
            {
                aud = "authenticated",
                exp = expiresUnixSec,
                iat = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                sub = uid,
                email = email,
                role = "authenticated",
                user_metadata = new { username = username }
            });
            var header = Base64UrlEncode(Encoding.UTF8.GetBytes(headerJson));
            var payload = Base64UrlEncode(Encoding.UTF8.GetBytes(payloadJson));
            var signingInput = $"{header}.{payload}";
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var sig = Base64UrlEncode(hmac.ComputeHash(Encoding.UTF8.GetBytes(signingInput)));
            return $"{signingInput}.{sig}";
        }

        public static string VerifyJwtGetUid(string jwt, string secret)
        {
            if (string.IsNullOrWhiteSpace(jwt)) return null;
            var parts = jwt.Trim().Split('.');
            if (parts.Length != 3) return null;
            var signingInput = $"{parts[0]}.{parts[1]}";
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var expectedSig = Base64UrlEncode(hmac.ComputeHash(Encoding.UTF8.GetBytes(signingInput)));
            if (!string.Equals(expectedSig, parts[2], StringComparison.Ordinal)) return null;
            try
            {
                string padded = parts[1].Replace('-', '+').Replace('_', '/');
                switch (padded.Length % 4)
                {
                    case 2: padded += "=="; break;
                    case 3: padded += "="; break;
                }
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(padded));
                var jo = Newtonsoft.Json.Linq.JObject.Parse(json);
                long exp = jo.Value<long?>("exp") ?? 0;
                if (exp > 0 && DateTimeOffset.UtcNow.ToUnixTimeSeconds() > exp) return null;
                return jo.Value<string>("sub");
            }
            catch
            {
                return null;
            }
        }
    }
}
