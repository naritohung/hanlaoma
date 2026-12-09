using MySql.Data.MySqlClient;

namespace TuTien2D_Server.DatabaseManager
{
    /// <summary>
    /// Kết nối MySQL Pool tới XAMPP `tutien2d` (giữ nguyên pattern DbContext.gI() của KHACHHANGVIP).
    /// </summary>
    public class DbContext
    {
        private static DbContext Instance;
        private readonly string _accountConnectionString;
        private readonly string _dataConnectionString;

        public DbContext()
        {
            var builder = new MySqlConnectionStringBuilder
            {
                Server = Manager.gI().MySqlHost,
                Port = (uint)Manager.gI().MySqlPort,
                UserID = Manager.gI().MySqlUsername,
                Password = Manager.gI().MySqlPassword,
                CharacterSet = "utf8mb4",
                Pooling = true,
                MaximumPoolSize = 150,
                MinimumPoolSize = 5,
                ConnectionTimeout = 15,
                AllowUserVariables = true
            };

            builder.Database = Manager.gI().MySqlDBAccount;
            _accountConnectionString = builder.ToString();

            builder.Database = Manager.gI().MySqlDBData;
            _dataConnectionString = builder.ToString();
        }

        public static DbContext gI()
        {
            return Instance ??= new DbContext();
        }

        public static void Reset()
        {
            Instance = null;
        }

        public MySqlConnection OpenAccount()
        {
            var connection = new MySqlConnection(_accountConnectionString);
            connection.Open();
            return connection;
        }

        public MySqlConnection OpenData()
        {
            var connection = new MySqlConnection(_dataConnectionString);
            connection.Open();
            return connection;
        }

        public void CloseConnect()
        {
            // No-op: mỗi truy vấn đóng connection bằng `using` để trả về pool ngay lập tức.
        }
    }
}
