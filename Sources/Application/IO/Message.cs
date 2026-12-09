using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TuTien2D_Server.Application.IO
{
    /// <summary>
    /// Gói tin JSON WebSocket (tương đương Message.cs trong KHACHHANGVIP).
    /// </summary>
    public class Message
    {
        public string Op { get; set; }
        public JObject Payload { get; set; }
        public string RawJson { get; private set; }

        public Message(string op, object body = null)
        {
            Op = op;
            if (body is JObject jo)
            {
                Payload = jo;
            }
            else if (body != null)
            {
                Payload = JObject.FromObject(body);
            }
            else
            {
                Payload = new JObject();
            }
            Payload["op"] = op;
            RawJson = Payload.ToString(Formatting.None);
        }

        public static Message FromRawJson(string json)
        {
            var jo = JObject.Parse(json);
            var op = jo.Value<string>("op") ?? string.Empty;
            return new Message(op, jo);
        }
    }
}
