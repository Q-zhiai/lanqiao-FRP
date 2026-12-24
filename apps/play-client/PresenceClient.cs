using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace LanqiaoPlay
{
    /// <summary>wss://play.example.com/ws 在线状态与通知（好友申请/通过/上下线、房间变化、更新推送）。断线自动重连。</summary>
    public class PresenceClient
    {
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private ClientWebSocket ws;
        private CancellationTokenSource cts;
        private int generation;

        public Action<Dictionary<string, object>> OnMessage;
        public Action<string> OnState; // online / offline

        public void Start(string token)
        {
            Stop();
            int my = ++generation;
            var source = new CancellationTokenSource();
            cts = source;
            var ct = source.Token;
            Task.Run(async () =>
            {
                while (!ct.IsCancellationRequested && my == generation)
                {
                    try
                    {
                        var sock = new ClientWebSocket();
                        sock.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                        ws = sock;
                        await sock.ConnectAsync(new Uri(ServerConfig.WsBase + "/ws?token=" + Uri.EscapeDataString(token)), ct);
                        if (my != generation) break;
                        try { OnState?.Invoke("online"); } catch { }
                        var buf = new byte[32768];
                        while (sock.State == WebSocketState.Open && !ct.IsCancellationRequested)
                        {
                            using (var ms = new MemoryStream())
                            {
                                WebSocketReceiveResult r;
                                while (true)
                                {
                                    r = await sock.ReceiveAsync(new ArraySegment<byte>(buf), ct);
                                    if (r.MessageType == WebSocketMessageType.Close) break;
                                    ms.Write(buf, 0, r.Count);
                                    if (r.EndOfMessage) break;
                                }
                                if (r.MessageType == WebSocketMessageType.Close) break;
                                if (my != generation) break;
                                try
                                {
                                    var d = json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(ms.ToArray()));
                                    if (d != null) OnMessage?.Invoke(d);
                                }
                                catch { }
                            }
                        }
                    }
                    catch (OperationCanceledException) { break; }
                    catch { }
                    if (ct.IsCancellationRequested || my != generation) break;
                    try { OnState?.Invoke("offline"); } catch { }
                    try { await Task.Delay(4000, ct); } catch { break; }
                }
            });
        }

        public void Stop()
        {
            generation++;
            try { cts?.Cancel(); } catch { }
            try { ws?.Dispose(); } catch { }
            ws = null;
            cts = null;
        }
    }
}
