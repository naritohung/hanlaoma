namespace TuTien2D_Server.Application.IO
{
    /// <summary>
    /// Danh sách opcode WebSocket Gateway PROTOCOL 28 (tương đương CMD.cs trong KHACHHANGVIP).
    /// </summary>
    public static class CMD
    {
        // Client -> Server
        public const string OP_HELLO = "hello";
        public const string OP_PING = "ping";
        public const string OP_CREATE_CHAR = "create_char";
        public const string OP_ENTER = "enter";
        public const string OP_MOVE = "move";
        public const string OP_ATTACK = "attack";
        public const string OP_SKILL = "skill";
        public const string OP_ACT = "act";
        public const string OP_CHAT = "chat";
        public const string OP_WHISPER = "whisper";
        public const string OP_PARTY = "party";
        public const string OP_DUEL = "duel";
        public const string OP_DOSAT = "dosat";
        public const string OP_CMD = "cmd";
        public const string OP_RESYNC = "resync";
        public const string OP_FORMATION = "formation";
        public const string OP_DAIHOI = "daihoi";
        public const string OP_KHU = "khu";
        public const string OP_SO = "so";

        // Server -> Client
        public const string SV_WELCOME = "welcome";
        public const string SV_STATE = "state";
        public const string SV_MAP = "map";
        public const string SV_SNAP = "snap";
        public const string SV_YOU = "you";
        public const string SV_JOIN = "join";
        public const string SV_LEAVE = "leave";
        public const string SV_HIT = "hit";
        public const string SV_KILL = "kill";
        public const string SV_HURT = "hurt";
        public const string SV_DOWN = "down";
        public const string SV_REVIVED = "revived";
        public const string SV_SPAWN = "spawn";
        public const string SV_LOOT = "loot";
        public const string SV_LOOT_GONE = "loot_gone";
        public const string SV_ACT = "act";
        public const string SV_CHAT = "chat";
        public const string SV_WORLD_CHAT = "world_chat";
        public const string SV_WHISPER = "whisper";
        public const string SV_PARTY = "party";
        public const string SV_SECT = "sect";
        public const string SV_DUEL = "duel";
        public const string SV_DOSAT = "dosat";
        public const string SV_KHU = "khu";
        public const string SV_TOAST = "toast";
        public const string SV_SKILL_RES = "skill_res";
        public const string SV_ACK = "ack";
        public const string SV_PONG = "pong";
        public const string SV_ERR = "err";
    }
}
