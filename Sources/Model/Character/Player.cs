using TuTien2D_Server.Application.Handlers.Client;

namespace TuTien2D_Server.Model.Character
{
    /// <summary>
    /// Đại diện tài khoản đăng nhập (giống Player.cs trong KHACHHANGVIP).
    /// </summary>
    public class Player
    {
        public int Id { get; set; }
        public string Uid { get; set; }
        public string Username { get; set; }
        public string Email { get; set; }
        public int Role { get; set; }
        public bool IsGuest { get; set; }
        public bool IsAdmin => Role == 1;
        public bool IsBan { get; set; }
        public string BanReason { get; set; }
        public string AccessToken { get; set; }
        public string RefreshToken { get; set; }
        public Session_ME Session { get; set; }
        public Character Character { get; set; }
    }
}
