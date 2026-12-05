// PixelBarHost.exe — EDIFIER 花再 Halo PixelBar 本地 HID 桥
// 由 MoeKoe Music 插件的 native host 机制拉起，走 stdin/stdout JSON Lines。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace PixelBarHost
{
    internal static class Json
    {
        public static object Parse(string s)
        {
            int i = 0;
            return ParseValue(s, ref i);
        }

        static void Ws(string s, ref int i)
        {
            while (i < s.Length)
            {
                char c = s[i];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') i++;
                else break;
            }
        }

        static object ParseValue(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{') return ParseObject(s, ref i);
            if (c == '[') return ParseArray(s, ref i);
            if (c == '"') return ParseString(s, ref i);
            if (c == 't') { i += 4; return true; }
            if (c == 'f') { i += 5; return false; }
            if (c == 'n') { i += 4; return null; }
            return ParseNumber(s, ref i);
        }

        static Dictionary<string, object> ParseObject(string s, ref int i)
        {
            var d = new Dictionary<string, object>();
            i++;
            while (i < s.Length)
            {
                Ws(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return d; }
                if (i >= s.Length) break;
                if (s[i] != '"') { i++; continue; }
                string key = ParseString(s, ref i);
                Ws(s, ref i);
                if (i < s.Length && s[i] == ':') i++;
                object v = ParseValue(s, ref i);
                d[key] = v;
                Ws(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; return d; }
            }
            return d;
        }

        static List<object> ParseArray(string s, ref int i)
        {
            var list = new List<object>();
            i++;
            while (i < s.Length)
            {
                Ws(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return list; }
                list.Add(ParseValue(s, ref i));
                Ws(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; return list; }
                break;
            }
            return list;
        }

        static string ParseString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++; // "
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c == '\\')
                {
                    if (i >= s.Length) break;
                    char e = s[i++];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case '/': sb.Append('/'); break;
                        case '\\': sb.Append('\\'); break;
                        case '"': sb.Append('"'); break;
                        case 'u':
                            if (i + 4 <= s.Length)
                            {
                                int code = int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                                sb.Append((char)code);
                                i += 4;
                            }
                            break;
                        default: sb.Append(e); break;
                    }
                    continue;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        static object ParseNumber(string s, ref int i)
        {
            int start = i;
            if (i < s.Length && (s[i] == '-' || s[i] == '+')) i++;
            while (i < s.Length && ((s[i] >= '0' && s[i] <= '9') || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || s[i] == '-' || s[i] == '+')) i++;
            string raw = s.Substring(start, i - start);
            double v;
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return 0.0;
        }

        public static string Esc(string s)
        {
            if (s == null) return "\"\"";
            var sb = new StringBuilder(s.Length + 8);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        // ---- 取值助手 ----
        public static Dictionary<string, object> AsObj(object v)
        {
            return v as Dictionary<string, object>;
        }

        public static string Str(Dictionary<string, object> d, string key, string def = "")
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                if (v is string) return (string)v;
                if (v is bool) return ((bool)v) ? "true" : "false";
                if (v is double) return ((double)v).ToString(CultureInfo.InvariantCulture);
                return v.ToString();
            }
            return def;
        }

        public static int Int(Dictionary<string, object> d, string key, int def)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                if (v is double) return (int)Math.Round((double)v);
                if (v is string)
                {
                    int n;
                    if (int.TryParse((string)v, out n)) return n;
                }
                if (v is bool) return ((bool)v) ? 1 : 0;
            }
            return def;
        }

        public static bool Bool(Dictionary<string, object> d, string key, bool def)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                if (v is bool) return (bool)v;
                if (v is double) return ((double)v) != 0;
                if (v is string) return ((string)v) == "true" || ((string)v) == "1";
            }
            return def;
        }

        public static string Hex(byte[] data)
        {
            if (data == null) return "";
            var sb = new StringBuilder(data.Length * 3);
            for (int i = 0; i < data.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(data[i].ToString("X2"));
            }
            return sb.ToString();
        }

        public static byte[] FromHex(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return new byte[0];
            var sb = new StringBuilder();
            foreach (char c in hex)
            {
                if (Uri.IsHexDigit(c)) sb.Append(c);
            }
            string clean = sb.ToString();
            if (clean.Length % 2 != 0) clean = clean.Substring(0, clean.Length - 1);
            var outp = new byte[clean.Length / 2];
            for (int i = 0; i < outp.Length; i++)
                outp[i] = byte.Parse(clean.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return outp;
        }
    }

    internal sealed class DeviceInfo
    {
        public string Path = "";
        public int VendorId, ProductId, UsagePage, Usage, OutLen, InLen, FeatureLen;
        public string Product = "";
        public string Serial = "";
    }

    internal sealed class PixelBar : IDisposable
    {
        [DllImport("hid.dll")]
        static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll")]
        static extern bool HidD_GetAttributes(IntPtr h, ref HIDD_ATTRIBUTES attrs);
        [DllImport("hid.dll")]
        static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr data);
        [DllImport("hid.dll")]
        static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")]
        static extern int HidP_GetCaps(IntPtr data, ref HIDP_CAPS caps);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)]
        static extern bool HidD_GetProductString(IntPtr h, StringBuilder buf, int len);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)]
        static extern bool HidD_GetSerialNumberString(IntPtr h, StringBuilder buf, int len);
        [DllImport("hid.dll")]
        static extern bool HidD_SetOutputReport(IntPtr h, byte[] buf, int len);

        [DllImport("setupapi.dll", CharSet = CharSet.Auto, SetLastError = true)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr parent, int flags);
        [DllImport("setupapi.dll", CharSet = CharSet.Auto, SetLastError = true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr devInfo, IntPtr devInfoData, ref Guid classGuid, int index, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", CharSet = CharSet.Auto, SetLastError = true)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr devInfo, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, int detailSize, ref int required, IntPtr devInfoData);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr devInfo);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteFile(IntPtr h, byte[] buf, int len, out int written, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(IntPtr h, byte[] buf, int len, out int read, IntPtr overlapped);

        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        const int DIGCF_PRESENT = 0x02;
        const int DIGCF_DEVICEINTERFACE = 0x10;
        const uint GENERIC_READ = 0x80000000;
        const uint GENERIC_WRITE = 0x40000000;
        const uint FILE_SHARE_READ = 0x01;
        const uint FILE_SHARE_WRITE = 0x02;
        const uint OPEN_EXISTING = 3;

        public const ushort EdifierVid = 0x2D99;

        IntPtr h = IntPtr.Zero;          // 写句柄
        IntPtr hRead = IntPtr.Zero;      // 读句柄（和写分开，见 OpenOne 的注释）
        Thread reader;
        volatile bool running;
        readonly object ioLock = new object();
        readonly object replyLock = new object();
        readonly ManualResetEventSlim replyEvent = new ManualResetEventSlim(false);
        byte replyCmd;
        byte[] replyPayload = new byte[0];
        bool hasReply;

        public int OutLen = 64;
        public int InLen = 64;
        public string Path = "";
        public int VendorId, ProductId, UsagePage, Usage;
        public string Product = "";
        public string LastError = "";
        public bool IsOpen { get { return h != IntPtr.Zero; } }
        public bool Verified = false;                 // 握手回过包，说明这条通道真的通
        int writeFails = 0;
        // 设备自报的单行字数上限（E7 回复第 2 字节），0 = 还不知道
        internal static volatile int textMaxChars = 0;

        // ---------- 枚举 ----------
        public static List<DeviceInfo> Enumerate()
        {
            var list = new List<DeviceInfo>();
            Guid hidGuid;
            HidD_GetHidGuid(out hidGuid);
            IntPtr set = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return list;

            var did = new SP_DEVICE_INTERFACE_DATA();
            did.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));

            for (int index = 0; ; index++)
            {
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, index, ref did)) break;
                int required = 0;
                SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, ref required, IntPtr.Zero);
                if (required <= 0) continue;
                IntPtr detail = Marshal.AllocHGlobal(required);
                try
                {
                    Marshal.WriteInt32(detail, 0, IntPtr.Size == 8 ? 8 : 6);
                    if (!SetupDiGetDeviceInterfaceDetail(set, ref did, detail, required, ref required, IntPtr.Zero)) continue;
                    string path = Marshal.PtrToStringAuto(IntPtr.Add(detail, 4));
                    if (string.IsNullOrEmpty(path)) continue;

                    IntPtr handle = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                        IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                    if (handle == new IntPtr(-1)) continue;
                    try
                    {
                        var attrs = new HIDD_ATTRIBUTES();
                        attrs.Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES));
                        if (!HidD_GetAttributes(handle, ref attrs)) continue;

                        var info = new DeviceInfo();
                        info.Path = path;
                        info.VendorId = attrs.VendorID;
                        info.ProductId = attrs.ProductID;

                        IntPtr preparsed;
                        if (HidD_GetPreparsedData(handle, out preparsed))
                        {
                            try
                            {
                                var caps = new HIDP_CAPS();
                                if (HidP_GetCaps(preparsed, ref caps) == 0x00110000)
                                {
                                    info.Usage = caps.Usage;
                                    info.UsagePage = caps.UsagePage;
                                    info.InLen = caps.InputReportByteLength;
                                    info.OutLen = caps.OutputReportByteLength;
                                    info.FeatureLen = caps.FeatureReportByteLength;
                                }
                            }
                            finally { HidD_FreePreparsedData(preparsed); }
                        }

                        var nameBuf = new StringBuilder(256);
                        if (HidD_GetProductString(handle, nameBuf, 256)) info.Product = nameBuf.ToString();
                        var serialBuf = new StringBuilder(256);
                        if (HidD_GetSerialNumberString(handle, serialBuf, 256)) info.Serial = serialBuf.ToString();

                        list.Add(info);
                    }
                    finally { CloseHandle(handle); }
                }
                finally { Marshal.FreeHGlobal(detail); }
            }
            SetupDiDestroyDeviceInfoList(set);
            return list;
        }

        // 挑选控制通道：VID 必须是漫步者；usage page 优先 0xFF14 / 0xFF24 且 usage==1
        public static List<DeviceInfo> Candidates()
        {
            var all = Enumerate();
            var mine = new List<DeviceInfo>();
            foreach (var d in all)
            {
                if (d.VendorId == EdifierVid) mine.Add(d);
            }
            mine.Sort((a, b) => Score(b).CompareTo(Score(a)));
            return mine;
        }

        static int Score(DeviceInfo d)
        {
            int s = 0;
            if (d.UsagePage == 0xFF14) s += 100;
            if (d.UsagePage == 0xFF24) s += 90;
            if (d.Usage == 1) s += 20;
            if (d.OutLen >= 64) s += 10;
            if (d.OutLen == 64 || d.OutLen == 65) s += 5;
            return s;
        }

        // ---------- 打开 / 关闭 ----------
        // 漫步者一串 HID 接口里只有一条吃协议帧（通常是 usage page 0xFF14 / usage 1）。
        // 光看 CreateFile 成不成没用：灯效、音频控制接口也能打开，写进去毫无反应。
        // 所以打开后必须让 0x65 回一次包才算选中；全都不回，退回第一条能打开的并标记未验证。
        public bool Open(out string message)
        {
            Close();
            Verified = false;
            var candidates = Candidates();
            if (candidates.Count == 0)
            {
                message = "未找到漫步者像素屏（VID 2D99）。请确认音箱已通过 USB 连接电脑，并退出 EDIFIER TempoHub。";
                LastError = message;
                return false;
            }

            DeviceInfo fallback = null;
            string openErr = "";
            // 最多试 3 条通道：漫步者会挂一串 HID 接口，全试一遍要十秒，
            // 用户点「测试」等不起。Score 已经把最像的排在前面了。
            int tried = 0;
            foreach (var d in candidates)
            {
                if (tried++ >= 3) break;
                if (!OpenOne(d, out openErr)) continue;

                byte[] hello = null;
                try { hello = Handshake(600); } catch { }
                if (hello != null && hello.Length > 0)
                {
                    Verified = true;
                    LastError = "";
                    message = "已连接 " + Product + " (VID " + VendorId.ToString("X4") + " / PID " + ProductId.ToString("X4") + ")";
                    return true;
                }

                LastError = "通道能打开但设备没有回应（0x65）：多半被 TempoHub 或其它歌词程序占着";
                if (fallback == null) fallback = d;
                Close();
            }

            if (fallback != null && OpenOne(fallback, out openErr))
            {
                Verified = false;
                message = "已连上 " + Product + "，但设备没回应握手。若屏幕没反应，关掉 TempoHub / 其它歌词程序后点「重新连接」。";
                return true;
            }

            message = openErr.Length > 0 ? openErr
                : "已找到漫步者设备，但无法打开通道（可能被 TempoHub 或其它歌词程序占用）。请关闭占用程序后重试。";
            LastError = message;
            return false;
        }

        bool OpenOne(DeviceInfo d, out string message)
        {
            message = "";
            IntPtr handle = CreateFile(d.Path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (handle == new IntPtr(-1))
            {
                message = "打不开 " + d.Path + "（错误码 " + Marshal.GetLastWin32Error() + "）";
                return false;
            }

            h = handle;

            // Windows 在「同步」句柄上把 I/O 串行化：读线程一挂在 ReadFile 上（设备没数据时
            // 一挂就是几十秒），同一个句柄的 WriteFile 就得排队 —— 表现就是「点了测试没反应，
            // 过一会儿字才冒出来」。所以读单独开一个句柄，写永远不用等读。
            IntPtr readHandle = CreateFile(d.Path, GENERIC_READ | GENERIC_WRITE,
                FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (readHandle == new IntPtr(-1)) readHandle = IntPtr.Zero;   // 打不开就退回共用句柄
            hRead = readHandle;
            OutLen = d.OutLen > 0 ? d.OutLen : 64;
            InLen = d.InLen > 0 ? d.InLen : 64;
            Path = d.Path;
            VendorId = d.VendorId;
            ProductId = d.ProductId;
            UsagePage = d.UsagePage;
            Usage = d.Usage;
            Product = d.Product;
            writeFails = 0;

            running = true;
            reader = new Thread(ReadLoop);
            reader.IsBackground = true;
            reader.Start();
            return true;
        }

        public void Close()
        {
            running = false;
            if (hRead != IntPtr.Zero && hRead != h)
            {
                try { CloseHandle(hRead); } catch { }
            }
            hRead = IntPtr.Zero;
            if (h != IntPtr.Zero)
            {
                try { CloseHandle(h); } catch { }
                h = IntPtr.Zero;
            }
            try { replyEvent.Set(); } catch { }
            reader = null;
        }

        public void Dispose() { Close(); }

        void ReadLoop()
        {
            byte[] buf = new byte[Math.Max(InLen, 64)];
            IntPtr rh = hRead != IntPtr.Zero ? hRead : h;
            while (running && h != IntPtr.Zero)
            {
                int read = 0;
                bool ok;
                try { ok = ReadFile(rh, buf, buf.Length, out read, IntPtr.Zero); }
                catch { break; }
                if (!ok)
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err == 1167 || err == 6 || err == 8)
                    {
                        LastError = "设备已断开（" + err + "）";
                        break;
                    }
                    Thread.Sleep(30);
                    continue;
                }
                if (read < 6) continue;

                int off = 0;
                while (off + 6 <= read && !(buf[off] == 0x2F && buf[off + 1] == 0xBB && buf[off + 2] == 0xEC)) off++;
                if (off + 6 > read) continue;

                byte cmd = buf[off + 3];
                int plen = (buf[off + 4] << 8) | buf[off + 5];
                if (plen < 0 || off + 6 + plen > read) plen = read - off - 6;
                if (plen < 0) plen = 0;
                byte[] payload = new byte[plen];
                Array.Copy(buf, off + 6, payload, 0, plen);

                lock (replyLock)
                {
                    replyCmd = cmd;
                    replyPayload = payload;
                    hasReply = true;
                }
                replyEvent.Set();
            }
        }

        // ---------- 组帧 ----------
        public static byte[] BuildFrame(byte cmd, byte[] payload)
        {
            if (payload == null) payload = new byte[0];
            if (payload.Length > 57) throw new ArgumentException("payload 超过 57 字节");
            var data = new byte[64];
            data[0] = 0x2E;
            data[1] = 0xAA;
            data[2] = 0xEC;
            data[3] = cmd;
            data[4] = (byte)((payload.Length >> 8) & 0xFF);
            data[5] = (byte)(payload.Length & 0xFF);
            Array.Copy(payload, 0, data, 6, payload.Length);
            int sum = 0;
            for (int i = 1; i < 6 + payload.Length; i++) sum += data[i];
            data[6 + payload.Length] = (byte)(sum & 0xFF);
            return data;
        }

        // 有些固件的输出报告带 1 字节 Report ID（OutputReportByteLength = 65），
        // 直接把 64 字节帧写进去，首字节 0x2E 会被当成 Report ID 丢掉，设备一声不响。
        // 这里按报告长度自动补前导 0。
        void WriteFrame(byte[] frame)
        {
            int len = OutLen > 0 ? OutLen : 64;
            int off = len - frame.Length;
            if (off < 0) off = 0;
            if (off > 1) off = 1;
            var buf = new byte[len];
            Array.Copy(frame, 0, buf, off, Math.Min(frame.Length, len - off));
            // 设备卡住时不要无限等：等 1.5 秒还不放锁就报「设备忙」，
            // 让 HTTP 请求和界面立刻拿到结果，而不是一起挂死。
            if (!Monitor.TryEnter(ioLock, 1500))
                throw new IOException("设备忙：上一次写入还没返回（设备可能没响应，拔插一下 USB）");
            try
            {
                int written = 0;
                bool ok = false;
                try
                {
                    ok = WriteFile(h, buf, len, out written, IntPtr.Zero);
                    if (!ok || written != len)
                    {
                        ok = HidD_SetOutputReport(h, buf, len);
                        written = ok ? len : 0;
                    }
                }
                catch { ok = false; }

                if (ok)
                {
                    writeFails = 0;
                    return;
                }

                writeFails++;
                int err = Marshal.GetLastWin32Error();
                if (writeFails >= 3)
                {
                    LastError = "写入设备连续失败（错误码 " + err + "），已断开重连";
                    writeFails = 0;
                    try { Close(); } catch { }
                }
                throw new IOException("写入 HID 失败，错误码 " + err + "（len=" + len + " off=" + off + "）");
            }
            finally { Monitor.Exit(ioLock); }
        }

        byte[] WaitReply(byte expect, int timeoutMs)
        {
            int start = Environment.TickCount;
            while (true)
            {
                int remain = timeoutMs - (Environment.TickCount - start);
                if (remain <= 0) return null;
                if (!replyEvent.Wait(remain)) return null;
                lock (replyLock)
                {
                    if (!hasReply)
                    {
                        replyEvent.Reset();
                        continue;
                    }
                    byte cmd = replyCmd;
                    byte[] payload = replyPayload;
                    hasReply = false;
                    replyEvent.Reset();
                    if (cmd == expect || expect == 0) return payload;
                }
            }
        }

        public byte[] Command(byte cmd, byte[] payload, int timeoutMs, bool expectReply)
        {
            if (!IsOpen) throw new InvalidOperationException("设备未连接");
            byte[] frame = BuildFrame(cmd, payload);
            lock (replyLock)
            {
                hasReply = false;
                replyEvent.Reset();
            }
            WriteFrame(frame);
            if (!expectReply) return null;
            return WaitReply(cmd, timeoutMs);
        }

        // ---------- 业务动作 ----------
        public byte[] Handshake(int timeout)
        {
            // 刚打开的句柄偶尔吃掉第一帧，重试一次比直接判死可靠
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    byte[] r = Command(0x65, new byte[0], Math.Max(400, timeout / (attempt + 1)), true);
                    if (r != null) return r;
                }
                catch { }
                if (!IsOpen) return null;
                if (attempt == 0) Thread.Sleep(80);
            }
            return null;
        }

        public string DeviceName()
        {
            byte[] p = Command(0xC9, new byte[0], 1200, true);
            if (p == null) return "";
            return Encoding.UTF8.GetString(p).TrimEnd('\0');
        }

        public int SendText(byte source, string text, int chunkBytes, int delayMs)
        {
            if (text == null) text = "";
            byte[] all = Encoding.UTF8.GetBytes(text);
            if (all.Length > 255) all = TrimToByteLength(text, 255);
            int total = all.Length;

            var chunks = new List<byte[]>();
            var cur = new List<byte>();
            int count = 0;
            for (int i = 0; i < text.Length; i++)
            {
                string piece;
                char c = text[i];
                if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    piece = new string(new[] { c, text[i + 1] });
                    i++;
                }
                else piece = c.ToString();

                byte[] bytes = Encoding.UTF8.GetBytes(piece);
                if (count + bytes.Length > chunkBytes && cur.Count > 0)
                {
                    chunks.Add(cur.ToArray());
                    cur.Clear();
                    count = 0;
                }
                foreach (byte b in bytes) cur.Add(b);
                count += bytes.Length;
            }
            chunks.Add(cur.ToArray());

            // 若整段超过 255 字节被截断，这里只发能放下的部分
            int sent = 0;
            foreach (byte[] chunk in chunks)
            {
                if (sent + chunk.Length > total) break;
                var payload = new byte[2 + chunk.Length];
                payload[0] = source;
                payload[1] = (byte)total;
                Array.Copy(chunk, 0, payload, 2, chunk.Length);
                Command(0xE8, payload, 300, false);
                sent += chunk.Length;
                if (delayMs > 0) Thread.Sleep(delayMs);
            }
            return chunks.Count;
        }

        static byte[] TrimToByteLength(string text, int maxBytes)
        {
            var sb = new StringBuilder();
            int n = 0;
            for (int i = 0; i < text.Length; i++)
            {
                string piece;
                char c = text[i];
                if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    piece = new string(new[] { c, text[i + 1] });
                    i++;
                }
                else piece = c.ToString();
                int len = Encoding.UTF8.GetByteCount(piece);
                if (n + len > maxBytes) break;
                sb.Append(piece);
                n += len;
            }
            return Encoding.UTF8.GetBytes(sb.ToString());
        }

        public byte[] QueryText()
        {
            return Command(0xE7, new byte[] { 0x00 }, 1200, true);
        }

        public byte[] QueryPixel()
        {
            return Command(0xEE, new byte[0], 1200, true);
        }

        public byte[] QueryLight()
        {
            return Command(0x6A, new byte[] { 0x00 }, 1200, true);
        }

        public void SetTheme(int r, int g, int b)
        {
            Command(0xEF, new byte[] { 0x03, (byte)r, (byte)g, (byte)b }, 600, false);
        }

        public void SetLyric(int r, int g, int b, int group, bool enabled, int animation)
        {
            byte action = animation >= 0 ? (byte)0x01 : (byte)0x02;
            byte anim = animation >= 0 ? (byte)animation : (byte)0xFF;
            byte applyFlag = animation >= 0 ? (byte)0x00 : (byte)0xFF;
            Command(0xEF, new byte[]
            {
                action, (byte)r, (byte)g, (byte)b, (byte)group, 0x00,
                (byte)(enabled ? 1 : 0), applyFlag, anim
            }, 600, false);
        }

        public void SetScene(int r, int g, int b, int group, int mode, int option0, int option1, int option2)
        {
            Command(0xEF, new byte[]
            {
                0x01, (byte)r, (byte)g, (byte)b, (byte)group, (byte)mode,
                (byte)option0, (byte)option1, (byte)option2
            }, 600, false);
        }

        public void SetLight(int group, int effect, int r, int g, int b, int brightness, int speed)
        {
            Command(0x6B, new byte[]
            {
                (byte)group, (byte)effect, (byte)r, (byte)g, (byte)b, (byte)brightness, (byte)speed
            }, 600, false);
        }
    }

    internal static partial class Program
    {
        static PixelBar dev = new PixelBar();
        static readonly object outLock = new object();

        static void Emit(string json)
        {
            lock (outLock)
            {
                Console.Out.Write(json);
                Console.Out.Write('\n');
                Console.Out.Flush();
            }
        }

        static readonly object logLock = new object();

        static void Log(string text)
        {
            try { Console.Error.Write("[pixelbar] " + text + "\n"); Console.Error.Flush(); } catch { }
            // 同时落一份文件：MoeKoe 起的隐藏进程没有可见控制台，出问题只能靠这个看
            try
            {
                lock (logLock)
                {
                    string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pixelbar-debug.log");
                    try { if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024) File.Delete(path); } catch { }
                    File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + text + "\r\n");
                }
            }
            catch { }
        }

        static Mutex singleInstance = null;

        static void Main(string[] args)
        {
            // 更新器模式：由上一个版本的自己拉起，等它退出后替换插件目录（此时 exe 才不被锁）
            if (args.Length > 0 && args[0] == "--apply-update")
            {
                Environment.Exit(Updater.RunApply(args));
                return;
            }

            Log("启动 pid=" + System.Diagnostics.Process.GetCurrentProcess().Id + " os=" + Environment.OSVersion.VersionString);
            try
            {
                var utf8 = new UTF8Encoding(false);
                var stdout = new StreamWriter(Console.OpenStandardOutput(), utf8);
                stdout.AutoFlush = true;
                Console.SetOut(stdout);
                Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
            }
            catch { }

            if (args.Length > 0 && args[0] == "--probe") { Probe(); return; }
            if (args.Length > 0 && args[0] == "--demo")
            {
                Demo(args.Length > 1 ? args[1] : "PixelBar OK 大肥鱼");
                return;
            }
            if (args.Length > 0 && args[0] == "--help")
            {
                Console.WriteLine("PixelBarHost.exe             stdio JSON Lines 模式（由 MoeKoe 插件调用）");
                Console.WriteLine("PixelBarHost.exe --standalone 不接 stdio，只跑大脑 + 本地控制口");
                Console.WriteLine("PixelBarHost.exe --probe     列出所有漫步者 HID 通道");
                Console.WriteLine("PixelBarHost.exe --demo 文本 直接往像素屏推一行歌词");
                return;
            }
            if (args.Length > 0 && args[0] == "--standalone")
            {
                bool createdNew2 = true;
                try { singleInstance = new Mutex(true, "MoeKoePixelBarHost", out createdNew2); }
                catch { }
                if (!createdNew2)
                {
                    Console.WriteLine("已经有一个 PixelBarHost 在跑。");
                    return;
                }
                StartBrain();
                Console.WriteLine("控制口 http://127.0.0.1:" + httpPortActual + "/status，Ctrl+C 结束");
                Thread.Sleep(Timeout.Infinite);
                return;
            }

            // 防呆：一个音箱同时只能被一个进程写，插件重载时可能起第二份，直接让后来者退出
            bool createdNew = true;
            try { singleInstance = new Mutex(true, "MoeKoePixelBarHost", out createdNew); }
            catch { createdNew = true; }
            if (!createdNew)
            {
                Log("已经有一个 PixelBarHost 在跑，这次退出（免得两个进程抢同一个音箱）");
                try { Console.WriteLine("{\"type\":\"ready\",\"version\":\"" + HostVersion + "\",\"duplicate\":true}"); } catch { }
                return;
            }

            StartBrain();
            StdioLoop();
            GC.KeepAlive(singleInstance);
        }

        static void Probe()
        {
            var all = PixelBar.Enumerate();
            Console.WriteLine("HID 设备总数：" + all.Count);
            foreach (var d in all)
            {
                bool mine = d.VendorId == PixelBar.EdifierVid;
                Console.WriteLine(string.Format("{0} VID={1:X4} PID={2:X4} usagePage=0x{3:X4} usage={4} out={5} in={6} {7}",
                    mine ? "[漫步者]" : "        ", d.VendorId, d.ProductId, d.UsagePage, d.Usage,
                    d.OutLen, d.InLen, d.Product));
                if (mine) Console.WriteLine("        " + d.Path);
            }
            if (all.Count == 0) Console.WriteLine("（一个 HID 都没枚举到，权限或驱动问题）");
        }

        static void Demo(string text)
        {
            string msg;
            if (!dev.Open(out msg))
            {
                Console.WriteLine("打开失败：" + msg);
                return;
            }
            Console.WriteLine(msg);
            byte[] hello = dev.Handshake(1500);
            Console.WriteLine("握手 0x65 回复：" + (hello == null ? "无" : Json.Hex(hello)));
            Console.WriteLine("设备名 0xC9：" + dev.DeviceName());
            dev.SetTheme(0, 200, 255);
            dev.SetLyric(0, 200, 255, 0, true, 1);
            Thread.Sleep(200);
            int n = dev.SendText(0x0E, text, textPacketMax, 60);
            Console.WriteLine("已发送歌词（" + n + " 包）：" + text);
            dev.Close();
        }

        static void StdioLoop()
        {
            var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            StartTicker();
            Emit("{\"type\":\"ready\",\"version\":\"" + HostVersion + "\"}");

            string line;
            while ((line = stdin.ReadLine()) != null)
            {
                if (line.Trim().Length == 0) continue;
                object parsed;
                try { parsed = Json.Parse(line); }
                catch (Exception ex) { Log("JSON 解析失败：" + ex.Message); continue; }

                var top = Json.AsObj(parsed);
                if (top == null) continue;

                string type = Json.Str(top, "type", "");
                if (type == "shutdown")
                {
                    dev.Close();
                    Emit("{\"type\":\"bye\"}");
                    return;
                }

                Dictionary<string, object> payload = Json.AsObj(Get(top, "payload"));
                if (payload == null) payload = top;

                string id = Json.Str(payload, "id", "");
                Log("收到 " + Json.Str(payload, "cmd", Json.Str(payload, "action", "?")) + " id=" + id);
                string reply;
                try { reply = Dispatch(payload); }
                catch (Exception ex) { reply = "{\"ok\":false,\"error\":" + Json.Esc(ex.Message) + "}"; }

                string head = "{\"type\":\"result\",\"id\":" + Json.Esc(id) + ",";
                Emit(head + reply.TrimStart('{'));
            }

            dev.Close();
        }

        static object Get(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v)) return v;
            return null;
        }

        // ================= 歌词时间轴引擎 =================
        // 时序放在 exe 里跑：隐藏的 bridge 窗口会被 Electron 节流（定时器降到 1s），
        // 靠页面 setInterval 推歌词会明显滞后，所以这里自己算当前行。
        static readonly object tlLock = new object();
        static int[] tlStarts = new int[0];
        static string[] tlTexts = new string[0];
        static string[] tlSecond = new string[0];   // 第二行（翻译 / 下一句），双行模式用
        static int tlDual = 0;
        static string tlDualSep = "\n";
        static long tlBaseMs = 0;
        static DateTime tlSyncWall = DateTime.UtcNow;
        static volatile bool tlPlaying = false;
        static int tlOffsetMs = 0;
        static int tlMaxChars = 0;
        static string tlPrefix = "";
        static string tlIdle = "";
        static byte tlSource = 0x00;   // 0x00 = 自定义文字（兼容最好）；0x0E = 原生歌词，由 Cfg.ApplyToEngine 覆盖
        static int tlLastIndex = -2;
        static string tlLastPushed = "";
        static volatile bool tlRun = true;

        static long CurrentPosMs()
        {
            long pos = tlBaseMs + tlOffsetMs;
            if (tlPlaying) pos += (long)(DateTime.UtcNow - tlSyncWall).TotalMilliseconds;
            if (pos < 0) pos = 0;
            return pos;
        }

        static int FindIndex(long pos)
        {
            int[] starts = tlStarts;
            if (starts.Length == 0) return -1;
            if (pos < starts[0]) return -1;
            int lo = 0, hi = starts.Length - 1, ans = 0;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (starts[mid] <= pos) { ans = mid; lo = mid + 1; }
                else hi = mid - 1;
            }
            return ans;
        }

        static bool LogLines = true;

        // 第二行：按当前模式挑翻译 / 下一句
        static string PickSecond(int idx)
        {
            if (tlDual == 0 || idx < 0) return "";
            string tr = idx < tlSecond.Length ? tlSecond[idx] : null;
            if ((tlDual == 1 || tlDual == 3) && !string.IsNullOrEmpty(tr)) return tr;
            if (tlDual == 2 || tlDual == 3)
            {
                int next = idx + 1;
                if (next >= 0 && next < tlTexts.Length)
                {
                    string t = tlTexts[next];
                    if (!string.IsNullOrEmpty(t)) return t;
                }
            }
            return "";
        }

        static string Clip(string s, int max)
        {
            if (s == null) return "";
            s = s.Trim();
            if (max > 0 && s.Length > max) s = s.Substring(0, max);
            return s;
        }

        // 一行 / 两行拼成实际发出去的文本。设备只有一个文字槽，双行只能靠分隔符，
        // 固件不认换行就会显示成方块 —— 所以默认单行，双行是显式打开的实验项。
        static string ComposeText(string line, string second, int maxChars)
        {
            string a = Clip(tlPrefix + (line == null ? "" : line), maxChars);
            if (tlDual == 0) return a;
            string b = Clip(second, maxChars);
            if (b.Length == 0) return a;
            if (a.Length == 0) return b;
            string sep = tlDualSep;
            if (string.IsNullOrEmpty(sep)) sep = "\n";
            return a + sep + b;
        }

        internal static string NormalizeSep(string sep)
        {
            if (sep == null) return "\n";
            if (sep == "\\n" || sep == "\\r\\n") return "\n";
            if (sep.Length == 0) return "\n";
            if (sep.Length > 8) sep = sep.Substring(0, 8);
            return sep;
        }

        static void ResetTimelineCursor()
        {
            lock (tlLock) { tlLastIndex = -2; tlLastPushed = "\u0000"; LogLines = true; }
        }

        // 设备自报的字数上限当单行硬上限（超了固件可能整包丢掉）；
        // 自己在设置里填了更小的值，就以更小的为准。双行拼接不套这个上限——
        // 那是两行，强行按单行字数切会把两边都切残。
        static int EfMaxChars()
        {
            int devMax = PixelBar.textMaxChars;
            int cfg = tlMaxChars;
            if (tlDual == 0 && devMax >= 4)
            {
                if (cfg > 0) return Math.Min(cfg, devMax);
                return devMax;
            }
            return cfg;
        }

        static void TimelineThread()
        {
            while (tlRun)
            {
                Thread.Sleep(25);
                string text = null;
                try
                {
                    lock (tlLock)
                    {
                        long pos = CurrentPosMs();
                        int idx = tlStarts.Length == 0 ? -1 : FindIndex(pos);
                        string line;
                        string second = "";
                        if (tlStarts.Length == 0)
                        {
                            // 没歌词（纯音乐 / 取词失败）就把上一首的残影清掉，别让屏停在别人的歌词上
                            line = tlIdle;
                        }
                        else
                        {
                            line = idx >= 0 && idx < tlTexts.Length ? tlTexts[idx] : tlIdle;
                            second = PickSecond(idx);
                        }
                        if (line == null) line = "";
                        string cand = ComposeText(line, second, EfMaxChars());
                        if (idx == tlLastIndex && cand == tlLastPushed) continue;
                        tlLastIndex = idx;
                        tlLastPushed = cand;
                        text = cand;
                    }
                    if (dev.IsOpen)
                    {
                        int t0 = Environment.TickCount;
                        dev.SendText(tlSource, text, textPacketMax, 40);
                        int ms = Environment.TickCount - t0;
                        if (ms > 800) Log("推送慢：" + ms + "ms（" + text + "）");
                        if (LogLines) { Log("推送：" + text); LogLines = false; }
                    }
                }
                catch (Exception ex)
                {
                    Log("时间轴推送失败：" + ex.Message);
                }
            }
        }

        static string Dispatch(Dictionary<string, object> p)
        {
            string cmd = Json.Str(p, "cmd", null);
            if (cmd == null) cmd = Json.Str(p, "action", "status");
            switch (cmd)
            {
                case "ping": return "{\"ok\":true,\"pong\":true}";
                case "status": return StatusReport();
                case "devices": return DevicesReport();
                case "open":
                case "reconnect":
                {
                    string msg;
                    bool ok = dev.Open(out msg);
                    Log("open " + (ok ? "成功" : "失败") + "：" + msg);
                    if (!ok) return "{\"ok\":false,\"error\":" + Json.Esc(msg) + "}";
                    byte[] hello = dev.Handshake(1500);
                    ResetTimelineCursor();
                    string name = "";
                    try { name = dev.DeviceName(); } catch { }
                    return "{\"ok\":true,\"message\":" + Json.Esc(msg) +
                           ",\"handshake\":" + Json.Esc(hello == null ? "" : Json.Hex(hello)) +
                           ",\"deviceName\":" + Json.Esc(name) + "}";
                }
                case "close":
                    dev.Close();
                    return "{\"ok\":true}";
                case "name": return "{\"ok\":true,\"name\":" + Json.Esc(dev.DeviceName()) + "}";
                case "text":
                case "lyric":
                {
                    EnsureOpen();
                    string text = Json.Str(p, "text", "");
                    string src = Json.Str(p, "source", cmd == "lyric" ? "lyric" : "custom");
                    byte source = src == "custom" || src == "0" ? (byte)0x00 : (byte)0x0E;
                    int srcInt;
                    if (int.TryParse(src, out srcInt) && srcInt >= 0 && srcInt <= 255) source = (byte)srcInt;
                    int packets = dev.SendText(source, text, Json.Int(p, "chunk", textPacketMax), Json.Int(p, "delay", 55));
                    return "{\"ok\":true,\"packets\":" + packets + ",\"chars\":" + text.Length +
                           ",\"source\":" + source + "}";
                }
                case "mode":
                case "lyricon":
                {
                    EnsureOpen();
                    int r = Clamp(Json.Int(p, "r", 0), 0, 255);
                    int g = Clamp(Json.Int(p, "g", 200), 0, 255);
                    int b = Clamp(Json.Int(p, "b", 255), 0, 255);
                    int group = Clamp(Json.Int(p, "group", 0), 0, 255);
                    bool enabled = Json.Bool(p, "enabled", cmd == "lyricon");
                    int animation = Json.Int(p, "animation", -1);
                    dev.SetLyric(r, g, b, group, enabled, animation);
                    return "{\"ok\":true}";
                }
                case "lyricoff":
                    EnsureOpen();
                    dev.SetLyric(Json.Int(p, "r", 0), Json.Int(p, "g", 200), Json.Int(p, "b", 255),
                        Json.Int(p, "group", 0), false, -1);
                    return "{\"ok\":true}";
                case "theme":
                    EnsureOpen();
                    dev.SetTheme(Clamp(Json.Int(p, "r", 0), 0, 255), Clamp(Json.Int(p, "g", 200), 0, 255),
                        Clamp(Json.Int(p, "b", 255), 0, 255));
                    return "{\"ok\":true}";
                case "scene":
                    EnsureOpen();
                    dev.SetScene(Clamp(Json.Int(p, "r", 0), 0, 255), Clamp(Json.Int(p, "g", 200), 0, 255),
                        Clamp(Json.Int(p, "b", 255), 0, 255), Json.Int(p, "group", 0), Json.Int(p, "mode", 2),
                        Json.Int(p, "option0", 0), Json.Int(p, "option1", 0), Json.Int(p, "option2", 0));
                    return "{\"ok\":true}";
                case "light":
                    EnsureOpen();
                    dev.SetLight(Json.Int(p, "group", 0), Json.Int(p, "effect", 1),
                        Clamp(Json.Int(p, "r", 255), 0, 255), Clamp(Json.Int(p, "g", 255), 0, 255),
                        Clamp(Json.Int(p, "b", 255), 0, 255), Clamp(Json.Int(p, "brightness", 60), 0, 100),
                        Clamp(Json.Int(p, "speed", 1), 1, 10));
                    return "{\"ok\":true}";
                case "timeline":
                {
                    var lines = Get(p, "lines") as List<object>;
                    var starts = new List<int>();
                    var texts = new List<string>();
                    if (lines != null)
                    {
                        foreach (var raw in lines)
                        {
                            var item = raw as Dictionary<string, object>;
                            if (item == null) continue;
                            starts.Add(Json.Int(item, "s", 0));
                            texts.Add(Json.Str(item, "t", ""));
                        }
                    }
                    for (int i = 1; i < starts.Count; i++)
                    {
                        int key = starts[i]; string kt = texts[i]; int j = i - 1;
                        while (j >= 0 && starts[j] > key) { starts[j + 1] = starts[j]; texts[j + 1] = texts[j]; j--; }
                        starts[j + 1] = key; texts[j + 1] = kt;
                    }
                    string src = Json.Str(p, "source", "lyric");
                    byte source = src == "custom" || src == "0" ? (byte)0x00 : (byte)0x0E;
                    int srcInt;
                    if (int.TryParse(src, out srcInt) && srcInt >= 0 && srcInt <= 255) source = (byte)srcInt;
                    lock (tlLock)
                    {
                        tlStarts = starts.ToArray();
                        tlTexts = texts.ToArray();
                        tlSecond = new string[texts.Count];
                        tlBaseMs = Json.Int(p, "pos", 0);
                        tlOffsetMs = Json.Int(p, "offset", 0);
                        tlMaxChars = Json.Int(p, "maxChars", 0);
                        tlPrefix = Json.Str(p, "prefix", "");
                        tlIdle = Json.Str(p, "idle", "");
                        tlSource = source;
                        tlPlaying = Json.Bool(p, "playing", true);
                        tlSyncWall = DateTime.UtcNow;
                        tlLastIndex = -2;
                        tlLastPushed = "\u0000";
                        LogLines = true;
                    }
                    Log("timeline 行数=" + tlStarts.Length + " pos=" + tlBaseMs + " playing=" + tlPlaying);
                    if (Json.Bool(p, "applyLook", false))
                    {
                        EnsureOpen();
                        dev.SetLyric(Clamp(Json.Int(p, "r", 0), 0, 255), Clamp(Json.Int(p, "g", 200), 0, 255),
                            Clamp(Json.Int(p, "b", 255), 0, 255), Clamp(Json.Int(p, "group", 0), 0, 255),
                            true, Json.Int(p, "animation", -1));
                    }
                    return "{\"ok\":true,\"lines\":" + tlStarts.Length + "}";
                }
                case "sync":
                {
                    lock (tlLock)
                    {
                        tlBaseMs = Json.Int(p, "pos", 0);
                        tlOffsetMs = Json.Int(p, "offset", tlOffsetMs);
                        if (Json.Bool(p, "hasPlaying", false)) tlPlaying = Json.Bool(p, "playing", tlPlaying);
                        tlSyncWall = DateTime.UtcNow;
                    }
                    return "{\"ok\":true}";
                }
                case "pause":
                {
                    lock (tlLock) { tlBaseMs = CurrentPosMs(); tlPlaying = false; tlSyncWall = DateTime.UtcNow; }
                    return "{\"ok\":true}";
                }
                case "resume":
                {
                    lock (tlLock) { tlSyncWall = DateTime.UtcNow; tlPlaying = true; }
                    return "{\"ok\":true}";
                }
                case "stop":
                {
                    lock (tlLock) { tlPlaying = false; tlStarts = new int[0]; tlTexts = new string[0]; tlLastIndex = -2; tlLastPushed = "\u0000"; }
                    return "{\"ok\":true}";
                }
                case "engine":
                    return "{\"ok\":true,\"pos\":" + CurrentPosMs() + ",\"index\":" + tlLastIndex +
                           ",\"lines\":" + tlStarts.Length + ",\"playing\":" + (tlPlaying ? "true" : "false") +
                           ",\"last\":" + Json.Esc(tlLastPushed) + "}";
                case "update":
                {
                    int ucode;
                    return Updater.InstallFile(Json.Str(p, "path", ""), out ucode);
                }
                case "query":
                {
                    EnsureOpen();
                    string what = Json.Str(p, "what", "text");
                    byte[] data = null;
                    if (what == "pixel") data = dev.QueryPixel();
                    else if (what == "light") data = dev.QueryLight();
                    else if (what == "name") return "{\"ok\":true,\"name\":" + Json.Esc(dev.DeviceName()) + "}";
                    else data = dev.QueryText();
                    if (data == null) return "{\"ok\":false,\"error\":\"设备无回复\"}";
                    return "{\"ok\":true,\"hex\":" + Json.Esc(Json.Hex(data)) + ",\"text\":" + Json.Esc(DescribUtf8(data)) + "}";
                }
                case "raw":
                {
                    EnsureOpen();
                    int cmdByte = Json.Int(p, "cmdByte", 0x65);
                    byte[] payload = Json.FromHex(Json.Str(p, "hex", ""));
                    bool expect = Json.Bool(p, "expect", true);
                    byte[] reply = dev.Command((byte)cmdByte, payload, Json.Int(p, "timeout", 1200), expect);
                    return "{\"ok\":true,\"hex\":" + Json.Esc(reply == null ? "" : Json.Hex(reply)) + "}";
                }
                default:
                    return "{\"ok\":false,\"error\":" + Json.Esc("未知命令：" + cmd) + "}";
            }
        }

        static string DescribUtf8(byte[] data)
        {
            try
            {
                var sb = new StringBuilder();
                foreach (byte b in data)
                {
                    if (b >= 0x20 && b < 0x7F) sb.Append((char)b);
                    else if (b >= 0x80) sb.Append(Encoding.UTF8.GetString(new[] { b }));
                }
                return sb.ToString();
            }
            catch { return ""; }
        }

        static int Clamp(int v, int lo, int hi)
        {
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }

        static void EnsureOpen()
        {
            if (!dev.IsOpen)
            {
                string msg;
                if (!dev.Open(out msg)) throw new InvalidOperationException(msg);
                // Open 内部已经握过手了，这里再握一次只会让接口多等 1.5 秒
                ProbeTextLimits();
            }
        }

        static string StatusReport()
        {
            var sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"connected\":").Append(dev.IsOpen ? "true" : "false");
            sb.Append(",\"product\":").Append(Json.Esc(dev.Product));
            sb.Append(",\"path\":").Append(Json.Esc(dev.Path));
            sb.Append(",\"vid\":").Append(dev.VendorId);
            sb.Append(",\"pid\":").Append(dev.ProductId);
            sb.Append(",\"usagePage\":").Append(dev.UsagePage);
            sb.Append(",\"usage\":").Append(dev.Usage);
            sb.Append(",\"outLen\":").Append(dev.OutLen);
            sb.Append(",\"lastError\":").Append(Json.Esc(dev.LastError));
            sb.Append(",\"devices\":").Append(DevicesJson());
            sb.Append("}");
            return sb.ToString();
        }

        static string DevicesReport()
        {
            return "{\"ok\":true,\"devices\":" + DevicesJson() + "}";
        }

        static string DevicesJson()
        {
            var sb = new StringBuilder("[");
            var list = PixelBar.Enumerate();
            bool first = true;
            foreach (var d in list)
            {
                if (d.VendorId != PixelBar.EdifierVid) continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"vid\":").Append(d.VendorId)
                  .Append(",\"pid\":").Append(d.ProductId)
                  .Append(",\"usagePage\":").Append(d.UsagePage)
                  .Append(",\"usage\":").Append(d.Usage)
                  .Append(",\"outLen\":").Append(d.OutLen)
                  .Append(",\"product\":").Append(Json.Esc(d.Product))
                  .Append("}");
            }
            sb.Append("]");
            return sb.ToString();
        }
    }
}
