// GtaSub - 原生 PC 游戏字幕器（WASAPI 回环 -> GameSub 指纹引擎 -> 置顶 HUD）
// 依赖：E:\xl\Veyra\GameSub\{app, runtime, Radio_library_CHS.sqlite}
// 编译：csc /target:exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll GtaSub.cs

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class Win32
{
    [DllImport("user32.dll")] public static extern IntPtr SetProcessDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr hWnd, IntPtr hdcDst,
        ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO bmi, uint usage, out IntPtr bits, IntPtr hSection, uint offset);
    [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
    public static extern void CopyMemory(IntPtr dest, IntPtr src, IntPtr count);

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
        public int bmiColors;
    }
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        public const int SW_RESTORE = 9;
    public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("kernel32.dll")] public static extern bool FreeConsole();

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int CX, CY; public SIZE(int x, int y) { CX = x; CY = y; } }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const int WS_EX_TOPMOST = 0x00000008;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_NOREPEAT = 0x4000;
}

// ---------------- WASAPI 回环采集 ----------------

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
class MMDeviceEnumeratorComObject { }

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator
{
    int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
    int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    int GetDevice(string id, out IMMDevice device);
    int RegisterEndpointNotificationCallback(IntPtr client);
    int UnregisterEndpointNotificationCallback(IntPtr client);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice
{
    int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    int OpenPropertyStore(uint access, out IntPtr props);
    int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    int GetState(out uint state);
}

[ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioClient
{
    int Initialize(int shareMode, uint streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
    int GetBufferSize(out uint frames);
    int GetStreamLatency(out long latency);
    int GetCurrentPadding(out uint padding);
    int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closestMatch);
    int GetMixFormat(out IntPtr format);
    int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
    int Start();
    int Stop();
    int Reset();
    int SetEventHandle(IntPtr handle);
    int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
}

[ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioCaptureClient
{
    int GetBuffer(out IntPtr data, out uint numFrames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
    int ReleaseBuffer(uint numFrames);
    int GetNextPacketSize(out uint numFrames);
}

class SampleQueue
{
    float[] buf = new float[16000 * 4];
    int head, count;
    public int Channels = 1;           // 交错声道数，限流下限流时要整帧丢
    public int DropFlag;               // 丢过帧的时间轴断裂标记，交给发送侧补 GAP
    readonly object gate = new object();

    public void Clear()
    {
        lock (gate) { head = 0; count = 0; }
    }

    public int Count
    {
        get { lock (gate) return count; }
    }

    public void Add(float[] src, int n)
    {
        lock (gate)
        {
            if (count + n > buf.Length)
            {
                if (n > buf.Length) return;
                int need = count + n;
                int cap = buf.Length;
                while (cap < need) cap *= 2;
                var nb = new float[cap];
                for (int i = 0; i < count; i++) nb[i] = buf[(head + i) % buf.Length];
                buf = nb; head = 0;
            }
            for (int i = 0; i < n; i++) buf[(head + count + i) % buf.Length] = src[i];
            count += n;
            // 落后超过 2 秒就丢弃最旧的，避免雪崩（按整帧丢，否则声道会错位）
            int limit = 32000 * (Channels < 1 ? 1 : Channels);
            if (count > limit)
            {
                int ch = Channels < 1 ? 1 : Channels;
                int drop = count - limit;
                drop -= drop % ch;
                if (drop > 0)
                {
                    head = (head + drop) % buf.Length;
                    count -= drop;
                    System.Threading.Interlocked.Increment(ref DropFlag);
                }
            }
        }
    }

    public int Take(float[] dst, int want)
    {
        lock (gate)
        {
            if (count < want) return 0;
            for (int i = 0; i < want; i++) dst[i] = buf[(head + i) % buf.Length];
            head = (head + want) % buf.Length;
            count -= want;
            return want;
        }
    }
}

class Loopback : IDisposable
{
    public const int OutRate = 16000;
    public readonly SampleQueue Queue = new SampleQueue();

    IAudioClient client;
    IAudioCaptureClient capture;
    int channels = 2;
    int outCh = 1;
    public int Channels = 1;
    public int ChannelMask = 4;
    int srcRate = 48000;
    bool isFloat = true;
    Thread thread;
    volatile bool running;
    List<float> pending = new List<float>(65536);
    double phase;
    public long CapturedFrames;
    public long EmittedSamples;

    public bool Start(out string info)
    {
        info = null;
        try
        {
            var en = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
            IMMDevice dev;
            int hr = en.GetDefaultAudioEndpoint(0, 1, out dev);
            if (hr != 0) { info = "GetDefaultAudioEndpoint 0x" + hr.ToString("X8"); return false; }
            Guid iid = new Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
            object o;
            hr = dev.Activate(ref iid, 1, IntPtr.Zero, out o);
            if (hr != 0) { info = "Activate 0x" + hr.ToString("X8"); return false; }
            client = (IAudioClient)o;

            IntPtr pfmt;
            hr = client.GetMixFormat(out pfmt);
            if (hr != 0) { info = "GetMixFormat 0x" + hr.ToString("X8"); return false; }
            var fmt = (WAVEFORMATEX)Marshal.PtrToStructure(pfmt, typeof(WAVEFORMATEX));
            channels = fmt.nChannels; srcRate = (int)fmt.nSamplesPerSec;
            outCh = channels <= 8 ? channels : 1;
            Channels = outCh;
            Queue.Channels = outCh;
            ChannelMask = ReadChannelMask(pfmt, fmt, outCh);
            isFloat = fmt.wFormatTag == 3 || fmt.wFormatTag == 0xFFFE;
            if (!isFloat && fmt.wBitsPerSample != 16)
            {
                info = "不支持的采样格式 tag=" + fmt.wFormatTag + " bits=" + fmt.wBitsPerSample;
                return false;
            }

            const uint LOOPBACK = 0x00020000;
            hr = client.Initialize(0, LOOPBACK, 2000000, 0, pfmt, IntPtr.Zero);
            if (hr != 0) { info = "Initialize(loopback) 0x" + hr.ToString("X8"); return false; }

            Guid iidCap = new Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317");
            object oc;
            hr = client.GetService(ref iidCap, out oc);
            if (hr != 0) { info = "GetService 0x" + hr.ToString("X8"); return false; }
            capture = (IAudioCaptureClient)oc;

            hr = client.Start();
            if (hr != 0) { info = "Start 0x" + hr.ToString("X8"); return false; }

            running = true;
            thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "wasapi-loopback" };
            thread.Start();
            info = string.Format("{0} ch, {1} Hz, {2} bit{3}", channels, srcRate, fmt.wBitsPerSample,
                                 outCh == channels && srcRate > OutRate + 1000 ? "，抗混叠 6.8k" : "");
            return true;
        }
        catch (Exception ex)
        {
            info = ex.Message;
            return false;
        }
    }

    // 从 WAVEFORMATEXTENSIBLE 拿真实声道布局；worker 只接受 mask.bit_count()==channels
    static int ReadChannelMask(IntPtr pfmt, WAVEFORMATEX fmt, int ch)
    {
        if (fmt.wFormatTag == 0xFFFE && fmt.cbSize >= 22)
        {
            int m = Marshal.ReadInt32(pfmt, 18);
            if (m > 0 && (m & ~0x3FFFF) == 0 && CountBits(m) == ch) return m;
        }
        switch (ch)
        {
            case 1: return 0x4;    // 中置
            case 2: return 0x3;    // 左前 + 右前
            case 6: return 0x3F;   // 5.1
            case 8: return 0x63F;  // 7.1
        }
        return (1 << ch) - 1;
    }

    static int CountBits(int v)
    {
        int n = 0;
        while (v != 0) { n += v & 1; v = v >> 1; }
        return n;
    }

    // 降采样前必须低通，否则原采样率里高于目标奈奎斯特的能量会折返进人声频段
    // 六阶巴特沃斯 = 三级 RBJ biquad，幅度平坦、相位温和
    static void DesignLowpass(double fs, double fc, int stages,
                              out double[] b0, out double[] b1, out double[] b2,
                              out double[] a1, out double[] a2)
    {
        b0 = new double[stages]; b1 = new double[stages]; b2 = new double[stages];
        a1 = new double[stages]; a2 = new double[stages];
        double w0 = 2.0 * Math.PI * fc / fs;
        double cs = Math.Cos(w0), sn = Math.Sin(w0);
        double order = stages * 2.0;
        for (int k = 0; k < stages; k++)
        {
            double q = 1.0 / (2.0 * Math.Cos(Math.PI * (2 * k + 1) / (2.0 * order)));
            double al = sn / (2.0 * q);
            double a0 = 1.0 + al;
            b0[k] = (1.0 - cs) / 2.0 / a0;
            b1[k] = (1.0 - cs) / a0;
            b2[k] = b0[k];
            a1[k] = -2.0 * cs / a0;
            a2[k] = (1.0 - al) / a0;
        }
    }

    void Loop()
    {
        var scratch = new float[8192];
        var shrt = new short[8192];
        double step = srcRate / (double)OutRate;
        var emit = new float[4096];
        int emitN = 0;
        int ch = outCh;
        int inCh = channels;

        // 抗混叠：先在原采样率上低通到 6.8k，再插值降到 16k
        bool antialias = srcRate > OutRate + 1000 && inCh <= 8;
        double[] lb0 = null, lb1 = null, lb2 = null, la1 = null, la2 = null;
        double[] fs1 = null, fs2 = null;
        if (antialias)
        {
            DesignLowpass(srcRate, OutRate * 0.425, 3, out lb0, out lb1, out lb2, out la1, out la2);
            fs1 = new double[inCh * 3];
            fs2 = new double[inCh * 3];
        }

        while (running)
        {
            uint packet;
            int hr = capture.GetNextPacketSize(out packet);
            if (hr != 0) { Thread.Sleep(10); continue; }
            if (packet == 0) { Thread.Sleep(5); continue; }

            while (packet > 0)
            {
                IntPtr data; uint frames; uint flags; ulong dp, qp;
                if (capture.GetBuffer(out data, out frames, out flags, out dp, out qp) != 0) break;
                int n = (int)frames * channels;
                if (n > scratch.Length) { scratch = new float[n * 2]; shrt = new short[n * 2]; }

                if (isFloat) Marshal.Copy(data, scratch, 0, n);
                else
                {
                    Marshal.Copy(data, shrt, 0, n);
                    for (int i = 0; i < n; i++) scratch[i] = shrt[i] / 32768f;
                }
                // 静音包（AUDCLNT_BUFFERFLAGS_SILENT=2）也照常填零，保持时间轴连续
                if ((flags & 2) != 0) for (int i = 0; i < n; i++) scratch[i] = 0f;

                for (int f = 0; f < frames; f++)
                {
                    int b = f * inCh;
                    if (ch == inCh)
                    {
                        // 多声道原样保留交错，交给 worker 按 channel_mask 拆视图
                        if (antialias)
                        {
                            for (int c = 0; c < ch; c++)
                            {
                                double x = scratch[b + c];
                                int o = c * 3;
                                for (int k = 0; k < 3; k++)
                                {
                                    double y = lb0[k] * x + fs1[o + k];
                                    fs1[o + k] = lb1[k] * x - la1[k] * y + fs2[o + k];
                                    fs2[o + k] = lb2[k] * x - la2[k] * y;
                                    x = y;
                                }
                                pending.Add((float)x);
                            }
                        }
                        else
                        {
                            for (int c = 0; c < ch; c++) pending.Add(scratch[b + c]);
                        }
                    }
                    else
                    {
                        // 超过 8 声道，退回双声道下混
                        float m = inCh > 1 ? (scratch[b] + scratch[b + 1]) * 0.5f : scratch[b];
                        pending.Add(m);
                    }
                }
                CapturedFrames += frames;
                capture.ReleaseBuffer(frames);

                // 16k 重采样（线性插值，按整帧处理，保持声道交错）
                int pf = pending.Count / ch;
                while (phase + 1 < pf)
                {
                    int i0 = (int)phase;
                    float frac = (float)(phase - i0);
                    int a = i0 * ch, nb = (i0 + 1) * ch;
                    if (emitN + ch > emit.Length)
                    {
                        Queue.Add(emit, emitN);
                        EmittedSamples += emitN;
                        emitN = 0;
                    }
                    for (int c = 0; c < ch; c++)
                        emit[emitN + c] = pending[a + c] * (1f - frac) + pending[nb + c] * frac;
                    emitN += ch;
                    phase += step;
                }
                int dropF = Math.Min((int)phase, pf - 1);
                if (dropF > 0) { pending.RemoveRange(0, dropF * ch); phase -= dropF; }

                if (capture.GetNextPacketSize(out packet) != 0) break;
            }
        }
    }

    public void Dispose()
    {
        running = false;
        try { if (thread != null) thread.Join(500); } catch { }
        try { if (client != null) client.Stop(); } catch { }
        client = null;
        capture = null;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct WAVEFORMATEX
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }
}

// ---------------- VASR 协议 / worker 子进程 ----------------

class Worker
{
    const uint MAGIC = 0x52534156;
    const int RATE = 16000;
    const int CHUNK = 2048;            // 2048 样本 = 8192 字节 = 128 ms
    const uint TYPE_CONFIG = 1;
    const uint TYPE_AUDIO = 3;
    const uint TYPE_GAP = 5;
    const uint TYPE_QUIT = 4;

    readonly string python, app, db, cfg, captions, iniPath, resources;
    readonly int offsetMs;
    public static bool DebugRaw;
    public int AudioChannels = 1;      // 送给 worker 的交错声道数，1 = 旧的单声道模式
    public int AudioMask = 4;          // WAVE 声道掩码，必须是 Channels 个 bit
    public volatile bool Stopping;     // 主动停/重启中：管道断开是预期行为
    Process proc;
    Stream stdin;
    StreamReader stdout;
    long lastEndUs;

    public event Action<string, string, long, string, string, List<ChanCap>> OnCaption;   // source, translation, validUntilUs, speaker, source_kind, channels
    public event Action<Dictionary<string, object>> OnMusic;       // music 快照（可能为 null）
    public event Action<Dictionary<string, object>> OnPolice;      // 警情 status 快照（可能为 null）
    public event Action<string> OnStatus;

    public Worker(string python, string app, string db, string cfg, string captions, int offsetMs, string iniPath, string resources)
    {
        this.python = python; this.app = app; this.db = db; this.cfg = cfg;
        this.captions = captions; this.offsetMs = offsetMs; this.iniPath = iniPath;
        this.resources = resources;
    }

    public static long NowUs()
    {
        return (long)(Stopwatch.GetTimestamp() * 1000000.0 / Stopwatch.Frequency);
    }

    public bool Start()
    {
        var psi = new ProcessStartInfo(python);
        if (resources != null && resources.Length > 0)
            psi.Arguments = "-X utf8 -u -m gamesub --resources \"" + resources + "\" --language zh-Hans veyra-worker";
        else
            psi.Arguments = "-X utf8 -u -m gamesub --db \"" + db + "\" --config \"" + cfg + "\" veyra-worker";
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardInput = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.WorkingDirectory = app;
        psi.EnvironmentVariables["PYTHONPATH"] = app;
        psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
        psi.StandardOutputEncoding = new UTF8Encoding(false);
        psi.StandardErrorEncoding = new UTF8Encoding(false);

        proc = Process.Start(psi);
        stdin = proc.StandardInput.BaseStream;
        stdout = proc.StandardOutput;

        var errThread = new Thread(() =>
        {
            try
            {
                string line;
                while ((line = proc.StandardError.ReadLine()) != null)
                    if (OnStatus != null && line.Trim().Length > 0) OnStatus("stderr: " + line);
            }
            catch { }
        }) { IsBackground = true };
        errThread.Start();

        var outThread = new Thread(ReadLoop) { IsBackground = true, Name = "worker-stdout" };
        outThread.Start();

        SendConfig();
        return true;
    }

    void SendConfig()
    {
        var ser = new JavaScriptSerializer();
        var d = new Dictionary<string, object> {
            {"offset_ms", offsetMs},
            {"caption_size", 1},
            {"caption_position", 2}
        };
        if (AudioChannels > 1)
        {
            // 协议 2：协商真实声道布局，让 worker 自己按 channel_mask 拆视图
            d["protocol"] = 2;
            d["sample_rate"] = RATE;
            d["channels"] = AudioChannels;
            d["channel_mask"] = AudioMask;
            d["sample_format"] = "f32le";
        }
        var payload = Encoding.UTF8.GetBytes(ser.Serialize(d));
        SendFrame(TYPE_CONFIG, 1, NowUs(), payload);
    }

    void SendFrame(uint kind, ulong epoch, long playoutUs, byte[] payload)
    {
        var head = new byte[32];
        int p = 0;
        WriteU32(head, ref p, MAGIC);
        WriteU32(head, ref p, kind);
        WriteU64(head, ref p, epoch);
        WriteI64(head, ref p, playoutUs);
        WriteU32(head, ref p, (uint)(payload == null ? 0 : payload.Length));
        WriteU32(head, ref p, 0);
        stdin.Write(head, 0, 32);
        if (payload != null && payload.Length > 0) stdin.Write(payload, 0, payload.Length);
        stdin.Flush();
    }

    static void WriteU32(byte[] b, ref int p, uint v) { BitConverter.GetBytes(v).CopyTo(b, p); p += 4; }
    static void WriteU64(byte[] b, ref int p, ulong v) { BitConverter.GetBytes(v).CopyTo(b, p); p += 8; }
    static void WriteI64(byte[] b, ref int p, long v) { BitConverter.GetBytes(v).CopyTo(b, p); p += 8; }

    public void Pump(SampleQueue q)
    {
        int ch = AudioChannels < 1 ? 1 : AudioChannels;
        int per = (CHUNK / ch) * ch;            // 必须是整帧，不能把一帧切开
        if (per < ch) per = ch;
        var chunk = new float[CHUNK];
        var bytes = new byte[per * 4];
        long lastGapUs = 0;
        var runClock = System.Diagnostics.Stopwatch.StartNew();
        q.Clear();      // 引擎启动那几秒采集到的音频已经没用，丢掉
        while (proc != null && !proc.HasExited)
        {
            long now = NowUs();

            // 卡顿/暂停/进程被抢占时，队列里会积压过期音频。继续按顺序发出去会把
            // 几百毫秒前的声音标成"现在"，引擎窗口整段错位，表现就是什么都识别不出来。
            // 判据用"积压了多少毫秒音频"，静音（队列空）时不会误触发。
            // 阈值放到 900ms：正常采集抖动会到 200-400ms，太紧会一直重置，
            // 每次重置 worker 都会清掉识别缓冲（连警情状态一起清），得不偿失。
            int backlogMs = q.Count / ch * 1000 / RATE;
            if (backlogMs > 900)
            {
                q.Clear();
                if (now - lastGapUs > 500000)
                {
                    try { SendFrame(TYPE_GAP, 1, now, new byte[0]); } catch { return; }
                    lastGapUs = now;
                    // 启动后第一次（引擎刚就绪、还没发过音频）不刷这条，正常运行时才提示
                    if (OnStatus != null && lastEndUs != 0 && runClock.ElapsedMilliseconds > 10000)
                        OnStatus("积压 " + backlogMs.ToString() + " ms，已丢弃并重置时间轴");
                }
                lastEndUs = 0;
            }

            // 采集侧因为限流丢过帧，时间轴同样断了
            if (System.Threading.Interlocked.Exchange(ref q.DropFlag, 0) > 0)
            {
                q.Clear();
                if (now - lastGapUs > 300000)
                {
                    try { SendFrame(TYPE_GAP, 1, now, new byte[0]); } catch { return; }
                    lastGapUs = now;
                }
                lastEndUs = 0;
            }

            if (q.Take(chunk, per) == per)
            {
                Buffer.BlockCopy(chunk, 0, bytes, 0, bytes.Length);
                long playout = lastEndUs;
                if (playout == 0 || playout < now - 250000 || playout > now + 1500000) playout = now;
                try
                {
                    SendFrame(TYPE_AUDIO, 1, playout, bytes);
                    lastEndUs = playout + (long)(per / ch) * 1000000L / RATE;
                }
                catch (Exception ex)
                {
                    if (Stopping) return;      // 主动重启时写管道必然失败，别当成故障刷日志
                    if (OnStatus != null) OnStatus("管道写入失败: " + ex.Message);
                    return;
                }
            }
            else Thread.Sleep(5);
        }
        if (OnStatus != null)
            OnStatus("worker 已退出" + (proc.HasExited ? "（code=" + proc.ExitCode + "）" : ""));
    }

    void ReadLoop()
    {
        var ser = new JavaScriptSerializer();
        try
        {
            string line;
            while ((line = stdout.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                Dictionary<string, object> obj;
                try { obj = ser.Deserialize<Dictionary<string, object>>(line); }
                catch { continue; }
                if (obj == null) continue;
                if (DebugRaw) Console.WriteLine("[raw] " + line);
                object ev;
                obj.TryGetValue("event", out ev);
                string e = ev as string ?? "";
                if (e == "ready") { if (OnStatus != null) OnStatus("引擎就绪"); }
                else if (e == "error") { if (OnStatus != null) OnStatus("引擎错误: " + Str(obj, "message")); }
                else if (e == "caption")
                {
                    string src = Str(obj, "source"), tr = Str(obj, "translation");
                    string spk = Str(obj, "speaker");
                    string kind = Str(obj, "source_kind");
                    if (kind == "police" && (spk ?? "").Length == 0)
                    {
                        // 原生警情条左边的徽标写的是身份：调度中心 / 警官 / 空中支援
                        string role = Str(obj, "speaker_role");
                        if (role == "dispatcher") spk = "调度中心";
                        else if (role == "officer") spk = "警官";
                        else if (role == "air_dispatch") spk = "空中支援";
                    }
                    long until = 0;
                    object v;
                    if (obj.TryGetValue("valid_until_us", out v) && v != null)
                        long.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out until);
                    if (OnCaption != null) OnCaption(src, tr, until, spk, kind, ParseChannels(obj));
                }
                else if (e == "music")
                {
                    object mo;
                    Dictionary<string, object> md = null;
                    if (obj.TryGetValue("music", out mo)) md = mo as Dictionary<string, object>;
                    if (OnMusic != null) OnMusic(md);
                }
                else if (e == "police")
                {
                    object so;
                    Dictionary<string, object> sd = null;
                    if (obj.TryGetValue("status", out so)) sd = so as Dictionary<string, object>;
                    if (OnPolice != null) OnPolice(sd);
                }
            }
        }
        catch { }
    }

    // 多路同时命中时 worker 会把各路放进 channels，单独取出才能让警情和电台各走各的条
    static List<ChanCap> ParseChannels(Dictionary<string, object> obj)
    {
        object v;
        if (!obj.TryGetValue("channels", out v) || v == null) return null;
        var en = v as System.Collections.IEnumerable;
        if (en == null || v is string) return null;
        var list = new List<ChanCap>();
        foreach (var o in en)
        {
            var cd = o as Dictionary<string, object>;
            if (cd == null) continue;
            var c = new ChanCap();
            c.Channel = Str(cd, "channel");
            c.Kind = Str(cd, "source_kind");
            c.Source = Str(cd, "source_text");
            c.Trans = Str(cd, "translated_text");
            c.Speaker = Str(cd, "speaker");
            object uv;
            if (cd.TryGetValue("valid_until_us", out uv) && uv != null)
                long.TryParse(Convert.ToString(uv, CultureInfo.InvariantCulture), out c.Until);
            list.Add(c);
        }
        return list.Count > 0 ? list : null;
    }

    static string Str(Dictionary<string, object> d, string k)
    {
        object v;
        if (d.TryGetValue(k, out v) && v != null) return Convert.ToString(v, CultureInfo.InvariantCulture);
        return "";
    }

    public class ChanCap
    {
        public string Channel = "", Kind = "", Source = "", Trans = "", Speaker = "";
        public long Until;
    }

    public void Stop()
    {
        Stopping = true;
        try
        {
            SendFrame(TYPE_QUIT, 1, 0, null);
            if (!proc.WaitForExit(3000)) proc.Kill();
        }
        catch { }
    }
}

// ---------------- 样式：字幕与歌词的大小/颜色/位置（可实时改） ----------------

static class Style
{
    public static int SubSize = 27;          // 字幕字号（96dpi 基准）
    public static string SubPos = "bottom";  // top / bottom
    public static Color SubColor = Color.FromArgb(250, 250, 250);   // 原生 #FAFAFA
    public static Color SpeakerColor = Color.FromArgb(243, 141, 189);   // 原生「电台：」粉 #F38DBD

    public static bool MusicOn = true;
    public static bool MusicEn = true;        // 歌词里是否显示英文原句（关掉只留中文译文）
    public static bool CaptionsOn = true;     // 字幕总开关（Shift+F7 或设置里的勾选）
    // 识别分支：每一路单独开关（关掉就不再往 HUD 送，引擎照样在跑）
    public static bool BrRadio = true;        // 电台播音（新闻、DJ 说话、播客）
    public static bool BrNpc = true;          // 路人闲聊
    public static bool AutoGame = true;       // 跟随游戏自动启停
    public static bool ExitWithGame = true;   // 游戏退出后连 GtaSub 一起退出
    public static int MusicSize = 37;
    public static string MusicSide = "right"; // right / left
    public static Color MusicColor = Color.FromArgb(0, 255, 128);     // 本行歌词 #00FF80
    public static Color MusicPrevColor = Color.FromArgb(255, 255, 255);  // 上/下句歌词 #FFFFFF
    public static Color MusicTitleColor = Color.FromArgb(255, 255, 255); // 歌名/歌手 #FFFFFF
    public static int MusicWidth = 23;        // 占屏宽百分比
    public static int MusicTop = 48;          // 歌词块中心高度百分比
    public static bool PoliceOn = true;       // 警情面板开关（警用电台字幕板 + 追捕状态卡）
    public static int PoliceSize = 16;        // 警情板中文基准字号（逻辑 px，和原生 pxCaption 对齐）
    public static string PolicePos = "left";  // left / right
    public static string SubSide = "center";  // 字幕横向锚点：center / left / right（贴左、贴右）
    public static int SubShiftX = 0;          // 字幕水平微调（占屏宽百分比，正=右）
    public static int SubShiftY = 0;          // 字幕垂直微调（占屏高百分比，正=下）
    public static int PoliceShiftX = 0;       // 警情面板水平微调
    public static int PoliceShiftY = -30;     // 警情面板垂直微调
    // 警用电台字幕：额外一条「普通字幕条」，跟牌匾、状态卡同时显示，互不占用
    public static bool PoliceCapOn = true;    // 警用卡片下方那条字幕（警用电台文字）独立开关
    public static bool PoliceExtra = false;   // 额外普通字幕条开关（多一条，不是替换）
    public static int PoliceExtraSize = 30;   // 这条字幕条的字号（逻辑 px）
    public static Color PoliceExtraColor = Color.FromArgb(250, 250, 250);
    public static string PoliceExtraSide = "center";  // center / left / right
    public static int PoliceExtraShiftX = 0;  // 水平微调（占屏宽百分比）
    public static int PoliceExtraShiftY = 0;  // 上下微调（占屏高百分比）
    // 四条字幕各自的不透明度（%，100 = 不透明，0 = 全透明看不见）
    public static int SubAlpha = 100;         // 主字幕条（电台 / 路人车道）
    public static int PoliceAlpha = 100;      // 警用卡片（含追捕状态卡、卡片里的字幕）
    public static int PoliceExtraAlpha = 100; // 警用电台副字幕条
    public static int MusicAlpha = 100;       // 歌词：正在唱的那一句
    public static int MusicPrevAlpha = 100;   // 歌词：上/下句
    public static int MusicTitleAlpha = 100;  // 歌词：歌名 + 歌手
    // 说话人前缀：引擎给的原始名字常常很长（Central/heli dispatch），
    // 0 = 原样、1 = 归一到短名（调度中心 / 警方 / 急救…）、2 = 完全不显示
    public static int SpeakerMode = 1;
    public static bool AutoScale = true;      // 按屏幕分辨率自动缩放（1920×1080 = 1.0）
    public static bool CheckLibs = true;      // 启动时检查字幕库完整性（「不再提醒」会关掉它）
    // 多路同时显示：电台照旧走主字幕条，路人/电话另开一条车道贴在它上面，
    // 两路同时说话各有各的行，互不顶掉。关掉就是老行为（只显示一路）。
    public static bool MultiLane = false;
    public static string LauncherCmd = "";    // 启动器 cmd（随游戏一起打开时往里写一行）

    // 界面统一缩放系数。开了自动缩放就按当前屏幕的物理分辨率算（1920×1080 = 1.0），
    // 换 1080p / 2K / 4K / 1366×768 / 带鱼屏都是同一个观感，跟 Windows 缩放比例无关；
    // 关掉就退回到老算法（DPI/96），交给自己手动调字号。
    public static float K()
    {
        float dpi = 1f;
        try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f; } catch { }
        if (!AutoScale) return dpi;
        try
        {
            var b = Screen.PrimaryScreen.Bounds;
            if (b.Width <= 0 || b.Height <= 0) return dpi;
            float kh = b.Height / 1080f;            // 高度优先：1080/1440/2160 直接对上
            float kw = b.Width / 1920f * 1.15f;     // 带鱼屏/Surface 竖屏这类靠宽度兜底
            float k = Math.Min(kh, kw);
            if (k < 0.55f) k = 0.55f;               // 再小的屏字也不能糊成一团
            if (k > 3f) k = 3f;
            return k;
        }
        catch { return dpi; }
    }

    // 某一路识别结果还用不用画。kind 是引擎给的 source_kind。
    // 库里只有 radio / music / npc / police 四套，没有剧情对话；空类型只是兜底，
    // 留一个开关免得上游新增字段时整条字幕凭空消失。
    public static bool BranchOn(string kind)
    {
        switch ((kind ?? "").Trim().ToLowerInvariant())
        {
            case "music": return MusicOn;
            case "police":
            case "police_report":
            case "police_status":
            case "officer_down": return PoliceOn;
            case "radio":
            case "radio_report":
            case "podcast":
            case "mixed": return BrRadio;      // mixed = 电台音乐垫着人声，仍属电台那一路
            case "npc": return BrNpc;
            default: return true;      // 库里没有别的路，没给类型的照常显示
        }
    }

    public static event Action Changed;

    public static void Raise()
    {
        if (Changed != null) Changed();
    }

    // 朝 target 混合（t=0 原色，t=1 全 target），用来生成"淡显"的邻句颜色
    public static Color Blend(Color a, Color b, float t)
    {
        if (t < 0) t = 0;
        if (t > 1) t = 1;
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    public static Color Parse(string s, Color dflt)
    {
        if (s == null || s.Trim().Length == 0) return dflt;
        s = s.Trim();
        try
        {
            if (s[0] == '#') return ColorTranslator.FromHtml(s);
            var n = s.Split(',');
            if (n.Length == 3)
                return Color.FromArgb(int.Parse(n[0]), int.Parse(n[1]), int.Parse(n[2]));
        }
        catch { }
        return dflt;
    }

    public static string ToHex(Color c)
    {
        return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
    }

    // 不透明度统一夹到 0~100，写坏的 ini 也不会让字幕彻底消失得莫名其妙
    public static int ClampAlpha(int v)
    {
        if (v < 0) return 0;
        if (v > 100) return 100;
        return v;
    }
}

// ---------------- 音乐快照 ----------------

class MusicCue
{
    public int Index;
    public double Start, End;
    public string Original = "", Translation = "";
}

class MusicInfo
{
    public string Title = "", Artist = "", AudioId = "";
    public bool Instrumental;
    public int CurrentIndex = -1;
    public double Position;
    public long PlayoutUs, ValidUntilUs;
    public List<MusicCue> Cues = new List<MusicCue>();

    static string Str(Dictionary<string, object> d, string k)
    {
        object v;
        if (d != null && d.TryGetValue(k, out v) && v != null)
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        return "";
    }

    static double Num(Dictionary<string, object> d, string k)
    {
        object v;
        if (d == null || !d.TryGetValue(k, out v) || v == null) return 0;
        double r;
        double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float,
            CultureInfo.InvariantCulture, out r);
        return r;
    }

    static long Long(Dictionary<string, object> d, string k)
    {
        double r = Num(d, k);
        if (r <= 0) return 0;
        return (long)Math.Round(r);
    }

    public static MusicInfo From(Dictionary<string, object> d)
    {
        if (d == null) return null;
        var m = new MusicInfo();
        m.Title = Str(d, "title").Trim();
        m.Artist = Str(d, "artist").Trim();
        m.AudioId = Str(d, "audio_id");
        m.Position = Num(d, "position_seconds");
        m.PlayoutUs = Long(d, "playout_us");
        m.ValidUntilUs = Long(d, "valid_until_us");
        object v;
        if (d.TryGetValue("instrumental", out v) && v is bool) m.Instrumental = (bool)v;
        if (d.TryGetValue("current_index", out v) && v != null)
            m.CurrentIndex = (int)Num(d, "current_index");
        object css;
        if (d.TryGetValue("cues", out css) && css != null)
        {
            // JavaScriptSerializer 把数组反序列化成 ArrayList，不是 object[]，两种都要认
            var en = css as System.Collections.IEnumerable;
            if (en != null && !(css is string))
            {
                foreach (var o in en)
                {
                    var cd = o as Dictionary<string, object>;
                    if (cd == null) continue;
                    var c = new MusicCue();
                    c.Index = (int)Num(cd, "index");
                    c.Start = Num(cd, "start_seconds");
                    c.End = Num(cd, "end_seconds");
                    c.Original = Str(cd, "original").Trim();
                    c.Translation = Str(cd, "translation").Trim();
                    m.Cues.Add(c);
                }
            }
        }
        if (m.Title.Length == 0 && m.Cues.Count == 0) return null;
        return m;
    }
}

// ---------------- 置顶透明 HUD ----------------

class Hud : Form
{
    const int HOTKEY_ID = 0x5A5A;
    const int WM_HOTKEY = 0x0312;

    public static void Log(string s)
    {
        try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "hud-debug.log"),
            DateTime.Now.ToString("HH:mm:ss.fff ") + s + Environment.NewLine, Encoding.UTF8); } catch { }
    }

    int fontSize;
    float scale = 1f;
    public static bool Tint;
    public static bool DumpNext;
    public static bool DumpNextPolice;
    public static event Action OpenSettings;
    public static event Action ToggleMusic;
    public static event Action ToggleMusicEn;
    public static event Action ToggleCaptions;
    public static event Action ToggleFollow;
    string line1 = "", line2 = "";
    string speaker = "";
    long untilUs;
    long graceUntilUs;      // 到期后的宽限：同一条会被重发，先挂着等续期，别闪没
    string lastHiddenText = "";   // 刚收掉的那一句，短时间又推回来就忽略
    long lastHiddenUs;
    long lastChangeUs;            // 上一次真正换句的时刻，用来识别"缩水片段"
    bool visibleOn = true;
    public int AlphaPct = 100;        // 这条字幕的整体不透明度（%），由 Style 按类型下发
    public static Hud Current;
    public static Hud PoliceHud;      // 警情独立的第二条字幕条（牌匾 + 状态卡）
    public static Hud PoliceExtraHud; // 警用「普通字幕条」那条（第三条，可选）
    public static Hud NpcLaneHud;     // 路人/电话单独的车道（第四条，可选）
    // 0 = 主字幕条，1 = 警情牌匾条，2 = 警用普通字幕条，3 = 普通车道（路人/电话等）
    public int PoliceMode;
    // 车道对应的识别分支（npc / radio / ...），只对 PoliceMode == 3 有意义
    public string LaneKind = "";
    public static bool DumpNextLane;
    public static string DumpLaneName = "lane";

    // ---- 调整时的屏上预览：打开「位置微调」就在真位置画一句样例，关掉就收 ----
    // 用真实 HUD 画，所以字号/颜色/左右/上下微调全都是最终效果，不是示意图。
    static int previewMask;   // 1 主字幕 / 2 警用牌匾 / 4 警用额外条
    public bool PreviewForce;   // 预览喂样例时绕开“同句 2 秒内不重弹”的防抖
    const string PreviewZh = "各单位注意，这是字幕位置预览，拖滑块看它怎么动";
    const string PreviewEn = "Attention all units, this is a subtitle position preview.";
    const string PreviewPolZh = "嫌疑车辆正沿滨海大道向北逃窜，请就近单位设卡拦截";
    const string PreviewPolEn = "Suspect vehicle heading north on Bayside Avenue.";

    public static void PreviewAdjust(bool sub, bool police)
    {
        int want = (sub ? 1 : 0) | (police ? 6 : 0);
        long until = Worker.NowUs() + 900000000L;   // 15 分钟，够慢慢调
        var m = Current;
        if ((want & 1) != 0 && m != null)
        {
            m.PreviewForce = true;
            try { m.ShowCaption(PreviewEn, PreviewZh, until, "电台"); } catch { }
        }
        // 预览不受“显示警情面板 / 显示卡片下方字幕 / 额外加一条”这几个勾约束：
        // 用户在调位置，就得看见东西，否则只会以为按钮坏了
        if ((want & 2) != 0 && PoliceHud != null)
        {
            PoliceHud.PreviewForce = true;
            // 卡片位置随“追捕状态卡”的高度走，预览里必须带上状态卡，不然看到的不是真实高度
            try { PoliceHud.EnterDemoStatus(); } catch { }
            try { PoliceHud.SetVisible(true); PoliceHud.ShowCaption(PreviewPolEn, PreviewPolZh, until, "调度中心"); } catch { }
        }
        if ((want & 4) != 0 && PoliceExtraHud != null)
        {
            PoliceExtraHud.PreviewForce = true;
            try { PoliceExtraHud.SetVisible(true); PoliceExtraHud.ShowCaption(PreviewPolEn, PreviewPolZh, until, "调度中心"); } catch { }
        }
        if ((want & 1) == 0 && m != null)
        { m.PreviewForce = false; try { m.ShowCaption("", "", 0); } catch { } }
        if ((want & 2) == 0 && PoliceHud != null)
        { PoliceHud.PreviewForce = false; try { PoliceHud.ClearDemoStatus(); } catch { } try { PoliceHud.ShowCaption("", "", 0); } catch { } }
        if ((want & 4) == 0 && PoliceExtraHud != null)
        { PoliceExtraHud.PreviewForce = false; try { PoliceExtraHud.ShowCaption("", "", 0); } catch { } }
        previewMask = want;
    }

    // 只预览警用“多加的那一条”，不惊动牌匾；开关没勾也照样把它临时放出来，不然用户看不到自己在调什么
    public static void PreviewExtra()
    {
        PreviewAdjust(false, false);
        var xe = PoliceExtraHud;
        if (xe != null)
        {
            xe.PreviewForce = true;
            try { xe.SetVisible(true); xe.ShowCaption(PreviewPolEn, PreviewPolZh, Worker.NowUs() + 900000000L, "调度中心"); } catch { }
            previewMask |= 4;
        }
    }

    public static void PreviewOff() { PreviewAdjust(false, false); PreviewMusic(false); }
    public static bool PreviewOwnerVisible;   // 设置面板是否在前台：不在前台就不再喂样例

    // 设置里改别的项（比如把“额外加一条”关掉）会把预览窗口隐藏掉；
    // 只要预览还开着，就把样例重新贴回去，免得用户以为预览坏了
    public static void RefreshPreview()
    {
        // 设置面板已经收起来就别再贴样例：否则关掉设置后一改别的项，样例又自己冒出来
        if (!PreviewOwnerVisible) { if (previewMask != 0) PreviewAdjust(false, false); return; }
        if (previewMask == 0) return;
        long until = Worker.NowUs() + 900000000L;
        if ((previewMask & 1) != 0 && Current != null)
        {
            Current.PreviewForce = true;
            try { Current.ShowCaption(PreviewEn, PreviewZh, until, "电台"); } catch { }
        }
        if ((previewMask & 2) != 0 && PoliceHud != null)
        {
            PoliceHud.PreviewForce = true;
            try { PoliceHud.EnterDemoStatus(); } catch { }   // 假状态卡每刷新一次续命，别 30 秒后自动退场
            try { PoliceHud.SetVisible(true); PoliceHud.ShowCaption(PreviewPolEn, PreviewPolZh, until, "调度中心"); } catch { }
        }
        if ((previewMask & 4) != 0 && PoliceExtraHud != null)
        {
            PoliceExtraHud.PreviewForce = true;
            try { PoliceExtraHud.SetVisible(true); PoliceExtraHud.ShowCaption(PreviewPolEn, PreviewPolZh, until, "调度中心"); } catch { }
        }
    }

    // 调歌词时屏上给一条样例歌：把 demo 曲喂给歌词面板，拖字号/宽度/高低时它自己重排
    public static bool MusicPreviewOn;
    public static void PreviewMusic(bool on)
    {
        var m = MusicHud.Current;
        MusicPreviewOn = on;
        if (m == null) return;
        try
        {
            if (on && Style.MusicOn)
            {
                m.PanelVisible = true;
                m.SetMusic(Program.DemoMusic(1));
                m.ApplyStyle();
            }
            else m.SetMusic(null);
        }
        catch { }
    }
    public bool IsPolice { get { return PoliceMode != 0; } }

    public Hud(int size, string pos) : this(size, pos, 0) { }

    public Hud(int size, string pos, bool police) : this(size, pos, police ? 1 : 0) { }

    public Hud(int size, string pos, int policeMode)
    {
        PoliceMode = policeMode;
        bool police = policeMode != 0;
        if (policeMode == 0) Current = this;
        else if (policeMode == 2) PoliceExtraHud = this;
        else if (policeMode == 1) PoliceHud = this;
        else NpcLaneHud = this;
        scale = Style.K();
        fontSize = (int)((size < 0 ? 30 : size) * scale);
        if (!police)
        {
            Style.SubSize = size < 0 ? 30 : size;
            Style.SubPos = pos;
        }
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;
        Width = 1400; Height = 160;
        SetStyle(ControlStyles.OptimizedDoubleBuffer, true);

        Show();
        if (!police)
        {
            Win32.RegisterHotKey(Handle, HOTKEY_ID, Win32.MOD_SHIFT | Win32.MOD_NOREPEAT, 0x76 /*F7*/);
            bool r2 = Win32.RegisterHotKey(Handle, HOTKEY_ID + 1, Win32.MOD_SHIFT | Win32.MOD_NOREPEAT, 0x77 /*F8*/);
            bool r3 = Win32.RegisterHotKey(Handle, HOTKEY_ID + 2, Win32.MOD_SHIFT | Win32.MOD_NOREPEAT, 0x78 /*F9*/);
            bool r4 = Win32.RegisterHotKey(Handle, HOTKEY_ID + 3, Win32.MOD_SHIFT | Win32.MOD_NOREPEAT, 0x79 /*F10*/);
            bool r5 = Win32.RegisterHotKey(Handle, HOTKEY_ID + 4, Win32.MOD_SHIFT | Win32.MOD_NOREPEAT, 0x7A /*F11 英文歌词*/);
            Log("hotkey reg F8=" + r2 + " F9=" + r3 + " F10=" + r4 + " F11=" + r5);
        }
        ApplyStyle();
        Log(string.Format("hud{0} created bounds={1} screen={2}x{3} handle={4}", police ? "(police)" : "", Bounds,
            Screen.PrimaryScreen.Bounds.Width, Screen.PrimaryScreen.Bounds.Height, Handle));
        Render();
    }

    // 字幕字号/颜色/位置改动后重新排版
    public void ApplyStyle()
    {
        scale = Style.K();   // 分辨率/缩放变了（或换了显示器）这里会跟着重算
        AlphaPct = Style.ClampAlpha(PoliceMode == 1 ? Style.PoliceAlpha
            : (PoliceMode == 2 ? Style.PoliceExtraAlpha : Style.SubAlpha));
        // 普通车道自己做排版（尺寸随文字走，位置跟着主字幕条堆），不走主条这套固定几何
        if (PoliceMode == 3) { Render(); return; }
        fontSize = (int)(Math.Max(8, Style.SubSize) * scale);
        // 警用卡片 / 警用额外条的位置和尺寸全部由各自的 RenderPlate / RenderExtraPolice 现算，
        // 这里先按主条几何摆一遍会让人看到“先跳到固定位置再归位”，所以直接交给 Render
        if (IsPolice) { Render(); return; }
        var scr = Screen.PrimaryScreen.Bounds;
        Width = Math.Min((int)(scr.Width * 0.82), (int)(1600 * scale));
        Height = (int)(fontSize * 3.2f) + (int)(40 * scale);
        int dxSub = (int)Math.Round(scr.Width * Style.SubShiftX / 100f);
        Left = (scr.Width - Width) / 2 + dxSub;
        if (Style.SubSide == "left") Left = dxSub;
        else if (Style.SubSide == "right") Left = scr.Width - Width + dxSub;
        int subBase = (Style.SubPos == "top" ? (int)(60 * scale) : scr.Height - Height - (int)(140 * scale));
        Top = ShiftedTop(subBase, Height, scr.Height, Style.SubShiftY);
        Left = Math.Max(-Width / 2, Math.Min(scr.Width - Width / 2, Left));
        Top = Math.Max(0, Math.Min(scr.Height - Height, Top));
        if (PoliceMode == 1)
        {
            // 警情条叠在主字幕条外侧（下方字幕则放在它上面，上方字幕则放在它下面）
            var main = Current;
            int gap = (int)(10 * scale);
            if (main != null && main != this && main.Visible)
                Top = Style.SubPos == "top" ? main.Top + main.Height + gap : main.Top - Height - gap;
            if (Top < 0) Top = 0;
        }
        Render();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Win32.WS_EX_LAYERED | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            Log("hotkey id=" + (id - HOTKEY_ID));
            if (id == HOTKEY_ID)
            {
                if (ToggleCaptions != null) ToggleCaptions();
                else
                {
                    visibleOn = !visibleOn;
                    if (PoliceHud != null) PoliceHud.SetVisible(visibleOn);
                    Render();
                }
            }
            else if (id == HOTKEY_ID + 1)
            {
                if (OpenSettings != null) OpenSettings();
            }
            else if (id == HOTKEY_ID + 2)
            {
                if (ToggleMusic != null) ToggleMusic();
            }
            else if (id == HOTKEY_ID + 3)
            {
                if (ToggleFollow != null) ToggleFollow();
            }
            else if (id == HOTKEY_ID + 4)
            {
                if (ToggleMusicEn != null) ToggleMusicEn();
            }
        }
        base.WndProc(ref m);
    }

    public void ShowCaption(string source, string translation, long until)
    {
        ShowCaption(source, translation, until, "");
    }

    public void ShowCaption(string source, string translation, long until, string speakerTag)
    {
        string zh = translation ?? "";
        string en = source ?? "";
        string old1 = line1, old2 = line2;
        if (zh.Length == 0 && en.Length == 0) { line1 = line2 = ""; }
        else if (zh.Length > 0 && en.Length > 0) { line1 = zh; line2 = en; }
        else { line1 = zh.Length > 0 ? zh : en; line2 = ""; }
        speaker = speakerTag ?? "";
        untilUs = until;
        // 识别常常在句子快说完时才确认，valid_until 只剩零点几秒，字幕一闪就没了；
        // 给每句一个最短显示时长，保证人眼读得完
        long minUntil = Worker.NowUs() + 1200000;
        if (until > 0 && until < minUntil) untilUs = minUntil;
        graceUntilUs = 0;
        // 刚收掉的同一句又被推回来（识别窗口重复覆盖）时不要再弹，避免闪一下
        // 预览不受这套防抖约束，否则关掉再开就再也看不见样例
        if (!PreviewForce && (line1.Length > 0 || line2.Length > 0) && line1 == lastHiddenText && Worker.NowUs() - lastHiddenUs < 2000000) return;
        // 识别偶尔会把已经认全的整句缩水成片段，屏幕上就是"字变少了"；3 秒内不接受缩水版本
        if (!PreviewForce && old1.Length > 4 && line1.Length > 0 && line1.Length < old1.Length
            && old1.IndexOf(line1, StringComparison.Ordinal) >= 0 && Worker.NowUs() - lastChangeUs < 3000000) return;
        // 同一条字幕会被反复下发（每次识别窗口都要重发一遍）：只续期，不重绘、不重置滚动
        bool same = old1 == line1 && old2 == line2 && (line1.Length > 0 || line2.Length > 0);
        if (same) return;
        lastChangeUs = Worker.NowUs();
        tickerOff = 0f;
        tickerStartUs = Worker.NowUs();
        // 记录每次替换，用来核对"上一句还在、下一句又来"到底是不是同一条窗口
        if (old1 != line1 || old2 != line2)
            Log("[字幕" + (IsPolice ? "·警情条" : "·主条") + "] 「" + line1 + "」/「" + line2 + "」 停留至 " + (until > 0 ? ((until - Worker.NowUs()) / 1000).ToString() + "ms" : "不限"));
        Render();
    }

    // 歌词快照比字幕晚到时会漏挡一条，这里回头把已经挂上去的那句撤掉
    public void DropIfLyric()
    {
        if (line1.Length == 0 && line2.Length == 0) return;
        if (MusicHud.IsLyricText(line1) || MusicHud.IsLyricText(line2))
        {
            line1 = line2 = "";
            untilUs = 0;
            Log("drop lyric from caption");
            Render();
        }
    }

    public void SetVisible(bool v)
    {
        if (visibleOn == v) return;
        visibleOn = v;
        Render();
    }

    // ---------- 警情独立字幕条 ----------
    // 参照原生 ui/PoliceChannelOverlay.qml 的 PoliceCaptionPlate：
    // 深灰半透明卡片(rgba 0.055,0.60, 圆角2) + 左侧 3px 频道色轨 + 说话人徽标 + 两行(中文 DemiBold 16 / 英文 14 #C4C4C4)，
    // 超宽不换行不省略，像原生 DispatchTicker 那样横向滚动；位置在字幕带上方(76% 高)、左边距对齐。
    float tickerOff, tickerOverflow, tickerOverflowSrc;
    long tickerStartUs;

    static Color PoliceInk(string label)
    {
        if (label == "调度中心") return Color.FromArgb(233, 224, 198);
        if (label == "警官") return Color.FromArgb(145, 182, 223);
        if (label == "空中支援") return Color.FromArgb(127, 199, 208);
        return Color.FromArgb(190, 196, 202);
    }

    static System.Drawing.Drawing2D.GraphicsPath RoundRect(RectangleF r, float rad)
    {
        var p = new System.Drawing.Drawing2D.GraphicsPath();
        float d = Math.Max(0f, rad * 2);
        if (d <= 0.5f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    // 状态卡行首图标（描边风格，跟原生 statusCard 的小图标对齐）
    static void DrawRowIcon(Graphics g, string kind, float x, float cy, float s, Color c)
    {
        using (var pen = new Pen(c, Math.Max(1f, s * 0.09f)))
        using (var br = new SolidBrush(c))
        {
            if (kind == "car")
            {
                using (var pth = RoundRect(new RectangleF(x, cy - s * 0.10f, s, s * 0.40f), s * 0.12f))
                    g.DrawPath(pen, pth);
                g.DrawLine(pen, x + s * 0.20f, cy - s * 0.10f, x + s * 0.33f, cy - s * 0.34f);
                g.DrawLine(pen, x + s * 0.33f, cy - s * 0.34f, x + s * 0.67f, cy - s * 0.34f);
                g.DrawLine(pen, x + s * 0.67f, cy - s * 0.34f, x + s * 0.80f, cy - s * 0.10f);
                g.FillEllipse(br, x + s * 0.16f, cy + s * 0.22f, s * 0.18f, s * 0.18f);
                g.FillEllipse(br, x + s * 0.66f, cy + s * 0.22f, s * 0.18f, s * 0.18f);
            }
            else if (kind == "pin")
            {
                g.DrawEllipse(pen, x + s * 0.22f, cy - s * 0.42f, s * 0.56f, s * 0.56f);
                g.DrawLine(pen, x + s * 0.29f, cy + s * 0.08f, x + s * 0.50f, cy + s * 0.42f);
                g.DrawLine(pen, x + s * 0.71f, cy + s * 0.08f, x + s * 0.50f, cy + s * 0.42f);
                g.FillEllipse(br, x + s * 0.45f, cy - s * 0.19f, s * 0.10f, s * 0.10f);
            }
        }
    }

    void RenderPlate()
    {
        var scr = Screen.PrimaryScreen.Bounds;
        float unit = scr.Width / 1920f;
        string primary = (line1 ?? "").Trim();
        string source = (line2 ?? "").Trim();
        string label = (speaker ?? "").Trim();
        if (label.Length == 0) label = "警用电台";
        Color ink = PoliceInk(label);

        int pxCap = Math.Max(10, (int)Math.Round(16 * unit));
        int pxSrc = Math.Max(9, (int)Math.Round(14 * unit));
        int pxMeta = Math.Max(9, (int)Math.Round(11 * unit));
        float pad = 12 * unit, padV = 8 * unit, gapLine = 3 * unit, radius = 2 * unit, badgeGap = 9 * unit;
        float iconW = 12 * unit;

        using (var gm = Graphics.FromHwnd(IntPtr.Zero))
        using (var fCap = new Font("Microsoft YaHei UI", pxCap, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fSrc = new Font("Microsoft YaHei UI", pxSrc, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var fMeta = new Font("Microsoft YaHei UI", pxMeta, FontStyle.Bold, GraphicsUnit.Pixel))
        {
            var tgn = StringFormat.GenericTypographic;
            float labelW = gm.MeasureString(label, fMeta, PointF.Empty, tgn).Width;
            float badgeW = Math.Max(58 * unit * (pxCap / (16f * unit)), iconW + 6 * unit + labelW) + 8 * unit;
            float badgeH = Math.Max(18 * unit, fMeta.GetHeight(gm) + 4 * unit);
            float capW = primary.Length > 0 ? gm.MeasureString(primary, fCap, PointF.Empty, tgn).Width : 0f;
            float srcW = source.Length > 0 ? gm.MeasureString(source, fSrc, PointF.Empty, tgn).Width : 0f;
            float capH = fCap.GetHeight(gm), srcH = fSrc.GetHeight(gm);
            float bodyW = Math.Max(capW, srcW);
            float minW = 180 * unit, maxW = 500 * unit;
            float w = Math.Min(maxW, Math.Max(minW, pad * 2 + badgeW + badgeGap + bodyW));
            float h = Math.Max(32 * unit, padV * 2 + capH + (source.Length > 0 ? gapLine + srcH : 0f));
            int wi = (int)Math.Ceiling(w) + 1, hi = (int)Math.Ceiling(h) + 1;

            float textX = pad + badgeW + badgeGap;
            float avail = Math.Max(20f, wi - 1 - pad - textX + 2);
            tickerOverflow = Math.Max(0f, capW - avail);
            tickerOverflowSrc = Math.Max(0f, srcW - avail);

            // 位置在下面跟状态卡一起算

            using (var bmp = new Bitmap(wi, hi, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                bool capOn = visibleOn && (primary.Length > 0 || source.Length > 0)
                             && (Style.PoliceCapOn || PreviewForce);
                if (capOn)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    using (var bg = new SolidBrush(Color.FromArgb(153, 14, 14, 14)))
                    using (var path = RoundRect(new RectangleF(0, 0, wi - 1, hi - 1), radius))
                        g.FillPath(bg, path);
                    // 左侧频道色轨（原生 policeCaptionChannelRail）
                    using (var rail = new SolidBrush(Color.FromArgb(184, ink)))
                        g.FillRectangle(rail, new RectangleF(0, radius, Math.Max(2f, 3 * unit), hi - 1 - radius * 2));
                    // 说话人徽标
                    var br = new RectangleF(pad, (hi - 1 - badgeH) / 2f, badgeW, badgeH);
                    using (var bb = new SolidBrush(Color.FromArgb(26, ink)))
                    using (var bp = new Pen(Color.FromArgb(90, ink), Math.Max(1f, unit)))
                    using (var badgePath = RoundRect(br, Math.Max(1f, 2 * unit)))
                    {
                        g.FillPath(bb, badgePath);
                        g.DrawPath(bp, badgePath);
                    }
                    var sfC = (StringFormat)StringFormat.GenericTypographic.Clone();
                    sfC.Alignment = StringAlignment.Center; sfC.LineAlignment = StringAlignment.Center; sfC.FormatFlags |= StringFormatFlags.NoWrap;
                    using (var sb = new SolidBrush(ink))
                        g.DrawString(label, fMeta, sb, new RectangleF(br.X + 14 * unit, br.Y, br.Width - 16 * unit, br.Height), sfC);
                    // 耳麦小图标（原生 policeCaptionSpeakerIcon 的派发员字形）
                    using (var ip = new Pen(Color.FromArgb(210, ink), Math.Max(1f, 1.3f * unit)))
                    {
                        float ix = br.X + 6 * unit, iy = br.Y + (badgeH - iconW) / 2f;
                        float r = iconW * 0.40f;
                        g.DrawArc(ip, ix, iy + r * 0.15f, r * 2f, r * 1.6f, 180, 180);
                        g.DrawRectangle(ip, ix - r * 0.08f, iy + r * 0.95f, r * 0.42f, r * 0.95f);
                        g.DrawRectangle(ip, ix + r * 1.66f, iy + r * 0.95f, r * 0.42f, r * 0.95f);
                        g.DrawLine(ip, ix + r * 1.87f, iy + r * 1.9f, ix + r * 1.2f, iy + r * 2.25f);
                    }

                    var sfL = (StringFormat)StringFormat.GenericTypographic.Clone();
                    sfL.Alignment = StringAlignment.Near; sfL.LineAlignment = StringAlignment.Near; sfL.FormatFlags |= StringFormatFlags.NoWrap;
                    float ty = padV;
                    // 矩形高度必须大于字高，否则 GDI+ 会把整行裁掉（本项目踩过的坑）
                    float boxCap = capH * 2.2f, boxSrc = srcH * 2.2f;
                    var capRect = new RectangleF(textX, ty, avail, boxCap);
                    using (var tb = new SolidBrush(Color.FromArgb(255, 255, 255)))
                    {
                        var st = g.Save();
                        g.SetClip(capRect);
                        g.DrawString(primary, fCap, tb, new RectangleF(textX - Math.Min(tickerOff, tickerOverflow), ty, Math.Max(avail, capW) + 6, boxCap), sfL);
                        g.Restore(st);
                    }
                    if (source.Length > 0)
                    {
                        using (var sb2 = new SolidBrush(Color.FromArgb(196, 196, 196)))
                        {
                            var st2 = g.Save();
                            g.SetClip(new RectangleF(textX, ty + capH + gapLine, avail, boxSrc));
                            g.DrawString(source, fSrc, sb2, new RectangleF(textX - Math.Min(tickerOff, tickerOverflowSrc), ty + capH + gapLine, Math.Max(avail, srcW) + 6, boxSrc), sfL);
                            g.Restore(st2);
                        }
                    }
                }
                var cardBmp = BuildStatusCard(unit);
                var majBmp = BuildMajorEvent(unit);
                bool hasCap = capOn;
                int cardH = cardBmp == null ? 0 : cardBmp.Height;
                int majH = majBmp == null ? 0 : majBmp.Height;
                int gapU = (int)Math.Round(8 * unit);
                int fw = Math.Max(Math.Max(hasCap ? wi : 0, cardBmp == null ? 0 : cardBmp.Width), majBmp == null ? 0 : majBmp.Width);
                // 竖排顺序：状态卡 → 重大事件条 → 字幕板
                int fh = cardH + majH + (hasCap ? hi : 0)
                       + (cardBmp != null && majBmp != null ? gapU : 0)
                       + ((cardBmp != null || majBmp != null) && hasCap ? gapU : 0);
                if (fw < 1) fw = 1;
                if (fh < 1) fh = 1;
                float sidePad = 32 * unit;
                int dxPol = (int)Math.Round(scr.Width * Style.PoliceShiftX / 100f);
                Left = (Style.PolicePos == "right" ? (int)Math.Round(scr.Width - fw - sidePad) : (int)Math.Round(sidePad)) + dxPol;
                Top = ShiftedTop((int)Math.Round(scr.Height * 0.76f - fh), fh, scr.Height, Style.PoliceShiftY);
                if (Left < 0) Left = 0;
                if (Left > scr.Width - fw) Left = Math.Max(0, scr.Width - fw);
                if (Top < 0) Top = 0;
                if (Top > scr.Height - fh) Top = Math.Max(0, scr.Height - fh);
                if (Width != fw || Height != fh) { Width = fw; Height = fh; }
                using (var finalBmp = new Bitmap(fw, fh, PixelFormat.Format32bppArgb))
                using (var fg = Graphics.FromImage(finalBmp))
                {
                    fg.Clear(Color.Transparent);
                    int yy = 0;
                    if (cardBmp != null) { fg.DrawImage(cardBmp, 0, 0); yy = cardH; }
                    if (majBmp != null)
                    {
                        if (cardBmp != null) yy += gapU;
                        fg.DrawImage(majBmp, 0, yy);
                        yy += majH;
                    }
                    if (hasCap)
                    {
                        if (cardBmp != null || majBmp != null) yy += gapU;
                        fg.DrawImage(bmp, 0, yy);
                    }
                    Premultiply(finalBmp);
                    if (DumpNextPolice)
                    {
                        DumpNextPolice = false;
                        try
                        {
                            finalBmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "police-dump.png"),
                                System.Drawing.Imaging.ImageFormat.Png);
                            Log(string.Format("dump(police) label='{0}' line1='{1}' line2='{2}' size={3}x{4} card={5}",
                                label, primary, source, fw, fh, cardH));
                        }
                        catch (Exception ex) { Log("police dump failed " + ex.Message); }
                    }
                    Apply(finalBmp);
                }
                if (cardBmp != null) cardBmp.Dispose();
                if (majBmp != null) majBmp.Dispose();
            }
            // 牌匾位置一变（出了状态卡、卡片收起），额外那条跟着让位，不会被压住
            var exHud = PoliceExtraHud;
            if (exHud != null && exHud != this && exHud.Visible) exHud.RepositionExtra();
        }
    }

    // 额外那条普通字幕条的定位：有牌匾就贴到牌匾上方，没有就落在 76% 屏高那条带
    // 上下微调的统一落位：-100..100 正好把「基线→屏幕上沿」「基线→屏幕下沿」两段走满。
    // 以前是「屏高 × 百分比」直接加，卡片贴到边之后滑块还在动、位置不动（死区），
    // 换句话说拖过死区才动一下，看着像大幅跳跃。这里改成按可用行程比例分配，全程线性。
    public static int ShiftedTop(int baseTop, int h, int scrH, int shiftPct)
    {
        if (scrH < h) scrH = h;
        if (baseTop < 0) baseTop = 0;
        int maxTop = scrH - h;
        if (baseTop > maxTop) baseTop = maxTop;
        int up = baseTop;              // 还能往上走多少像素
        int down = maxTop - baseTop;   // 还能往下走多少像素
        int top;
        if (shiftPct < 0) top = baseTop - (int)Math.Round(up * (-shiftPct) / 100.0);
        else top = baseTop + (int)Math.Round(down * shiftPct / 100.0);
        if (top < 0) top = 0;
        if (top > maxTop) top = maxTop;
        return top;
    }

    // 说话人前缀的统一出口：三处字幕条（主条 / 路人车道 / 警用副条）都用它，
// 免得引擎一给长名字（Central/heli dispatch）就把整行推得老远。
    public static string TagText(string spk)
    {
        string s = (spk ?? "").Trim();
        if (s.Length == 0) return "";
        if (Style.SpeakerMode == 2) return "";
        if (Style.SpeakerMode == 1)
        {
            string l = s.ToLowerInvariant();
            if (l.Contains("dispatch") || l.Contains("central"))
                s = l.Contains("heli") ? "空中调度" : "调度中心";
            else if (l.Contains("police") || l.Contains("lspd") || l.Contains("cop")) s = "警方";
            else if (l.Contains("paramedic") || l.Contains("medic") || l.Contains("ems")) s = "急救";
            else if (l.Contains("fire")) s = "消防";
            else if (l.Contains("tow")) s = "拖车";
            else
            {
                // 没认出来的：只取斜杠前那一段，再兜个长度上限
                int i = s.IndexOf('/');
                if (i > 0) s = s.Substring(0, i).Trim();
                if (s.Length > 8) s = s.Substring(0, 8);
            }
        }
        return s + "：";
    }

    public void RepositionExtra()
    {
        if (PoliceMode != 2) return;
        var scr = Screen.PrimaryScreen.Bounds;
        float unit = scr.Width / 1920f;
        int dx = (int)Math.Round(scr.Width * Style.PoliceExtraShiftX / 100f);
        if (Style.PoliceExtraSide == "left") Left = (int)Math.Round(32 * unit) + dx;
        else if (Style.PoliceExtraSide == "right") Left = (int)Math.Round(scr.Width - Width - 32 * unit) + dx;
        else Left = (scr.Width - Width) / 2 + dx;
        if (Left < 0) Left = 0;
        // 只按自己的上下偏移落位，卡片动不跟着动；压到卡片才让位
        Top = ShiftedTop((int)Math.Round(scr.Height * 0.76f) - Height, Height, scr.Height, Style.PoliceExtraShiftY);
        int gapP = (int)(8 * unit);
        var plate = PoliceHud;
        if (plate != null && plate != this && plate.Visible && plate.Height > 8)
        {
            bool overlapX = Left < plate.Right && Left + Width > plate.Left;
            if (overlapX && Top + Height > plate.Top - gapP / 2 && Top < plate.Bottom + gapP)
                Top = plate.Top - gapP - Height;
        }
        if (Top < 0) Top = 0;
        if (Top < 0) Top = 0;
        if (Top > scr.Height - Height) Top = Math.Max(0, scr.Height - Height);
    }

// ---------- 警用「普通字幕条」：可选的第三条字幕条 ----------
    // 只画一条跟普通字幕同观感的文字（无牌匾、无色轨），和牌匾/状态卡、主字幕
    // 同时存在、互不遮挡：有牌匾时自动让到牌匾上方，没有就落在 76% 屏高那条带。
    void RenderExtraPolice()
    {
        var scr = Screen.PrimaryScreen.Bounds;
        float unit = scr.Width / 1920f;
        string primary = (line1 ?? "").Trim();
        string source = (line2 ?? "").Trim();
        bool hasCap = visibleOn && (primary.Length > 0 || source.Length > 0);
        if (!hasCap)
        {
            tickerOverflow = tickerOverflowSrc = 0f;
            if (Width != 1 || Height != 1) { Width = 1; Height = 1; }
            return;
        }

        float k = Style.K();
        int px = Math.Max(11, (int)Math.Round(Math.Max(11, Math.Min(48, Style.PoliceExtraSize)) * k));
        int pxSrc = Math.Max(9, (int)Math.Round(px * 0.80f));
        float pad = 10 * unit, gapLine = 3 * unit;
        int wi, hi;
        float inner;

        using (var gm = Graphics.FromHwnd(IntPtr.Zero))
        using (var f1 = new Font("Microsoft YaHei UI", px, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var f2 = new Font("Microsoft YaHei UI", pxSrc, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            var tgn = StringFormat.GenericTypographic;
            // 跟主字幕条同一套观感：前面带说话人前缀（「调度中心：」），前缀着色、正文白色系
            string tag = TagText(speaker);
            float tagW = tag.Length > 0 ? gm.MeasureString(tag, f1, PointF.Empty, tgn).Width : 0f;
            float w1 = primary.Length > 0 ? gm.MeasureString(primary, f1, PointF.Empty, tgn).Width : 0f;
            float w2 = source.Length > 0 ? gm.MeasureString(source, f2, PointF.Empty, tgn).Width : 0f;
            float lineW = tagW + w1;
            float h1 = f1.GetHeight(gm), h2 = f2.GetHeight(gm);
            float maxW = scr.Width * 0.82f;
            // GDI+ 量出来的宽度比实际绘制的略窄，留 8% 余量，免得最后几个字被裁掉
            float need = Math.Max(lineW, w2) * 1.08f + pad * 2;
            wi = (int)Math.Ceiling(Math.Min(maxW, Math.Max(160 * unit, need))) + 1;
            hi = (int)Math.Ceiling(h1 + (source.Length > 0 ? gapLine + h2 : 0f) + pad * 2) + 1;
            inner = Math.Max(20f, wi - 1 - pad * 2);
            tickerOverflow = Math.Max(0f, lineW - inner);
            tickerOverflowSrc = Math.Max(0f, w2 - inner);

            using (var bmp = new Bitmap(wi, hi, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    var sf = (StringFormat)StringFormat.GenericTypographic.Clone();
                    sf.Alignment = StringAlignment.Near;
                    sf.LineAlignment = StringAlignment.Near;
                    sf.FormatFlags |= StringFormatFlags.NoWrap;
                    // 没有牌匾底色可依靠，先描一层黑影，浅色场景下也读得清
                    using (var sh = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                    using (var tb = new SolidBrush(Style.PoliceExtraColor))
                    using (var eb = new SolidBrush(Style.Blend(Style.PoliceExtraColor, Color.Black, 0.18f)))
                    using (var tagB = new SolidBrush(Style.SpeakerColor))
                    {
                        float sy = pad + Math.Max(1f, 2 * unit);
                        float off = Math.Min(tickerOff, tickerOverflow);
                        float offSrc = Math.Min(tickerOff, tickerOverflowSrc);
                        // 前缀 + 正文当成一整行来居中
                        float bx = pad + Math.Max(0f, (inner - Math.Min(inner, lineW)) / 2f);
                        float bxSrc = pad + Math.Max(0f, (inner - Math.Min(inner, w2)) / 2f);
                        var st = g.Save();
                        g.SetClip(new RectangleF(pad, 0, inner, hi));
                        if (tag.Length > 0)
                            g.DrawString(tag, f1, sh, new RectangleF(bx - off, sy, Math.Max(inner, lineW) + 6, h1 * 2.2f), sf);
                        g.DrawString(primary, f1, sh, new RectangleF(bx - off + tagW, sy, Math.Max(inner, lineW) + 6, h1 * 2.2f), sf);
                        if (source.Length > 0)
                            g.DrawString(source, f2, sh, new RectangleF(bxSrc - offSrc, sy + h1 + gapLine, Math.Max(inner, w2) + 6, h2 * 2.2f), sf);
                        if (tag.Length > 0)
                            g.DrawString(tag, f1, tagB, new RectangleF(bx - off, pad, Math.Max(inner, lineW) + 6, h1 * 2.2f), sf);
                        g.DrawString(primary, f1, tb, new RectangleF(bx - off + tagW, pad, Math.Max(inner, lineW) + 6, h1 * 2.2f), sf);
                        if (source.Length > 0)
                            g.DrawString(source, f2, eb, new RectangleF(bxSrc - offSrc, pad + h1 + gapLine, Math.Max(inner, w2) + 6, h2 * 2.2f), sf);
                        g.Restore(st);
                    }
                }
                Premultiply(bmp);

                int dx = (int)Math.Round(scr.Width * Style.PoliceExtraShiftX / 100f);
                if (Style.PoliceExtraSide == "left") Left = (int)Math.Round(32 * unit) + dx;
                else if (Style.PoliceExtraSide == "right") Left = (int)Math.Round(scr.Width - wi - 32 * unit) + dx;
                else Left = (scr.Width - wi) / 2 + dx;
                if (Left < 0) Left = 0;
                if (Left > scr.Width - wi) Left = Math.Max(0, scr.Width - wi);
                // 位置只由这条自己的「左右/上下」决定，卡片上下动不再牵着它走；
                // 只有真的压到卡片上时才往上让一层
                Top = ShiftedTop((int)Math.Round(scr.Height * 0.76f) - hi, hi, scr.Height, Style.PoliceExtraShiftY);
                int gapP = (int)(8 * unit);
                var plate = PoliceHud;
                if (plate != null && plate != this && plate.Visible && plate.Height > 8)
                {
                    bool overlapX = Left < plate.Right && Left + wi > plate.Left;
                    if (overlapX && Top + hi > plate.Top - gapP / 2 && Top < plate.Bottom + gapP)
                        Top = plate.Top - gapP - hi;
                }
                if (Top < 0) Top = 0;
                if (Top > scr.Height - hi) Top = Math.Max(0, scr.Height - hi);
                if (Width != wi || Height != hi) { Width = wi; Height = hi; }
                if (DumpNextPolice)
                {
                    DumpNextPolice = false;
                    try
                    {
                        bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "police-extra.png"),
                            System.Drawing.Imaging.ImageFormat.Png);
                        Log(string.Format("dump(police-extra) line1='{0}' line2='{1}' size={2}x{3}", primary, source, wi, hi));
                    }
                    catch (Exception ex) { Log("police extra dump failed " + ex.Message); }
                }
                Apply(bmp);
            }
        }
    }
    // ---------- 普通车道：路人/电话这类单独一条 ----------
    // 观感跟主字幕条一致（同字号、同颜色、同描边、超宽同样滚），但单独占一行：
    // 主条在底部就贴主条上沿往上堆，主条在顶部就贴下沿往下堆；撞到警用牌匾时
    // 再往上跳一层。移动带迟滞，牌匾状态卡每秒刷新也不会让这条抖。
    void RenderLane()
    {
        var scr = Screen.PrimaryScreen.Bounds;
        float unit = scr.Width / 1920f;
        string primary = (line1 ?? "").Trim();
        string source = (line2 ?? "").Trim();
        bool hasCap = visibleOn && (primary.Length > 0 || source.Length > 0);
        if (!hasCap)
        {
            tickerOverflow = tickerOverflowSrc = 0f;
            if (Width != 1 || Height != 1) { Width = 1; Height = 1; }
            return;
        }

        float k = Style.K();
        int px = Math.Max(11, (int)Math.Round(Math.Max(8, Style.SubSize) * k));
        int pxSrc = Math.Max(9, (int)Math.Round(px * 0.80f));
        float pad = 10 * unit, gapLine = 3 * unit;
        int wi, hi;
        float inner;

        using (var gm = Graphics.FromHwnd(IntPtr.Zero))
        using (var f1 = new Font("Microsoft YaHei UI", px, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var f2 = new Font("Microsoft YaHei UI", pxSrc, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            var tgn = StringFormat.GenericTypographic;
            // 跟主字幕条一样带说话人前缀（「路人：」「路人 A：」），前缀用粉色/暖黄，正文白色
            string tag = TagText(speaker);
            float tagW = tag.Length > 0 ? gm.MeasureString(tag, f1, PointF.Empty, tgn).Width : 0f;
            float w1 = primary.Length > 0 ? gm.MeasureString(primary, f1, PointF.Empty, tgn).Width : 0f;
            float w2 = source.Length > 0 ? gm.MeasureString(source, f2, PointF.Empty, tgn).Width : 0f;
            float lineW = tagW + w1;
            float h1 = f1.GetHeight(gm), h2 = f2.GetHeight(gm);
            float maxW = scr.Width * 0.82f;
            float need = Math.Max(lineW, w2) * 1.08f + pad * 2;
            wi = (int)Math.Ceiling(Math.Min(maxW, Math.Max(160 * unit, need))) + 1;
            hi = (int)Math.Ceiling(h1 + (source.Length > 0 ? gapLine + h2 : 0f) + pad * 2) + 1;
            inner = Math.Max(20f, wi - 1 - pad * 2);
            tickerOverflow = Math.Max(0f, lineW - inner);
            tickerOverflowSrc = Math.Max(0f, w2 - inner);

            using (var bmp = new Bitmap(wi, hi, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    // 贴左排：前缀 + 正文在同一行里顺序画，整块宽度就是文字宽度，看起来仍然居中
                    var sf = (StringFormat)StringFormat.GenericTypographic.Clone();
                    sf.Alignment = StringAlignment.Near;
                    sf.LineAlignment = StringAlignment.Near;
                    sf.FormatFlags |= StringFormatFlags.NoWrap;
                    // 主字幕条没有底色，靠一层黑影保证浅色场景也读得清
                    using (var sh = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                    using (var tb = new SolidBrush(Style.SubColor))
                    using (var eb = new SolidBrush(Style.Blend(Style.SubColor, Color.Black, 0.10f)))
                    using (var tagB = new SolidBrush(speaker == "路人" ? Color.FromArgb(247, 230, 165) : Style.SpeakerColor))
                    {
                        float sy = pad + Math.Max(1f, 2 * unit);
                        float off = Math.Min(tickerOff, tickerOverflow);
                        float offSrc = Math.Min(tickerOff, tickerOverflowSrc);
                        float boxW = Math.Max(inner, lineW) + 6;
                        var st = g.Save();
                        g.SetClip(new RectangleF(pad, 0, inner, hi));
                        if (tag.Length > 0)
                            g.DrawString(tag, f1, sh, new RectangleF(pad - off, sy, boxW, h1 * 2.2f), sf);
                        g.DrawString(primary, f1, sh, new RectangleF(pad - off + tagW, sy, boxW, h1 * 2.2f), sf);
                        if (source.Length > 0)
                            g.DrawString(source, f2, sh, new RectangleF(pad - offSrc, sy + h1 + gapLine,
                                Math.Max(inner, w2) + 6, h2 * 2.2f), sf);
                        if (tag.Length > 0)
                            g.DrawString(tag, f1, tagB, new RectangleF(pad - off, pad, boxW, h1 * 2.2f), sf);
                        g.DrawString(primary, f1, tb, new RectangleF(pad - off + tagW, pad, boxW, h1 * 2.2f), sf);
                        if (source.Length > 0)
                            g.DrawString(source, f2, eb, new RectangleF(pad - offSrc, pad + h1 + gapLine,
                                Math.Max(inner, w2) + 6, h2 * 2.2f), sf);
                        g.Restore(st);
                    }
                }
                Premultiply(bmp);

                int dx = (int)Math.Round(scr.Width * Style.SubShiftX / 100f);
                int gapLane = (int)(8 * unit);
                int top;
                var main = Current;
                bool anchored = main != null && main != this && main.Visible && main.Height > 8;
                if (anchored) top = Style.SubPos == "top" ? main.Top + main.Height + gapLane : main.Top - gapLane - hi;
                else top = (int)Math.Round(scr.Height * 0.76f) - hi;
                // 牌匾是禁区：压上去就往上让一层（牌匾带徽标和状态卡，不该被字幕推着走）
                var plate = PoliceHud;
                if (plate != null && plate != this && plate.Visible && plate.Height > 8
                    && !(anchored && plate == main))
                {
                    int l = anchored || Style.SubSide == "center" ? (scr.Width - wi) / 2 + dx : dx;
                    if (Style.SubSide == "right") l = scr.Width - wi + dx;
                    bool overlapX = l < plate.Right && l + wi > plate.Left;
                    if (overlapX && top + hi > plate.Top - gapLane / 2 && top < plate.Bottom + gapLane)
                        top = plate.Top - gapLane - hi;
                }
                // 迟滞：牌匾高度每秒都在变，差不到 6 逻辑像素就别动，免得抖
                if (Width == wi && Height == hi && Math.Abs(top - Top) < (int)(6 * unit)) top = Top;

                if (Style.SubSide == "left") Left = dx;
                else if (Style.SubSide == "right") Left = scr.Width - wi + dx;
                else Left = (scr.Width - wi) / 2 + dx;
                Top = top;
                if (Left < 0) Left = 0;
                if (Left > scr.Width - wi) Left = Math.Max(0, scr.Width - wi);
                if (Top < 0) Top = 0;
                if (Top > scr.Height - hi) Top = Math.Max(0, scr.Height - hi);
                if (Width != wi || Height != hi) { Width = wi; Height = hi; }
                if (DumpNextLane)
                {
                    DumpNextLane = false;
                    try
                    {
                        bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lane-" + DumpLaneName + ".png"),
                            System.Drawing.Imaging.ImageFormat.Png);
                        Log(string.Format("dump(lane {0}) line1='{1}' line2='{2}' size={3}x{4} at=({5},{6})",
                            DumpLaneName, primary, source, wi, hi, Left, Top));
                    }
                    catch (Exception ex) { Log("lane dump failed " + ex.Message); }
                }
                Apply(bmp);
            }
        }
    }

    // ---------- 警情状态卡（原生 PoliceChannelOverlay 的 statusCard） ----------
    Dictionary<string, object> policeStatus;
    // 预览用的假警情快照：调卡片位置时得把“追捕状态卡”也画出来，否则看不出整块多高
    Dictionary<string, object> demoPrevStatus;
    long demoPrevChangeUs;
    public bool DemoStatusOn;

    static Dictionary<string, object> DemoStatus()
    {
        var st = new Dictionary<string, object>();
        var ws = new Dictionary<string, object>(); ws["state"] = "pursuit"; st["wantedStyle"] = ws;
        var vis = new Dictionary<string, object>(); vis["state"] = "visual"; vis["updatedAt"] = "demo"; st["visual"] = vis;
        var sea = new Dictionary<string, object>(); sea["state"] = "active"; st["search"] = sea;
        var loc = new Dictionary<string, object>(); loc["place"] = "滨海大道 1200 号"; loc["direction"] = "向北"; st["location"] = loc;
        var mob = new Dictionary<string, object>(); mob["description"] = "轿车"; mob["colorLabel"] = "黑色"; st["mobility"] = mob;
        var sus = new Dictionary<string, object>(); sus["label"] = "2 名嫌犯"; st["suspects"] = sus;
        var app = new Dictionary<string, object>(); app["description"] = "男性 · 中等身材"; st["appearance"] = app;
        // 支援单位（原生卡底部那排 chip）：路障已设、直升机在场、特警在途。
        // updatedAt 用递增计数，样例在预览里不会因为「20 秒没刷新」自己消失
        demoDepTick++;
        string tick = "demo" + demoDepTick;
        var dep1 = new Dictionary<string, object>(); dep1["unit"] = "路障"; dep1["stage"] = "on_scene"; dep1["label"] = "公路路障已设置"; dep1["updatedAt"] = tick;
        var dep2 = new Dictionary<string, object>(); dep2["unit"] = "空中单位"; dep2["stage"] = "on_scene"; dep2["updatedAt"] = tick;
        var dep3 = new Dictionary<string, object>(); dep3["unit"] = "特警"; dep3["stage"] = "en_route"; dep3["updatedAt"] = tick;
        st["deployments"] = new List<object> { dep1, dep2, dep3 };
        return st;
    }
    static int demoDepTick;

    public void EnterDemoStatus()
    {
        if (!DemoStatusOn)
        {
            demoPrevStatus = policeStatus;
            demoPrevChangeUs = lastPoliceChangeUs;
            DemoStatusOn = true;
        }
        policeStatus = DemoStatus();
        lastPoliceChangeUs = Worker.NowUs();
        policeLostUs = 0;
        statusSeenUs = Worker.NowUs();
    }

    public void ClearDemoStatus()
    {
        if (!DemoStatusOn) return;
        DemoStatusOn = false;
        policeStatus = demoPrevStatus;
        lastPoliceChangeUs = demoPrevChangeUs;
        demoPrevStatus = null;
        demoPrevChangeUs = 0;
    }
    long policeLostUs;      // worker 下发 null 的时刻；0 = 当前有有效状态
    long standDownUs;       // 首次看到"全体撤退"的时刻；显示 8 秒后收卡
    long statusSeenUs;      // 当前这份警情快照的到达时刻（本地时钟）
    // 上游 updatedAt 是引擎音频轴（秒），不是 Unix 时间，没法直接和本地时间比。
    // 所以用"本地第一次看到这个键的时刻"来算新鲜度，updatedAt 只当去重标识。
    Dictionary<string, long> seenAt = new Dictionary<string, long>();

    long Seen(string key)
    {
        long t;
        if (!seenAt.TryGetValue(key, out t))
        {
            t = Worker.NowUs();
            seenAt[key] = t;
        }
        return t;
    }

    void NotePoliceKeys(Dictionary<string, object> d)
    {
        var live = new HashSet<string>();
        var vis = SubDict(d, "visual");
        if (vis != null) live.Add("vis@" + SV(vis, "updatedAt"));
        object depObj;
        if (d.TryGetValue("deployments", out depObj) && depObj != null)
        {
            var en = depObj as System.Collections.IEnumerable;
            if (en != null && !(depObj is string))
            {
                foreach (var o in en)
                {
                    var it = o as Dictionary<string, object>;
                    if (it != null) live.Add("dep@" + SV(it, "unit") + "@" + SV(it, "updatedAt"));
                }
            }
        }
        var ev = SubDict(d, "majorEvent");
        if (ev != null) live.Add("ev@" + SV(ev, "label") + "@" + SV(ev, "updatedAt"));
        var drop = new List<string>();
        foreach (var k in seenAt.Keys) if (!live.Contains(k)) drop.Add(k);
        foreach (var k in drop) seenAt.Remove(k);
    }
    string lastCardNull;    // 上一次卡片收起的原因，避免同原因刷屏
    long lastCardTick = -1;
    long lastPoliceChangeUs;    // 最近一次警情内容真的变了（＝听到新的警用语音）
    string policeSig = "";

    public void SetPolice(Dictionary<string, object> d)
    {
        if (d == null)
        {
            // worker 的 null 来自音频断流（gap/stale_pcm/reset），不代表案件结束，
            // 只是"这段时间没听见"，档案要留着。真正结束走 search=standdown 或静默超时。
            return;
        }
        policeStatus = d;
        policeLostUs = 0;
        statusSeenUs = Worker.NowUs();
        // 同一份快照会被反复下发，只有内容变过才算"有新警情"，用来给静默超时计时
        string sig = SV(SubDict(d, "lastReport"), "occurrence") + "@" + SV(SubDict(d, "lastReport"), "updatedAt")
                   + "@" + SV(SubDict(d, "wantedStyle"), "updatedAt") + "@" + SV(SubDict(d, "visual"), "updatedAt")
                   + "@" + SV(SubDict(d, "mobility"), "updatedAt") + "@" + SV(SubDict(d, "search"), "updatedAt");
        if (sig != policeSig) { policeSig = sig; lastPoliceChangeUs = Worker.NowUs(); }
        NotePoliceKeys(d);
        Render();
    }

    static Dictionary<string, object> SubDict(Dictionary<string, object> d, string k)
    {
        object v;
        if (d != null && d.TryGetValue(k, out v)) return v as Dictionary<string, object>;
        return null;
    }

    static string SV(Dictionary<string, object> d, string k)
    {
        object v;
        if (d != null && d.TryGetValue(k, out v) && v != null)
            return Convert.ToString(v, CultureInfo.InvariantCulture).Trim();
        return "";
    }

    // ---- 支援单位（deployments）的展示词表，与原生 supportPhase/stageLabel 对齐 ----
    static string SupportPhase(string stage)
    {
        switch (stage)
        {
            case "requested": case "ordered": case "authorized":
            case "dispatched": case "expected": return "pending";
            case "en_route": case "arriving": return "incoming";
            case "withdrawing": case "returning": return "leaving";
            case "refueling": case "unavailable": return "unavailable";
            default: return stage ?? "";
        }
    }

    static int SupportRank(string phase)
    {
        switch (phase)
        {
            case "on_scene": return 0;
            case "incoming": return 1;
            case "deploying": return 2;
            case "pending": return 3;
            case "reported": return 4;
            case "unavailable": return 5;
            case "leaving": return 6;
            case "withdrawn": return 7;
            default: return 99;
        }
    }

    static string StageGlyph(string stage)
    {
        switch (SupportPhase(stage))
        {
            case "pending": return "◷";
            case "incoming": return "→";
            case "on_scene": return "▲";
            case "leaving": case "withdrawn": return "↶";
            case "unavailable": return "⊘";
            case "deploying": return "»";
            default: return "·";
        }
    }

    static string StageLabel(Dictionary<string, object> it)
    {
        string unit = SV(it, "unit");
        if (unit.Length == 0) unit = "支援";
        string phase = SupportPhase(SV(it, "stage"));
        // 引擎那一路叫「空中单位」，屏上照原生叫「直升机」更好认
        if (unit == "空中单位") unit = "直升机";
        if (unit == "路障")
        {
            if (phase == "pending") return "路障待部署";
            if (phase == "on_scene")
            {
                string l0 = SV(it, "label");
                return l0.Length > 0 ? l0 : "路障已设置";
            }
        }
        switch (phase)
        {
            case "pending": return "等待" + unit;
            case "incoming": return unit + "在途";
            case "on_scene": return unit + "已到场";
            case "leaving": return unit + "撤离中";
            case "withdrawn": return unit + "已撤离";
            case "unavailable": return unit + "不可用";
            case "deploying": return unit + "部署中";
            case "reported": return unit + "通报";
            default:
                {
                    string l1 = SV(it, "label");
                    return l1.Length > 0 ? l1 : unit;
                }
        }
    }

    static string AgeTextUs(long ageUs)
    {
        if (ageUs < 0) return "";
        double s = ageUs / 1000000.0;
        if (s < 5) return "刚刚";
        if (s < 60) return ((int)s) + "秒前";
        if (s < 3600) return ((int)(s / 60)) + "分钟前";
        return ((int)(s / 3600)) + "小时前";
    }

    static bool IsFreshSec(double updatedAtSec, double maxSec)
    {
        if (updatedAtSec <= 0) return false;
        double age = (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0) - updatedAtSec;
        return age >= 0 && age <= maxSec;
    }

    static string AgeText(double updatedAtSec)
    {
        if (updatedAtSec <= 0) return "";
        double age = (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0) - updatedAtSec;
        if (age < 0) age = 0;
        if (age < 5) return "刚刚";
        if (age < 60) return ((int)age) + "秒前";
        if (age < 3600) return ((int)(age / 60)) + "分钟前";
        return ((int)(age / 3600)) + "小时前";
    }

    static double SD(Dictionary<string, object> d, string k)
    {
        object v;
        if (d != null && d.TryGetValue(k, out v) && v != null)
        {
            double x;
            if (double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out x)) return x;
        }
        return 0;
    }

    // 折行（不省略、不截断，按字符断行）
    static List<string> WrapLines(Graphics gm, string s, Font f, float maxW)
    {
        var res = new List<string>();
        if (s == null) return res;
        s = s.Trim();
        if (s.Length == 0) return res;
        string cur = "";
        foreach (char ch in s)
        {
            string test = cur + ch;
            if (cur.Length > 0 && gm.MeasureString(test, f, PointF.Empty, StringFormat.GenericTypographic).Width > maxW)
            {
                res.Add(cur);
                cur = (ch == ' ') ? "" : ch.ToString();
            }
            else cur = test;
        }
        if (cur.Length > 0) res.Add(cur);
        return res;
    }

    // 卡片为什么收起来了：只记一次，方便事后对账
    void NoteCardOff(string why, Dictionary<string, object> d)
    {
        if (why == lastCardNull) return;
        lastCardNull = why;
        string keys = "";
        if (d != null)
        {
            var ks = new List<string>();
            foreach (var k in d.Keys) ks.Add(k);
            ks.Sort();
            keys = " 键=" + string.Join(",", ks.ToArray());
        }
        try { Log("[警情] 卡片收起：" + why + keys); } catch { }
    }

    Bitmap BuildStatusCard(float unit)
    {
        var d = policeStatus;
        if (d == null) { NoteCardOff("无状态", null); return null; }
        // 状态断了以后先留着，6 秒还没续上才收掉（别一秒闪空）
        if (policeLostUs != 0 && Worker.NowUs() - policeLostUs > 6000000) { NoteCardOff("断流超6秒", d); return null; }
        // 上游只在听到新的警用语音时刷新状态，从不主动置空：30 秒没有任何新事实，
        // 说明这起事件已经结束，卡片退场（新一轮通缉里有新通话会重新弹出来）
        if (lastPoliceChangeUs != 0 && Worker.NowUs() - lastPoliceChangeUs > 30000000) { NoteCardOff("静默30秒", d); return null; }
        var wantedStyle = SubDict(d, "wantedStyle");
        var visual = SubDict(d, "visual");
        var search = SubDict(d, "search");
        var loc = SubDict(d, "location");
        var mob = SubDict(d, "mobility");
        var threat = SubDict(d, "threat");
        var susp = SubDict(d, "suspects");

        string head = "";
        string ws = SV(wantedStyle, "state").ToLowerInvariant();
        if (ws.IndexOf("heat") == 0)
            head = SV(wantedStyle, "traitsKnown").ToLowerInvariant() == "true" ? "区域警戒 · 特征已知" : "区域警戒 · 特征未知";
        string vs = SV(visual, "state").ToLowerInvariant();
        string vLabel = vs == "visual" ? "报告目视" : vs == "regained" ? "恢复目视" : vs == "lost" ? "失去目视"
                      : vs == "reported" ? "接到报案" : vs == "suspected" ? "疑似发现" : "";
        // 原生 visualStale：过期通报前面挂“末次：”，别让旧目视冒充当前目视
        if (vLabel.Length > 0 && Worker.NowUs() - Seen("vis@" + SV(visual, "updatedAt")) > 30000000) vLabel = "末次：" + vLabel;
        string ss = SV(search, "state").ToLowerInvariant();
        string sLabel = ss == "active" ? "继续搜索" : ss == "ordered" ? "已下达搜索指令" : ss == "standdown" ? "已下达撤回指令" : SV(search, "label");
        if (head.Length == 0)
        {
            // 原生 mergeSearch：失去目视 + 搜索中，两条合成一行
            bool mergeSearch = visual != null && search != null && ss == "active" && vs == "lost";
            if (vLabel.Length > 0 && mergeSearch) head = vLabel + " · " + sLabel;
            else if (vLabel.Length > 0) head = vLabel;
            else if (sLabel.Length > 0) head = sLabel;
            else if (ws == "reported") head = "接到报案";
            else if (ws == "inactive") head = "未激活";
            else if (ws == "responding") head = "正在响应";
        }

        // 与原生 wantedDisplayState 同源：优先用 wantedStyle，缺了就从 visual 推
        string dstate = ws.Length > 0 ? ws
            : (vs == "visual" || vs == "regained") ? "pursuit"
            : vs == "lost" ? "visual_lost"
            : (vs == "reported" || vs == "suspected") ? "reported" : "responding";
        // 失去目视时 0.5 秒一次在 153→255 灰度之间呼吸（原生 wantedPulse）
        bool pulseHigh = (Worker.NowUs() / 500000) % 2 == 0;
        Color tone;
        if (dstate == "inactive") tone = Color.FromArgb(59, 59, 59);
        else if (dstate.IndexOf("heat") == 0) tone = Color.FromArgb(237, 41, 57);
        else if (dstate == "visual_lost") tone = pulseHigh ? Color.FromArgb(255, 255, 255) : Color.FromArgb(153, 153, 153);
        else if (dstate == "pursuit" || dstate == "reported") tone = Color.FromArgb(255, 255, 255);
        else tone = Color.FromArgb(153, 153, 153);
        bool toneDashed = dstate == "reported" || dstate == "heat_unknown";

        // 只有"全体撤退"才让档案退场，且留 8 秒给人读完
        if (ss == "standdown")
        {
            if (standDownUs == 0) standDownUs = Worker.NowUs();
            if (Worker.NowUs() - standDownUs > 8000000) { NoteCardOff("撤退指令已显示8秒", d); return null; }
        }
        else standDownUs = 0;

        var rows = new List<string[]>();
        if (loc != null)
        {
            string p = SV(loc, "place"), dir = SV(loc, "direction");
            if (p.Length == 0) p = SV(loc, "label");
            if (p.Length > 0) rows.Add(new string[] { "最后位置", dir.Length > 0 ? p + " · " + dir : p, "", "pin" });
        }
        if (mob != null)
        {
            string mv = SV(mob, "description");
            if (mv.Length == 0) mv = SV(mob, "model");
            if (mv.Length == 0) mv = SV(mob, "vehicleClass");
            if (mv.Length == 0 && SV(mob, "mode").ToLowerInvariant() == "foot") mv = "徒步";
            if (mv.Length > 0)
            {
                // 原生这行是「红色跑车」：颜色单独标红，车型跟颜色拼一起
                string col = SV(mob, "colorLabel");
                if (col.Length > 0 && mv.IndexOf(col) < 0) mv = col + mv;
                rows.Add(new string[] { "载具", mv, col, "car" });
            }
        }
        if (susp != null)
        {
            string sl = SV(susp, "label"), stt = SV(susp, "state").ToLowerInvariant();
            if (sl.Length == 0 && stt == "split") sl = "多名嫌犯 · 已分开";
            if (sl.Length > 0) rows.Add(new string[] { "嫌犯", sl, "", "" });
        }
        var app = SubDict(d, "appearance");
        if (app != null)
        {
            string desc = SV(app, "description");
            if (desc.Length == 0)
            {
                string sex = SV(app, "sex"), build = SV(app, "build"), age = SV(app, "age");
                desc = (sex + (build.Length > 0 ? " · " + build : "") + (age.Length > 0 ? " · " + age : "")).Trim();
            }
            if (desc.Length > 0) rows.Add(new string[] { "外观", desc, "", "" });
        }
        object cl;
        if (d.TryGetValue("clothing", out cl) && cl != null)
        {
            var en = cl as System.Collections.IEnumerable;
            if (en != null && !(cl is string))
            {
                var partsOut = new List<string>();
                foreach (var o in en)
                {
                    var person = o as Dictionary<string, object>;
                    var parts = SubDict(person, "parts");
                    if (parts == null) continue;
                    string[] keys = { "headgear", "fullBody", "top", "bottom" };
                    string[] labs = { "头部", "全身", "上装", "下装" };
                    for (int i = 0; i < keys.Length; i++)
                    {
                        var part = SubDict(parts, keys[i]);
                        if (part == null) continue;
                        string val = (SV(part, "colorLabel") + SV(part, "type")).Trim();
                        if (val.Length == 0) val = SV(part, "description");
                        if (val.Length > 0) partsOut.Add(labs[i] + " " + val);
                    }
                    break;
                }
                if (partsOut.Count > 0) rows.Add(new string[] { "衣着", string.Join(" · ", partsOut.ToArray()), "", "" });
            }
        }
        if (threat != null)
        {
            string tl = SV(threat, "label");
            if (tl.Length > 0) rows.Add(new string[] { "威胁", tl, "", "" });
        }
        // 支援单位：原生状态卡底部那排 chip，20 秒内有效，按阶段紧急度排序
        var deps = new List<string[]>();
        var depAlarm = new List<bool>();
        object depObj;
        if (d.TryGetValue("deployments", out depObj) && depObj != null)
        {
            var den = depObj as System.Collections.IEnumerable;
            if (den != null && !(depObj is string))
            {
                var keep = new List<Dictionary<string, object>>();
                foreach (var o in den)
                {
                    var it = o as Dictionary<string, object>;
                    if (it == null) continue;
                    if (SV(it, "stage").Length == 0) continue;
                    if (Worker.NowUs() - Seen("dep@" + SV(it, "unit") + "@" + SV(it, "updatedAt")) > 20000000) continue;
                    keep.Add(it);
                }
                keep.Sort((a, b) => SupportRank(SupportPhase(SV(a, "stage"))).CompareTo(SupportRank(SupportPhase(SV(b, "stage")))));
                foreach (var it in keep) { deps.Add(new string[] { StageGlyph(SV(it, "stage")), StageLabel(it) }); depAlarm.Add(SupportPhase(SV(it, "stage")) == "on_scene"); }
            }
        }
        if (rows.Count > 6) rows = rows.GetRange(0, 6);
        if (head.Length == 0 && rows.Count == 0 && deps.Count == 0) { NoteCardOff("无可显示字段", d); return null; }
        lastCardNull = null;

        float pScale = Math.Max(11, Math.Min(48, Style.PoliceSize)) / 16f;
        int pxHead = Math.Max(11, (int)Math.Round(17 * unit * pScale));
        int pxBody = Math.Max(9, (int)Math.Round(14 * unit * pScale));
        int pxMeta = Math.Max(8, (int)Math.Round(12 * unit * pScale));
        float pad = 16 * unit * pScale, padV = 13 * unit * pScale, labelW = 62 * unit * pScale, colGap = 10 * unit * pScale;
        float rowGap = 9 * unit * pScale, lineGap = 4 * unit * pScale;

        double updated = 0;
        if (wantedStyle != null) updated = SD(wantedStyle, "updatedAt");
        if (updated <= 0 && visual != null) updated = SD(visual, "updatedAt");
        string ageStr = statusSeenUs == 0 ? "" : AgeTextUs(Worker.NowUs() - statusSeenUs);

        using (var gm = Graphics.FromHwnd(IntPtr.Zero))
        using (var fHead = new Font("Microsoft YaHei UI", pxHead, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fBody = new Font("Microsoft YaHei UI", pxBody, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var fMeta = new Font("Microsoft YaHei UI", pxMeta, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            var sfL = (StringFormat)StringFormat.GenericTypographic.Clone();
            sfL.Alignment = StringAlignment.Near; sfL.LineAlignment = StringAlignment.Near; sfL.FormatFlags |= StringFormatFlags.NoWrap;
            var sfR = (StringFormat)StringFormat.GenericTypographic.Clone();
            sfR.Alignment = StringAlignment.Far; sfR.LineAlignment = StringAlignment.Near; sfR.FormatFlags |= StringFormatFlags.NoWrap;

            // chip 宽度先量出来：三枚 chip 能挤一行时把卡加宽到刚好放下（原生也是按内容撑宽）
            float chipGap0 = 6 * unit * pScale;
            var chipWidths = new List<float>();
            foreach (var dp in deps)
            {
                float g0 = gm.MeasureString(dp[0], fMeta, PointF.Empty, StringFormat.GenericTypographic).Width;
                float l0 = gm.MeasureString(dp[1], fMeta, PointF.Empty, StringFormat.GenericTypographic).Width;
                chipWidths.Add(20 * unit * pScale + g0 + 5 * unit * pScale + l0);
            }
            float chipRowW = 0;
            foreach (float cw0 in chipWidths) chipRowW += cw0 + chipGap0;
            if (chipWidths.Count > 0) chipRowW -= chipGap0;
            float cardW = Math.Max(300 * unit * pScale, Math.Min(pad * 2 + chipRowW, 460 * unit * pScale));
            float valW = cardW - pad * 2 - labelW - colGap;
            float headH = fHead.GetHeight(gm), bodyH = fBody.GetHeight(gm), metaH = fMeta.GetHeight(gm);

            var wrapped = new List<List<string>>();
            float rowsH = 0;
            foreach (var r in rows)
            {
                var ls = WrapLines(gm, r[1], fBody, valW);
                if (ls.Count == 0) ls.Add("");
                wrapped.Add(ls);
                rowsH += ls.Count * bodyH + (ls.Count - 1) * lineGap + rowGap;
            }
            float h = padV * 2 + headH + 10 * unit + 1 + 10 * unit + rowsH;

            // 支援单位 chip 的换行布局
            float chipH = Math.Max(18 * unit * pScale, metaH + 6 * unit * pScale);
            float chipGap = 6 * unit * pScale;
            float innerW = cardW - pad * 2;
            var chipRows = new List<List<int>>();
            var chipCur = new List<int>();
            float chipCx = 0;
            for (int i = 0; i < deps.Count; i++)
            {
                float gw0 = gm.MeasureString(deps[i][0], fMeta, PointF.Empty, StringFormat.GenericTypographic).Width;
                float lw0 = gm.MeasureString(deps[i][1], fMeta, PointF.Empty, StringFormat.GenericTypographic).Width;
                float cw0 = 20 * unit * pScale + gw0 + 5 * unit * pScale + lw0;
                if (chipCur.Count > 0 && chipCx + cw0 > innerW) { chipRows.Add(chipCur); chipCur = new List<int>(); chipCx = 0; }
                chipCur.Add(i);
                chipCx += cw0 + chipGap;
            }
            if (chipCur.Count > 0) chipRows.Add(chipCur);
            float chipsH = chipRows.Count > 0 ? chipGap + chipRows.Count * chipH + (chipRows.Count - 1) * chipGap : 0;
            h += chipsH;
            int wi = (int)Math.Ceiling(cardW) + 1, hi = (int)Math.Ceiling(h) + 1;

            var bmp = new Bitmap(wi, hi, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                using (var bg = new SolidBrush(Color.FromArgb(153, 16, 16, 16)))
                using (var path = RoundRect(new RectangleF(0, 0, wi - 1, hi - 1), 16 * unit))
                {
                    g.FillPath(bg, path);
                    // 边框颜色跟着警星状态走（原生 cPlateStroke = wantedRailTone@0.62）
                    using (var bp = new Pen(Color.FromArgb(158, tone), Math.Max(1f, unit)))
                    {
                        if (toneDashed) bp.DashStyle = DashStyle.Dash;
                        using (var op = RoundRect(new RectangleF(0.5f, 0.5f, wi - 2f, hi - 2f), 16 * unit))
                            g.DrawPath(bp, op);
                    }
                }

                float y = padV;
                if (head.Length > 0)
                {
                    using (var hb = new SolidBrush(Color.FromArgb(255, 255, 255)))
                        g.DrawString(head, fHead, hb, new RectangleF(pad, y, cardW - pad * 2 - 76 * unit, headH * 2.2f), sfL);
                    if (ageStr.Length > 0)
                    {
                        using (var ab = new SolidBrush(Color.FromArgb(181, 185, 192)))
                            g.DrawString(ageStr, fMeta, ab, new RectangleF(cardW - pad - 72 * unit, y + 2 * unit, 72 * unit, metaH * 2.2f), sfR);
                    }
                    y += headH + 10 * unit;
                    using (var dp = new Pen(Color.FromArgb(38, 255, 255, 255), Math.Max(1f, unit)))
                        g.DrawLine(dp, pad, y, cardW - pad, y);
                    y += 10 * unit;
                }

                for (int i = 0; i < rows.Count; i++)
                {
                    // 行首的小图标（载具 / 位置），跟原生 statusCard 一样是描边图标
                    string icon = rows[i].Length > 3 ? rows[i][3] : "";
                    float lx = pad;
                    if (icon.Length > 0)
                    {
                        DrawRowIcon(g, icon, pad, y + metaH * 0.55f, 13 * unit * pScale, Color.FromArgb(181, 185, 192));
                        lx = pad + 17 * unit * pScale;
                    }
                    using (var lb = new SolidBrush(Color.FromArgb(181, 185, 192)))
                        g.DrawString(rows[i][0], fMeta, lb, new RectangleF(lx, y + 2 * unit, Math.Max(10, labelW - (lx - pad)), metaH * 2.2f), sfL);
                    float vx = pad + labelW + colGap;
                    float vy = y;
                    string red = rows[i].Length > 2 ? rows[i][2] : "";
                    for (int li = 0; li < wrapped[i].Count; li++)
                    {
                        string ln = wrapped[i][li];
                        if (li == 0 && red.Length > 0 && ln.StartsWith(red))
                        {
                            // 颜色词单独标红（红色跑车），其余仍白
                            float rw = gm.MeasureString(red, fBody, PointF.Empty, StringFormat.GenericTypographic).Width;
                            using (var rb2 = new SolidBrush(Color.FromArgb(237, 41, 57)))
                                g.DrawString(red, fBody, rb2, new RectangleF(vx, vy, rw + 2 * unit, bodyH * 2.2f), sfL);
                            using (var vb = new SolidBrush(Color.FromArgb(255, 255, 255)))
                                g.DrawString(ln.Substring(red.Length), fBody, vb, new RectangleF(vx + rw, vy, Math.Max(4, valW + 2 * unit - rw), bodyH * 2.2f), sfL);
                        }
                        else
                        {
                            using (var vb = new SolidBrush(Color.FromArgb(255, 255, 255)))
                                g.DrawString(ln, fBody, vb, new RectangleF(vx, vy, valW + 2 * unit, bodyH * 2.2f), sfL);
                        }
                        vy += bodyH + lineGap;
                    }
                    y += wrapped[i].Count * bodyH + (wrapped[i].Count - 1) * lineGap + rowGap;
                }

                // 支援单位 chip：图标 + 中文阶段，一行放不下就换行
                if (chipRows.Count > 0)
                {
                    y += chipGap;
                    var sfV = (StringFormat)StringFormat.GenericTypographic.Clone();
                    sfV.Alignment = StringAlignment.Near; sfV.LineAlignment = StringAlignment.Center;
                    sfV.FormatFlags |= StringFormatFlags.NoWrap;
                    for (int ri = 0; ri < chipRows.Count; ri++)
                    {
                        float cx2 = pad;
                        foreach (int idx in chipRows[ri])
                        {
                            string gch = deps[idx][0], lbl = deps[idx][1];
                            float gw = gm.MeasureString(gch, fMeta, PointF.Empty, StringFormat.GenericTypographic).Width;
                            float lw = gm.MeasureString(lbl, fMeta, PointF.Empty, StringFormat.GenericTypographic).Width;
                            float cw = 20 * unit * pScale + gw + 5 * unit * pScale + lw;
                            var cr = new RectangleF(cx2, y, cw, chipH);
                            // 已到场＝红底红框（原生 alert chip），在途/部署中＝灰框
                            bool alarm = idx < depAlarm.Count && depAlarm[idx];
                            using (var cb = new SolidBrush(alarm ? Color.FromArgb(168, 74, 18, 20) : Color.FromArgb(16, 255, 255, 255)))
                            using (var cp = new Pen(alarm ? Color.FromArgb(219, 214, 60, 62) : Color.FromArgb(52, 255, 255, 255), Math.Max(1f, unit)))
                            using (var cpath = RoundRect(cr, 4 * unit * pScale))
                            {
                                g.FillPath(cb, cpath);
                                g.DrawPath(cp, cpath);
                            }
                            using (var gb = new SolidBrush(alarm ? Color.FromArgb(255, 233, 120, 118) : Color.FromArgb(200, 200, 200)))
                                g.DrawString(gch, fMeta, gb, new RectangleF(cx2 + 8 * unit * pScale, y, gw + 3, chipH), sfV);
                            using (var lb2 = new SolidBrush(alarm ? Color.FromArgb(255, 255, 255) : Color.FromArgb(240, 240, 240)))
                                g.DrawString(lbl, fMeta, lb2, new RectangleF(cx2 + 8 * unit * pScale + gw + 5 * unit * pScale, y, lw + 3, chipH), sfV);
                            cx2 += cw + chipGap;
                        }
                        y += chipH + chipGap;
                    }
                }
            }
            return bmp;
        }
    }
    // ---------- 重大事件条（原生 majorEventCard）：状态卡下方，6.5 秒自动退场 ----------
    Bitmap BuildMajorEvent(float unit)
    {
        var d = policeStatus;
        if (d == null) return null;
        var ev = SubDict(d, "majorEvent");
        if (ev == null) return null;
        string label = SV(ev, "label");
        if (label.Length == 0) return null;
        // 用本地看到这条的时间算 6.5 秒期限，updatedAt 只做去重
        long since = Seen("ev@" + label + "@" + SV(ev, "updatedAt"));
        double age = (Worker.NowUs() - since) / 1000000.0;
        if (age > 6.5) return null;
        string kind = SV(ev, "kind");
        bool radio = kind == "radio_report";
        bool crit = kind == "officer_down";
        float remain = (float)Math.Max(0, Math.Min(1, 1 - age / 6.5));

        float pScale = Math.Max(11, Math.Min(48, Style.PoliceSize)) / 16f;
        int pxBody = Math.Max(10, (int)Math.Round(14 * unit * pScale));
        int pxMeta = Math.Max(8, (int)Math.Round(11 * unit * pScale));
        float cardW = 300 * unit * pScale;
        float pad = 10 * unit * pScale;

        using (var gm = Graphics.FromHwnd(IntPtr.Zero))
        using (var fBody = new Font("Microsoft YaHei UI", pxBody, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fMeta = new Font("Microsoft YaHei UI", pxMeta, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            string glyph = radio ? "·" : "▲";
            string tail = radio ? "无线电通报" : "警情变更";
            float gw = gm.MeasureString(glyph, fBody, PointF.Empty, StringFormat.GenericTypographic).Width;
            float lw = gm.MeasureString(label, fBody, PointF.Empty, StringFormat.GenericTypographic).Width;
            float tw = gm.MeasureString(tail, fMeta, PointF.Empty, StringFormat.GenericTypographic).Width;
            float gap = 7 * unit * pScale;
            float need = pad * 2 + gw + gap + lw + gap + tw;
            float w = Math.Max(cardW, need);
            float h = Math.Max(30 * unit * pScale, gm.MeasureString(label, fBody).Height + 12 * unit * pScale);
            int wi = (int)Math.Ceiling(w) + 1, hi = (int)Math.Ceiling(h) + 1;

            var bmp = new Bitmap(wi, hi, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                Color bgc = crit ? Color.FromArgb(209, 41, 11, 11) : Color.FromArgb(153, 16, 16, 16);
                Color brc = crit ? Color.FromArgb(255, 237, 41, 57) : Color.FromArgb(120, 255, 255, 255);
                using (var bg = new SolidBrush(bgc))
                using (var bp = new Pen(brc, Math.Max(1f, unit)))
                using (var path = RoundRect(new RectangleF(0, 0, wi - 1, hi - 1), 10 * unit * pScale))
                {
                    g.FillPath(bg, path);
                    g.DrawPath(bp, path);
                }
                var sfV = (StringFormat)StringFormat.GenericTypographic.Clone();
                sfV.Alignment = StringAlignment.Near; sfV.LineAlignment = StringAlignment.Center;
                sfV.FormatFlags |= StringFormatFlags.NoWrap;
                float bx = pad;
                using (var gb = new SolidBrush(crit ? Color.FromArgb(237, 41, 57) : Color.FromArgb(196, 196, 196)))
                    g.DrawString(glyph, fBody, gb, new RectangleF(bx, 0, gw + 3, hi - 1), sfV);
                bx += gw + gap;
                using (var lb = new SolidBrush(Color.FromArgb(255, 255, 255)))
                    g.DrawString(label, fBody, lb, new RectangleF(bx, 0, lw + 3, hi - 1), sfV);
                using (var tb = new SolidBrush(Color.FromArgb(196, 196, 196)))
                    g.DrawString(tail, fMeta, tb, new RectangleF(wi - 1 - pad - tw, 0, tw + 3, hi - 1), sfV);
                // 底部余量条：告诉玩家这条是临时的
                using (var rb = new SolidBrush(crit ? Color.FromArgb(217, 237, 41, 57) : Color.FromArgb(217, 196, 196, 196)))
                    g.FillRectangle(rb, 0, hi - 1 - Math.Max(1f, 2 * unit), (wi - 1) * remain, Math.Max(1f, 2 * unit));
            }
            return bmp;
        }
    }

    public void Tick()
    {
        if (IsPolice)
        {
            // 字幕到期只是"不再刷新"，还要看会不会被同一句续期；宽限期内保持不动
            if (untilUs > 0 && Worker.NowUs() > untilUs && (line1.Length > 0 || line2.Length > 0))
            {
                if (graceUntilUs == 0) graceUntilUs = Worker.NowUs() + 750000;
                else if (Worker.NowUs() > graceUntilUs)
                {
                    lastHiddenText = line1;
                    lastHiddenUs = Worker.NowUs();
                    line1 = line2 = "";
                    graceUntilUs = 0;
                    tickerOff = 0f;
                    Render();
                }
            }
            else if (policeStatus != null)
            {
                // 状态卡的“N秒前”和重大事件条余量每秒刷新
                long slot = Worker.NowUs() / 1000000;
                if (slot != lastCardTick)
                {
                    lastCardTick = slot;
                    Render();
                }
            }
            // 超宽时像原生 DispatchTicker 那样横向滚一遍
            if (Math.Max(tickerOverflow, tickerOverflowSrc) > 2f && line1.Length > 0 && untilUs > Worker.NowUs())
            {
                float unit = Screen.PrimaryScreen.Bounds.Width / 1920f;
                long el = (Worker.NowUs() - tickerStartUs) / 1000;   // ms
                float v = el > 1200 ? (el - 1200) * 42f * unit / 1000f : 0f;
                if (v <= Math.Max(tickerOverflow, tickerOverflowSrc) + 24f * unit)
                {
                    if (Math.Abs(v - tickerOff) > 0.5f) { tickerOff = v; Render(); }
                }
                else { tickerStartUs = Worker.NowUs(); tickerOff = 0f; Render(); }
            }
            return;
        }
        if (untilUs > 0 && Worker.NowUs() > untilUs && (line1.Length > 0 || line2.Length > 0))
        {
            if (graceUntilUs == 0) graceUntilUs = Worker.NowUs() + 750000;
            else if (Worker.NowUs() > graceUntilUs)
            {
                lastHiddenText = line1;
                lastHiddenUs = Worker.NowUs();
                line1 = line2 = "";
                graceUntilUs = 0;
                Render();
            }
        }
    }

    void Render()
    {
        if (!IsHandleCreated) return;
        if (IsPolice)
        {
            if (PoliceMode == 2) RenderExtraPolice();
            else if (PoliceMode == 3) RenderLane();
            else RenderPlate();
            return;
        }
        int w = Width, h = Height;
        using (var maskFill = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        using (var maskOut = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        using (var colorMap = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        using (var outbmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            var rect1 = RectangleF.Empty;
            var rect2 = RectangleF.Empty;
            using (var g = Graphics.FromImage(maskFill))
            using (var go = Graphics.FromImage(maskOut))
            using (var gc = Graphics.FromImage(colorMap))
            {
                g.Clear(Color.Black);
                go.Clear(Color.Black);
                gc.Clear(Color.Black);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                go.SmoothingMode = SmoothingMode.AntiAlias;
                gc.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                go.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

                if (visibleOn && (line1.Length > 0 || line2.Length > 0))
                {
                    using (var white = new SolidBrush(Color.White))
                    using (var subBrush = new SolidBrush(Style.SubColor))
                    using (var enBrush = new SolidBrush(Style.Blend(Style.SubColor, Color.Black, 0.10f)))
                    using (var spkBrush = new SolidBrush(Style.SpeakerColor))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    using (var sfL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    using (var f1 = new Font("Microsoft YaHei UI", FitSize(g, line1, fontSize), FontStyle.Regular, GraphicsUnit.Pixel))
                    using (var f2 = new Font("Microsoft YaHei UI", FitSize(g, line2, Math.Max(12f, fontSize * 0.80f)), FontStyle.Regular, GraphicsUnit.Pixel))
                    {
                        float h1 = f1.GetHeight(g);
                        float h2 = f2.GetHeight(g);
                        // 原生 Column spacing 3 是 1080p 逻辑像素，这里按 DPI 一起放大
                        float gap = 3f * Math.Max(1f, fontSize / Math.Max(1f, Style.SubSize));
                        float totalH = 0;
                        if (line1.Length > 0) totalH += h1;
                        if (line2.Length > 0) totalH += h2 + gap;
                        float y = (h - totalH) / 2f;
                        string tag = TagText(speaker);
                        // 横向锚点：贴左/贴右时文字贴屏幕边（留 32 逻辑 px），否则居中
                        bool sideL = Style.SubSide == "left";
                        bool sideR = Style.SubSide == "right";
                        float sidePad = 32f * scale;
                        if (line1.Length > 0)
                        {
                            if (tag.Length > 0)
                            {
                                // 前缀用粉色，正文白色，整体居中：用墨迹宽度排版，绘制矩形多留一个字号防止尾字被裁
                                var tgn = StringFormat.GenericTypographic;
                                float tagInk = g.MeasureString(tag, f1, PointF.Empty, tgn).Width;
                                float txtInk = g.MeasureString(line1, f1, PointF.Empty, tgn).Width;
                                float total = tagInk + txtInk;
                                float x0 = sideL ? sidePad : (sideR ? w - sidePad - total : (w - total) / 2f);
                                if (x0 < 8) x0 = 8;
                                var rTag = new RectangleF(x0, y, w - x0, h1);
                                var rTxt = new RectangleF(x0 + tagInk, y, w - x0 - tagInk, h1);
                                DrawMasked(g, go, tag, f1, rTag, sfL, white);
                                // 原生：电台/播客是粉，路人是暖黄
                                var tagColor = speaker == "路人" ? Color.FromArgb(247, 230, 165) : Style.SpeakerColor;
                                using (var tb = new SolidBrush(tagColor))
                                    gc.DrawString(tag, f1, tb, rTag, sfL);
                                DrawMasked(g, go, line1, f1, rTxt, sfL, white);
                                gc.DrawString(line1, f1, subBrush, rTxt, sfL);
                                rect1 = new RectangleF(x0, y, total, h1);
                            }
                            else
                            {
                                var tgn = StringFormat.GenericTypographic;
                                float ink = g.MeasureString(line1, f1, PointF.Empty, tgn).Width;
                                float bx = sideL ? sidePad : (sideR ? w - sidePad - ink : (w - ink) / 2f);
                                if (bx < 8) bx = 8;
                                rect1 = new RectangleF(bx, y, ink, h1);
                                DrawMasked(g, go, line1, f1, new RectangleF(bx, y, w - bx, h1), sfL, white);
                                gc.DrawString(line1, f1, subBrush, new RectangleF(bx, y, w - bx, h1), sfL);
                            }
                            y += h1;
                        }
                        if (line2.Length > 0)
                        {
                            var tgn2 = StringFormat.GenericTypographic;
                            float ink2 = g.MeasureString(line2, f2, PointF.Empty, tgn2).Width;
                            float bx2 = sideL ? sidePad : (sideR ? w - sidePad - ink2 : (w - ink2) / 2f);
                            if (bx2 < 8) bx2 = 8;
                            rect2 = new RectangleF(bx2, y + gap, ink2, h2);
                            var draw2 = new RectangleF(bx2, y + gap, w - bx2, h2);
                            DrawMasked(g, go, line2, f2, draw2, sfL, white);
                            gc.DrawString(line2, f2, enBrush, draw2, sfL);
                        }
                    }
                }
            }
            if (Tint)
                using (var g = Graphics.FromImage(maskFill))
                    g.FillRectangle(Brushes.White, 0, 0, Math.Min(300, w), 40);

            CompositeColor(maskFill, maskOut, colorMap, outbmp);
            // 原生 GameSubCaption.qml 的文字后面没有任何遮罩，这里也不铺
            bool wantDump = IsPolice ? DumpNextPolice : DumpNext;
            if (wantDump)
            {
                if (IsPolice) DumpNextPolice = false; else DumpNext = false;
                try
                {
                    outbmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, IsPolice ? "police-dump.png" : "hud-dump.png"),
                        System.Drawing.Imaging.ImageFormat.Png);
                    Log(string.Format("dump{0} rect1={1} rect2={2} line1='{3}' line2='{4}' visibleOn={5}",
                        IsPolice ? "(police)" : "", rect1, rect2, line1, line2, visibleOn));
                }
                catch (Exception ex) { Log("dump failed " + ex.Message); }
            }
            Apply(outbmp);
        }
    }

    // 原生 RadioLyricsOverlay.qml 的 contrastVeil：
    // 只在歌词行那一条窄带里、贴着屏幕外缘做线性渐变（采样点 0 / .35 / .65 / 1 = 0 / .05 / .13 / .24），
    // 垂直方向上下各 24px 羽化（edge = min(.2, 24/高度)）。字幕那侧原生没有遮罩。
    static float VeilProfile(float u)   // u=0 文字侧（全透明）→ u=1 屏幕外缘（0.24）
    {
        if (u <= 0f) return 0f;
        if (u >= 1f) return 0.24f;
        if (u < 0.35f) return 0.05f * (u / 0.35f);
        if (u < 0.65f) return 0.05f + 0.08f * ((u - 0.35f) / 0.30f);
        return 0.13f + 0.11f * ((u - 0.65f) / 0.35f);
    }

    public static unsafe void AddVeil(Bitmap bmp, Rectangle band, int mode, float scale, float spanA, float spanB, float alpha = 1f)
    {
        int w = bmp.Width, h = bmp.Height;
        int x0 = Math.Max(0, band.Left), y0 = Math.Max(0, band.Top);
        int x1 = Math.Min(w, band.Right), y1 = Math.Min(h, band.Bottom);
        if (x1 <= x0 || y1 <= y0) return;
        float bh = Math.Max(1f, y1 - y0);
        float feather = Math.Min(bh * 0.2f, 24f * scale);        // 原生 edge=min(.2,24/高度)
        float fp = Math.Max(1f, feather);
        float span = Math.Max(1f, spanB - spanA);
        // 窗口够不到屏幕外缘时（右侧留了边距），最后 16px 收口，免得留一道硬边
        float cut = 16f * scale;
        bool cutRight = mode == 1 && x1 >= w - 1 && spanB < w - 0.5f;
        bool cutLeft = mode == 2 && x0 <= 0 && spanA > 0.5f;
        var rc = new Rectangle(0, 0, w, h);
        var d = bmp.LockBits(rc, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = y0; y < y1; y++)
            {
                float fy = 1f;
                float top = (y - y0) / fp, bot = (y1 - 1 - y) / fp;
                fy = Math.Min(1f, Math.Min(top, bot));
                if (fy <= 0f) continue;
                byte* p = (byte*)d.Scan0 + y * d.Stride;
                for (int x = x0; x < x1; x++)
                {
                    int i = x * 4;
                    if (p[i + 3] >= 8) continue;
                    float u = mode == 2 ? (spanB - x) / span : (x - spanA) / span;
                    float a = VeilProfile(u) * fy;
                    if (cutRight && w - 1 - x < cut) a *= (w - 1 - x) / cut;
                    if (cutLeft && x < cut) a *= x / cut;
                    a *= 255f;
                    a *= alpha;
                    if (a <= 0.5f) continue;
                    p[i] = 0; p[i + 1] = 0; p[i + 2] = 0;
                    p[i + 3] = (byte)a;
                }
            }
        }
        finally { bmp.UnlockBits(d); }
    }


    // 单通道 3×3 盒式模糊（就地，只处理给定区域）——用于把相邻歌词行做一点柔化
    public static unsafe void BlurBand(Bitmap bmp, Rectangle band)
    {
        int w = bmp.Width, h = bmp.Height;
        int x0 = Math.Max(1, band.Left), y0 = Math.Max(1, band.Top);
        int x1 = Math.Min(w - 1, band.Right), y1 = Math.Min(h - 1, band.Bottom);
        if (x1 <= x0 || y1 <= y0) return;
        var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            int bw = x1 - x0, bh = y1 - y0;
            var tmp = new int[bw * bh];
            for (int y = y0; y < y1; y++)
            {
                byte* p = (byte*)d.Scan0 + y * d.Stride;
                for (int x = x0; x < x1; x++)
                {
                    int sum = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        byte* q = (byte*)d.Scan0 + (y + dy) * d.Stride;
                        for (int dx = -1; dx <= 1; dx++) sum += q[(x + dx) * 4 + 2];
                    }
                    tmp[(y - y0) * bw + (x - x0)] = sum / 9;
                }
            }
            for (int y = y0; y < y1; y++)
            {
                byte* p = (byte*)d.Scan0 + y * d.Stride;
                for (int x = x0; x < x1; x++)
                {
                    int v = tmp[(y - y0) * bw + (x - x0)];
                    int i = x * 4;
                    p[i] = p[i + 1] = p[i + 2] = (byte)v;
                    p[i + 3] = (byte)v;
                }
            }
        }
        finally { bmp.UnlockBits(d); }
    }

    public static void DrawMasked(Graphics fillG, Graphics outG, string s, Font f, RectangleF r, StringFormat sf, Brush b)
    {
        fillG.DrawString(s, f, b, r, sf);
        // 原生 Text.Outline 只有 1px，之前 5×5 的粗黑边正是“质感不如原生”的主因
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                if (dx != 0 || dy != 0)
                    outG.DrawString(s, f, b, new RectangleF(r.X + dx, r.Y + dy, r.Width, r.Height), sf);
    }

    // 分区着色合成：每一行文字用自己的颜色（歌词的高亮/淡显）
    public static unsafe void CompositeColor(Bitmap maskFill, Bitmap maskOut, Bitmap colorMap, Bitmap dst)
    {
        int w = dst.Width, h = dst.Height;
        var rect = new Rectangle(0, 0, w, h);
        var df = maskFill.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var dout = maskOut.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var dc = colorMap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var dd = dst.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < h; y++)
            {
                byte* pf = (byte*)df.Scan0 + y * df.Stride;
                byte* po = (byte*)dout.Scan0 + y * dout.Stride;
                byte* pc = (byte*)dc.Scan0 + y * dc.Stride;
                byte* pd = (byte*)dd.Scan0 + y * dd.Stride;
                for (int x = 0; x < w; x++)
                {
                    int i = x * 4;
                    int mf = pf[i + 2];
                    int mo = po[i + 2];
                    int a = mf > mo ? mf : mo;
                    if (a == 0) { pd[i] = pd[i + 1] = pd[i + 2] = pd[i + 3] = 0; continue; }
                    if (mf > 0)
                    {
                        // 字形内部与边缘一律亮色，深色只留在字形外圈（原生 Text.Outline 就是这样）
                        int aa = mf;
                        if (mo > mf) aa = mf + (mo - mf) / 3;
                        if (aa > 255) aa = 255;
                        pd[i] = (byte)(pc[i] * aa / 255);
                        pd[i + 1] = (byte)(pc[i + 1] * aa / 255);
                        pd[i + 2] = (byte)(pc[i + 2] * aa / 255);
                        pd[i + 3] = (byte)aa;
                    }
                    else { pd[i] = 0x18; pd[i + 1] = 0x14; pd[i + 2] = 0x14; pd[i + 3] = (byte)a; }
                }
            }
        }
        finally
        {
            maskFill.UnlockBits(df);
            maskOut.UnlockBits(dout);
            colorMap.UnlockBits(dc);
            dst.UnlockBits(dd);
        }
    }

    public static unsafe void CompositeRows(Bitmap maskFill, Bitmap maskOut, Bitmap dst,
                                            List<RectangleF> rects, List<Color> colors)
    {
        int w = dst.Width, h = dst.Height;
        var rowColor = new Color[h];
        for (int i = 0; i < h; i++) rowColor[i] = Color.White;
        for (int r = 0; r < rects.Count && r < colors.Count; r++)
        {
            int t = Math.Max(0, (int)Math.Floor(rects[r].Top) - 2);
            int b = Math.Min(h - 1, (int)Math.Ceiling(rects[r].Bottom) + 2);
            for (int y = t; y <= b; y++) rowColor[y] = colors[r];
        }
        var rect = new Rectangle(0, 0, w, h);
        var df = maskFill.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var dout = maskOut.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var dd = dst.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < h; y++)
            {
                byte* pf = (byte*)df.Scan0 + y * df.Stride;
                byte* po = (byte*)dout.Scan0 + y * dout.Stride;
                byte* pd = (byte*)dd.Scan0 + y * dd.Stride;
                Color c = rowColor[y];
                for (int x = 0; x < w; x++)
                {
                    int i = x * 4;
                    int mf = pf[i + 2];
                    int mo = po[i + 2];
                    int a = mf > mo ? mf : mo;
                    if (a == 0) { pd[i] = pd[i + 1] = pd[i + 2] = pd[i + 3] = 0; continue; }
                    if (mf > 0)
                    {
                        int aa = mf;
                        if (mo > mf) aa = mf + (mo - mf) / 3;
                        if (aa > 255) aa = 255;
                        aa = aa * c.A / 255;      // 行不透明度：歌词可以本句/上下句/歌名分开淡
                        if (aa <= 0) { pd[i] = pd[i + 1] = pd[i + 2] = pd[i + 3] = 0; continue; }
                        pd[i] = (byte)(c.B * aa / 255); pd[i + 1] = (byte)(c.G * aa / 255); pd[i + 2] = (byte)(c.R * aa / 255);
                        pd[i + 3] = (byte)aa;
                    }
                    else { pd[i] = 0x18; pd[i + 1] = 0x14; pd[i + 2] = 0x14; pd[i + 3] = (byte)a; }
                }
            }
        }
        finally
        {
            maskFill.UnlockBits(df);
            maskOut.UnlockBits(dout);
            dst.UnlockBits(dd);
        }
    }

    // GDI+ 在透明位图上画字不写 alpha，改用「白字黑底遮罩」自己合成 alpha
    static unsafe void Composite(Bitmap maskFill, Bitmap maskOut, Bitmap dst,
                                 RectangleF r1, Color c1, RectangleF r2, Color c2)
    {
        int w = dst.Width, h = dst.Height;
        var rect = new Rectangle(0, 0, w, h);
        var df = maskFill.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var dout = maskOut.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var dd = dst.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < h; y++)
            {
                byte* pf = (byte*)df.Scan0 + y * df.Stride;
                byte* po = (byte*)dout.Scan0 + y * dout.Stride;
                byte* pd = (byte*)dd.Scan0 + y * dd.Stride;
                Color c = (r2.Height > 0 && y >= r2.Top - 1 && y <= r2.Bottom + 1) ? c2 : c1;
                for (int x = 0; x < w; x++)
                {
                    int i = x * 4;
                    int mf = pf[i + 2];   // BGRA
                    int mo = po[i + 2];
                    int a = mf > mo ? mf : mo;
                    if (a == 0) { pd[i] = pd[i + 1] = pd[i + 2] = pd[i + 3] = 0; continue; }
                    if (mf > 0)
                    {
                        int aa = mf;
                        if (mo > mf) aa = mf + (mo - mf) / 3;
                        if (aa > 255) aa = 255;
                        aa = aa * c.A / 255;      // 行不透明度：歌词可以本句/上下句/歌名分开淡
                        if (aa <= 0) { pd[i] = pd[i + 1] = pd[i + 2] = pd[i + 3] = 0; continue; }
                        pd[i] = (byte)(c.B * aa / 255); pd[i + 1] = (byte)(c.G * aa / 255); pd[i + 2] = (byte)(c.R * aa / 255);
                        pd[i + 3] = (byte)aa;
                    }
                    else { pd[i] = 0x18; pd[i + 1] = 0x14; pd[i + 2] = 0x14; pd[i + 3] = (byte)a; }
                }
            }
        }
        finally
        {
            maskFill.UnlockBits(df);
            maskOut.UnlockBits(dout);
            dst.UnlockBits(dd);
        }
    }

    static float FitSize(Graphics g, string s, float size)
    {
        if (s.Length == 0) return size;
        using (var f = new Font("Microsoft YaHei UI", size, FontStyle.Bold, GraphicsUnit.Pixel))
        {
            float w = g.MeasureString(s, f).Width;
            if (w > 1500) return Math.Max(14f, size * 1500f / w);
            return size;
        }
    }

    // 把位图贴到分层窗口（DIBSection + 预乘 alpha）
    void Apply(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;

        var bmi = new Win32.BITMAPINFO();
        bmi.bmiHeader.biSize = Marshal.SizeOf(typeof(Win32.BITMAPINFOHEADER));
        bmi.bmiHeader.biWidth = w;
        bmi.bmiHeader.biHeight = -h;          // 自上而下
        bmi.bmiHeader.biPlanes = 1;
        bmi.bmiHeader.biBitCount = 32;
        bmi.bmiHeader.biCompression = 0;      // BI_RGB

        IntPtr screenDc = Win32.GetDC(IntPtr.Zero);
        IntPtr memDc = Win32.CreateCompatibleDC(screenDc);
        IntPtr bits;
        IntPtr hDib = Win32.CreateDIBSection(memDc, ref bmi, 0, out bits, IntPtr.Zero, 0);
        if (hDib == IntPtr.Zero)
        {
            Win32.DeleteDC(memDc);
            Win32.ReleaseDC(IntPtr.Zero, screenDc);
            Log("CreateDIBSection failed err=" + Marshal.GetLastWin32Error());
            return;
        }
        IntPtr old = Win32.SelectObject(memDc, hDib);
        try
        {
            var rect = new Rectangle(0, 0, w, h);
            var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < h; y++)
                    Win32.CopyMemory(bits + y * w * 4, data.Scan0 + y * data.Stride, (IntPtr)(w * 4));
            }
            finally { bmp.UnlockBits(data); }

            var size = new Win32.SIZE(w, h);
            var src = new Win32.POINT(0, 0);
            var dst = new Win32.POINT(Left, Top);
            var blend = new Win32.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = (byte)(255 * Style.ClampAlpha(AlphaPct) / 100), AlphaFormat = 1 };
            bool ok = Win32.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
            if (!ok) Log("UpdateLayeredWindow failed err=" + Marshal.GetLastWin32Error());
        }
        finally
        {
            Win32.SelectObject(memDc, old);
            Win32.DeleteObject(hDib);
            Win32.DeleteDC(memDc);
            Win32.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    static void Premultiply(Bitmap bmp)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            unsafe
            {
                byte* p = (byte*)data.Scan0;
                int n = data.Stride * bmp.Height;
                for (int i = 0; i < n; i += 4)
                {
                    byte a = p[i + 3];
                    if (a == 0) { p[i] = p[i + 1] = p[i + 2] = 0; continue; }
                    p[i] = (byte)(p[i] * a / 255);
                    p[i + 1] = (byte)(p[i + 1] * a / 255);
                    p[i + 2] = (byte)(p[i + 2] * a / 255);
                }
            }
        }
        finally { bmp.UnlockBits(data); }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        Win32.UnregisterHotKey(Handle, HOTKEY_ID);
        Win32.UnregisterHotKey(Handle, HOTKEY_ID + 1);
        Win32.UnregisterHotKey(Handle, HOTKEY_ID + 2);
        Win32.UnregisterHotKey(Handle, HOTKEY_ID + 3);
        base.OnFormClosing(e);
    }
}

// ---------------- 右侧滚动歌词 HUD ----------------

class MusicHud : Form
{
    float scale = 1f;
    MusicInfo cur;
    long setUs;
    long animStartUs;
    bool animating;
    string loggedTitle = "";
    bool visibleOn = true;
    float veilTop, veilBottom;   // 歌词行所在窄带的上下边界（遮罩只铺这一条）
    float padRight = 3f;         // 右侧留白（含窗口贴边多出来的那段）
    int zhExtra;                 // 当前句中文额外占几行（0=单行）
    int enExtra;                 // 译文额外占几行（0=单行）
    float lastSlotH;             // 上一帧当前句那一格的高度（滚动动画按它算位移）
    float ExtraRowHeight { get { return Math.Max(8, Style.MusicSize) * scale * 1.28f; } }
    float EnRowHeight { get { return Style.MusicEn ? Math.Max(8, Style.MusicSize) * scale * 0.86f : 0f; } }
    float ExtraH { get { return zhExtra * ExtraRowHeight + enExtra * EnRowHeight; } }
    public static bool DumpNext;
    public static MusicHud Current;   // 唯一的歌词面板，调位置时要能直接喂样例
    public int AlphaPct = 100;        // 歌词面板整体不透明度（%）
    public static bool SongActive;   // 正在放带歌词的歌

    // 当前这首歌里出现过的所有歌词行（标题/歌手/原词/译文），用来把混进字幕条的歌词挡掉
    static readonly HashSet<string> lyricTexts = new HashSet<string>(StringComparer.Ordinal);
    // 最近唱过的歌词也留一份：字幕和歌词快照有几百毫秒的先后差，只认当前这首会漏
    static readonly HashSet<string> lyricArchive = new HashSet<string>(StringComparer.Ordinal);

    // 只留字母数字和汉字，去掉标点/空白/大小写差异——识别结果和歌词库的断句经常对不上
    static string Norm(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToUpperInvariant(c));
        return sb.ToString();
    }

    static void AddLyricTextBy(string s)
    {
        string n = Norm(s);
        if (n.Length < 2) return;
        lyricTexts.Add(n);
        if (lyricArchive.Count > 4000) lyricArchive.Clear();
        lyricArchive.Add(n);
    }

    static void RebuildLyricTexts(MusicInfo m)
    {
        lock (lyricTexts)
        {
            lyricTexts.Clear();
            if (m == null) return;
            AddLyricTextBy(m.Title);
            AddLyricTextBy(m.Artist);
            foreach (var c in m.Cues)
            {
                AddLyricTextBy(c.Original);
                AddLyricTextBy(c.Translation);
            }
            // 歌词到手了，字幕条里如果正挂着同一句，撤掉
            if (Hud.Current != null) Hud.Current.DropIfLyric();
        }
    }

    public static bool IsLyricText(string s)
    {
        string n = Norm(s);
        if (n.Length < 2) return false;
        lock (lyricTexts)
        {
            if (lyricTexts.Contains(n) || lyricArchive.Contains(n)) return true;
            // 识别结果常常多一个尾巴或少一个词，长句再做一次包含判断
            if (n.Length >= 8)
            {
                foreach (var t in lyricArchive)
                    if (t.Length >= 8 && (t.Contains(n) || n.Contains(t))) return true;
            }
        }
        return false;
    }

    // 识别结果被截断/听错时，整句匹配对不上，用二元组相似度兜一层
    public static bool LooksLikeLyric(string s)
    {
        string n = Norm(s);
        if (n.Length < 4) return false;
        lock (lyricTexts)
        {
            foreach (var t in lyricArchive)
            {
                if (t.Length < 6) continue;
                if (Sim(n, t) >= 0.55f) return true;
            }
        }
        return false;
    }

    static float Sim(string a, string b)
    {
        if (a.Length < 2 || b.Length < 2) return 0f;
        var da = new Dictionary<string, int>();
        for (int i = 0; i + 1 < a.Length; i++)
        {
            string k = a.Substring(i, 2);
            int c;
            da[k] = da.TryGetValue(k, out c) ? c + 1 : 1;
        }
        int hit = 0;
        for (int i = 0; i + 1 < b.Length; i++)
        {
            string k = b.Substring(i, 2);
            int c;
            if (da.TryGetValue(k, out c) && c > 0) { hit++; da[k] = c - 1; }
        }
        int tot = (a.Length - 1) + (b.Length - 1);
        return tot > 0 ? 2f * hit / tot : 0f;
    }

    public MusicHud()
    {
        scale = Style.K();
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;
        Width = 600; Height = 400;
        SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        Show();
        ApplyStyle();
        var t = new System.Windows.Forms.Timer { Interval = 33 };
        t.Tick += (s, e) => Tick();
        t.Start();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Win32.WS_EX_LAYERED | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    public bool PanelVisible
    {
        get { return visibleOn; }
        set { visibleOn = value; Render(); }
    }

    public void ApplyStyle()
    {
        if (!IsHandleCreated) return;
        scale = Style.K();   // 分辨率/缩放变了（或换了显示器）这里会跟着重算
        AlphaPct = 100;   // 歌词按「本句/上下句/歌名」分别上透明度，整窗不再统一压暗
        float size = Math.Max(8, Style.MusicSize) * scale;
        var scr = Screen.PrimaryScreen.Bounds;
        float hTitle = size * 0.75f * 1.6f;
        float hArtist = size * 0.5625f * 1.8f;
        float hDiv = 12f * scale;
        // 每句固定节距：中文一行 + 译文那一格（邻居行也留着空），切句时任何一行都不会跳高度
        // 关掉英文歌词后译文那一格高度归零，中文自己居中占满，整块面板跟着变矮
        float hZh = size * 1.30f;
        float hEn = Style.MusicEn ? size * 0.88f : 0f;
        float hLine = hZh + hEn;
        int w = (int)(scr.Width * Math.Max(10, Style.MusicWidth) / 100f);
        // 末尾多留一个行高：滚动动画起始帧整体下移约一行，否则末句会被切掉
        float hBase = size * 0.30f + hTitle + hArtist + hDiv + size * 0.2f + hLine * 3 + size * 0.25f;
        float extra = ExtraH;   // 当前句折行时往下加行，不往上顶
        int h = (int)(hBase + extra);
        veilTop = size * 0.30f;                     // 标题上方起
        veilBottom = size * 0.30f + hTitle + hArtist + hDiv + size * 0.2f + hLine * 3 + extra;
        if (h > (int)(scr.Height * 0.7f)) h = (int)(scr.Height * 0.7f);
        // 窗口往外多长一截，正好贴到屏幕边缘：原生 contrastVeil 的 0.24 是落在屏幕边界上的，
        // 留边距的话渐变会在半路被窗口切出一道竖线
        int margin = (int)(scr.Width * 0.015f);
        int wWin = w + margin;
        padRight = Style.MusicSide == "left" ? 3f * scale : margin + 3f * scale;
        Width = wWin; Height = h;
        Left = Style.MusicSide == "left" ? 0 : scr.Width - wWin;
        // 顶边锚定在“不含折行那一行”的高度上算，多出来的行永远往下长，标题和上句不会动
        int center = (int)(scr.Height * Style.MusicTop / 100f);
        Top = Math.Max(0, Math.Min(scr.Height - h, center - (int)hBase / 2));
        Render();
    }

    // 接 worker 的 music 快照；null 表示本首歌结束/失配
    public void SetMusic(Dictionary<string, object> d)
    {
        var m = MusicInfo.From(d);
        if (m == null)
        {
            if (loggedTitle != null) { loggedTitle = null; Hud.Log("[歌词] 清空（歌曲结束或失配）"); }
            cur = null;
            animating = false;
            SongActive = false;
            RebuildLyricTexts(null);
            Render();
            return;
        }
        if (m.Title != loggedTitle)
        {
            loggedTitle = m.Title;
            // 面板不显示时，靠这行能分清是"没收到歌"还是"收到了但没画"
            Hud.Log("[歌词] " + m.Title + " / " + m.Artist + " panel=" + visibleOn + " musicOn=" + Style.MusicOn
                + " cues=" + m.Cues.Count + " win=" + Bounds.X + "," + Bounds.Y + " " + Bounds.Width + "x" + Bounds.Height
                + " screen=" + Screen.PrimaryScreen.Bounds.Width + "x" + Screen.PrimaryScreen.Bounds.Height);
        }
        SongActive = m.Cues.Count > 0;
        RebuildLyricTexts(m);
        bool changed = cur == null || cur.CurrentIndex != m.CurrentIndex
                       || cur.Title != m.Title || cur.Cues.Count != m.Cues.Count;
        if (cur == null || cur.Title != m.Title) ApplyStyle();
        cur = m;
        UpdateExtraRow();
        setUs = Worker.NowUs();
        if (changed)
        {
            animStartUs = setUs;
            animating = true;
        }
        Render();
    }

    // 当前这句放不下就折行（一般在空格/标点处断）：面板往下多长几行，不缩字号也不加省略号
    const int MaxWrapLines = 3;
    void UpdateExtraRow()
    {
        int zhX = 0, enX = 0;
        if (cur != null)
        {
            MusicCue c = null;
            for (int i = 0; i < cur.Cues.Count; i++)
                if (cur.Cues[i].Index == cur.CurrentIndex) { c = cur.Cues[i]; break; }
            if (c != null)
            {
                float rowW = Math.Max(32f, Width - padRight);
                float sz = Math.Max(8, Style.MusicSize) * scale;
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    string zh = c.Translation.Length > 0 ? c.Translation : c.Original;
                    zhX = Wrap(g, zh, sz, rowW, MaxWrapLines).Count - 1;
                    if (c.Translation.Length > 0)
                        enX = Style.MusicEn ? Wrap(g, c.Original, sz * 0.65f, rowW, MaxWrapLines).Count - 1 : 0;
                }
            }
        }
        if (zhX < 0) zhX = 0;
        if (enX < 0) enX = 0;
        if (zhX != zhExtra || enX != enExtra)
        {
            zhExtra = zhX;
            enExtra = enX;
            ApplyStyle();
        }
    }

    public void ForceRender() { Render(); }

    void Tick()
    {
        long now = Worker.NowUs();
        if (cur == null) return;
        if (cur.ValidUntilUs > 0 && now > cur.ValidUntilUs + 400000)
        {
            cur = null;
            animating = false;
            Render();
            return;
        }
        if (animating)
        {
            if (now - animStartUs >= 240000) animating = false;
            Render();
        }
    }

    void Render()
    {
        if (!IsHandleCreated) return;
        int w = Width, h = Height;
        using (var maskFill = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        using (var maskOut = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        using (var outbmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            var rects = new List<RectangleF>();
            var cols = new List<Color>();

            using (var g = Graphics.FromImage(maskFill))
            using (var go = Graphics.FromImage(maskOut))
            {
                g.Clear(Color.Black);
                go.Clear(Color.Black);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                go.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                go.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                if (visibleOn && Style.MusicOn && cur != null)
                {
                    Draw(g, go, rects, cols, w, h, true);    // 先画上/下句
                    Draw(g, go, rects, cols, w, h, false);   // 标题/歌手/分隔线/当前句压在上面
                }
            }
            Hud.CompositeRows(maskFill, maskOut, outbmp, rects, cols);
            if (visibleOn && Style.MusicOn && cur != null)
            {
                // 原生 contrastBounds：竖着只圈到歌词内容那一条（上下各 +18），横着一直铺到屏幕外缘
                int pad = (int)(18 * scale);
                int vy0 = Math.Max(0, (int)veilTop - pad);
                int vy1 = Math.Min(h, (int)veilBottom + pad);
                // 原生 canvivas 的 1920 逻辑坐标：右深 1450.8→1920，左深 0→469.2
                float scrW = Screen.PrimaryScreen.Bounds.Width;
                bool leftSide = Style.MusicSide == "left";
                float sa = (leftSide ? 0f : scrW * (1450.8f / 1920f)) - Left;
                float sb = (leftSide ? scrW * (469.2f / 1920f) : scrW) - Left;
                Hud.AddVeil(outbmp, new Rectangle(0, vy0, w, vy1 - vy0),
                            leftSide ? 2 : 1, scale, sa, sb,
                            Math.Max(Style.MusicAlpha, Math.Max(Style.MusicPrevAlpha, Style.MusicTitleAlpha)) / 100f);
            }
            if (DumpNext)
            {
                DumpNext = false;
                try { outbmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "music-dump.png"), System.Drawing.Imaging.ImageFormat.Png); }
                catch { }
            }
            Apply(outbmp);
        }
    }

    static string Show(MusicCue c)
    {
        if (c == null) return "";
        return c.Translation.Length > 0 ? c.Translation : c.Original;
    }

    // 颜色乘上不透明度：合成时按 color.A 折算，所以这里只改 alpha 不改色相
    static Color Tint(Color c, int pct)
    {
        int a = Style.ClampAlpha(pct) * 255 / 100;
        return Color.FromArgb(a, c.R, c.G, c.B);
    }

    void Draw(Graphics g, Graphics go, List<RectangleF> rects, List<Color> cols, int w, int h, bool softPass)
    {
        // 参数照原生 ui/RadioLyricsOverlay.qml：右对齐、同字号、靠字号比例和明暗分层
        float size = Math.Max(8, Style.MusicSize) * scale;
        Color main = Tint(Style.MusicColor, Style.MusicAlpha);                              // 本行歌词（单独设置）
        Color titleC = Tint(Style.MusicTitleColor, Style.MusicTitleAlpha);                  // 歌名/歌手（单独设置）
        Color artistC = Tint(Style.Blend(Style.MusicTitleColor, Color.Black, 0.22f), Style.MusicTitleAlpha);
        Color neighbor = Tint(Style.MusicPrevColor, Style.MusicPrevAlpha);                  // 上/下句（单独设置）
        Color enC = Tint(Style.Blend(main, Color.Black, 0.10f), Style.MusicAlpha);           // 英文原句跟在 0.90
        float pad = padRight;
        float rowW = w - pad;                 // 文字右对齐，左边不额外缩进
        float right = w - pad;

        float hTitle = size * 0.75f * 1.6f;
        float hArtist = size * 0.5625f * 1.8f;
        float hZh = size * 1.30f;     // 中文行占位
        float hEn = Style.MusicEn ? size * 0.88f : 0f;   // 译文占位（关掉英文歌词就是 0）
        float hLine = hZh + hEn;      // 固定节距

        float y = size * 0.30f;
        if (!softPass)
        {
            RowR(g, go, cur.Title, size * 0.75f, FontStyle.Regular, titleC, y, hTitle, rowW, right, rects, cols, 0.82f);
            RowR(g, go, cur.Artist, size * 0.5625f, FontStyle.Regular, artistC, y + hTitle, hArtist, rowW, right, rects, cols, 0.82f);

            // 96×1 分隔线，右对齐
            using (var lb = new SolidBrush(Color.FromArgb(255, 46, 46, 48)))
            {
                float lw = 96 * scale;
                var lr = new RectangleF(right - lw, y + hTitle + hArtist + 6 * scale, lw, Math.Max(1f, 1f * scale));
                g.FillRectangle(lb, lr);
                go.FillRectangle(lb, lr);
                rects.Add(lr);
                cols.Add(Color.FromArgb(255, 46, 46, 48));
            }
        }
        y += hTitle + hArtist;
        y += 12 * scale + size * 0.2f;

        int k = -1;
        for (int i = 0; i < cur.Cues.Count; i++) if (cur.Cues[i].Index == cur.CurrentIndex) k = i;
        MusicCue prev = k > 0 ? cur.Cues[k - 1] : null;
        MusicCue curc = k >= 0 ? cur.Cues[k] : null;
        MusicCue next = (k >= 0 && k + 1 < cur.Cues.Count) ? cur.Cues[k + 1] : null;
        MusicCue held = null;   // 间奏时把刚唱完的那句留在原位，别让中间空出来
        if (k < 0)
        {
            double pos = cur.Position;
            for (int i = 0; i < cur.Cues.Count; i++)
            {
                if (cur.Cues[i].End <= pos + 0.05) held = cur.Cues[i];
                else { next = cur.Cues[i]; break; }
            }
            prev = null;
        }

        float extra = ExtraH;
        float curSlot = hZh + zhExtra * ExtraRowHeight + hEn + enExtra * EnRowHeight;
        float nbSize = size * 0.88f;         // 上下句比当前句略小，层次更像原生
        float rollPrev = 0, rollMain = 0;
        if (animating)
        {
            float p = (Worker.NowUs() - animStartUs) / 220000f;
            if (p < 0) p = 0;
            if (p > 1) p = 1;
            p = 1 - (1 - p) * (1 - p);
            rollPrev = (1 - p) * hLine;
            // 当前句/下句按“上一帧那一格”的高度起跳，折行切换时位置才对得上
            rollMain = (1 - p) * (lastSlotH > 1f ? lastSlotH : curSlot);
        }

        // 上句 → 当前句 → 下句，节距固定；当前句折行时它那一格变高，下句跟着往下挪
        if (softPass && prev != null)
            RowR(g, go, Show(prev), nbSize, FontStyle.Regular, neighbor, y + rollPrev, hZh, rowW, right, rects, cols);
        y += hLine;
        if (curc != null && !softPass)
        {
            string zh = curc.Translation.Length > 0 ? curc.Translation : curc.Original;
            string en = Style.MusicEn && curc.Translation.Length > 0 ? curc.Original : "";
            var zl = Wrap(g, zh, size, rowW, MaxWrapLines);
            if (zl.Count == 0) zl.Add(zh);
            var el = en.Length > 0 ? Wrap(g, en, size * 0.65f, rowW, MaxWrapLines) : new List<string>();
            float off = y + rollMain;
            for (int i = 0; i < zl.Count; i++)
            {
                float rh = i == 0 ? hZh : ExtraRowHeight;
                if (en.Length == 0 && zl.Count == 1) rh = curSlot;   // 没有译文：中文占满整格居中
                RowR(g, go, zl[i], size, FontStyle.Regular, main, off, rh, rowW, right, rects, cols);
                off += rh;
            }
            for (int i = 0; i < el.Count; i++)
            {
                float rh = i == 0 ? hEn : EnRowHeight;
                RowR(g, go, el[i], size * 0.65f, FontStyle.Regular, enC, off, rh, rowW, right, rects, cols);
                off += rh;
            }
        }
        else if (curc == null && softPass)
        {
            if (held != null)
                RowR(g, go, Show(held), size, FontStyle.Regular, neighbor, y + rollMain, curSlot, rowW, right, rects, cols);
            else if (next != null)
            {
                // 还没到第一句（前奏）：把下一句直接摆在中间，不留空格
                RowR(g, go, Show(next), size, FontStyle.Regular, neighbor, y + rollMain, curSlot, rowW, right, rects, cols);
                next = null;
            }
        }
        y += curSlot;
        if (softPass && next != null)
            RowR(g, go, Show(next), nbSize, FontStyle.Regular, neighbor, y + rollMain, hZh, rowW, right, rects, cols);
        lastSlotH = curSlot;
    }

    // 折行：按宽度把一句拆成最多 maxLines 行；不加省略号，第二行太短时往回让几个字
    static List<string> Wrap(Graphics g, string s, float fontPx, float maxW, int maxLines)
    {
        var res = new List<string>();
        if (string.IsNullOrEmpty(s) || maxLines <= 0) return res;
        using (var f = new Font("Microsoft YaHei UI", fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            Func<string, float> W = t => g.MeasureString(t, f).Width;
            string rest = s.Trim();
            // 括号里的背景音/和声、斜杠分开的两句，都单独提行（斜杠本身不显示）
            var segs = SplitSegments(rest);
            if (segs.Count > 0) rest = segs[0];
            // 行数一次算准：整句按 maxW 需要几行，就按几行均分，行宽固定不变。
            // （之前每轮拿剩余长度重算，越切越窄，20 多字被切成 3 行还都填不满）
            float totalW = W(rest);
            bool cjk0 = false;
            foreach (char ch0 in rest) if (ch0 > 0x2E80) { cjk0 = true; break; }
            int nEst = (int)Math.Ceiling(totalW / maxW);
            if (nEst < 1) nEst = 1;
            if (nEst > maxLines) nEst = maxLines;
            float target = maxW;
            if (cjk0 && nEst > 1)
            {
                target = Math.Min(maxW, totalW / nEst * 1.06f);
            }
            while (rest.Length > 0)
            {
                if (W(rest) <= maxW) { res.Add(rest); break; }
                if (res.Count == maxLines - 1)
                {
                    // 最后一行还放不下：按字切，但绝不加省略号
                    string tt = rest;
                    while (tt.Length > 1 && W(tt) > maxW) tt = tt.Substring(0, tt.Length - 1);
                    res.Add(tt);
                    break;
                }
                bool cjk = cjk0;
                int cut = rest.Length - 1;
                while (cut > 1 && W(rest.Substring(0, cut)) > target) cut--;
                // 每行撑满：只有英文单词会被劈开时才往回退到词首（中文按字断）
                if (cut > 1 && cut < rest.Length && IsWordCh(rest[cut - 1]) && IsWordCh(rest[cut]))
                {
                    int b = cut;
                    while (b > 1 && IsWordCh(rest[b - 1])) b--;
                    if (b > 1 && W(rest.Substring(0, b)) >= maxW * 0.45f) cut = b;
                }
                // 标点不落到下一行开头：收进本行（保留原文标点，不删）
                while (cut < rest.Length && IsBreakChar(rest[cut]) && W(rest.Substring(0, cut + 1)) <= maxW * 1.04f)
                    cut++;
                // 中文：只有在两行时，第一行不要比第二行短，必要时再吞一个字（三行以上按均分走，别再拉扯）
                if (cjk && nEst == 2)
                    while (cut < rest.Length && W(rest.Substring(0, cut + 1)) <= maxW
                           && W(rest.Substring(0, cut)) < W(rest.Substring(cut)))
                        cut++;
                // 尾巴只剩一个字（孤字）会很难看：从本行往回让，让两行更匀
                while (cut > 4 && rest.Length - cut < 2 && W(rest.Substring(cut)) < maxW * 0.20f)
                    cut--;
                res.Add(rest.Substring(0, cut).TrimEnd());
                rest = rest.Substring(cut).TrimStart();
            }
            // 其余段（括号和声、斜杠后的一句）按同样宽度折行，一段一行，跟在主句后面
            for (int k = 1; k < segs.Count; k++)
            {
                string q = segs[k];
                while (q.Length > 0)
                {
                    if (W(q) <= maxW) { res.Add(q); break; }
                    int c2 = q.Length - 1;
                    while (c2 > 1 && W(q.Substring(0, c2)) > maxW) c2--;
                    res.Add(q.Substring(0, c2).TrimEnd());
                    q = q.Substring(c2).TrimStart();
                }
            }
        }
        // 标点保持原文，不再删行尾标点
        return res;
    }

    // 把一句歌词切成若干段：括号里的背景音/和声是一段，斜杠（／ 或 /）分开的各是一段，
// 斜杠本身不参与显示（歌词里不需要那个斜杠）
    static List<string> SplitSegments(string s)
    {
        var segs = new List<string>();
        if (string.IsNullOrEmpty(s)) return segs;
        var sb = new StringBuilder(s.Length);
        int i = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '（' || c == '(')
            {
                char close = c == '（' ? '）' : ')';
                int j = s.IndexOf(close, i + 1);
                if (j < 0) { sb.Append(c); i++; continue; }
                string inner = s.Substring(i, j - i + 1).Trim();
                string head = CleanSeg(sb.ToString());
                if (head.Length > 0) { segs.Add(head); sb.Length = 0; }
                if (inner.Length > 2) segs.Add(inner);
                i = j + 1;
                continue;
            }
            if (c == '/' || c == '／')
            {
                string head = CleanSeg(sb.ToString());
                if (head.Length > 0) { segs.Add(head); sb.Length = 0; }
                i++;
                continue;
            }
            sb.Append(c);
            i++;
        }
        string tail = CleanSeg(sb.ToString());
        if (tail.Length > 0) segs.Add(tail);
        // 一段都没切出来（整句被切碎）就原样返回
        if (segs.Count == 0) segs.Add(s.Trim());
        return segs;
    }

    // 拆掉括号/斜杠后会留下 "ya ," 这种空格+标点，顺手清掉
    static string CleanSeg(string t)
    {
        if (string.IsNullOrEmpty(t)) return "";
        t = t.Replace(" ,", ",").Replace(" .", ".").Replace(" ;", ";")
             .Replace(" !", "!").Replace(" ?", "?")
             .Replace("  ", " ");
        return t.Trim();
    }

    static bool IsWordCh(char c)
    {
        return c < 128 && (char.IsLetterOrDigit(c) || c == '\'' || c == '-');
    }

    static bool IsBreakChar(char c)
    {
        return c == ' ' || c == '/' || c == '／' || c == '，' || c == ',' || c == '。'
            || c == '、' || c == '；' || c == ';' || c == '：' || c == ':' || c == '！'
            || c == '!' || c == '？' || c == '?' || c == '～' || c == '~' || c == '·';
    }

    static string TrimEdgePunct(string s)
    {
        s = (s ?? "").TrimEnd();
        while (s.Length > 0 && "，,。.、；;：:！!？?～~·".IndexOf(s[s.Length - 1]) >= 0)
            s = s.Substring(0, s.Length - 1).TrimEnd();
        return s;
    }

    void RowR(Graphics g, Graphics go, string text, float sizePx, FontStyle st, Color c,
              float y, float rowH, float rowW, float right,
              List<RectangleF> rects, List<Color> cols, float minScale = 1f)
    {
        if (text == null || text.Length == 0) return;
        float sz = sizePx;
        string t = Fit(g, ref sz, text, rowW, st, minScale);
        if (t.Length == 0) return;
        using (var f = new Font("Microsoft YaHei UI", sz, st, GraphicsUnit.Pixel))
        using (var b = new SolidBrush(Color.White))
        using (var sf = new StringFormat
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap
        })
        {
            float tw = Math.Min(rowW, g.MeasureString(t, f).Width);
            float hh = f.GetHeight(g);
            var r = new RectangleF(right - tw, y + (rowH - hh) / 2, tw + 1, hh);
            Hud.DrawMasked(g, go, t, f, r, sf, b);
            rects.Add(r);
            cols.Add(c);
        }
    }

    // 单行自适应：不缩字号、也不加省略号——放不下就直接按字切（标题/歌手允许小幅缩到 minScale）
    static string Fit(Graphics g, ref float size, string s, float maxW, FontStyle st, float minScale = 1f)
    {
        float sz = size;
        if (minScale < 1f)
        {
            for (int i = 0; i < 26 && sz > size * minScale; i++)
            {
                using (var f = new Font("Microsoft YaHei UI", sz, st, GraphicsUnit.Pixel))
                    if (g.MeasureString(s, f).Width <= maxW) { size = sz; return s; }
                sz *= 0.94f;
            }
            if (sz < size * minScale) sz = size * minScale;
            size = sz;
        }
        using (var f2 = new Font("Microsoft YaHei UI", sz, st, GraphicsUnit.Pixel))
        {
            if (g.MeasureString(s, f2).Width <= maxW) { size = sz; return s; }
            string t = s;
            while (t.Length > 1 && g.MeasureString(t, f2).Width > maxW)
                t = t.Substring(0, t.Length - 1);
            return t;
        }
    }

    void Apply(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        var bmi = new Win32.BITMAPINFO();
        bmi.bmiHeader.biSize = Marshal.SizeOf(typeof(Win32.BITMAPINFOHEADER));
        bmi.bmiHeader.biWidth = w;
        bmi.bmiHeader.biHeight = -h;
        bmi.bmiHeader.biPlanes = 1;
        bmi.bmiHeader.biBitCount = 32;
        bmi.bmiHeader.biCompression = 0;

        IntPtr screenDc = Win32.GetDC(IntPtr.Zero);
        IntPtr memDc = Win32.CreateCompatibleDC(screenDc);
        IntPtr bits;
        IntPtr hDib = Win32.CreateDIBSection(memDc, ref bmi, 0, out bits, IntPtr.Zero, 0);
        if (hDib == IntPtr.Zero)
        {
            Win32.DeleteDC(memDc);
            Win32.ReleaseDC(IntPtr.Zero, screenDc);
            return;
        }
        IntPtr old = Win32.SelectObject(memDc, hDib);
        try
        {
            var rc = new Rectangle(0, 0, w, h);
            var data = bmp.LockBits(rc, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < h; y++)
                    Win32.CopyMemory(bits + y * w * 4, data.Scan0 + y * data.Stride, (IntPtr)(w * 4));
            }
            finally { bmp.UnlockBits(data); }

            var size = new Win32.SIZE(w, h);
            var src = new Win32.POINT(0, 0);
            var dst = new Win32.POINT(Left, Top);
            var blend = new Win32.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = (byte)(255 * Style.ClampAlpha(AlphaPct) / 100), AlphaFormat = 1 };
            Win32.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
        }
        finally
        {
            Win32.SelectObject(memDc, old);
            Win32.DeleteObject(hDib);
            Win32.DeleteDC(memDc);
            Win32.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }
}

// ---------------- 设置窗口（实时生效） ----------------

class SettingsForm : Form
{
    NumericUpDown subSize, musSize;
    Button subColor, musColor, musColor2, musColor3;
    CheckBox subPosB, subPosT;
    string subPosVal = "bottom";
    CheckBox musOn, musEn, autoGame, capOn, exitWithGame, runStartup, policeOn, autoScale, checkLibs, multiLane;
        CheckBox policeExtra, polCapOn;
        Button policeAdjBtn;
    CheckBox hookCmd;
    Label hookHint;
    CheckBox brRadio, brNpc, brPolice, brMusic;
    NumericUpDown policeSize;
    CheckBox polSideL, polSideR; string polSideVal = "left";
    TrackBar subShiftX, subShiftY, polShiftX, polShiftY;
    TrackBar subAlphaBar, polAlphaBar, musAlphaBar, musPrevAlphaBar, musTitleAlphaBar;
    Label subAlphaVal, polAlphaVal, musAlphaVal, musPrevAlphaVal, musTitleAlphaVal;
    GroupBox gsBox, gmBox, gpBox, gbBox;
    Panel subShiftPanel, polShiftPanel, musPosPanel;
    Button subPosBtn, polPosBtn, musPosBtn, resetBtn, closeBtn, moreBtn;
    CheckBox subSideL, subSideR;
    Label tipLbl;
    ToolTip tipStartup;
    Label startupHint;
    Label brHint;
    Button brApply;
    float uiScale = 1f;
    bool subPosOpen, polPosOpen, musPosOpen;
    Label subShiftXVal, subShiftYVal, polShiftXVal, polShiftYVal;
    CheckBox musSideL, musSideR; string musSideVal = "right";
    TrackBar musWidthBar, musTopBar;
    Label musWidthVal, musTopVal;
    Color subCol = Color.White, musCol = Color.White, musCol2 = Color.White, musCol3 = Color.White;
    bool loading, applying;

    public SettingsForm()
    {
        Text = "GtaSub 设置 · v" + Program.Ver;
        AutoScaleMode = AutoScaleMode.None;
        float s;
        using (var g0 = Graphics.FromHwnd(IntPtr.Zero)) s = g0.DpiX / 96f;
        Font = new Font("Microsoft YaHei UI", 9f);
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        ShowInTaskbar = true;

        var gs = new GroupBox { Text = "字幕", Left = 14, Top = 12, Width = 572, Height = 170 };
        gsBox = gs;
        capOn = new CheckBox { Text = "显示字幕（Shift+F7 也可以切）", Left = 18, Top = 24, Width = 320, Height = 26, Checked = Style.CaptionsOn };
        gs.Controls.Add(capOn);
        gs.Controls.Add(Lbl("字号", 18, 60, 52));
        subSize = new NumericUpDown { Left = 76, Top = 58, Width = 90, Minimum = 10, Maximum = 96, Value = Style.SubSize };
        gs.Controls.Add(subSize);
        gs.Controls.Add(Lbl("颜色", 206, 60, 52));
        subColor = new Button { Left = 264, Top = 56, Width = 130, Height = 28, FlatStyle = FlatStyle.Flat };
        subColor.Click += (s2, e) => PickColor(1);
        gs.Controls.Add(subColor);
        gs.Controls.Add(Lbl("位置", 18, 96, 52));
        subPosVal = Style.SubPos == "top" ? "top" : "bottom";
        subPosB = new CheckBox
        {
            Text = "底部", Left = 76, Top = 94, Width = 62, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = subPosVal == "bottom"
        };
        subPosT = new CheckBox
        {
            Text = "顶部", Left = 144, Top = 94, Width = 62, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = subPosVal == "top"
        };
        subPosB.Click += (s2, e) =>
        {
            subPosVal = "bottom"; subPosB.Checked = true; subPosT.Checked = false; Apply();
        };
        subPosT.Click += (s2, e) =>
        {
            subPosVal = "top"; subPosT.Checked = true; subPosB.Checked = false; Apply();
        };
        gs.Controls.Add(subPosB);
        gs.Controls.Add(subPosT);

        // 横向锚点：两个按钮二选一，再点一次取消回居中
        subSideL = new CheckBox
        {
            Text = "贴左", Left = 212, Top = 94, Width = 62, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = Style.SubSide == "left"
        };
        subSideR = new CheckBox
        {
            Text = "贴右", Left = 280, Top = 94, Width = 62, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = Style.SubSide == "right"
        };
        gs.Controls.Add(subSideL);
        gs.Controls.Add(subSideR);

        subPosBtn = new Button { Text = "位置微调 ▾", Left = 396, Top = 92, Width = 118, Height = 26 };
        subPosBtn.Click += (s2, e) => { subPosOpen = !subPosOpen; if (subPosOpen) { polPosOpen = false; musPosOpen = false; Hud.PreviewMusic(false); } LayoutPanels(); Hud.PreviewAdjust(subPosOpen, polPosOpen); };
        gs.Controls.Add(subPosBtn);

        // 多路同时显示：电台还是主条，路人/电话另开一条贴在它上面，互不顶掉
        multiLane = new CheckBox
        {
            Text = "多路同时显示（路人/电话另起一条，贴在主条上面）",
            Left = 18, Top = 126, Width = 420, Height = 26,
            Checked = Style.MultiLane
        };
        multiLane.Click += (s2, e) => Apply();
        gs.Controls.Add(multiLane);

        subShiftPanel = new Panel { Left = 0, Top = 156, Width = 566, Height = 114, Visible = false };
        subShiftPanel.Controls.Add(Lbl("左右", 18, 12, 52));
        subShiftX = new TrackBar
        {
            Left = 76, Top = 8, Width = 400, Height = 32,
            Minimum = -100, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 1, LargeChange = 5, Value = Math.Max(-100, Math.Min(100, Style.SubShiftX))
        };
        subShiftPanel.Controls.Add(subShiftX);
        subShiftXVal = new Label { Left = 484, Top = 12, Width = 96, Text = ShiftWordX(Style.SubShiftX), AutoSize = false };
        subShiftPanel.Controls.Add(subShiftXVal);

        subShiftPanel.Controls.Add(Lbl("上下", 18, 46, 52));
        subShiftY = new TrackBar
        {
            Left = 76, Top = 42, Width = 400, Height = 32,
            Minimum = -100, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 1, LargeChange = 5, Value = Math.Max(-100, Math.Min(100, Style.SubShiftY))
        };
        subShiftPanel.Controls.Add(subShiftY);
        subShiftYVal = new Label { Left = 484, Top = 46, Width = 96, Text = ShiftWordY(Style.SubShiftY), AutoSize = false };
        subShiftPanel.Controls.Add(subShiftYVal);

        // 不透明度：整条主字幕（电台/路人车道）一起淡，往左拖＝更透
        subShiftPanel.Controls.Add(Lbl("透明", 18, 80, 52));
        subAlphaBar = new TrackBar
        {
            Left = 76, Top = 76, Width = 400, Height = 32,
            Minimum = 0, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 5, LargeChange = 10, Value = Style.ClampAlpha(Style.SubAlpha)
        };
        subAlphaBar.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        subShiftPanel.Controls.Add(subAlphaBar);
        subAlphaVal = new Label { Left = 484, Top = 80, Width = 96, Text = Style.ClampAlpha(Style.SubAlpha) + "%", AutoSize = false };
        subShiftPanel.Controls.Add(subAlphaVal);
        gs.Controls.Add(subShiftPanel);
        Controls.Add(gs);

        var gm = new GroupBox { Text = "歌词", Left = 14, Top = 156, Width = 572, Height = 136 };
        gmBox = gm;
        musOn = new CheckBox { Text = "显示歌词（Shift+F9 也可以切）", Left = 18, Top = 24, Width = 320, Height = 26, Checked = Style.MusicOn };
        gm.Controls.Add(musOn);
        musEn = new CheckBox { Text = "显示英文原句（Shift+F11）", Left = 348, Top = 24, Width = 210, Height = 26, Checked = Style.MusicEn };
        gm.Controls.Add(musEn);
        gm.Controls.Add(Lbl("字号", 18, 60, 52));
        musSize = new NumericUpDown { Left = 76, Top = 58, Width = 90, Minimum = 10, Maximum = 96, Value = Style.MusicSize };
        gm.Controls.Add(musSize);
        gm.Controls.Add(Lbl("本行", 174, 60, 40));
        musColor = new Button { Left = 214, Top = 56, Width = 82, Height = 28, FlatStyle = FlatStyle.Flat };
        musColor.Click += (s2, e) => PickColor(2);
        gm.Controls.Add(musColor);
        gm.Controls.Add(Lbl("上下行", 300, 60, 54));
        musColor2 = new Button { Left = 356, Top = 56, Width = 82, Height = 28, FlatStyle = FlatStyle.Flat };
        musColor2.Click += (s2, e) => PickColor(3);
        gm.Controls.Add(musColor2);
        gm.Controls.Add(Lbl("歌名", 442, 60, 40));
        musColor3 = new Button { Left = 482, Top = 56, Width = 82, Height = 28, FlatStyle = FlatStyle.Flat };
        musColor3.Click += (s2, e) => PickColor(4);
        gm.Controls.Add(musColor3);

        gm.Controls.Add(Lbl("位置", 18, 96, 52));
        musSideVal = Style.MusicSide == "right" ? "right" : "left";
        musSideL = new CheckBox
        {
            Text = "屏幕左侧", Left = 76, Top = 94, Width = 108, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = musSideVal == "left"
        };
        musSideR = new CheckBox
        {
            Text = "屏幕右侧", Left = 190, Top = 94, Width = 108, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = musSideVal == "right"
        };
        musSideL.Click += (s2, e) => { musSideVal = "left"; musSideL.Checked = true; musSideR.Checked = false; Apply(); };
        musSideR.Click += (s2, e) => { musSideVal = "right"; musSideR.Checked = true; musSideL.Checked = false; Apply(); };
        gm.Controls.Add(musSideL);
        gm.Controls.Add(musSideR);

        musPosBtn = new Button { Text = "位置微调 ▾", Left = 396, Top = 92, Width = 118, Height = 26 };
        musPosBtn.Click += (s2, e) => { musPosOpen = !musPosOpen; if (musPosOpen) { subPosOpen = false; polPosOpen = false; Hud.PreviewAdjust(false, false); } LayoutPanels(); Hud.PreviewAdjust(subPosOpen, polPosOpen); Hud.PreviewMusic(musPosOpen); };
        gm.Controls.Add(musPosBtn);

        musPosPanel = new Panel { Left = 0, Top = 120, Width = 566, Height = 182, Visible = false };
        // 宽度：滑块左边窄、右边宽，数值实时跟在右边
        musPosPanel.Controls.Add(Lbl("宽度", 18, 12, 52));
        musWidthBar = new TrackBar
        {
            Left = 76, Top = 8, Width = 400, Height = 32,
            Minimum = 12, Maximum = 45, TickStyle = TickStyle.None,
            SmallChange = 1, LargeChange = 3, Value = Style.MusicWidth
        };
        musPosPanel.Controls.Add(musWidthBar);
        musWidthVal = new Label { Left = 484, Top = 12, Width = 76, Text = Style.MusicWidth + "% 屏宽", AutoSize = false };
        musPosPanel.Controls.Add(musWidthVal);

        // 垂直位置：滑块最左=贴屏幕顶部，最右=贴近底部
        musPosPanel.Controls.Add(Lbl("高低", 18, 46, 52));
        musTopBar = new TrackBar
        {
            Left = 76, Top = 42, Width = 400, Height = 32,
            Minimum = 5, Maximum = 95, TickStyle = TickStyle.None,
            SmallChange = 1, LargeChange = 5, Value = Math.Max(5, Math.Min(95, Style.MusicTop))
        };
        musPosPanel.Controls.Add(musTopBar);
        musTopVal = new Label { Left = 484, Top = 46, Width = 76, Text = TopWord(Style.MusicTop), AutoSize = false };
        musPosPanel.Controls.Add(musTopVal);

        // 不透明度分三层：正在唱的那句、上/下句、歌名+歌手，各一条
        musPosPanel.Controls.Add(Lbl("本句", 18, 80, 52));
        musAlphaBar = new TrackBar
        {
            Left = 76, Top = 76, Width = 400, Height = 32,
            Minimum = 0, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 5, LargeChange = 10, Value = Style.ClampAlpha(Style.MusicAlpha)
        };
        musAlphaBar.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        musPosPanel.Controls.Add(musAlphaBar);
        musAlphaVal = new Label { Left = 484, Top = 80, Width = 76, Text = Style.ClampAlpha(Style.MusicAlpha) + "%", AutoSize = false };
        musPosPanel.Controls.Add(musAlphaVal);

        musPosPanel.Controls.Add(Lbl("上下句", 18, 114, 52));
        musPrevAlphaBar = new TrackBar
        {
            Left = 76, Top = 110, Width = 400, Height = 32,
            Minimum = 0, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 5, LargeChange = 10, Value = Style.ClampAlpha(Style.MusicPrevAlpha)
        };
        musPrevAlphaBar.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        musPosPanel.Controls.Add(musPrevAlphaBar);
        musPrevAlphaVal = new Label { Left = 484, Top = 114, Width = 76, Text = Style.ClampAlpha(Style.MusicPrevAlpha) + "%", AutoSize = false };
        musPosPanel.Controls.Add(musPrevAlphaVal);

        musPosPanel.Controls.Add(Lbl("歌名", 18, 148, 52));
        musTitleAlphaBar = new TrackBar
        {
            Left = 76, Top = 144, Width = 400, Height = 32,
            Minimum = 0, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 5, LargeChange = 10, Value = Style.ClampAlpha(Style.MusicTitleAlpha)
        };
        musTitleAlphaBar.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        musPosPanel.Controls.Add(musTitleAlphaBar);
        musTitleAlphaVal = new Label { Left = 484, Top = 148, Width = 76, Text = Style.ClampAlpha(Style.MusicTitleAlpha) + "%", AutoSize = false };
        musPosPanel.Controls.Add(musTitleAlphaVal);
        gm.Controls.Add(musPosPanel);
        var tipBar = new ToolTip();
        tipBar.SetToolTip(musWidthBar, "面板占屏幕宽度的百分比：往右拖＝更宽");
        tipBar.SetToolTip(musTopBar, "垂直位置：往左拖＝往上，往右拖＝往下");
        Controls.Add(gm);

        var gp = new GroupBox { Text = "警情面板", Left = 14, Top = 444, Width = 572, Height = 186 };
        gpBox = gp;
        policeOn = new CheckBox { Text = "显示警用卡片与追捕状态卡（警情面板总开关）", Left = 18, Top = 24, Width = 520, Height = 26, Checked = Style.PoliceOn };
        gp.Controls.Add(policeOn);
        // 额外加一条普通字幕条：警用电台的内容用普通条样式再显示一遍，和牌匾、状态卡共存
        policeExtra = new CheckBox { Text = "额外加一条普通字幕条（与警用卡片、状态卡共存）", Left = 18, Top = 50, Width = 360, Height = 26, Checked = Style.PoliceExtra };
        policeExtra.CheckedChanged += (s2, e) => { if (!loading) Apply(); };
        gp.Controls.Add(policeExtra);
        // 卡片下方那条字幕（警用电台文字）单独一个开关：关掉它卡片里就只剩调度徽标和状态卡
        polCapOn = new CheckBox { Text = "显示卡片下方的字幕（警用电台文字）", Left = 18, Top = 76, Width = 460, Height = 26, Checked = Style.PoliceCapOn };
        polCapOn.CheckedChanged += (s2, e) => { if (!loading) Apply(); };
        gp.Controls.Add(polCapOn);
        policeAdjBtn = new Button { Text = "调整字幕…", Left = 396, Top = 48, Width = 118, Height = 26 };
        policeAdjBtn.Click += (s2, e) => OpenPoliceAdjust();
        gp.Controls.Add(policeAdjBtn);
        gp.Controls.Add(Lbl("卡片字号", 18, 104, 60));
        policeSize = new NumericUpDown { Left = 84, Top = 102, Width = 82, Minimum = 11, Maximum = 48, Value = Math.Max(11, Math.Min(48, Style.PoliceSize)) };
        gp.Controls.Add(policeSize);
        gp.Controls.Add(Lbl("卡片位置", 18, 140, 60));
        polSideVal = Style.PolicePos == "right" ? "right" : "left";
        polSideL = new CheckBox
        {
            Text = "屏幕左侧", Left = 84, Top = 138, Width = 104, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = polSideVal == "left"
        };
        polSideR = new CheckBox
        {
            Text = "屏幕右侧", Left = 196, Top = 138, Width = 104, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = polSideVal == "right"
        };
        polSideL.Click += (s2, e) => { polSideVal = "left"; polSideL.Checked = true; polSideR.Checked = false; Apply(); };
        polSideR.Click += (s2, e) => { polSideVal = "right"; polSideR.Checked = true; polSideL.Checked = false; Apply(); };
        gp.Controls.Add(polSideL);
        gp.Controls.Add(polSideR);

        polPosBtn = new Button { Text = "位置微调 ▾", Left = 396, Top = 136, Width = 118, Height = 26 };
        polPosBtn.Click += (s2, e) => { polPosOpen = !polPosOpen; if (polPosOpen) { subPosOpen = false; musPosOpen = false; Hud.PreviewMusic(false); } LayoutPanels(); Hud.PreviewAdjust(subPosOpen, polPosOpen); };
        gp.Controls.Add(polPosBtn);

        polShiftPanel = new Panel { Left = 0, Top = 166, Width = 566, Height = 114, Visible = false };
        polShiftPanel.Controls.Add(Lbl("左右", 18, 12, 52));
        polShiftX = new TrackBar
        {
            Left = 76, Top = 8, Width = 400, Height = 32,
            Minimum = -100, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 1, LargeChange = 5, Value = Math.Max(-100, Math.Min(100, Style.PoliceShiftX))
        };
        polShiftPanel.Controls.Add(polShiftX);
        polShiftXVal = new Label { Left = 484, Top = 12, Width = 96, Text = ShiftWordX(Style.PoliceShiftX), AutoSize = false };
        polShiftPanel.Controls.Add(polShiftXVal);

        polShiftPanel.Controls.Add(Lbl("上下", 18, 46, 52));
        polShiftY = new TrackBar
        {
            Left = 76, Top = 42, Width = 400, Height = 32,
            Minimum = -100, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 1, LargeChange = 5, Value = Math.Max(-100, Math.Min(100, Style.PoliceShiftY))
        };
        polShiftPanel.Controls.Add(polShiftY);
        polShiftYVal = new Label { Left = 484, Top = 46, Width = 96, Text = ShiftWordY(Style.PoliceShiftY), AutoSize = false };
        polShiftPanel.Controls.Add(polShiftYVal);

        // 不透明度：整块警用卡片（含追捕状态卡和卡片里的字幕）一起淡
        polShiftPanel.Controls.Add(Lbl("透明", 18, 80, 52));
        polAlphaBar = new TrackBar
        {
            Left = 76, Top = 76, Width = 400, Height = 32,
            Minimum = 0, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 5, LargeChange = 10, Value = Style.ClampAlpha(Style.PoliceAlpha)
        };
        polAlphaBar.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        polShiftPanel.Controls.Add(polAlphaBar);
        polAlphaVal = new Label { Left = 484, Top = 80, Width = 96, Text = Style.ClampAlpha(Style.PoliceAlpha) + "%", AutoSize = false };
        polShiftPanel.Controls.Add(polAlphaVal);
        gp.Controls.Add(polShiftPanel);
        var tipPolice = new ToolTip();
        tipPolice.SetToolTip(policeSize, "警情板的中文字号（逻辑像素，原生是 16）");
        tipPolice.SetToolTip(policeOn, "关掉后警用电台不再单独弹面板，警情内容也不会回到底部字幕条");
        tipPolice.SetToolTip(policeExtra, "多开一条普通字幕条显示警用电台文字：警用卡片和追捕状态卡照旧，主字幕也不受影响");
        tipPolice.SetToolTip(polCapOn, "警用卡片里那一行字幕（中英对照）的开关：关掉后卡片只留调度徽标和追捕状态卡");
        tipPolice.SetToolTip(policeAdjBtn, "这条字幕条的字号 / 颜色 / 左右位置 / 上下微调，带预览");
        Controls.Add(gp);

        // 识别分支：五路各自开关，关掉哪路哪路就不再上屏（引擎照常在跑，只是不画）
        // 这一组和开机/联动一起收进「设置…」弹窗，主窗口只留字幕/歌词/警情三块
        var gb = new GroupBox { Text = "识别分支（单独关掉吵的那一路）", Left = 14, Top = 588, Width = 572, Height = 92 };
        gbBox = gb;
        brRadio = new CheckBox { Text = "电台播音", Left = 18, Top = 24, Width = 118, Height = 26, Checked = Style.BrRadio };
        brNpc = new CheckBox { Text = "路人 / 电话", Left = 150, Top = 24, Width = 118, Height = 26, Checked = Style.BrNpc };
        brPolice = new CheckBox { Text = "警用电台", Left = 282, Top = 24, Width = 118, Height = 26, Checked = Style.PoliceOn };
        brMusic = new CheckBox { Text = "音乐歌词", Left = 414, Top = 24, Width = 118, Height = 26, Checked = Style.MusicOn };
        gb.Controls.Add(brRadio);
        gb.Controls.Add(brNpc);
        gb.Controls.Add(brPolice);
        gb.Controls.Add(brMusic);
        brHint = new Label
        {
            Text = "勾掉只停显示；要真从引擎里停掉这一路，点右边按钮（约 2 秒）",
            Left = 18, Top = 58, Width = 380, Height = 22, AutoSize = false,
            Font = new Font("Microsoft YaHei UI", 8f), ForeColor = Color.Gray
        };
        gb.Controls.Add(brHint);
        // 引擎只在启动时读清单：改完必须重启 worker 才真的不跑那一路
        brApply = new Button { Text = "应用到引擎（重启）", Left = 402, Top = 52, Width = 152, Height = 26 };
        brApply.Click += (s2, e) =>
        {
            Apply();
            if (!brRadio.Checked && !brNpc.Checked && !brPolice.Checked && !brMusic.Checked)
            {
                MessageBox.Show("四路全关引擎起不来，至少留一路。", "GtaSub · 识别分支",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try { if (Program.ApplyBranches != null) Program.ApplyBranches(); }
            catch (Exception ex) { Hud.Log("apply branches failed: " + ex.Message); }
        };
        gb.Controls.Add(brApply);
        var tipBr = new ToolTip();
        tipBr.SetToolTip(brRadio, "电台里的新闻、DJ 说话、播客，以及音乐垫着人声的混采；歌照常显示歌词");
        tipBr.SetToolTip(brNpc, "路人街头闲扯 + 电话对话（同一个 npc 库、同一种类型，分不开）；最吵的一路，想清静就关这个");
        tipBr.SetToolTip(brPolice, "等同「警情面板」开关：关掉后警用电台不再弹板，也不会回到底部字幕条");
        tipBr.SetToolTip(brMusic, "等同「歌词」开关：关掉后右侧歌词面板整个不出现");
        Controls.Add(gb);

        autoGame = new CheckBox { Text = "跟随游戏启停（游戏启动→自动开始，退出游戏→停止并隐藏）", Left = 18, Top = 652, Width = 520, Height = 26, Checked = Style.AutoGame };
        Controls.Add(autoGame);
        exitWithGame = new CheckBox { Text = "游戏退出后同时关闭 GtaSub（默认留在后台等下一次开游戏）", Left = 18, Top = 676, Width = 520, Height = 26, Checked = Style.ExitWithGame };
        Controls.Add(exitWithGame);
        runStartup = new CheckBox { Text = "开机自动启动 GtaSub（登录后在后台待命；不勾＝开机需手动启动）", Left = 18, Top = 700, Width = 552, Height = 26, Checked = IsStartupEnabled() };
        Controls.Add(runStartup);
        hookCmd = new CheckBox
        {
            Text = "随游戏一起打开（往启动器的 cmd 里写一行，开游戏就自动拉起 GtaSub）",
            Left = 18, Top = 724, Width = 552, Height = 26,
            Checked = HasHook(Style.LauncherCmd)
        };
        Controls.Add(hookCmd);
        hookHint = new Label
        {
            Left = 38, Top = 742, Width = 540, Height = 18, AutoSize = false,
            Font = new Font("Microsoft YaHei UI", 8f), ForeColor = Color.Gray
        };
        Controls.Add(hookHint);
        hookCmd.CheckedChanged += (s2, e) =>
        {
            if (loading || applying) return;
            loading = true;
            try
            {
                if (hookCmd.Checked)
                {
                    string p = Style.LauncherCmd;
                    if (string.IsNullOrEmpty(p) || !File.Exists(p)) p = PickLauncherCmd();
                    if (string.IsNullOrEmpty(p)) { hookCmd.Checked = false; }
                    else
                    {
                        Style.LauncherCmd = p;
                        string err = WriteHook(p);
                        Hud.Log("hook: " + (err == null ? "已写入 " + p : "写入失败 " + err));
                        if (err != null)
                        {
                            MessageBox.Show(this, "写不进这个文件：\r\n" + err, "GtaSub",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            hookCmd.Checked = false;
                        }
                    }
                }
                else if (!string.IsNullOrEmpty(Style.LauncherCmd))
                {
                    string err = RemoveHook(Style.LauncherCmd);
                    Hud.Log("hook: " + (err == null ? "已移除" : "移除失败 " + err));
                }
            }
            finally { loading = false; }
            UpdateHookHint();
            Apply();
        };
        autoScale = new CheckBox { Text = "按屏幕分辨率自动缩放（1920×1080 为基准，换机器不用调字号）", Left = 18, Top = 724, Width = 552, Height = 26, Checked = Style.AutoScale };
        Controls.Add(autoScale);
        checkLibs = new CheckBox { Text = "启动时检查字幕库完整性（缺库会弹提示；关掉＝不再提醒）", Left = 18, Top = 748, Width = 552, Height = 26, Checked = Style.CheckLibs };
        Controls.Add(checkLibs);
        tipStartup = new ToolTip { AutoPopDelay = 12000, InitialDelay = 300, ReshowDelay = 100 };
        tipStartup.SetToolTip(runStartup,
            "勾上：往 HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run 写一条 GtaSub = 当前 exe 路径，" +
            "登录后自动在后台待命，之后开游戏才会自动出字幕。\r\n" +
            "不勾：开机不会启动，必须先手动打开 GtaSub，游戏里才有字幕。\r\n" +
            "注意：exe 换过目录或重新编译到别处，这个勾选会指向旧路径，要重新勾一次。");

        startupHint = new Label
        {
            Text = "勾上写 HKCU\\...\\Run，登录即启动；不勾＝每次开机手动开；换 exe 目录要重勾",
            Left = 38, Top = 726, Width = 540, Height = 18, AutoSize = false,
            Font = new Font("Microsoft YaHei UI", 8f), ForeColor = Color.Gray
        };
        Controls.Add(startupHint);

        moreBtn = new Button { Text = "设置…（开机 / 联动 / 识别分支 / 字幕库）", Left = 14, Top = 706, Width = 380, Height = 28 };
        moreBtn.Click += (s2, e) => OpenMore();
        Controls.Add(moreBtn);
        // 这些开关平时藏起来，点“更多设置”才在独立小窗里露面
        autoGame.Visible = exitWithGame.Visible = runStartup.Visible = hookCmd.Visible =
            autoScale.Visible = checkLibs.Visible = startupHint.Visible = hookHint.Visible = false;
        var reset = new Button { Text = "恢复默认", Left = 14, Top = 734, Width = 120, Height = 30 };
        reset.Click += (s2, e) => ResetDefaults();
        Controls.Add(reset);
        var close = new Button { Text = "关闭", Left = 462, Top = 734, Width = 124, Height = 30 };
        close.Click += (s2, e) => { Hud.PreviewOff(); Hide(); };
        Controls.Add(close);
        var tip = new Label
        {
            Text = "F7 字幕 · F8 设置 · F9 歌词 · F11 英文",
            Left = 148, Top = 740, Width = 300, Height = 20,
            AutoSize = false,
            Font = new Font("Microsoft YaHei UI", 8f),
            ForeColor = Color.Gray
        };
        Controls.Add(tip);

        subSize.ValueChanged += (s2, e) => Apply();
        musSize.ValueChanged += (s2, e) => Apply();
        musOn.CheckedChanged += (s2, e) =>
        {
            if (loading) return;
            loading = true; brMusic.Checked = musOn.Checked; loading = false;
            Apply();
        };
        musEn.CheckedChanged += (s2, e) => Apply();
        policeOn.CheckedChanged += (s2, e) =>
        {
            if (loading) return;
            loading = true; brPolice.Checked = policeOn.Checked; loading = false;
            Apply();
        };
        subShiftX.ValueChanged += (s2, e) => { subShiftXVal.Text = ShiftWordX(subShiftX.Value); Apply(); };
        subShiftY.ValueChanged += (s2, e) => { subShiftYVal.Text = ShiftWordY(subShiftY.Value); Apply(); };
        polShiftX.ValueChanged += (s2, e) => { polShiftXVal.Text = ShiftWordX(polShiftX.Value); Apply(); };
        polShiftY.ValueChanged += (s2, e) => { polShiftYVal.Text = ShiftWordY(polShiftY.Value); Apply(); };
        policeSize.ValueChanged += (s2, e) => Apply();
        subSideL.CheckedChanged += (s2, e) => { if (subSideL.Checked && subSideR.Checked) subSideR.Checked = false; Apply(); };
        subSideR.CheckedChanged += (s2, e) => { if (subSideR.Checked && subSideL.Checked) subSideL.Checked = false; Apply(); };
        capOn.CheckedChanged += (s2, e) => Apply();
        brRadio.CheckedChanged += (s2, e) => Apply();
        brNpc.CheckedChanged += (s2, e) => Apply();
        brPolice.CheckedChanged += (s2, e) =>
        {
            if (loading) return;
            loading = true; policeOn.Checked = brPolice.Checked; loading = false;
            Apply();
        };
        brMusic.CheckedChanged += (s2, e) =>
        {
            if (loading) return;
            loading = true; musOn.Checked = brMusic.Checked; loading = false;
            Apply();
        };
        autoGame.CheckedChanged += (s2, e) => Apply();
        exitWithGame.CheckedChanged += (s2, e) => Apply();
        runStartup.CheckedChanged += (s2, e) => Apply();
        autoScale.CheckedChanged += (s2, e) => Apply();
        checkLibs.CheckedChanged += (s2, e) => Apply();
        musWidthBar.ValueChanged += (s2, e) =>
        {
            musWidthVal.Text = musWidthBar.Value + "% 屏宽";
            Apply();
        };
        musTopBar.ValueChanged += (s2, e) =>
        {
            musTopVal.Text = TopWord(musTopBar.Value);
            Apply();
        };

        // 手动按 DPI 放大布局（WinForms 自动缩放对无设计器窗体不可靠）
        resetBtn = reset; closeBtn = close; tipLbl = tip; uiScale = s;
        ScaleAll(this, s);
        LayoutPanels();
        var scr = Screen.PrimaryScreen.Bounds;
        Left = (scr.Width - Width) / 2;
        Top = (scr.Height - Height) / 2;

        SyncColorButtons();
        UpdateHookHint();
        Shown += (s2, e) => SyncFromStyle();
        // 全屏游戏会周期性抢 TopMost，设置窗开着时反复把自身顶回最前
        var keep = new System.Windows.Forms.Timer { Interval = 600 };
        keep.Tick += (s2, e) =>
        {
            if (!IsHandleCreated || !Visible) return;
            Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0,
                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);
        };
        keep.Start();
        Hud.Log(string.Format("settings dpi={0:F2} client={1}x{2} bounds={3}", s, ClientSize.Width, ClientSize.Height, Bounds));
    }

    void EnsureMusicPreview()
    {
        if (loading || applying) return;
        if (!Hud.MusicPreviewOn) Hud.PreviewMusic(true);
    }

    static Label Lbl(string text, int x, int y, int w)
    {
        return new Label { Text = text, Left = x, Top = y, Width = w, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
    }

    // ---- 开机自启（HKCU\...\Run，只影响当前用户，卸载时删掉这一项即可）----
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "GtaSub";

    public static bool IsStartupEnabled()
    {
        try
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
            {
                if (k == null) return false;
                var v = k.GetValue(RunName) as string;
                return !string.IsNullOrEmpty(v);
            }
        }
        catch { return false; }
    }

    public static void SetStartup(bool on)
    {
        try
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (k == null) return;
                if (on) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                else k.DeleteValue(RunName, false);
            }
        }
        catch { }
    }

    // ---- 随游戏一起打开：往启动器的 .cmd 里写/删一行 ----
    // 只写 ASCII 行，避免把 GBK 的批处理文件改成 UTF-8 之后中文注释变乱码
    const string HookStart = "rem === GtaSub auto-start (written by GtaSub; unchecking removes it) ===";
    const string HookEnd = "rem === GtaSub auto-start end ===";

    static string HookLine()
    {
        string exe = Application.ExecutablePath;
        string dir = Path.GetDirectoryName(exe);
        return "powershell -NoProfile -ExecutionPolicy Bypass -Command \"if (-not (Get-Process GtaSub -ErrorAction SilentlyContinue)) { Start-Process '" + exe + "' -WorkingDirectory '" + dir + "' }\"";
    }

    static string ReadTextKeepEncoding(string path, out Encoding enc)
    {
        byte[] b = File.ReadAllBytes(path);
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF)
        {
            enc = new UTF8Encoding(true);
            return Encoding.UTF8.GetString(b, 3, b.Length - 3);
        }
        try
        {
            var strict = new UTF8Encoding(false, true);
            string s = strict.GetString(b);
            enc = new UTF8Encoding(false);
            return s;
        }
        catch
        {
            enc = Encoding.Default;   // 老 GBK 批处理：原样写回
            return Encoding.Default.GetString(b);
        }
    }

    static string StripHook(string text)
    {
        var sb = new StringBuilder();
        bool inside = false;
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            string t = line.Trim();
            if (t == HookStart) { inside = true; continue; }
            if (t == HookEnd) { inside = false; continue; }
            if (inside) continue;
            // 早前手工加的那一行（没有标记）也一并清掉，免得重复启动
            if (t.IndexOf("GtaSub.exe", StringComparison.OrdinalIgnoreCase) >= 0
                && t.IndexOf("-WorkingDirectory", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            sb.Append(line).Append('\n');
        }
        return sb.ToString();
    }

    public static bool HasHook(string cmdPath)
    {
        try
        {
            if (string.IsNullOrEmpty(cmdPath) || !File.Exists(cmdPath)) return false;
            Encoding enc;
            return ReadTextKeepEncoding(cmdPath, out enc).IndexOf(HookStart, StringComparison.Ordinal) >= 0;
        }
        catch { return false; }
    }

    /// <summary>把启动行写进 cmd，插在 @echo off 之后（没有就放最前）。返回 null 表示成功。</summary>
    public static string WriteHook(string cmdPath)
    {
        try
        {
            Encoding enc;
            string text = ReadTextKeepEncoding(cmdPath, out enc);
            text = StripHook(text);
            string block = HookStart + "\n" + HookLine() + "\n" + HookEnd + "\n";
            int nl = text.IndexOf('\n');
            string head = nl >= 0 ? text.Substring(0, nl + 1) : text;
            string rest = nl >= 0 ? text.Substring(nl + 1) : "";
            if (head.Trim().Equals("@echo off", StringComparison.OrdinalIgnoreCase))
                text = head + block + rest;
            else
                text = block + text;
            File.WriteAllText(cmdPath, text.Replace("\n", "\r\n"), enc);
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>把启动行删掉（勾选取消时）。返回 null 表示成功。</summary>
    public static string RemoveHook(string cmdPath)
    {
        try
        {
            if (string.IsNullOrEmpty(cmdPath) || !File.Exists(cmdPath)) return null;
            Encoding enc;
            string text = ReadTextKeepEncoding(cmdPath, out enc);
            string cleaned = StripHook(text);
            if (cleaned != text.Replace("\r\n", "\n"))
                File.WriteAllText(cmdPath, cleaned.Replace("\n", "\r\n"), enc);
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    string PickLauncherCmd()
    {
        using (var d = new OpenFileDialog())
        {
            d.Title = "选启动器脚本（series-x.cmd 这一类）";
            d.Filter = "启动脚本 (*.cmd;*.bat)|*.cmd;*.bat|所有文件 (*.*)|*.*";
            string dir = "";
            try { if (!string.IsNullOrEmpty(Style.LauncherCmd)) dir = Path.GetDirectoryName(Style.LauncherCmd); } catch { }
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) d.InitialDirectory = dir;
            if (d.ShowDialog(this) != DialogResult.OK) return "";
            return d.FileName;
        }
    }

    void UpdateHookHint()
    {
        if (hookHint == null) return;
        hookHint.Text = string.IsNullOrEmpty(Style.LauncherCmd)
            ? "还没选启动器 cmd：勾上会让你挑一个（比如 series-x.cmd）"
            : "写入目标：" + Style.LauncherCmd;
    }

    // 警用字幕（普通字幕条形式）的调整窗：字号 / 颜色 / 左右位置 / 微调，带预览。
    // 只动普通条这一套参数，牌匾那套（字号/左右/微调）仍在设置面板里就地调。
    public void OpenPoliceAdjustForTest() { OpenPoliceAdjust(); }

    // 开发自测：直接把某组“位置微调”展开，用来核对屏上预览和面板排版
    public void OpenPosForTest(string which)
    {
        if (which == "both") { polPosOpen = true; subPosOpen = true; musPosOpen = false; }
        else if (which == "police") { polPosOpen = true; subPosOpen = false; musPosOpen = false; }
        else if (which == "sub") { subPosOpen = true; polPosOpen = false; musPosOpen = false; }
        else { musPosOpen = true; subPosOpen = false; polPosOpen = false; }
        LayoutPanels();
        Hud.PreviewAdjust(subPosOpen, polPosOpen);
        Hud.PreviewMusic(musPosOpen);
    }

    void OpenPoliceAdjust()
    {
        float s = uiScale;
        int sizeVal = Math.Max(11, Math.Min(48, Style.PoliceExtraSize));
        Color colVal = Style.PoliceExtraColor;
        string sideVal = Style.PoliceExtraSide == "right" ? "right" : (Style.PoliceExtraSide == "left" ? "left" : "center");
        int sxVal = Math.Max(-100, Math.Min(100, Style.PoliceExtraShiftX));
        int syVal = Math.Max(-100, Math.Min(100, Style.PoliceExtraShiftY));
        int alphaVal = Style.ClampAlpha(Style.PoliceExtraAlpha);
        int preVal = Math.Max(0, Math.Min(2, Style.SpeakerMode));

        using (var f = new Form())
        {
            f.Text = "GtaSub · 警用字幕调整";
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.StartPosition = FormStartPosition.CenterParent;
            f.MinimizeBox = false; f.MaximizeBox = false; f.ShowInTaskbar = false;
            f.Font = new Font("Microsoft YaHei UI", 9f);

            f.Controls.Add(Lbl("字号", 18, 18, 52));
            var sizeBox = new NumericUpDown { Left = 76, Top = 16, Width = 90, Minimum = 11, Maximum = 48, Value = sizeVal };
            f.Controls.Add(sizeBox);
            f.Controls.Add(Lbl("颜色", 18, 54, 52));
            var colBtn = new Button { Left = 76, Top = 52, Width = 120, Height = 28, FlatStyle = FlatStyle.Flat };
            SetSwatch(colBtn, colVal);
            f.Controls.Add(colBtn);

            f.Controls.Add(Lbl("位置", 18, 92, 52));
            var sideL2 = new CheckBox { Text = "贴左", Left = 76, Top = 90, Width = 104, Height = 26, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Checked = sideVal == "left" };
            var sideC2 = new CheckBox { Text = "居中", Left = 188, Top = 90, Width = 104, Height = 26, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Checked = sideVal == "center" };
            var sideR2 = new CheckBox { Text = "贴右", Left = 300, Top = 90, Width = 104, Height = 26, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Checked = sideVal == "right" };
            sideL2.Click += (a, b) => { sideVal = "left"; sideL2.Checked = true; sideC2.Checked = false; sideR2.Checked = false; };
            sideC2.Click += (a, b) => { sideVal = "center"; sideL2.Checked = false; sideC2.Checked = true; sideR2.Checked = false; };
            sideR2.Click += (a, b) => { sideVal = "right"; sideL2.Checked = false; sideC2.Checked = false; sideR2.Checked = true; };
            f.Controls.Add(sideL2); f.Controls.Add(sideC2); f.Controls.Add(sideR2);

            var prev = new Panel { Left = 18, Top = 284, Width = 484, Height = 96, BackColor = Color.FromArgb(18, 18, 18) };
            f.Controls.Add(prev);

            // 前缀：引擎给的名字常常很长（Central/heli dispatch），这里可以压成短名或直接不显示
            f.Controls.Add(Lbl("前缀", 18, 248, 52));
            var preFull = new CheckBox { Text = "完整", Left = 76, Top = 246, Width = 100, Height = 26, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Checked = preVal == 0 };
            var preShort = new CheckBox { Text = "简短", Left = 182, Top = 246, Width = 100, Height = 26, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Checked = preVal == 1 };
            var preNone = new CheckBox { Text = "不显示", Left = 288, Top = 246, Width = 100, Height = 26, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Checked = preVal == 2 };
            Action pickPre = () =>
            {
                preFull.Checked = preVal == 0; preShort.Checked = preVal == 1; preNone.Checked = preVal == 2;
            };
            preFull.Click += (a, b) => { preVal = 0; pickPre(); };
            preShort.Click += (a, b) => { preVal = 1; pickPre(); };
            preNone.Click += (a, b) => { preVal = 2; pickPre(); };
            f.Controls.Add(preFull); f.Controls.Add(preShort); f.Controls.Add(preNone);

            // 不透明度：这条副字幕条单独淡，不影响警用卡片
            f.Controls.Add(Lbl("透明", 18, 208, 52));
            var barA = new TrackBar { Left = 76, Top = 204, Width = 300, Height = 32, Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, SmallChange = 5, LargeChange = 10, Value = alphaVal };
            var valA = new Label { Left = 386, Top = 208, Width = 112, AutoSize = false, Text = alphaVal + "%" };
            barA.ValueChanged += (a, b) => { alphaVal = Style.ClampAlpha(barA.Value); valA.Text = alphaVal + "%"; };
            f.Controls.Add(barA); f.Controls.Add(valA);

            f.Controls.Add(Lbl("左右", 18, 128, 52));
            var barX = new TrackBar { Left = 76, Top = 124, Width = 300, Height = 32, Minimum = -100, Maximum = 100, TickStyle = TickStyle.None, SmallChange = 1, LargeChange = 5, Value = sxVal };
            var valX = new Label { Left = 386, Top = 128, Width = 112, AutoSize = false, Text = ShiftWordX(sxVal) };
            barX.ValueChanged += (a, b) => { sxVal = barX.Value; valX.Text = ShiftWordX(sxVal); prev.Invalidate(); };
            f.Controls.Add(barX); f.Controls.Add(valX);

            f.Controls.Add(Lbl("上下", 18, 172, 52));
            var barY = new TrackBar { Left = 76, Top = 168, Width = 300, Height = 32, Minimum = -100, Maximum = 100, TickStyle = TickStyle.None, SmallChange = 1, LargeChange = 5, Value = syVal };
            var valY = new Label { Left = 386, Top = 172, Width = 112, AutoSize = false, Text = ShiftWordY(syVal) };
            barY.ValueChanged += (a, b) => { syVal = barY.Value; valY.Text = ShiftWordY(syVal); prev.Invalidate(); };
            f.Controls.Add(barY); f.Controls.Add(valY);

            sizeBox.ValueChanged += (a, b) => { sizeVal = (int)sizeBox.Value; prev.Invalidate(); };
            colBtn.Click += (a, b) =>
            {
                using (var dlg = new ColorDialog())
                {
                    dlg.FullOpen = true;
                    dlg.Color = colVal;
                    if (dlg.ShowDialog(f) != DialogResult.OK) return;
                    colVal = dlg.Color;
                    SetSwatch(colBtn, colVal);
                    prev.Invalidate();
                }
            };

            prev.Paint += (a, b) =>
            {
                var g = b.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.Clear(Color.FromArgb(18, 18, 18));
                // 上半截先画那条牌匾（卡片 + 频道色轨 + 徽标 + 频道字），下半截才是要调的字幕条，
                // 这样一眼能看出两者的上下关系和间距
                var plateRect = new RectangleF(8, 6, Math.Min(prev.Width - 16, 300 * s), 34 * s);
                using (var card = new SolidBrush(Color.FromArgb(120, 26, 28, 32)))
                    g.FillRectangle(card, plateRect);
                using (var rail = new SolidBrush(Color.FromArgb(200, 96, 140, 190)))
                    g.FillRectangle(rail, plateRect.X, plateRect.Y, 3 * s, plateRect.Height);
                using (var badge = new SolidBrush(Color.FromArgb(60, 233, 224, 198)))
                    g.FillRectangle(badge, plateRect.X + 8 * s, plateRect.Y + 7 * s, 84 * s, 20 * s);
                using (var bf = new Font("Microsoft YaHei UI", 9f * s, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var bt = new SolidBrush(Color.FromArgb(233, 224, 198)))
                    g.DrawString("调度中心", bf, bt, plateRect.X + 12 * s, plateRect.Y + 9 * s);
                using (var pf = new Font("Microsoft YaHei UI", 10f * s, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var pt2 = new SolidBrush(Color.FromArgb(235, 235, 235)))
                    g.DrawString("嫌疑车辆正沿滨海大道向北逃窜", pf, pt2, plateRect.X + 100 * s, plateRect.Y + 8 * s);
                // 底纹，方便看清浅色字/深色字
                using (var band = new SolidBrush(Color.FromArgb(48, 48, 48)))
                    g.FillRectangle(band, 0, prev.Height / 2 + 30 * s, prev.Width, prev.Height - prev.Height / 2 - 30 * s);
                string sample = "嫌疑车辆正沿滨海大道向北逃窜";
                // 预览按真实字号的三分之二画，窗口塞得下又看得出大小差别
                float fs = Math.Max(11, sizeVal * 0.66f) * s;
                using (var fp = new Font("Microsoft YaHei UI", fs, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var tb = new SolidBrush(colVal))
                using (var shb = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                {
                    var sf2 = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
                    var r = new RectangleF(8, 44 * s, prev.Width - 16, prev.Height - 48 * s);
                    g.DrawString(sample, fp, shb, new RectangleF(r.X, r.Y + 2f, r.Width, r.Height), sf2);
                    g.DrawString(sample, fp, tb, r, sf2);
                }
            };

            var okBtn = new Button { Text = "确定", Left = 386, Top = 392, Width = 116, Height = 30 };
            var cancelBtn = new Button { Text = "取消", Left = 262, Top = 392, Width = 116, Height = 30 };
            var resetBtn2 = new Button { Text = "恢复默认", Left = 18, Top = 392, Width = 120, Height = 30 };
            resetBtn2.Click += (a, b) =>
            {
                sizeVal = 27; colVal = Color.FromArgb(250, 250, 250);
                sideVal = "center"; sxVal = 0; syVal = 0;
                alphaVal = 100;
                preVal = 1; pickPre();
                sizeBox.Value = 27; SetSwatch(colBtn, colVal);
                sideL2.Checked = false; sideC2.Checked = true; sideR2.Checked = false;
                barX.Value = 0; barY.Value = 0; barA.Value = 100; valA.Text = "100%";
                valX.Text = ShiftWordX(0); valY.Text = ShiftWordY(0);
                prev.Invalidate();
            };
            okBtn.Click += (a, b) => { f.DialogResult = DialogResult.OK; };
            cancelBtn.Click += (a, b) => { f.DialogResult = DialogResult.Cancel; };
            f.Controls.Add(okBtn); f.Controls.Add(cancelBtn); f.Controls.Add(resetBtn2);
            f.AcceptButton = okBtn;
            f.CancelButton = cancelBtn;
            ScaleAll(f, s);
            f.ClientSize = new Size((int)(520 * s), (int)(442 * s));

            // 屏上实时预览：改字号/颜色/位置立刻反映到真的那条字幕上，取消就退回原值
            int oSize = Style.PoliceExtraSize;
            System.Drawing.Color oCol = Style.PoliceExtraColor;
            string oSide = Style.PoliceExtraSide;
            int oSX = Style.PoliceExtraShiftX, oSY = Style.PoliceExtraShiftY;
            int oAlpha = Style.PoliceExtraAlpha;
            int oMode = Style.SpeakerMode;
            var xh = Hud.PoliceExtraHud;
            Action live = () =>
            {
                Style.PoliceExtraSize = sizeVal;
                Style.PoliceExtraColor = colVal;
                Style.PoliceExtraSide = sideVal;
                Style.PoliceExtraShiftX = sxVal;
                Style.PoliceExtraShiftY = syVal;
                Style.PoliceExtraAlpha = alphaVal;
                Style.SpeakerMode = preVal;
                try { if (xh != null) { xh.ApplyStyle(); xh.RepositionExtra(); } } catch { }
            };
            barX.ValueChanged += (a, b) => live();
            barY.ValueChanged += (a, b) => live();
            barA.ValueChanged += (a, b) => live();
            sizeBox.ValueChanged += (a, b) => live();
            preFull.Click += (a, b) => live();
            preShort.Click += (a, b) => live();
            preNone.Click += (a, b) => live();
            sideL2.Click += (a, b) => live();
            sideC2.Click += (a, b) => live();
            sideR2.Click += (a, b) => live();
            colBtn.Click += (a, b) => live();
            Hud.PreviewOwnerVisible = true;
            Hud.PreviewAdjust(false, true);
            var adjOk = f.ShowDialog(this) == DialogResult.OK;
            // 弹窗一关就把样例收掉，否则会让人以为预览关不掉
            Hud.PreviewOff();
            if (!adjOk)
            {
                Style.PoliceExtraSize = oSize; Style.PoliceExtraColor = oCol;
                Style.PoliceExtraSide = oSide; Style.PoliceExtraShiftX = oSX; Style.PoliceExtraShiftY = oSY;
                Style.PoliceExtraAlpha = oAlpha;
                Style.SpeakerMode = oMode;
                try { if (xh != null) xh.ApplyStyle(); } catch { }
                return;
            }
        }

        Style.PoliceExtraSize = sizeVal;
        Style.PoliceExtraColor = colVal;
        Style.PoliceExtraSide = sideVal;
        Style.PoliceExtraShiftX = sxVal;
        Style.PoliceExtraShiftY = syVal;
        Style.PoliceExtraAlpha = alphaVal;
        Style.SpeakerMode = preVal;
        // 点了确定就是要看这条：顺手把开关打开
        loading = true;
        policeExtra.Checked = true;
        loading = false;
        Style.PoliceExtra = true;
        Style.Raise();
    }

    static void ScaleAll(Control parent, float s)
    {
        foreach (Control c in parent.Controls)
        {
            var b = c.Bounds;
            c.Bounds = new Rectangle((int)(b.X * s), (int)(b.Y * s), (int)(b.Width * s), (int)(b.Height * s));
            if (c.HasChildren) ScaleAll(c, s);
        }
    }

    public void SyncAutoGame()
    {
        loading = true;
        autoGame.Checked = Style.AutoGame;
        loading = false;
    }

    // 位置微调是折叠的：展开时才把组撑高，并把下面的控件整体下推
    void LayoutPanels()
    {
        if (gsBox == null) return;
        float k = uiScale;
        subShiftPanel.Visible = subPosOpen;
        polShiftPanel.Visible = polPosOpen;
        musPosPanel.Visible = musPosOpen;
        subPosBtn.Text = subPosOpen ? "位置微调 ▴" : "位置微调 ▾";
        polPosBtn.Text = polPosOpen ? "位置微调 ▴" : "位置微调 ▾";
        musPosBtn.Text = musPosOpen ? "位置微调 ▴" : "位置微调 ▾";
        int gsH = subPosOpen ? 270 : 170, gmH = musPosOpen ? 302 : 136, gpH = polPosOpen ? 284 : 186;
        gsBox.Height = (int)(gsH * k);
        gmBox.Top = (int)((12 + gsH + 8) * k);
        gmBox.Height = (int)(gmH * k);
        gpBox.Top = (int)((12 + gsH + 8 + gmH + 8) * k);
        gpBox.Height = (int)(gpH * k);
        // 识别分支收进「设置…」弹窗：主窗口不再占位
        gbBox.Visible = false;
        gbBox.Height = 0;
        gbBox.Top = (int)((12 + gsH + 8 + gmH + 8 + gpH + 8) * k);
        int y = 12 + gsH + 8 + gmH + 8 + gpH + 8 + 10;
        moreBtn.Top = (int)(y * k);
        int by = y + 34;
        resetBtn.Top = (int)(by * k);
        closeBtn.Top = (int)(by * k);
        tipLbl.Top = (int)((by + 6) * k);
        ClientSize = new Size((int)(600 * k), (int)((by + 38) * k));
        ClampToScreen();
    }

    // 展开“位置微调”会把面板撑高，撑完把窗口夹回工作区内，别让底部按钮掉到屏幕外
    void ClampToScreen()
    {
        if (!Visible) return;
        try
        {
            var wa = Screen.FromControl(this).WorkingArea;
            int x = Math.Max(wa.Left, Math.Min(Left, wa.Right - Width));
            int y = Math.Max(wa.Top, Math.Min(Top, wa.Bottom - Height));
            if (x != Left || y != Top) Location = new Point(x, y);
        }
        catch { }
    }

    // 开发自测：三组位置微调全部收起，检查屏上样例有没有跟着撤掉
    public void ClosePosForTest()
    {
        subPosOpen = polPosOpen = musPosOpen = false;
        LayoutPanels();
        Hud.PreviewAdjust(false, false);
        Hud.PreviewMusic(false);
    }

    // 点“更多设置”弹独立小窗：这些开关平时挂在设置窗口里但隐藏，用时临时搬过去，关窗再搬回来
    void OpenMore()
    {
        float s = uiScale;
        using (var f = new Form())
        {
            f.Text = "GtaSub · 设置";
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.StartPosition = FormStartPosition.CenterParent;
            f.MinimizeBox = false; f.MaximizeBox = false; f.ShowInTaskbar = false;
            f.Font = new Font("Microsoft YaHei UI", 9f);

            var movers = new Control[] { autoGame, exitWithGame, runStartup, startupHint, hookCmd, hookHint, autoScale, checkLibs, gbBox };
            var oldTop = new int[movers.Length];
            for (int i = 0; i < movers.Length; i++) oldTop[i] = movers[i].Top;

            var topTip = new Label
            {
                Text = "三个开关各管一段，别当成互相替代：\n"
                     + "① 开机自启 ＝ 登录 Windows 就在后台待命（常驻路线）\n"
                     + "② 随游戏一起打开 ＝ 往启动器 cmd 写一行，开游戏时才拉起（跟游戏走路线）\n"
                     + "①② 选一条即可。「跟随游戏启停」管的是它已经在跑之后：游戏起才显示并识别，游戏退就隐藏并停。",
                Left = (int)(18 * s), Top = (int)(10 * s),
                Width = (int)(544 * s), Height = (int)(66 * s), AutoSize = false,
                Font = new Font("Microsoft YaHei UI", 8f), ForeColor = Color.FromArgb(70, 70, 70)
            };
            f.Controls.Add(topTip);

            int[,] pos = new int[,] {
                {18,82,520,26}, {18,110,520,26}, {18,138,552,26}, {38,162,540,18},
                {18,188,552,26}, {38,212,540,18}, {18,238,552,26}, {18,266,552,26},
                {6,300,572,92} };
            for (int i = 0; i < movers.Length; i++)
            {
                f.Controls.Add(movers[i]);
                movers[i].Visible = true;
                movers[i].Bounds = new Rectangle((int)(pos[i,0] * s), (int)(pos[i,1] * s),
                                                 (int)(pos[i,2] * s), (int)(pos[i,3] * s));
            }
            var ok = new Button { Text = "关闭", Left = (int)(18 * s), Top = (int)(406 * s), Width = (int)(120 * s), Height = (int)(30 * s) };
            ok.Click += (a, b) => f.DialogResult = DialogResult.OK;
            f.Controls.Add(ok);
            f.AcceptButton = ok; f.CancelButton = ok;

            // 每个开关都挂一条白话说明，鼠标停上去能看到“它是干嘛的、和别的什么关系”
            var tips = new ToolTip { AutoPopDelay = 15000, InitialDelay = 250, ReshowDelay = 120 };
            tips.SetToolTip(autoGame, "GtaSub 已经在跑之后的行为：检测到游戏启动就显示字幕并开始识别，游戏退出就隐藏并停止识别。\r\n不勾＝GtaSub 一启动就常驻显示、引擎一直在跑。");
            tips.SetToolTip(exitWithGame, "游戏退出后顺手把 GtaSub 也关掉，不留在后台。\r\n下次开游戏靠「开机自启」或「随游戏一起打开」之一把它拉起来。");
            tips.SetToolTip(runStartup, "写 HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run 一个 GtaSub 项：登录 Windows 后在后台待命。\r\n和「随游戏一起打开」二选一即可；exe 换过目录要重新勾一次。");
            tips.SetToolTip(hookCmd, "往当前启动器脚本（如 series-x.cmd）末尾写一行，开游戏时顺带拉起 GtaSub，平时不占后台。\r\n和「开机自启」二选一即可；启动器更新覆盖脚本后要重新勾。");
            tips.SetToolTip(autoScale, "1920×1080 为基准，按屏幕分辨率自动换算字号，换显示器不用手调。");
            tips.SetToolTip(checkLibs, "启动时核对 GameSub 下的字幕库，缺哪路提示哪路；关掉＝不再提醒。");
            f.ClientSize = new Size((int)(600 * s), (int)(448 * s));

            f.FormClosing += (a, b) =>
            {
                for (int i = 0; i < movers.Length; i++)
                {
                    f.Controls.Remove(movers[i]);
                    Controls.Add(movers[i]);
                    movers[i].Visible = false;
                    movers[i].Top = oldTop[i];
                }
                gbBox.Height = 0;
                LayoutPanels();
            };
            f.ShowDialog(this);
        }
        Apply();
    }

    static string ShiftWordX(int v)
    {
        if (v == 0) return "居中";
        return v > 0 ? "向右 " + v + "%" : "向左 " + (-v) + "%";
    }

    static string ShiftWordY(int v)
    {
        if (v == 0) return "默认";
        return v > 0 ? "向下 " + v + "%" : "向上 " + (-v) + "%";
    }

    // 高低滑块的可读文字
    static string TopWord(int v)
    {
        if (v < 25) return "靠上 " + v + "%";
        if (v < 40) return "偏上 " + v + "%";
        if (v < 62) return "居中 " + v + "%";
        if (v < 78) return "偏下 " + v + "%";
        return "靠下 " + v + "%";
    }

    // 把 Style 的真实值刷回控件：F9 热键或外部改动后，开关不会再显示成旧状态
    // （否则用户点一下，界面看起来就是“弹回去”）
    public void SyncFromStyle()
    {
        if (applying) return;
        loading = true;
        try
        {
            subSize.Value = Clamp(subSize, Style.SubSize);
            subPosVal = Style.SubPos == "top" ? "top" : "bottom";
        subPosB.Checked = subPosVal != "top"; subPosT.Checked = subPosVal == "top";
            capOn.Checked = Style.CaptionsOn;
            multiLane.Checked = Style.MultiLane;
            brRadio.Checked = Style.BrRadio;
            brNpc.Checked = Style.BrNpc;
            brPolice.Checked = Style.PoliceOn;
            brMusic.Checked = Style.MusicOn;
            policeExtra.Checked = Style.PoliceExtra;
            polCapOn.Checked = Style.PoliceCapOn;
            
            musOn.Checked = Style.MusicOn;
            musEn.Checked = Style.MusicEn;
            musSize.Value = Clamp(musSize, Style.MusicSize);
            musSideVal = Style.MusicSide == "right" ? "right" : "left";
            musSideL.Checked = musSideVal == "left"; musSideR.Checked = musSideVal == "right";
            musWidthBar.Value = Math.Max(musWidthBar.Minimum, Math.Min(musWidthBar.Maximum, Style.MusicWidth));
            musWidthVal.Text = musWidthBar.Value + "% 屏宽";
            musTopBar.Value = Math.Max(musTopBar.Minimum, Math.Min(musTopBar.Maximum, Style.MusicTop));
            musTopVal.Text = TopWord(musTopBar.Value);
            autoGame.Checked = Style.AutoGame;
            exitWithGame.Checked = Style.ExitWithGame;
            autoScale.Checked = Style.AutoScale;
            checkLibs.Checked = Style.CheckLibs;
            runStartup.Checked = IsStartupEnabled();
            hookCmd.Checked = HasHook(Style.LauncherCmd);
            UpdateHookHint();
            SyncColorButtons();
        }
        catch { }
        finally { loading = false; }
    }

    static decimal Clamp(NumericUpDown n, int v)
    {
        return Math.Max(n.Minimum, Math.Min(n.Maximum, v));
    }

    void SyncColorButtons()
    {
        subCol = Style.SubColor;
        musCol = Style.MusicColor;
        subColor.Text = Style.ToHex(subCol);
        subColor.BackColor = subCol;
        subColor.ForeColor = (subCol.R + subCol.G + subCol.B > 380) ? Color.Black : Color.White;
        musCol = Style.MusicColor;
        musCol2 = Style.MusicPrevColor;
        musCol3 = Style.MusicTitleColor;
        SetSwatch(musColor, musCol);
        SetSwatch(musColor2, musCol2);
        SetSwatch(musColor3, musCol3);
    }

    static void SetSwatch(Button b, Color c)
    {
        if (b == null) return;
        b.Text = Style.ToHex(c);
        b.BackColor = c;
        b.ForeColor = (c.R + c.G + c.B > 380) ? Color.Black : Color.White;
    }

    void PickColor(int which)
    {
        Color cur = which == 1 ? Style.SubColor
                  : which == 2 ? Style.MusicColor
                  : which == 3 ? Style.MusicPrevColor
                               : Style.MusicTitleColor;
        using (var dlg = new ColorDialog())
        {
            dlg.FullOpen = true;
            dlg.Color = cur;
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            if (which == 1) Style.SubColor = dlg.Color;
            else if (which == 2) Style.MusicColor = dlg.Color;
            else if (which == 3) Style.MusicPrevColor = dlg.Color;
            else Style.MusicTitleColor = dlg.Color;
            SyncColorButtons();
            Style.Raise();
        }
    }

    void ResetDefaults()
    {
        // 默认值 = 本机现在调好的这套（2026-12-07 固化）
        loading = true;
        Style.SubSize = 27; Style.SubPos = "bottom"; Style.SubColor = Color.FromArgb(250, 250, 250);
        Style.SpeakerColor = Color.FromArgb(243, 141, 189);
        Style.CaptionsOn = true;
        Style.BrRadio = true; Style.BrNpc = true;
        Style.AutoGame = true; Style.ExitWithGame = true;
        Style.MusicOn = true; Style.MusicEn = true;
        Style.MusicSize = 37; Style.MusicSide = "right";
        Style.MusicColor = Color.FromArgb(0, 255, 128);
        Style.MusicPrevColor = Color.FromArgb(255, 255, 255);
        Style.MusicTitleColor = Color.FromArgb(255, 255, 255);
        Style.MusicWidth = 23; Style.MusicTop = 48;
        subSize.Value = 27; subPosVal = "bottom"; subPosB.Checked = true; subPosT.Checked = false; capOn.Checked = true;
        brRadio.Checked = true; brNpc.Checked = true; brPolice.Checked = true; brMusic.Checked = true;
        Style.PoliceOn = true; Style.PoliceSize = 16; Style.PolicePos = "left";
        policeOn.Checked = true; policeSize.Value = 16; polSideVal = "left"; polSideL.Checked = true; polSideR.Checked = false;
        Style.PoliceExtra = false; Style.PoliceCapOn = true;
        Style.MultiLane = false; multiLane.Checked = false;
        Style.PoliceExtraSize = 30; Style.PoliceExtraColor = Color.FromArgb(250, 250, 250);
        Style.PoliceExtraSide = "center"; Style.PoliceExtraShiftX = 0; Style.PoliceExtraShiftY = 0;
        policeExtra.Checked = false;
        Style.SubSide = "center"; subSideL.Checked = false; subSideR.Checked = false;
        Style.SubShiftX = 0; Style.SubShiftY = 0; Style.PoliceShiftX = 0; Style.PoliceShiftY = -30;
        Style.AutoScale = true; autoScale.Checked = true;
        Style.CheckLibs = true; checkLibs.Checked = true;
        autoGame.Checked = true; exitWithGame.Checked = true;
        subShiftX.Value = 0; subShiftY.Value = 0; polShiftX.Value = 0; polShiftY.Value = -30;
        subShiftXVal.Text = ShiftWordX(0); subShiftYVal.Text = ShiftWordY(0);
        polShiftXVal.Text = ShiftWordX(0); polShiftYVal.Text = ShiftWordY(-30);
        musOn.Checked = true; musEn.Checked = true; musSize.Value = 37; musSideVal = "right"; musSideR.Checked = true; musSideL.Checked = false;
        musWidthBar.Value = 23; musTopBar.Value = 48;
        musWidthVal.Text = "23% 屏宽"; musTopVal.Text = TopWord(48);
        Style.SubAlpha = 100; Style.PoliceAlpha = 100; Style.MusicAlpha = 100; Style.PoliceExtraAlpha = 100;
        Style.MusicPrevAlpha = 100; Style.MusicTitleAlpha = 100;
        subAlphaBar.Value = 100; polAlphaBar.Value = 100; musAlphaBar.Value = 100;
        musPrevAlphaBar.Value = 100; musTitleAlphaBar.Value = 100;
        subAlphaVal.Text = "100%"; polAlphaVal.Text = "100%"; musAlphaVal.Text = "100%";
        musPrevAlphaVal.Text = "100%"; musTitleAlphaVal.Text = "100%";
        SyncColorButtons();
        loading = false;
        Style.Raise();
    }

    void Apply()
    {
        if (loading || applying) return;
        applying = true;
        try
        {
            Style.SubSize = (int)subSize.Value;
            Style.SubPos = subPosVal;
            Style.CaptionsOn = capOn.Checked;
            Style.MultiLane = multiLane.Checked;
            Style.BrRadio = brRadio.Checked;
            Style.BrNpc = brNpc.Checked;
            // 警用 / 歌词 在「识别分支」和各自分组里各有一个勾，本来就指同一个开关：
            // 点哪个都行，另一个跟着走（早先是 && 写回，结果一个没勾上就把另一个也按死，再也打不开）
            Style.PoliceOn = brPolice.Checked;
            Style.MusicOn = brMusic.Checked;
            loading = true;
            policeOn.Checked = Style.PoliceOn; brPolice.Checked = Style.PoliceOn;
            musOn.Checked = Style.MusicOn; brMusic.Checked = Style.MusicOn;
            loading = false;
            Style.MusicEn = musEn.Checked;
            Style.MusicSize = (int)musSize.Value;
            Style.MusicSide = musSideVal;
            Style.MusicWidth = musWidthBar.Value;
            Style.MusicTop = musTopBar.Value;
            Style.AutoGame = autoGame.Checked;
            Style.ExitWithGame = exitWithGame.Checked;
            Style.AutoScale = autoScale.Checked;
            Style.CheckLibs = checkLibs.Checked;
            Style.PoliceSize = (int)policeSize.Value;
            Style.PolicePos = polSideVal;
            Style.PoliceExtra = policeExtra.Checked;
            Style.PoliceCapOn = polCapOn.Checked;
            
            Style.SubSide = subSideL.Checked ? "left" : (subSideR.Checked ? "right" : "center");
            Style.SubShiftX = subShiftX.Value;
            Style.SubShiftY = subShiftY.Value;
            Style.PoliceShiftX = polShiftX.Value;
            Style.PoliceShiftY = polShiftY.Value;
            Style.SubAlpha = Style.ClampAlpha(subAlphaBar.Value);
            Style.PoliceAlpha = Style.ClampAlpha(polAlphaBar.Value);
            Style.MusicAlpha = Style.ClampAlpha(musAlphaBar.Value);
            Style.MusicPrevAlpha = Style.ClampAlpha(musPrevAlphaBar.Value);
            Style.MusicTitleAlpha = Style.ClampAlpha(musTitleAlphaBar.Value);
            if (subAlphaVal != null) subAlphaVal.Text = Style.SubAlpha + "%";
            if (polAlphaVal != null) polAlphaVal.Text = Style.PoliceAlpha + "%";
            if (musAlphaVal != null) musAlphaVal.Text = Style.MusicAlpha + "%";
            if (musPrevAlphaVal != null) musPrevAlphaVal.Text = Style.MusicPrevAlpha + "%";
            if (musTitleAlphaVal != null) musTitleAlphaVal.Text = Style.MusicTitleAlpha + "%";
            if (runStartup.Checked != IsStartupEnabled()) SetStartup(runStartup.Checked);
            Style.Raise();
            Hud.RefreshPreview();   // 改动可能把预览窗口藏了，还开着就贴回去
        }
        finally { applying = false; }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        Hud.PreviewOwnerVisible = Visible;
        if (!Visible) Hud.PreviewOff();   // 设置面板一收，样例字幕立刻撤掉
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            Hud.PreviewOff();   // 关掉设置就别把样例字幕留在屏幕上
            return;
        }
        base.OnFormClosing(e);
    }
}

// ---------------- 主程序 ----------------

static class Program
{
    public const string Ver = "1.5.4";   // 版本号：发出去之后更新只换 exe，这里能看出对方跑的是哪版

    static string Get(Dictionary<string, string> ini, string k, string dflt)
    {
        string v;
        return ini.TryGetValue(k, out v) && v.Length > 0 ? v : dflt;
    }

    static string LogPath;
    static Mutex SingleInstance;   // 单实例互斥体，进程存活期间一直挂着

    // 设置面板点「应用到引擎」时调：重写分支清单 + 重启 worker（引擎只在启动时读清单）
    public static Action ApplyBranches;

    // 分支开关 → resources.json 里哪条库。改清单只改我们自己那份副本，
    // 不动官方 resources.json，免得把游戏里原生字幕一起关了。
    static bool BranchResourceOn(string id)
    {
        switch ((id ?? "").Trim().ToLowerInvariant())
        {
            case "radio": return Style.BrRadio;
            case "npc": return Style.BrNpc;
            case "music": return Style.MusicOn;
            case "police":
            case "police_unified": return Style.PoliceOn;
            default: return true;   // 不认识的条目原样保留
        }
    }

    // 按当前开关生成 GameSub\resources.gtasub.json，返回新清单路径
    // 只读清单里启用着的库 id，拼成 "radio + music"，供跳过完整性检查时打日志
    static string LibSummaryOf(string resJson)
    {
        var ids = new List<string>();
        try
        {
            if (resJson != null && File.Exists(resJson))
            {
                var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var doc = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(resJson, Encoding.UTF8));
                object ro;
                if (doc != null && doc.TryGetValue("resources", out ro) && !(ro is string))
                {
                    var arr = ro as System.Collections.IEnumerable;
                    if (arr != null)
                        foreach (var o in arr)
                        {
                            var d = o as Dictionary<string, object>;
                            if (d == null) continue;
                            bool on = true;
                            object ev;
                            if (d.TryGetValue("enabled", out ev) && ev != null && ev is bool) on = (bool)ev;
                            if (!on) continue;
                            string id = d.ContainsKey("id") ? Convert.ToString(d["id"], CultureInfo.InvariantCulture) : "";
                            if (id.Length > 0) ids.Add(id);
                        }
                }
            }
        }
        catch { }
        return ids.Count > 0 ? string.Join(" + ", ids.ToArray()) : "未知";
    }

    // 库不全的提示：多一个「不再提醒」，点了以后启动就不再扫库文件
    static bool MissingLibDialog(List<string> problems)
    {
        bool dontRemind = false;
        using (var f = new Form())
        {
            f.Text = "GtaSub · 字幕库不全";
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.StartPosition = FormStartPosition.CenterScreen;
            f.MaximizeBox = false; f.MinimizeBox = false;
            f.ShowInTaskbar = true; f.TopMost = true;
            float s;
            using (var g0 = Graphics.FromHwnd(IntPtr.Zero)) s = g0.DpiX / 96f;
            if (s < 1f) s = 1f;
            f.Font = new Font("Microsoft YaHei UI", 9f);
            f.ClientSize = new Size((int)(560 * s), (int)(382 * s));
            var tb = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Left = (int)(14 * s), Top = (int)(14 * s),
                Width = (int)(532 * s), Height = (int)(266 * s),
                Text = "字幕库文件不全：\r\n\r\n" + string.Join("\r\n", problems.ToArray()) +
                       "\r\n\r\n补法：\r\n" +
                       "1) 去官方 Release 下上面提到的 zip\r\n" +
                       "2) 解压后把 radio / music / npc / police 文件夹覆盖到 GameSub\\ 下\r\n" +
                       "3) 确认 GameSub\\resources.json 里这些库是 \"enabled\": true\r\n\r\n" +
                       "缺个别库不影响其他库，只是那部分内容没字幕。"
            };
            var ok = new Button { Text = "确定", Left = (int)(296 * s), Top = (int)(322 * s), Width = (int)(110 * s), Height = (int)(30 * s) };
            var never = new Button { Text = "不再提醒", Left = (int)(416 * s), Top = (int)(322 * s), Width = (int)(130 * s), Height = (int)(30 * s) };
            var hint = new Label
            {
                Text = "「不再提醒」= 以后启动不再检查库完整性，设置面板里可以重新打开",
                Left = (int)(14 * s), Top = (int)(294 * s), Width = (int)(532 * s), Height = (int)(20 * s),
                AutoSize = false, Font = new Font("Microsoft YaHei UI", 8f), ForeColor = Color.Gray
            };
            ok.Click += (a, b) => { f.Tag = "ok"; f.Close(); };
            never.Click += (a, b) => { f.Tag = "never"; f.Close(); };
            f.Controls.Add(tb); f.Controls.Add(ok); f.Controls.Add(never); f.Controls.Add(hint);
            tb.TabStop = false;
            f.AcceptButton = ok; f.CancelButton = ok;
            f.ActiveControl = ok;
            f.ShowDialog();
            dontRemind = (f.Tag as string) == "never";
        }
        return dontRemind;
    }

    static bool WriteBranchManifest(string src, out string outPath, out string err)
    {
        outPath = null; err = "";
        try
        {
            if (src == null || !File.Exists(src)) { err = "找不到清单 " + src; return false; }
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var doc = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(src, Encoding.UTF8));
            if (doc == null) { err = "清单解析失败"; return false; }
            object ro;
            if (!doc.TryGetValue("resources", out ro)) { err = "清单里没有 resources"; return false; }
            var arr = ro as System.Collections.IEnumerable;
            if (arr == null || ro is string) { err = "resources 不是数组"; return false; }
            int on = 0;
            foreach (var o in arr)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                string id = d.ContainsKey("id") ? Convert.ToString(d["id"], CultureInfo.InvariantCulture) : "";
                bool keep = BranchResourceOn(id);
                d["enabled"] = keep;
                if (keep) on++;
            }
            if (on < 1) { err = "引擎至少要有 1 路启用，不能全关"; return false; }
            string p = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(src)), "resources.gtasub.json");
            File.WriteAllText(p, ser.Serialize(doc), new UTF8Encoding(false));
            outPath = p;
            return true;
        }
        catch (Exception ex) { err = ex.Message; return false; }
    }

    // 只改 ini 里的一行（key 不存在就补在末尾），不动别的设置
    static void SetIniKey(string path, string key, string value)
    {
        try
        {
            var lines = File.Exists(path) ? new List<string>(File.ReadAllLines(path, Encoding.UTF8)) : new List<string>();
            bool done = false;
            for (int i = 0; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                if (t.Length == 0 || t[0] == '#' || t[0] == ';' || t[0] == '[') continue;
                int eq = t.IndexOf('=');
                if (eq <= 0) continue;
                if (string.Equals(t.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = key + "=" + value;
                    done = true;
                    break;
                }
            }
            if (!done) lines.Add(key + "=" + value);
            File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
        }
        catch { }
    }

    static void Say(string s)
    {
        if (LogPath == null) { Console.WriteLine(s); return; }
        try { File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss ") + s + Environment.NewLine, Encoding.UTF8); } catch { }
    }

    static string KindLabel(string kind)
    {
        switch (kind)
        {
            case "radio": case "radio_report": return "电台";
            case "podcast": return "播客";
            case "mixed": return "电台";
            case "music": return "音乐";
            case "npc": return "路人";
            case "police": case "police_report": return "警用电台";
            default: return "";
        }
    }

    static void SaveIni(string path, Dictionary<string, string> ini)
    {
        ini["sub_size"] = Style.SubSize.ToString(CultureInfo.InvariantCulture);
        ini["subs"] = Style.CaptionsOn ? "on" : "off";
        ini["font_size"] = Style.SubSize.ToString(CultureInfo.InvariantCulture);
        ini["position"] = Style.SubPos;
        ini["sub_color"] = Style.ToHex(Style.SubColor);
        ini["speaker_color"] = Style.ToHex(Style.SpeakerColor);
        ini["music"] = Style.MusicOn ? "on" : "off";
        ini["music_en"] = Style.MusicEn ? "on" : "off";
        ini["music_size"] = Style.MusicSize.ToString(CultureInfo.InvariantCulture);
        ini["music_side"] = Style.MusicSide;
        ini["music_color"] = Style.ToHex(Style.MusicColor);
        ini["music_prev_color"] = Style.ToHex(Style.MusicPrevColor);
        ini["music_title_color"] = Style.ToHex(Style.MusicTitleColor);
        ini["music_width"] = Style.MusicWidth.ToString(CultureInfo.InvariantCulture);
        ini["music_top"] = Style.MusicTop.ToString(CultureInfo.InvariantCulture);
        ini["auto_game"] = Style.AutoGame ? "on" : "off";
        ini["exit_with_game"] = Style.ExitWithGame ? "on" : "off";
        ini["auto_scale"] = Style.AutoScale ? "on" : "off";
        ini["check_libs"] = Style.CheckLibs ? "on" : "off";
        ini["launcher_cmd"] = Style.LauncherCmd ?? "";
        ini["version"] = Program.Ver;   // 排查问题时先看这行，确认对方跑的是哪版
        ini["police"] = Style.PoliceOn ? "on" : "off";
        ini["br_radio"] = Style.BrRadio ? "on" : "off";
        ini["br_npc"] = Style.BrNpc ? "on" : "off";
        ini["police_size"] = Style.PoliceSize.ToString(CultureInfo.InvariantCulture);
        ini["police_side"] = Style.PolicePos;
        ini["police_cap"] = Style.PoliceCapOn ? "on" : "off";
        ini["police_extra"] = Style.PoliceExtra ? "on" : "off";
        ini["multi_lane"] = Style.MultiLane ? "on" : "off";
        ini["sub_alpha"] = Style.SubAlpha.ToString(CultureInfo.InvariantCulture);
        ini["police_alpha"] = Style.PoliceAlpha.ToString(CultureInfo.InvariantCulture);
        ini["police_extra_alpha"] = Style.PoliceExtraAlpha.ToString(CultureInfo.InvariantCulture);
        ini["music_alpha"] = Style.MusicAlpha.ToString(CultureInfo.InvariantCulture);
        ini["music_prev_alpha"] = Style.MusicPrevAlpha.ToString(CultureInfo.InvariantCulture);
        ini["music_title_alpha"] = Style.MusicTitleAlpha.ToString(CultureInfo.InvariantCulture);
        ini["speaker_mode"] = Style.SpeakerMode.ToString(CultureInfo.InvariantCulture);
        
        ini["police_extra_size"] = Style.PoliceExtraSize.ToString(CultureInfo.InvariantCulture);
        ini["police_extra_color"] = Style.ToHex(Style.PoliceExtraColor);
        ini["police_extra_side"] = Style.PoliceExtraSide;
        ini["police_extra_shift_x"] = Style.PoliceExtraShiftX.ToString(CultureInfo.InvariantCulture);
        ini["police_extra_shift_y"] = Style.PoliceExtraShiftY.ToString(CultureInfo.InvariantCulture);
        ini["sub_side"] = Style.SubSide;
        ini["sub_shift_x"] = Style.SubShiftX.ToString(CultureInfo.InvariantCulture);
        ini["sub_shift_y"] = Style.SubShiftY.ToString(CultureInfo.InvariantCulture);
        ini["police_shift_x"] = Style.PoliceShiftX.ToString(CultureInfo.InvariantCulture);
        ini["police_shift_y"] = Style.PoliceShiftY.ToString(CultureInfo.InvariantCulture);
        var sb = new StringBuilder();
        sb.AppendLine("# GtaSub 配置（改设置会自动写回）");
        foreach (var kv in ini) sb.AppendLine(kv.Key + "=" + kv.Value);
        try { File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false)); } catch { }
    }

    static void DumpMusicSoon(MusicHud mh)
    {
        var t = new System.Windows.Forms.Timer { Interval = 500 };
        t.Tick += (s, e) => { t.Stop(); t.Dispose(); MusicHud.DumpNext = true; mh.ForceRender(); };
        t.Start();
    }

    public static Dictionary<string, object> DemoMusic(int cur)
    {
        string[][] lines = new string[][] {
            new string[] { "If you love somebody", "若你爱一个人" },
            new string[] { "Set them free", "就让他自由" },
            new string[] { "If it's a mirror, it will reflect", "若是镜子，自会映照" },
            new string[] { "Every chain you break is part of you", "你挣断的每一道锁链都是你的一部分" },
            new string[] { "You can't hold the ocean in your hands", "你无法把整片海捧在手心" }
        };
        var cues = new object[lines.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            cues[i] = new Dictionary<string, object> {
                {"index", 100 + i},
                {"start_seconds", i * 4.0},
                {"end_seconds", (i + 1) * 4.0},
                {"original", lines[i][0]},
                {"translation", lines[i][1]}
            };
        }
        long now = Worker.NowUs();
        return new Dictionary<string, object> {
            {"title", "If You Love Somebody Set Them Free"},
            {"artist", "STING / THE POLICE"},
            {"audio_id", "demo"},
            {"instrumental", false},
            {"current_index", 100 + cur},
            {"position_seconds", cur * 4.0 + 0.5},
            {"playout_us", now},
            {"valid_until_us", now + 900000000L},
            {"cues", cues}
        };
    }

    [STAThread]
    static int Main(string[] args)
    {
        try { return Run(args); }
        catch (Exception ex)
        {
            try
            {
                File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gtasub.log"),
                    "崩溃: " + ex + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
            try { MessageBox.Show(ex.ToString(), "GtaSub 崩溃"); } catch { }
            return 9;
        }
    }

    static int Run(string[] args)
    {
        // 先声明 DPI 感知，否则 4K + 200% 缩放下坐标全被虚拟化到 1920x1080
        try
        {
            if (Win32.SetProcessDpiAwarenessContext(new IntPtr(-4)) == IntPtr.Zero) Win32.SetProcessDPIAware();
        }
        catch { try { Win32.SetProcessDPIAware(); } catch { } }

        // 默认就是 HUD 模式；要纯控制台日志加 --console
        bool hud = true;
        bool demo = false;
        bool dump = false;
        bool openSettingsOnStart = false;
        bool polAdjTest = false;
        string posTest = null;
        bool posOffTest = false;
        bool musicTest = false;
        bool policeTest = false;
        bool laneTest = false;
        bool previewTest = false;
        foreach (var a in args)
        {
            if (a == "--console") hud = false;
            else if (a == "--hud") hud = true;
            else if (a == "--dump") { hud = true; dump = true; }
            else if (a == "--debug") Worker.DebugRaw = true;
            else if (a == "--demo") { hud = true; demo = true; Hud.Tint = true; }
            else if (a == "--settings") { hud = true; openSettingsOnStart = true; }
            else if (a == "--poladj") { hud = true; openSettingsOnStart = true; polAdjTest = true; }
            else if (a == "--pospol") { hud = true; openSettingsOnStart = true; posTest = "police"; }
            else if (a == "--possub") { hud = true; openSettingsOnStart = true; posTest = "sub"; }
            else if (a == "--posmus") { hud = true; openSettingsOnStart = true; posTest = "music"; }
            else if (a == "--posboth") { hud = true; openSettingsOnStart = true; posTest = "both"; }
            else if (a == "--posoff") { hud = true; openSettingsOnStart = true; posTest = "sub"; posOffTest = true; }
            else if (a == "--musictest") { hud = true; musicTest = true; }
            else if (a == "--poltest") { hud = true; policeTest = true; }
            else if (a == "--lanetest") { hud = true; laneTest = true; }
            else if (a == "--previewtest") { hud = true; previewTest = true; }
            else if (a == "--version")
            {
                Console.WriteLine("GtaSub " + Ver);
                return 0;
            }
        }

        string dir = AppDomain.CurrentDomain.BaseDirectory;
        string iniPath = Path.Combine(dir, "GtaSub.ini");
        // 同一份 GtaSub 只允许跑一个：两个实例会抢同一个回环设备，字幕会错乱
        if (hud && !demo && !musicTest && !policeTest && !laneTest && !previewTest)
        {
            string tag = Convert.ToBase64String(Encoding.UTF8.GetBytes(Path.GetFullPath(dir)))
                .Replace('/', '_').Replace('+', '-').Replace('=', ' ');
            bool created;
            Mutex m = new Mutex(true, "GtaSub_Single_" + tag, out created);
            if (!created)
            {
                MessageBox.Show("GtaSub 已经在运行了。\n需要调整设置可以按 Shift+F8。",
                    "GtaSub", MessageBoxButtons.OK, MessageBoxIcon.Information);
                try { m.Dispose(); } catch { }
                return 0;
            }
            SingleInstance = m;   // 挂在静态字段上，别让 GC 顺手把互斥体回收掉
        }
        if (hud) LogPath = Path.Combine(dir, "gtasub.log");
        if (LogPath != null) { try { File.WriteAllText(LogPath, "=== GtaSub " + DateTime.Now + " ===" + Environment.NewLine, Encoding.UTF8); } catch { } }
        var ini = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(iniPath))
        {
            foreach (var raw in File.ReadAllLines(iniPath, Encoding.UTF8))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';' || line[0] == '[') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                ini[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
        }

        // 默认就按「GameSub 文件夹放在 exe 旁边」找，发给别人的包解开即可用，不用改 ini
        string gsRoot = Path.Combine(dir, "GameSub");
        string python = Get(ini, "python", Path.Combine(gsRoot, "runtime", "python.exe"));
        string app = Get(ini, "app", Path.Combine(gsRoot, "app"));
        string db = Get(ini, "db", Path.Combine(gsRoot, "Radio_library_CHS.sqlite"));
        string cfg = Get(ini, "config", Path.Combine(gsRoot, "engine.json"));
        string resources = Get(ini, "resources", "");
        string captions = Get(ini, "captions", "bilingual");
        int offsetMs = int.Parse(Get(ini, "offset_ms", "0"), CultureInfo.InvariantCulture);
        int fontSize = int.Parse(Get(ini, "font_size", "27"), CultureInfo.InvariantCulture);
        string pos = Get(ini, "position", "bottom");

        Style.SubSize = fontSize;
        Style.SubPos = pos;
        Style.SubColor = Style.Parse(Get(ini, "sub_color", "#FAFAFA"), Color.FromArgb(250, 250, 250));
        Style.SpeakerColor = Style.Parse(Get(ini, "speaker_color", "#F38DBD"), Color.FromArgb(243, 141, 189));
        Style.SubSize = int.Parse(Get(ini, "sub_size", fontSize.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
        Style.MusicOn = Get(ini, "music", "on") != "off";
        Style.MusicEn = Get(ini, "music_en", "on") != "off";
        Style.CaptionsOn = Get(ini, "subs", "on") != "off";
        Style.MusicSize = int.Parse(Get(ini, "music_size", "37"), CultureInfo.InvariantCulture);
        Style.MusicSide = Get(ini, "music_side", "right");
        Style.MusicColor = Style.Parse(Get(ini, "music_color", "#00FF80"), Color.FromArgb(0, 255, 128));
        // 上下行/歌名颜色没配过就按本行色派生，保持和旧版观感一致
        Style.MusicPrevColor = Style.Parse(Get(ini, "music_prev_color", "#FFFFFF"), Color.FromArgb(255, 255, 255));
        Style.MusicTitleColor = Style.Parse(Get(ini, "music_title_color", "#FFFFFF"), Color.FromArgb(255, 255, 255));
        Style.MusicWidth = int.Parse(Get(ini, "music_width", "23"), CultureInfo.InvariantCulture);
        Style.MusicTop = int.Parse(Get(ini, "music_top", "48"), CultureInfo.InvariantCulture);
        Style.PoliceOn = Get(ini, "police", "on") != "off";
        Style.BrRadio = Get(ini, "br_radio", "on") != "off";
        Style.BrNpc = Get(ini, "br_npc", "on") != "off";
        try { Style.PoliceSize = int.Parse(Get(ini, "police_size", "16"), CultureInfo.InvariantCulture); } catch { Style.PoliceSize = 16; }
        Style.PolicePos = Get(ini, "police_side", "left");
        Style.PoliceCapOn = Get(ini, "police_cap", "on") == "on";
        Style.PoliceExtra = Get(ini, "police_extra", "off") == "on";
        Style.MultiLane = Get(ini, "multi_lane", "off") == "on";
        Style.SubAlpha = Style.ClampAlpha(int.Parse(Get(ini, "sub_alpha", "100"), CultureInfo.InvariantCulture));
        Style.PoliceAlpha = Style.ClampAlpha(int.Parse(Get(ini, "police_alpha", "100"), CultureInfo.InvariantCulture));
        Style.PoliceExtraAlpha = Style.ClampAlpha(int.Parse(Get(ini, "police_extra_alpha", "100"), CultureInfo.InvariantCulture));
        Style.MusicAlpha = Style.ClampAlpha(int.Parse(Get(ini, "music_alpha", "100"), CultureInfo.InvariantCulture));
        Style.MusicPrevAlpha = Style.ClampAlpha(int.Parse(Get(ini, "music_prev_alpha", "100"), CultureInfo.InvariantCulture));
        Style.MusicTitleAlpha = Style.ClampAlpha(int.Parse(Get(ini, "music_title_alpha", "100"), CultureInfo.InvariantCulture));
        try { Style.SpeakerMode = Math.Max(0, Math.Min(2, int.Parse(Get(ini, "speaker_mode", "1"), CultureInfo.InvariantCulture))); } catch { Style.SpeakerMode = 1; }
        
        try { Style.PoliceExtraSize = int.Parse(Get(ini, "police_extra_size", "30"), CultureInfo.InvariantCulture); } catch { Style.PoliceExtraSize = 30; }
        Style.PoliceExtraColor = Style.Parse(Get(ini, "police_extra_color", "#FAFAFA"), Color.FromArgb(250, 250, 250));
        Style.PoliceExtraSide = Get(ini, "police_extra_side", "center");
        if (Style.PoliceExtraSide != "left" && Style.PoliceExtraSide != "right") Style.PoliceExtraSide = "center";
        try { Style.PoliceExtraShiftX = int.Parse(Get(ini, "police_extra_shift_x", "0"), CultureInfo.InvariantCulture); } catch { Style.PoliceExtraShiftX = 0; }
        try { Style.PoliceExtraShiftY = int.Parse(Get(ini, "police_extra_shift_y", "0"), CultureInfo.InvariantCulture); } catch { Style.PoliceExtraShiftY = 0; }
        Style.SubSide = Get(ini, "sub_side", "center");
        if (Style.SubSide != "left" && Style.SubSide != "right") Style.SubSide = "center";
        try { Style.SubShiftX = int.Parse(Get(ini, "sub_shift_x", "0"), CultureInfo.InvariantCulture); } catch { Style.SubShiftX = 0; }
        try { Style.SubShiftY = int.Parse(Get(ini, "sub_shift_y", "0"), CultureInfo.InvariantCulture); } catch { Style.SubShiftY = 0; }
        try { Style.PoliceShiftX = int.Parse(Get(ini, "police_shift_x", "0"), CultureInfo.InvariantCulture); } catch { Style.PoliceShiftX = 0; }
        try { Style.PoliceShiftY = int.Parse(Get(ini, "police_shift_y", "-30"), CultureInfo.InvariantCulture); } catch { Style.PoliceShiftY = 0; }

        // 路径不对时先在程序目录附近/常见安装位置找一遍 GameSub，换台电脑也能直接用
        bool pathsOk = File.Exists(python) && Directory.Exists(app) &&
                       (File.Exists(resources) || (File.Exists(db) && File.Exists(cfg)));
        if (!pathsOk)
        {
            string root = DetectGameSub(dir);
            if (root != null)
            {
                python = Path.Combine(root, "runtime", "python.exe");
                app = Path.Combine(root, "app");
                string res = Path.Combine(root, "resources.json");
                if (File.Exists(res)) resources = res;
                ini["python"] = python;
                ini["app"] = app;
                if (File.Exists(res)) ini["resources"] = res;
                Say("自动定位引擎: " + root);
            }
        }

        bool useRes = resources.Length > 0 && File.Exists(resources);
        List<string> libProblems = new List<string>();
        string libSummary = "";
        var need = new List<string> { python, Path.Combine(app, "gamesub") };
        if (useRes) need.Add(resources);
        else { need.Add(db); need.Add(cfg); }
        foreach (var p in need)
        {
            if (!Directory.Exists(p) && !File.Exists(p))
            {
                Say("找不到: " + p);
                if (hud)
                    MessageBox.Show(
                        "没找到该文件：\n" + p +
                        "\n\nGtaSub 需要 Veyra 2.x 的 GameSub 组件（runtime、app、resources.json）。" +
                        "\n把 GameSub 整个文件夹放到 GtaSub.exe 旁边，或在 GtaSub.ini 里把 " +
                        "python / app / resources 改成实际路径即可。",
                        "GtaSub · 缺少依赖", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 2;
            }
        }
        // 引擎按「分支开关」读我们自己生成的那份清单；官方 resources.json 一个字都不改
        string[] engineRes = new string[] { resources };
        Style.CheckLibs = Get(ini, "check_libs", "on") != "off";
        if (useRes)
        {
            string manPath, manErr;
            if (WriteBranchManifest(resources, out manPath, out manErr))
            {
                engineRes[0] = manPath;
                if (Style.CheckLibs) libProblems = CheckLibraries(manPath, out libSummary);   // 关掉的库不再报缺文件
                else { libSummary = LibSummaryOf(manPath); Say("  检查 : 已跳过字幕库完整性检查（点过「不再提醒」，设置里可重开）"); }
            }
            else
            {
                Say("  [分支] 清单生成失败：" + manErr + "（沿用原 resources.json，四路全开）");
                if (Style.CheckLibs) libProblems = CheckLibraries(resources, out libSummary);
                else libSummary = LibSummaryOf(resources);
            }
        }

        Style.AutoGame = Get(ini, "auto_game", "on") != "off";
        Style.ExitWithGame = Get(ini, "exit_with_game", "on") == "on";
        Style.AutoScale = Get(ini, "auto_scale", "on") != "off";
        Style.LauncherCmd = Get(ini, "launcher_cmd", "");
        string gameProcs = Get(ini, "game_process", "gta6,gtavi,gtav,larp,cnf,foxhound,darner");

        Console.OutputEncoding = new UTF8Encoding(false);
        Say("GtaSub " + Ver + " 启动");
        Say("  引擎 : " + python);
        if (useRes)
        {
            Say("  库   : " + resources + " (" + libSummary + ")");
            if (engineRes[0] != resources)
                Say("  清单 : " + engineRes[0] + "（按分支开关生成；官方 resources.json 没动）");
        }
        else Say("  库   : " + db + " (" + (new FileInfo(db).Length / 1048576) + " MB)");
        Say("  跟随 : " + (Style.AutoGame ? "游戏进程 [" + gameProcs + "]" : "常驻（不跟随游戏）"));
        Say("  分支 : 电台=" + (Style.BrRadio ? "开" : "关")
            + " 路人=" + (Style.BrNpc ? "开" : "关") + " 警用=" + (Style.PoliceOn ? "开" : "关")
            + " 歌词=" + (Style.MusicOn ? "开" : "关"));

        // 库不全：明确告诉缺哪个文件、补哪个包，而不是干等一首歌没字幕
        if (libProblems.Count > 0)
        {
            foreach (var s in libProblems) Say("  [缺] " + s);
            if (hud && MissingLibDialog(libProblems))
            {
                // 点了「不再提醒」：只改这一行，别把整份 ini 重写一遍
                Style.CheckLibs = false;
                SetIniKey(iniPath, "check_libs", "off");
                ini["check_libs"] = "off";
                Say("  检查 : 已选「不再提醒」，以后启动不再检查库完整性（设置里可重开）");
            }
        }

        Loopback loop = null;
        Worker worker = null;
        Hud h = null;
        Hud ph = null;
            Hud xph = null;   // 警用普通字幕条（第三条，可选）
        MusicHud mh = null;

        // 采集 + 引擎按需启停：跟随游戏时游戏起来才启动，游戏关掉就停
        Action startEngine = () =>
        {
            if (worker != null) return;
            var lp = new Loopback();
            string info;
            if (!lp.Start(out info))
            {
                Say("回环采集启动失败: " + info);
                return;
            }
            Say("  采集 : WASAPI 回环 " + info);

            var w = new Worker(python, app, db, cfg, captions, offsetMs, iniPath, useRes ? engineRes[0] : "");
            w.AudioChannels = lp.Channels;
            w.AudioMask = lp.ChannelMask;
            w.OnStatus += s => Say("[引擎] " + s);
            w.OnCaption += (src, tr, until, spk, kind, chans) =>
            {
                string zh = tr ?? "", en = src ?? "";
                string show = captions == "zh" ? (zh.Length > 0 ? zh : en)
                            : captions == "source" ? en
                            : (zh.Length > 0 && en.Length > 0 ? zh + "\n          " + en : (zh.Length > 0 ? zh : en));
                if (show.Trim().Length == 0) return;
                Say(string.Format("[{0:HH:mm:ss.fff}]{1}{2} {3}",
                    DateTime.Now,
                    spk.Length > 0 ? " <" + spk + ">" : "",
                    kind.Length > 0 ? " {" + kind + "}" : "",
                    show));
            };

            var hudRef = h;
            var polRef = ph;
            var xpolRef = xph;
            if (hudRef != null)
            {
                w.OnCaption += (src, tr, until, spk, kind, chans) =>
                {
                    // 多路同时显示：引擎每一路都带着自己的 kind / 文本 / 到期时间，
                    // 这一支就按路分发——警用走牌匾，路人走独立车道，电台走主条，
                    // 歌词只走右侧面板。默认不开，开了才有第二第三条同时挂屏。
                    if (Style.MultiLane && chans != null && chans.Count > 0)
                    {
                        var lane = Hud.NpcLaneHud;
                        int shown = 0;
                        foreach (var c in chans)
                        {
                            string k = (c.Kind ?? "").Length > 0 ? c.Kind : c.Channel;
                            if (!Style.BranchOn(k)) continue;
                            long cu = c.Until > 0 ? c.Until : Worker.NowUs() + 6000000;
                            if (k == "music") continue;
                            if (k == "police")
                            {
                                if (polRef == null || !Style.PoliceOn) continue;
                                string pl = c.Speaker.Length > 0 ? c.Speaker : "警用电台";
                                string cs = c.Source, ct = c.Trans;
                                try { polRef.BeginInvoke((Action)(() => polRef.ShowCaption(cs, ct, cu, pl))); } catch { }
                                if (xpolRef != null && Style.PoliceExtra)
                                    try { xpolRef.BeginInvoke((Action)(() => xpolRef.ShowCaption(cs, ct, cu, pl))); } catch { }
                                shown++;
                                continue;
                            }
                            string cl = (c.Speaker ?? "").Length > 0 ? c.Speaker : KindLabel(k);
                            string s2 = c.Source, t2 = c.Trans;
                            if (k == "npc" && lane != null && lane.Visible)
                            {
                                try { lane.BeginInvoke((Action)(() => lane.ShowCaption(s2, t2, cu, cl))); } catch { }
                                shown++;
                                continue;
                            }
                            // 其余（radio / 未知类型）走主字幕条；同一时刻只留最新一路
                            try { hudRef.BeginInvoke((Action)(() => hudRef.ShowCaption(s2, t2, cu, cl))); } catch { }
                            shown++;
                        }
                        if (shown > 0) return;
                    }
                    // 多路混采时把警情那一路拎出来，单独走警情条，其余照常进主字幕条
                    Worker.ChanCap pol = null, other = null;
                    if (chans != null)
                    {
                        foreach (var c in chans)
                        {
                            string k = (c.Kind ?? "").Length > 0 ? c.Kind : c.Channel;
                            if (k == "police") { if (pol == null) pol = c; }
                            else if (other == null) other = c;
                        }
                        if (pol != null)
                        {
                            string pl = pol.Speaker.Length > 0 ? pol.Speaker : "警用电台";
                            long pu = pol.Until > 0 ? pol.Until : Worker.NowUs() + 6000000;
                            if (polRef != null && Style.PoliceOn)
                            {
                                string ps = pol.Source, pt = pol.Trans;
                                try { polRef.BeginInvoke((Action)(() => polRef.ShowCaption(ps, pt, pu, pl))); } catch { }
                                // 额外那条普通字幕条：同一句再画一遍，跟牌匾同时存在
                                if (xpolRef != null && Style.PoliceExtra)
                                    try { xpolRef.BeginInvoke((Action)(() => xpolRef.ShowCaption(ps, pt, pu, pl))); } catch { }
                            }
                            if (other == null) return;      // 只有警情：主字幕条保持原样
                            src = other.Source; tr = other.Trans; until = other.Until;
                            spk = other.Speaker; kind = (other.Kind ?? "").Length > 0 ? other.Kind : other.Channel;
                        }
                    }
                    if (kind == "police")
                    {
                        if (!Style.BranchOn(kind)) return;
                        if (polRef != null)
                        {
                            string pl2 = (spk ?? "").Length > 0 ? spk : "警用电台";
                            try { polRef.BeginInvoke((Action)(() => polRef.ShowCaption(src, tr, until, pl2))); } catch { }
                            if (xpolRef != null && Style.PoliceExtra)
                                try { xpolRef.BeginInvoke((Action)(() => xpolRef.ShowCaption(src, tr, until, pl2))); } catch { }
                        }
                        return;
                    }
                    // 分支开关：设置里关掉哪一路，这一路就不再进字幕条 / 歌词面板
                    if (!Style.BranchOn(kind)) return;
                    if ((src ?? "").Trim().Length == 0 && (tr ?? "").Trim().Length == 0) return;
                    // 歌词只走右侧歌词面板，永远不进字幕条（面板关掉时也不进）
                    if (kind == "music") return;
                    // mixed = 音乐和人声混在一起：只有认出来跟当前歌词是同一句才丢，否则（DJ 插话、新闻播报）照常出字幕
                    if (kind == "mixed" && MusicHud.SongActive
                        && (MusicHud.IsLyricText(tr) || MusicHud.IsLyricText(src)
                            || MusicHud.LooksLikeLyric(tr) || MusicHud.LooksLikeLyric(src))) return;
                    // 大小写/标点/断句的差异都归一化后再比，兜住零散的歌词行
                    if (MusicHud.IsLyricText(tr) || MusicHud.IsLyricText(src)) return;
                    string label = (spk ?? "").Length > 0 ? spk : KindLabel(kind);
                    try { hudRef.BeginInvoke((Action)(() => hudRef.ShowCaption(src, tr, until, label))); } catch { }
                };
            }
            var musRef = mh;
            if (musRef != null)
            {
                w.OnMusic += d => { try { musRef.BeginInvoke((Action)(() => musRef.SetMusic(d))); } catch { } };
            }
            {
                var pr = Hud.PoliceHud;
                string lastSig = null;
                w.OnPolice += d =>
                {
                    // 记录每次警情快照的字段集合，用来分清是"整卡被清空"还是"字段变少"
                    try
                    {
                        string sig;
                        if (d == null) sig = "(清空)";
                        else
                        {
                            var ks = new List<string>();
                            foreach (var k in d.Keys) ks.Add(k);
                            ks.Sort();
                            string occ = "";
                            var lr = (d.ContainsKey("lastReport") ? d["lastReport"] : null) as Dictionary<string, object>;
                            if (lr != null)
                            {
                                if (lr.ContainsKey("occurrence")) occ = Convert.ToString(lr["occurrence"]);
                                if (lr.ContainsKey("updatedAt")) occ += "@" + Convert.ToString(lr["updatedAt"]);
                            }
                            sig = "案" + occ + " 字段: " + string.Join(",", ks.ToArray());
                        }
                        if (sig != lastSig)
                        {
                            lastSig = sig;
                            Say("[警情] 字段: " + sig);
                            // 完整快照落盘，方便核对到底是上游没给还是我们没画
                            try
                            {
                                string js = d == null ? "null"
                                    : new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(d);
                                if (js.Length > 4000) js = js.Substring(0, 4000) + "...(截断)";
                                System.IO.File.AppendAllText(@"E:\xl\GtaSub\police-dump.log",
                                    "==== " + DateTime.Now.ToString("HH:mm:ss") + " " + sig + "\r\n" + js + "\r\n");
                            }
                            catch { }
                        }
                    }
                    catch { }
                    try { if (pr != null) pr.BeginInvoke((Action)(() => pr.SetPolice(d))); } catch { }
                };
            }

            if (!w.Start()) { Say("worker 启动失败"); lp.Dispose(); return; }
            loop = lp; worker = w;
            var pump = new Thread(() => w.Pump(lp.Queue)) { IsBackground = true, Name = "pump" };
            pump.Start();

            if (Worker.DebugRaw)
            {
                var stats = new Thread(() =>
                {
                    long pc = 0, pe = 0;
                    while (true)
                    {
                        Thread.Sleep(2000);
                        if (loop == null) return;
                        long c = loop.CapturedFrames, e = loop.EmittedSamples;
                        Say(string.Format("[stat] 2s 内 采集 {0:F2}s / 重采样 {1:F2}s", (c - pc) / 48000.0, (e - pe) / 16000.0));
                        pc = c; pe = e;
                    }
                }) { IsBackground = true };
                stats.Start();
            }
            else
            {
                // 静音看门狗：15 秒没有任何声音就提示（常见于默认输出设备被切走）
                var watch = new Thread(() =>
                {
                    var lp2 = lp;
                    long last = lp2.CapturedFrames;
                    int silent = 0;
                    while (true)
                    {
                        Thread.Sleep(5000);
                        if (loop != lp2) return;
                        long now = lp2.CapturedFrames;
                        if (now == last) silent += 5; else silent = 0;
                        last = now;
                        if (silent == 15) Say("[提示] 15 秒没有采到任何声音：确认游戏在播放、默认输出设备没被切走。");
                    }
                }) { IsBackground = true };
                watch.Start();
            }
        };

        Action stopEngine = () =>
        {
            try { if (worker != null) worker.Stop(); } catch { }
            try { if (loop != null) loop.Dispose(); } catch { }
            worker = null; loop = null;
            Say("  采集已停止（等待游戏再次启动）");
        };

        // 设置面板「应用到引擎」：重写清单然后重启 worker（引擎只在启动时读清单）
        ApplyBranches = () =>
        {
            // 点完没反馈最容易被当成“没反应”：每一步都在屏幕上回一句
            Action<string> tell = msg =>
            {
                Say("  [分支] " + msg);
                try { var c = Hud.Current; if (c != null) c.ShowCaption("", msg, Worker.NowUs() + 3000000); } catch { }
            };
            if (!useRes)
            {
                tell("引擎目录没就绪（缺 resources.json），分支清单没写；字幕照旧，先确认 GameSub 放对了");
                return;
            }
            try
            {
                string mp, me;
                if (!WriteBranchManifest(resources, out mp, out me))
                {
                    tell("清单写入失败：" + me);
                    return;
                }
                engineRes[0] = mp;
                if (worker != null)
                {
                    stopEngine();
                    startEngine();
                    tell("分支已应用，引擎已重启");
                }
                else tell("分支已保存，引擎没在跑，下次启动游戏时按新清单加载");
            }
            catch (Exception ex) { tell("应用失败：" + ex.Message); }
        };

        if (hud)
        {
            Win32.FreeConsole();
            h = new Hud(fontSize, pos);
            ph = new Hud(fontSize, pos, true);
            xph = new Hud(fontSize, pos, 2);
            // 多路同时显示：路人/电话单独一条车道（默认不开，按 ini 决定建不建）
            if (Style.MultiLane) { var lane0 = new Hud(fontSize, pos, 3); lane0.LaneKind = "npc"; }
            mh = new MusicHud();
            MusicHud.Current = mh;
            if (!Style.CaptionsOn) { try { h.SetVisible(false); ph.SetVisible(false); xph.SetVisible(false); } catch { } }
            if (!Style.PoliceOn) { try { ph.SetVisible(false); } catch { }
                try { xph.SetVisible(false); } catch { } }
            if (!Style.PoliceExtra) { try { xph.SetVisible(false); } catch { } }
            // 游戏不在时把 HUD 整块收起来（透明窗口不发光也不拦鼠标，但没必要留着）
            Action hideHud = () =>
            {
                try { if (h == null || !h.PreviewForce) h.SetVisible(false); } catch { }
                try { if (ph == null || !ph.PreviewForce) ph.SetVisible(false); } catch { }
                try { if (xph == null || !xph.PreviewForce) xph.SetVisible(false); } catch { }
                try { if (Hud.NpcLaneHud != null) Hud.NpcLaneHud.SetVisible(false); } catch { }
                try { mh.PanelVisible = false; } catch { }
            };
            Action showHud = () =>
            {
                try { h.SetVisible(Style.CaptionsOn || h.PreviewForce); } catch { }
                try { ph.SetVisible(Style.CaptionsOn && (Style.PoliceOn || ph.PreviewForce)); } catch { }
                try { xph.SetVisible(Style.CaptionsOn && ((Style.PoliceOn && Style.PoliceExtra) || xph.PreviewForce)); } catch { }
                try { if (Hud.NpcLaneHud != null) Hud.NpcLaneHud.SetVisible(Style.CaptionsOn && Style.MultiLane); } catch { }
                try { mh.PanelVisible = Style.MusicOn; } catch { }
            };
            var settings = new SettingsForm();
            Action showSettings = () =>
            {
                try
                {
                    Hud.Log("show settings (visible=" + settings.Visible + ")");
                    settings.SyncFromStyle();
                    if (!settings.Visible) settings.Show();
                    // 每次都重新居中，避免被 SW_RESTORE 挪到边上
                    var scr = Screen.PrimaryScreen.Bounds;
                    settings.Location = new Point((scr.Width - settings.Width) / 2, (scr.Height - settings.Height) / 2);
                    settings.Activate();
                    Win32.SetForegroundWindow(settings.Handle);
                    Win32.SetWindowPos(settings.Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0,
                        Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_SHOWWINDOW);
                    Hud.Log("settings shown bounds=" + settings.Bounds);
                }
                catch (Exception ex) { Hud.Log("show settings failed: " + ex.Message); }
            };
            // Shift+F8 是开关：开着就收起来，收起再按才弹出来
            Action toggleSettings = () =>
            {
                try
                {
                    if (settings.Visible)
                    {
                        Hud.Log("hide settings (toggle)");
                        Hud.PreviewOff();
                        settings.Hide();
                        return;
                    }
                }
                catch { }
                showSettings();
            };
            if (openSettingsOnStart)
            {
                var tOpen = new System.Windows.Forms.Timer { Interval = 600 };
                tOpen.Tick += (s2, e) =>
                {
                    tOpen.Stop();
                    showSettings();
                    if (posTest != null) settings.OpenPosForTest(posTest);
                    if (posOffTest)
                    {
                        var tOff = new System.Windows.Forms.Timer { Interval = 3000 };
                        tOff.Tick += (s4, e4) => { tOff.Stop(); settings.ClosePosForTest(); };
                        tOff.Start();
                    }
                    if (polAdjTest)
                    {
                        var tAdj = new System.Windows.Forms.Timer { Interval = 800 };
                        tAdj.Tick += (s3, e3) => { tAdj.Stop(); settings.OpenPoliceAdjustForTest(); };
                        tAdj.Start();
                    }
                };
                tOpen.Start();
            }
            Style.Changed += () =>
            {
                try
                {
                    if (h != null) { h.SetVisible(Style.CaptionsOn || h.PreviewForce); h.ApplyStyle(); }
                    if (ph != null) { ph.SetVisible(Style.CaptionsOn && (Style.PoliceOn || ph.PreviewForce)); ph.ApplyStyle(); }
                    if (xph != null) { xph.SetVisible(Style.CaptionsOn && ((Style.PoliceOn && Style.PoliceExtra) || xph.PreviewForce)); xph.ApplyStyle(); }
                    // 多路显示中途打开：这条车道之前没建，这时候补一条
                    if (Style.MultiLane && Hud.NpcLaneHud == null)
                    {
                        var laneN = new Hud(fontSize, pos, 3);
                        laneN.LaneKind = "npc";
                    }
                    if (Hud.NpcLaneHud != null)
                    {
                        Hud.NpcLaneHud.SetVisible(Style.CaptionsOn && Style.MultiLane);
                        Hud.NpcLaneHud.ApplyStyle();
                    }
                    if (mh != null) mh.ApplyStyle();
                    if (!Style.AutoGame) { try { showHud(); } catch { } }   // 切到常驻时把 HUD 放出来
                    SaveIni(iniPath, ini);
                }
                catch (Exception ex) { Say("设置应用失败: " + ex.Message); }
            };
            // 换分辨率 / 改缩放 / 拔插显示器：重算一次尺寸，字号和行高跟着走
            try
            {
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (s2, e2) =>
                {
                    try
                    {
                        Hud.Log("display changed -> reapply scale " + Style.K().ToString("F2"));
                        if (h != null) h.ApplyStyle();
                        if (ph != null) ph.ApplyStyle();
                        if (xph != null) xph.ApplyStyle();
                        if (Hud.NpcLaneHud != null) Hud.NpcLaneHud.ApplyStyle();
                        if (mh != null) mh.ApplyStyle();
                    }
                    catch { }
                };
            }
            catch (Exception ex) { Hud.Log("display hook failed: " + ex.Message); }

            Hud.OpenSettings += () =>
            {
                toggleSettings();
            };
            Hud.ToggleMusic += () =>
            {
                Style.MusicOn = !Style.MusicOn;
                Style.Raise();
                try { settings.SyncFromStyle(); } catch { }
                Say("歌词显示: " + (Style.MusicOn ? "开" : "关"));
            };
            Hud.ToggleMusicEn += () =>
            {
                Style.MusicEn = !Style.MusicEn;
                Style.Raise();
                try { settings.SyncFromStyle(); } catch { }
                Say("歌词英文原句: " + (Style.MusicEn ? "开" : "关"));
            };
            Hud.ToggleCaptions += () =>
            {
                Style.CaptionsOn = !Style.CaptionsOn;
                Style.Raise();
                try { settings.SyncFromStyle(); } catch { }
                Say("字幕显示: " + (Style.CaptionsOn ? "开" : "关"));
            };
            Hud.ToggleFollow += () =>
            {
                Style.AutoGame = !Style.AutoGame;
                Style.Raise();
                try { settings.SyncAutoGame(); } catch { }
                Say("跟随游戏: " + (Style.AutoGame ? "开" : "关（常驻）"));
                if (!Style.AutoGame) showHud();   // 切常驻：立刻把 HUD 放出来
                try { h.ShowCaption("", "跟随游戏：" + (Style.AutoGame ? "开" : "关"), Worker.NowUs() + 2500000); } catch { }
            };
            var timer = new System.Windows.Forms.Timer { Interval = 100 };
            timer.Tick += (s, e) => { h.Tick(); if (ph != null) ph.Tick(); if (xph != null) xph.Tick(); if (Hud.NpcLaneHud != null) Hud.NpcLaneHud.Tick(); };
            timer.Start();
            if (dump) Hud.DumpNext = true;
            if (previewTest)
            {
                var tp = new System.Windows.Forms.Timer { Interval = 1200 };
                tp.Tick += (s2, e2) =>
                {
                    tp.Stop();
                    Hud.DumpNext = true;
                    Hud.DumpNextPolice = true;
                    Hud.DumpNextLane = true;
                    Hud.PreviewAdjust(true, true);
                    Hud.PreviewMusic(true);
                    DumpMusicSoon(mh);
                };
                tp.Start();
            }
            if (musicTest)
            {
                // 模拟引擎真实发出的 music 事件（JSON 数组 → ArrayList），验证歌词能解出来
                long until = Worker.NowUs() + 3600000000L;
                string json = "{\"event\":\"music\",\"music\":{\"title\":\"If You Love Somebody Set Them Free\","
                    + "\"artist\":\"STING\",\"audio_id\":\"test\",\"instrumental\":false,\"current_index\":11,"
                    + "\"position_seconds\":46.2,\"playout_us\":0,\"valid_until_us\":" + until + ","
                    + "\"cues\":[{\"index\":10,\"start_seconds\":40.0,\"end_seconds\":44.0,"
                    + "\"original\":\"If you love somebody\",\"translation\":\"若你爱一个人\"},"
                    + "{\"index\":11,\"start_seconds\":44.0,\"end_seconds\":48.0,"
                    + "\"original\":\"Set them free\",\"translation\":\"就让他自由\"},"
                    + "{\"index\":12,\"start_seconds\":48.0,\"end_seconds\":52.0,"
                    + "\"original\":\"If it's a mirror, it will reflect\",\"translation\":\"若是镜子，自会映照\"}]}}";
                var ser = new JavaScriptSerializer();
                var pobj = ser.Deserialize<Dictionary<string, object>>(json);
                object mo;
                if (pobj.TryGetValue("music", out mo))
                {
                    var md = mo as Dictionary<string, object>;
                    mh.SetMusic(md);
                    var info = MusicInfo.From(md);
                    Hud.Log("musictest cues=" + (info == null ? 0 : info.Cues.Count)
                        + " cur=" + (info == null ? -1 : info.CurrentIndex)
                        + " lyricHit=" + MusicHud.IsLyricText("就让他自由")
                        + " radioMiss=" + MusicHud.IsLyricText("嘿，罪恶城"));
                    Hud.DumpNext = true;
                    h.ShowCaption("Hey, what's up Vice City? This is Omar Apollo, and you're tuned in to Worldwide FM.",
                                  "嘿，罪恶城，都好吗？我是 Omar Apollo，你正在收听全球FM。", Worker.NowUs() + 9000000, "电台");
                    DumpMusicSoon(mh);
                }
            }
            if (demo)
            {
                var t2 = new System.Windows.Forms.Timer { Interval = 10000 };
                t2.Tick += (s, e) => h.ShowCaption(
                    "Hey, what's up Vice City? This is Omar Apollo, and you're tuned in to Worldwide FM.",
                    "嘿，罪恶城，都好吗？我是 Omar Apollo，你正在收听全球FM。", Worker.NowUs() + 9000000, "电台");
                t2.Start();
                h.ShowCaption("Hey, what's up Vice City? This is Omar Apollo, and you're tuned in to Worldwide FM.",
                              "嘿，罪恶城，都好吗？我是 Omar Apollo，你正在收听全球FM。", Worker.NowUs() + 9000000, "电台");
                var t4 = new System.Windows.Forms.Timer { Interval = 1200 };
                t4.Tick += (s, e) =>
                {
                    t4.Stop();
                    Hud.DumpNext = true;
                    h.ShowCaption("Hey, what's up Vice City? This is Omar Apollo, and you're tuned in to Worldwide FM.",
                                  "嘿，罪恶城，都好吗？我是 Omar Apollo，你正在收听全球FM。", Worker.NowUs() + 9000000, "电台");
                };
                t4.Start();
                int di = 1;
                var t3 = new System.Windows.Forms.Timer { Interval = 4000 };
                t3.Tick += (s, e) => { mh.SetMusic(DemoMusic(di)); di = (di + 1) % 5; DumpMusicSoon(mh); };
                t3.Start();
                mh.SetMusic(DemoMusic(1));
                DumpMusicSoon(mh);
            }

            if (policeTest)
            {
                // 警用字幕自测：牌匾落 police-dump.png，额外普通条落 police-extra.png
                xph.SetVisible(true);
                xph.ShowCaption("Suspect vehicle heading north on Bayside Avenue. All nearby units set up a roadblock.",
                                "各单位注意，嫌疑车辆正沿滨海大道向北逃窜，请就近单位设卡拦截。",
                                Worker.NowUs() + 60000000, "调度中心");
                xph.ApplyStyle();
                Hud.DumpNextPolice = true;
                xph.ShowCaption("Suspect vehicle heading north on Bayside Avenue. All nearby units set up a roadblock!",
                                "各单位注意，嫌疑车辆正沿滨海大道向北逃窜，请就近单位设卡拦截！",
                                Worker.NowUs() + 60000000, "调度中心");

                ph.ShowCaption("Suspect vehicle heading north on Bayside Avenue. All nearby units set up a roadblock.",
                               "各单位注意，嫌疑车辆正沿滨海大道向北逃窜，请就近单位设卡拦截。",
                               Worker.NowUs() + 60000000, "调度中心");
                ph.ApplyStyle();
                // 自测也把状态卡带上（含路障 / 直升机 / 特警 三枚支援 chip），
                // 不然 dump 出来只有一条字幕，看不出卡片整体长什么样
                ph.EnterDemoStatus();
                Hud.DumpNextPolice = true;
                ph.ShowCaption("Suspect vehicle heading north on Bayside Avenue. All nearby units set up a roadblock!",
                               "各单位注意，嫌疑车辆正沿滨海大道向北逃窜，请就近单位设卡拦截！",
                               Worker.NowUs() + 60000000, "调度中心");
            }

            if (laneTest)
            {
                // 多路车道自测：主条放电台，另一条放路人，两条同时挂屏看堆叠
                var laneT = Hud.NpcLaneHud;
                if (laneT == null) { laneT = new Hud(fontSize, pos, 3); laneT.LaneKind = "npc"; }
                laneT.SetVisible(true);
                laneT.ShowCaption("Man, this city gets weirder every day. Did you see that guy?",
                                  "老兄，这城市一天比一天离谱。你看见那家伙了吗？",
                                  Worker.NowUs() + 60000000, "路人");
                laneT.ApplyStyle();
                h.ShowCaption("Hey, what's up Vice City? This is Omar Apollo, and you're tuned in to Worldwide FM.",
                              "嘿，罪恶城，都好吗？我是 Omar Apollo，你正在收听全球FM。",
                              Worker.NowUs() + 60000000, "电台");
                // 落一张车道图，再触发一次重绘把主条的 dump 也拿到
                Hud.DumpLaneName = "npc";
                Hud.DumpNextLane = true;
                laneT.ShowCaption("Man, this city gets weirder every day. Did you see that guy? ",
                                  "老兄，这城市一天比一天离谱。你看见那家伙了吗？",
                                  Worker.NowUs() + 60000000, "路人");
                Hud.DumpNext = true;
                h.ShowCaption("Hey, what's up Vice City? This is Omar Apollo, and you're tuned in to Worldwide FM. ",
                              "嘿，罪恶城，都好吗？我是 Omar Apollo，你正在收听全球FM。",
                              Worker.NowUs() + 60000000, "电台");
                // 警用牌匾 + 警用普通条一起挂上，验证四条同屏时车道会自动往上让
                Style.PoliceExtra = true;
                xph.SetVisible(true);
                xph.ShowCaption("Suspect vehicle heading north on Bayside Avenue. All nearby units set up a roadblock.",
                                "各单位注意，嫌疑车辆正沿滨海大道向北逃窜，请就近单位设卡拦截。",
                                Worker.NowUs() + 60000000, "调度中心");
                ph.ShowCaption("Suspect vehicle heading north on Bayside Avenue. All nearby units set up a roadblock.",
                               "各单位注意，嫌疑车辆正沿滨海大道向北逃窜，请就近单位设卡拦截。",
                               Worker.NowUs() + 60000000, "调度中心");
                ph.ApplyStyle();
                ph.ShowCaption("Suspect vehicle heading north on Bayside Avenue. All nearby units set up a roadblock!",
                               "各单位注意，嫌疑车辆正沿滨海大道向北逃窜，请就近单位设卡拦截！",
                               Worker.NowUs() + 60000000, "调度中心");
            }

            bool demoMode = demo || policeTest || laneTest || previewTest;
            bool seenGame = false;
            int absentSec = 0;
            long lastTryUs = 0;
            bool failHinted = false;

            var watch = new System.Windows.Forms.Timer { Interval = 2000 };
            watch.Tick += (s, e) =>
            {
                if (demoMode || !Style.AutoGame)
                {
                    if (worker == null && !policeTest && !laneTest && !previewTest) startEngine();   // poltest 只画样例，不起引擎
                    return;
                }

                bool running = GameRunning(gameProcs);
                if (running) { seenGame = true; absentSec = 0; }
                else if (seenGame) absentSec += 2;

                if (running && worker == null)
                {
                    // 启动失败（比如引擎路径不对）别每 2 秒重试，等 15 秒再来
                    if (Worker.NowUs() - lastTryUs < 15000000L) return;
                    lastTryUs = Worker.NowUs();
                    Hud.Log("game detected -> start engine");
                    showHud();
                    startEngine();
                    if (worker != null)
                        try { h.ShowCaption("", "GtaSub · 已连接游戏音频，等待电台信号", Worker.NowUs() + 5000000); } catch { }
                    else if (!failHinted)
                    {
                        failHinted = true;
                        try { h.ShowCaption("", "GtaSub · 采集或引擎启动失败，请检查设置里的路径", Worker.NowUs() + 8000000); } catch { }
                    }
                }
                else if (!running && worker != null && absentSec >= 6)
                {
                    Hud.Log("game gone -> stop engine");
                    stopEngine();
                    try { h.ShowCaption("", "", 0); } catch { }
                    try { mh.SetMusic(null); } catch { }
                    hideHud();
                }

                if (!running && seenGame && absentSec >= 10 && Style.ExitWithGame)
                {
                    Say("游戏已退出，GtaSub 随之退出");
                    watch.Stop();
                    Application.Exit();
                }
            };

            // 启动时先判断一次，游戏没开就先待命（不显示任何字幕条）
            bool gameUp = GameRunning(gameProcs);
            if (demoMode || !Style.AutoGame || gameUp)
            {
                if (gameUp) seenGame = true;
                if (!demoMode && gameUp) showHud();
                startEngine();
                if (!demoMode && gameUp)
                    h.ShowCaption("", "GtaSub · 等待电台信号", Worker.NowUs() + 4000000);
            }
            else
            {
                Hud.Log("waiting for game process: " + gameProcs);
                hideHud();
            }
            watch.Start();

            Application.Run(h);
        }
        else
        {
            startEngine();
            if (worker == null) return 3;
            Say("运行中…… 电台开始播报后应出现中文字幕。Ctrl+C 退出。");
            var done = new ManualResetEvent(false);
            Console.CancelKeyPress += (s, e) => { e.Cancel = true; done.Set(); };
            done.WaitOne();
        }

        stopEngine();
        return 0;
    }

    static bool IsGameSub(string p)
    {
        try
        {
            return File.Exists(Path.Combine(p, "runtime", "python.exe")) &&
                   (File.Exists(Path.Combine(p, "resources.json")) || Directory.Exists(Path.Combine(p, "app", "gamesub")));
        }
        catch { return false; }
    }

    // 在程序目录及其上一级里找 GameSub（最多下钻 3 层），找不到再看各盘的 Veyra 默认位置
    // 每个库对应的官方下载包名，用来在缺文件时直接说清楚该补哪个
    static string PackOf(string id)
    {
        switch ((id ?? "").ToLowerInvariant())
        {
            case "radio": return "LocalizationPlus-Database-Radio";
            case "music": return "LocalizationPlus-Database-Music";
            case "npc": return "LocalizationPlus-Database-NPC";
            case "police": return "LocalizationPlus-Database-Police";
            case "police_unified": return "LocalizationPlus-Database-Police";
            default: return null;
        }
    }

    // 把资源条目里所有像文件路径的字符串（xxx.sqlite / xxx.npy / xxx.json）收集出来
    static void CollectPaths(object node, List<string> paths)
    {
        var d = node as System.Collections.IDictionary;
        if (d != null)
        {
            foreach (System.Collections.DictionaryEntry kv in d) CollectPaths(kv.Value, paths);
            return;
        }
        var arr = node as System.Collections.IEnumerable;
        if (arr != null && !(node is string))
        {
            foreach (var it in arr) CollectPaths(it, paths);
            return;
        }
        string s = node as string;
        if (s == null || s.Length < 5 || s.Contains("://")) return;
        if (s.EndsWith(".sqlite", StringComparison.OrdinalIgnoreCase) ||
            s.EndsWith(".npy", StringComparison.OrdinalIgnoreCase) ||
            s.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && s.IndexOf('/') > 0)
            paths.Add(s);
    }

    // 检查 resources.json 里启用的库，文件是否齐；返回问题列表，summary 给日志用
    static List<string> CheckLibraries(string resJson, out string summary)
    {
        var problems = new List<string>();
        summary = "";
        try
        {
            string text = File.ReadAllText(resJson, Encoding.UTF8);
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var doc = ser.DeserializeObject(text) as System.Collections.IDictionary;
            if (doc == null || !doc.Contains("resources"))
            {
                problems.Add("resources.json 里没有 resources 列表（文件可能损坏或被改坏）");
                return problems;
            }
            var arr = doc["resources"] as System.Collections.IEnumerable;
            if (arr == null || arr is string)
            {
                problems.Add("resources.json 的 resources 不是列表（文件可能损坏或被改坏）");
                return problems;
            }
            string root = Path.GetDirectoryName(Path.GetFullPath(resJson));
            var names = new List<string>();
            foreach (var item in arr)
            {
                var d = item as System.Collections.IDictionary;
                if (d == null) continue;
                string id = d.Contains("id") ? Convert.ToString(d["id"], CultureInfo.InvariantCulture) : "?";
                bool enabled = true;
                if (d.Contains("enabled") && d["enabled"] is bool) enabled = (bool)d["enabled"];
                if (!enabled) { names.Add(id + "·关"); continue; }
                names.Add(id);

                var paths = new List<string>();
                CollectPaths(d, paths);
                var miss = new List<string>();
                foreach (var p in paths)
                {
                    string full = Path.IsPathRooted(p) ? p : Path.Combine(root, p.Replace('/', '\\'));
                    if (!File.Exists(full)) miss.Add(p.Replace('/', '\\'));
                }
                if (miss.Count > 0)
                {
                    var sb = new StringBuilder();
                    string pk = PackOf(id);
                    sb.Append("  ").Append(id).Append(" 库缺 ").Append(miss.Count).Append(" 个文件");
                    if (pk != null) sb.Append("（补 ").Append(pk).Append("-*.zip）");
                    sb.Append("：\n");
                    int cnt = Math.Min(3, miss.Count);
                    for (int i = 0; i < cnt; i++) sb.Append("      ").Append(miss[i]).Append("\n");
                    if (miss.Count > 3) sb.Append("      等共 ").Append(miss.Count).Append(" 个\n");
                    problems.Add(sb.ToString().TrimEnd('\n'));
                }
            }
            summary = string.Join(" + ", names.ToArray());
            if (names.Count == 0) problems.Add("resources.json 里一条库都没启用");
            if (!Directory.Exists(Path.Combine(root, "libs")))
                problems.Add("  GameSub\\libs 没了（numpy / scipy 这些运行库），引擎起不来 —— GameSub 没拷全");
        }
        catch (Exception ex)
        {
            problems.Add("resources.json 读取失败：" + ex.Message);
        }
        return problems;
    }

    static string DetectGameSub(string baseDir)
    {
        var seeds = new List<string>();
        try
        {
            string here = Path.GetFullPath(baseDir).TrimEnd('\\');
            seeds.Add(here);
            var up = Path.GetDirectoryName(here);
            if (!string.IsNullOrEmpty(up)) seeds.Add(up);
        }
        catch { }
        foreach (var sd in seeds)
        {
            string hit = ScanGameSub(sd, 3);
            if (hit != null) return hit;
        }
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                if (d.DriveType != DriveType.Fixed) continue;
                string p = Path.Combine(d.RootDirectory.FullName, "Veyra-2.2.4", "GameSub");
                if (IsGameSub(p)) return p;
            }
        }
        catch { }
        return null;
    }

    static string ScanGameSub(string root, int depth)
    {
        try
        {
            var level = new List<string> { root };
            for (int i = 0; i <= depth && level.Count > 0; i++)
            {
                var next = new List<string>();
                foreach (var d in level)
                {
                    if (IsGameSub(d)) return d;
                    try
                    {
                        foreach (var sub in Directory.GetDirectories(d)) next.Add(sub);
                    }
                    catch { }
                }
                level = next;
            }
        }
        catch { }
        return null;
    }

    static bool GameRunning(string list)
    {
        var names = new List<string>();
        foreach (var raw in (list ?? "").Split(','))
        {
            var t = raw.Trim();
            if (t.Length > 0) names.Add(t);
        }
        if (names.Count == 0) return false;
        Process[] all;
        try { all = Process.GetProcesses(); } catch { return false; }
        foreach (var p in all)
        {
            try
            {
                string n = p.ProcessName;
                foreach (var cand in names)
                {
                    if (n.IndexOf(cand, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        cand.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0 && n.Length >= 4)
                        return true;
                }
                string title = p.MainWindowTitle;
                if (!string.IsNullOrEmpty(title) &&
                    (title.IndexOf("GTA VI", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     title.IndexOf("Grand Theft Auto VI", StringComparison.OrdinalIgnoreCase) >= 0))
                    return true;
            }
            catch { }
            finally { try { p.Dispose(); } catch { } }
        }
        return false;
    }
}

