using System;
using Newtonsoft.Json.Linq;

namespace TuTien2D_Server.DatabaseManager.Player
{
    /// <summary>
    /// Truy vấn MySQL bảng `giftcodes` & `giftcode_logs` (giống GiftcodeDB.cs trong KHACHHANGVIP).
    /// </summary>
    public static class GiftcodeDB
    {
        public static (bool ok, int stones, int exp, JObject items, string message) Claim(int userId, string rawCode)
        {
            var code = (rawCode ?? "").Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(code)) return (false, 0, 0, null, "Chưa nhập mã quà tặng.");

            using var conn = DbContext.gI().OpenData();
            using var tx = conn.BeginTransaction();
            try
            {
                int giftId, stones, exp, maxUses, usedCount;
                string itemsJson;
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = "SELECT `id`, `stones`, `exp`, `items_json`, `max_uses`, `used_count` FROM `giftcodes` WHERE `code`=@c AND `active`=1 LIMIT 1 FOR UPDATE;";
                    cmd.Parameters.AddWithValue("@c", code);
                    using var r = cmd.ExecuteReader();
                    if (!r.Read())
                    {
                        tx.Rollback();
                        return (false, 0, 0, null, "Mã quà tặng không tồn tại hoặc đã hết hạn.");
                    }
                    giftId = r.GetInt32("id");
                    stones = r.GetInt32("stones");
                    exp = r.GetInt32("exp");
                    itemsJson = r.IsDBNull(r.GetOrdinal("items_json")) ? "{}" : r.GetString("items_json");
                    maxUses = r.GetInt32("max_uses");
                    usedCount = r.GetInt32("used_count");
                }

                if (usedCount >= maxUses)
                {
                    tx.Rollback();
                    return (false, 0, 0, null, "Mã quà tặng đã hết lượt sử dụng.");
                }

                using (var chk = conn.CreateCommand())
                {
                    chk.Transaction = tx;
                    chk.CommandText = "SELECT 1 FROM `giftcode_logs` WHERE `giftcode_id`=@g AND `user_id`=@u LIMIT 1;";
                    chk.Parameters.AddWithValue("@g", giftId);
                    chk.Parameters.AddWithValue("@u", userId);
                    if (chk.ExecuteScalar() != null)
                    {
                        tx.Rollback();
                        return (false, 0, 0, null, "Đạo hữu đã nhận mã này rồi.");
                    }
                }

                using (var ins = conn.CreateCommand())
                {
                    ins.Transaction = tx;
                    ins.CommandText = "INSERT INTO `giftcode_logs` (`giftcode_id`, `user_id`) VALUES (@g, @u);";
                    ins.Parameters.AddWithValue("@g", giftId);
                    ins.Parameters.AddWithValue("@u", userId);
                    ins.ExecuteNonQuery();
                }

                using (var upd = conn.CreateCommand())
                {
                    upd.Transaction = tx;
                    upd.CommandText = "UPDATE `giftcodes` SET `used_count`=`used_count`+1 WHERE `id`=@g;";
                    upd.Parameters.AddWithValue("@g", giftId);
                    upd.ExecuteNonQuery();
                }

                tx.Commit();
                JObject items = null;
                try { items = JObject.Parse(itemsJson); } catch { items = new JObject(); }
                return (true, stones, exp, items, $"Nhận mã {code} thành công (+{stones} Linh Thạch, +{exp} Đạo Hạnh)!");
            }
            catch (Exception ex)
            {
                try { tx.Rollback(); } catch { }
                return (false, 0, 0, null, "Lỗi xử lý mã quà tặng: " + ex.Message);
            }
        }
    }
}
