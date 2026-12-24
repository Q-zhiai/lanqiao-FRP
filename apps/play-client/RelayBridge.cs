using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace LanqiaoPlay
{
    /// <summary>房间流量中转：房主/成员各一条 ClientWebSocket 连到 wss://play.example.com/relay，与本机 TCP 端口互相转发。</summary>
    public class RelayBridge
    {
        private readonly MainForm owner;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);

        private int generation;
        private string mode = "";
        private CancellationTokenSource cts;
        private ClientWebSocket ws;
        private TcpListener listener;
        private readonly Dictionary<int, TcpClient> hostConns = new Dictionary<int, TcpClient>();
        private readonly Dictionary<int, TcpClient> memberConns = new Dictionary<int, TcpClient>();
        private int nextSid = 1;

        public RelayBridge(MainForm owner) { this.owner = owner; }

        private void Emit(int gen, string state, int port = 0, string reason = null)
        {
            if (gen != generation) return;
            owner.EmitRelay(state, mode, port, reason);
        }

        public void Stop()
        {
            generation++;
            try { cts?.Cancel(); } catch { }
            try { ws?.Dispose(); } catch { }
            try { listener?.Stop(); } catch { }
            lock (hostConns) { foreach (var c in hostConns.Values) { try { c.Close(); } catch { } } hostConns.Clear(); }
            lock (memberConns) { foreach (var c in memberConns.Values) { try { c.Close(); } catch { } } memberConns.Clear(); }
            ws = null;
            listener = null;
            cts = null;
        }

        private async Task SendTextAsync(string text, CancellationToken ct)
        {
            var sock = ws;
            if (sock == null || sock.State != WebSocketState.Open) return;
            var bytes = Encoding.UTF8.GetBytes(text);
            await sendLock.WaitAsync(ct);
            try
            {
                if (sock.State == WebSocketState.Open)
                    await sock.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, ct);
            }
            finally { sendLock.Release(); }
        }

        private async Task SendBinaryAsync(byte[] data, CancellationToken ct)
        {
            var sock = ws;
            if (sock == null || sock.State != WebSocketState.Open) return;
            await sendLock.WaitAsync(ct);
            try
            {
                if (sock.State == WebSocketState.Open)
                    await sock.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Binary, true, ct);
            }
            finally { sendLock.Release(); }
        }

        private static void PutUInt32(byte[] buf, int offset, uint v)
        {
            buf[offset] = (byte)(v >> 24);
            buf[offset + 1] = (byte)(v >> 16);
            buf[offset + 2] = (byte)(v >> 8);
            buf[offset + 3] = (byte)v;
        }

        private static uint GetUInt32(byte[] buf, int offset)
        {
            return ((uint)buf[offset] << 24) | ((uint)buf[offset + 1] << 16) | ((uint)buf[offset + 2] << 8) | buf[offset + 3];
        }

        private string RelayUrl(string token, string room, string role)
        {
            return ServerConfig.WsBase + "/relay?token=" + Uri.EscapeDataString(token) + "&room=" + Uri.EscapeDataString(room) + "&role=" + role;
        }

        /// <summary>异步读取一条完整 WebSocket 消息；返回 null 表示连接关闭。</summary>
        private async Task<Tuple<WebSocketMessageType, byte[]>> ReceiveMessageAsync(ClientWebSocket sock, CancellationToken ct)
        {
            var buf = new byte[65536];
            using (var ms = new MemoryStream())
            {
                while (true)
                {
                    WebSocketReceiveResult res;
                    try { res = await sock.ReceiveAsync(new ArraySegment<byte>(buf), ct); }
                    catch { return null; }
                    if (res.MessageType == WebSocketMessageType.Close) return null;
                    ms.Write(buf, 0, res.Count);
                    if (res.EndOfMessage)
                        return Tuple.Create(res.MessageType, ms.ToArray());
                }
            }
        }

        // ---------------- 房主 ----------------
        public async Task StartHostAsync(string token, string room, int port)
        {
            Stop();
            int gen = ++generation;
            mode = "host";
            cts = new CancellationTokenSource();
            var ct = cts.Token;
            Emit(gen, "connecting");
            var sock = new ClientWebSocket();
            sock.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
            ws = sock;
            try { await sock.ConnectAsync(new Uri(RelayUrl(token, room, "host")), ct); }
            catch (Exception ex) { Emit(gen, "stopped", 0, ex.Message); return; }
            Emit(gen, "online", port);

            while (!ct.IsCancellationRequested && sock.State == WebSocketState.Open)
            {
                var m = await ReceiveMessageAsync(sock, ct);
                if (m == null) break;
                if (m.Item1 == WebSocketMessageType.Binary)
                {
                    var data = m.Item2;
                    if (data.Length < 4) continue;
                    int gid = (int)GetUInt32(data, 0);
                    TcpClient c = null;
                    lock (hostConns) { hostConns.TryGetValue(gid, out c); }
                    if (c != null)
                    {
                        try { await c.GetStream().WriteAsync(data, 4, data.Length - 4, ct); } catch { }
                    }
                    continue;
                }
                var text = Encoding.UTF8.GetString(m.Item2);
                Dictionary<string, object> d;
                try { d = json.Deserialize<Dictionary<string, object>>(text); } catch { continue; }
                if (d == null || !d.ContainsKey("t")) continue;
                var t = Convert.ToString(d["t"]);
                if (t == "open")
                {
                    int gid = Convert.ToInt32(d["gid"]);
                    var c = new TcpClient();
                    try { await c.ConnectAsync("127.0.0.1", port); }
                    catch
                    {
                        try { c.Close(); } catch { }
                        try { await SendTextAsync("{\"t\":\"openfail\",\"gid\":" + gid + "}", ct); } catch { }
                        continue;
                    }
                    lock (hostConns) { hostConns[gid] = c; }
                    _ = Task.Run(async () =>
                    {
                        var stream = c.GetStream();
                        var buf = new byte[32768];
                        try
                        {
                            while (!ct.IsCancellationRequested)
                            {
                                int n;
                                try { n = await stream.ReadAsync(buf, 0, buf.Length, ct); }
                                catch { break; }
                                if (n <= 0) break;
                                var frame = new byte[4 + n];
                                PutUInt32(frame, 0, (uint)gid);
                                Buffer.BlockCopy(buf, 0, frame, 4, n);
                                try { await SendBinaryAsync(frame, ct); } catch { break; }
                            }
                        }
                        catch { }
                        finally
                        {
                            lock (hostConns) { hostConns.Remove(gid); }
                            try { c.Close(); } catch { }
                            try { await SendTextAsync("{\"t\":\"close\",\"gid\":" + gid + "}", ct); } catch { }
                        }
                    });
                }
                else if (t == "close")
                {
                    int gid = Convert.ToInt32(d["gid"]);
                    TcpClient c = null;
                    lock (hostConns) { if (hostConns.TryGetValue(gid, out c)) hostConns.Remove(gid); }
                    if (c != null) { try { c.Close(); } catch { } }
                }
                else if (t == "room_closed" || t == "kicked" || t == "replaced")
                {
                    Emit(gen, "ended", 0, t);
                    Stop();
                    return;
                }
            }
            if (gen == generation)
            {
                Emit(gen, "stopped", 0, "connection_closed");
                Stop();
            }
        }

        // ---------------- 成员 ----------------
        public async Task StartMemberAsync(string token, string room, int wantedPort)
        {
            Stop();
            int gen = ++generation;
            mode = "member";
            cts = new CancellationTokenSource();
            var ct = cts.Token;
            Emit(gen, "connecting");

            TcpListener lsn = null;
            int actualPort = 0;
            try
            {
                lsn = new TcpListener(IPAddress.Loopback, wantedPort > 0 ? wantedPort : 0);
                lsn.Start();
                actualPort = ((IPEndPoint)lsn.LocalEndpoint).Port;
            }
            catch
            {
                try { lsn?.Stop(); } catch { }
                try
                {
                    lsn = new TcpListener(IPAddress.Loopback, 0);
                    lsn.Start();
                    actualPort = ((IPEndPoint)lsn.LocalEndpoint).Port;
                }
                catch (Exception ex)
                {
                    Emit(gen, "stopped", 0, "本地端口监听失败：" + ex.Message);
                    return;
                }
            }
            listener = lsn;

            var sock = new ClientWebSocket();
            sock.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
            ws = sock;
            try { await sock.ConnectAsync(new Uri(RelayUrl(token, room, "member")), ct); }
            catch (Exception ex) { Emit(gen, "stopped", 0, ex.Message); return; }
            Emit(gen, "online", actualPort);

            _ = Task.Run(async () =>
            {
                while (!ct.IsCancellationRequested)
                {
                    TcpClient c;
                    try { c = await lsn.AcceptTcpClientAsync(); }
                    catch { break; }
                    int sid = Interlocked.Increment(ref nextSid);
                    lock (memberConns) { memberConns[sid] = c; }
                    try { await SendTextAsync("{\"t\":\"open\",\"sid\":" + sid + "}", ct); } catch { }
                    _ = Task.Run(async () =>
                    {
                        var stream = c.GetStream();
                        var buf = new byte[32768];
                        try
                        {
                            while (!ct.IsCancellationRequested)
                            {
                                int n;
                                try { n = await stream.ReadAsync(buf, 0, buf.Length, ct); }
                                catch { break; }
                                if (n <= 0) break;
                                var frame = new byte[4 + n];
                                PutUInt32(frame, 0, (uint)sid);
                                Buffer.BlockCopy(buf, 0, frame, 4, n);
                                try { await SendBinaryAsync(frame, ct); } catch { break; }
                            }
                        }
                        catch { }
                        finally
                        {
                            lock (memberConns) { memberConns.Remove(sid); }
                            try { c.Close(); } catch { }
                            try { await SendTextAsync("{\"t\":\"close\",\"sid\":" + sid + "}", ct); } catch { }
                        }
                    });
                }
            });

            while (!ct.IsCancellationRequested && sock.State == WebSocketState.Open)
            {
                var m = await ReceiveMessageAsync(sock, ct);
                if (m == null) break;
                if (m.Item1 == WebSocketMessageType.Binary)
                {
                    var data = m.Item2;
                    if (data.Length < 4) continue;
                    int sid = (int)GetUInt32(data, 0);
                    TcpClient c = null;
                    lock (memberConns) { memberConns.TryGetValue(sid, out c); }
                    if (c != null)
                    {
                        try { await c.GetStream().WriteAsync(data, 4, data.Length - 4, ct); } catch { }
                    }
                    continue;
                }
                var text = Encoding.UTF8.GetString(m.Item2);
                Dictionary<string, object> d;
                try { d = json.Deserialize<Dictionary<string, object>>(text); } catch { continue; }
                if (d == null || !d.ContainsKey("t")) continue;
                var t = Convert.ToString(d["t"]);
                if (t == "host_ready") Emit(gen, "host_ready", actualPort);
                else if (t == "host_gone") Emit(gen, "host_gone", actualPort);
                else if (t == "close")
                {
                    int sid = Convert.ToInt32(d["sid"]);
                    TcpClient c = null;
                    lock (memberConns) { if (memberConns.TryGetValue(sid, out c)) memberConns.Remove(sid); }
                    if (c != null) { try { c.Close(); } catch { } }
                }
                else if (t == "kicked" || t == "room_closed")
                {
                    Emit(gen, "ended", 0, t);
                    Stop();
                    return;
                }
            }
            if (gen == generation)
            {
                Emit(gen, "stopped", 0, "connection_closed");
                Stop();
            }
        }
    }
}
