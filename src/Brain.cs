// Brain.cs — exe 自己当大脑。
// MoeKoe 1.7.2 的插件桥接页（chrome-extension://）拿不到 preload 的 electronAPI，
// 所以不走 bridge：本地程序自己连 MoeKoe 的 API WebSocket（apiMode），
// 自己解析 KRC、自己跑时间轴、自己写 HID；设置页通过本地 HTTP 读写配置。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace PixelBarHost
{
    internal static partial class Program
    {
        public const string HostVersion = "1.4.1";

        // 设备 E7 报的包长上限（payload 里第 3 字节），默认 50 字节，发文字时按它分片
        internal static volatile int textPacketMax = 50;

        internal static void ProbeTextLimits()
        {
            try
            {
                byte[] r = dev.QueryText();
                if (r == null || r.Length < 3) return;
                int pkt = r[2];
                if (pkt >= 8 && pkt <= 55) textPacketMax = pkt;
                // 第 2 字节是设备能显示的字数上限（常见 16）。超过它设备可能整包丢掉，
                // 所以后面推送时拿它当硬上限。
                if (r[1] >= 4 && r[1] <= 64) PixelBar.textMaxChars = r[1];
                Log("屏幕文本限制：单包 " + r[2] + " 字节，最多 " + r[1] + " 字");
            }
            catch (Exception ex) { Log("读文字限制失败：" + ex.Message); }
        }

        // ===================== 配置 =====================
        internal static class Cfg
        {
            public static readonly object sync = new object();

            public static bool Enabled = true;
            public static int R = 0, G = 200, B = 255;
            public static int Animation = -1;
            public static int Source = 0;            // 0 = 自定义文字 0x00（兼容最好）/ 1 = 原生歌词 0x0E
            public static int OffsetMs = 0;
            public static int MaxChars = 0;
            public static int Dual = 0;              // 0 关 / 1 原文+翻译 / 2 当前+下一行 / 3 智能
            public static string DualSep = "\n";     // 两行之间的分隔（\n 表示真换行）
            public static string Prefix = "";
            public static string IdleText = "";
            public static bool ShowTitle = true;
            public static int TitleMs = 4000;
            public static int HttpPort = 7788;
            public static bool PushLook = true;

            public static string FilePath()
            {
                try
                {
                    string appdata = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    string dir = Path.Combine(appdata, "moekoe-pixelbar");
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    return Path.Combine(dir, "config.json");
                }
                catch
                {
                    return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
                }
            }

            public static void Load()
            {
                string path;
                try { path = FilePath(); } catch { return; }
                if (!File.Exists(path)) { Log("配置：没有配置文件，用默认值（" + path + "）"); return; }
                try
                {
                    string text = File.ReadAllText(path, Encoding.UTF8);
                    var dict = Json.AsObj(Json.Parse(text));
                    if (dict == null) return;
                    MergeFrom(dict);
                    Log("配置：已读 " + path);
                }
                catch (Exception ex) { Log("配置读取失败：" + ex.Message); }
            }

            public static void MergeFrom(Dictionary<string, object> d)
            {
                if (d == null) return;
                lock (sync)
                {
                    Enabled = Json.Bool(d, "enabled", Enabled);
                    Animation = Json.Int(d, "animation", Animation);
                    Source = Clamp(Json.Int(d, "source", Source), 0, 1);
                    OffsetMs = Clamp(Json.Int(d, "offsetMs", Json.Int(d, "offset", OffsetMs)), -5000, 5000);
                    MaxChars = Clamp(Json.Int(d, "maxChars", MaxChars), 0, 60);
                    Dual = Clamp(Json.Int(d, "dual", Json.Int(d, "dualMode", Dual)), 0, 3);
                    string sepRaw = Json.Str(d, "dualSep", DualSep);
                    if (sepRaw == null) sepRaw = "\n";
                    if (sepRaw.Length > 8) sepRaw = sepRaw.Substring(0, 8);
                    DualSep = sepRaw;
                    Prefix = Json.Str(d, "prefix", Prefix);
                    if (Prefix == null) Prefix = "";
                    IdleText = Json.Str(d, "idleText", IdleText);
                    if (IdleText == null) IdleText = "";
                    ShowTitle = Json.Bool(d, "showTitle", ShowTitle);
                    TitleMs = Clamp(Json.Int(d, "titleMs", TitleMs), 500, 20000);
                    PushLook = Json.Bool(d, "pushLook", PushLook);
                    int port = Json.Int(d, "httpPort", HttpPort);
                    if (port >= 1024 && port <= 65535) HttpPort = port;

                    var color = Json.AsObj(Get(d, "color"));
                    if (color != null)
                    {
                        R = Clamp(Json.Int(color, "r", R), 0, 255);
                        G = Clamp(Json.Int(color, "g", G), 0, 255);
                        B = Clamp(Json.Int(color, "b", B), 0, 255);
                    }
                    else
                    {
                        R = Clamp(Json.Int(d, "r", R), 0, 255);
                        G = Clamp(Json.Int(d, "g", G), 0, 255);
                        B = Clamp(Json.Int(d, "b", B), 0, 255);
                    }
                }
            }

            public static string ToJson()
            {
                var sb = new StringBuilder();
                lock (sync)
                {
                    sb.Append("{\"enabled\":").Append(Enabled ? "true" : "false");
                    sb.Append(",\"color\":{\"r\":").Append(R).Append(",\"g\":").Append(G).Append(",\"b\":").Append(B).Append("}");
                    sb.Append(",\"animation\":").Append(Animation);
                    sb.Append(",\"source\":").Append(Source);
                    sb.Append(",\"offsetMs\":").Append(OffsetMs);
                    sb.Append(",\"maxChars\":").Append(MaxChars);
                    sb.Append(",\"dual\":").Append(Dual);
                    sb.Append(",\"dualSep\":").Append(Json.Esc(DualSep));
                    sb.Append(",\"prefix\":").Append(Json.Esc(Prefix));
                    sb.Append(",\"idleText\":").Append(Json.Esc(IdleText));
                    sb.Append(",\"showTitle\":").Append(ShowTitle ? "true" : "false");
                    sb.Append(",\"titleMs\":").Append(TitleMs);
                    sb.Append(",\"httpPort\":").Append(HttpPort);
                    sb.Append(",\"pushLook\":").Append(PushLook ? "true" : "false");
                    sb.Append("}");
                }
                return sb.ToString();
            }

            public static void Save()
            {
                string path;
                try { path = FilePath(); } catch (Exception ex) { Log("配置保存失败：" + ex.Message); return; }
                try { File.WriteAllText(path, ToJson(), new UTF8Encoding(false)); }
                catch (Exception ex) { Log("配置保存失败：" + ex.Message); }
            }

            // 把设置推进时间轴引擎 + 设备外观
            public static void ApplyToEngine()
            {
                lock (tlLock)
                {
                    tlOffsetMs = OffsetMs;
                    tlMaxChars = MaxChars;
                    tlDual = Dual;
                    tlDualSep = NormalizeSep(DualSep);
                    tlPrefix = Prefix == null ? "" : Prefix;
                    tlIdle = IdleText == null ? "" : IdleText;
                    tlSource = (byte)(Source == 1 ? 0x0E : 0x00);
                    tlLastIndex = -2;
                    tlLastPushed = "\u0000";
                    LogLines = true;
                }
                if (!Enabled)
                {
                    lock (tlLock)
                    {
                        tlStarts = new int[0];
                        tlTexts = new string[0];
                        tlPlaying = false;
                        tlLastIndex = -2;
                    }
                    try { if (dev.IsOpen) dev.SendText(tlSource, "", textPacketMax, 40); } catch { }
                }
                if (PushLook) ApplyLook();
            }

            public static void ApplyLook()
            {
                try
                {
                    if (!dev.IsOpen) return;
                    dev.SetTheme(R, G, B);
                    dev.SetLyric(R, G, B, 0, true, Animation);
                }
                catch (Exception ex) { Log("写设备外观失败：" + ex.Message); }
            }
        }

        static double Dbl(Dictionary<string, object> d, string key, double def)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                if (v is double) return (double)v;
                if (v is string)
                {
                    double n;
                    if (double.TryParse((string)v, NumberStyles.Float, CultureInfo.InvariantCulture, out n)) return n;
                }
            }
            return def;
        }

        // ===================== 运行时状态 =====================
        static volatile bool brainStarted = false;
        static volatile bool tickerStarted = false;

        static volatile string wsState = "idle";   // idle / connecting / open / retry
        static volatile string wsUrl = "";
        static volatile string wsErr = "";
        static long wsLastMsgTicks = 0;
        static volatile WsClient wsCurrent = null;
        static string songName = "";
        static string songArtist = "";
        static string lastSongKey = "";
        static bool sawLyrics = false;

        // 换歌时的歌名展示：先把真实时间轴挂起，等 titleMs 再上
        static volatile bool pendingApply = false;
        static List<KeyValuePair<int, string>> pendingList = new List<KeyValuePair<int, string>>();
        static string[] pendingTrans = new string[0];
        static long pendingPos = 0;
        static long pendingTick = 0;
        static bool pendingPlaying = false;

        static long Tick()
        {
            return (long)(Environment.TickCount & 0x7FFFFFFF);
        }

        static long MsSince(long tick)
        {
            if (tick == 0) return -1;
            long now = Tick();
            long diff = now - tick;
            if (diff < 0) diff += 0x7FFFFFFF;
            return diff;
        }

        static void StartBrain()
        {
            if (brainStarted) return;
            brainStarted = true;
            Cfg.Load();
            Cfg.ApplyToEngine();
            StartTicker();
            StartHttp();
            var t = new Thread(BrainThread);
            t.IsBackground = true;
            t.Name = "brain";
            t.Start();
            var k = new Thread(DeviceKeeper);
            k.IsBackground = true;
            k.Name = "devkeeper";
            k.Start();
            Log("大脑启动：ws=" + (wsUrl.Length > 0 ? wsUrl : "(待连)") + " http=" + httpPortActual);
        }

        static void StartTicker()
        {
            if (tickerStarted) return;
            tickerStarted = true;
            var ticker = new Thread(TimelineThread);
            ticker.IsBackground = true;
            ticker.Name = "timeline";
            ticker.Start();
        }

        // ===================== MoeKoe 接口地址 =====================
        static string MoeKoeConfigPath()
        {
            try
            {
                string appdata = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string p = Path.Combine(Path.Combine(appdata, "moekoemusic"), "config.json");
                if (File.Exists(p)) return p;
                string p2 = Path.Combine(Path.Combine(appdata, "MoeKoeMusic"), "config.json");
                if (File.Exists(p2)) return p2;
            }
            catch { }
            return null;
        }

        static bool FindApiEndpoint(Dictionary<string, object> d, string trail, ref int port, ref string path)
        {
            if (d == null) return false;
            bool hit = false;
            bool looksApi = trail.ToLowerInvariant().Contains("api");
            int p = Json.Int(d, "port", 0);
            string pth = Json.Str(d, "wsPath", "");
            if (pth.Length == 0) pth = Json.Str(d, "path", "");
            if (p > 0 && p < 65536 && looksApi)
            {
                port = p;
                if (pth.Length > 0 && pth.StartsWith("/")) path = pth;
                return true;
            }
            foreach (var kv in d)
            {
                var child = kv.Value as Dictionary<string, object>;
                if (child == null) continue;
                if (FindApiEndpoint(child, trail + "/" + kv.Key, ref port, ref path)) hit = true;
            }
            return hit;
        }

        // ---------------- 接口地址候选 ----------------
        // MoeKoe 的 wsPath 会被「设置 → 接口」保存时改写（'/' 和 '/moekoe' 两种都见过），
        // 而早期版本只认配置文件里那一个 —— 一旦被改回 '/moekoe'，别的路径就再也连不上。
        // 这里把配置值 + 两个常见路径都排进候选，连不上就换下一个。
        static readonly List<string> epList = new List<string>();
        static int epCursor = 0;

        static void AddEp(string port, string path)
        {
            string key = port + "|" + (path == null ? "" : path);
            if (!epList.Contains(key)) epList.Add(key);
        }

        static void EnsureEndpoints()
        {
            lock (epList)
            {
                if (epList.Count > 0) return;
                string cfgPath = MoeKoeConfigPath();
                if (cfgPath != null)
                {
                    try
                    {
                        var root = Json.AsObj(Json.Parse(File.ReadAllText(cfgPath, Encoding.UTF8)));
                        int p = 0;
                        string pth = "";
                        if (root != null && FindApiEndpoint(root, "", ref p, ref pth) && p > 0)
                        {
                            AddEp(p.ToString(CultureInfo.InvariantCulture), pth.Length > 0 ? pth : "/");
                        }
                    }
                    catch (Exception ex) { Log("读 MoeKoe 配置失败：" + ex.Message); }
                }
                AddEp("6520", "/");
                AddEp("6520", "/moekoe");
                AddEp("6520", "");
            }
        }

        static void ResolveEndpoint(out int port, out string path)
        {
            EnsureEndpoints();
            port = 6520;
            path = "/moekoe";
            lock (epList)
            {
                if (epCursor < 0 || epCursor >= epList.Count) epCursor = 0;
                string[] parts = epList[epCursor].Split('|');
                int p;
                if (parts.Length > 0 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out p) && p > 0) port = p;
                if (parts.Length > 1) path = parts[1];
            }
        }

        static void NextEndpoint()
        {
            EnsureEndpoints();
            lock (epList)
            {
                epCursor++;
                if (epCursor >= epList.Count) epCursor = 0;
            }
        }

        static string EndpointSummary()
        {
            EnsureEndpoints();
            lock (epList)
            {
                var sb = new StringBuilder();
                for (int i = 0; i < epList.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    if (i == epCursor) sb.Append("*");
                    string[] parts = epList[i].Split('|');
                    sb.Append("ws://127.0.0.1:").Append(parts[0]).Append(parts.Length > 1 ? parts[1] : "");
                }
                return sb.ToString();
            }
        }

        // ===================== 极简 WebSocket 客户端 =====================
        internal sealed class WsClient : IDisposable
        {
            TcpClient tcp;
            NetworkStream ns;
            readonly object sendLock = new object();
            readonly Random rnd = new Random();

            public bool Connected { get { return tcp != null && tcp.Connected; } }

            public bool Connect(string host, int port, string path, int timeoutMs, out string err)
            {
                err = "";
                Close();
                try
                {
                    tcp = new TcpClient();
                    tcp.NoDelay = true;
                    IAsyncResult ar = tcp.BeginConnect(host, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(timeoutMs))
                    {
                        tcp.Close();
                        tcp = null;
                        err = "连接超时 " + host + ":" + port;
                        return false;
                    }
                    tcp.EndConnect(ar);
                    ns = tcp.GetStream();
                    ns.ReadTimeout = timeoutMs;
                    ns.WriteTimeout = 4000;

                    string key = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
                    string req = "GET " + path + " HTTP/1.1\r\n" +
                                 "Host: " + host + ":" + port + "\r\n" +
                                 "Upgrade: websocket\r\n" +
                                 "Connection: Upgrade\r\n" +
                                 "Sec-WebSocket-Key: " + key + "\r\n" +
                                 "Sec-WebSocket-Version: 13\r\n" +
                                 "Origin: http://127.0.0.1\r\n\r\n";
                    byte[] rb = Encoding.ASCII.GetBytes(req);
                    ns.Write(rb, 0, rb.Length);
                    ns.Flush();

                    var head = new MemoryStream();
                    while (head.Length < 16384)
                    {
                        int b = ns.ReadByte();
                        if (b < 0) break;
                        head.WriteByte((byte)b);
                        long n = head.Length;
                        if (n >= 4)
                        {
                            byte[] a = head.GetBuffer();
                            if (a[n - 4] == 13 && a[n - 3] == 10 && a[n - 2] == 13 && a[n - 1] == 10) break;
                        }
                    }
                    string resp = Encoding.ASCII.GetString(head.ToArray());
                    if (resp.IndexOf(" 101 ", StringComparison.Ordinal) < 0)
                    {
                        string firstLine = resp.Split('\n')[0].Trim();
                        err = "握手被拒：" + (firstLine.Length > 0 ? firstLine : "无响应");
                        Close();
                        return false;
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    err = ex.Message;
                    Close();
                    return false;
                }
            }

            int ReadByteTo(int ms)
            {
                ns.ReadTimeout = ms;
                int v = ns.ReadByte();
                if (v < 0) throw new IOException("连接已关闭");
                return v;
            }

            byte[] ReadExact(int n, int ms)
            {
                byte[] buf = new byte[n];
                int got = 0;
                while (got < n)
                {
                    ns.ReadTimeout = ms;
                    int r = ns.Read(buf, got, n - got);
                    if (r <= 0) throw new IOException("连接已关闭");
                    got += r;
                }
                return buf;
            }

            public string ReadMessage(int idleTimeoutMs, out bool timedOut, out string err)
            {
                timedOut = false;
                err = "";
                var acc = new MemoryStream();
                while (true)
                {
                    int b0;
                    try { b0 = ReadByteTo(idleTimeoutMs); }
                    catch (IOException ex)
                    {
                        if (IsTimeout(ex)) { timedOut = true; return null; }
                        err = ex.Message;
                        throw;
                    }
                    int b1 = ReadByteTo(15000);
                    int op = b0 & 0x0F;
                    bool fin = (b0 & 0x80) != 0;
                    bool masked = (b1 & 0x80) != 0;
                    long len = b1 & 0x7F;
                    if (len == 126)
                    {
                        int a = ReadByteTo(15000), b = ReadByteTo(15000);
                        len = (a << 8) | b;
                    }
                    else if (len == 127)
                    {
                        len = 0;
                        for (int i = 0; i < 8; i++) len = (len << 8) + (ReadByteTo(15000) & 0xFF);
                    }
                    byte[] mask = null;
                    if (masked) mask = ReadExact(4, 15000);
                    if (len > 8 * 1024 * 1024) throw new IOException("帧过大：" + len);
                    byte[] data = len > 0 ? ReadExact((int)len, 15000) : new byte[0];
                    if (masked) for (int i = 0; i < data.Length; i++) data[i] = (byte)(data[i] ^ mask[i & 3]);

                    if (op == 0x8) throw new IOException("服务端关闭连接");
                    if (op == 0x9) { try { SendFrame(0xA, data); } catch { } continue; }
                    if (op == 0xA) continue;
                    acc.Write(data, 0, data.Length);
                    if (fin) return Encoding.UTF8.GetString(acc.ToArray());
                }
            }

            static bool IsTimeout(IOException ex)
            {
                var se = ex.InnerException as SocketException;
                if (se != null)
                {
                    if (se.SocketErrorCode == SocketError.TimedOut) return true;
                    if (se.ErrorCode == 10060 || se.ErrorCode == 10061) return true;
                }
                return ex.Message.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0;
            }

            public void SendText(string text)
            {
                SendFrame(0x1, Encoding.UTF8.GetBytes(text));
            }

            void SendFrame(int op, byte[] payload)
            {
                if (ns == null) return;
                lock (sendLock)
                {
                    var ms = new MemoryStream();
                    ms.WriteByte((byte)(0x80 | op));
                    int len = payload.Length;
                    if (len < 126) ms.WriteByte((byte)(0x80 | len));
                    else if (len <= 0xFFFF)
                    {
                        ms.WriteByte(0x80 | 126);
                        ms.WriteByte((byte)(len >> 8));
                        ms.WriteByte((byte)(len & 0xFF));
                    }
                    else
                    {
                        ms.WriteByte(0x80 | 127);
                        for (int i = 7; i >= 0; i--) ms.WriteByte((byte)(((long)len >> (8 * i)) & 0xFF));
                    }
                    byte[] mask = new byte[4];
                    rnd.NextBytes(mask);
                    ms.Write(mask, 0, 4);
                    for (int i = 0; i < len; i++) ms.WriteByte((byte)(payload[i] ^ mask[i & 3]));
                    byte[] arr = ms.ToArray();
                    ns.Write(arr, 0, arr.Length);
                    ns.Flush();
                }
            }

            public void Close()
            {
                try { if (ns != null) ns.Close(); } catch { }
                try { if (tcp != null) tcp.Close(); } catch { }
                ns = null;
                tcp = null;
            }

            public void Dispose()
            {
                Close();
            }
        }

        // ===================== 大脑主循环 =====================
        static void BrainThread()
        {
            while (true)
            {
                try
                {
                    int port;
                    string path;
                    ResolveEndpoint(out port, out path);
                    string url = "ws://127.0.0.1:" + port + path;
                    wsUrl = url;
                    wsState = "connecting";
                    var ws = new WsClient();
                    string err;
                    if (!ws.Connect("127.0.0.1", port, path, 2500, out err))
                    {
                        wsState = "retry";
                        wsErr = err + "（" + url + "）";
                        ws.Dispose();
                        Log("接口连不上：" + url + " —— " + err + "，换下一个地址");
                        NextEndpoint();
                        Thread.Sleep(600);
                        continue;
                    }
                    wsState = "open";
                    wsErr = "";
                    wsCurrent = ws;
                    Log("接口已连上：" + url);
                    wsLastMsgTicks = 0;
                    sawLyrics = false;
                    try
                    {
                        Pump(ws);
                    }
                    finally
                    {
                        wsCurrent = null;
                        ws.Dispose();
                    }
                    wsState = "retry";
                    Log("接口断开，2 秒后重连");
                }
                catch (Exception ex)
                {
                    wsState = "retry";
                    wsErr = ex.Message;
                    Log("接口异常：" + ex.Message);
                }
                Thread.Sleep(2000);
            }
        }

        static void Pump(WsClient ws)
        {
            while (true)
            {
                bool timedOut;
                string err;
                string msg = ws.ReadMessage(2000, out timedOut, out err);
                if (msg == null)
                {
                    if (timedOut)
                    {
                        CheckPending();
                        Watchdog();
                        continue;
                    }
                    return;
                }
                wsLastMsgTicks = Tick();
                try { HandleMessage(msg); }
                catch (Exception ex) { Log("消息处理失败：" + ex.Message); }
                CheckPending();
            }
        }

        static void HandleMessage(string json)
        {
            var top = Json.AsObj(Json.Parse(json));
            if (top == null) return;
            string type = Json.Str(top, "type", "");
            var data = Json.AsObj(Get(top, "data"));
            if (type == "welcome")
            {
                Log("MoeKoe 接口握手完成");
                return;
            }
            if (type == "lyrics")
            {
                OnLyrics(data);
                return;
            }
            if (type == "playerState")
            {
                bool playing = Json.Bool(data, "isPlaying", true);
                double t = Dbl(data, "currentTime", 0);
                long pos = (long)Math.Round(t * 1000);
                if (Cfg.Enabled) SyncEngine(pos, playing);
                return;
            }
        }

        static void OnLyrics(Dictionary<string, object> data)
        {
            if (data == null) return;
            double t = Dbl(data, "currentTime", 0);
            long pos = (long)Math.Round(t * 1000);
            if (pos < 0) pos = 0;

            string krc = "";
            object rawLyrics = Get(data, "lyricsData");
            if (rawLyrics is string) krc = (string)rawLyrics;

            var song = Json.AsObj(Get(data, "currentSong"));
            string name = song != null ? Json.Str(song, "name", "") : "";
            string artist = song != null ? Json.Str(song, "author", "") : "";
            string id = song != null ? Json.Str(song, "id", Json.Str(song, "hash", "")) : "";
            if (name.Length == 0) name = songName;
            if (artist.Length == 0) artist = songArtist;

            string key = id + "|" + name + "|" + artist + "|" + krc.Length + "|" + (krc.Length > 0 ? krc.GetHashCode().ToString(CultureInfo.InvariantCulture) : "");
            if (!sawLyrics) sawLyrics = true;

            if (key != lastSongKey)
            {
                lastSongKey = key;
                songName = name;
                songArtist = artist;
                var list = ParseLyrics(krc);
                var trans = ParseTranslation(krc, list);
                Log("换歌：" + name + " / " + artist + "，歌词 " + list.Count + " 行" +
                    (Cfg.Dual != 0 ? "，翻译 " + CountFilled(trans) + " 行，模式 " + Cfg.Dual : ""));
                if (Cfg.Enabled)
                {
                    if (Cfg.ShowTitle && name.Length > 0 && list.Count > 0)
                    {
                        pendingList = list;
                        pendingTrans = trans;
                        pendingPos = pos;
                        pendingTick = Tick();
                        pendingPlaying = true;
                        pendingApply = true;
                        PushTitle(name, artist);
                    }
                    else
                    {
                        pendingApply = false;
                        ApplyTimeline(list, trans, pos, true);
                    }
                }
                return;
            }

            songName = name;
            songArtist = artist;
            if (!Cfg.Enabled) return;
            if (!pendingApply) SyncEngine(pos, true);
        }

        static void PushTitle(string name, string artist)
        {
            string title = name;
            if (artist.Length > 0) title = name + " - " + artist;
            var list = new List<KeyValuePair<int, string>>();
            list.Add(new KeyValuePair<int, string>(0, title));
            ApplyTimeline(list, 0, false);
        }

        static void CheckPending()
        {
            if (!pendingApply) return;
            if (MsSince(pendingTick) < Cfg.TitleMs) return;
            pendingApply = false;
            long pos = pendingPos + MsSince(pendingTick);
            ApplyTimeline(pendingList, pendingTrans, pos, pendingPlaying);
        }

        static void Watchdog()
        {
            long age = MsSince(wsLastMsgTicks);
            if (age > 4000 && tlPlaying)
            {
                lock (tlLock)
                {
                    tlBaseMs = CurrentPosMs();
                    tlPlaying = false;
                    tlSyncWall = DateTime.UtcNow;
                }
            }
        }

        static void SyncEngine(long pos, bool playing)
        {
            lock (tlLock)
            {
                long cur = CurrentPosMs();
                if (Math.Abs(cur - pos) > 400 || tlPlaying != playing)
                {
                    tlBaseMs = pos;
                    tlSyncWall = DateTime.UtcNow;
                    tlPlaying = playing;
                }
            }
        }

        static void ApplyTimeline(List<KeyValuePair<int, string>> list, long posMs, bool playing)
        {
            ApplyTimeline(list, null, posMs, playing);
        }

        static void ApplyTimeline(List<KeyValuePair<int, string>> list, string[] trans, long posMs, bool playing)
        {
            if (list == null) list = new List<KeyValuePair<int, string>>();
            int[] starts = new int[list.Count];
            string[] texts = new string[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                starts[i] = list[i].Key;
                texts[i] = list[i].Value;
            }
            string[] seconds = new string[texts.Length];
            if (trans != null)
            {
                for (int i = 0; i < seconds.Length; i++) seconds[i] = i < trans.Length ? (trans[i] == null ? "" : trans[i]) : "";
            }
            lock (tlLock)
            {
                tlStarts = starts;
                tlTexts = texts;
                tlSecond = seconds;
                tlBaseMs = posMs < 0 ? 0 : posMs;
                tlSyncWall = DateTime.UtcNow;
                tlPlaying = playing;
                tlLastIndex = -2;
                tlLastPushed = "\u0000";
                LogLines = true;
            }
        }

        // ===================== 歌词解析 =====================
        static readonly Regex RxKrc = new Regex(@"^\[(\d+),(\d+)\](.*)$");
        static readonly Regex RxLrc = new Regex(@"^\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\](.*)$");
        static readonly Regex RxTag = new Regex("<[^>]*>");

        static List<KeyValuePair<int, string>> ParseLyrics(string text)
        {
            var list = new List<KeyValuePair<int, string>>();
            if (string.IsNullOrEmpty(text)) return list;

            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim('\r', ' ', '\t');
                if (line.Length == 0) continue;
                string body = line;
                long start = -1;

                Match m = RxKrc.Match(body);
                if (m.Success)
                {
                    long.TryParse(m.Groups[1].Value, out start);
                    body = m.Groups[3].Value;
                }
                else
                {
                    Match m2 = RxLrc.Match(body);
                    if (m2.Success)
                    {
                        long mm, ss;
                        long.TryParse(m2.Groups[1].Value, out mm);
                        long.TryParse(m2.Groups[2].Value, out ss);
                        long frac = 0;
                        string f = m2.Groups[3].Value;
                        if (f.Length > 0) long.TryParse(f.PadRight(3, '0').Substring(0, 3), out frac);
                        start = mm * 60000 + ss * 1000 + frac;
                        body = m2.Groups[4].Value;
                    }
                }

                if (start < 0) continue;
                body = RxTag.Replace(body, "");
                body = body.Trim();
                if (body.Length == 0) continue;
                list.Add(new KeyValuePair<int, string>((int)start, body));
            }

            list.Sort(delegate(KeyValuePair<int, string> a, KeyValuePair<int, string> b) { return a.Key.CompareTo(b.Key); });
            return list;
        }

        // ===================== 翻译行（KRC 的 [language:base64]） =====================
        static readonly Regex RxLang = new Regex(@"\[language:([A-Za-z0-9+/=]+)\]");

        static object FindLyricContent(object node, int wantType)
        {
            if (node == null) return null;
            var d = node as Dictionary<string, object>;
            if (d != null)
            {
                object lc;
                if (d.TryGetValue("lyricContent", out lc) && lc != null)
                {
                    int t = Json.Int(d, "type", -1);
                    if (wantType < 0 || t == wantType) return lc;
                }
                foreach (var kv in d)
                {
                    object hit = FindLyricContent(kv.Value, wantType);
                    if (hit != null) return hit;
                }
                return null;
            }
            var list = node as List<object>;
            if (list != null)
            {
                foreach (var e in list)
                {
                    object hit = FindLyricContent(e, wantType);
                    if (hit != null) return hit;
                }
            }
            return null;
        }

        static void FlattenStrings(object node, List<string> outp)
        {
            if (node == null) return;
            if (node is string) { outp.Add((string)node); return; }
            var list = node as List<object>;
            if (list != null)
            {
                foreach (var e in list) FlattenStrings(e, outp);
                return;
            }
            var d = node as Dictionary<string, object>;
            if (d != null) foreach (var kv in d) FlattenStrings(kv.Value, outp);
        }

        static string CleanTrans(string s)
        {
            if (s == null) return "";
            s = RxTag.Replace(s, "");
            return s.Trim();
        }

        static int CountFilled(string[] a)
        {
            if (a == null) return 0;
            int c = 0;
            foreach (var s in a) if (!string.IsNullOrEmpty(s)) c++;
            return c;
        }

        // 返回与歌词行等长的翻译数组，没有的填空串
        static string[] ParseTranslation(string krc, List<KeyValuePair<int, string>> lines)
        {
            int n = lines == null ? 0 : lines.Count;
            if (n == 0) return new string[0];
            var trans = new string[n];
            try
            {
                Match m = RxLang.Match(krc == null ? "" : krc);
                if (!m.Success) return trans;
                string b64 = m.Groups[1].Value;
                int pad = b64.Length % 4;
                if (pad != 0) b64 += new string('=', 4 - pad);
                byte[] raw = Convert.FromBase64String(b64);
                string json = Encoding.UTF8.GetString(raw);
                object root = Json.Parse(json);
                object lc = FindLyricContent(root, 1);
                if (lc == null) lc = FindLyricContent(root, -1);
                if (lc == null) return trans;

                var flat = new List<string>();
                FlattenStrings(lc, flat);
                if (flat.Count == 0) return trans;

                if (flat.Count == n * 2)
                {
                    for (int i = 0; i < n; i++) trans[i] = CleanTrans(flat[i * 2 + 1]);
                }
                else if (flat.Count == n)
                {
                    for (int i = 0; i < n; i++) trans[i] = CleanTrans(flat[i]);
                }
                else
                {
                    int k = 0;
                    for (int i = 0; i < n && k < flat.Count; i++, k++) trans[i] = CleanTrans(flat[k]);
                }

                // 翻译和原文一样就当没有，免得双行重复两遍
                for (int i = 0; i < n; i++)
                {
                    if (string.IsNullOrEmpty(trans[i])) continue;
                    if (string.Equals(trans[i], lines[i].Value, StringComparison.Ordinal)) trans[i] = "";
                }
            }
            catch (Exception ex) { Log("翻译解析失败：" + ex.Message); }
            return trans;
        }


        // ===================== 设备看守 =====================
        static readonly object devLock = new object();
        static string lastKeeperErr = "";

        static void DeviceKeeper()
        {
            while (true)
            {
                try
                {
                    if (Cfg.Enabled && !dev.IsOpen)
                    {
                        lock (devLock)
                        {
                            if (!dev.IsOpen)
                            {
                                string msg;
                                if (dev.Open(out msg))
                                {
                                    lastKeeperErr = "";
                                    Log("音箱已连上：" + msg + (dev.Verified ? "" : "（没回握手，设备被别的程序占着？）"));
                                    ProbeTextLimits();
                                    Cfg.ApplyLook();
                                    ResetTimelineCursor();
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (ex.Message != lastKeeperErr)
                    {
                        lastKeeperErr = ex.Message;
                        Log("音箱连接失败：" + ex.Message);
                    }
                }
                Thread.Sleep(3000);
            }
        }

        // ===================== 本地 HTTP 控制口 =====================
        static TcpListener httpListener;
        static volatile int httpPortActual = 0;

        static void StartHttp()
        {
            int want = Cfg.HttpPort;
            for (int i = 0; i < 8; i++)
            {
                int port = want + i;
                try
                {
                    var l = new TcpListener(IPAddress.Loopback, port);
                    l.Start();
                    httpListener = l;
                    httpPortActual = port;
                    break;
                }
                catch { }
            }
            if (httpListener == null) { Log("控制口起不来：7788-7795 都被占用"); return; }
            var t = new Thread(HttpLoop);
            t.IsBackground = true;
            t.Name = "http";
            t.Start();
            Log("控制口 http://127.0.0.1:" + httpPortActual);
        }

        static void HttpLoop()
        {
            while (true)
            {
                try
                {
                    TcpClient c = httpListener.AcceptTcpClient();
                    var t = new Thread(delegate() { HandleClient(c); });
                    t.IsBackground = true;
                    t.Start();
                }
                catch (Exception ex)
                {
                    Log("控制口异常：" + ex.Message);
                    Thread.Sleep(500);
                }
            }
        }

        static void HandleClient(TcpClient c)
        {
            try
            {
                c.NoDelay = true;
                c.ReceiveTimeout = 6000;
                c.SendTimeout = 6000;
                NetworkStream s = c.GetStream();
                var head = new MemoryStream();
                while (head.Length < 32768)
                {
                    int b = s.ReadByte();
                    if (b < 0) break;
                    head.WriteByte((byte)b);
                    long n = head.Length;
                    if (n >= 4)
                    {
                        byte[] a = head.GetBuffer();
                        if (a[n - 4] == 13 && a[n - 3] == 10 && a[n - 2] == 13 && a[n - 1] == 10) break;
                    }
                }
                string htxt = Encoding.UTF8.GetString(head.ToArray());
                string[] lines = htxt.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                if (lines.Length == 0 || lines[0].Length == 0) { c.Close(); return; }

                string[] parts = lines[0].Split(' ');
                string method = parts.Length > 0 ? parts[0] : "GET";
                string url = parts.Length > 1 ? parts[1] : "/";
                int q = url.IndexOf('?');
                if (q >= 0) url = url.Substring(0, q);
                if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                {
                    int k = url.IndexOf('/', 7);
                    url = k >= 0 ? url.Substring(k) : "/";
                }

                int contentLen = 0;
                foreach (string h in lines)
                {
                    if (h.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                    {
                        int.TryParse(h.Substring(15).Trim(), out contentLen);
                    }
                }
                // /update 收的是插件包二进制，上限放到 16MB；其余接口照旧 256KB
                int maxBody = url == "/update" ? 16 * 1024 * 1024 : 262144;
                if (contentLen < 0 || contentLen > maxBody) contentLen = 0;
                byte[] rawBody = null;
                string body = "";
                if (contentLen > 0)
                {
                    byte[] buf = new byte[contentLen];
                    int got = 0;
                    while (got < contentLen)
                    {
                        int r = s.Read(buf, got, contentLen - got);
                        if (r <= 0) break;
                        got += r;
                    }
                    body = Encoding.UTF8.GetString(buf, 0, got);
                    if (got == contentLen) rawBody = buf;
                    else
                    {
                        rawBody = new byte[got];
                        Array.Copy(buf, rawBody, got);
                    }
                }

                bool preflight = method == "OPTIONS";
                int code = 200;
                string resp;
                if (preflight) resp = "";
                else if (url == "/update" && method == "POST") resp = Updater.InstallRaw(rawBody, out code);
                else resp = Route(method, url, body, out code);

                byte[] outb = Encoding.UTF8.GetBytes(resp);
                var sb = new StringBuilder();
                sb.Append("HTTP/1.1 ").Append(code).Append(" ").Append(code == 200 ? "OK" : "Bad Request").Append("\r\n");
                sb.Append("Content-Type: application/json; charset=utf-8\r\n");
                sb.Append("Access-Control-Allow-Origin: *\r\n");
                sb.Append("Access-Control-Allow-Headers: *\r\n");
                sb.Append("Access-Control-Allow-Methods: GET,POST,OPTIONS\r\n");
                sb.Append("Cache-Control: no-store\r\n");
                sb.Append("Content-Length: ").Append(outb.Length).Append("\r\n");
                sb.Append("Connection: close\r\n\r\n");
                byte[] hb = Encoding.ASCII.GetBytes(sb.ToString());
                s.Write(hb, 0, hb.Length);
                if (outb.Length > 0) s.Write(outb, 0, outb.Length);
                s.Flush();
                Thread.Sleep(5);
                c.Close();
            }
            catch (Exception ex)
            {
                Log("HTTP 处理失败：" + ex.Message);
                try { c.Close(); } catch { }
            }
        }

        static string Route(string method, string url, string body, out int code)
        {
            code = 200;
            if (url == "/status" || url == "/" || url == "/state") return StatusJson();
            if (url == "/open" || url == "/reconnect")
            {
                string msg;
                bool ok = dev.Open(out msg);
                if (ok) { ProbeTextLimits(); Cfg.ApplyLook(); ResetTimelineCursor(); }
                return "{\"ok\":" + (ok ? "true" : "false") + ",\"message\":" + Json.Esc(msg) + "}";
            }
            if (url == "/test")
            {
                string text = "PixelBar OK";
                int src = tlSource;
                try
                {
                    var d = Json.AsObj(Json.Parse(body));
                    if (d != null)
                    {
                        text = Json.Str(d, "text", text);
                        src = Json.Int(d, "source", src);
                    }
                }
                catch { }
                int t0 = Environment.TickCount;
                if (!dev.IsOpen)
                {
                    string omsg = "";
                    bool opened = false;
                    try { opened = dev.Open(out omsg); } catch (Exception ex) { omsg = ex.Message; }
                    if (!opened)
                        return "{\"ok\":false,\"error\":\"音箱没连上\",\"errorDetail\":" + Json.Esc(dev.LastError.Length > 0 ? dev.LastError : omsg) +
                               ",\"elapsedMs\":" + (Environment.TickCount - t0) + "}";
                    ProbeTextLimits();
                    Cfg.ApplyLook();
                    ResetTimelineCursor();
                }
                int tOpen = Environment.TickCount;
                int sent = dev.SendText((byte)src, text, textPacketMax, 40);
                int tSend = Environment.TickCount;
                // 发完回读一次 E7：设备回了 text_byte_length，说明帧真被它吃下了，
                // 屏还是不亮就是「显示层」的问题（源不对 / 被 TempoHub 抢 / 屏关着）。
                byte[] back = null;
                string backErr = "";
                try { Thread.Sleep(150); back = dev.QueryText(); }
                catch (Exception ex) { backErr = ex.Message; }
                return "{\"ok\":true,\"packets\":" + sent +
                       ",\"elapsedMs\":" + (Environment.TickCount - t0) +
                       ",\"connectMs\":" + (tOpen - t0) +
                       ",\"sendMs\":" + (tSend - tOpen) +
                       ",\"source\":" + src +
                       ",\"verified\":" + (dev.Verified ? "true" : "false") +
                       ",\"text\":" + Json.Esc(text) +
                       ",\"readback\":" + Json.Esc(back == null ? "" : Json.Hex(back)) +
                       ",\"readbackError\":" + Json.Esc(backErr) +
                       ",\"totalMs\":" + (Environment.TickCount - t0) + "}";
            }
            if (url == "/query")
            {
                EnsureOpen();
                byte[] data = dev.QueryText();
                return "{\"ok\":true,\"hex\":" + Json.Esc(data == null ? "" : Json.Hex(data)) + "}";
            }
            if (url == "/config")
            {
                if (method == "POST" && body.Length > 0)
                {
                    try
                    {
                        var d = Json.AsObj(Json.Parse(body));
                        if (d == null) { code = 400; return "{\"ok\":false,\"error\":\"body 不是对象\"}"; }
                        Cfg.MergeFrom(d);
                        Cfg.Save();
                        Cfg.ApplyToEngine();
                        Log("配置已更新：" + Cfg.ToJson());
                    }
                    catch (Exception ex)
                    {
                        code = 400;
                        return "{\"ok\":false,\"error\":" + Json.Esc(ex.Message) + "}";
                    }
                }
                return "{\"ok\":true,\"config\":" + Cfg.ToJson() + "}";
            }
            if (url == "/ws")
            {
                var ws = wsCurrent;
                if (ws == null) return "{\"ok\":false,\"error\":\"接口没连上\"}";
                if (body.Length == 0) { code = 400; return "{\"ok\":false,\"error\":\"body 为空\"}"; }
                try { ws.SendText(body); return "{\"ok\":true,\"sent\":" + Json.Esc(body) + "}"; }
                catch (Exception ex) { return "{\"ok\":false,\"error\":" + Json.Esc(ex.Message) + "}"; }
            }
            if (url == "/diagnose") return DiagnoseJson();
            if (url == "/log")
            {
                return "{\"ok\":true,\"log\":" + Json.Esc(TailLog(4000)) + "}";
            }
            code = 404;
            return "{\"ok\":false,\"error\":\"未知路径 " + url + "\"}";
        }


        // 一键自检：把「能不能用」的每一环都摊开，省得靠猜
        static string DiagnoseJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"version\":").Append(Json.Esc(HostVersion));
            sb.Append(",\"os\":").Append(Json.Esc(Environment.OSVersion.VersionString));
            sb.Append(",\"is64\":").Append(IntPtr.Size == 8 ? "true" : "false");
            sb.Append(",\"dotnet\":").Append(Json.Esc(Environment.Version.ToString()));
            sb.Append(",\"pid\":").Append(Process.GetCurrentProcess().Id);
            sb.Append(",\"httpPort\":").Append(httpPortActual);

            string exe = "";
            long exeSize = 0;
            try
            {
                exe = System.Reflection.Assembly.GetEntryAssembly().Location;
                if (File.Exists(exe)) exeSize = new FileInfo(exe).Length;
            }
            catch { }
            sb.Append(",\"exe\":{\"path\":").Append(Json.Esc(exe)).Append(",\"size\":").Append(exeSize).Append("}");

            string cfgPath = "";
            bool cfgWritable = false;
            try
            {
                cfgPath = Cfg.FilePath();
                string probe = cfgPath + ".writetest";
                File.WriteAllText(probe, "1");
                File.Delete(probe);
                cfgWritable = true;
            }
            catch { }
            sb.Append(",\"config\":{\"path\":").Append(Json.Esc(cfgPath)).Append(",\"writable\":").Append(cfgWritable ? "true" : "false").Append("}");

            string mk = MoeKoeConfigPath();
            sb.Append(",\"moekoe\":{\"config\":").Append(Json.Esc(mk == null ? "" : mk));
            sb.Append(",\"found\":").Append(mk == null ? "false" : "true").Append("}");

            int port;
            string path;
            ResolveEndpoint(out port, out path);
            sb.Append(",\"api\":{\"state\":").Append(Json.Esc(wsState));
            sb.Append(",\"url\":").Append(Json.Esc("ws://127.0.0.1:" + port + path));
            sb.Append(",\"ageMs\":").Append(MsSince(wsLastMsgTicks));
            sb.Append(",\"error\":").Append(Json.Esc(wsErr));
            sb.Append(",\"candidates\":").Append(Json.Esc(EndpointSummary())).Append("}");

            sb.Append(",\"device\":{\"connected\":").Append(dev.IsOpen ? "true" : "false");
            sb.Append(",\"verified\":").Append(dev.Verified ? "true" : "false");
            sb.Append(",\"product\":").Append(Json.Esc(dev.Product));
            sb.Append(",\"outLen\":").Append(dev.OutLen);
            sb.Append(",\"textMax\":").Append(PixelBar.textMaxChars);
            sb.Append(",\"source\":").Append(Cfg.Source);
            sb.Append(",\"error\":").Append(Json.Esc(dev.LastError)).Append("}");

            sb.Append(",\"lyrics\":{\"seen\":").Append(sawLyrics ? "true" : "false");
            sb.Append(",\"lines\":").Append(tlStarts.Length);
            sb.Append(",\"index\":").Append(tlLastIndex);
            sb.Append(",\"song\":").Append(Json.Esc(songName)).Append("}");
            sb.Append(",\"packetMax\":").Append(textPacketMax);
            sb.Append(",\"hint\":").Append(Json.Esc(Hint()));

            // 人话结论
            sb.Append(",\"checks\":[");
            bool first = true;
            Action<string, bool, string> add = delegate(string name, bool ok, string detail)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"name\":").Append(Json.Esc(name));
                sb.Append(",\"ok\":").Append(ok ? "true" : "false");
                sb.Append(",\"detail\":").Append(Json.Esc(detail)).Append("}");
            };
            add("本地组件", exeSize > 10000, exeSize > 0 ? exe + "（" + exeSize + " 字节）" : "未找到自身程序文件，插件目录可能已被移动或被安全软件删除");
            add("配置文件", cfgWritable, cfgWritable ? cfgPath : "配置目录不可写：" + cfgPath);
            add("MoeKoe 安装", mk != null, mk != null ? mk : "未找到 MoeKoe 的 config.json，可能未安装或安装位置不同");
            add("MoeKoe 接口", wsState == "open", wsState == "open" ? "已连上 " + wsUrl : "未连接（" + wsState + "）：" + wsErr + "；请在「设置 → 接口」将 API 模式设为「开」");
            add("音箱", dev.IsOpen && dev.Verified,
                !dev.IsOpen ? "未检测到设备：请连接 USB，并退出 TempoHub 等占用设备的程序"
                : (dev.Verified ? (dev.Product.Length > 0 ? dev.Product : "已连接") : "设备能打开但没回应握手（被 TempoHub / 其它歌词程序占用，或选错了 HID 通道）：" + dev.LastError));
            add("歌词数据", sawLyrics, sawLyrics ? songName + "（" + tlStarts.Length + " 行）" : "尚未收到歌词数据，请播放带歌词的歌曲");
            sb.Append("]}");
            return sb.ToString();
        }

        static string TailLog(int chars)
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pixelbar-debug.log");
                if (!File.Exists(path)) return "";
                string text = File.ReadAllText(path, Encoding.UTF8);
                if (text.Length <= chars) return text;
                return text.Substring(text.Length - chars);
            }
            catch { return ""; }
        }

        static string Hint()
        {
            if (!Cfg.Enabled) return "disabled";
            if (wsState != "open") return "no-api";
            if (!dev.IsOpen) return "no-device";
            if (!dev.Verified) return "unverified";
            if (tlStarts.Length == 0) return "no-lyrics";
            if (MsSince(wsLastMsgTicks) > 5000) return "idle";
            return "ok";
        }

        static string StatusJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"host\":\"running\",\"version\":").Append(Json.Esc(HostVersion));
            sb.Append(",\"pid\":").Append(Process.GetCurrentProcess().Id);
            sb.Append(",\"httpPort\":").Append(httpPortActual);
            sb.Append(",\"hint\":").Append(Json.Esc(Hint()));
            sb.Append(",\"device\":{\"connected\":").Append(dev.IsOpen ? "true" : "false");
            sb.Append(",\"verified\":").Append(dev.Verified ? "true" : "false");
            sb.Append(",\"product\":").Append(Json.Esc(dev.Product));
            sb.Append(",\"path\":").Append(Json.Esc(dev.Path));
            sb.Append(",\"outLen\":").Append(dev.OutLen);
            sb.Append(",\"textMax\":").Append(PixelBar.textMaxChars);
            sb.Append(",\"source\":").Append(Cfg.Source);
            sb.Append(",\"error\":").Append(Json.Esc(dev.LastError)).Append("}");
            sb.Append(",\"ws\":{\"state\":").Append(Json.Esc(wsState));
            sb.Append(",\"url\":").Append(Json.Esc(wsUrl));
            sb.Append(",\"ageMs\":").Append(MsSince(wsLastMsgTicks));
            sb.Append(",\"error\":").Append(Json.Esc(wsErr));
            sb.Append(",\"lyrics\":").Append(sawLyrics ? "true" : "false").Append("}");
            sb.Append(",\"song\":{\"name\":").Append(Json.Esc(songName));
            sb.Append(",\"artist\":").Append(Json.Esc(songArtist)).Append("}");
            sb.Append(",\"engine\":{\"lines\":").Append(tlStarts.Length);
            sb.Append(",\"index\":").Append(tlLastIndex);
            sb.Append(",\"pos\":").Append(CurrentPosMs());
            sb.Append(",\"playing\":").Append(tlPlaying ? "true" : "false");
            sb.Append(",\"last\":").Append(Json.Esc(tlLastPushed)).Append("}");
            sb.Append(",\"config\":").Append(Cfg.ToJson());
            sb.Append(",\"log\":").Append(Json.Esc(TailLog(1500)));
            sb.Append("}");
            return sb.ToString();
        }
    }
}
