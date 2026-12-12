// GtaSub - 原生 PC 游戏字幕器（WASAPI 回环 -> GameSub 指纹引擎 -> 置顶 HUD）

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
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
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_SHOWWINDOW = 0x0040;
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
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
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_ALT = 0x0001;

    // 低级鼠标钩子：RegisterHotKey 只认键盘，鼠标侧键只能这么接
    public const int WH_MOUSE_LL = 14;
    public const int WH_KEYBOARD_LL = 13;
    public const int WM_KEYDOWN = 0x0100;
    public const int WM_KEYUP = 0x0101;
    public const int WM_SYSKEYDOWN = 0x0104;
    public const int WM_SYSKEYUP = 0x0105;
    public const int WM_MBUTTONDOWN = 0x0207;
    public const int WM_MBUTTONUP = 0x0208;
    public const int WM_XBUTTONUP = 0x020C;
    public const int WM_XBUTTONDOWN = 0x020B;
    public const int WM_RBUTTONDOWN = 0x0204;
    public const int WM_RBUTTONUP = 0x0205;
    [StructLayout(LayoutKind.Sequential)]
    public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData; public uint flags; public uint time; public IntPtr dwExtraInfo; }
    public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)]
    public struct KBDLLHOOKSTRUCT { public uint vkCode; public uint scanCode; public uint flags; public uint time; public IntPtr dwExtraInfo; }
    public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")]
    public static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")]
    public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
    public static extern IntPtr GetModuleHandle(string lpModuleName);
    public const uint MOD_NOREPEAT = 0x4000;
}

// ---------------- WASAPI 回环采集 ----------------

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
class MMDeviceEnumeratorComObject { }

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceCollection
{
    int GetCount(out int count);
    int Item(int index, out IMMDevice device);
}

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator
{
    int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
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

[ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioMeterInformation
{
    int GetPeakValue(out float peak);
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
    bool downmix;                       // 采集到多声道时由本机先混成单声道
    float[] dmW;                        // 各声道的混音权重（已归一化）
    Thread thread;
    volatile bool running;
    List<float> pending = new List<float>(65536);
    double phase;
    public long CapturedFrames;
    public long EmittedSamples;
    public string DevName = "";         // 正在采的端点名字
    public string FmtDesc = "";         // "8 ch, 48000 Hz, 32 bit"
    public float Peak;                  // 最近一个包的峰值（0..1），用来判断到底有没有声音
    public long LastLoudUs;             // 最近一次"听到声音"的时刻（Worker.NowUs 时间轴）
    public volatile bool SwitchBusy;
    IAudioMeterInformation meter;       // 端点电平表：和回环峰值对照，能看出"在放音但抓不到"

    // 端点当前电平（0..1）。开了空间音效（杜比/Atmos）时，这里可能明显有值而回环是静音
    public float MeterPeak()
    {
        try
        {
            float p;
            return meter != null && meter.GetPeakValue(out p) == 0 ? p : 0f;
        }
        catch { return 0f; }
    }

    public bool Start(out string info)
    {
        info = null;
        try
        {
            var en = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
            IMMDevice dev;
            int hr = en.GetDefaultAudioEndpoint(0, 1, out dev);
            if (hr != 0) { info = "GetDefaultAudioEndpoint 0x" + hr.ToString("X8"); return false; }
            return Open(dev, out info);
        }
        catch (Exception ex)
        {
            info = ex.Message;
            return false;
        }
    }

    // 换端点但保留队列/时间轴：worker 靠 GAP 重新对齐，不用重启子进程
    public bool SwitchTo(IMMDevice dev, out string info)
    {
        info = null;
        running = false;
        try { if (thread != null) thread.Join(800); } catch { }
        try { if (client != null) client.Stop(); } catch { }
        client = null; capture = null;
        pending.Clear(); phase = 0;
        Queue.Clear();
        System.Threading.Interlocked.Increment(ref Queue.DropFlag);
        return Open(dev, out info);
    }

    public bool Open(IMMDevice dev, out string info)
    {
        info = null;
        try
        {
            Guid iid = new Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
            object o;
            int hr = dev.Activate(ref iid, 1, IntPtr.Zero, out o);
            if (hr != 0) { info = "Activate 0x" + hr.ToString("X8"); return false; }
            client = (IAudioClient)o;

            IntPtr pfmt;
            hr = client.GetMixFormat(out pfmt);
            if (hr != 0) { info = "GetMixFormat 0x" + hr.ToString("X8"); return false; }
            var fmt = (WAVEFORMATEX)Marshal.PtrToStructure(pfmt, typeof(WAVEFORMATEX));
            channels = fmt.nChannels; srcRate = (int)fmt.nSamplesPerSec;
            // 多声道（7.1 / 杜比空间音效）不再原样交给 worker：引擎那边下混时只认中置+左右，
            // 环绕、高度、低音全是 0 权重，而杜比增强会把对白做成对象音散到左右+环绕+高度上，
            // 于是识别端基本拿不到人声（表现就是"识别不了音频"）。这里自己按全通道权重混成
            // 一路单声道，再送出去：环绕/高度照样参与，视图也从最多 9 个降到 1 个。
            downmix = Style.Downmix && channels > 2;
            if (downmix)
            {
                outCh = 1;
                ChannelMask = 4;
                dmW = DownmixWeights(channels);
            }
            else
            {
                outCh = channels;
                ChannelMask = ReadChannelMask(pfmt, fmt, outCh);
            }
            Channels = outCh;
            Queue.Channels = outCh;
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

            // 端点电平表：和回环峰值对照用
            meter = null;
            try
            {
                Guid iidMeter = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
                object om;
                if (dev.Activate(ref iidMeter, 1, IntPtr.Zero, out om) == 0) meter = om as IAudioMeterInformation;
            }
            catch { meter = null; }

            hr = client.Start();
            if (hr != 0) { info = "Start 0x" + hr.ToString("X8"); return false; }

            running = true;
            thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "wasapi-loopback" };
            thread.Start();
            DevName = DeviceName(dev);
            FmtDesc = string.Format("{0} ch, {1} Hz, {2} bit", channels, srcRate, fmt.wBitsPerSample);
            LastLoudUs = Worker.NowUs();
            info = string.Format("{0} ch, {1} Hz, {2} bit{3}{4}", channels, srcRate, fmt.wBitsPerSample,
                                 srcRate > OutRate + 1000 ? "，抗混叠 6.8k" : "",
                                 downmix ? "，已按声道能量自适应下混成单声道" : "");
            return true;
        }
        catch (Exception ex)
        {
            info = ex.Message;
            return false;
        }
    }

    // 多声道下混权重：中置为主，左右次之，侧环绕/后环绕也留一份能量
    // （杜比/空间音效会把对白做成对象音散到这些声道上），低音声道不含人声给 0。
    // 最后归一化，保证单路对白不会被压低太多。
    static float[] DownmixWeights(int ch)
    {
        float[] base6 = { .18f, .18f, .42f, .02f, .11f, .11f };              // L R C LFE BL BR
        float[] base8 = { .17f, .17f, .40f, .02f, .03f, .03f, .10f, .10f };  // L R C LFE BL BR SL SR
        float[] s = ch == 6 ? base6 : (ch == 8 ? base8 : null);
        var w = new float[ch];
        float sum = 0f;
        for (int c = 0; c < ch; c++) { w[c] = s != null ? s[c] : 1f / ch; sum += w[c]; }
        if (sum > 0.0001f) for (int c = 0; c < ch; c++) w[c] /= sum;
        return w;
    }

    // ---------------- 端点枚举 / 名字 / 找有声音的设备 ----------------

    // 端点 ID 形如 {0.0.0.00000000}.{guid}，注册表里的友好名也在这个 guid 下
    public static string DeviceName(IMMDevice dev)
    {
        try
        {
            string id;
            if (dev == null || dev.GetId(out id) != 0 || string.IsNullOrEmpty(id)) return "";
            int i = id.LastIndexOf('{');
            string g = i >= 0 ? id.Substring(i) : id;
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                       @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + g + @"\Properties"))
            {
                if (k == null) return g;
                object v = k.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6");
                return (v as string) ?? g;
            }
        }
        catch { return ""; }
    }

    public static List<IMMDevice> ActiveDevices()
    {
        var list = new List<IMMDevice>();
        try
        {
            var en = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
            IMMDeviceCollection col;
            if (en.EnumAudioEndpoints(0, 1, out col) != 0 || col == null) return list;  // 1 = 活动设备
            int n;
            if (col.GetCount(out n) != 0) return list;
            for (int i = 0; i < n; i++)
            {
                IMMDevice d;
                if (col.Item(i, out d) == 0 && d != null) list.Add(d);
            }
        }
        catch { }
        return list;
    }

    // 在其它活动输出设备上各听约 1 秒，挑一个真的有声音的
    // （默认设备被切到没出声的 HDMI、或者声音从另一台设备出来时，用它兜底）
    public static IMMDevice FindLoudDevice(IMMDevice skip, out string note)
    {
        note = "";
        string skipId = null;
        try { if (skip != null) skip.GetId(out skipId); } catch { }
        IMMDevice best = null;
        float bestPk = 0f;
        string bestName = "";
        int tried = 0;
        foreach (var d in ActiveDevices())
        {
            string id = null;
            try { d.GetId(out id); } catch { }
            if (id != null && id == skipId) continue;
            var probe = new Loopback();
            string info;
            if (!probe.Open(d, out info)) { probe.Dispose(); continue; }
            tried++;
            float pk = 0f;
            for (int i = 0; i < 10; i++)
            {
                System.Threading.Thread.Sleep(100);
                if (probe.Peak > pk) pk = probe.Peak;
            }
            string nm = probe.DevName;
            probe.Dispose();
            if (pk > bestPk) { bestPk = pk; best = d; bestName = nm; }
        }
        note = tried == 0 ? "没有其它输出设备"
             : (best == null ? ("试了 " + tried + " 个，都没在出声") : (bestName + " 峰值 " + bestPk.ToString("F3")));
        return bestPk > 0.02f ? best : null;   // 太小声的不算"在出声"，免得切到没用的端点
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
        float[] dmAmp = null, dmMix = null, dmTmp = null, dmTgt = null, dmSign = null;   // 智能下混用的临时缓冲
        int inCh = channels;

        // 抗混叠：先在原采样率上低通到 6.8k，再插值降到 16k
        bool antialias = srcRate > OutRate + 1000 && inCh <= 8;
        double[] lb0 = null, lb1 = null, lb2 = null, la1 = null, la2 = null;
        double[] fs1 = null, fs2 = null;
        if (antialias)
        {
            DesignLowpass(srcRate, OutRate * 0.425, 3, out lb0, out lb1, out lb2, out la1, out la2);
            // 滤波器状态按"下混之后的声道数"分配：多声道时只有一路
            fs1 = new double[ch * 3];
            fs2 = new double[ch * 3];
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

                // 记一下这一包有多响：看门狗靠它区分"没采到数据"和"采到了但是静音"
                float pk = 0f;
                for (int i = 0; i < n; i++)
                {
                    float a = scratch[i] < 0 ? -scratch[i] : scratch[i];
                    if (a > pk) pk = a;
                }
                Peak = pk;
                if (pk > 0.002f) LastLoudUs = Worker.NowUs();

                // 智能下混：中置当「对白总线」固定保底，其余声道按本包能量分摊且各自留下限，
                // 反相的声道翻极性而不是丢掉。要点：绝不能因为「另一路更响」就把某一路扔掉——
                // 背景音乐一响，人声往往正好在别的声道里，丢掉就等于把人话整句删了。
                if (downmix && dmW != null)
                {
                    int nc = Math.Min(inCh, dmW.Length);
                    if (dmAmp == null || dmAmp.Length < nc)
                    {
                        dmAmp = new float[nc]; dmMix = new float[nc]; dmTmp = new float[nc];
                        dmTgt = new float[nc]; dmSign = new float[nc];
                        for (int c = 0; c < nc; c++) { dmMix[c] = dmW[c]; dmSign[c] = 1f; }
                    }
                    float maxA = 0f;
                    for (int c = 0; c < nc; c++)
                    {
                        double e = 0;
                        for (int f2 = 0; f2 < frames; f2++) { float v = scratch[f2 * inCh + c]; e += (double)v * v; }
                        float a = (float)Math.Sqrt(e / frames);
                        dmAmp[c] = a;
                        if (a > maxA) maxA = a;
                    }
                    // 方位：用刚算好的各声道 RMS 直接给比值，不额外扫样本
                    {
                        float L = 0, R = 0, C = 0, BL = 0, BR = 0, SL = 0, SR = 0;
                        if (nc >= 2) { L = dmAmp[0]; R = dmAmp[1]; }
                        if (nc >= 3) C = dmAmp[2];
                        if (nc >= 5) { BL = dmAmp[4]; BR = dmAmp[5]; }
                        if (nc >= 8) { SL = dmAmp[6]; SR = dmAmp[7]; }
                        // 用能量（平方）比，小声音那侧才不会被放大
                        float el = L * L + 0.5f * BL * BL + 0.6f * SL * SL;
                        float er = R * R + 0.5f * BR * BR + 0.6f * SR * SR;
                        float ef = C * C + L * L + R * R;
                        float eb = BL * BL + BR * BR + SL * SL + SR * SR;
                        if (el + er > 1e-9f && ef + eb > 1e-9f)
                            Hud.PushPan((er - el) / (er + el), ef / (ef + eb));
                        // 音乐来源画像：左右声道电平差（dB，取绝对值）+ 直达份额
                        float tot = 0f;
                        for (int c = 0; c < nc; c++) tot += dmAmp[c] * dmAmp[c];
                        if (tot > 1e-9f && nc >= 2)
                        {
                            float eL2 = dmAmp[0] * dmAmp[0], eR2 = dmAmp[1] * dmAmp[1];
                            float eC2 = nc >= 3 ? dmAmp[2] * dmAmp[2] : 0f;
                            if (eL2 + eR2 > 1e-9f)
                                Hud.PushMusicEnv(Math.Abs(10f * (float)Math.Log10((eL2 + 1e-9f) / (eR2 + 1e-9f))),
                                                 (eL2 + eR2 + eC2) / tot);
                        }
                    }
                    // 低噪底不参与：只有超过本包最响声道 12% 的才算「在响」
                    for (int c = 0; c < nc; c++)
                        dmTmp[c] = dmAmp[c] > maxA * 0.12f ? (float)dmW[c] * dmAmp[c] : 0f;

                    // 极性检查：和本包最响那一路反相（相关系数 < -0.15）的声道翻符号再相加。
                    // 正面说话时 L/R 反相，直接相加会互相抵消；翻符号就变相加了。
                    // 不相关（相关系数接近 0）的是「另一个声音」——背景音乐、另一个 NPC——照常保留。
                    {
                        int c1 = -1; float a1 = 0f;
                        for (int c = 0; c < nc; c++) if (dmAmp[c] > a1) { a1 = dmAmp[c]; c1 = c; }
                        for (int c = 0; c < nc; c++)
                        {
                            dmSign[c] = 1f;
                            if (c1 < 0 || c == c1 || dmTmp[c] <= 0f) continue;
                            double xy = 0;
                            for (int f2 = 0; f2 < frames; f2++) xy += (double)scratch[f2 * inCh + c1] * scratch[f2 * inCh + c];
                            double denom = (double)frames * dmAmp[c1] * dmAmp[c];
                            if (denom > 1e-12 && xy / denom < -0.15) dmSign[c] = -1f;
                        }
                    }

                    // 配额：中置（5.1/7.1 第 3 声道）是游戏的对白总线。只要它有内容（阈值压到
                    // 最响声道的 5%，免得人声比音乐轻一点就被判成「没在响」），就让它拿 0.85，
                    // 其余声道合计只剩 0.15——相当于人说话时把背景音乐压下去 16 dB，这是单声道
                    // 混音里最有效的一招「让音乐别盖住人声」。中置没内容时，才把全部权重交给
                    // 其它声道，并且每路保底平均份额的 40%，照顾两侧说话。
                    int ci = (inCh == 6 || inCh == 8) ? 2 : -1;
                    double wC = 0.0;
                    if (ci >= 0 && ci < nc && dmAmp[ci] > maxA * 0.05f) wC = 0.50;
                    int kAct = 0;
                    double sumE = 0;
                    for (int c = 0; c < nc; c++)
                        if (c != ci && dmTmp[c] > 0f) { kAct++; sumE += dmTmp[c]; }
                    for (int c = 0; c < nc; c++)
                    {
                        if (c == ci) { dmTgt[c] = (float)wC; continue; }
                        if (dmTmp[c] <= 0f) { dmTgt[c] = 0f; continue; }
                        double fair = 1.0 / Math.Max(1, kAct);
                        double share = sumE > 1e-9 ? dmTmp[c] / sumE : fair;
                        double floorMix = 0.40;   // 每路保底平均份额的 40%
                        dmTgt[c] = (float)((1.0 - wC) * ((1.0 - floorMix) * share + floorMix * fair));
                    }
                    bool anyOn = false;
                    for (int c = 0; c < nc; c++) if (dmTgt[c] > 0f) anyOn = true;
                    if (anyOn)
                    {
                        // 平滑 4 包（约 40~80ms），避免一句话里权重来回跳
                        double s2 = 0;
                        for (int c = 0; c < nc; c++) { dmMix[c] = dmMix[c] * 0.72f + dmTgt[c] * 0.28f; s2 += dmMix[c]; }
                        if (s2 > 1e-6) for (int c = 0; c < nc; c++) dmMix[c] = (float)(dmMix[c] / s2);
                    }
                }

                for (int f = 0; f < frames; f++)
                {
                    int b = f * inCh;
                    if (downmix)
                    {
                        // 多声道先按权重混成一路：中置为主，左右次之，侧/后环绕也留能量，
                        // 低音声道不含人声直接 0。混完再走低通，只占一路滤波器状态
                        double x = 0;
                        if (dmMix != null)
                        {
                            int nc = Math.Min(inCh, dmMix.Length);
                            for (int c = 0; c < nc; c++) x += dmMix[c] * (dmSign != null && c < dmSign.Length ? dmSign[c] : 1f) * scratch[b + c];
                        }
                        else
                        {
                            for (int c = 0; c < inCh && c < dmW.Length; c++) x += dmW[c] * scratch[b + c];
                        }
                        // 软限幅：自适应权重把说话那一路提到满电平后可能顶到 1.0 以上
                        if (x > 0.95) x = 0.95 + 0.05 * Math.Tanh((x - 0.95) * 20);
                        else if (x < -0.95) x = -0.95 - 0.05 * Math.Tanh((-x - 0.95) * 20);
                        if (antialias)
                        {
                            for (int k = 0; k < 3; k++)
                            {
                                double y = lb0[k] * x + fs1[k];
                                fs1[k] = lb1[k] * x - la1[k] * y + fs2[k];
                                fs2[k] = lb2[k] * x - la2[k] * y;
                                x = y;
                            }
                        }
                        pending.Add((float)x);
                    }
                    else if (ch == inCh)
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

    public event Action<string, string, long, string, string, List<ChanCap>, string> OnCaption;   // source, translation, validUntilUs, speaker, source_kind, channels, voice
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
                    // 严格档不出联想：引擎没听清时按上下文补的句子，audio_id 带 npc-prediction: 前缀，直接丢掉
                    if (Style.NpcGain == 2 && Str(obj, "audio_id").StartsWith("npc-prediction:", StringComparison.Ordinal))
                        continue;
                    string src = Str(obj, "source"), tr = Str(obj, "translation");
                    string spk = Str(obj, "speaker");
                    string kind = Str(obj, "source_kind");
                    if (kind == "police")
                    {
                        // 警用库里 96% 的 cue 把说话人都写成同一个 "Central/heli dispatch"，
                        // 只看这个字段只能全员叫「调度中心」。空中单位自己报告在途 / 到场 /
                        // 返航的句子按句意标「空中单位」，其余按身份徽标走。
                        string role = Str(obj, "speaker_role");
                        string guess = Hud.PoliceSpeaker(src, spk, role);
                        if (guess.Length > 0) spk = guess;
                    }
                    long until = 0;
                    object v;
                    if (obj.TryGetValue("valid_until_us", out v) && v != null)
                        long.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out until);
                    string vk = Str(obj, "voice");
                    if (vk.Length == 0)
                    {
                        string aid = Str(obj, "audio_id");
                        // 引擎有时把 audio_id 塞成数组（["npc","audio_xxx"]），转成字符串会带方括号引号
                        var mm = Regex.Match(aid ?? "", @"audio_[0-9a-zA-Z]+_[0-9a-zA-Z]+");
                        if (mm.Success) aid = mm.Value;
                        if (aid.StartsWith("npc-prediction:", StringComparison.Ordinal)) aid = aid.Substring(aid.LastIndexOf(':') + 1);
                        if (aid.Length > 0) vk = Hud.LookupVoice(aid);
                    }
                    if (OnCaption != null) OnCaption(src, tr, until, spk, kind, ParseChannels(obj), vk);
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
            c.SpeakerRole = Str(cd, "speaker_role");
            c.Voice = Str(cd, "voice");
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
        public string Channel = "", Kind = "", Source = "", Trans = "", Speaker = "", Voice = "", SpeakerRole = "";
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
    public static int EnSize = 0;            // 主字幕条英文行字号，逻辑 px；0 = 中文的 68%
    public static int EnPolicePlate = 0;     // 警用牌匾底部英文行；0 = 牌匾中文的 68%
    public static int EnPoliceExtra = 0;     // 警用副条（普通字幕条）英文行；0 = 它自己中文的 68%
    public static int EnLane = 0;            // 路人/多路车道英文行；0 = 车道中文的 68%
    public static int EnMusic = 0;           // 歌词面板英文原句行；0 = 歌词中文的 65%

    // 每条英文行自己的描边粗细（屏幕像素，-1 = 沿用该行中文的描边）和不透明度（%）
    public static float EnOutRadio = -1, EnOutPlate = -1, EnOutExtra = -1, EnOutLane = -1, EnOutMusic = -1;
    public static int EnAlphaRadio = 100, EnAlphaPlate = 100, EnAlphaExtra = 100, EnAlphaLane = 100, EnAlphaMusic = 100;
    public static Color EnColorRadio = Color.Empty, EnColorPlate = Color.Empty, EnColorExtra = Color.Empty,
                        EnColorLane = Color.Empty, EnColorMusic = Color.Empty;
    // 没单独选颜色就沿用该行中文的颜色
    public static Color EnCol(Color v, Color fallback)
    {
        if (v.IsEmpty) return fallback;
        return Color.FromArgb(fallback.A, v.R, v.G, v.B);
    }
    public static float EnRing(float v, float fallback) { return v < 0f ? fallback : v; }
    // 英文行的不透明度：100 = 原样，0 = 全透明
    public static Color EnFade(Color c, int pct)
    {
        pct = pct < 0 ? 0 : (pct > 100 ? 100 : pct);
        return Color.FromArgb(c.A * pct / 100, c.R, c.G, c.B);
    }

    // 已经画好的位图上，把某块矩形按比例整体变淡（合成管线只看遮罩 alpha，画笔 alpha 会被忽略，只能用这招）
    public static unsafe void FadeRect(Bitmap bmp, RectangleF r, int pct)
    {
        pct = pct < 0 ? 0 : (pct > 100 ? 100 : pct);
        if (pct >= 100 || r.Width <= 0 || r.Height <= 0) return;
        int w = bmp.Width, h = bmp.Height;
        int x0 = Math.Max(0, (int)Math.Floor(r.X) - 1), y0 = Math.Max(0, (int)Math.Floor(r.Y) - 1);
        int x1 = Math.Min(w, (int)Math.Ceiling(r.Right) + 1), y1 = Math.Min(h, (int)Math.Ceiling(r.Bottom) + 1);
        if (x1 <= x0 || y1 <= y0) return;
        var rc = new Rectangle(0, 0, w, h);
        var d = bmp.LockBits(rc, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = y0; y < y1; y++)
            {
                byte* p2 = (byte*)d.Scan0 + y * d.Stride;
                for (int x = x0; x < x1; x++)
                {
                    int i = x * 4;
                    if (p2[i + 3] == 0) continue;
                    p2[i + 3] = (byte)(p2[i + 3] * pct / 100);
                }
            }
        }
        finally { bmp.UnlockBits(d); }
    }

    public static int EnA(int v) { return v < 0 ? 0 : (v > 100 ? 100 : v); }

    // 某一类字幕的英文行字号：size>0 按它的逻辑像素放大，否则用该类中文的 autoRatio
    public static float EnPxFor(int size, float zhPx, float autoRatio)
    {
        if (size > 0) return Math.Max(9f, size * K());
        return Math.Max(9f, zhPx * autoRatio);
    }
    public static int EnPxFrom(float zhPx)
    {
        if (EnSize > 0) return Math.Max(9, (int)Math.Round(EnSize * K()));
        return Math.Max(9, (int)Math.Round(zhPx * 0.68f));
    }
    public static string SubPos = "bottom";  // top / bottom
    public static Color SubColor = Color.FromArgb(250, 250, 250);   // 原生 #FAFAFA
    public static Color SpeakerColor = Color.FromArgb(243, 141, 189);   // 原生「电台：」粉 #F38DBD

    public static bool MusicOn = true;
    // 歌词只显示自己播放的音乐（车载电台/随身听）。街上店里别人放的歌不出词。
    public static bool MusicOwnOnly = false;
    public static bool MusicEn = true;        // 歌词里是否显示英文原句（关掉只留中文译文）
    public static bool CaptionsOn = true;     // 字幕总开关（Shift+F7 或设置里的勾选）
    // 识别分支：每一路单独开关（关掉就不再往 HUD 送，引擎照样在跑）
    public static bool BrRadio = true;        // 电台播音（新闻、DJ 说话、播客）
    public static bool BrNpc = true;          // 路人闲聊
    // 多声道采集时先在本机按权重混成单声道（1.5.6 起的杜比/空间音效对策）。
    // 关掉＝回到 1.5.5 的老行为：原样把 8 声道交给 worker，由它自己 mixdown。
    public static bool Downmix = true;
    public static bool AutoGame = true;       // 跟随游戏自动启停
    // 认哪些进程算「游戏在跑」：进程名（支持 * 通配）或窗口标题关键词，逗号分隔，设置里可以改
    public static string GameProcess = "gta6,gtavi,gtav,larp,jaxe,cnf,foxhound,darner";
    public static string GameTitle = "Grand Theft Auto,Vice";
    public static bool ExitWithGame = true;   // 游戏退出后连 GtaSub 一起退出
    public static int MusicSize = 37;
    public static string MusicSide = "right"; // right / left
    public static bool MusicEnScroll = true;  // 歌词英文一句到底放不下时：true=横向滚动，false=缩一点后截断（不滚）
    public static bool MusicFixedBox = true;  // 歌词固定框：框高不随句子长短变，中文长句按时间轴分页
    public static int MusicBoxLines = 3;      // 固定框里中文最多几行（1~3），默认 3 行：128 字才分 2 页
    public static int MusicGap = 0;           // 本句与上下句之间的额外行距（%，相对一个歌词行高，-40~80）
    public static int MusicArc = 30;          // 上下句的弧度（0 = 直排；模仿圆形轮盘，越往两端越往中间包）
    public static Color MusicColor = Color.FromArgb(0, 255, 128);     // 本行歌词 #00FF80
    public static Color MusicPrevColor = Color.FromArgb(255, 255, 255);  // 上/下句歌词 #FFFFFF
    public static Color MusicTitleColor = Color.FromArgb(255, 255, 255); // 歌名/歌手 #FFFFFF
    public static int MusicWidth = 23;        // 占屏宽百分比
    public static int MusicTop = 48;          // 歌词块中心高度百分比
    public static bool PoliceOn = true;       // 警情面板开关（警用电台字幕板 + 追捕状态卡）
    public static bool PoliceStatusOn = true; // 警用卡片（报告目视/载具/嫌犯/支援芯片那张状态卡）独立开关
    public static int PoliceSize = 16;        // 警情板中文基准字号（逻辑 px，和原生 pxCaption 对齐）
    public static string PolicePos = "left";  // left / center / right：整块警情牌匾贴屏幕哪边
    public static int PoliceCardW = 0;        // 状态卡固定宽（逻辑 px，0 = 跟内容自动）：定了宽，字多字少卡片都不伸缩
    public static string PoliceCardAlign = "left";  // 卡片/事件条/下方字幕在框内靠哪边：left / center / right
    public static string SubSide = "center";  // 字幕横向锚点：center / left / right（贴左、贴右）
    public static int SubShiftX = 0;          // 字幕水平微调（占屏宽百分比，正=右）
    public static int SubShiftY = 0;          // 字幕垂直微调（占屏高百分比，正=下）
    public static int PoliceShiftX = 0;       // 警情面板水平微调
    public static int PoliceShiftY = -30;     // 警情面板垂直微调
    // 警用电台字幕：额外一条「普通字幕条」，跟牌匾、状态卡同时显示，互不占用
    public static bool PoliceCapOn = true;    // 警用卡片下方那条字幕（警用电台文字）独立开关
    public static bool PoliceExtra = false;   // 额外普通字幕条开关（多一条，不是替换）
    public static bool PoliceExtraStack = true;  // 新句怎么上屏：true=另起一层叠在最下层（最多三条）；false=直接替换最老那句
    public static int PoliceExtraSize = 30;   // 这条字幕条的字号（逻辑 px）
    public static Color PoliceExtraColor = Color.FromArgb(250, 250, 250);
    public static string PoliceExtraSide = "center";  // center / left / right
    public static int PoliceExtraShiftX = 0;  // 水平微调（占屏宽百分比）
    public static int PoliceExtraShiftY = 0;  // 上下微调（占屏高百分比）
    // 四条字幕各自的不透明度（%，100 = 不透明，0 = 全透明看不见）
    public static int SubAlpha = 100;         // 主字幕条（电台那一路）
    // 路人/电话那条车道自己的一套（跟电台分开调：高低、左右、透明度）
    public static string NpcPos = "bottom";    // 路人车道：top / bottom
    public static string NpcSide = "center";   // 路人车道：center / left / right
    public static int NpcShiftX = 0;          // 路人车道水平微调（占屏宽百分比，正=右）
    public static int NpcShiftY = 0;          // 路人车道上下微调（占屏高百分比，正=下）
    public static int NpcAlpha = 100;         // 路人车道不透明度（%）
    public static int PoliceAlpha = 100;      // 警用卡片（含追捕状态卡、卡片里的字幕）
    public static int PoliceExtraAlpha = 100; // 警用电台副字幕条
    public static int MusicAlpha = 100;       // 歌词：正在唱的那一句
    public static int MusicPrevAlpha = 100;   // 歌词：上/下句
    public static int MusicTitleAlpha = 100;  // 歌词：歌名 + 歌手
    // 说话人前缀：引擎给的原始名字常常很长（Central/heli dispatch），
    // 0 = 原样、1 = 归一到短名（调度中心 / 警方 / 急救…）、2 = 完全不显示
    public static int SpeakerMode = 1;
    // 主条（电台）和路人车道各有自己的前缀开关：1 = 显示（归一到短名）、2 = 不显示
    public static int SpeakerModeMain = 1;
    public static int SpeakerModeNpc = 1;
    public static bool NpcTagOn = true;       // 路人前缀后面带编号（路人A / 路人1）
    public static int NpcTagStyle = 0;        // 0 = 字母（A/B/C）、1 = 数字（1/2/3）
    public static bool AutoScale = true;      // 按屏幕分辨率自动缩放（1920×1080 = 1.0）
    public static bool CheckLibs = true;      // 启动时检查字幕库完整性（「不再提醒」会关掉它）
    // 多路同时显示：电台照旧走主字幕条，路人/电话另开一条车道贴在它上面，
    // 两路同时说话各有各的行，互不顶掉。关掉就是老行为（只显示一路）。
    public static bool MultiLane = true;
    // 警用车道已整个移除：警电台北上只走牌匾（卡片下方那条）+ 额外普通字幕条
    // 路人锁定键：按一下只显示当前这句的说话人，再按解锁（必须带修饰键，避免抢单键）
    public static string NpcLockKey = "Shift+F12";
    // 方位聚焦键：按住够久才进聚焦，松开退出。车上 / 车下是两套动作，分两个键
    public static string FocusKey = "RButton";       // 步行
    public static string FocusKeyCar = "";           // 车上（留空＝跟步行同一个键）
    // 路人识别强度：0 宽松(-65dB) / 1 标准(-57dB) / 2 严格(-50dB)，写进 npc 库的 silence_db。
    // 只影响 npc 这一路：人走远、声音衰减到阈值以下就整窗判静音，不再出新句。
    public static int NpcGain = 1;
    // 识别步长（秒）：引擎每隔多久拿一个音频窗口去匹配。0.25 最快也最费 CPU，1.0 最省但出字慢半拍
    public static double EngineStep = 0.25;
    // 电台单独一路的步长：电台一直在播报，默认比另外两路快（0.5 秒）
    public static double EngineStepRadio = 0.5;
    // 只显示中文：英文原句不画（不改数据，随时能切回来）
    // 字幕和歌词的英文是同一个开关：HideEn 只是 MusicEn 的反面写法，不另存一份状态
    public static bool HideEn
    {
        get { return !MusicEn; }
        set { MusicEn = !value; }
    }
    // 字体描边粗细（屏幕像素，0 = 不描）：电台/路人/警用/歌词 各自一套
    public static float OutRadio = 1f;
    public static float OutNpc = 1f;
    public static float OutPolice = 1f;
    public static float OutMusic = 1f;
    // 卡片下方那条字幕（带调度徽标的窄条）自己的一套：不和卡片/额外条绑死
    public static float OutPoliceCap = 1f;   // 描边粗细
    public static int PoliceCapScale = 100;  // 独立缩放，100 = 和卡片同一比例
    public static int PoliceCapAlpha = 100;  // 单独透明度 0..100
    public static int PoliceCapShiftX = 0;   // 单独左右，-100..100
    public static int PoliceCapShiftY = 0;   // 单独上下，-100..100
    // 卡片下方那条字幕要不要从卡片里拆出去：拆出去以后它是独立的一条窗口，
    // 位置/缩放全归自己（lane_cap），卡片大小、对齐、位置怎么变都不牵动它
    public static bool PoliceCapSplit = false;
    public static string LauncherCmd = "";    // 启动器 cmd（随游戏一起打开时往里写一行）
    public static bool HookWanted = false;    // 用户勾过「随游戏一起打开」：启动器脚本被更新覆盖后自动补回

    // ---------------- 布局：每条车道自己的位置和缩放 ----------------
    // 布局模式（Shift+F5）里用鼠标拖出来就记在这里，key 见 Style.LayoutKeys。
    // Free 存的是窗口中心点（屏幕像素），Zoom 是百分比（100 = 原样）。
    public static readonly string[] LayoutKeys = new string[] { "main", "npc", "police", "extra0", "extra1", "extra2", "lane_npc", "lane_npc2", "lane_cap", "music" };
    public static readonly Dictionary<string, Point> Free = new Dictionary<string, Point>();
    public static readonly Dictionary<string, int> Zoom = new Dictionary<string, int>();
    public static Point? FreeOf(string k)
    {
        Point p;
        if (k != null && Free.TryGetValue(k, out p)) return p;
        return null;
    }
    public static int ZoomOf(string k)
    {
        int z;
        if (k != null && Zoom.TryGetValue(k, out z)) return Math.Max(50, Math.Min(250, z));
        return 100;
    }
    public static void SetFree(string k, int x, int y) { if (k != null) Free[k] = new Point(x, y); }

    // 拖出来的「左上角 + 当时宽度」：卡片宽度随内容变（长通报、支援 chip），
    // 只按中心锚定就会左右窜，所以额外记一份边锚，宽度变化时只朝另一边长。
    public static readonly Dictionary<string, string> Edge = new Dictionary<string, string>();
    public static void SetEdge(string k, int l, int t, int w, int h = 0)
    {
        if (k == null || w < 100) return;   // 隐藏时的 1x1 占位帧不算
        string s = l.ToString(CultureInfo.InvariantCulture) + "," + t.ToString(CultureInfo.InvariantCulture) + "," + w.ToString(CultureInfo.InvariantCulture);
        if (h > 0) s += "," + h.ToString(CultureInfo.InvariantCulture);
        Edge[k] = s;
    }
    public static int[] EdgeOf(string k)
    {
        string s;
        if (k == null || !Edge.TryGetValue(k, out s)) return null;
        var pp = s.Split(',');
        if (pp.Length != 3 && pp.Length != 4) return null;
        var r = new int[4];
        for (int i = 0; i < pp.Length; i++)
            if (!int.TryParse(pp[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out r[i])) return null;
        return r;
    }
    public static void ClearEdge(string k) { if (k != null) Edge.Remove(k); }
    public static void SetZoom(string k, int z)
    {
        if (k == null) return;
        if (z < 50) z = 50;
        if (z > 250) z = 250;
        if (z == 100) Zoom.Remove(k); else Zoom[k] = z;
    }
    // 只清位置、不动缩放：设置面板里点左/中/右、拖微调滑块时，把「拖出来的固定位置」让出来
    public static void ClearFree(string k) { if (k != null) { Free.Remove(k); Edge.Remove(k); } }
    public static void ClearLayout(string k)
    {
        if (k == null) return;
        Free.Remove(k);
        Edge.Remove(k);
        Zoom.Remove(k);
    }

    // 界面统一缩放系数。开了自动缩放就按当前屏幕的物理分辨率算（1920×1080 = 1.0），
    // 换 1080p / 2K / 4K / 1366×768 / 带鱼屏都是同一个观感，跟 Windows 缩放比例无关；
    // 关掉就退回到老算法（DPI/96），交给自己手动调字号。
    // 鼠标所在那块屏。多屏/虚拟串流屏抢主屏时，按主屏算尺寸会把界面算小。
    public static Screen PickScreen()
    {
        try
        {
            var p = Cursor.Position;
            foreach (var sc in Screen.AllScreens)
                if (sc.Bounds.Contains(p)) return sc;
        }
        catch { }
        return Screen.PrimaryScreen;
    }

    // ---- 多屏：字幕贴在哪块显示屏 ----
    // screen=auto（默认）跟随游戏：游戏在哪块屏，字幕就贴哪块。
    // screen=fixed 记住位置：每条字幕钉在自己被拖到的那块屏，游戏换屏它也不动。
    // 引擎采的是整台电脑的回环音频，所以换屏只影响字幕贴哪儿，识别不用动。
    public static string ScreenMode = "auto";
    public static readonly Dictionary<string, int> LaneScrIx = new Dictionary<string, int>();   // 车道 -> 屏下标
    static readonly object LaneGate = new object();
    public static IntPtr GameHwnd; public static string GameProcHit = "";   // 最近命中的游戏进程名，诊断跟随/退出用   // 游戏主窗口，主循环每 2 秒刷新一次
    static readonly object ScreenGate = new object();
    static Screen screenNow;
    static long screenAtMs;
    static int screenSeq;
    public static int ScreenSeq { get { lock (ScreenGate) return screenSeq; } }

    public static Screen TargetScreen()
    {
        lock (ScreenGate)
        {
            long now = DateTime.UtcNow.Ticks / 10000L;
            if (screenNow != null && now - screenAtMs < 2000L) return screenNow;
            screenAtMs = now;
            Screen pick = null;
            try
            {
                string m = (ScreenMode ?? "auto").Trim().ToLowerInvariant();
                if (m.Length == 0) m = "auto";
                if (m == "primary") pick = Screen.PrimaryScreen;
                else
                {
                    int idx;
                    if (int.TryParse(m, out idx) && idx >= 1 && idx <= Screen.AllScreens.Length)
                        pick = Screen.AllScreens[idx - 1];
                    else
                    {
                        // auto：游戏主窗口在哪块屏就贴哪块；游戏没开就沿用上次那块，
                        // 免得收起又弹出时字幕自己跳回主屏闪一下
                        // 主窗口句柄由主循环每 2 秒的 GameRunning 顺手带上，这里不重复枚举进程
                        IntPtr hw = GameHwnd;
                        if (hw == IntPtr.Zero && screenNow == null) hw = GameWindowHandle();
                        pick = hw != IntPtr.Zero ? Screen.FromHandle(hw) : screenNow;
                    }
                }
            }
            catch { }
            if (pick == null) pick = screenNow != null ? screenNow : Screen.PrimaryScreen;
            // Screen.FromHandle 遇到失效句柄会返回一块 DeviceName 空、Bounds 为 0x0 的"空屏"，
            // 拿它算居中会得到负坐标，设置面板就飘到左上角去了。这里必须退回一块真实屏幕。
            if (pick.Bounds.Width <= 1 || pick.Bounds.Height <= 1)
            {
                if (screenNow != null && screenNow.Bounds.Width > 1 && screenNow.Bounds.Height > 1) pick = screenNow;
                if (pick == null || pick.Bounds.Width <= 1 || pick.Bounds.Height <= 1) pick = Screen.PrimaryScreen;
            }
            if (screenNow == null || pick.Bounds != screenNow.Bounds)
            {
                if (screenNow != null)
                    Hud.Log("display -> " + pick.DeviceName + " " + pick.Bounds.Width + "x" + pick.Bounds.Height + "@" + pick.Bounds.X + "," + pick.Bounds.Y);
                screenSeq++;
                // 跟随游戏模式下，游戏换了屏，之前手工拖到别处的字幕就重新跟过来
                if (!IsFixed) UnbindLanes();
            }
            screenNow = pick;
            return screenNow;
        }
    }

    // 手动切了「贴哪块屏」之后把 2 秒缓存清掉，不然要等两秒才生效
    public static void ResetScreen()
    {
        try { lock (ScreenGate) { screenNow = null; screenAtMs = 0L; } } catch { }
    }
    public static Rectangle ScrBounds() { return TargetScreen().Bounds; }
    // 整个桌面（所有显示器拼起来）。布局模式拖框时按这个算边界，才能拖到别的屏。
    public static Rectangle VirtualBounds()
    {
        try { return SystemInformation.VirtualScreen; }
        catch { return ScrBounds(); }
    }
    public static int ScrOffX() { return TargetScreen().Bounds.X; }
    public static int ScrOffY() { return TargetScreen().Bounds.Y; }
    public static bool IsFixed { get { return string.Equals((ScreenMode ?? "").Trim(), "fixed", StringComparison.OrdinalIgnoreCase); } }
    // 这条字幕被明确钉在某块屏上（拖过去或者 fixed 模式）
    public static Screen LaneBound(string lk)
    {
        int i;
        if (lk == null) return null;
        lock (LaneGate) { if (!LaneScrIx.TryGetValue(lk, out i)) return null; }
        try { if (i >= 0 && i < Screen.AllScreens.Length) return Screen.AllScreens[i]; } catch { }
        return null;
    }
    public static void BindLane(string lk, Screen sc)
    {
        if (lk == null || sc == null) return;
        try
        {
            var all = Screen.AllScreens;
            for (int i = 0; i < all.Length; i++)
                if (all[i].DeviceName == sc.DeviceName) { lock (LaneGate) LaneScrIx[lk] = i; return; }
        }
        catch { }
    }
    public static void UnbindLanes()
    {
        lock (LaneGate) LaneScrIx.Clear();
    }
    public static int LaneScrIxOf(string lk)
    {
        int i;
        if (lk == null) return -1;
        lock (LaneGate) { return LaneScrIx.TryGetValue(lk, out i) ? i : -1; }
    }
    // 这条字幕在桌面里的绝对偏移：钉住就用自己那块屏，没钉就用游戏那块屏
    public static int OffXFor(string lk) { var sc = LaneBound(lk); return sc != null ? sc.Bounds.X : ScrOffX(); }
    public static int OffYFor(string lk) { var sc = LaneBound(lk); return sc != null ? sc.Bounds.Y : ScrOffY(); }
    // 拖到另一块屏松手：把存的坐标从旧屏的局部坐标搬到新屏的，屏上位置一点不动
    public static void RebaseLane(string lk, Screen to)
    {
        if (lk == null || to == null) return;
        Screen from = ScreenOfLane(lk);
        if (from != null && from.Bounds != to.Bounds)
        {
            int dx = from.Bounds.X - to.Bounds.X, dy = from.Bounds.Y - to.Bounds.Y;
            var f = FreeOf(lk);
            if (f.HasValue) SetFree(lk, f.Value.X + dx, f.Value.Y + dy);
            int[] eg = EdgeOf(lk);
            if (eg != null) SetEdge(lk, eg[0] + dx, eg[1] + dy, eg[2], eg[3]);
        }
        BindLane(lk, to);
    }
    // 换模式：auto 一律解除钉死回跟游戏；fixed 把每条字幕钉在它现在所在那块屏
    public static void SetScreenMode(string m)
    {
        ScreenMode = m;
        ResetScreen();
        if (IsFixed)
        {
            foreach (var lk in LayoutKeys)
            {
                try { var sc = ScreenOfLane(lk); if (sc != null) BindLane(lk, sc); } catch { }
            }
        }
        else UnbindLanes();
    }
    // ---- 每条字幕自己落在哪块屏 ---- 
    // 布局模式里拖到别的显示器上之后，字号（K）和条宽上限都按「它所在这块屏」算，
    // 不然 4K 拖到 1080p 副屏上会大一圈，反过来会小一圈。
    public static Screen ScreenOfLane(string lk)
    {
        Screen bound = LaneBound(lk);
        if (bound != null) return bound;
        try
        {
            Point? c = null;
            if (lk == null || !lk.StartsWith("extra"))
            {
                Point? fr = FreeOf(lk);
                int[] eg = EdgeOf(lk);
                if (fr.HasValue) c = fr.Value;
                else if (eg != null) c = new Point(eg[0] + eg[2] / 2, eg[1] + 8);
            }
            if (c.HasValue)
            {
                var abs = new Point(c.Value.X + ScrOffX(), c.Value.Y + ScrOffY());
                foreach (var sc in Screen.AllScreens)
                    if (sc.Bounds.Contains(abs)) return sc;
            }
        }
        catch { }
        return TargetScreen();
    }
    public static Rectangle ScrBoundsFor(string lk)
    {
        try { return ScreenOfLane(lk).Bounds; }
        catch { return ScrBounds(); }
    }
    // 这块字幕按自己那块屏的物理分辨率算的缩放系数（跟 K() 同一套规则）
    public static float K(string lk)
    {
        float dpi = 1f;
        try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f; } catch { }
        if (!AutoScale) return dpi;
        try
        {
            var b = ScrBoundsFor(lk);
            if (b.Width <= 0 || b.Height <= 0) return dpi;
            float kh = b.Height / 1080f;
            float kw = b.Width / 1920f * 1.15f;
            float k = Math.Min(kh, kw);
            if (k < 0.55f) k = 0.55f;
            if (k > 3f) k = 3f;
            return k;
        }
        catch { return dpi; }
    }
    public static float UnitFor(string lk)
    {
        return Math.Max(0.5f, ScrBoundsFor(lk).Width / 1920f);
    }

    // 游戏主窗口（auto 模式用）。取不到就退回 0，继续用上次那块屏。
    static IntPtr GameWindowHandle()
    {
        try
        {
            var names = new List<string>();
            foreach (var raw in (GameProcess ?? "").Split(','))
            {
                var t = raw.Trim();
                if (t.Length > 0) names.Add(t);
            }
            if (names.Count == 0) return IntPtr.Zero;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (!names.Contains((p.ProcessName ?? "").ToLowerInvariant())) continue;
                    IntPtr hw = p.MainWindowHandle;
                    if (hw != IntPtr.Zero) return hw;
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }
        }
        catch { }
        return IntPtr.Zero;
    }

    public static float K()
    {
        float dpi = 1f;
        try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f; } catch { }
        if (!AutoScale) return dpi;
        try
        {
            var b = Style.ScrBounds();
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

    // 描边粗细：读 ini 里的数字，非法就回默认；限制 0..8
    public static float ParsePx(string s, float dflt)
    {
        float v;
        if (!float.TryParse((s ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return dflt;
        if (v < 0f) return 0f;
        if (v > 8f) return 8f;
        return v;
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

// 布局拖动时的对齐参考线：一整块透明的全屏窗口，只画屏幕左右中线、上下中线。
// 平时不显示，按住左键拖字幕条才出现；靠近并在线上停满 1 秒，线变粗变绿＝已吸附。
class GuideForm : Form
{
    public static GuideForm Cur;
    public int MidX, MidY;           // 全局桌面坐标（当前鼠标所在那块屏的十字中心）
    public bool NearV, NearH;        // 手在阈值内，还没到 1 秒
    public bool SnapV, SnapH;        // 已经吸上去了

    public GuideForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        var vs = SystemInformation.VirtualScreen;
        Bounds = vs;
        BackColor = Color.Fuchsia;
        TransparencyKey = Color.Fuchsia;   // 品红当透明色，线是实的，不抗锯齿就不会有黑边
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x20 | 0x80 | 0x08000000;    // TRANSPARENT | TOOLWINDOW | NOACTIVATE：点不到、不进任务栏、不抢焦点
            return cp;
        }
    }

    public void UpdateLines(int midX, int midY, bool nv, bool nh, bool sv, bool sh)
    {
        bool ch = MidX != midX || MidY != midY || NearV != nv || NearH != nh || SnapV != sv || SnapH != sh;
        MidX = midX; MidY = midY; NearV = nv; NearH = nh; SnapV = sv; SnapH = sh;
        if (ch) { try { Invalidate(); } catch { } }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var vs = SystemInformation.VirtualScreen;
        int x = MidX - vs.Left, y = MidY - vs.Top;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
        using (var pIdle = new Pen(Color.FromArgb(255, 120, 180, 255), 1))
        using (var pSnap = new Pen(Color.FromArgb(255, 90, 240, 160), 3))
        {
            if (NearV || SnapV) e.Graphics.DrawLine(SnapV ? pSnap : pIdle, x, 0, x, ClientSize.Height);
            if (NearH || SnapH) e.Graphics.DrawLine(SnapH ? pSnap : pIdle, 0, y, ClientSize.Width, y);
        }
    }

    public static void ShowAt(int midX, int midY)
    {
        try
        {
            if (Cur == null) Cur = new GuideForm();
            Cur.UpdateLines(midX, midY, false, false, false, false);
            if (!Cur.Visible) Cur.Show();
            Win32.SetWindowPos(Cur.Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0,
                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        }
        catch { }
    }

    public static void HideGuide()
    {
        try { if (Cur != null && Cur.Visible) Cur.Hide(); } catch { }
    }
}

class Hud : Form
{
    const int HOTKEY_ID = 0x5A5A;
    const int WM_HOTKEY = 0x0312;

    // audio_id → 说话人身份。引擎侧只在「这一句匹配上库里那条」时才下发 voice，
    // 实际跑起来大多为空，路人编号/颜色跟着乱跳、锁定也锁不上。
    // 库里的 speaker_keys.json 是全覆盖的（35485 条 audio_id → 身份），这边自己查一份。
    static Dictionary<string, string> _spkKeys;
    static int _dbgAid;
    public static string LookupVoice(string aid)
    {
        if (_dbgAid < 40) { _dbgAid++; Log("lookup aid=[" + aid + "]"); }
        if (string.IsNullOrEmpty(aid)) return "";
        if (_spkKeys == null)
        {
            _spkKeys = new Dictionary<string, string>(StringComparer.Ordinal);
            string res = Program.ResourcesFile;
            if (string.IsNullOrEmpty(res))
            {
                // 静态字段没填上就直接读 ini 里那一行（它是权威来源）
                try
                {
                    string iniF = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GtaSub.ini");
                    if (File.Exists(iniF))
                        foreach (var ln in File.ReadAllLines(iniF, Encoding.UTF8))
                            if (ln.StartsWith("resources=", StringComparison.Ordinal)) { res = ln.Substring(10).Trim(); break; }
                }
                catch { }
            }
            Log("speaker_keys: res=[" + res + "]");
            try
            {
                if (!string.IsNullOrEmpty(res))
                {
                    string f = Path.Combine(Path.GetDirectoryName(res), "npc", "speaker_keys.json");
                    if (File.Exists(f))
                    {
                        var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                        var d = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(f, Encoding.UTF8));
                        if (d != null)
                            foreach (var kv in d)
                            {
                                string v = Convert.ToString(kv.Value, CultureInfo.InvariantCulture);
                                if (!string.IsNullOrEmpty(v)) _spkKeys[kv.Key] = v;
                            }
                        Log("speaker_keys loaded " + _spkKeys.Count);
                    }
                    else Log("speaker_keys.json 不在: " + f);
                }
            }
            catch (Exception ex) { Log("speaker_keys load failed: " + ex.ToString()); }
        }
        string s;
        if (_spkKeys.TryGetValue(aid, out s) && !string.IsNullOrEmpty(s)) return s;
        // 表里没这条：退回「这段录音」的身份（audio_xxx 前缀），同一段独白的句子共用一个号
        int u = aid.LastIndexOf('_');
        if (u > 0) return "f:" + aid.Substring(0, u);
        return "";
    }

    public static void Log(string s)
    {
        try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "hud-debug.log"),
            DateTime.Now.ToString("HH:mm:ss.fff ") + s + Environment.NewLine, Encoding.UTF8); } catch { }
    }

    int fontSize;
    float scale = 1f;
    // 排版基准尺寸：窗口被 zoom 缩放后 Control.Width 会被 WinForms 改成缩放值，
    // 直接拿它排版就会每次重画再缩一圈，所以主条一律按 ApplyStyle 算出的这份基准来画
    int logW, logH;
    int logL, logT;      // 排版用的逻辑左上角（窗口位置被 UpdateLayeredWindow 改过之后还能还原）
    bool logSet;
    // 控件尺寸直接设成「缩放后」的大小：Apply 里 UpdateLayeredWindow 一会儿就把窗口设成
    // 正好这个尺寸，先设成一样的就不会出现「先撑成原尺寸的大图、再缩回去」的中间帧，
    // 那一下在屏上就是卡片/字幕条闪一下
    void SizeToApplied(int fw, int fh, int l, int t)
    {
        // 布局里正拖着这条：位置归手指管。渲染（警用副条每次都按锚点重算）一跑就会
        // 把窗口拽回旧锚点，松手前又拖回来，看着就是来回抽搐。拖动期间直接不接管位置。
        if (LayoutEdit && dragMove)
        {
            logW = fw; logH = fh; logL = l; logT = t; logSet = true;
            return;
        }
        int z = Style.ZoomOf(LaneKey);
        int zw = Math.Max(1, fw * z / 100), zh = Math.Max(1, fh * z / 100);
        logW = fw; logH = fh;
        logL = l; logT = t; logSet = true;
        // 位置和尺寸一次设到位。只改 Width/Height 的话，WinForms 会在「上一次的旧位置」
        // （常常还是锚点本身）上先把窗口撑大，等下一帧 UpdateLayeredWindow 才挪到该在的地方，
        // 屏上就是「先闪一块大的、再跳回原位」。所以这里直接按最终位置+最终尺寸 SetWindowPos。
        try
        {
            if (IsHandleCreated)
            {
                var pos = LayoutDestFor(LaneKey, fw, fh, zw, zh, l, t,
                    (int)Math.Round(destPadL * z / 100.0), (int)Math.Round(destPadT * z / 100.0),
                    (int)Math.Round(destPadR * z / 100.0), (int)Math.Round(destPadB * z / 100.0));
                if (padExact) pos = new Point(padExactX, padExactY);
                // 内部一律按「本屏左上角 = 0,0」排，真正贴图时才加上这块屏在桌面里的偏移。
                // 多屏时第二块屏的 X 是 3840 这种值，不加偏移窗口会整块跑回主屏。
                int ax = pos.X + Style.OffXFor(LaneKey), ay = pos.Y + Style.OffYFor(LaneKey);
                if (Left != ax || Top != ay || Width != zw || Height != zh)
                    Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, ax, ay, zw, zh, Win32.SWP_NOACTIVATE);
            }
        }
        catch { }
    }
    // 画布四周的留白（卡下窄条往左/上挪出来的那一圈）：定位时要按内容算，别把留白算进贴边
    int destPadL, destPadT, destPadR, destPadB;
    // 有留白时窗口位置直接给定：先按「没有留白的内容」算一遍基准位置，再把留白从左上扣掉，
    // 内容在屏幕上就一格都不动，动的只有那条窄条
    bool padExact;
    int padExactX, padExactY;
    public static bool Tint;
    public static bool DumpNext;
    public static bool DumpNextPolice;
    public static event Action OpenSettings;
    public static event Action ToggleMusic;
    public static event Action ToggleMusicEn;
    public static event Action ToggleCaptions;
    public static Action ReloadNpcLockKey;   // 设置里改完锁定键，让 HUD 重新注册
    public static event Action ToggleFollow;
    public static event Action PreviewAll;   // Shift+F6：把所有字幕条同时放出来看冲突

    // ---- 托盘图标：常驻程序得有个看得见、能点掉的入口 ----
    static NotifyIcon Tray;
    public static Action StopEngine;   // 由主循环注入：退出前先把 python 引擎停掉

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    // 托盘图标：自己画一份 🍟。系统字体（GDI/GDI+、WPF）只能拿到黑色剪影，
    // 想要彩色的薯条只能按形状画出来，顺便在 16/32px 下都清楚。
    static Icon FriesIcon()
    {
        using (var big = new Bitmap(64, 64))
        {
            using (var g = Graphics.FromImage(big))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float[] xs = { 15f, 24f, 33f, 42f, 29f };
                float[] ang = { -14f, -7f, 0f, 8f, 14f };
                using (var fb = new LinearGradientBrush(new Rectangle(0, 0, 64, 42),
                        Color.FromArgb(255, 252, 224, 120), Color.FromArgb(255, 226, 166, 40), 90f))
                using (var pen = new Pen(Color.FromArgb(110, 148, 96, 12), 1f))
                {
                    for (int i = 0; i < xs.Length; i++)
                    {
                        var st = g.Save();
                        g.TranslateTransform(xs[i] + 4.5f, 34f);
                        g.RotateTransform(ang[i]);
                        var r = new RectangleF(-4.5f, -30f, 9f, 32f);
                        g.FillRectangle(fb, r);
                        g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                        g.Restore(st);
                    }
                }
                var carton = new PointF[]
                {
                    new PointF(10f, 31f), new PointF(54f, 31f),
                    new PointF(47f, 61f), new PointF(17f, 61f)
                };
                using (var cb = new LinearGradientBrush(new Rectangle(0, 29, 64, 34),
                        Color.FromArgb(255, 234, 72, 66), Color.FromArgb(255, 172, 30, 38), 90f))
                    g.FillPolygon(cb, carton);
                using (var rim = new SolidBrush(Color.FromArgb(240, 255, 255, 255)))
                    g.FillRectangle(rim, 10f, 30f, 44f, 3.5f);
                using (var hl = new SolidBrush(Color.FromArgb(55, 255, 255, 255)))
                    g.FillPolygon(hl, new PointF[]
                    {
                        new PointF(16.5f, 37f), new PointF(23.5f, 37f),
                        new PointF(20f, 58f), new PointF(15f, 58f)
                    });
            }
            using (var small = new Bitmap(32, 32))
            {
                using (var g2 = Graphics.FromImage(small))
                {
                    g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g2.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g2.DrawImage(big, new Rectangle(0, 0, 32, 32));
                }
                IntPtr h = small.GetHicon();
                try { using (var tmp = Icon.FromHandle(h)) return (Icon)tmp.Clone(); }
                finally { DestroyIcon(h); }
            }
        }
    }

    static void CreateTray()
    {
        if (Tray != null) return;
        try
        {
            Icon ic = null;
            try { ic = FriesIcon(); } catch { }
            if (ic == null) { try { ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { } }
            if (ic == null) ic = SystemIcons.Application;
            var m = new ContextMenuStrip();
            m.Items.Add("打开设置（Shift+F8）", null, (s2, e) => { var h = OpenSettings; if (h != null) h(); });
            m.Items.Add("显示 / 隐藏字幕（Shift+F7）", null, (s2, e) => { var h = ToggleCaptions; if (h != null) h(); });
            m.Items.Add("歌词开关（Shift+F9）", null, (s2, e) => { var h = ToggleMusic; if (h != null) h(); });
            m.Items.Add("英文行开关（Shift+F11）", null, (s2, e) => { var h = ToggleMusicEn; if (h != null) h(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("退出 GtaSub", null, (s2, e) => QuitApp());
            Tray = new NotifyIcon();
            Tray.Icon = ic;
            Tray.Text = "GtaSub " + Program.Ver;
            Tray.ContextMenuStrip = m;
            Tray.Visible = true;
            Tray.DoubleClick += (s2, e) => { var h = OpenSettings; if (h != null) h(); };
            Log("托盘图标已就绪");
        }
        catch (Exception ex) { Log("托盘图标创建失败: " + ex.Message); }
    }

    // 统一的退出：停引擎 → 收托盘 → 关程序
    public static void QuitApp()
    {
        Log("退出：用户主动结束");
        try { var se = StopEngine; if (se != null) se(); } catch { }
        try { if (Tray != null) { Tray.Visible = false; Tray.Dispose(); Tray = null; } } catch { }
        Application.Exit();
    }
    public static bool DemoPush;      // 演示自己正在下发（放行）
    public static bool StackLog;      // 叠字自测：把每次重排的结果打进日志（--stacktest 打开）
    public static long DemoUntilUs;   // 演示结束时刻，这之前真实字幕一律不覆盖屏幕
    public static bool DemoActive;    // 演示开关（按一次开，再按一次关）
    public static System.Windows.Forms.Timer DemoTimer;
    public static void FirePreviewAll()                     // 设置里那个「多路字幕演示」按钮走这里
    {
        try { if (PreviewAll != null) PreviewAll(); } catch { }
    }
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
    public static Hud PoliceCapHud;   // 卡片下字幕「与卡片分离」后独立出来的那条（lane_cap）
    public int ExtraSlot;                       // 警用普通条是第几条（0 = 主，1/2 = 往上叠的备用条）
    public static readonly List<Hud> ExtraLanes = new List<Hud>();
    public static Hud NpcLaneHud;     // 路人/电话单独的车道（多线的第一条）
    public static Hud PoliceLaneHud;  // 警用电台单独的车道（多线第二条）
    // 车道从主条往上叠的顺序：路人 → 警用（歌词有自己的右侧面板，不占字幕车道）
    // police2 / police3 是警用"叠罗汉"用的备用条：上一句还在挂、下一句又来的时候新句往上加一条
    public static readonly List<string> LaneOrder = new List<string> { "npc" };
    public static readonly List<Hud> Lanes = new List<Hud>();
    // 0 = 主字幕条，1 = 警情牌匾条，2 = 警用普通字幕条，3 = 普通车道（路人/电话等）
    // 改样式开关（比如「不显示英文」）后，立刻把已经在屏上的字幕重画一遍，不用等下一句
    public static void RefreshAll()
    {
        var list = new List<Hud>();
        if (Current != null) list.Add(Current);
        if (PoliceHud != null && !list.Contains(PoliceHud)) list.Add(PoliceHud);
        if (PoliceExtraHud != null && !list.Contains(PoliceExtraHud)) list.Add(PoliceExtraHud);
        foreach (var x in Lanes) if (x != null && !list.Contains(x)) list.Add(x);
        foreach (var x in ExtraLanes) if (x != null && !list.Contains(x)) list.Add(x);
        foreach (var x in list)
        {
            try { x.ApplyStyle(); x.Render(); } catch { }
        }
    }

    // ---------- 布局模式：每条字幕自己拖、自己缩放 ----------
    // Shift+F5 进入/退出。进入后所有车道都贴一句样例并画虚线框：
    //   左键拖动 = 挪位置，右键上下拖 = 缩放，滚轮 = 缩放，双击 = 恢复这一条的默认位置。
    // 位置/缩放存进 ini（free_xxx / zoom_xxx），下次启动照样生效。
    public static bool LayoutEdit;
    static bool layoutPrevHidden;       // 进布局前 HUD 是不是收着的：退出时还原，别把「游戏不在」的状态弄丢
    public static bool DemoPrevHidden;  // 同上，多路演示（Shift+F6）用
    public static bool LayoutFeeding;   // 布局模式正在自己喂样例：这时放行，别的真实字幕一律吞掉
    public static Action LayoutSaved;      // 交给 Program 存 ini

    bool dragMove, dragSize;
    Point dragFrom;
    int dragWinLeft, dragWinTop;   // 拖动开始时的窗口左上角（拖动中只挪窗口，不重画）
    // 参考线状态：靠近阈值后开始计时，停满 1 秒才吸附
    bool guideNearV, guideNearH, guideSnapV, guideSnapH;
    long guideNearVFrom, guideNearHFrom;
    bool dragLoggedOnce;
    int dragZoom;
    long dragLastUs;
    long lastStuckLogUs;
    int appliedLeft, appliedTop, appliedW, appliedH;
    public string AppliedRect { get { return appliedLeft + "," + appliedTop + " " + appliedW + "x" + appliedH; } }

    // 这条 Hud 在布局里的名字（ini 里的键后缀）
    public string LaneKey
    {
        get
        {
            if (PoliceMode == 0) return "main";
            if (PoliceMode == 1) return "police";
            if (PoliceMode == 2) return "extra" + ExtraSlot;
            if (PoliceMode == 3) return string.IsNullOrEmpty(LaneKind) ? "lane_npc" : ("lane_" + LaneKind);
            return "main";
        }
    }

    // 只把一部分车道重画一遍（拖设置滑块时用）：scope = main / npc / police / all
    // 一张 4K 字幕条位图就要几十毫秒，改一个透明度没必要把五六张全重画
    public static void RefreshScope(string scope)
    {
        foreach (var x in AllHuds())
        {
            try
            {
                string k = x.LaneKey ?? "";
                bool hit =
                    scope == "all"
                    || (scope == "main" && k == "main")
                    || (scope == "npc" && k.StartsWith("lane_npc"))
                    || (scope == "police" && (k == "police" || k == "lane_cap" || k.StartsWith("extra")));
                if (hit) x.ApplyStyle();
            }
            catch { }
        }
    }

    static IEnumerable<Hud> AllHuds()
    {
        var seen = new List<Hud>();
        if (Current != null && !seen.Contains(Current)) { seen.Add(Current); yield return Current; }
        if (PoliceHud != null && !seen.Contains(PoliceHud)) { seen.Add(PoliceHud); yield return PoliceHud; }
        if (PoliceExtraHud != null && !seen.Contains(PoliceExtraHud)) { seen.Add(PoliceExtraHud); yield return PoliceExtraHud; }
        foreach (var x in Lanes) if (x != null && !seen.Contains(x)) { seen.Add(x); yield return x; }
        foreach (var x in ExtraLanes) if (x != null && !seen.Contains(x)) { seen.Add(x); yield return x; }
    }

    // 演示（Shift+F6）每开一次就新建一个「逐句新增」定时器，关闭时按这张表全停：
    // 以前只停 DemoTimer 那一个引用，连按几次后旧定时器还在往字幕条里喂样例。
    public static readonly List<System.Windows.Forms.Timer> DemoTimers = new List<System.Windows.Forms.Timer>();

    // 演示收尾：所有窗口统一撤样例 + 重画一次。
    // 以前按「主条 / npc / npc2 / 副条」名单清，lane_npc、lane_npc2、lane_cap 不在名单里，
    // 演示关掉后它们还挂着上一句，框和字都不走，只能重启程序。
    public static void ClearDemoAll()
    {
        var all = new List<Hud>();
        foreach (var x in AllHuds()) all.Add(x);
        if (PoliceCapHud != null) all.Add(PoliceCapHud);
        var seen = new List<Hud>();
        foreach (var x in all)
        {
            if (x == null || seen.Contains(x)) continue;
            seen.Add(x);
            try { x.PreviewForce = false; } catch { }
            try { x.ShowCaption("", "", 0); } catch { }
            try { x.SetVisible(false); } catch { }
            try { x.SyncVisibleFromStyle(); } catch { }
            try { x.Render(); } catch { }
        }
    }

    void SetClickThrough(bool through)
    {
        try
        {
            int ex = Win32.GetWindowLong(Handle, Win32.GWL_EXSTYLE);
            if (through) ex |= Win32.WS_EX_TRANSPARENT;
            else ex &= ~Win32.WS_EX_TRANSPARENT;
            Win32.SetWindowLong(Handle, Win32.GWL_EXSTYLE, ex);
        }
        catch { }
    }

    // 演示卡的「一条条报过来」：每 1.2 秒多一行信息，走满 5 步停在满卡
    static System.Windows.Forms.Timer DemoFillTimer;
    public static void StartDemoFill()
    {
        StopDemoFill();
        var t = new System.Windows.Forms.Timer { Interval = 1200 };
        t.Tick += (s, e) =>
        {
            try
            {
                var ph = PoliceHud;
                if (ph == null || !ph.DemoStatusOn) { StopDemoFill(); return; }
                if (demoFill >= 7) { StopDemoFill(); return; }   // 塞满了就停，别一直空推
                ph.DemoFillStep();
            }
            catch { StopDemoFill(); }
        };
        DemoFillTimer = t;
        t.Start();
    }
    public static void StopDemoFill()
    {
        if (DemoFillTimer != null) { try { DemoFillTimer.Stop(); DemoFillTimer.Dispose(); } catch { } DemoFillTimer = null; }
    }

    public static void ToggleLayout()
    {
        LayoutEdit = !LayoutEdit;
        // 布局要铺样例：游戏不在（整块 HUD 收着）时也先把 HUD 放出来，否则样例全被收起状态拦住，
        // 按 Shift+F5 看起来毫无反应。退出时还原成进来之前的样子。
        if (LayoutEdit) { layoutPrevHidden = UserHidden; UserHidden = false; }
        else { UserHidden = layoutPrevHidden; }
        // 进出布局顺带开关 Ctrl+Z：进来按下就开始记，出去立刻放开，不占别人的撤销键
        try { RegisterUndoKey(LayoutEdit); } catch { }
        UndoStack.Clear();
        if (LayoutEdit)
        {
            // 自由布局就是「能随便摆位置的多路字幕演示」：主条、路人（两条）、警用卡片、
            // 警用副条、歌词面板全都贴一句样例放出来，每条给不一样的话和说话人，
            // 才分得清哪个框是哪一路。
            LayoutFeeding = true;       // 下面这一串 ShowCaption 是布局自己在喂样例，别拦
            PreviewOwnerVisible = true;
            PreviewAdjust(true, true);
            EnsureLane("npc", Style.SubSize, Style.NpcPos);
            // 警用那条「车队车道」已经停用了（警电台北上现在走警情卡片 + 额外普通字幕条，
            // 已经整个删掉了），这里不再建它，免得布局里多出一条实际用不到的框
            if (Style.MultiLane) EnsureLane("npc2", Style.SubSize, Style.NpcPos);
            long until = Worker.NowUs() + 3600000000L;
            // 主条也换成「这是主字幕」的样例：原来那句写的是「拖滑块」，布局里其实是拖框，文案对不上
            var main = Current;
            if (main != null)
            {
                main.PreviewForce = true;
                main.ShowCaption("This is the main subtitle. Drag it anywhere you like.",
                                 "这是主字幕样例，拖到任意位置都行。", until, "电台");
            }
            var n = Lane("npc");
            if (n != null)
            {
                n.PreviewForce = true; n.SetVisible(true);
                n.ShowCaption("Man, this city gets weirder every day. Did you see that guy?",
                              "老兄，这城一天比一天邪门，你看见那家伙没有？", until, "路人");
            }
            var n2 = Lane("npc2");
            if (n2 != null)
            {
                n2.PreviewForce = true; n2.SetVisible(true);
                n2.ShowCaption("Sorry, my mistake. Carry on.",
                               "抱歉，我认错人了，你们继续。", until, "路人");
            }
            try { PreviewMusic(true); } catch { }

            // 警用副条最多三条（叠放模式）：布局里把第 2、3 条也建出来各喂一句，
            // 否则屏上永远只有 PoliceExtraHud 那一条，看不出叠放时的间距和顺序
            for (int slot = 1; slot <= 2; slot++)
            {
                try
                {
                    var ex = (slot < ExtraLanes.Count && ExtraLanes[slot] != null)
                        ? ExtraLanes[slot] : EnsureExtraLane(slot, Style.SubSize, Style.SubPos);
                    if (ex != null)
                    {
                        ex.PreviewForce = true;
                        ex.SetVisible(true);
                        ex.ShowCaption(PreviewPolEn, PreviewPolZh + "（第 " + (slot + 1) + " 条）", until, "调度中心");
                    }
                }
                catch { }
            }

            // 「与卡片分离」那条在布局里也得有框可拖：没建过就先建出来（它平时是跟着警情渲染才出现的）
            if (Style.PoliceCapSplit && PoliceCapHud == null)
            {
                try { PoliceCapHud = EnsureLane("cap", Style.SubSize, Style.SubPos); } catch { }
            }
            // 布局模式不看开关：所有字幕条一律拉出来，关掉的那几路也临时给一条样例。
            // 不然关着的框根本不出现，既拖不了，也看不出它到底多宽、和别条挤不挤。
            foreach (var x in AllHuds())
            {
                try
                {
                    x.PreviewForce = true;
                    x.SetVisible(true);
                    if (x.PoliceMode == 1 && !x.HasRealStatus) { try { x.EnterDemoStatus(); } catch { } }
                    if (((x.line1 ?? "") + (x.line2 ?? "")).Length == 0)
                    {
                        bool pol = x.PoliceMode != 0;
                        string spk = pol ? "调度中心" : ((x.LaneKind == "npc" || x.LaneKind == "npc2") ? "路人" : "电台");
                        x.ShowCaption(pol ? PreviewPolEn : PreviewEn, pol ? PreviewPolZh : PreviewZh, until, spk);
                    }
                }
                catch { }
            }

            // 卡片从头长起：先只有头部，再按「位置 → 载具 → 嫌犯 → 外观 → 支援」一条条加满
            StartDemoFill();
            LayoutFeeding = false;      // 样例喂完了，之后真字幕不许再把它们顶掉
        }
        else
        {
            LayoutFeeding = false;
            PreviewAdjust(false, false);
            StopDemoFill();
            GuideForm.HideGuide();
            try { PreviewMusic(false); } catch { }
            foreach (var x in Lanes) { if (x != null) { x.PreviewForce = false; try { x.ShowCaption("", "", 0); } catch { } } }
            // 布局里给副条 2、3 喂的样例也得撤掉，否则它们挂着假句子，真字幕反而推不进来
            foreach (var x in ExtraLanes) { if (x != null) { x.PreviewForce = false; try { x.ShowCaption("", "", 0); } catch { } } }
            // 上面两份名单只覆盖主条 / npc / 副条，lane_npc、lane_npc2、lane_cap 这些独立窗口
            // 不在里面，退出布局后它们还挂着样例（框也一起留着）。这里统一清一遍并重画。
            ClearDemoAll();
        }
        // 退出布局不能只 SetClickThrough + Render：Render 只换位图，既不动 z-order，
        // 也不改「这条到底该不该显示」的逻辑开关。布局里拖过框之后，真字幕再来时
        // 只要撞上 ShowCaption 的防抖分支（同句 / 缩水版直接 return），窗口就一直是
        // 旧状态，屏幕上看着就是「识别到了却不出、得手动开关一下」。
        foreach (var x in AllHuds())
        {
            try
            {
                x.SetClickThrough(!LayoutEdit);
                if (!LayoutEdit)
                {
                    x.PreviewForce = false;        // 布局样例到此为止，别再压着真字幕
                    x.SyncVisibleFromStyle();      // 按当前设置重算该不该显示
                }
                x.Render();
                Log("layout exit lane=" + x.LaneKey + " vis=" + x.IsShownNow + " ink=" + (x.HasInk ? 1 : 0)
                    + " cap=" + Style.CaptionsOn + " uh=" + UserHidden + " want=" + (LaneWanted(x.LaneKind) ? 1 : 0));
            }
            catch { }
        }
        if (!LayoutEdit) ReassertTop(true);
        try { MusicHud.SetLayoutClickThrough(!LayoutEdit); if (MusicHud.Current != null) MusicHud.Current.Render(); } catch { }
        Log("layout " + (LayoutEdit ? "on 左键拖动 / 右键上下缩放 / 滚轮缩放 / 双击复位" : "off"));
        foreach (var x in AllHuds())
        {
            try
            {
                var fp = Style.FreeOf(x.LaneKey);
                Log("layout lane=" + x.LaneKey + " rect=" + x.AppliedRect
                    + " free=" + (fp.HasValue ? (fp.Value.X + "," + fp.Value.Y) : "default")
                    + " zoom=" + Style.ZoomOf(x.LaneKey) + "%");
            }
            catch { }
        }
        try
        {
            var mh = MusicHud.Current;
            if (mh != null) Log("layout lane=music rect=" + mh.AppliedRect + " zoom=" + Style.ZoomOf("music") + "%");
        }
        catch { }
        if (!LayoutEdit && LayoutSaved != null) { try { LayoutSaved(); } catch { } }
    }

    // ---------------- 布局撤销（Ctrl+Z，只在布局模式里注册） ----------------
    // 每次松手把「拖之前」的位置/缩放压进栈，Ctrl+Z 弹一个还原。
    // 只在布局模式期间占用 Ctrl+Z，退出布局就注销，不会抢别的软件的撤销键。
    static readonly List<string> UndoStack = new List<string>();
    const int UNDO_HOTKEY_OFF = 8;

    static void RegisterUndoKey(bool on)
    {
        try
        {
            Hud h = null;
            for (int i = 0; i < Lanes.Count; i++) if (Lanes[i] != null) { h = Lanes[i]; break; }
            if (h == null) return;
            if (on) Win32.RegisterHotKey(h.Handle, HOTKEY_ID + UNDO_HOTKEY_OFF, Win32.MOD_CONTROL | Win32.MOD_NOREPEAT, 0x5A /*Z*/);
            else Win32.UnregisterHotKey(h.Handle, HOTKEY_ID + UNDO_HOTKEY_OFF);
        }
        catch { }
    }

    void PushUndo(int l, int t, int w)
    {
        try
        {
            UndoStack.Add(LaneKey + "|" + l + "|" + t + "|" + Math.Max(1, w) + "|" + Style.ZoomOf(LaneKey));
            if (UndoStack.Count > 40) UndoStack.RemoveAt(0);
            Log("[拖动] 记一步可撤回 lane=" + LaneKey + " at=(" + l + "," + t + ") w=" + w);
        }
        catch { }
    }

    public static void UndoLayout()
    {
        if (!LayoutEdit) return;
        if (UndoStack.Count == 0) { Log("[撤回] 没有可撤回的改动"); return; }
        int idx = UndoStack.Count - 1;
        string s = UndoStack[idx];
        UndoStack.RemoveAt(idx);
        string[] p = s.Split('|');
        if (p.Length < 5) return;
        int l, t, w, z;
        if (!int.TryParse(p[1], out l) || !int.TryParse(p[2], out t)
            || !int.TryParse(p[3], out w) || !int.TryParse(p[4], out z)) return;
        string lane = p[0];
        if (lane == "music")
        {
            // 歌词面板是另一个窗口类，单独还原
            try
            {
                var mh = MusicHud.Current;
                if (mh != null)
                {
                    Style.SetZoom("music", z);
                    int mh2 = Math.Max(1, mh.Height);
                    Style.SetFree("music", l + w / 2, t + mh2 / 2);
                    mh.Render();
                    Log("[撤回] lane=music -> (" + l + "," + t + ") w=" + w + " zoom=" + z + "%");
                }
            }
            catch { }
            if (LayoutSaved != null) { try { LayoutSaved(); } catch { } }
            return;
        }
        Hud h = null;
        foreach (var x in AllHuds()) { if (x != null && x.LaneKey == lane) { h = x; break; } }
        if (h == null) { Log("[撤回] 找不到 lane=" + lane); return; }
        h.UndoTo(l, t, w, z);
        if (LayoutSaved != null) { try { LayoutSaved(); } catch { } }
    }

    void UndoTo(int l, int t, int w, int z)
    {
        try
        {
            Style.SetZoom(LaneKey, z);
            int zu = Style.ZoomOf(LaneKey);
            int puL = (int)Math.Round(destPadL * zu / 100.0), puR = (int)Math.Round(destPadR * zu / 100.0);
            int puT = (int)Math.Round(destPadT * zu / 100.0), puB = (int)Math.Round(destPadB * zu / 100.0);
            int cuW = Math.Max(1, w - puL - puR), cuH = Math.Max(1, appliedH - puT - puB);
            WritePos(l, t, puL, puT, cuW, cuH);
            appliedLeft = l; appliedTop = t;
            dragMove = dragSize = false;
            ApplyStyle();
            Render();
            Log("[撤回] lane=" + LaneKey + " -> (" + l + "," + t + ") w=" + w + " zoom=" + z + "%");
        }
        catch { }
    }

    // 位置写回：两条路人车道各记各的，拖哪条就记哪条（替换进来的字幕也沿用这条车道的位置）
    void WritePos(int nx, int ny, int pl, int pt, int cw, int chh)
    {
        string k = LaneKey;
        Style.SetFree(k, nx + pl + cw / 2, ny + pt + chh / 2);
        // 边锚同时记下「拖动那一帧的内容宽 + 内容高」：宽给左右对齐用，高给上下居中用
        try { Style.SetEdge(k, nx + pl, ny + pt, cw, chh); } catch { }
    }

    // 拖动中的定位 + 参考线吸附。MouseMove 和静止计时器都走这里：
    // 鼠标停住不动就没有 MouseMove 事件，光靠事件永远等不到那 1 秒。
    void DragApply()
    {
        if (!dragLoggedOnce)
        {
            dragLoggedOnce = true;
            try { Log("[拖动] lane=" + LaneKey + " from=(" + dragWinLeft + "," + dragWinTop + ") size=" + appliedW + "x" + appliedH); } catch { }
        }
        Point cur = Cursor.Position;
        int dx = cur.X - dragFrom.X, dy = cur.Y - dragFrom.Y;
        // 拖动只挪窗口，不重画：每动一下就重画会闪，而且很吃 CPU。
        // 内容（含虚线框）已经在位图里，跟着窗口一起走就行。
        // 多屏：边界按整个桌面算，可以拖到别的显示器上
        var vs = Style.VirtualBounds();
        int vl = vs.Left - Style.OffXFor(LaneKey), vt = vs.Top - Style.OffYFor(LaneKey);
        int nx = dragWinLeft + dx, ny = dragWinTop + dy;
        if (nx < vl + 60 - appliedW) nx = vl + 60 - appliedW;
        if (nx > vl + vs.Width - 60) nx = vl + vs.Width - 60;
        if (ny < vt) ny = vt;
        if (ny > vt + vs.Height - 40) ny = vt + vs.Height - 40;

        // 参考线吸附：屏幕左右/上下中线。只靠近不吸，得在线上停满 1 秒才吸，
        // 不然拖的时候每次路过中心都被“粘”一下，反而没法微调。
        try
        {
            var scrD = Screen.FromPoint(cur);
            int midXg = scrD.Bounds.Left + scrD.Bounds.Width / 2;
            int midYg = scrD.Bounds.Top + scrD.Bounds.Height / 2;
            int offX = Style.OffXFor(LaneKey), offY = Style.OffYFor(LaneKey);
            // 对齐要看「字」的中心，不是窗口框的中心：这条车道左右留白不一定一样，
            // 按窗口中心吸到屏幕中线，字就会偏出去一截（看着像被挤到左边）。
            int z0 = Style.ZoomOf(LaneKey);
            int pl0 = (int)Math.Round(destPadL * z0 / 100.0), pr0 = (int)Math.Round(destPadR * z0 / 100.0);
            int pt0 = (int)Math.Round(destPadT * z0 / 100.0), pb0 = (int)Math.Round(destPadB * z0 / 100.0);
            int cw0 = Math.Max(1, appliedW - pl0 - pr0), ch0 = Math.Max(1, appliedH - pt0 - pb0);
            int cenX = nx + offX + pl0 + cw0 / 2, cenY = ny + offY + pt0 + ch0 / 2;
            const int SNAP_PX = 18;
            long tNow = Worker.NowUs();
            bool nv0 = Math.Abs(cenX - midXg) <= SNAP_PX;
            bool nh0 = Math.Abs(cenY - midYg) <= SNAP_PX;
            if (nv0)
            {
                if (!guideNearV) { guideNearV = true; guideNearVFrom = tNow; }
                else if (!guideSnapV && tNow - guideNearVFrom >= 1000000L) guideSnapV = true;
            }
            else { guideNearV = false; guideSnapV = false; }
            if (nh0)
            {
                if (!guideNearH) { guideNearH = true; guideNearHFrom = tNow; }
                else if (!guideSnapH && tNow - guideNearHFrom >= 1000000L) guideSnapH = true;
            }
            else { guideNearH = false; guideSnapH = false; }
            if (guideSnapV) nx = midXg - offX - pl0 - cw0 / 2;
            if (guideSnapH) ny = midYg - offY - pt0 - ch0 / 2;
            if (GuideForm.Cur != null) GuideForm.Cur.UpdateLines(midXg, midYg, guideNearV, guideNearH, guideSnapV, guideSnapH);
        }
        catch { }

        if (nx == appliedLeft && ny == appliedTop) return;
        appliedLeft = nx; appliedTop = ny;
        // 边拖边把锚点写成当前位置：警用副条每次重绘都按锚点定位，
        // 只靠窗口挪位不写锚点，中途任何一个刷新都会把它拽回旧位置，看着就是来回抽。
        // 锚点存的是「字」的中心，留白不计在内，和 LayoutDestFor 的算法对齐
        try
        {
            int z1 = Style.ZoomOf(LaneKey);
            int pl1 = (int)Math.Round(destPadL * z1 / 100.0), pr1 = (int)Math.Round(destPadR * z1 / 100.0);
            int pt1 = (int)Math.Round(destPadT * z1 / 100.0), pb1 = (int)Math.Round(destPadB * z1 / 100.0);
            int cw1 = Math.Max(1, appliedW - pl1 - pr1), ch1 = Math.Max(1, appliedH - pt1 - pb1);
            WritePos(nx, ny, pl1, pt1, cw1, ch1);
        }
        catch { }
        try
        {
            // 只挪位置，不动 Z 序：每帧都带 HWND_TOPMOST 会把窗口重新插一遍顶层，
            // 4K 下一拖一片窗口重排，手就发黏。窗口本身已经是 TopMost，不需要再提一次。
            Win32.SetWindowPos(Handle, IntPtr.Zero, nx + Style.OffXFor(LaneKey), ny + Style.OffYFor(LaneKey), 0, 0,
                Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_NOZORDER);
        }
        catch { }
    }

    System.Windows.Forms.Timer dragTimer;

    void AttachLayoutMouse()
    {
        MouseDown += (s, e) =>
        {
            if (!LayoutEdit) return;
            dragFrom = Cursor.Position;
            dragZoom = Style.ZoomOf(LaneKey);
            // 以“当前这块实际贴在屏幕上的位置”为起点，拖的时候只挪窗口
            dragWinLeft = appliedLeft;
            dragWinTop = appliedTop;
            dragMove = e.Button == MouseButtons.Left;
            dragSize = e.Button == MouseButtons.Right;
            guideNearV = guideNearH = guideSnapV = guideSnapH = false;
            dragLoggedOnce = false;
            dragLastUs = 0;
            if (dragMove)
            {
                try
                {
                    var sc0 = Screen.FromPoint(Cursor.Position);
                    GuideForm.ShowAt(sc0.Bounds.Left + sc0.Bounds.Width / 2, sc0.Bounds.Top + sc0.Bounds.Height / 2);
                }
                catch { }
                // 鼠标停住不动就没有 MouseMove，1 秒判定得靠这个 60ms 的定时器
                if (dragTimer == null)
                {
                    dragTimer = new System.Windows.Forms.Timer();
                    dragTimer.Interval = 60;
                    dragTimer.Tick += (ts, te) =>
                    {
                        try { if (LayoutEdit && dragMove) DragApply(); } catch { }
                    };
                }
                try { dragTimer.Start(); } catch { }
            }
        };
        MouseMove += (s, e) =>
        {
            if (!LayoutEdit || (!dragMove && !dragSize)) return;
            // 高回报率鼠标一秒能报上千次，每次挪窗口会把消息泵灌满：手一抖就一卡一卡，
            // 歌词那边的定时器也排不上队。一帧最多挪一次（~120Hz），剩下的交给 60ms 的 dragTimer 兜底。
            long nowMv = Worker.NowUs();
            if (nowMv - dragLastUs < 8000) return;
            dragLastUs = nowMv;
            Point cur = Cursor.Position;
            int dx = cur.X - dragFrom.X, dy = cur.Y - dragFrom.Y;
            if (dragMove)
            {
                DragApply();
            }
            else
            {
                // 缩放到 3% 才重画一次，免得每挪一像素就重排一遍
                int hgt = Math.Max(80, appliedH);
                int nz = dragZoom + (int)Math.Round(dy * 100f / hgt * 1.6f);
                if (Math.Abs(nz - Style.ZoomOf(LaneKey)) < 3) return;
                Style.SetZoom(LaneKey, nz);
                try { Render(); } catch { }
            }
        };
        MouseUp += (s, e) =>
        {
            if (!dragMove && !dragSize) return;
            // 节流可能把最后半个像素吃掉，松手时按当前鼠标位置补一帧，别停在早 8ms 的地方
            if (dragMove) { try { DragApply(); } catch { } }
            // 先记下「这一下之前」的位置，Ctrl+Z 就回到这里
            PushUndo(dragWinLeft, dragWinTop, appliedW);
            if (dragMove)
            {
                // 松手才记位置 + 重画一次（把虚线框画到最终位置，顺便校正尺寸）
                int zz = Style.ZoomOf(LaneKey);
                int pzL = (int)Math.Round(destPadL * zz / 100.0), pzR = (int)Math.Round(destPadR * zz / 100.0);
                int pzT = (int)Math.Round(destPadT * zz / 100.0), pzB = (int)Math.Round(destPadB * zz / 100.0);
                int czW = Math.Max(1, appliedW - pzL - pzR), czH = Math.Max(1, appliedH - pzT - pzB);
                WritePos(appliedLeft, appliedTop, pzL, pzT, czW, czH);
                // 拖到别的显示器松手：把坐标换到那块屏的坐标系并钉住，不然窗口会画到桌面外
                try { Style.RebaseLane(LaneKey, Screen.FromPoint(Cursor.Position)); } catch { }
                // 拖到别的屏松手了：按那块屏的分辨率重算字号，再重绘一帧，
                // 不然要等下一个触发点（新字幕/改设置）才会变过来，中间一直用旧比例
                try { ApplyStyle(); } catch { }
                dragMove = false;      // 先放开拖动锁，Render 才会按刚写下的锚点定位
                try { Render(); } catch { }
            }
            dragMove = dragSize = false;
            guideNearV = guideNearH = guideSnapV = guideSnapH = false;
            try { if (dragTimer != null) dragTimer.Stop(); } catch { }
            GuideForm.HideGuide();
            Point? a = Style.FreeOf(LaneKey);
            Log("layout " + LaneKey + " free=" + (a.HasValue ? (a.Value.X + "," + a.Value.Y) : "default") + " zoom=" + Style.ZoomOf(LaneKey));
            if (LayoutSaved != null) { try { LayoutSaved(); } catch { } }
        };
        MouseWheel += (s, e) =>
        {
            if (!LayoutEdit) return;
            Style.SetZoom(LaneKey, Style.ZoomOf(LaneKey) + (e.Delta > 0 ? 5 : -5));
            try { Render(); } catch { }
            if (LayoutSaved != null) { try { LayoutSaved(); } catch { } }
        };
        DoubleClick += (s, e) =>
        {
            if (!LayoutEdit) return;
            // 双击只做一件事：在「贴左 / 贴右」之间来回切。
            // 不再顺手把位置恢复成默认——只换水平那边，垂直位置原样保留，
            // 手动调过的高度不会被抹掉。卡片类没有左右概念，双击什么也不干。
            bool isSub = (LaneKey == "main" || LaneKey == "lane_police" || LaneKey.StartsWith("lane_npc"));
            if (!isSub) return;
            bool npc = LaneKey.StartsWith("lane_npc");
            string cur = npc ? Style.NpcSide : Style.SubSide;
            string nv = (cur == "left") ? "right" : "left";
            if (npc) Style.NpcSide = nv; else Style.SubSide = nv;
            int keepTop = appliedTop;
            Style.ClearLayout(LaneKey);
            Log("layout " + LaneKey + " toggle side=" + nv + " keepTop=" + keepTop);
            try { ApplyStyle(); } catch { }          // 按新的一边重排（水平过去，垂直先回默认）
            try { WritePos(appliedLeft, keepTop, 0, 0, appliedW, appliedH); } catch { }   // 再把垂直拽回原处
            try { Render(); } catch { }
            if (LayoutSaved != null) { try { LayoutSaved(); } catch { } }
        };
    }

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
    const string PreviewNpcZh = "老兄，这条街今天怎么这么多人，你也是来看热闹的？";
    const string PreviewNpcEn = "Man, why is this street so crowded today? You here for the show too?";

    // 警用预览喂样例：三块各自跟自己的开关走，所见即所得。
    // 卡片要假状态才画得出来，所以状态卡的开关也一起看。
    static void PreviewPoliceFeed()
    {
        var ph = PoliceHud;
        bool on = Style.PoliceOn;
        if (ph != null)
        {
            ph.PreviewForce = true;
            if (on && Style.PoliceStatusOn)
            {
                // 有真实快照就拿真卡预览：假卡的行数（支援芯片、有没有重大事件条）跟真卡不一样，
                // 一关预览卡片就会「跳」到另一个高度，用户看到的就是预览和实际位置对不上。
                if (!ph.DemoStatusOn && ph.HasRealStatus)
                {
                    try { ph.KeepStatusAlive(); } catch { }
                    Log("[预览] 警用卡片用真实快照（卡宽=" + ph.lastCardW + " 行=" + ph.lastCardRows + " chip=" + ph.lastCardChips + "）");
                }
                else if (ph.DemoStatusOn) { try { ph.RefreshDemoStatus(); } catch { } Log("[预览] 警用卡片保持当前填充步数"); }
                else { try { ph.EnterDemoStatus(); } catch { } Log("[预览] 警用卡片用假样例卡（没有真实快照）"); }
            }
            else { try { ph.ClearDemoStatus(); } catch { } }
            try
            {
                ph.SetVisible(true);
                if (on && Style.PoliceCapOn)
                    ph.ShowCaption(PreviewPolEn, PreviewPolZh, Worker.NowUs() + 900000000L, "调度中心");
                else
                    ph.ShowCaption("", "", 0);
            }
            catch { }
        }
        var xe = PoliceExtraHud;
        if (xe != null)
        {
            if (on && Style.PoliceExtra)
            {
                xe.PreviewForce = true;
                try { xe.SetVisible(true); xe.ShowCaption(PreviewPolEn, PreviewPolZh, Worker.NowUs() + 900000000L, "调度中心"); } catch { }
            }
            else
            {
                try { xe.PreviewForce = false; xe.ShowCaption("", "", 0); } catch { }
            }
        }
        if (!on || (!Style.PoliceStatusOn && !Style.PoliceCapOn && !Style.PoliceExtra))
            Log("[预览] 警用三块都关着，屏上不显示任何警用元素");
    }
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
        // 路人车道也要喂一条样例：不然「调路人」那半套滑块在屏上没有对应目标，
        // 看着就像和「调主条」调的是同一条
        Hud npcLane = null;
        if ((want & 1) != 0)
        {
            try { npcLane = EnsureLane("npc", Style.SubSize, Style.SubPos); } catch { }
            if (npcLane != null)
            {
                try
                {
                    npcLane.PreviewForce = true;
                    npcLane.SetVisible(true);
                    npcLane.ShowCaption(PreviewNpcEn, PreviewNpcZh, until, "路人");
                    npcLane.ApplyStyle();
                }
                catch { }
            }
        }
        // 预览里露哪几块，跟真实显示走同一套开关：预览和实际看到的必须一样，
        // 否则调位置调的是个假界面（关掉卡片后预览里还有卡片，就是对不上）
        if ((want & 2) != 0) PreviewPoliceFeed();
        if ((want & 1) == 0 && m != null)
        { m.PreviewForce = false; try { m.ShowCaption("", "", 0); } catch { } }
        if ((want & 1) == 0)
        {
            foreach (var kk in new string[] { "npc", "npc2", "npc3" })
            {
                var nl = Lane(kk);
                if (nl != null) { try { nl.PreviewForce = false; nl.ShowCaption("", "", 0); } catch { } }
            }
        }
        if ((want & 2) == 0 && PoliceHud != null)
        { PoliceHud.PreviewForce = false; try { PoliceHud.ClearDemoStatus(); } catch { } try { PoliceHud.ReleaseStatusAlive(); } catch { } try { PoliceHud.ShowCaption("", "", 0); } catch { } }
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
    // HUD 被主循环主动收起（跟随游戏、游戏已退出）时置上：这时的隐藏是「用户要它别出现」，
    // 不能被「真字幕来了自己点亮」那套逻辑推翻，否则不在游戏里也会自己冒字幕
    public static bool UserHidden;
    // 设置窗开着的时候，字幕框不再每秒抢一次置顶：否则拖动字幕框时它一直盖在设置面板上面，
    // 两个置顶窗互相顶，看着就是「字幕框和设置面板争屏幕顶部」
    public static bool SettingsOpen;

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
        if ((previewMask & 2) != 0) PreviewPoliceFeed();
    }

    // 调歌词时屏上给一条样例歌：把 demo 曲喂给歌词面板，拖字号/宽度/高低时它自己重排
    public static bool MusicPreviewOn;
    static System.Windows.Forms.Timer MusicDemoTimer;
    static int MusicDemoStep;

    // 预览里的歌得自己往前走，不然滚动动画永远看不到：每 2.6 秒推下一句
    public static void StartMusicDemo()
    {
        StopMusicDemo();
        if (MusicHud.Current == null) return;
        MusicDemoStep = 0;
        var t = new System.Windows.Forms.Timer();
        t.Interval = 2600;
        t.Tick += (s, e) =>
        {
            var mm = MusicHud.Current;
            if (mm == null) return;
            MusicDemoStep = (MusicDemoStep + 1) % 5;
            try { mm.SetMusic(Program.DemoMusic(MusicDemoStep), true); mm.ApplyStyle(); } catch { }
        };
        MusicDemoTimer = t;
        t.Start();
    }

    public static void StopMusicDemo()
    {
        if (MusicDemoTimer != null)
        {
            try { MusicDemoTimer.Stop(); MusicDemoTimer.Dispose(); } catch { }
            MusicDemoTimer = null;
        }
    }

    public static void PreviewMusic(bool on)
    {
        var m = MusicHud.Current;
        MusicPreviewOn = on;
        if (m == null) return;
        try
        {
            if (on)
            {
                // 布局/演示就是「把所有东西摆出来」，歌词总开关关着也得给样例，
                // 否则进 Shift+F5 这块面板根本不出现，位置没法调；退出时再按开关收回去
                m.PanelVisible = true;
                m.SetMusic(Program.DemoMusic(1), true);   // 演示快照
                m.ApplyStyle();
                StartMusicDemo();                          // 让它自己往下滚，才看得出换句动画
            }
            else
            {
                StopMusicDemo();
                // 退出布局：有真歌就把真歌还回去，别把整块歌词清空。
                // 歌词不跟游戏走——手里有歌就显示，没歌就收着，不看整体 HUD 是亮是暗。
                bool want = Style.MusicOn && m.realMusic != null && !Hud.UserHidden;
                if (m.realMusic != null) { m.PanelVisible = want; m.SetMusic(m.realMusic); }
                else m.SetMusic(null);
            }
        }
        catch { }
    }
    public bool IsPolice { get { return PoliceMode != 0; } }

    // 这条警用字幕此刻还挂着字吗（同一句被反复续期也算）：状态卡用它判断「播报还没停」
    public bool PoliceTalkingNow()
    {
        if (line1.Length == 0 && line2.Length == 0) return false;
        if (untilUs > 0 && Worker.NowUs() > untilUs + 400000) return false;
        return true;
    }

    public Hud(int size, string pos) : this(size, pos, 0) { }

    public Hud(int size, string pos, bool police) : this(size, pos, police ? 1 : 0) { }

    public Hud(int size, string pos, int policeMode)
    {
        PoliceMode = policeMode;
        bool police = policeMode != 0;
        if (policeMode == 0) Current = this;
        else if (policeMode == 2) { if (PoliceExtraHud == null) PoliceExtraHud = this; }
        else if (policeMode == 1) PoliceHud = this;
        else { /* 多线车道：登记交给 EnsureLane，构造时不知道自己是哪一路 */ }
        scale = Style.K(LaneKey);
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
            bool r6 = Win32.RegisterHotKey(Handle, HOTKEY_ID + 5, Win32.MOD_SHIFT | Win32.MOD_NOREPEAT, 0x75 /*F6 全部字幕演示*/);
            bool r7 = Win32.RegisterHotKey(Handle, HOTKEY_ID + 6, Win32.MOD_SHIFT | Win32.MOD_NOREPEAT, 0x74 /*F5 布局模式*/);
            bool r8 = RegisterNpcLock();
            Log("hotkey reg F8=" + r2 + " F9=" + r3 + " F10=" + r4 + " F11=" + r5 + " F6=" + r6 + " F5=" + r7 + " 聚焦钩子=" + r8);
            CreateTray();
        }
        AttachLayoutMouse();
        ApplyStyle();
        Log(string.Format("hud{0} created bounds={1} screen={2}x{3} handle={4}", police ? "(police)" : "", Bounds,
            Style.ScrBounds().Width, Style.ScrBounds().Height, Handle));
        Render();
    }

    // 取一条车道（没有就返回 null）
    public static Hud Lane(string kind)
    {
        for (int i = 0; i < Lanes.Count; i++)
            if (Lanes[i] != null && Lanes[i].LaneKind == kind) return Lanes[i];
        return null;
    }

    // 造/取一条车道。kind: npc / police / music
    public static Hud EnsureLane(string kind, int size, string pos)
    {
        var exist = Lane(kind);
        if (exist != null) return exist;
        var l = new Hud(size, pos, 3);
        l.LaneKind = kind;
        Lanes.Add(l);
        if (kind == "npc") NpcLaneHud = l;
        else if (kind == "police") PoliceLaneHud = l;
        l.ApplyStyle();
        return l;
    }

    // 这条车道还挂着字吗（没到期就算还挂着）
    public bool CaptionAlive
    {
        get
        {
            if (line1.Length == 0 && line2.Length == 0) return false;
            return untilUs <= 0 || untilUs > Worker.NowUs();
        }
    }
    public string CaptionZh { get { return line1; } }
    // 这条有没有字（"过期但还在宽限期"时字还在，算占着位置）
    public bool Blank { get { return line1.Length == 0 && line2.Length == 0; } }
    // 这条上一次换上"新句子"的时刻：到显示上限时按它挤掉最老的那条
    public long ShownUs;
    public int StackOff;    // 叠字时整条往下让的像素（0 = 最上面那条，即最新的一句）
    public string CaptionEn { get { return line2; } }

    // 警用叠字：老句还没消失又来新句时，给新句另起一条往上叠，而不是把老句顶掉
    // 同屏最多两条（police + police2）；第三条来的时候把先到期的那条拿来重用
    public static Hud PickStackLane(string kind, string zh, string en, int size, string pos)
    {
        var list = new List<Hud>();
        list.Add(Lane(kind));
        list.Add(Lane(kind + "2"));
        list.Add(Lane(kind + "3"));
        // 同一句重复下发：还在哪条就续哪条，别再开新的
        foreach (var l in list)
            if (l != null && l.CaptionZh == (zh ?? "") && l.CaptionEn == (en ?? "")) return l;
        // 有空条就用空条（优先靠下的原条）
        foreach (var l in list)
            if (l != null && !l.CaptionAlive) return l;
        // 还没建满三条：按 police2 → police3 的顺序补一条
        for (int i = 2; i <= 3; i++)
        {
            string nk = kind + i;
            if (Lane(nk) != null) continue;
            var made = EnsureLane(nk, size, pos);
            if (!LaneOrder.Contains(nk)) LaneOrder.Add(nk);
            try { made.SetVisible(Style.CaptionsOn && LaneWanted(nk)); made.ApplyStyle(); } catch { }
            return made ?? Lane(kind);
        }
        // 三条都还挂着（到显示上限了）：新的挤掉最老的那条
        Hud victim = null;
        foreach (var l in list)
            if (l != null && (victim == null || l.ShownUs < victim.ShownUs)) victim = l;
        return victim ?? Lane(kind);
    }

    // 路人车道的叠字：最多两条（npc + npc2）。老句还没消失又来新句时，新句另起一条往上叠；
    // 两条都在挂就挤掉先上屏的那条。同一句反复下发只续自己那条，不多开。
    public static Hud PickNpcLane(string zh, string en, int size, string pos)
    {
        var list = new List<Hud>();
        var a = Lane("npc"); var b = Lane("npc2");
        if (a != null) list.Add(a);
        if (b != null) list.Add(b);
        foreach (var l in list)
            if (l.CaptionZh == (zh ?? "") && l.CaptionEn == (en ?? "")) return l;
        foreach (var l in list)
            if (!l.CaptionAlive) return l;
        if (a != null && b == null)
        {
            var made = EnsureLane("npc2", size, pos);
            int at = LaneOrder.IndexOf("npc");
            if (!LaneOrder.Contains("npc2")) { if (at < 0) LaneOrder.Add("npc2"); else LaneOrder.Insert(at + 1, "npc2"); }
            try { made.SetVisible(Style.CaptionsOn && LaneWanted("npc2")); made.ApplyStyle(); } catch { }
            return made;
        }
        Hud victim = null;
        foreach (var l in list)
            if (victim == null || l.ShownUs < victim.ShownUs) victim = l;
        return victim ?? a;
    }

    // 警用普通条（牌匾旁边那条）的叠字：老句还挂着就来新句 → 往上另起一条，
    // 同屏最多三条，排满时新的挤掉最老的那条
    public static Hud PickExtraLane(string zh, string en, int size, string pos)
    {
        var list = new List<Hud>();
        for (int i = 0; i < 3; i++) list.Add(i < ExtraLanes.Count ? ExtraLanes[i] : null);
        foreach (var l in list)
            if (l != null && l.CaptionZh == (zh ?? "") && l.CaptionEn == (en ?? "")) return l;
        for (int i = 0; i < 3; i++)
        {
            if (list[i] != null && list[i].CaptionAlive) continue;
            if (list[i] == null) return EnsureExtraLane(i, size, pos);
            return list[i];
        }
        Hud victim = null;
        foreach (var l in list)
            if (l != null && (victim == null || l.ShownUs < victim.ShownUs)) victim = l;
        return victim ?? PoliceExtraHud;
    }

    public static Hud EnsureExtraLane(int slot, int size, string pos)
    {
        var l = new Hud(size, pos, 2);
        l.ExtraSlot = slot;
        while (ExtraLanes.Count <= slot) ExtraLanes.Add(null);
        ExtraLanes[slot] = l;
        try
        {
            l.SetVisible(Style.CaptionsOn && Style.PoliceOn && Style.PoliceExtra);
            l.ApplyStyle();
        }
        catch { }
        return l;
    }

    // 给警用普通条推一句：挑一条合适的（空条 / 同句续期 / 挤掉最老的）
    // 给警用普通条推一句：挑一条合适的（空条 / 同句续期 / 挤掉最老的）
    public static void ShowExtra(string src, string zh, long until, string spk)
    {
        ShowExtra(src, zh, until, spk, "");
    }

    public static void ShowExtra(string src, string zh, long until, string spk, string voice)
    {
        var t = PickExtraLane(zh, src, Style.SubSize, Style.SubPos) ?? PoliceExtraHud;
        if (t == null) return;
        if (t.SameText(zh, src)) return;          // 已经挂着同一句：不重绘，避免闪
        // 被挤掉的那条原来停在最下面，直接换字会先在原位闪一下（看着像叠字往下长）；
        // 先把它挪回最上面那条的位置，再在所有条都换完字之后立刻重排一次
        // （「替换最老」模式下槽位是固定的，不能归零，否则会在换字前先闪到顶层）
        if (Style.PoliceExtraStack) t.StackOff = 0;
        t.ShowCaption(src, zh, until, spk, voice);
        TickExtras();
    }
    // 这条字幕当前显示的就是这两句吗（演示/重贴时用来跳过无意义重绘）
    public bool SameText(string zh, string src)
    {
        string z = zh ?? "", s = src ?? "", n1, n2;
        if (z.Length == 0 && s.Length == 0) { n1 = n2 = ""; }
        else if (z.Length > 0 && s.Length > 0) { n1 = z; n2 = s; }
        else { n1 = z.Length > 0 ? z : s; n2 = ""; }
        return n1 == line1 && n2 == line2;
    }
    // 这条车道该显示吗（多线总开关 + 各自的分支开关）
    public static bool LaneWanted(string kind)
    {
        if (kind == "cap") return true;            // 卡片下字幕拆出来那条：开关归 PoliceCapOn 自己管
        if (!Style.MultiLane) return false;
        if (kind.StartsWith("npc")) return true;   // npc / npc2：路人的两条叠字
        if (kind.StartsWith("police")) return false;   // 警用车道已移除
        return false;
    }

    // 从主条往上，找出排在 self 之前、当前真正在显示的那一条（用于叠放）
    Hud PreviousLane()
    {
        Hud prev = Current;
        if (prev == this || prev == null || !prev.Visible || prev.Height <= 8) prev = null;
        foreach (var kind in LaneOrder)
        {
            var l = Lane(kind);
            if (l == null) continue;
            if (l == this) return prev;
            if (l.Visible && l.Height > 8) prev = l;
        }
        return prev;
    }

    // 主条之外的所有车道一起重新排版（开/关多线、改字号时调用）
    public static void ApplyLanes()
    {
        foreach (var kind in LaneOrder)
        {
            var l = Lane(kind);
            if (l == null) continue;
            try { l.SetVisible(Style.CaptionsOn && LaneWanted(kind)); l.ApplyStyle(); } catch { }
        }
    }

    // 警用普通条（含往上叠的那几条）跑一次刷新
    public static void TickExtras()
    {
        bool want = Style.CaptionsOn && Style.PoliceOn && Style.PoliceExtra;
        for (int i = 0; i < ExtraLanes.Count; i++)
        {
            var l = ExtraLanes[i];
            if (l == null) continue;
            try
            {
                if (!want && !l.PreviewForce) { l.SetVisible(false); continue; }
                // 已经清字的那条：归位 + 收起，别再画
                if (l.Blank)
                {
                    l.StackOff = 0;
                    l.Tick();
                    if (l.IsShownNow) l.SetVisible(false);
                    continue;
                }
                if (!l.IsShownNow) l.SetVisible(true);   // 看逻辑开关，不看窗口 Visible（窗口一直挂着）
                // 过期但还没清字（警用有 750ms 宽限）：保持原位重画，
                // 绝不能把 StackOff 归零再画——那会把它挪到最上面，压住最新那句
                // 只跑 Tick：内容没变时不必每 100ms 把整块 4K 位图重建一遍
                l.Tick();
            }
            catch { }
        }
        // 叠放：最新的一句落在最下一层，老句依次往上顶。还在宽限期里显示着的过期句也算占位，
        // 这样它清字之前别的条不会挤进它的槽位，避免「离场时和别的字幕重叠」
        var alive = new List<Hud>();
        for (int i = 0; i < ExtraLanes.Count; i++)
        {
            var l = ExtraLanes[i];
            if (l != null && !l.Blank && l.IsShownNow && l.Height > 8) alive.Add(l);
        }
        if (alive.Count == 0) return;
        // 两种排法：
        //  叠放（默认）：按上屏时间从老到新，新句落在最下层，老句依次往上顶，满三条后新的进来、最老的消失、整块上收一格；
        //  替换最老：槽位固定，按条目的先后排，满三条时新句直接把最老那条的字换掉，三行位置不动、不挪位。
        bool byTime = Style.PoliceExtraStack;
        for (int si = 0; si < alive.Count; si++)
        {
            int best = si;
            long bestT = byTime ? alive[si].ShownUs : alive[si].ExtraSlot;
            for (int sj = si + 1; sj < alive.Count; sj++)
            {
                long t = byTime ? alive[sj].ShownUs : alive[sj].ExtraSlot;
                if (t < bestT) { bestT = t; best = sj; }
            }
            if (best != si) { var tmp = alive[si]; alive[si] = alive[best]; alive[best] = tmp; }
        }
        int y = 0;
        for (int i = 0; i < alive.Count; i++)
        {
            try
            {
                if (alive[i].StackOff != y) { alive[i].StackOff = y; alive[i].ApplyStyle(); }   // 位置没变就不重画，避免抖
                y += alive[i].Height + _extraGap;
            }
            catch { }
        }
        if (StackLog)
        {
            string sig = "";
            for (int i = 0; i < alive.Count; i++)
                sig += alive[i].ExtraSlot + ":" + alive[i].StackOff + ":" + alive[i].Height + " ";
            if (sig != _lastStackSig)
            {
                _lastStackSig = sig;
                Log("stack " + sig.Trim() + " gap=" + _extraGap);
                string all = "";
                for (int i = 0; i < ExtraLanes.Count; i++)
                {
                    var q = ExtraLanes[i];
                    all += (q == null ? "[" + i + "]=null"
                        : "[" + i + "] slot=" + q.ExtraSlot + " blank=" + q.Blank + " vis=" + q.Visible
                          + " h=" + q.Height + " off=" + q.StackOff + " alive=" + q.CaptionAlive + " 「" + q.CaptionZh + "」") + " | ";
                }
                Log("lanes " + all);
            }
        }
    }
    static string _lastStackSig = "";
    // 叠字之间的竖向间距（像素，跟 Style 缩放走）
    static int _extraGap { get { return Math.Max(2, (int)(3 * Style.K())); } }

    public static void TickLanes()
    {
        foreach (var kind in LaneOrder)
        {
            var l = Lane(kind);
            if (l == null) continue;
            try { l.Tick(); } catch { }
        }
    }

    // 字幕字号/颜色/位置改动后重新排版
    public void ApplyStyle()
    {
        scale = Style.K(LaneKey);   // 分辨率/缩放变了（或换了显示器）这里会跟着重算
        AlphaPct = Style.ClampAlpha(PoliceMode == 1 ? Style.PoliceAlpha
            : (PoliceMode == 2 ? Style.PoliceExtraAlpha : (PoliceMode == 3 ? Style.NpcAlpha : Style.SubAlpha)));
        // 普通车道自己做排版（尺寸随文字走，位置跟着主字幕条堆），不走主条这套固定几何
        if (PoliceMode == 3) { Render(); return; }
        fontSize = (int)(Math.Max(8, Style.SubSize) * scale);
        // 警用卡片 / 警用额外条的位置和尺寸全部由各自的 RenderPlate / RenderExtraPolice 现算，
        // 这里先按主条几何摆一遍会让人看到“先跳到固定位置再归位”，所以直接交给 Render
        if (IsPolice) { Render(); return; }
        var scr = Style.ScrBoundsFor(LaneKey);
        int fw = Math.Min((int)(scr.Width * 0.82), (int)(1600 * scale));
        int fh = (int)(fontSize * 3.2f) + (int)(40 * scale);
        int dxSub = (int)Math.Round(scr.Width * Style.SubShiftX / 100f);
        int wantL = (scr.Width - fw) / 2 + dxSub;
        if (Style.SubSide == "left") wantL = dxSub;
        else if (Style.SubSide == "right") wantL = scr.Width - fw + dxSub;
        int subBase = (Style.SubPos == "top" ? (int)(60 * scale) : scr.Height - fh - (int)(140 * scale));
        int wantT = ShiftedTop(subBase, fh, scr.Height, Style.SubShiftY);
        wantL = Math.Max(-fw / 2, Math.Min(scr.Width - fw / 2, wantL));
        wantT = Math.Max(0, Math.Min(scr.Height - fh, wantT));
        if (PoliceMode == 1)
        {
            // 警情条叠在主字幕条外侧（下方字幕则放在它上面，上方字幕则放在它下面）
            var main = Current;
            int gap = (int)(10 * scale);
            if (main != null && main != this && main.Visible)
                wantT = Style.SubPos == "top" ? main.Top + main.Height + gap : main.Top - fh - gap;
            if (wantT < 0) wantT = 0;
        }
        // 和牌匾一样：只算逻辑坐标，尺寸直接设成缩放后的，窗口不会被挪两次（那两下就是闪）
        SizeToApplied(fw, fh, wantL, wantT);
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

    // 把 "Shift+F12" 这类字符串拆成 RegisterHotKey 要的修饰键 + 虚拟键
    static bool ParseHotkey(string s, out uint mods, out uint vk)
    {
        mods = 0; vk = 0;
        if (string.IsNullOrEmpty(s)) return false;
        foreach (var rawPart in s.Split('+'))
        {
            string p = rawPart.Trim();
            if (p.Length == 0) continue;
            if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase)) mods |= Win32.MOD_SHIFT;
            else if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || p.Equals("Control", StringComparison.OrdinalIgnoreCase)) mods |= Win32.MOD_CONTROL;
            else if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase)) mods |= Win32.MOD_ALT;
            else
            {
                Keys k;
                if (!Enum.TryParse<Keys>(p, true, out k) || k == Keys.None) return false;
                vk = (uint)k;
            }
        }
        return vk != 0;
    }

    static IntPtr mouseHook = IntPtr.Zero;
    static Win32.LowLevelMouseProc mouseProc;
    static int lockMouseBtn = 0;      // 1 = Mouse4（XBUTTON1）, 2 = Mouse5（XBUTTON2）
    // 聚焦键两组：[0] 步行 [1] 车上。1 右键 2 中键 3 Mouse4 4 Mouse5 0 = 用键盘
    static int[] focusMouseBtn = new int[] { 1, 1 };
    static uint[] focusVk = new uint[] { 0, 0 };
    static uint[] focusMods = new uint[] { 0, 0 };
    static int focusDownSrc;          // 当前是哪个键在按着（1 步行 / 2 车上），0 = 没按
    static IntPtr keyHook = IntPtr.Zero;
    static Win32.LowLevelKeyboardProc keyProc;
    static Hud lockTarget;            // 钩子是静态的，得知道回调谁
    static int rDownTick;             // 右键按下时刻，0 表示已松开
    static System.Windows.Forms.Timer holdTimer;           // 长按计时：按住够久才进聚焦
    static bool focusByHold;          // 这次聚焦是长按带起来的，松手时要一起收掉

    // ---------- 方位（左右 / 前后） ----------
    // 采集回调里每个包都算了 8 个声道的 RMS，这里换成两个比值存成时间序列。
    // pan：-1 全左 … 0 正中 … +1 全右；front：1 全在前 … 0 全在后
    const int PanN = 256;             // 256 × 20ms ≈ 5 秒
    static readonly object panLk = new object();
    static readonly long[] panT = new long[PanN];
    static readonly float[] panP = new float[PanN];
    static readonly float[] panF = new float[PanN];
    static int panI;
    static long panLastMs;

    public static void PushPan(float pan, float front)
    {
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (nowMs - panLastMs < 20) return;     // 每个音频包一次足够，别每帧写
        panLastMs = nowMs;
        lock (panLk)
        {
            panT[panI] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            panP[panI] = pan; panF[panI] = front;
            panI = (panI + 1) % PanN;
        }
    }

    // 最近 ms 毫秒内的方位均值；没数据返回 false
    static bool PanAvg(int ms, out float pan, out float front)
    {
        pan = 0f; front = 0f;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        float sp = 0f, sf = 0f; int n = 0;
        lock (panLk)
        {
            for (int i = 0; i < PanN; i++)
            {
                long ts = panT[i];
                if (ts == 0 || now - ts > ms) continue;
                sp += panP[i]; sf += panF[i]; n++;
            }
        }
        if (n == 0) return false;
        pan = sp / n; front = sf / n;
        return true;
    }

    // —— 音乐来源画像（照上游 2.2.5.2 的立体声不平衡过滤）——
    // imb：最近窗口里左右声道的电平差，取绝对值（dB）。
    // 玩家车内电台是平衡的立体声直通，左右差很小；街上、别人车里的音乐是 3D 定位
    // 音源，会明显偏一边。上游的判据就是「差超过 8 dB 判成不是玩家车内电台」。
    // dir：直达声道份额，只写日志，不参与判定。
    static readonly long[] envT = new long[PanN];
    static readonly float[] envImb = new float[PanN];
    static readonly float[] envDir = new float[PanN];
    static int envI;
    static long envLastMs;

    public static void PushMusicEnv(float imb, float direct)
    {
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (nowMs - envLastMs < 20) return;
        envLastMs = nowMs;
        lock (panLk)
        {
            envT[envI] = nowMs; envImb[envI] = imb; envDir[envI] = direct;
            envI = (envI + 1) % PanN;
        }
    }

    public static bool MusicEnvAvg(int ms, out float imb, out float direct)
    {
        imb = 0f; direct = 0f;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        float si = 0f, sd = 0f; int n = 0;
        lock (panLk)
        {
            for (int i = 0; i < PanN; i++)
            {
                long ts = envT[i];
                if (ts == 0 || now - ts > ms) continue;
                si += envImb[i]; sd += envDir[i]; n++;
            }
        }
        if (n == 0) return false;
        imb = si / n; direct = sd / n;
        return true;
    }

    // 超过 8 dB 立刻压掉；要翻回来得攒够 3 次（约 1.2 秒）新鲜的平衡证据。
    // 这和上游一样：抑制对当前这首持续，一两个包回到平衡不足以放开。
    const float MusicImbDb = 8f;
    static bool musicOwnBlocked;
    static int musicOwnGood;
    static long musicOwnTickMs;

    public static void MusicOwnReset() { musicOwnBlocked = false; musicOwnGood = 0; musicOwnTickMs = 0; }

    public static bool MusicOwnedNow()
    {
        float imb, direct;
        if (!MusicEnvAvg(500, out imb, out direct)) return !musicOwnBlocked;   // 没数据就保持现状
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (imb > MusicImbDb)
        {
            musicOwnBlocked = true;
            musicOwnGood = 0;
            musicOwnTickMs = nowMs;
            return false;
        }
        if (!musicOwnBlocked) return true;
        if (musicOwnTickMs != 0 && nowMs - musicOwnTickMs < 400) return false;
        musicOwnTickMs = nowMs;
        musicOwnGood++;
        if (musicOwnGood >= 3) { musicOwnBlocked = false; musicOwnGood = 0; return true; }
        return false;
    }

    static bool focusOn;
    static float focusPan, focusFront;
    static long focusUs;
    static long focusDrop;

    // 右键短按：开 / 关聚焦
    public void ToggleFocus()
    {
        if (focusOn)
        {
            focusOn = false;
            Log("focus off");
            return;
        }
        float p, f;
        if (!PanAvg(500, out p, out f)) { Log("focus: 最近没有采集数据"); return; }
        focusPan = p; focusFront = f; focusOn = true; focusUs = Worker.NowUs(); focusDrop = 0;
        Log("focus on pan=" + p.ToString("0.00") + " front=" + f.ToString("0.00"));
    }

    // 右键按住：320ms 后如果还没松，就进聚焦（跟游戏的长按动作对齐）
    static void HoldBegin()
    {
        if (holdTimer == null)
        {
            holdTimer = new System.Windows.Forms.Timer { Interval = 320 };
            holdTimer.Tick += (s, e) =>
            {
                holdTimer.Stop();
                if (rDownTick == 0) return;      // 已经松开，不当长按
                var h = lockTarget ?? Hud.Current;
                if (h != null && !focusOn) { h.ToggleFocus(); focusByHold = focusOn; }
            };
        }
        holdTimer.Stop();
        holdTimer.Start();
    }

    // 松开右键：退出长按聚焦
    static void HoldEnd()
    {
        rDownTick = 0;
        if (holdTimer != null) holdTimer.Stop();
        if (focusOn && focusByHold)
        {
            var h = lockTarget ?? Hud.Current;
            if (h != null) h.ToggleFocus();
            focusByHold = false;
        }
    }

    // 这句方位对不对得上聚焦目标
    static bool FocusAllows()
    {
        float p, f;
        if (!PanAvg(250, out p, out f)) return true;      // 没数据就不拦
        // 基准是进入时目标所在的位置（观察模式里稳定在画面 55% 左右，略偏右）
        // 窗口跟着它走，两侧容差一样宽，所以不会变成一边松一边紧
        if (Math.Abs(p - focusPan) > 0.34f || f < 0.55f)
        {
            focusDrop++;
            return false;
        }
        return true;
    }

    // 按当前配置装聚焦键的钩子：鼠标键走鼠标钩子，键盘键再加一个键盘钩子
    bool InstallFocusHooks()
    {
        ParseFocusKey(Style.FocusKey, 0);
        ParseFocusKey(string.IsNullOrEmpty(Style.FocusKeyCar) ? Style.FocusKey : Style.FocusKeyCar, 1);
        focusDownSrc = 0;
        UninstallKeyHook();
        InstallMouseHook();                 // 不吞消息，常驻无害
        if (focusVk[0] != 0 || focusVk[1] != 0) return InstallKeyHook();
        return mouseHook != IntPtr.Zero;
    }

    // 只负责装方位聚焦键的钩子（锁定说话人整套已移除）
    public bool RegisterNpcLock()
    {
        try { Win32.UnregisterHotKey(Handle, HOTKEY_ID + 7); } catch { }   // 清掉旧版本可能还占着的键
        lockTarget = this;
        return InstallFocusHooks();
    }

    bool InstallMouseHook()
    {
        if (mouseHook != IntPtr.Zero) return true;
        mouseProc = MouseHookProc;      // 存静态字段，别让委托被回收
        mouseHook = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, mouseProc, Win32.GetModuleHandle(null), 0);
        int err = Marshal.GetLastWin32Error();
        Log("npc lock mouse hook=" + (mouseHook != IntPtr.Zero) + " btn=" + lockMouseBtn + " err=" + err);
        try
        {
            System.IO.File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "npc-lock.log"),
                DateTime.Now.ToString("HH:mm:ss.fff") + " hook=" + (mouseHook != IntPtr.Zero) + " btn=" + lockMouseBtn + " err=" + err + "\r\n");
        }
        catch { }
        return mouseHook != IntPtr.Zero;
    }

    static void ParseFocusKey(string s, int idx)
    {
        focusMouseBtn[idx] = 1; focusVk[idx] = 0; focusMods[idx] = 0;      // 空值回默认右键
        if (string.IsNullOrEmpty(s)) return;
        string k = s.Trim();
        if (k.Equals("RButton", StringComparison.OrdinalIgnoreCase) || k.Equals("Mouse2", StringComparison.OrdinalIgnoreCase)) { focusMouseBtn[idx] = 1; return; }
        if (k.Equals("MButton", StringComparison.OrdinalIgnoreCase) || k.Equals("Mouse3", StringComparison.OrdinalIgnoreCase)) { focusMouseBtn[idx] = 2; return; }
        if (k.Equals("Mouse4", StringComparison.OrdinalIgnoreCase) || k.Equals("XButton1", StringComparison.OrdinalIgnoreCase)) { focusMouseBtn[idx] = 3; return; }
        if (k.Equals("Mouse5", StringComparison.OrdinalIgnoreCase) || k.Equals("XButton2", StringComparison.OrdinalIgnoreCase)) { focusMouseBtn[idx] = 4; return; }
        uint mods, vk;
        if (ParseHotkey(k, out mods, out vk) && vk != 0) { focusMouseBtn[idx] = 0; focusVk[idx] = vk; focusMods[idx] = mods; return; }
        focusMouseBtn[idx] = 1;
    }

    bool InstallKeyHook()
    {
        if (keyHook != IntPtr.Zero) return true;
        keyProc = KeyboardHookProc;
        keyHook = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, keyProc, Win32.GetModuleHandle(null), 0);
        Log("focus keyboard hook=" + (keyHook != IntPtr.Zero) + " vk=" + focusVk[0] + "/" + focusVk[1]);
        return keyHook != IntPtr.Zero;
    }

    void UninstallKeyHook()
    {
        if (keyHook == IntPtr.Zero) return;
        try { Win32.UnhookWindowsHookEx(keyHook); } catch { }
        keyHook = IntPtr.Zero;
        keyProc = null;
    }

    static bool ModsDown(int idx)
    {
        uint m = focusMods[idx];
        if ((m & Win32.MOD_SHIFT) != 0 && (Win32.GetAsyncKeyState(0x10) & 0x8000) == 0) return false;
        if ((m & Win32.MOD_CONTROL) != 0 && (Win32.GetAsyncKeyState(0x11) & 0x8000) == 0) return false;
        if ((m & Win32.MOD_ALT) != 0 && (Win32.GetAsyncKeyState(0x12) & 0x8000) == 0) return false;
        return true;
    }

    static void FocusDown(int src)
    {
        if (focusDownSrc != 0) return;            // 已经有一个键按着，别重进
        focusDownSrc = src;
        rDownTick = Environment.TickCount == 0 ? 1 : Environment.TickCount;
        var h2 = lockTarget ?? Hud.Current;
        if (h2 != null) { try { h2.BeginInvoke((Action)HoldBegin); } catch { } }
    }

    static void FocusUp(int src)
    {
        if (focusDownSrc != src) return;          // 另一个键的抬起，不算
        focusDownSrc = 0;
        var h2 = lockTarget ?? Hud.Current;
        if (h2 != null) { try { h2.BeginInvoke((Action)HoldEnd); } catch { } }
    }

    static IntPtr KeyboardHookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0)
            {
                var kb = (Win32.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Win32.KBDLLHOOKSTRUCT));
                int kmsg = (int)wParam;
                for (int i = 0; i < 2; i++)
                {
                    if (focusVk[i] == 0 || kb.vkCode != focusVk[i]) continue;
                    if ((kmsg == Win32.WM_KEYDOWN || kmsg == Win32.WM_SYSKEYDOWN) && ModsDown(i)) FocusDown(i + 1);
                    else if (kmsg == Win32.WM_KEYUP || kmsg == Win32.WM_SYSKEYUP) FocusUp(i + 1);
                }
            }
        }
        catch { }
        return Win32.CallNextHookEx(keyHook, nCode, wParam, lParam);
    }

    void UninstallMouseHook()
    {
        if (mouseHook == IntPtr.Zero) return;
        try { Win32.UnhookWindowsHookEx(mouseHook); } catch { }
        mouseHook = IntPtr.Zero;
        mouseProc = null;
    }

    static IntPtr MouseHookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            int msg = nCode >= 0 ? (int)wParam : 0;
            for (int i = 0; i < 2; i++)
            {
                int src = i + 1;
                int mb = focusMouseBtn[i];
                if (mb == 1)
                {
                    if (msg == Win32.WM_RBUTTONDOWN) FocusDown(src);
                    else if (msg == Win32.WM_RBUTTONUP) FocusUp(src);
                }
                else if (mb == 2)
                {
                    if (msg == Win32.WM_MBUTTONDOWN) FocusDown(src);
                    else if (msg == Win32.WM_MBUTTONUP) FocusUp(src);
                }
                else if ((mb == 3 || mb == 4) && (msg == Win32.WM_XBUTTONDOWN || msg == Win32.WM_XBUTTONUP))
                {
                    var mfx = (Win32.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Win32.MSLLHOOKSTRUCT));
                    int fxBtn = (int)((mfx.mouseData >> 16) & 0xFFFF);
                    if (fxBtn == mb - 2)
                    {
                        if (msg == Win32.WM_XBUTTONDOWN) FocusDown(src); else FocusUp(src);
                    }
                }
            }
            if (nCode >= 0 && lockMouseBtn != 0 && wParam == (IntPtr)Win32.WM_XBUTTONDOWN)
            {
                var md = (Win32.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Win32.MSLLHOOKSTRUCT));
                int btn = (int)((md.mouseData >> 16) & 0xFFFF);
                if (btn == lockMouseBtn)
                {
                    var h = lockTarget;
                    if (h != null)
                    {
                        // 钩子线程不能做 UI 的事，扔回界面线程
                        try { h.BeginInvoke((Action)h.ToggleNpcLock); } catch { }
                    }
                    return (IntPtr)1;       // 吞掉：这个侧键专供锁定，游戏收不到
                }
            }
        }
        catch { }
        return Win32.CallNextHookEx(mouseHook, nCode, wParam, lParam);
    }

    // 锁定 / 解锁：锁的时候记下当前这句的说话人，之后放行他和他的对话搭子（最多两人）
    public void ToggleNpcLock()
    {
        if (npcLockArmed)
        {
            npcLockArmed = false;
            Log("npc lock armed off");
            return;
        }
        if (npcLockGroup.Count > 0)
        {
            Log("npc lock off (" + string.Join(",", npcLockGroup.ToArray()) + ")");
            npcLockGroup.Clear();
            return;
        }
        string v = voiceKey;
        if (v.Length == 0 && lastNpcVoice.Length > 0 && Worker.NowUs() - lastNpcVoiceUs < 6000000L) v = lastNpcVoice;
        if (v.Length > 0)
        {
            npcLockGroup.Add(v);
            npcLockUs = Worker.NowUs();
            Log("npc lock on v=" + v + (v == voiceKey ? "" : "(最近一句)") + " t=" + line1);
        }
        else
        {
            npcLockArmed = true;
            Log("npc lock armed: 等下一句带身份的路人");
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
            else if (id == HOTKEY_ID + 5)
            {
                if (PreviewAll != null) PreviewAll();
            }
            else if (id == HOTKEY_ID + 6)
            {
                ToggleLayout();
            }
            else if (id == HOTKEY_ID + UNDO_HOTKEY_OFF)
            {
                UndoLayout();
            }
        }
        base.WndProc(ref m);
    }

    public void ShowCaption(string source, string translation, long until)
    {
        ShowCaption(source, translation, until, "", "");
    }

    public void ShowCaption(string source, string translation, long until, string speakerTag)
    {
        ShowCaption(source, translation, until, speakerTag, "");
    }

    public void ShowCaption(string source, string translation, long until, string speakerTag, string voiceId)
    {
        if (LayoutEdit && !LayoutFeeding && PreviewForce) return;  // 布局里的样例要一直挂着：真字幕一顶，样例没了、真句一两秒又过期，框就凭空消失
        if (!DemoPush && DemoUntilUs > Worker.NowUs()) return;   // 演示期间吞掉真实字幕，避免演示内容被顶得一闪一闪
        if (!DemoPush) ForceOnForCaption();   // 真字幕优先：被留在隐藏状态的这条自己点亮，不用人去开关
        string zh = translation ?? "";
        string en = source ?? "";
        string old1 = line1, old2 = line2;
        if (zh.Length == 0 && en.Length == 0) { line1 = line2 = ""; }
        else if (zh.Length > 0 && en.Length > 0) { line1 = zh; line2 = en; }
        else { line1 = zh.Length > 0 ? zh : en; line2 = ""; }
        speaker = speakerTag ?? "";
        voiceKey = voiceId ?? "";
        if (IsNpcSpeaker(speaker) && voiceKey.Length > 0) { lastNpcVoice = voiceKey; lastNpcVoiceUs = Worker.NowUs(); }
        // 方位聚焦：只留方向对得上的那一路（电台/警情不受影响）
        if (focusOn && IsNpcSpeaker(speaker))
        {
            if (!FocusAllows())
            {
                if (focusDrop == 1 || focusDrop % 20 == 0) Log("focus drop pan/front 不匹配，已丢 " + focusDrop + " 句");
                return;
            }
        }
        // 锁定了某组对话：这组人（锁定者 + 最多一个搭子）的路人字幕放行，其余吞掉；15 秒无人说话自动解锁
        if (npcLockGroup.Count > 0)
        {
            if (Style.NpcGain < 3 && Worker.NowUs() - npcLockUs > 15000000L)
            {
                Log("npc lock timeout (" + string.Join(",", npcLockGroup.ToArray()) + ")");
                npcLockGroup.Clear();
            }
            else if (IsNpcSpeaker(speaker))
            {
                if (!npcLockGroup.Contains(voiceKey))
                {
                    // 一搭一档：第二个说话人必须紧接在锁定者后面开口才补进来，
                    // 隔了 6 秒以上的基本是旁边另一对人，补进来就串了
                    if (voiceKey.Length == 0 || npcLockGroup.Count >= 2) return;
                    if (Worker.NowUs() - npcLockUs > 6000000L) return;
                    npcLockGroup.Add(voiceKey);
                    Log("npc lock +v=" + voiceKey + " t=" + line1);
                }
                npcLockUs = Worker.NowUs();
            }
        }
        untilUs = until;
        // 识别常常在句子快说完时才确认，valid_until 只剩零点几秒，字幕一闪就没了；
        // 给每句一个最短显示时长，保证人眼读得完
        long minUntil = Worker.NowUs() + 1200000;
        if (PreviewForce)
        {
            // 样例/演示是故意长挂的，别被下面的兜底时长掐掉
            untilUs = until;
        }
        else if (until <= 0)
        {
            // 引擎没给 valid_until（或给 0）时，这条以前会永远挂在屏上，
            // 表现就是「啪一下就再也不走」。按字数估一个时长兜底。
            int estLen = (line1 ?? "").Length + ((line2 ?? "").Length + 1) / 2;
            long est = 1500000L + estLen * 90000L;
            if (est < 2000000L) est = 2000000L;
            if (est > 8000000L) est = 8000000L;
            untilUs = Worker.NowUs() + est;
        }
        else if (until > Worker.NowUs() + 12000000L)
        {
            // 反过来，valid_until 给了个离谱的远期值也一样会挂死，封顶 12 秒
            untilUs = Worker.NowUs() + 12000000L;
        }
        else if (until < minUntil)
        {
            untilUs = minUntil;
        }
        graceUntilUs = 0;
        // 刚收掉的同一句又被推回来（识别窗口重复覆盖）时不要再弹，避免闪一下
        // 预览不受这套防抖约束，否则关掉再开就再也看不见样例
        if (!PreviewForce && (line1.Length > 0 || line2.Length > 0) && line1 == lastHiddenText && Worker.NowUs() - lastHiddenUs < 2000000) return;
        // 识别偶尔会把已经认全的整句缩水成片段，屏幕上就是"字变少了"；3 秒内不接受缩水版本
        if (!PreviewForce && old1.Length > 4 && line1.Length > 0 && line1.Length < old1.Length
            && old1.IndexOf(line1, StringComparison.Ordinal) >= 0 && Worker.NowUs() - lastChangeUs < 3000000) return;
        // 同一条字幕会被反复下发（每次识别窗口都要重发一遍）：只续期，不重绘、不重置滚动
        bool same = old1 == line1 && old2 == line2 && (line1.Length > 0 || line2.Length > 0);
        if (same) { SyncCapLane(); return; }   // 同句续期：卡片不重画，但独立那条的到期时间要跟着续
        if (IsNpcSpeaker(speaker)) PickNpcTag(line1);
        if (speaker.Length > 0)
        {
            string _tt = line1 ?? "";
            if (_tt.Length > 18) _tt = _tt.Substring(0, 18);
            NpcTrace("[句] spk=" + speaker + " v=" + (voiceKey.Length > 0 ? voiceKey : "-")
                + " tag=" + npcLetter + " t=" + _tt);
        }
        // 警用电台还在播就记一笔：状态卡靠这个判断「事件还没结束」，别让卡片先于播报退场
        if ((PoliceMode == 1 || PoliceMode == 2) && (line1.Length > 0 || line2.Length > 0)) lastPlateTalkUs = Worker.NowUs();   // 牌匾/额外条/警用车道都算播报还在
        lastChangeUs = Worker.NowUs();
        ShownUs = Worker.NowUs();
        tickerOff = 0f;
        tickerStartUs = Worker.NowUs();
        // 记录每次替换，用来核对"上一句还在、下一句又来"到底是不是同一条窗口
        if (old1 != line1 || old2 != line2)
            Log("[字幕" + (IsPolice ? "·警情条" : "·主条") + "] 「" + line1 + "」/「" + line2 + "」 停留至 " + (until > 0 ? ((until - Worker.NowUs()) / 1000).ToString() + "ms" : "不限")
                + (voiceKey.Length > 0 ? " v=" + voiceKey.Substring(0, Math.Min(6, voiceKey.Length)) : ""));
        RaiseTopMost();
        SyncCapLane();
        Render();
    }

    // 强制把这条的字收掉（换模式 / 清多余叠字条时用）
    public void ClearNow()
    {
        if (PreviewForce) return;
        line1 = line2 = "";
        untilUs = 0;
        graceUntilUs = 0;
        Render();
    }

    // 关字幕要「真的清空」：以前只把 visibleOn 置 false，带 PreviewForce 的条、
    // 或者 valid_until 没给全的旧句照样留在屏上，F7 按了像没反应。
    public static void ClearAllCaptions()
    {
        foreach (var x in AllHuds())
        {
            try
            {
                x.PreviewForce = false;
                x.ShowCaption("", "", 0);
                x.SetVisible(false);
            }
            catch { }
        }
    }
    // 歌词快照比字幕晚到时会漏挡一条，这里回头把已经挂上去的那句撤掉
    public void DropIfLyric()
    {
        if (PreviewForce) return;                       // 演示期间不当歌词清掉
        if (line1.Length == 0 && line2.Length == 0) return;
        if (MusicHud.IsLyricText(line1) || MusicHud.IsLyricText(line2))
        {
            line1 = line2 = "";
            untilUs = 0;
            Log("drop lyric from caption");
            Render();
        }
    }

    // 游戏（全屏/无边框）会把置顶层级抢过去：只重绘不会把窗口顶回来，得动一次 z-order。
    // 只在"有新字幕"时做一次，不是定时看守。
    void RaiseTopMost()
    {
        if (SettingsOpen) return;
        try
        {
            Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0,
                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        }
        catch { }
    }
    // 分离模式下，把卡片下字幕的字同步给独立那条（lane_cap）。
    // 卡片这边只管卡片，字幕条自己画、自己摆位置；关掉「与卡片分离」时把它收回去。
    public void SyncCapLane()
    {
        if (!IsPolice || PoliceMode != 1) return;
        var old = PoliceCapHud;
        if (!Style.PoliceCapSplit)
        {
            if (old != null) { old.PreviewForce = false; try { old.ShowCaption("", "", 0); } catch { } }
            return;
        }
        var cl = old;
        if (cl == null)
        {
            try { cl = EnsureLane("cap", Style.SubSize, Style.SubPos); PoliceCapHud = cl; }
            catch { return; }
            if (cl == null) return;
            Log("[cardcap] 建出独立那条 lane_cap");
        }
        bool want = Style.PoliceOn && Style.PoliceCapOn && (line1.Length > 0 || line2.Length > 0);
        cl.PreviewForce = PreviewForce;
        if (want)
        {
            cl.SetVisible(true);
            // ShowCaption 的参数顺序是（英文, 中文）：主条这边 line1 中文、line2 英文
            cl.ShowCaption(line2, line1, untilUs, speaker);
        }
        else cl.ShowCaption("", "", 0);
    }
    // 探针：字幕已经过了 valid_until 却还挂在屏上时记一笔。
    // 分两种情形：一行都没有说明 Tick 没跑到；一直打说明有人不停续期（引擎重复下发）。
    public static void DiagStuck()
    {
        long now = Worker.NowUs();
        foreach (var x in AllHuds())
        {
            if (x == null) continue;
            if (x.PreviewForce) continue;
            if (x.untilUs <= 0) continue;
            if (now < x.untilUs + 4000000L) continue;
            if (x.line1.Length == 0 && x.line2.Length == 0) continue;
            if (now - x.lastStuckLogUs < 5000000L) continue;
            x.lastStuckLogUs = now;
            try
            {
                Log("[卡住] lane=" + x.LaneKey + " 过期 " + ((now - x.untilUs) / 1000) + "ms 仍在屏 文本「" + x.line1
                    + "」 vis=" + x.visibleOn + " demoLeft=" + ((DemoUntilUs - now) / 1000) + "ms");
            }
            catch { }
        }
    }

    // 兜底：某条过期很久还挂在屏上（车道时序错位、预览/演示收尾漏清等），主循环直接强清。
    // 清掉之后车道才算空，后面的新句才能进来，不会"一句卡住、后面的全不来"
    public static void SweepStale()
    {
        long now = Worker.NowUs();
        foreach (var x in AllHuds())
        {
            if (x == null || x.PreviewForce || x.Blank) continue;
            if (x.untilUs <= 0 || now < x.untilUs + 1500000L) continue;
            try
            {
                string was = x.line1.Length > 0 ? x.line1 : x.line2;
                x.lastHiddenText = x.line1;
                x.lastHiddenUs = now;
                x.line1 = x.line2 = "";
                x.graceUntilUs = 0;
                x.tickerOff = 0f;
                x.Render();
                Log("[兜底] lane=" + x.LaneKey + " 过期 " + ((now - x.untilUs) / 1000) + "ms 强清 文本「"
                    + (was.Length > 24 ? was.Substring(0, 24) : was) + "」");
            }
            catch { }
        }
    }
    public void SetVisible(bool v)
    {
        if (visibleOn == v) return;
        visibleOn = v;
        if (v) RaiseTopMost();
        Render();
    }
    // 逻辑上的显示状态（窗口本身一直是可见的，靠这个开关决定画不画）
    public bool IsShownNow { get { return visibleOn; } }

    // 这条现在屏幕上真有东西吗（主条看有没有字，警用条还可能是状态卡）
    public bool HasInk
    {
        get
        {
            if (line1.Length > 0 || line2.Length > 0) return true;
            return IsPolice;
        }
    }

    // 按当前设置重算「这条该不该显示」，不看窗口 Visible（窗口一直挂着）
    public void SyncVisibleFromStyle()
    {
        if (UserHidden) { SetVisible(false); return; }
        bool v = Style.CaptionsOn;
        if (PoliceMode == 2) v = v && Style.PoliceOn && Style.PoliceExtra;
        else if (PoliceMode == 1) v = v && Style.PoliceOn;
        else if (PoliceMode == 3) v = v && LaneWanted(LaneKind);
        SetVisible(v);
    }

    // 真字幕来了就把这条自己点亮：不管之前是被演示、布局还是哪个开关留在 hidden 上，
    // 都不该让用户去手动开关一次才看得见。返回是否真的从隐藏切成了显示。
    bool ForceOnForCaption()
    {
        if (visibleOn || UserHidden) return false;
        bool ok = Style.CaptionsOn;
        if (PoliceMode == 2) ok = ok && Style.PoliceOn && Style.PoliceExtra;
        else if (PoliceMode == 1) ok = ok && Style.PoliceOn;
        else if (PoliceMode == 3) ok = ok && LaneWanted(LaneKind);
        if (!ok) return false;
        visibleOn = true;
        RaiseTopMost();
        Render();
        Log("[字幕] 这条原本是隐藏的，收到真字幕自动点亮 lane=" + LaneKey);
        return true;
    }

    // 主循环每 900ms 叫一次：把「此刻真的有内容」的那几条重新顶到最上层。
    // 全屏/无边框游戏会周期性抢 TopMost，之前只在「有新字幕」时顶一次，被抢完这条
    // 就沉到游戏下面，直到下一句新字幕才浮回来——表现就是「字幕不显示，开关一下才出」。
    public static void ReassertTop(bool log)
    {
        // 看门狗：警情条手里有新数据、设置也允许显示，逻辑状态却停在「隐藏」上
        // （重启时按初始开关先关过一次、演示/布局收尾没还回来、跟随游戏来回切漏了一次），
        // 这里自己亮回来，不用用户去设置里把字幕开关关一次再开一次。
        // 用「数据还新鲜」当条件，游戏真的不响了就不会把收起的那块又拽出来。
        if (PoliceHud != null && !PoliceHud.IsShownNow && !PoliceHud.PreviewForce
            && PoliceHud.policeStatus != null && !PoliceHud.DemoStatusOn
            && PoliceHud.statusSeenUs != 0 && Worker.NowUs() - PoliceHud.statusSeenUs < 8000000L
            && Style.CaptionsOn && Style.PoliceOn && Style.PoliceStatusOn)
        {
            if (UserHidden) UserHidden = false;
            PoliceHud.SetVisible(true);
            if (log) Log("[警情] 看门狗：有数据却被留在隐藏，点亮");
        }
        if (UserHidden || SettingsOpen) return;
        var list = new List<Hud>();
        if (PoliceHud != null) list.Add(PoliceHud);
        if (PoliceExtraHud != null) list.Add(PoliceExtraHud);
        foreach (var x in Lanes) if (x != null) list.Add(x);
        foreach (var x in ExtraLanes) if (x != null) list.Add(x);
        if (Current != null) list.Add(Current);   // 主条放最后顶：它最该被看见
        foreach (var x in list)
        {
            try
            {
                if (!x.IsShownNow || !x.HasInk) continue;
                x.RaiseTopMost();
                if (log) Log("[top] " + x.LaneKey + " vis=" + x.IsShownNow);
            }
            catch { }
        }
    }

    // 设置窗打开时把字幕层从「置顶」降下来：它是 TopMost 悬浮窗，设置窗再怎么顶也压不住它，
    // 只能临时取消置顶；关掉设置再恢复并重新顶上。
    public static void SetCaptionsOnTop(bool on)
    {
        var list = new List<Hud>();
        if (PoliceHud != null) list.Add(PoliceHud);
        if (PoliceExtraHud != null) list.Add(PoliceExtraHud);
        foreach (var x in Lanes) if (x != null) list.Add(x);
        foreach (var x in ExtraLanes) if (x != null) list.Add(x);
        if (Current != null) list.Add(Current);
        foreach (var x in list)
        {
            try { x.TopMost = on; if (on) x.RaiseTopMost(); } catch { }
        }
    }

    // ---------- 警情独立字幕条 ----------
    // 参照原生 ui/PoliceChannelOverlay.qml 的 PoliceCaptionPlate：
    // 深灰半透明卡片(rgba 0.055,0.60, 圆角2) + 左侧 3px 频道色轨 + 说话人徽标 + 两行(中文 DemiBold 16 / 英文 14 #C4C4C4)，
    // 超宽不换行不省略，像原生 DispatchTicker 那样横向滚动；位置在字幕带上方(76% 高)、左边距对齐。
    float tickerOff, tickerOverflow, tickerOverflowSrc;
    string plateSig;            // 牌匾「画没画 / 多大」的状态签名，变了才写日志
    long tickerStartUs;

    static Color PoliceInk(string label)
    {
        if (label == "调度中心") return Color.FromArgb(233, 224, 198);
        if (label == "警员") return Color.FromArgb(145, 182, 223);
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
        // 分离模式下先把字同步给独立那条：卡片每次重画都顺手续一次，免得它的到期时间跟卡片对不上
        if (Style.PoliceCapSplit) { try { SyncCapLane(); } catch { } }
        var scr = Style.ScrBoundsFor(LaneKey);
        float unit = scr.Width / 1920f;
        // 卡片下方那条字幕自己的缩放：改卡片大小不再连带改变它
        float pu = unit * (Math.Max(30, Math.Min(300, Style.PoliceCapScale)) / 100f);
        string primary = (line1 ?? "").Trim();
        string source = Style.HideEn ? "" : (line2 ?? "").Trim();
        string label = TagName(speaker);
        if (label.Length == 0) label = "警用电台";
        Color ink = PoliceInk(label);

        int pxCap = Math.Max(10, (int)Math.Round(16 * pu));
        // 卡片下的英文跟主条/车道统一：0.68 中文号 + 拉丁字体，并按带宽压到一行放得下
        // （卡片下面跑马灯最难看，宁可小一点也不要滚）
        // 自己定了字号就照它画：放不下交给下面那行跑马灯，不再把字压回「刚好放得下」
        // （以前无论填多大都会被压成同一档，设置等于没用）
        float enWant = Style.EnPxFor(Style.EnPolicePlate, pxCap, 0.68f);
        int pxSrc = (Style.EnPolicePlate > 0 || Style.MusicEnScroll)
            ? Math.Max(9, (int)Math.Round(enWant))
            : Math.Max(9, (int)Math.Round(EnFitPx(source, enWant,
                Math.Max(200f, (500 - 40 - 130) * pu), Math.Max(9f, pxCap * 0.44f))));
        int pxMeta = Math.Max(9, (int)Math.Round(11 * pu));
        float pad = 12 * pu, padV = 8 * pu, gapLine = 2 * pu, radius = 2 * pu, badgeGap = 9 * pu;
        float iconW = 12 * pu;

        using (var gm = Graphics.FromHwnd(IntPtr.Zero))
        using (var fCap = new Font("Microsoft YaHei UI", pxCap, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fSrc = EnFace(pxSrc))
        using (var fMeta = new Font("Microsoft YaHei UI", pxMeta, FontStyle.Bold, GraphicsUnit.Pixel))
        {
            var tgn = StringFormat.GenericTypographic;
            float labelW = gm.MeasureString(label, fMeta, PointF.Empty, tgn).Width;
            float badgeW = Math.Max(58 * pu * (pxCap / (16f * pu)), iconW + 6 * pu + labelW) + 8 * pu;
            float badgeH = Math.Max(18 * pu, fMeta.GetHeight(gm) + 4 * pu);
            float capW = primary.Length > 0 ? gm.MeasureString(primary, fCap, PointF.Empty, tgn).Width : 0f;
            float srcW = source.Length > 0 ? gm.MeasureString(source, fSrc, PointF.Empty, tgn).Width : 0f;
            float capH = fCap.GetHeight(gm), srcH = fSrc.GetHeight(gm);
            float bodyW = Math.Max(capW, srcW);
            float minW = 180 * pu, maxW = 500 * pu;
            float w = Math.Min(maxW, Math.Max(minW, pad * 2 + badgeW + badgeGap + bodyW));
            float h = Math.Max(32 * pu, padV * 2 + capH + (source.Length > 0 ? gapLine + srcH : 0f));
            int wi = (int)Math.Ceiling(w) + 1, hi = (int)Math.Ceiling(h) + 1;
            // 占位用的固定板高：一律按"带英文那一行也在"的最高情况算。
            // 只用 hi 的话，纯中文句和带英文句之间会差出一行的高度，
            // 状态卡底边锚在 76% 屏高就会被顶上去又落下来（用户看到的上下小幅闪烁）
            int bandHi = (int)Math.Ceiling(Math.Max(32 * pu, padV * 2 + capH + gapLine + srcH)) + 1;

            float textX = pad + badgeW + badgeGap;
            float avail = Math.Max(20f, wi - 1 - pad - textX + 2);
            tickerOverflow = Math.Max(0f, capW - avail);
            tickerOverflowSrc = Math.Max(0f, srcW - avail);

            // 位置在下面跟状态卡一起算

            using (var bmp = new Bitmap(wi, hi, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                bool hasText = primary.Length > 0 || source.Length > 0;
                // 「卡片下方的字幕」这一整条（淡黑底 + 色轨 + 调度徽标 + 中英两行）就是一个开关，
                // 关了整条都不画；上面那张状态卡归「警用卡片」开关管，两者互不影响。
                bool showPlate = visibleOn && hasText && Style.PoliceCapOn;
                if (showPlate)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    using (var bg = new SolidBrush(Color.FromArgb(153, 14, 14, 14)))
                    using (var path = RoundRect(new RectangleF(0, 0, wi - 1, hi - 1), radius))
                        g.FillPath(bg, path);
                    // 左侧频道色轨（原生 policeCaptionChannelRail）
                    using (var rail = new SolidBrush(Color.FromArgb(184, ink)))
                        g.FillRectangle(rail, new RectangleF(0, radius, Math.Max(2f, 3 * pu), hi - 1 - radius * 2));
                    // 说话人徽标
                    var br = new RectangleF(pad, (hi - 1 - badgeH) / 2f, badgeW, badgeH);
                    using (var bb = new SolidBrush(Color.FromArgb(26, ink)))
                    using (var bp = new Pen(Color.FromArgb(90, ink), Math.Max(1f, pu)))
                    using (var badgePath = RoundRect(br, Math.Max(1f, 2 * pu)))
                    {
                        g.FillPath(bb, badgePath);
                        g.DrawPath(bp, badgePath);
                    }
                    var sfC = (StringFormat)StringFormat.GenericTypographic.Clone();
                    sfC.Alignment = StringAlignment.Center; sfC.LineAlignment = StringAlignment.Center; sfC.FormatFlags |= StringFormatFlags.NoWrap;
                    using (var sb = new SolidBrush(ink))
                        g.DrawString(label, fMeta, sb, new RectangleF(br.X + 14 * pu, br.Y, br.Width - 16 * pu, br.Height), sfC);
                    // 耳麦小图标（原生 policeCaptionSpeakerIcon 的派发员字形）
                    using (var ip = new Pen(Color.FromArgb(210, ink), Math.Max(1f, 1.3f * pu)))
                    {
                        float ix = br.X + 6 * pu, iy = br.Y + (badgeH - iconW) / 2f;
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
                    if (showPlate)
                    {
                        var capRect = new RectangleF(textX, ty, avail, boxCap);
                        float offC = Math.Min(tickerOff, tickerOverflow);
                        float enY = ty + capH + gapLine - srcH * 0.14f;
                        float offS = Math.Min(tickerOff, tickerOverflowSrc);
                        // 描边：跟副条/主条同一个「警用描边」值，按圆周取点，0 = 不描。
                        // 以前这条窄字幕里的字根本没描边，设置里怎么调都看不出来
                        // 描边：这条窄字幕有自己的描边值（OutPoliceCap），不再和额外条共用
                        float pRing2 = Math.Max(0f, Style.OutPoliceCap);
                        float pRingEn = Math.Max(0f, Style.EnRing(Style.EnOutPlate, Style.OutPoliceCap));
                        if (pRing2 > 0f)
                        {
                            int rn2 = pRing2 < 1.5f ? 8 : (pRing2 < 3f ? 12 : 20);
                            using (var sh2 = new SolidBrush(Color.FromArgb(200, 0, 0, 0)))
                            {
                                var st0 = g.Save();
                                g.SetClip(new RectangleF(capRect.X, 0, capRect.Width, hi));
                                for (int ri = 0; ri < rn2; ri++)
                                {
                                    double ra = Math.PI * 2 * ri / rn2;
                                    float ox = (float)(Math.Cos(ra) * pRing2);
                                    float oy = (float)(Math.Sin(ra) * pRing2);
                                    g.DrawString(primary, fCap, sh2, new RectangleF(textX - offC + ox, ty + oy, Math.Max(avail, capW) + 6, boxCap), sfL);
                                }
                                g.Restore(st0);
                            }
                        }
                        // 英文行的描边按它自己的值再描一圈（填 -1 才跟中文一样粗）
                        if (source.Length > 0 && pRingEn > 0f)
                        {
                            int rnS = pRingEn < 1.5f ? 8 : (pRingEn < 3f ? 12 : 20);
                            using (var shS = new SolidBrush(Color.FromArgb(200, 0, 0, 0)))
                            {
                                var stS = g.Save();
                                g.SetClip(new RectangleF(textX, 0, avail, hi));
                                for (int ri = 0; ri < rnS; ri++)
                                {
                                    double ra = Math.PI * 2 * ri / rnS;
                                    float ox = (float)(Math.Cos(ra) * pRingEn);
                                    float oy = (float)(Math.Sin(ra) * pRingEn);
                                    g.DrawString(source, fSrc, shS, new RectangleF(textX - offS + ox, enY + oy, Math.Max(avail, srcW) + 6, boxSrc), sfL);
                                }
                                g.Restore(stS);
                            }
                        }
                        using (var tb = new SolidBrush(Color.FromArgb(255, 255, 255)))
                        {
                            var st = g.Save();
                            g.SetClip(capRect);
                            g.DrawString(primary, fCap, tb, new RectangleF(textX - offC, ty, Math.Max(avail, capW) + 6, boxCap), sfL);
                            g.Restore(st);
                        }
                        if (source.Length > 0)
                        {
                            using (var sb2 = new SolidBrush(Color.FromArgb(255 * Style.EnA(Style.EnAlphaPlate) / 100,
                                Style.EnCol(Style.EnColorPlate, Color.White))))
                            {
                                // 英文行的 y 只算一次，裁剪框跟着它走，别把字顶切掉
                                var st2 = g.Save();
                                g.SetClip(new RectangleF(textX, enY, avail, boxSrc));
                                g.DrawString(source, fSrc, sb2, new RectangleF(textX - offS, enY, Math.Max(avail, srcW) + 6, boxSrc), sfL);
                                g.Restore(st2);
                            }
                        }
                    }
                }
                // 状态卡和重大事件条也挂在「这条该不该显示」上：总开关（警用电台这一路）
                // 卡片手里有真实数据、设置也允许显示，却因为别处把这条留在了隐藏状态
                // （预览收尾、跟随游戏来回切、演示关闭）——这时自己亮回来，
                // 否则表现就是「得去设置里把开关关一次再开一次才看得见」。
                if (!visibleOn && IsPolice && !UserHidden && !PreviewForce && policeStatus != null
                    && Style.CaptionsOn && Style.PoliceOn && Style.PoliceStatusOn)
                {
                    visibleOn = true;
                    RaiseTopMost();
                    Log("[警情] 卡片有数据但这条是隐藏的，自动点亮");
                }
                // 关掉时 visibleOn 已经是 false，不改这里的话卡片不跟着消失，只少了下面的字幕条。
                var cardBmp = visibleOn ? BuildStatusCard(unit) : null;
                var majBmp = visibleOn ? BuildMajorEvent(unit) : null;
                bool hasCap = showPlate;
                int cardH = cardBmp == null ? 0 : cardBmp.Height;
                int majH = majBmp == null ? 0 : majBmp.Height;
                int gapU = (int)Math.Round(8 * unit);
                // 字幕板那一格永远占位：句子说完、板子变透明的那一下整体高度不变，
                // 状态卡就不会被顶得上下跳（用户看到的"警情卡上下小幅闪烁"）
                bool bandCap = !Style.PoliceCapSplit && (hasCap || (Style.PoliceCapOn && (cardBmp != null || majBmp != null)));
                int fw = Math.Max(Math.Max(bandCap ? wi : 0, cardBmp == null ? 0 : cardBmp.Width), majBmp == null ? 0 : majBmp.Width);
                // 竖排顺序：状态卡 → 重大事件条 → 字幕板
                int fh = cardH + majH + (bandCap ? bandHi : 0)
                       + (cardBmp != null && majBmp != null ? gapU : 0)
                       + ((cardBmp != null || majBmp != null) && bandCap ? gapU : 0);
                if (fw < 1) fw = 1;
                if (fh < 1) fh = 1;
                // 卡下窄条自己的位移：负值要给左侧/上方留出画布，否则会被裁掉
                int capOx = (int)Math.Round(scr.Width * Style.PoliceCapShiftX / 100f);
                int capOy = (int)Math.Round(scr.Height * Style.PoliceCapShiftY / 100f);
                int padL = Math.Max(0, -capOx), padR = Math.Max(0, capOx);
                int padT = Math.Max(0, -capOy), padB = Math.Max(0, capOy);
                fw += padL + padR;
                fh += padT + padB;
                // 定位一律按「内容」算：先按没有留白的内容求一次基准位置，
                // 再把留白从窗口左上扣掉，卡片在屏幕上的位置就和没挪偏移时一模一样
                int contentW = fw - padL - padR, contentH = fh - padT - padB;
                // 卡片宽定死了：整块内容框至少这么宽。卡片、重大事件条、下方字幕条都在这个框里
                // 按「卡片对齐」摆，这样贴左时右边缘、贴右时左边缘都不再随字数伸缩。
                if (Style.PoliceCardW > 0)
                {
                    int fixW = (int)Math.Round(Style.PoliceCardW * unit);
                    if (fixW > contentW) { fw += fixW - contentW; contentW = fixW; }
                }
                float sidePad = 32 * unit;
                int dxPol = (int)Math.Round(scr.Width * Style.PoliceShiftX / 100f);
                int zp = Style.ZoomOf(LaneKey);
                int cwS = Math.Max(1, contentW * zp / 100), chS = Math.Max(1, contentH * zp / 100);
                int padLz = (int)Math.Round(padL * zp / 100.0), padTz = (int)Math.Round(padT * zp / 100.0);
                int padRz = (int)Math.Round(padR * zp / 100.0), padBz = (int)Math.Round(padB * zp / 100.0);
                // 牌匾的位置一律自己算（屏幕像素）：锚点 → 贴边/基线。以前走 LayoutDestFor 那几个分支，
                // 里面混着逻辑坐标和 (baseW-w)/2 的居中修正，画布一变大就会把卡片一块推走
                int cx, cy;
                int[] egP = Style.EdgeOf(LaneKey);
                Point? ancP = Style.FreeOf(LaneKey);
                if (egP != null && egP.Length >= 4)
                {
                    bool pinRight = (long)egP[0] + egP[2] / 2 > scr.Width / 2;
                    cx = pinRight ? egP[0] + egP[2] - cwS : egP[0];
                    cy = egP[1];
                }
                else if (ancP.HasValue)
                {
                    cx = ancP.Value.X - cwS / 2;
                    cy = ancP.Value.Y - chS / 2;
                }
                else
                {
                    int sideS = (int)Math.Round(sidePad * zp / 100.0);
                    cx = (Style.PolicePos == "right" ? scr.Width - cwS - sideS
                        : Style.PolicePos == "center" ? (scr.Width - cwS) / 2
                        : sideS) + (int)Math.Round(dxPol * zp / 100.0);
                    cy = ShiftedTop((int)Math.Round(scr.Height * 0.76f) - chS, chS, scr.Height, Style.PoliceShiftY);
                }
                if (cx < 0) cx = 0;
                if (cy < 0) cy = 0;
                if (cx + cwS > scr.Width) cx = Math.Max(0, scr.Width - cwS);
                if (cy + chS > scr.Height) cy = Math.Max(0, scr.Height - chS);
                var core = new Point(cx, cy);
                padExact = true; padExactX = cx - padLz; padExactY = cy - padTz;
                int wantL = padExactX, wantT = padExactY;
                // 绝不能直接改 Left/Top：那是一次真的 SetWindowPos，会把窗口先挪到「未缩放」的
                // 逻辑坐标上，下一帧 UpdateLayeredWindow 再拉回缩放后的位置，屏上就是固定频率闪一下再归位
                destPadL = padLz; destPadT = padTz; destPadR = padRz; destPadB = padBz;
                SizeToApplied(fw, fh, wantL, wantT);
                // 牌匾到底画没画、画多大，一行一个状态，出问题看这条就够了
                {
                    string sig = (hasText ? "1" : "0") + (showPlate ? "1" : "0") + (visibleOn ? "1" : "0")
                                 + (Style.PoliceCapOn ? "1" : "0") + (Style.PoliceStatusOn ? "1" : "0")
                                 + " " + fw + "x" + fh + " @" + AppliedRect;
                    if (sig != plateSig)
                    {
                        plateSig = sig;
                        Log("[plate] 有字=" + (hasText ? 1 : 0) + " 字幕条=" + (showPlate ? 1 : 0)
                            + " 可见=" + (visibleOn ? 1 : 0) + " 字幕开关=" + (Style.PoliceCapOn ? 1 : 0)
                            + " 卡片开关=" + (Style.PoliceStatusOn ? 1 : 0)
                            + " 尺寸=" + fw + "x" + fh + " 位置=" + AppliedRect
                            + " 留白=" + padL + "/" + padT + " 内容左=" + (appliedLeft + destPadL) + " 内容上=" + (appliedTop + destPadT)
                            + " 基准=" + core.X + "," + core.Y + (padExact ? "!" : "")
                            + " 卡宽=" + lastCardW + " 行=" + lastCardRows + " chip=" + lastCardChips
                            + (lastChipText.Length > 0 ? "[" + lastChipText + "]" : ""));
                    }
                }
                using (var finalBmp = new Bitmap(fw, fh, PixelFormat.Format32bppArgb))
                using (var fg = Graphics.FromImage(finalBmp))
                {
                    fg.Clear(Color.Transparent);
                    // 框比内容宽时，三块各自按「卡片对齐」靠边：左 / 中 / 右
                    int axCard = cardBmp == null ? 0 : (Style.PoliceCardAlign == "right" ? contentW - cardBmp.Width
                               : (Style.PoliceCardAlign == "center" ? Math.Max(0, (contentW - cardBmp.Width) / 2) : 0));
                    int axMaj = majBmp == null ? 0 : (Style.PoliceCardAlign == "right" ? contentW - majBmp.Width
                               : (Style.PoliceCardAlign == "center" ? Math.Max(0, (contentW - majBmp.Width) / 2) : 0));
                    int axCap = Style.PoliceCardAlign == "right" ? contentW - bmp.Width
                               : (Style.PoliceCardAlign == "center" ? Math.Max(0, (contentW - bmp.Width) / 2) : 0);
                    int yy = padT;
                    if (cardBmp != null) { fg.DrawImage(cardBmp, padL + axCard, padT); yy = padT + cardH; }
                    if (majBmp != null)
                    {
                        if (cardBmp != null) yy += gapU;
                        fg.DrawImage(majBmp, padL + axMaj, yy);
                        yy += majH;
                    }
                    if (hasCap && !Style.PoliceCapSplit)
                    {
                        if (cardBmp != null || majBmp != null) yy += gapU;
                        // 这条窄条可以单独挪位置、单独淡：偏移落在画布内，透明度只作用于它自己
                        float aCap = Math.Max(0, Math.Min(100, Style.PoliceCapAlpha)) / 100f;
                        if (aCap >= 0.999f) fg.DrawImage(bmp, padL + axCap + capOx, yy + capOy);
                        else
                        {
                            using (var ia = new ImageAttributes())
                            {
                                var cm = new ColorMatrix();
                                cm.Matrix33 = aCap;
                                ia.SetColorMatrix(cm);
                                var dst = new Rectangle(padL + axCap + capOx, yy + capOy, bmp.Width, bmp.Height);
                                fg.DrawImage(bmp, dst, 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
                            }
                        }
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
                    destPadL = destPadT = destPadR = destPadB = 0;
                    padExact = false;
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
    // TagName 只要名字本体（侧面卡片的徽标用），TagText 再补一个冒号。
    // 空中单位自己出声的句式：Air unit / air one / helicopter + 在途、到场、返航
    static readonly Regex AirSelfRx = new Regex(
        @"\b(?:air (?:unit|one|two|three|support)|helicopter|chopper)\b" +
        @"[^.!?]{0,48}?\b(?:is |are |we'?re |i'?m )?(?:on (?:the|our|their) way|en route|inbound|arriving|on scene|overhead|in the air|falling back|pulling back|returning|heading back|refuel\w*)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    // 空中单位自己报状态的第一人称句式：「我们已升空」「正在飞过去」「在头顶盘旋」。
    // 这类句子根本不提 air unit / helicopter，只看上面那条正则会当成调度中心。
    static readonly Regex AirFirstPersonRx = new Regex(
        @"^\s*(?:(?:roger|copy|10-4|affirmative|got it)[\s,.]*)?(?:we'?re\s+|i'?m\s+)?(?:in the air|airborne|lifting off|taking off)\b"
        + @"|\b(?:we'?re|we are|i'?m|i am)\b[^.!?]{0,26}?\b(?:in the air|airborne|on (?:the|our) way|en route|inbound|overhead|on scene|on station|orbit\w*|descending|lifting off)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    // 调度在下指令的句式：这类即使提到空中单位，说话人也还是调度中心
    static readonly Regex DispatchOrderRx = new Regex(
        @"\b(?:hold tight|stand ?by|respond to|report to|requesting|requested|please|all units|be advised|dispatch)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // 句首呼号 = 现场单位自报（6-2-9 / Four, one, two, ...），这些是警官在说话
    static readonly Regex CallsignRx = new Regex(
        @"^\s*(?!10\s*-\s*\d)(?:\d{1,2}(?:[- ]\d{1,2}){0,2}[\s,.]|(?:(?:zero|one|two|three|four|five|six|seven|eight|nine)[ ,]+){2,3})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // 返回空串表示沿用引擎给的说话人
    public static string PoliceSpeaker(string src, string spk, string role)
    {
        string s = (spk ?? "").Trim();
        bool generic = s.Length == 0
            || s.IndexOf("central", StringComparison.OrdinalIgnoreCase) >= 0
            || s.IndexOf("dispatch", StringComparison.OrdinalIgnoreCase) >= 0;
        if (!generic) return "";
        string t = src ?? "";
        bool order = t.Length > 0 && DispatchOrderRx.IsMatch(t);
        if (t.Length > 0 && CallsignRx.IsMatch(t) && !order) return "警员";
        if (t.Length > 0 && AirSelfRx.IsMatch(t) && !order) return "空中单位";
        if (t.Length > 0 && AirFirstPersonRx.IsMatch(t) && !order) return "空中单位";
        if (role == "dispatcher") return "调度中心";
        if (role == "officer") return "警员";
        if (role == "air_dispatch") return "空中单位";
        return "";
    }

    public static string TagName(string spk) { return TagName(spk, Style.SpeakerMode); }

    // mode：1 = 归一成短名、2 = 完全不显示（每条字幕条传自己那一套开关）
    public static string TagName(string spk, int mode)
    {
        string s = (spk ?? "").Trim();
        if (s.Length == 0) return "";
        if (mode == 2) return "";
        if (mode == 1)
        {
            string l = s.ToLowerInvariant();
            // 警用库里绝大多数 cue 的说话人就叫 "Central/heli dispatch"（中央调度和直升机调度共用一个名字），
            // 只要带 central 就是地面调度中心；只有纯直升机线路才叫空中调度
            if (l.Contains("dispatch") || l.Contains("central"))
                s = (l.Contains("central") || !l.Contains("heli")) ? "调度中心" : "空中调度";
            else if (l.Contains("police") || l.Contains("lspd") || l.Contains("cop")) s = "警方";
            else if (l.Contains("paramedic") || l.Contains("medic") || l.Contains("ems")) s = "急救";
            else if (l.Contains("fire")) s = "消防";
            else if (l.Contains("tow")) s = "拖车";
            // 2.2.5.2 新增的零英里塔台/基地语音，speaker 直接就是 military / air_unit，
            // 不转的话屏上是 "military：" 这种英文前缀
            else if (l.Contains("military")) s = "军方";
            else if (l.Contains("tower") || l.Contains("airbase")) s = "塔台";
            else if (l.Contains("air_unit") || l.Contains("air unit")) s = "空中单位";
            else
            {
                // 没认出来的：只取斜杠前那一段，再兜个长度上限
                int i = s.IndexOf('/');
                if (i > 0) s = s.Substring(0, i).Trim();
                if (s.Length > 8) s = s.Substring(0, 8);
            }
        }
        return s;
    }

    public static string TagText(string spk) { return TagText(spk, Style.SpeakerMode); }

    public static string TagText(string spk, int mode)
    {
        string s = TagName(spk, mode);
        return s.Length == 0 ? "" : s + "：";
    }

    // ---------- 路人前缀配色 ----------
    // 街头闲聊是一段一段不同的人说的，全用同一个暖黄分不出「换人了」。
    // 每来一句新台词轮一个颜色；同一句被识别窗口续写（新文本包含旧文本）时不换色，免得一句话中间变色。
    Color npcTag = Color.FromArgb(247, 230, 165);
    string npcTagText = "";
    string voiceKey = "";
    // 路人 A/B/C…：固定 10 个编号的池子，谁先开口谁占一个。
    // 同一个人（同一个 voice 别名）中途停顿再开口还是原来那个号，不会因为「安静了一会儿」就被让出去；
    // 只有 10 个号都被占满、又来了新人时，才回收最久没说话的那个。
    // 以前是「每换一次人就 ++ 一个新号」，序号只增不减，玩久了会叠到 K、L、M 甚至双字母。
    const int NpcSlotN = 26;
    static readonly string[] NpcSlotKey = new string[NpcSlotN];
    static readonly long[] NpcSlotUs = new long[NpcSlotN];
    static long lastNpcUs = 0;
    string npcLetter = "";
    int npcSlot = -1;
    static int npcTagTurn = -1;
    // 锁定的对话组（voice 别名，最多两人：引擎里一段对话只有 A/B 两个角色）
    static List<string> npcLockGroup = new List<string>();
    static long npcLockUs = 0;
    // 最近一条带声音身份的路人字幕。引擎不是每句都给 voice，按下热键时「当前这句」常常是空的，
    // 实测就是这样锁不上；留一份 10 秒内见过的 voice 做兜底
    static string lastNpcVoice = "";
    static long lastNpcVoiceUs = 0;
    // 按下热键时手上没有可锁的身份（引擎没匹配到库里那句，voice 就是空的），
    // 进这个状态等下一句带身份的路人开口，自动锁上
    static bool npcLockArmed;
    static readonly Color[] NpcTagPalette = new Color[] {
        Color.FromArgb(247, 230, 165),   // 暖黄（原来的路人色）
        Color.FromArgb(168, 226, 255),   // 天蓝
        Color.FromArgb(186, 240, 200),   // 薄荷
        Color.FromArgb(235, 197, 255),   // 淡紫
        Color.FromArgb(255, 203, 176),   // 蜜桃
        Color.FromArgb(190, 235, 235),   // 青灰
        Color.FromArgb(255, 178, 178),   // 珊瑚
        Color.FromArgb(200, 240, 170),   // 嫩绿
        Color.FromArgb(203, 203, 255),   // 蓝紫
        Color.FromArgb(255, 180, 220),   // 玫粉
    };

    public static bool IsNpcSpeaker(string spk)
    {
        string s = (spk ?? "").Trim();
        return s.Length > 0 && (s == "路人" || s.StartsWith("路人", StringComparison.Ordinal)
            || s.StartsWith("NPC", StringComparison.OrdinalIgnoreCase));
    }

    static string NpcLetterName(int ix)
    {
        if (Style.NpcTagStyle == 1) return (ix + 1).ToString();
        if (ix < 26) return ((char)((int)'A' + ix)).ToString();
        return ((char)((int)'A' + ix % 26)).ToString() + (ix / 26 + 1).ToString();
    }

    // 路人字幕追踪日志（临时诊断用）：每句一行，方便核对「没听见声音却还在出字幕」
    internal static void NpcTrace(string s)
    {
        try
        {
            File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "npc-trace.log"),
                DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + "\r\n");
        }
        catch { }
    }

    // 取一个编号槽位：同一个人（同一个 voice 别名）永远拿回原来那个号，中间停顿多久都不让；
    // 只有号码全被占满、又来了新人时，才抢「最久没说话」的那个。编号因此永远在 A..NpcSlotN 之间。
    static int TakeNpcSlot(string key, long now)
    {
        const long expireUs = 90000000L;   // 90 秒没再开口的号才算「走了」，可以让给别人
        int free = -1, exp = -1, lru = -1;
        for (int i = 0; i < NpcSlotN; i++)
        {
            if (NpcSlotKey[i] == key) { NpcSlotUs[i] = now; return i; }
            if (NpcSlotKey[i] == null) { if (free < 0) free = i; }
            else
            {
                if (now - NpcSlotUs[i] > expireUs && (exp < 0 || NpcSlotUs[i] < NpcSlotUs[exp])) exp = i;
                if (lru < 0 || NpcSlotUs[i] < NpcSlotUs[lru]) lru = i;
            }
        }
        int s = free >= 0 ? free : (exp >= 0 ? exp : lru);
        NpcSlotKey[s] = key;
        NpcSlotUs[s] = now;
        return s;
    }

    Color PickNpcTag(string text)
    {
        string t = (text ?? "").Trim();
        long now = Worker.NowUs();
        // 编号只服务「当前这一段对话」：15 秒没人接话就判定这段聊完了，下一段从 A 重新数。
        // 不这样清的话，一局里走过好几个地方会攒出十几个互不相干的身份，编号一路排到 Q、R。
        if (lastNpcUs != 0 && now - lastNpcUs > 15000000L)
        {
            for (int i = 0; i < NpcSlotN; i++) { NpcSlotKey[i] = null; NpcSlotUs[i] = 0; }
            npcSlot = -1; npcLetter = ""; npcTagTurn = -1;
        }
        lastNpcUs = now;
        bool extend = npcTagText.Length > 0 && t.Length > 0 &&
            (t.IndexOf(npcTagText, StringComparison.Ordinal) >= 0 || npcTagText.IndexOf(t, StringComparison.Ordinal) >= 0);
        if (voiceKey.Length > 0)
        {
            // 引擎下发了声音别名：同一个人永远同一个颜色，不靠轮换猜
            npcTag = VoiceTagColor(voiceKey);
            npcTagText = t;
            // 编号也按别名发：之前这里直接返回、不设 npcLetter，同一人第一句只剩「路人：」
            int vi = TakeNpcSlot("v:" + voiceKey, now);
            npcSlot = vi;
            npcLetter = NpcLetterName(vi);
            return npcTag;
        }
        if (!extend)
        {
            npcTagTurn++;
            npcTag = NpcTagPalette[((npcTagTurn % NpcTagPalette.Length) + NpcTagPalette.Length) % NpcTagPalette.Length];
        }
        npcTagText = t;
        // 续写同一句（识别窗口把同一句重发一遍，文本只是变长/变短）就沿用当前编号，不再占号
        if (extend && npcSlot >= 0) return npcTag;
        // 没有声音别名：按「换人轮次」占号，同一个轮次反复重发还是同一个号
        int li = TakeNpcSlot("#" + npcTagTurn.ToString(), now);
        npcSlot = li;
        npcLetter = NpcLetterName(li);
        return npcTag;
    }

    // 路人这条的前缀：「路人A：」「路人B：」，勾掉显示前缀就整截不要
    string NpcPrefix(string spk)
    {
        if (Style.SpeakerModeNpc == 2) return "";
        if ((spk ?? "").Trim().Length == 0) return "";
        return "路人" + (Style.NpcTagOn ? npcLetter : "") + "：";
    }

    // 声音别名哈希 -> 固定颜色（同一个 voice 永远落到同一个色位）
    static Color VoiceTagColor(string key)
    {
        int h = 5381;
        for (int i = 0; i < key.Length; i++) h = ((h << 5) + h + key[i]) & 0x7fffffff;
        return NpcTagPalette[h % NpcTagPalette.Length];
    }

    public void RepositionExtra()
    {
        if (PoliceMode != 2) return;
        // 位置全部由 RenderExtraPolice 里算好再交给 Apply，这里绝不能再直接改 Left/Top：
        // 那是真的 SetWindowPos，会把窗口先挪到「未缩放」的逻辑坐标，下一帧再被拉回来，
        // 屏上就是固定频率闪一下又归位（副条原地闪、卡片跟着抖都是这个）
        Render();
    }

// ---------- 警用「普通字幕条」：可选的第三条字幕条 ----------
    // 只画一条跟普通字幕同观感的文字（无牌匾、无色轨），和牌匾/状态卡、主字幕
    // 同时存在、互不遮挡：有牌匾时自动让到牌匾上方，没有就落在 76% 屏高那条带。
    // 卡片下那条字幕「与卡片分离」后自己占一条窗口（lane_cap）：
    // 样式跟卡片里那条一模一样（深灰底 + 频道色轨 + 调度徽标 + 中英两行），
    // 位置/缩放/透明度全归它自己，卡片多大、贴哪边、动不动都不再牵动它。
    void RenderCapLane()
    {
        var scr = Style.ScrBoundsFor(LaneKey);
        float unit = scr.Width / 1920f;
        float pu = unit * (Math.Max(30, Math.Min(300, Style.PoliceCapScale)) / 100f);
        string primary = (line1 ?? "").Trim();
        string source = Style.HideEn ? "" : (line2 ?? "").Trim();
        bool hasText = primary.Length > 0 || source.Length > 0;
        bool showPlate = visibleOn && hasText && Style.PoliceCapOn;
        if (!showPlate)
        {
            tickerOverflow = tickerOverflowSrc = 0f;
            if (Width != 1 || Height != 1) { Width = 1; Height = 1; }
            if (!surfaceBlank) { surfaceBlank = true; BlankSurface(); }
            return;
        }
        string label = TagName(speaker);
        if (label.Length == 0) label = "警用电台";
        Color ink = PoliceInk(label);

        int pxCap = Math.Max(10, (int)Math.Round(16 * pu));
        float enWant = Style.EnPxFor(Style.EnPolicePlate, pxCap, 0.68f);
        int pxSrc = (Style.EnPolicePlate > 0 || Style.MusicEnScroll)
            ? Math.Max(9, (int)Math.Round(enWant))
            : Math.Max(9, (int)Math.Round(EnFitPx(source, enWant,
                Math.Max(200f, (500 - 40 - 130) * pu), Math.Max(9f, pxCap * 0.44f))));
        int pxMeta = Math.Max(9, (int)Math.Round(11 * pu));
        float pad = 12 * pu, padV = 8 * pu, gapLine = 2 * pu, radius = 2 * pu, badgeGap = 9 * pu;
        float iconW = 12 * pu;

        using (var gm = Graphics.FromHwnd(IntPtr.Zero))
        using (var fCap = new Font("Microsoft YaHei UI", pxCap, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var fSrc = EnFace(pxSrc))
        using (var fMeta = new Font("Microsoft YaHei UI", pxMeta, FontStyle.Bold, GraphicsUnit.Pixel))
        {
            var tgn = StringFormat.GenericTypographic;
            float labelW = gm.MeasureString(label, fMeta, PointF.Empty, tgn).Width;
            float badgeW = Math.Max(58 * pu * (pxCap / (16f * pu)), iconW + 6 * pu + labelW) + 8 * pu;
            float badgeH = Math.Max(18 * pu, fMeta.GetHeight(gm) + 4 * pu);
            float capW = primary.Length > 0 ? gm.MeasureString(primary, fCap, PointF.Empty, tgn).Width : 0f;
            float srcW = source.Length > 0 ? gm.MeasureString(source, fSrc, PointF.Empty, tgn).Width : 0f;
            float capH = fCap.GetHeight(gm), srcH = fSrc.GetHeight(gm);
            float bodyW = Math.Max(capW, srcW);
            float minW = 180 * pu, maxW = 500 * pu;
            float w = Math.Min(maxW, Math.Max(minW, pad * 2 + badgeW + badgeGap + bodyW));
            float h = Math.Max(32 * pu, padV * 2 + capH + (source.Length > 0 ? gapLine + srcH : 0f));
            int wi = (int)Math.Ceiling(w) + 1, hi = (int)Math.Ceiling(h) + 1;
            float textX = pad + badgeW + badgeGap;
            float avail = Math.Max(20f, wi - 1 - pad - textX + 2);
            tickerOverflow = Math.Max(0f, capW - avail);
            tickerOverflowSrc = Math.Max(0f, srcW - avail);

            using (var bmp = new Bitmap(wi, hi, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    using (var bg = new SolidBrush(Color.FromArgb(153, 14, 14, 14)))
                    using (var path = RoundRect(new RectangleF(0, 0, wi - 1, hi - 1), radius))
                        g.FillPath(bg, path);
                    using (var rail = new SolidBrush(Color.FromArgb(184, ink)))
                        g.FillRectangle(rail, new RectangleF(0, radius, Math.Max(2f, 3 * pu), hi - 1 - radius * 2));
                    var br = new RectangleF(pad, (hi - 1 - badgeH) / 2f, badgeW, badgeH);
                    using (var bb = new SolidBrush(Color.FromArgb(26, ink)))
                    using (var bpen = new Pen(Color.FromArgb(90, ink), Math.Max(1f, pu)))
                    using (var badgePath = RoundRect(br, Math.Max(1f, 2 * pu)))
                    {
                        g.FillPath(bb, badgePath);
                        g.DrawPath(bpen, badgePath);
                    }
                    var sfC = (StringFormat)StringFormat.GenericTypographic.Clone();
                    sfC.Alignment = StringAlignment.Center; sfC.LineAlignment = StringAlignment.Center; sfC.FormatFlags |= StringFormatFlags.NoWrap;
                    using (var sb = new SolidBrush(ink))
                        g.DrawString(label, fMeta, sb, new RectangleF(br.X + 14 * pu, br.Y, br.Width - 16 * pu, br.Height), sfC);
                    using (var ip = new Pen(Color.FromArgb(210, ink), Math.Max(1f, 1.3f * pu)))
                    {
                        float ix = br.X + 6 * pu, iy = br.Y + (badgeH - iconW) / 2f;
                        float r = iconW * 0.40f;
                        g.DrawArc(ip, ix, iy + r * 0.15f, r * 2f, r * 1.6f, 180, 180);
                        g.DrawRectangle(ip, ix - r * 0.08f, iy + r * 0.95f, r * 0.42f, r * 0.95f);
                        g.DrawRectangle(ip, ix + r * 1.66f, iy + r * 0.95f, r * 0.42f, r * 0.95f);
                        g.DrawLine(ip, ix + r * 1.87f, iy + r * 1.9f, ix + r * 1.2f, iy + r * 2.25f);
                    }

                    var sfL = (StringFormat)StringFormat.GenericTypographic.Clone();
                    sfL.Alignment = StringAlignment.Near; sfL.LineAlignment = StringAlignment.Near; sfL.FormatFlags |= StringFormatFlags.NoWrap;
                    float ty = padV;
                    float boxCap = capH * 2.2f, boxSrc = srcH * 2.2f;
                    var capRect = new RectangleF(textX, ty, avail, boxCap);
                    float offC = Math.Min(tickerOff, tickerOverflow);
                    float enY = ty + capH + gapLine - srcH * 0.14f;
                    float offS = Math.Min(tickerOff, tickerOverflowSrc);
                    float pRing2 = Math.Max(0f, Style.OutPoliceCap);
                    float pRingEn = Math.Max(0f, Style.EnRing(Style.EnOutPlate, Style.OutPoliceCap));
                    if (pRing2 > 0f)
                    {
                        int rn2 = pRing2 < 1.5f ? 8 : (pRing2 < 3f ? 12 : 20);
                        using (var sh2 = new SolidBrush(Color.FromArgb(200, 0, 0, 0)))
                        {
                            var st0 = g.Save();
                            g.SetClip(new RectangleF(capRect.X, 0, capRect.Width, hi));
                            for (int ri = 0; ri < rn2; ri++)
                            {
                                double ra = Math.PI * 2 * ri / rn2;
                                float ox = (float)(Math.Cos(ra) * pRing2);
                                float oy = (float)(Math.Sin(ra) * pRing2);
                                g.DrawString(primary, fCap, sh2, new RectangleF(textX - offC + ox, ty + oy, Math.Max(avail, capW) + 6, boxCap), sfL);
                            }
                            g.Restore(st0);
                        }
                    }
                    if (source.Length > 0 && pRingEn > 0f)
                    {
                        int rnS = pRingEn < 1.5f ? 8 : (pRingEn < 3f ? 12 : 20);
                        using (var shS = new SolidBrush(Color.FromArgb(200, 0, 0, 0)))
                        {
                            var stS = g.Save();
                            g.SetClip(new RectangleF(textX, 0, avail, hi));
                            for (int ri = 0; ri < rnS; ri++)
                            {
                                double ra = Math.PI * 2 * ri / rnS;
                                float ox = (float)(Math.Cos(ra) * pRingEn);
                                float oy = (float)(Math.Sin(ra) * pRingEn);
                                g.DrawString(source, fSrc, shS, new RectangleF(textX - offS + ox, enY + oy, Math.Max(avail, srcW) + 6, boxSrc), sfL);
                            }
                            g.Restore(stS);
                        }
                    }
                    using (var tb = new SolidBrush(Color.FromArgb(255, 255, 255)))
                    {
                        var st = g.Save();
                        g.SetClip(capRect);
                        g.DrawString(primary, fCap, tb, new RectangleF(textX - offC, ty, Math.Max(avail, capW) + 6, boxCap), sfL);
                        g.Restore(st);
                    }
                    if (source.Length > 0)
                    {
                        using (var sb2 = new SolidBrush(Color.FromArgb(255 * Style.EnA(Style.EnAlphaPlate) / 100,
                            Style.EnCol(Style.EnColorPlate, Color.White))))
                        {
                            var st2 = g.Save();
                            g.SetClip(new RectangleF(textX, enY, avail, boxSrc));
                            g.DrawString(source, fSrc, sb2, new RectangleF(textX - offS, enY, Math.Max(avail, srcW) + 6, boxSrc), sfL);
                            g.Restore(st2);
                        }
                    }
                }
                // 透明度只作用于这一条（预乘之前乘，否则边缘会发灰）
                float aCap = Math.Max(0, Math.Min(100, Style.PoliceCapAlpha)) / 100f;
                if (aCap < 0.999f)
                {
                    using (var ia = new ImageAttributes())
                    using (var tmp = new Bitmap(wi, hi, PixelFormat.Format32bppArgb))
                    {
                        var cm = new ColorMatrix();
                        cm.Matrix33 = aCap;
                        ia.SetColorMatrix(cm);
                        using (var g2 = Graphics.FromImage(tmp))
                            g2.DrawImage(bmp, new Rectangle(0, 0, wi, hi), 0, 0, wi, hi, GraphicsUnit.Pixel, ia);
                        using (var g3 = Graphics.FromImage(bmp))
                        {
                            g3.Clear(Color.Transparent);
                            g3.DrawImageUnscaled(tmp, 0, 0);
                        }
                    }
                }
                Premultiply(bmp);
                // 位置：拖过就以拖出来的锚点为中心；没拖过就落在卡片默认那一条带子下面
                Point? anc = Style.FreeOf(LaneKey);
                int wantL, wantT;
                if (anc.HasValue)
                {
                    wantL = anc.Value.X - wi / 2;
                    wantT = anc.Value.Y - hi / 2;
                }
                else
                {
                    int sideS = (int)Math.Round(32 * unit);
                    wantL = Style.PolicePos == "right" ? scr.Width - wi - sideS
                          : (Style.PolicePos == "center" ? (scr.Width - wi) / 2 : sideS);
                    wantT = (int)Math.Round(scr.Height * 0.76f);
                }
                if (wantL < 0) wantL = 0;
                if (wantL > scr.Width - wi) wantL = Math.Max(0, scr.Width - wi);
                if (wantT < 0) wantT = 0;
                if (wantT > scr.Height - hi) wantT = Math.Max(0, scr.Height - hi);
                SizeToApplied(wi, hi, wantL, wantT);
                Apply(bmp);
            }
        }
    }

    void RenderExtraPolice()
    {
        var scr = Style.ScrBoundsFor(LaneKey);
        float unit = scr.Width / 1920f;
        string primary = (line1 ?? "").Trim();
        string source = Style.HideEn ? "" : (line2 ?? "").Trim();
        bool hasCap = visibleOn && (primary.Length > 0 || source.Length > 0);
        if (!hasCap)
        {
            tickerOverflow = tickerOverflowSrc = 0f;
            if (Width != 1 || Height != 1) { Width = 1; Height = 1; }
            if (!surfaceBlank) { surfaceBlank = true; Log("[hide] " + LaneKey + " blank was " + Width + "x" + Height); BlankSurface(); Log("[hide] " + LaneKey + " after " + Width + "x" + Height + " applied=" + AppliedRect); }
            return;
        }

        float k = Style.K(LaneKey);
        int px = Math.Max(11, (int)Math.Round(Math.Max(11, Math.Min(48, Style.PoliceExtraSize)) * k));
        int pxSrc = Math.Max(9, (int)Math.Round(Style.EnPxFor(Style.EnPoliceExtra, px, 0.68f)));
        // 有英文行时上下留 10*unit；只显示中文时收紧到 4*unit，两行叠起来更贴
        float pad = (source.Length > 0 ? 10f : 4f) * unit, gapLine = 1 * unit;
        // 英文行最多占 82% 屏宽，超了就压字号（最低压到中文的 55%），压不下才跑马灯
        float pxSrcFit = Style.MusicEnScroll ? pxSrc
            : EnFitPx(source, pxSrc, Math.Max(240f, scr.Width * 0.82f - pad * 2), Math.Min(pxSrc, Math.Max(11f, pxSrc * 0.55f)));
        int wi, hi;
        float inner;

        using (var gm = Graphics.FromHwnd(IntPtr.Zero))
        // 长句跟主条一样自动缩字号（FitSize），否则车道上会看着比主条大一圈
        using (var f1 = new Font("Microsoft YaHei UI", (float)Math.Round(FitSize(gm, primary, px)), FontStyle.Regular, GraphicsUnit.Pixel))
        using (var f2 = EnFace(pxSrcFit))
        {
            var tgn = StringFormat.GenericTypographic;
            // 跟主字幕条同一套观感：前面带说话人前缀（「调度中心：」），前缀着色、正文白色系
            string tag = TagText(speaker);
            float tagW = tag.Length > 0 ? gm.MeasureString(tag, f1, PointF.Empty, tgn).Width : 0f;
            float w1 = primary.Length > 0 ? gm.MeasureString(primary, f1, PointF.Empty, tgn).Width : 0f;
            float w2 = source.Length > 0 ? gm.MeasureString(source, f2, PointF.Empty, tgn).Width : 0f;
            float lineW = tagW + w1;
            float w2b = w2;   // 英文行自己居中，不再跟着冒号缩进
            float h1 = f1.GetHeight(gm), h2 = f2.GetHeight(gm);
            float maxW = scr.Width * 0.82f;
            // 宽度基线是屏宽 82%，文字在框里按「左对齐 / 居中 / 右对齐」摆。
            // 但框不能窄到把字切了：这一句实际量出来多宽就按多宽（上限 96% 屏宽），
            // 短句还是固定框、位置不动，只有长到 82% 放不下时才往两边撑开。
            float need = Math.Max(lineW, w2) * 1.06f + pad * 2;
            wi = (int)Math.Ceiling(Math.Min(scr.Width * 0.96f, Math.Max(maxW, need))) + 1;
            hi = (int)Math.Ceiling(h1 + (source.Length > 0 ? gapLine + h2 : 0f) + pad * 2) + 1;
            inner = Math.Max(20f, wi - 1 - pad * 2);
            tickerOverflow = Math.Max(0f, lineW - inner);
            tickerOverflowSrc = Math.Max(0f, w2b - inner);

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
                    using (var eb = new SolidBrush(Style.EnFade(EnInk(Style.EnCol(Style.EnColorExtra, Style.PoliceExtraColor)), Style.EnAlphaExtra)))
                    using (var tagB = new SolidBrush(Style.SpeakerColor))
                    {
                        float sy = pad + Math.Max(1f, 2 * unit);
                        float off = Math.Min(tickerOff, tickerOverflow);
                        float offSrc = Math.Min(tickerOff, tickerOverflowSrc);
                        // 前缀 + 正文当成一整行；对齐只看「左对齐 / 居中 / 右对齐」，框本身不动
                        float lineBox = Math.Min(inner, lineW);
                        float bx = Style.PoliceExtraSide == "left" ? pad
                                 : (Style.PoliceExtraSide == "right" ? pad + inner - lineBox
                                                                    : pad + Math.Max(0f, (inner - lineBox) / 2f));
                        // 英文行：左/右跟着中文那一行贴同一边，居中就跟中文中心同一条竖线
                        float bxSrc = Style.PoliceExtraSide == "left" ? pad
                                    : (Style.PoliceExtraSide == "right" ? pad + inner - Math.Min(inner, w2)
                                                                       : bx + (lineW - w2) * 0.5f);
                        if (bxSrc + w2 > pad + inner) bxSrc = pad + inner - w2;
                        if (bxSrc < pad) bxSrc = pad;
                        // 英文行的 y 只算一次，黑影和填充必须同值
                        float enY = pad + h1 + gapLine - h2 * 0.14f;
                        // 不滚动时别按 inner 裁：中文整行可能刚好比 inner 宽一两像素，
                        // 末尾那个「。」会被切掉一半
                        float clipW = (tickerOverflow > 0.5f || tickerOverflowSrc > 0.5f)
                            ? inner : Math.Max(inner, Math.Max(lineW, w2b) + 8f);
                        var st = g.Save();
                        g.SetClip(new RectangleF(pad, 0, clipW, hi));
                        // 描边按「警用描边」这个值走圆周，0 = 不描（原来只是整体偏下 2px 的一层影子）
                        float pRing = Math.Max(0f, Style.OutPolice);
                        int pRingN = pRing < 1.5f ? 8 : (pRing < 3f ? 12 : 20);
                        for (int ri = 0; ri < (pRing <= 0f ? 0 : pRingN); ri++)
                        {
                            double ra = Math.PI * 2 * ri / pRingN;
                            float ox = (float)(Math.Cos(ra) * pRing);
                            float oy = (float)(Math.Sin(ra) * pRing);
                            if (tag.Length > 0)
                                g.DrawString(tag, f1, sh, new RectangleF(bx - off + ox, pad + oy, Math.Max(inner, lineW) + 6, h1 * 2.2f), sf);
                            g.DrawString(primary, f1, sh, new RectangleF(bx - off + tagW + ox, pad + oy, Math.Max(inner, lineW) + 6, h1 * 2.2f), sf);
                        }
                        // 英文行有自己的描边值：填 -1 才跟中文一样粗
                        float pRingEn = Math.Max(0f, Style.EnRing(Style.EnOutExtra, Style.OutPolice));
                        int pRingEnN = pRingEn < 1.5f ? 8 : (pRingEn < 3f ? 12 : 20);
                        for (int ri = 0; ri < (pRingEn <= 0f ? 0 : pRingEnN); ri++)
                        {
                            double ra = Math.PI * 2 * ri / pRingEnN;
                            float ox = (float)(Math.Cos(ra) * pRingEn);
                            float oy = (float)(Math.Sin(ra) * pRingEn);
                            if (source.Length > 0)
                                g.DrawString(source, f2, sh, new RectangleF(bxSrc - offSrc + ox, enY + oy, Math.Max(inner, w2b) + 6, h2 * 2.2f), sf);
                        }
                        if (tag.Length > 0)
                            g.DrawString(tag, f1, tagB, new RectangleF(bx - off, pad, Math.Max(inner, lineW) + 6, h1 * 2.2f), sf);
                        g.DrawString(primary, f1, tb, new RectangleF(bx - off + tagW, pad, Math.Max(inner, lineW) + 6, h1 * 2.2f), sf);
                        if (source.Length > 0)
                            g.DrawString(source, f2, eb, new RectangleF(bxSrc - offSrc, enY, Math.Max(inner, w2b) + 6, h2 * 2.2f), sf);
                        g.Restore(st);
                    }
                }
                Premultiply(bmp);

                // 位置只由两件事决定：布局模式里拖出来的锚点（存的是这条的中心），
                // 没拖过就默认落在屏幕上方居中。左对齐/居中/右对齐只动框里的字，整条一个字都不挪。
                int dx = (int)Math.Round(scr.Width * Style.PoliceExtraShiftX / 100f);
                int dy = (int)Math.Round(scr.Height * Style.PoliceExtraShiftY / 100f);
                Point? ancE = Style.FreeOf(LaneKey);
                int wantL, wantT;
                if (ancE.HasValue)
                {
                    wantL = ancE.Value.X - wi / 2 + dx;
                    wantT = ancE.Value.Y - hi / 2 + dy;
                }
                else
                {
                    wantL = (scr.Width - wi) / 2 + dx;
                    wantT = (int)Math.Round(scr.Height * 0.18f) - hi / 2 + dy;
                    if (StackOff != 0) wantT += StackOff;
                }
                if (wantL < 0) wantL = 0;
                if (wantL > scr.Width - wi) wantL = Math.Max(0, scr.Width - wi);
                if (wantT < 0) wantT = 0;
                if (wantT > scr.Height - hi) wantT = Math.Max(0, scr.Height - hi);
                SizeToApplied(wi, hi, wantL, wantT);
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
        var scr = Style.ScrBoundsFor(LaneKey);
        float unit = scr.Width / 1920f;
        string primary = (line1 ?? "").Trim();
        string source = Style.HideEn ? "" : (line2 ?? "").Trim();
        bool hasCap = visibleOn && (primary.Length > 0 || source.Length > 0);
        if (!hasCap)
        {
            tickerOverflow = tickerOverflowSrc = 0f;
            if (Width != 1 || Height != 1) { Width = 1; Height = 1; }
            if (!surfaceBlank) { surfaceBlank = true; Log("[hide] " + LaneKey + " blank was " + Width + "x" + Height); BlankSurface(); Log("[hide] " + LaneKey + " after " + Width + "x" + Height + " applied=" + AppliedRect); }
            return;
        }

        float k = Style.K(LaneKey);
        int px = Math.Max(11, (int)Math.Round(Math.Max(8, Style.SubSize) * k));
        int pxSrc = Math.Max(9, (int)Math.Round(Style.EnPxFor(Style.EnLane, px, 0.68f)));
        // 有英文行时上下留 10*unit；只显示中文时收紧到 4*unit，两行叠起来更贴
        float pad = (source.Length > 0 ? 10f : 4f) * unit, gapLine = 1 * unit;
        // 先按中文那行定块宽：英文过长（自己就超过 82% 屏宽）时，条不再被英文撑宽，
        // 滚动窗口就取中文那一行的宽度，英文在这个宽度里滚。
        int wiPre; float innerPre; bool enTooLong;
        using (var gmp = Graphics.FromHwnd(IntPtr.Zero))
        using (var f1p = new Font("Microsoft YaHei UI", (float)Math.Round(FitSize(gmp, primary, px)), FontStyle.Regular, GraphicsUnit.Pixel))
        using (var f2p = EnFace(pxSrc))
        {
            var tgp = StringFormat.GenericTypographic;
            string tagP = NpcPrefix(speaker);
            float tagWp = tagP.Length > 0 ? gmp.MeasureString(tagP, f1p, PointF.Empty, tgp).Width : 0f;
            float w1p = primary.Length > 0 ? gmp.MeasureString(primary, f1p, PointF.Empty, tgp).Width : 0f;
            float lineWp = tagWp + w1p;
            float w2p = source.Length > 0 ? gmp.MeasureString(source, f2p, PointF.Empty, tgp).Width : 0f;
            float maxWp = scr.Width * 0.82f;
            // 条宽只按中文那行算（最多占 82% 屏宽）；英文比这个窗口宽就算过长，滚
            float wiZh = (int)Math.Ceiling(Math.Min(maxWp, Math.Max(160 * unit, lineWp * 1.08f + pad * 2))) + 1;
            float innerZh = Math.Max(24f, wiZh - 1 - pad * 2);
            enTooLong = w2p > Math.Max(innerZh * 1.6f, innerZh + 2f);
            wiPre = (int)Math.Round(wiZh);
            innerPre = innerZh;
        }
        // 明显过长（> 中文窗口 1.6 倍）才保字号滚动；否则压一点字号塞进中文窗口
        float pxFitZh = EnFitPx(source, pxSrc, innerPre, Math.Min(pxSrc, Math.Max(11f, pxSrc * 0.55f)));
        float pxSrcFit = enTooLong ? (Style.MusicEnScroll ? pxSrc : pxFitZh) : pxFitZh;
        int wi, hi;
        float inner;

        using (var gm = Graphics.FromHwnd(IntPtr.Zero))
        // 长句跟主条一样自动缩字号（FitSize），否则车道上会看着比主条大一圈
        using (var f1 = new Font("Microsoft YaHei UI", (float)Math.Round(FitSize(gm, primary, px)), FontStyle.Regular, GraphicsUnit.Pixel))
        using (var f2 = EnFace(pxSrcFit))
        {
            var tgn = StringFormat.GenericTypographic;
            // 跟主字幕条一样带说话人前缀（「路人：」「路人 A：」），前缀用粉色/暖黄，正文白色
            string tag = NpcPrefix(speaker);
            float tagW = tag.Length > 0 ? gm.MeasureString(tag, f1, PointF.Empty, tgn).Width : 0f;
            float w1 = primary.Length > 0 ? gm.MeasureString(primary, f1, PointF.Empty, tgn).Width : 0f;
            float w2 = source.Length > 0 ? gm.MeasureString(source, f2, PointF.Empty, tgn).Width : 0f;
            float lineW = tagW + w1;
            float w2b = w2;   // 英文行自己居中，不再跟着冒号缩进
            float h1 = f1.GetHeight(gm), h2 = f2.GetHeight(gm);
            wi = wiPre;                      // 条宽由中文那行（或英文没超长时的整块）决定
            hi = (int)Math.Ceiling(h1 + (source.Length > 0 ? gapLine + h2 : 0f) + pad * 2) + 1;
            inner = innerPre;                // 英文的滚动窗口 = 中文那行的宽度
            tickerOverflow = Math.Max(0f, lineW - inner);
            tickerOverflowSrc = Math.Max(0f, w2b - inner);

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
                    using (var eb = new SolidBrush(Style.EnFade(EnInk(Style.EnCol(Style.EnColorLane, Style.SubColor)), Style.EnAlphaLane)))
                    using (var tagB = new SolidBrush(IsNpcSpeaker(speaker) ? npcTag : Style.SpeakerColor))
                    {
                        float sy = pad + Math.Max(1f, 2 * unit);
                        float off = Math.Min(tickerOff, tickerOverflow);
                        float offSrc = Math.Min(tickerOff, tickerOverflowSrc);
                        // 中文这行自己没超宽就居中；英文特别长把条撑宽时，中文不再孤零零贴在左边
                        float x1 = tickerOverflow > 0.5f ? pad - off
                                                        : pad + Math.Max(0f, inner - lineW) * 0.5f;
                        float boxW = Math.Max(inner, lineW) + 6;
                        // 英文行跟「整整一条中文（连前缀）」对齐居中：两行中心在同一条竖线上，看着才是一块
                        float srcX = pad + (lineW - w2) * 0.5f;
                        if (srcX + w2 > pad + inner) srcX = pad + inner - w2;
                        if (srcX < pad) srcX = pad;
                        // 英文行的 y 只算一次，黑影和填充必须用同一个值（错开就会看着像加了阴影）
                        float enY = pad + h1 + gapLine - h2 * 0.14f;
                        // 不滚动时别按 inner 裁：中文整行可能刚好比 inner 宽一两像素，
                        // 末尾那个「。」会被切掉一半
                        float clipW = (tickerOverflow > 0.5f || tickerOverflowSrc > 0.5f)
                            ? inner : Math.Max(inner, Math.Max(lineW, w2b) + 8f);
                        var st = g.Save();
                        g.SetClip(new RectangleF(pad, 0, clipW, hi));
                        // 黑影按「路人描边」这个值往四周描一圈（0 就不描）
                        float ring = Math.Max(0f, Style.OutNpc);
                        int ringN = ring < 1.5f ? 8 : (ring < 3f ? 12 : 20);
                        for (int ri = 0; ri < (ring <= 0f ? 0 : ringN); ri++)
                        {
                            double ra = Math.PI * 2 * ri / ringN;
                            float ox = (float)(Math.Cos(ra) * ring);
                            float oy = (float)(Math.Sin(ra) * ring);
                            if (tag.Length > 0)
                                g.DrawString(tag, f1, sh, new RectangleF(x1 + ox, pad + oy, boxW, h1 * 2.2f), sf);
                            g.DrawString(primary, f1, sh, new RectangleF(x1 + tagW + ox, pad + oy, boxW, h1 * 2.2f), sf);
                        }
                        // 英文行有自己的描边值：填 -1 才跟中文一样粗
                        float ringEn = Math.Max(0f, Style.EnRing(Style.EnOutLane, Style.OutNpc));
                        int ringEnN = ringEn < 1.5f ? 8 : (ringEn < 3f ? 12 : 20);
                        for (int ri = 0; ri < (ringEn <= 0f ? 0 : ringEnN); ri++)
                        {
                            double ra = Math.PI * 2 * ri / ringEnN;
                            float ox = (float)(Math.Cos(ra) * ringEn);
                            float oy = (float)(Math.Sin(ra) * ringEn);
                            if (source.Length > 0)
                                g.DrawString(source, f2, sh, new RectangleF(srcX - offSrc + ox, enY + oy,
                                    Math.Max(inner, w2b) + 6, h2 * 2.2f), sf);
                        }
                        if (tag.Length > 0)
                            g.DrawString(tag, f1, tagB, new RectangleF(x1, pad, boxW, h1 * 2.2f), sf);
                        g.DrawString(primary, f1, tb, new RectangleF(x1 + tagW, pad, boxW, h1 * 2.2f), sf);
                        if (source.Length > 0)
                            g.DrawString(source, f2, eb, new RectangleF(srcX - offSrc, enY,
                                Math.Max(inner, w2b) + 6, h2 * 2.2f), sf);
                        g.Restore(st);
                    }
                }
                Premultiply(bmp);

                int dx = (int)Math.Round(scr.Width * Style.NpcShiftX / 100f);
                int gapLane = (int)(2 * unit);
                int top;
                // 往主条方向找“上一条还在显示的字幕”，叠在它外侧；
                // 多线全开时就是 主条 → 路人 → 警用 → 歌词 这么一路往上排
                var main = PreviousLane();
                bool anchored = main != null;
                // 顶部 = 屏幕上方独立一条（不跟主条捆一起）；底部 = 照旧贴主条外侧往上叠
                if (Style.NpcPos == "top") top = anchored ? main.Top + main.Height + gapLane : (int)Math.Round(scr.Height * 0.06f);
                else if (anchored) top = main.Top - gapLane - hi;
                else top = (int)Math.Round(scr.Height * 0.76f) - hi;
                top += (int)Math.Round(scr.Height * Style.NpcShiftY / 100f);   // 路人车道自己的高低微调
                var plate = PoliceHud;
                if (plate != null && plate != this && plate.Visible && plate.Height > 8
                    && !(anchored && plate == main))
                {
                    int l = anchored || Style.NpcSide == "center" ? (scr.Width - wi) / 2 + dx : dx;
                    if (Style.NpcSide == "right") l = scr.Width - wi + dx;
                    bool overlapX = l < plate.Right && l + wi > plate.Left;
                    if (overlapX && top + hi > plate.Top - gapLane / 2 && top < plate.Bottom + gapLane)
                        top = plate.Top - gapLane - hi;
                }
                // 迟滞：牌匾高度每秒都在变，差不到 6 逻辑像素就别动，免得抖
                if (logSet && logW == wi && logH == hi && Math.Abs(top - logT) < (int)(6 * unit)) top = logT;

                int wantL = Style.NpcSide == "left" ? dx
                          : (Style.NpcSide == "right" ? scr.Width - wi + dx : (scr.Width - wi) / 2 + dx);
                if (wantL < 0) wantL = 0;
                if (wantL > scr.Width - wi) wantL = Math.Max(0, scr.Width - wi);
                if (top < 0) top = 0;
                if (top > scr.Height - hi) top = Math.Max(0, scr.Height - hi);
                // 只算逻辑坐标，别直接改窗口 Left/Top（那会先把窗口挪到未缩放的位置，再被拉回来＝闪）
                SizeToApplied(wi, hi, wantL, top);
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
    long demoPrevChangeUs, demoPrevSeenUs;
    public bool DemoStatusOn;

    // 演示卡的填充进度：0 = 只有头部（目视/搜索），每走一步多一行信息，5 = 塞满。
    // 布局和演示里用定时器一步一步推，看着就是「警情一条条报过来，卡片慢慢长满」。
    static int demoFill;
    static Dictionary<string, object> DemoStatus()
    {
        var st = new Dictionary<string, object>();
        var ws = new Dictionary<string, object>(); ws["state"] = "pursuit"; st["wantedStyle"] = ws;
        var vis = new Dictionary<string, object>(); vis["state"] = "visual"; vis["updatedAt"] = "demo"; st["visual"] = vis;
        var sea = new Dictionary<string, object>(); sea["state"] = "active"; st["search"] = sea;
        if (demoFill >= 1)
        {
            var loc = new Dictionary<string, object>(); loc["place"] = "滨海大道 1200 号"; loc["direction"] = "向北"; st["location"] = loc;
        }
        if (demoFill >= 2)
        {
            var mob = new Dictionary<string, object>(); mob["description"] = "轿车"; mob["colorLabel"] = "黑色"; st["mobility"] = mob;
        }
        if (demoFill >= 3)
        {
            var sus = new Dictionary<string, object>(); sus["label"] = "2 名嫌犯"; st["suspects"] = sus;
        }
        if (demoFill >= 4)
        {
            var app = new Dictionary<string, object>(); app["description"] = "男性 · 中等身材"; st["appearance"] = app;
        }
        if (demoFill >= 5)
        {
            var p1 = new Dictionary<string, object>();
            var pt = new Dictionary<string, object>();
            var tp = new Dictionary<string, object>(); tp["colorLabel"] = "黑色"; tp["type"] = "连帽衫"; pt["top"] = tp;
            var sd = new Dictionary<string, object>(); sd["colorLabel"] = "深色"; sd["type"] = "长裤"; pt["bottom"] = sd;
            var hg = new Dictionary<string, object>(); hg["colorLabel"] = "灰色"; hg["type"] = "棒球帽"; pt["headgear"] = hg;
            p1["parts"] = pt;
            st["clothing"] = new List<object> { p1 };
        }
        if (demoFill >= 6)
        {
            var thr = new Dictionary<string, object>(); thr["label"] = "持械 · 极度危险"; st["threat"] = thr;
        }
        if (demoFill >= 7)
        {
            // 支援单位（原生卡底部那排 chip）：路障已设、直升机在场、特警在途、警犬在途。
            // 四枚正好验证「三个一行、第 4 个换行」
            demoDepTick++;
            string tick = "demo" + demoDepTick;
            var dep1 = new Dictionary<string, object>(); dep1["unit"] = "路障"; dep1["stage"] = "on_scene"; dep1["label"] = "公路路障已设置"; dep1["updatedAt"] = tick;
            var dep2 = new Dictionary<string, object>(); dep2["unit"] = "空中单位"; dep2["stage"] = "on_scene"; dep2["updatedAt"] = tick;
            var dep3 = new Dictionary<string, object>(); dep3["unit"] = "特警"; dep3["stage"] = "en_route"; dep3["updatedAt"] = tick;
            var dep4 = new Dictionary<string, object>(); dep4["unit"] = "警犬"; dep4["stage"] = "en_route"; dep4["updatedAt"] = tick;
            // 六枚是卡片的上限（两行各三枚）：再加水上支援和军方，专门用来看「塞满」长什么样
            var dep5 = new Dictionary<string, object>(); dep5["unit"] = "水上支援"; dep5["stage"] = "on_scene"; dep5["updatedAt"] = tick;
            var dep6 = new Dictionary<string, object>(); dep6["unit"] = "军方"; dep6["stage"] = "en_route"; dep6["updatedAt"] = tick;
            st["deployments"] = new List<object> { dep1, dep2, dep3, dep4, dep5, dep6 };
        }
        // 演示里也要有「警情变更」那条红框：它是状态卡下面 6.5 秒自动退场的临时条，
        // updatedAt 每 4 秒换一次，Seen() 重新计时，红框就不会在演示中途过期消失
        if (demoFill >= 2)
        {
            var ev = new Dictionary<string, object>();
            ev["label"] = "特警已到场 · 请求封锁周边";
            ev["kind"] = "support";                                    // support = 红框那种
            ev["updatedAt"] = "demo" + (Worker.NowUs() / 4000000).ToString(CultureInfo.InvariantCulture);
            st["majorEvent"] = ev;
        }
        return st;
    }
    static int demoDepTick;

    // 有真实警情快照可用（不是假卡）
    // 只要收到过真实快照就拿它预览（过期也算）：假卡的行数、支援 chip 跟真卡差得远，
    // 一对比就是「预览和实际完全不同」。没有真实数据才退回假卡。
public bool HasRealStatus { get { return policeStatus != null && !DemoStatusOn; } }
    // 预览期间续命：不然真卡按 50 秒静默规则收掉，预览到一半卡片自己没了。
    // 但续命用的是真卡的计时器，退出预览必须还回原值，否则真卡会多留 50 秒。
    public void KeepStatusAlive()
    {
        if (!keepAliveOn) { keepAliveOn = true; keepAliveFromUs = lastPoliceChangeUs; keepAliveSeenUs = statusSeenUs; }
        lastPoliceChangeUs = Worker.NowUs();
        statusSeenUs = Worker.NowUs();
    }
    public void ReleaseStatusAlive()
    {
        if (!keepAliveOn) return;
        keepAliveOn = false;
        lastPoliceChangeUs = keepAliveFromUs;
        statusSeenUs = keepAliveSeenUs;
        try
        {
            double idle = lastPoliceChangeUs == 0 ? -1 : (Worker.NowUs() - lastPoliceChangeUs) / 1000000.0;
            Log("[警情] 预览结束：计时还原，真卡静默 " + idle.ToString("0.0") + " 秒（≥50 就立刻收）");
        }
        catch { }
        Render();
    }
    long keepAliveFromUs, keepAliveSeenUs;
    bool keepAliveOn;
    // 自测用：直接塞一份快照（--polsparse 用它造「信息很少」的卡）
    public void SetStatusForTest(Dictionary<string, object> d)
    {
        DemoStatusOn = false;
        policeStatus = d;
        lastPoliceChangeUs = Worker.NowUs();
        statusSeenUs = Worker.NowUs();
    }

    public void EnterDemoStatus()
    {
        if (!DemoStatusOn)
        {
            demoPrevStatus = policeStatus;
            demoPrevChangeUs = keepAliveOn ? keepAliveFromUs : lastPoliceChangeUs;
            demoPrevSeenUs = keepAliveOn ? keepAliveSeenUs : statusSeenUs;
            keepAliveOn = false;
            DemoStatusOn = true;
        }
        demoFill = 0;                       // 每次进演示都从头长起：先只有头部，再一条条加上去
        policeStatus = DemoStatus();
        lastPoliceChangeUs = Worker.NowUs();
        statusSeenUs = Worker.NowUs();
    }

    // 演示里「重新贴一次样例」：保留已经填到第几步，只按当前步数重画。
    // 以前每次都走 EnterDemoStatus，它会 demoFill = 0，于是改任何设置（比如点歌词对齐）
    // 都让警情卡缩回只剩头部，看着像预览被清零。
    public void RefreshDemoStatus()
    {
        if (!DemoStatusOn) return;
        policeStatus = DemoStatus();
        lastPoliceChangeUs = Worker.NowUs();
        statusSeenUs = Worker.NowUs();
        try { Render(); } catch { }
    }

    // 演示里推进一步：多一行信息。走满 7 步就不再动，卡片停在「塞满」的样子。
    public void DemoFillStep()
    {
        if (!DemoStatusOn || demoFill >= 7) return;
        demoFill++;
        policeStatus = DemoStatus();
        lastPoliceChangeUs = Worker.NowUs();
        statusSeenUs = Worker.NowUs();
        try { Render(); } catch { }
        Log("[演示] 警情卡片填充 " + demoFill + "/7");
    }

    public void ClearDemoStatus()
    {
        if (!DemoStatusOn) return;
        DemoStatusOn = false;
        demoFill = 0;
        policeStatus = demoPrevStatus;
        lastPoliceChangeUs = demoPrevChangeUs;
        statusSeenUs = demoPrevSeenUs;
        demoPrevStatus = null;
        demoPrevChangeUs = 0;
        demoPrevSeenUs = 0;
    }
    long standDownUs;       // 首次看到"全体撤退"的时刻；显示 8 秒后收卡
    long heatUs;            // 首次进入区域警戒的时刻；留 8 秒给人看清就收卡
    bool heatCardDone;      // 本轮区域警戒已经收过卡：heat 期间不再重弹，离开 heat 时连同档案一起清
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

    // 区域警戒时把支援单位的历史键全清掉：清掉之后新一轮追捕的芯片能立刻出现，
    // 不会被上一轮的「首次看到」和撤离 10 秒规则压着
    void ClearDeploymentSeen()
    {
        if (seenAt.Count == 0) return;
        var drop = new List<string>();
        foreach (var k in seenAt.Keys) if (k.StartsWith("dep@", StringComparison.Ordinal)) drop.Add(k);
        foreach (var k in drop) seenAt.Remove(k);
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
    long lastPlateTalkUs;       // 牌匾上最近一次真的有字（＝警用电台还在播）
    string policeSig = "";
    string renderedSig = "";    // 上一次真正画上去的快照签名
    long lastPlateUs;           // 上一次画牌匾的时刻（限流用）

    public void SetPolice(Dictionary<string, object> d)
    {
        if (d == null)
        {
            // worker 的 null 来自音频断流（gap/stale_pcm/reset），不代表案件结束，
            // 只是"这段时间没听见"，档案要留着。真正结束走 search=standdown 或静默超时。
            return;
        }
        if (DemoStatusOn) return;   // 演示期间用假状态，别让引擎的真警情来回覆盖（那就是卡在闪的原因）
        keepAliveOn = false;        // 已经有新事实了，续命记录作废
        policeStatus = d;
        statusSeenUs = Worker.NowUs();
        // 同一份快照会被反复下发，只有内容变过才算"有新警情"，用来给静默超时计时
        string sig = SV(SubDict(d, "lastReport"), "occurrence") + "@" + SV(SubDict(d, "lastReport"), "updatedAt")
                   + "@" + SV(SubDict(d, "wantedStyle"), "updatedAt") + "@" + SV(SubDict(d, "visual"), "updatedAt")
                   + "@" + SV(SubDict(d, "mobility"), "updatedAt") + "@" + SV(SubDict(d, "search"), "updatedAt");
        if (sig != policeSig) { policeSig = sig; lastPoliceChangeUs = Worker.NowUs(); }
        // 同一份快照引擎会一秒下发几十次；内容没变就只让它一秒钟重画一次，
        // 否则每来一次都整卡重绘，看着就在抖（"5秒前"那类相对时间仍会跟着刷）
        long nowUs = Worker.NowUs();
        // 板子上没字的时候（只剩状态卡）同一份快照不重复重画，一秒一次就够；
        // 有字幕时不能跳，长句跑马灯要靠这个节拍推进
        bool idlePlate = (line1 ?? "").Trim().Length == 0 && (line2 ?? "").Trim().Length == 0;
        if (idlePlate && sig == renderedSig && nowUs - lastPlateUs < 900000L) return;
        renderedSig = sig; lastPlateUs = nowUs;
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

    // 屏幕上「这个单位此刻是什么阶段」的唯一口径：空中的口径按用户要的来
    // （申请＝在途，喊「正在赶来」＝已到场）。图标、文字、标红都读这一份，
    // 免得出现「写着已到场、颜色还是灰的在途」。
    // 这些单位只在无线电里被喊一句「正在赶去」，游戏根本不会补一条到场播报。
    // 让它们跟着快照走，就会永远霸占卡片（警力在途、水上单位在途那种）。
    // 军方类单位：芯片标红、阶段文案、部署判定都用这一份，避免三处各写一遍
    static bool IsMilUnit(string unit)
    {
        return unit.Contains("军方") || unit.Contains("军事") || unit == "坦克支援";
    }

    static bool ChipTransitBrief(string unit)
    {
        if (unit.StartsWith("水上", StringComparison.Ordinal) || unit.StartsWith("海岸", StringComparison.Ordinal))
            return true;
        switch (unit)
        {
            case "警力": case "增援": case "地面警力": case "地面支援": case "支援":
            case "快速响应单位": case "掩护支援": case "水警": case "消防":
            case "消防救援": case "拖车": case "谈判人员": case "鉴证人员": case "兽医":
                return true;
        }
        return false;
    }

    static string DispPhase(Dictionary<string, object> it)
    {
        string unit = SV(it, "unit");
        string phase = SupportPhase(SV(it, "stage"));
        if (unit.StartsWith("空中", StringComparison.Ordinal))
        {
            if (phase == "pending") phase = "incoming";
            else if (phase == "incoming") phase = "on_scene";
        }
        // 军方「派出增援」是已经出发，不是还在排队等命令，按部署中走
        else if (phase == "pending" && IsMilUnit(unit) && SV(it, "stage") == "dispatched") phase = "deploying";
        return phase;
    }

    static string StageGlyphOf(Dictionary<string, object> it)
    {
        switch (DispPhase(it))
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
        string phase = DispPhase(it);
        // 空中支援不止直升机（还有固定翼、无人机），屏上统一叫「空中支援」，
        // 只有单位本身写明机型时才用具体名
        if (unit == "空中单位" || unit == "空中支援") unit = "空中支援";
        else if (unit == "警犬单位") unit = "警犬";
        else if (unit == "战术单位") unit = "战术";
        else if (unit == "地面警力") unit = "警力";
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

    // 按「 · 」分段折行：衣着、外观这类用「 · 」拼起来的长值，
    // 断行要落在间隔符号上，不能从「下装」两个字中间劈开
    static List<string> WrapSeg(Graphics gm, string s, Font f, float maxW)
    {
        var res = new List<string>();
        if (s == null) return res;
        s = s.Trim();
        if (s.Length == 0) return res;
        if (s.IndexOf(" · ") < 0) return WrapLines(gm, s, f, maxW);
        var segs = s.Split(new string[] { " · " }, StringSplitOptions.None);
        string cur = "";
        foreach (var sg in segs)
        {
            string cand = cur.Length == 0 ? sg : cur + " · " + sg;
            if (cur.Length > 0 && gm.MeasureString(cand, f, PointF.Empty, StringFormat.GenericTypographic).Width > maxW)
            {
                res.Add(cur);
                cur = sg;
            }
            else cur = cand;
        }
        if (cur.Length > 0) res.Add(cur);
        // 单个分段自己就超宽：退回按字符折，至少别溢出卡边
        var outp = new List<string>();
        foreach (var line in res)
        {
            if (gm.MeasureString(line, f, PointF.Empty, StringFormat.GenericTypographic).Width <= maxW) outp.Add(line);
            else outp.AddRange(WrapLines(gm, line, f, maxW));
        }
        return outp;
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

    public int lastCardW, lastCardRows, lastCardChips;
    public string lastChipText = "";   // 诊断：这一帧芯片上到底写了什么（空中支援在途 / 等待空中支援 …）   // 诊断：这帧卡片多宽、几行、几枚支援 chip
    long lastCardShownUs;                      // 卡片上一次真的画出来的时刻（用来判断「3 分钟没露面」）
    Bitmap BuildStatusCard(float unit)
    {
        // 卡片连着 3 分钟没露过面：上一轮的警情档案整份丢掉。
        // 上游从不主动置空（音频断流送 null 这里也 return），不清的话下次开打会先闪一遍旧信息。`n        // statusSeenUs 也得老：新一轮第一条状态刚到就清，会把刚收到的新档案抹掉。
        if (policeStatus != null && lastCardShownUs != 0 && Worker.NowUs() - lastCardShownUs > 180000000L && Worker.NowUs() - statusSeenUs > 180000000L)
        {
            Hud.Log("[警情] 卡片 3 分钟没显示，清掉上一轮的记录");
            policeStatus = null; policeSig = ""; lastPoliceChangeUs = 0; lastPlateTalkUs = 0;
            statusSeenUs = 0; seenAt.Clear(); lastCardNull = null;
        }
        var d = policeStatus;
        if (!Style.PoliceOn || !Style.PoliceStatusOn) { NoteCardOff("开关关", d); return null; }
        if (d == null) { NoteCardOff("无状态", null); return null; }
        // 上游只在听到新的警用语音时刷新状态，从不主动置空：50 秒没有任何新事实，
        // 说明这起事件已经结束，卡片退场（新一轮通缉里有新通话会重新弹出来）。
        // 但「警用电台还在播」也算新事实：以前只认状态字段，播报没停、卡片先被收掉，
        // 用户看到的就是「警用电台没有卡片，但卡片下面那条字幕有」。
        long idleFrom = Math.Max(lastPoliceChangeUs, lastPlateTalkUs); bool talkNow = (PoliceHud != null && PoliceHud.PoliceTalkingNow()) || (PoliceExtraHud != null && PoliceExtraHud.PoliceTalkingNow()); if (talkNow) idleFrom = Worker.NowUs();
        if (idleFrom != 0 && Worker.NowUs() - idleFrom > 90000000) { NoteCardOff("静默90秒", d); return null; }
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
        // 区域警戒：追捕已经结束，卡片只剩「还在被通缉」这一条。以前要等 90 秒
        // 全静默才收，heat 期间电台零星一喊还不断续命，卡片能挂好几分钟。
        // 现在进入 heat 先清掉上一轮的单位键，留 8 秒让人看清，就整张收掉；
        // 下次有警情是新快照，卡片和 chip 都从空白重建。
        if (ws.IndexOf("heat") == 0)
        {
            if (heatUs == 0) { heatUs = Worker.NowUs(); ClearDeploymentSeen(); }
            if (Worker.NowUs() - heatUs > 8000000L)
            {
                if (!heatCardDone)
                {
                    heatCardDone = true;
                    NoteCardOff("区域警戒 8 秒", d);
                    // 收卡的同时把这一轮的档案清掉：卡片没了，数据也不留，
                    // 下次再来的任何状态都是一张从零开始的新卡。
                    // heatCardDone 已经挡住了 heat 期间的重弹，清空不会引起反复闪卡。
                    policeStatus = null; policeSig = ""; statusSeenUs = 0;
                    lastPoliceChangeUs = 0; lastPlateTalkUs = 0;
                    seenAt.Clear(); lastCardNull = null;
                }
                return null;
            }
            // 8 秒到点收掉之后，heat 期间来了新的 heat 播报也不再重弹，免得收一张又弹一张
            if (heatCardDone) return null;
        }
        else if (heatUs != 0)
        {
            // 离开区域警戒（又被打回追捕，或换了新案子）：这一轮的档案整份丢掉。
            // 不清的话，下一轮会带着上一轮的威胁、外观、目视时间一起画出来，
            // 卡片看着像旧的，chip 也会按旧历史判断新鲜度。
            heatUs = 0; heatCardDone = false;
            policeStatus = null; policeSig = ""; statusSeenUs = 0;
            lastPoliceChangeUs = 0; lastPlateTalkUs = 0;
            seenAt.Clear(); lastCardNull = null;
        }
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
        // 支援单位：原生状态卡底部那排 chip，跟快照同寿，按阶段紧急度排序
        var deps = new List<string[]>();
        var depAlarm = new List<bool>();
        // 已逃脱 / 转入区域警戒：追捕结束，直升机、战术、警犬这些都不在场上了，
        // 卡片只留特征（外观、威胁）。不清键的话它们会挂到下次追捕开头。
        bool heatMode = dstate.IndexOf("heat") == 0;
        if (heatMode) ClearDeploymentSeen();
        object depObj;
        if (!heatMode && d.TryGetValue("deployments", out depObj) && depObj != null)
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
                    // 急救不上支援芯片：卡片位置留给警力 / 特警 / 直升机这些追捕要素
                    string dUnit = SV(it, "unit");
                    if (dUnit == "急救" || dUnit == "急救单位" || dUnit == "EMS") continue;
                    // 引擎不重复播报同一状态，按「首次看到」硬过期会把还在场的单位抹掉。
                    // 只在明确走到 withdrawn 之后留 10 秒做确认，其余跟着快照生命周期走。
                    if (SupportPhase(SV(it, "stage")) == "withdrawn"
                        && Worker.NowUs() - Seen("dep@" + SV(it, "unit") + "@" + SV(it, "updatedAt")) > 10000000) continue;
                    // 辅助单位在途只是「正在赶去」，很短时间没有下文就自己退场；
                    // 特警、警犬、路障、空中这些主力单位仍跟着快照走。
                    string dPhase0 = DispPhase(it);
                    if ((dPhase0 == "incoming" || dPhase0 == "pending") && ChipTransitBrief(dUnit)
                        && Worker.NowUs() - Seen("dep@" + SV(it, "unit") + "@" + SV(it, "updatedAt")) > 15000000) continue;
                    keep.Add(it);
                }
                keep.Sort((a, b) => SupportRank(SupportPhase(SV(a, "stage"))).CompareTo(SupportRank(SupportPhase(SV(b, "stage")))));
                if (keep.Count > 6) keep = keep.GetRange(0, 6);
                // 图标、文字、标红都读 DispPhase：写着「已到场」的就得是红的，
                // 不能文字按一套、颜色按另一套
                foreach (var it in keep)
                {
                    deps.Add(new string[] { StageGlyphOf(it), StageLabel(it) });
                    // 军方在途也按警报色走：军事介入本身就是威胁升级，
                    // 而且这批语音只有一句「正在赶来」，游戏不会补到场播报。
                    string du3 = SV(it, "unit");
                    bool mil = IsMilUnit(du3);
                    string ph3 = DispPhase(it);
                    depAlarm.Add(ph3 == "on_scene" || (mil && (ph3 == "incoming" || ph3 == "deploying")));
                }
            }
        }
        if (rows.Count > 6) rows = rows.GetRange(0, 6);
        if (head.Length == 0 && rows.Count == 0 && deps.Count == 0) { NoteCardOff("无可显示字段", d); return null; }
        lastCardNull = null;

        float pScale = Math.Max(8, Math.Min(48, Style.PoliceSize)) / 16f;
        int pxHead = Math.Max(11, (int)Math.Round(17 * unit * pScale));
        int pxBody = Math.Max(9, (int)Math.Round(14 * unit * pScale));
        int pxMeta = Math.Max(8, (int)Math.Round(12 * unit * pScale));
        float pad = 16 * unit * pScale, padV = 13 * unit * pScale, labelW = 0f, colGap = 10 * unit * pScale;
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

            // 标签列宽按实际标签量，并永远预留行首图标那一格：
            // 「最后位置/载具」有图标、「嫌犯/外观」没有，以前没图标的行会顶到最左，
            // 于是信息多和信息少的卡，整列左边界不一样，看着像两张卡。
            float gutter = 17 * unit * pScale;
            float labelMax = 0f;
            foreach (var r in rows)
                labelMax = Math.Max(labelMax, gm.MeasureString(r[0], fMeta, PointF.Empty, StringFormat.GenericTypographic).Width);
            labelW = labelMax + gutter + 4 * unit * pScale;

            // chip 宽度先量出来：三枚 chip 能挤一行时把卡加宽到刚好放下（原生也是按内容撑宽）
            var chipWidths = new List<float>();
            foreach (var dp in deps)
            {
                float g0 = gm.MeasureString(dp[0], fMeta, PointF.Empty, StringFormat.GenericTypographic).Width;
                float l0 = gm.MeasureString(dp[1], fMeta, PointF.Empty, StringFormat.GenericTypographic).Width;
                chipWidths.Add(15 * unit * pScale + g0 + 5 * unit * pScale + l0);
            }
                        // 支援单位一行最多三枚（三个就换行）。卡宽按「最宽的那一行」撑到刚好放下三枚，
            // 以前上限是 400，三枚一挤就被打回 2+1 两行，看着跟「满三个换行」的说法对不上。
            // 卡片宽度固定，不跟着支援单位数量外扩：
            // 以前 chip 一多就把卡撑宽（300→400→560），贴左时右边缘往外顶、贴右时左边缘往外顶，
            // 看着像卡片自己在长。现在宽度只认设置里的定宽，没设就是 400 逻辑像素，
            // chip 在这个宽度里排，一行三枚放不下就提前换行。
            float cardW = 400 * unit * pScale;
            if (Style.PoliceCardW > 0) cardW = Math.Max(200 * unit, Style.PoliceCardW * unit);
            float valW = cardW - pad * 2 - labelW - colGap;
            float headH = fHead.GetHeight(gm), bodyH = fBody.GetHeight(gm), metaH = fMeta.GetHeight(gm);

            var wrapped = new List<List<string>>();
            float rowsH = 0;
            foreach (var r in rows)
            {
                // 衣着这类「 · 」拼起来的长值按间隔断行，别从词中间劈开
                var ls = WrapSeg(gm, r[1], fBody, valW);
                if (ls.Count == 0) ls.Add("");
                wrapped.Add(ls);
                rowsH += ls.Count * bodyH + (ls.Count - 1) * lineGap + rowGap;
            }
            float h = padV * 2 + headH + 10 * unit + 1 + 10 * unit + rowsH;

            // 支援单位 chip 的换行布局：一行最多三枚，三枚排满第 4 枚才换行。
            // 以前是「按宽度贪心 + 最后一行只剩一枚就均分」，三枚会被拆成 2+1，
            // 跟「满三个就换行」的说法对不上，所以改成固定三枚一行。
            float chipH = Math.Max(18 * unit * pScale, metaH + 6 * unit * pScale);
            float chipGap = 5 * unit * pScale;
            float innerW = cardW - pad * 2;
            var chipRows = new List<List<int>>();
            var chipCur = new List<int>();
            float chipCx = 0;
            for (int i = 0; i < deps.Count; i++)
            {
                float cw0 = i < chipWidths.Count ? chipWidths[i] : 0f;
                if (chipCur.Count > 0 && (chipCur.Count >= 3 || chipCx + cw0 > innerW))
                {
                    chipRows.Add(chipCur); chipCur = new List<int>(); chipCx = 0;
                }
                chipCur.Add(i);
                chipCx += cw0 + chipGap;
            }
            if (chipCur.Count > 0) chipRows.Add(chipCur);
            float chipsH = chipRows.Count > 0 ? chipGap + chipRows.Count * chipH + (chipRows.Count - 1) * chipGap : 0;
            h += chipsH;
            int wi = (int)Math.Ceiling(cardW) + 1, hi = (int)Math.Ceiling(h) + 1;
            lastCardW = wi; lastCardRows = rows.Count; lastCardChips = deps.Count; lastCardShownUs = Worker.NowUs();
            {
                var ct = new List<string>();
                foreach (var dp in deps) ct.Add(dp[1]);
                lastChipText = string.Join("|", ct.ToArray());
            }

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
                    float lx = pad + gutter;      // 有没有图标都从这里起，标签左边界恒定
                    if (icon.Length > 0)
                        DrawRowIcon(g, icon, pad, y + metaH * 0.55f, 13 * unit * pScale, Color.FromArgb(181, 185, 192));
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
                            float cw = 15 * unit * pScale + gw + 5 * unit * pScale + lw;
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
                                g.DrawString(gch, fMeta, gb, new RectangleF(cx2 + 6 * unit * pScale, y, gw + 3, chipH), sfV);
                            using (var lb2 = new SolidBrush(alarm ? Color.FromArgb(255, 255, 255) : Color.FromArgb(240, 240, 240)))
                                g.DrawString(lbl, fMeta, lb2, new RectangleF(cx2 + 6 * unit * pScale + gw + 4 * unit * pScale, y, lw + 3, chipH), sfV);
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
        if (!Style.PoliceOn || (!Style.PoliceStatusOn && !PreviewForce)) return null;   // 跟状态卡同一个开关；演示/布局里无视它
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
        // 红色只给主力支援到场（特警 / 警犬 / 路障 / 空中支援）
        bool crit = kind == "support";
        float remain = (float)Math.Max(0, Math.Min(1, 1 - age / 6.5));

        float pScale = Math.Max(8, Math.Min(48, Style.PoliceSize)) / 16f;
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
                float unit = Style.UnitFor(LaneKey);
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
        // 主条英文超宽时也横向滚（跟警用那几条同一套时间基准）
        if (Style.MusicEnScroll && tickerOverflowSrc > 2f && untilUs > Worker.NowUs())
        {
            float unit = Style.UnitFor(LaneKey);
            long el = (Worker.NowUs() - tickerStartUs) / 1000;
            float v = el > 1200 ? (el - 1200) * 42f * unit / 1000f : 0f;
            if (v <= tickerOverflowSrc + 24f * unit)
            {
                if (Math.Abs(v - tickerOff) > 0.5f) { tickerOff = v; Render(); }
            }
            else { tickerStartUs = Worker.NowUs(); tickerOff = 0f; Render(); }
        }
    }

    void Render()
    {
        if (!IsHandleCreated) return;
        if (IsPolice)
        {
            if (PoliceMode == 2) RenderExtraPolice();
            else if (PoliceMode == 3) { if (LaneKind == "cap") RenderCapLane(); else RenderLane(); }
            else RenderPlate();
            return;
        }
        int w = logW > 0 ? logW : Width, h = logH > 0 ? logH : Height;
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
                string en2 = Style.HideEn ? "" : line2;   // 关掉英文时主条也不画原句
                if (visibleOn && (line1.Length > 0 || en2.Length > 0))
                {
                    using (var white = new SolidBrush(Color.White))
                    using (var subBrush = new SolidBrush(Style.SubColor))
                    using (var enBrush = new SolidBrush(EnInk(Style.EnCol(Style.EnColorRadio, Style.SubColor))))
                    using (var spkBrush = new SolidBrush(Style.SpeakerColor))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    using (var sfL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    using (var f1 = new Font("Microsoft YaHei UI", (float)Math.Round(FitSize(g, line1, fontSize)), FontStyle.Regular, GraphicsUnit.Pixel))
                    using (var f2 = EnFace(Style.MusicEnScroll
                            ? Math.Max(9f, (float)Style.EnPxFrom(fontSize))
                            : EnFitPx(en2, Math.Max(9f, (float)Style.EnPxFrom(fontSize)), Math.Max(400f, w - 16f), Math.Min(Math.Max(9f, (float)Style.EnPxFrom(fontSize)), Math.Max(11f, fontSize * 0.38f)))))
                    {
                        float h1 = f1.GetHeight(g);
                        float h2 = f2.GetHeight(g);
                        // 原生 Column spacing 3 是 1080p 逻辑像素，这里按 DPI 一起放大；
                        // 英文行整体缩了一档，行距同步收一点，两行才贴成一组
                        float gap = 1.5f * Math.Max(1f, fontSize / Math.Max(1f, Style.SubSize));
                        float totalH = 0;
                        if (line1.Length > 0) totalH += h1;
                        if (en2.Length > 0) totalH += h2 + gap;
                        float y = (h - totalH) / 2f;
                        string tag = TagText(speaker, Style.SpeakerModeMain);
                        // 英文行对齐到中文正文（前缀那截不算）
                        float tagInk2 = 0f, bodyInk2 = 0f, bodyLeft2 = 0f;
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
                                tagInk2 = tagInk;
                                float txtInk = g.MeasureString(line1, f1, PointF.Empty, tgn).Width;
                                float total = tagInk + txtInk;
                                float x0 = sideL ? sidePad : (sideR ? w - sidePad - total : (w - total) / 2f);
                                if (x0 < 8) x0 = 8;
                                bodyInk2 = txtInk; bodyLeft2 = x0 + tagInk;
                                var rTag = new RectangleF(x0, y, w - x0, h1);
                                var rTxt = new RectangleF(x0 + tagInk, y, w - x0 - tagInk, h1);
                                DrawMasked(g, go, tag, f1, rTag, sfL, white, IsPolice ? Style.OutPolice : Style.OutRadio);
                                // 原生：电台/播客是粉，路人是暖黄
                                var tagColor = IsNpcSpeaker(speaker) ? npcTag : Style.SpeakerColor;
                                using (var tb = new SolidBrush(tagColor))
                                    gc.DrawString(tag, f1, tb, rTag, sfL);
                                DrawMasked(g, go, line1, f1, rTxt, sfL, white, IsPolice ? Style.OutPolice : Style.OutRadio);
                                gc.DrawString(line1, f1, subBrush, rTxt, sfL);
                                rect1 = new RectangleF(x0, y, total, h1);
                            }
                            else
                            {
                                var tgn = StringFormat.GenericTypographic;
                                float ink = g.MeasureString(line1, f1, PointF.Empty, tgn).Width;
                                float bx = sideL ? sidePad : (sideR ? w - sidePad - ink : (w - ink) / 2f);
                                if (bx < 8) bx = 8;
                                bodyInk2 = ink; bodyLeft2 = bx;
                                rect1 = new RectangleF(bx, y, ink, h1);
                                DrawMasked(g, go, line1, f1, new RectangleF(bx, y, w - bx, h1), sfL, white, IsPolice ? Style.OutPolice : Style.OutRadio);
                                gc.DrawString(line1, f1, subBrush, new RectangleF(bx, y, w - bx, h1), sfL);
                            }
                            y += h1;
                        }
                        if (en2.Length > 0)
                        {
                            var tgn2 = StringFormat.GenericTypographic;
                            float ink2 = g.MeasureString(en2, f2, PointF.Empty, tgn2).Width;
                            // 「英文长句滚动」打开时保住字号：放不下就横向滚，不再压字号
                            float enPad = 8f;
                            float avail2 = Math.Max(20f, w - enPad * 2);
                            float over2 = Math.Max(0f, ink2 - avail2);
                            if (Style.MusicEnScroll) tickerOverflowSrc = over2;
                            float offE = over2 > 0.5f ? Math.Min(tickerOff, over2) : 0f;
                            // 英文行跟整条中文对齐居中（两行中心同一条竖线），不再按「正文」单独偏一格
                            float bx2;
                            if (over2 > 0.5f) bx2 = enPad;
                            else if (sideL || sideR) bx2 = sideL ? sidePad : w - sidePad - ink2;
                            else bx2 = (w - ink2) / 2f;
                            if (bx2 < 8) bx2 = 8;
                            if (over2 <= 0.5f && bx2 + ink2 > w - 4) bx2 = Math.Max(8f, w - 4 - ink2);
                            float enY = y + gap - h2 * 0.12f;
                            if (over2 > 0.5f) rect2 = new RectangleF(enPad, enY, avail2, h2);
                            else rect2 = new RectangleF(bx2, enY, ink2, h2);
                            var draw2 = new RectangleF(bx2 - offE, enY, Math.Max(avail2, ink2) + 6, h2);
                            // 英文描边跟中文同粗，边缘才和中文一个质感
                            float ringEn = Style.EnRing(Style.EnOutRadio, IsPolice ? Style.OutPolice : Style.OutRadio);
                            var stE = g.Save(); var stEo = go.Save();
                            if (over2 > 0.5f)
                            {
                                var clE = new RectangleF(enPad, 0, avail2, h);
                                g.SetClip(clE); go.SetClip(clE);
                            }
                            DrawMasked(g, go, en2, f2, draw2, sfL, white, ringEn);
                            gc.DrawString(en2, f2, enBrush, draw2, sfL);
                            g.Restore(stE); go.Restore(stEo);
                        }
                    }
                }
            }
            if (Tint)
                using (var g = Graphics.FromImage(maskFill))
                    g.FillRectangle(Brushes.White, 0, 0, Math.Min(300, w), 40);

            CompositeColor(maskFill, maskOut, colorMap, outbmp);
            if (Style.EnAlphaRadio < 100 && rect2.Height > 0) Style.FadeRect(outbmp, rect2, Style.EnAlphaRadio);
            // 原生 GameSubCaption.qml 的文字后面没有任何遮罩，这里也不铺
            bool wantDump = IsPolice ? DumpNextPolice : DumpNext;
            if (wantDump)
            {
                if (IsPolice) DumpNextPolice = false; else DumpNext = false;
                try
                {
                    outbmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, IsPolice ? "police-dump.png" : "hud-dump.png"),
                        System.Drawing.Imaging.ImageFormat.Png);
                    Log(string.Format("dump{0} rect1={1} rect2={2} line1='{3}' en2='{4}' visibleOn={5}",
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
            // 每列的不透明度先算好：原来每个像素都要除一次法和判一次 VeilProfile，几十万像素白烧一两毫秒
            int cw = x1 - x0;
            var colA = new float[cw];
            for (int x = x0; x < x1; x++)
            {
                float u = mode == 2 ? (spanB - x) / span : (x - spanA) / span;
                float a = VeilProfile(u);
                if (cutRight && w - 1 - x < cut) a *= (w - 1 - x) / cut;
                if (cutLeft && x < cut) a *= x / cut;
                colA[x - x0] = a * 255f * alpha;
            }
            for (int y = y0; y < y1; y++)
            {
                float top = (y - y0) / fp, bot = (y1 - 1 - y) / fp;
                float fy = Math.Min(1f, Math.Min(top, bot));
                if (fy <= 0f) continue;
                byte* p = (byte*)d.Scan0 + y * d.Stride;
                for (int x = x0; x < x1; x++)
                {
                    int i = x * 4;
                    if (p[i + 3] >= 8) continue;
                    float a = colA[x - x0] * fy;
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

    // 英文行统一走拉丁字体、字号取整：
    //   1) 中文那套字体的拉丁字重跟中文一样重，上下两行会互相抢，看着就是两块不相干的东西；
    //   2) 小数磅值会被 GDI+ 先渲染再缩放，边缘糊一层，像重影。
    public static Font EnFace(float pxPixels)
    {
        return new Font("Segoe UI", Math.Max(10f, (float)Math.Round(pxPixels)), FontStyle.Regular, GraphicsUnit.Pixel);
    }

    // 英文色跟中文一致（用户要「平常就好」）：只用字体和字号区分主次，不靠压暗
    public static Color EnInk(Color baseColor)
    {
        return baseColor;
    }


    // 英文比中文长很多时：先把这一行的字号压到「放得下」，压到下限还放不下才交给跑马灯。
    // 不压的话窗口会被英文一路撑到 82% 屏宽，中英两行看着像两条互不相干的字幕。
    public static float EnFitPx(string s, float px, float maxW, float floorPx)
    {
        if (s == null || s.Length == 0) return px;
        using (var g = Graphics.FromHwnd(IntPtr.Zero))
        using (var f = new Font("Segoe UI", Math.Max(10f, (float)Math.Round(px)), FontStyle.Regular, GraphicsUnit.Pixel))
        {
            float w = g.MeasureString(s, f, PointF.Empty, StringFormat.GenericTypographic).Width;
            if (w <= maxW || w <= 0f) return px;
            return Math.Max(floorPx, px * maxW / w);
        }
    }

    public static void DrawMasked(Graphics fillG, Graphics outG, string s, Font f, RectangleF r, StringFormat sf, Brush b)
    {
        DrawMasked(fillG, outG, s, f, r, sf, b, 1f);
    }

    // ring = 描边粗细（屏幕像素）。0 就不描；1 就是原来那圈 1px。
    // 按圆周取点而不是 3×3 方阵，粗一点的时候边缘才是圆的，不会出方格齿。
    public static void DrawMasked(Graphics fillG, Graphics outG, string s, Font f, RectangleF r, StringFormat sf, Brush b, float ring)
    {
        fillG.DrawString(s, f, b, r, sf);
        if (ring <= 0f) return;
        int n = ring < 1.5f ? 8 : (ring < 3f ? 12 : 20);
        for (int i = 0; i < n; i++)
        {
            double a = Math.PI * 2 * i / n;
            float dx = (float)(Math.Cos(a) * ring);
            float dy = (float)(Math.Sin(a) * ring);
            outG.DrawString(s, f, b, new RectangleF(r.X + dx, r.Y + dy, r.Width, r.Height), sf);
        }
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

    public static unsafe void CompositeRange(byte* pf0, byte* po0, byte* pd0, int stride, int from, int to, int w, Color[] rowColor)
    {
        for (int y = from; y < to; y++)
        {
            byte* pf = pf0 + y * stride;
            byte* po = po0 + y * stride;
            byte* pd = pd0 + y * stride;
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
                    aa = aa * c.A / 255;
                    if (aa <= 0) { pd[i] = pd[i + 1] = pd[i + 2] = pd[i + 3] = 0; continue; }
                    pd[i] = (byte)(c.B * aa / 255); pd[i + 1] = (byte)(c.G * aa / 255); pd[i + 2] = (byte)(c.R * aa / 255);
                    pd[i + 3] = (byte)aa;
                }
                else { pd[i] = 0x18; pd[i + 1] = 0x14; pd[i + 2] = 0x14; pd[i + 3] = (byte)a; }
            }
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
            int stride = df.Stride;
            IntPtr p1 = df.Scan0, p2 = dout.Scan0, p3 = dd.Scan0;
            int nchunk = Math.Min(Math.Max(1, Environment.ProcessorCount), 16);
            int per = (h + nchunk - 1) / nchunk;
            var tasks = new System.Threading.Tasks.Task[nchunk];
            for (int ci = 0; ci < nchunk; ci++)
            {
                int a0 = ci * per, b0 = Math.Min(h, a0 + per);
                if (a0 >= b0) { tasks[ci] = null; continue; }
                tasks[ci] = System.Threading.Tasks.Task.Factory.StartNew(() => { unsafe { CompositeRange((byte*)p1, (byte*)p2, (byte*)p3, stride, a0, b0, w, rowColor); } });
            }
            for (int ci = 0; ci < nchunk; ci++) if (tasks[ci] != null) tasks[ci].Wait();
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
            // 上限跟着分辨率走：1920 宽是 1500px，4K 就是 3000px，
            // 否则 4K 下长句被压小、短句不压，看上去同一条字幕两种大小
            float cap = 1500f * Math.Max(1f, Style.K());
            if (w > cap) return Math.Max(14f, size * cap / w);
            return size;
        }
    }

    // 把位图贴到分层窗口（DIBSection + 预乘 alpha）
    void Apply(Bitmap bmp)
    {
        int baseW = bmp.Width, baseH = bmp.Height;
        string lk = LaneKey;
        bool owned;
        surfaceBlank = false;
        bmp = LayoutBitmap(bmp, lk, LayoutEdit, out owned);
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
            if (owned) bmp.Dispose();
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
            // 布局里正拖着这条：位置必须停在手指放的地方。
            // UpdateLayeredWindow 会顺带把窗口挪到 dst，以前这里一律按锚点算，
            // 于是一有刷新就把窗口拽回旧锚点、下一帧再拖回来，看着就是来回闪。
            Point pos = (LayoutEdit && dragMove)
                ? new Point(appliedLeft, appliedTop)
                : LayoutDest(lk, baseW, baseH, w, h);
            appliedLeft = pos.X; appliedTop = pos.Y; appliedW = w; appliedH = h;
            // 老配置只有中心锚 free_police：第一次画出来时把当前左上角记成边锚，
            // 之后再遇到长通报变宽，就按这个边钉住，不用用户重新拖一遍
            if (LaneKey == "police" && w >= 200 && h >= 60 && Style.EdgeOf("police") == null && Style.FreeOf("police") != null)
            {
                // 存的是「内容」那一块：留白是给窄条挪位置用的，不能算进钉住的位置，
                // 否则下次用同样的偏移会更偏一截
                int z2 = Style.ZoomOf(LaneKey);
                int pl = (int)Math.Round(destPadL * z2 / 100.0), pt = (int)Math.Round(destPadT * z2 / 100.0);
                int pr = (int)Math.Round(destPadR * z2 / 100.0);
                Style.SetEdge("police", appliedLeft + pl, appliedTop + pt, Math.Max(1, appliedW - pl - pr));
                try { if (LayoutSaved != null) LayoutSaved(); } catch { }   // 存进 ini，下次启动同样按边钉
            }
            var dst = new Win32.POINT(pos.X + Style.OffXFor(lk), pos.Y + Style.OffYFor(lk));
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
            if (owned) bmp.Dispose();
        }
    }

    // 布局用：按 ini 里的位置/缩放算这次贴图的左上角
    Point LayoutDest(string lk, int baseW, int baseH, int w, int h)
    {
        if (padExact) return new Point(padExactX, padExactY);
        int z = Style.ZoomOf(lk);
        return LayoutDestFor(lk, baseW, baseH, w, h, logSet ? logL : Left, logSet ? logT : Top,
            (int)Math.Round(destPadL * z / 100.0), (int)Math.Round(destPadT * z / 100.0),
            (int)Math.Round(destPadR * z / 100.0), (int)Math.Round(destPadB * z / 100.0));
    }

    // 这条车道的横向对齐：路人两条跟"路人字幕"设置，主条/警用普通条跟"字幕"设置，
    // 卡片类返回 auto（按贴哪半边屏自动钉）
    public static string AlignOf(string lk)
    {
        if (lk == null) return "auto";
        if (lk.StartsWith("lane_npc")) return Style.NpcSide;
        if (lk == "main" || lk == "lane_police") return Style.SubSide;
        return "auto";
    }

    public static Point LayoutDestFor(string lk, int baseW, int baseH, int w, int h, int left, int top)
    {
        return LayoutDestFor(lk, baseW, baseH, w, h, left, top, 0, 0, 0, 0);
    }
    public static Point LayoutDestFor(string lk, int baseW, int baseH, int w, int h, int left, int top,
        int padL, int padT, int padR, int padB)
    {
        // 两条路人车道各自记位置：用户可以把第一条、第二条分别拖到任意位置，
// 之后不管哪一句落在哪条车道，都用那条车道自己记住的位置（替换进来也继承该车道的位置）。
        string lkPos = lk;
        var scr = Style.ScrBoundsFor(lkPos);
        int dx, dy;
        int cw = Math.Max(1, w - padL - padR), ch = Math.Max(1, h - padT - padB);
        // 额外那条（extra0/1/2）：以前这里强行忽略锚点，防的是「点了贴左/居中/贴右被旧锚点盖掉」，
        // 代价是布局模式（Shift+F5）里拖它根本记不住，一松手就弹回原位。
        // 现在改成锚点优先；三个位置选项一点下去就主动清锚点（OpenPoliceAdjust 里做），两边都不耽误。
        int[] eg = Style.EdgeOf(lkPos);
        Point? anc = Style.FreeOf(lkPos);
        if (eg != null)
        {
            // 边锚存的是「内容左上 + 内容宽」。往哪边钉由这条车道的对齐设置说了算：
            // 贴左 = 左边不动、宽度变化只往右长；贴右 = 右边不动；居中 = 中心不动。
            // 以前一律按「在屏幕左半还是右半」自动猜，路人字幕一句长一句短，中心不动时
            // 左边就一伸一缩，看着像三条不同的字幕在来回换。
            int egL = eg[0] - padL;                 // 窗口左
            int egR = eg[0] + eg[2] + padR;         // 窗口右
            string al = AlignOf(lkPos);
            if (al == "left")
            {
                dx = egL;
            }
            else if (al == "right")
            {
                dx = egR - w;
            }
            else if (al == "center")
            {
                dx = egL + (eg[2] - cw) / 2;
            }
            else
            {
                // 卡片类（警情卡、副条）：宽度随内容变，按贴哪半边屏钉住
                bool pinRight = (long)eg[0] + eg[2] / 2 > scr.Width / 2;
                dx = pinRight ? eg[0] + eg[2] - w + padR : eg[0] - padL;
            }
            dy = eg[1] - padT;
            // 边锚里记了「拖动时那一帧的内容高」就把上下也按中心钉住：
            // 拖的时候看到的是整块的中间，退出布局后句子从两行变一行（框变矮），
            // 只钉顶部的话整块会往上收一截，看着就是「位置又变了」。按中心钉，上下对称收放。
            if (eg[3] > 0) dy = eg[1] + (eg[3] - ch) / 2 - padT;
        }
        else if (anc.HasValue)
        {
            dx = anc.Value.X - cw / 2 - padL;
            dy = anc.Value.Y - ch / 2 - padT;
        }
        else
        {
            dx = left + (baseW - w) / 2;
            dy = top + (baseH - h) / 2;
            // 第二条路人车道没被手动拖过时，默认还是往上错开一行，别和第一条叠在一起；
            // 一旦拖过、有了自己的锚点，就完全按它自己的位置走（上面的分支已经接管）。
            if (lk == "lane_npc2")
            {
                int up = ch + 8;
                int want = dy - up;
                dy = (want < 0) ? dy + up : want;
            }
        }
        if (padL == 0 && padT == 0 && padR == 0 && padB == 0)
        {
            // 贴边吸附：锚点存的是「窗口中心」，卡片宽度一变（信息多少、有没有支援 chip、演示卡),
            // 左边界就跟着左右窜——用户看到的「预览和实际位置对不上」「本来贴最左，现在不贴了」。
            // 靠边时把左/右边界直接钉在屏边，宽度变化只往另一边长。
            if (dx <= 40) dx = 0;
            else if (scr.Width - (dx + w) <= 40) dx = scr.Width - w;
            // 至少留 60px 在屏内，免得拖丢了找不回来
            if (dx < 60 - w) dx = 60 - w;
            if (dx > scr.Width - 60) dx = scr.Width - 60;
            if (dy < 0) dy = 0;
            if (dy > scr.Height - 40) dy = scr.Height - 40;
        }
        else
        {
            // 有留白时按内容贴边：留白随便伸到屏幕外，卡片那块不许被推走
            if (dx + padL < 0) dx = -padL;
            if (dy + padT < 0) dy = -padT;
            if (dx + padL + cw > scr.Width) dx = scr.Width - cw - padL;
            if (dy + padT + ch > scr.Height) dy = scr.Height - ch - padT;
        }
        return new Point(dx, dy);
    }

    // 隐藏时把分层窗口的内容也推成全透明。
    // 只把窗口缩到 1x1 是不行的：Zoom/缩放后接着缩，屏上留下的是上一帧位图的左上角那一像素，
    // 而布局框的淡黑底 + 虚框恰好就画在那儿，于是缩完就剩「一个像素的选框光点」。
    bool surfaceBlank;
    void BlankSurface()
    {
        IntPtr sdc = Win32.GetDC(IntPtr.Zero);
        IntPtr mdc = Win32.CreateCompatibleDC(sdc);
        try
        {
            var bmi = new Win32.BITMAPINFO();
            bmi.bmiHeader.biSize = Marshal.SizeOf(typeof(Win32.BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = 1;
            bmi.bmiHeader.biHeight = -1;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = 0;
            IntPtr bits;
            IntPtr hdib = Win32.CreateDIBSection(mdc, ref bmi, 0, out bits, IntPtr.Zero, 0);
            if (hdib == IntPtr.Zero) return;
            IntPtr old = Win32.SelectObject(mdc, hdib);
            var size = new Win32.SIZE(1, 1);
            var src = new Win32.POINT(0, 0);
            var dst = new Win32.POINT(Left, Top);
            var blend = new Win32.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
            Win32.UpdateLayeredWindow(Handle, sdc, ref dst, ref size, mdc, ref src, 0, ref blend, 2);
            Win32.SelectObject(mdc, old);
            Win32.DeleteObject(hdib);
        }
        catch { }
        finally
        {
            Win32.DeleteDC(mdc);
            Win32.ReleaseDC(IntPtr.Zero, sdc);
        }
    }
    // 布局用：按 zoom 把位图等比放大（返回的可能是一张新图，owned=true 时要 Disposable）
    public static Bitmap LayoutBitmap(Bitmap bmp, string lk, bool withFrame, out bool owned)
    {
        owned = false;
        int baseW = bmp.Width, baseH = bmp.Height;
        int z = Style.ZoomOf(lk);
        Bitmap outp = bmp;
        if (z != 100 && baseW > 0 && baseH > 0)
        {
            int nw = Math.Max(1, baseW * z / 100), nh = Math.Max(1, baseH * z / 100);
            var straight = new Bitmap(baseW, baseH, PixelFormat.Format32bppArgb);
            using (var g0 = Graphics.FromImage(straight))
            {
                g0.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                g0.DrawImage(bmp, new Rectangle(0, 0, baseW, baseH));
            }
            Unpremultiply(straight);
            var big = new Bitmap(nw, nh, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(big))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                g.DrawImage(straight, new Rectangle(0, 0, nw, nh));
            }
            straight.Dispose();
            if (withFrame) DrawLayoutFrame(big, lk);
            Premultiply(big);
            outp = big;
            owned = true;
        }
        else if (withFrame)
        {
            // 关键：缩放 100% 这条分支以前是直接画在共享位图上的——那是一位缓存位图，
            // 画上去的虚框、那层淡黑、左上角那点描边就永久留在上面了。退出布局后重画
            // 只覆盖文字区域，边角那一个像素就漏成了「框选光点」。改成先拷一份再画。
            var copy = new Bitmap(baseW, baseH, PixelFormat.Format32bppArgb);
            using (var g0 = Graphics.FromImage(copy))
            {
                g0.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                g0.DrawImage(bmp, new Rectangle(0, 0, baseW, baseH));
            }
            Unpremultiply(copy);
            DrawLayoutFrame(copy, lk);
            Premultiply(copy);
            outp = copy;
            owned = true;
        }
        return outp;
    }

    static string LayoutName(string k)
    {
        if (string.IsNullOrEmpty(k)) return "";
        if (k.StartsWith("extra")) return "警用副条" + (k.Length > 5 ? " " + (k.Substring(5)) : "");
        switch (k)
        {
            case "main": return "主字幕";
            case "npc": return "路人字幕";
            case "police": return "警情卡片";
            case "lane_npc": return "路人车道";
            case "lane_npc2": return "路人车道2";
            case "lane_cap": return "卡片下字幕";
            case "music": return "歌词面板";
        }
        return k;
    }

    static void DrawLayoutFrame(Bitmap bmp, string k)
    {
        try
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                // 整块铺一层很淡的黑：分层窗口是按像素 alpha 命中测试的，
                // 不铺这层就只能正好点到笔画上才拖得动，中间的空隙会漏过去
                using (var fill = new SolidBrush(Color.FromArgb(26, 0, 0, 0)))
                    g.FillRectangle(fill, 0, 0, bmp.Width, bmp.Height);
                using (var pen = new Pen(Color.FromArgb(230, 0, 220, 255), 2))
                {
                    pen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash;
                    g.DrawRectangle(pen, 1, 1, Math.Max(1, bmp.Width - 3), Math.Max(1, bmp.Height - 3));
                }
                string tag = LayoutName(k) + "  " + Style.ZoomOf(k) + "%";
                float fs = Math.Max(11f, Math.Min(20f, bmp.Height / 8f));
                using (var f = new Font("Microsoft YaHei", fs, FontStyle.Bold))
                using (var br = new SolidBrush(Color.FromArgb(240, 0, 235, 255)))
                using (var bg = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                {
                    var sz = g.MeasureString(tag, f);
                    g.FillRectangle(bg, 2, 2, sz.Width + 8, sz.Height + 2);
                    g.DrawString(tag, f, br, 6, 3);
                }
            }
        }
        catch { }
    }

    static void Unpremultiply(Bitmap bmp)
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
                    if (a == 255) continue;
                    p[i] = (byte)Math.Min(255, p[i] * 255 / a);
                    p[i + 1] = (byte)Math.Min(255, p[i + 1] * 255 / a);
                    p[i + 2] = (byte)Math.Min(255, p[i + 2] * 255 / a);
                }
            }
        }
        finally { bmp.UnlockBits(data); }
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
        try { if (Tray != null) { Tray.Visible = false; Tray.Dispose(); Tray = null; } } catch { }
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
    public Dictionary<string, object> realMusic;   // 最近一次「真实」快照（布局/设置里的演示不算），退出布局时拿回来
    public bool HasSong { get { return cur != null; } }
    public string TitleOf { get { return cur == null ? "" : cur.Title; } }
    long setUs;
    long animStartUs;
    bool animating;
    string loggedTitle = "";
    string hiddenOwnTitle = "";
    bool visibleOn = true;
    float veilTop, veilBottom;   // 歌词行所在窄带的上下边界（遮罩只铺这一条）
    float padRight = 3f;         // 右侧留白（含窗口贴边多出来的那段）
    int zhExtra;                 // 当前句中文额外占几行（0=单行）
    int enExtra;                 // 译文额外占几行（0=单行）
    int zhAllLines = 1;          // 固定框：当前句折行后的总行数（分页用）
    long posAnchorUs;            // 快照里 position 的时刻（本地外推的锚）
    string posAnchorSong = "";
    double posAnchorPos;
    int lastPageIdx = -1;        // 上一帧显示的是第几页
    string enScrollKey;          // 跑马灯：当前滚的是哪一句
    long enScrollUs;             // 这句开始滚的时刻
    bool enTickering;            // 正在滚 -> 33ms 定时器每帧重画
    // 排版用的逻辑尺寸：UpdateLayeredWindow 会把窗口真正缩到 zoom 后的大小，
    // WinForms 的 Width/Height 会跟着变，若再拿它去排版就会每重画一次缩一圈，
    // 所以排版一律用这份由 ApplyStyle 算出来的基准尺寸
    int logW, logH;
    // 排版用的逻辑左上角：自定义位置时窗口不能被真的挪到侧边锚点上再挪回来（那一下就是闪回）
    int logL, logT;
    bool logSet;
    // 行内对齐（Draw 每帧按 Style.MusicSide 重新给值）
    bool alignRight = true;
    float alignLeft;
    long diagSetUs;   // 临时诊断节流
    public static long DiagEvtUs;   // 临时诊断节流（OnMusic 触发）
    public static long DiagEvSeen;   // 临时诊断节流（原始事件）
    float lastSlotH;             // 上一帧当前句那一格的高度（滚动动画按它算位移）
    float slotContentH;          // 本句实际内容高度（Draw 分两遍画，上下句那一遍要按它贴边）
    float animD;                 // 本次换句滚动的距离（换句那一刻的上一句内容高 + 间距，动画中途不再变）
    long lastPgCheckUs;
    long lastEnUs;
    float ExtraRowHeight { get { return Math.Max(8, Style.MusicSize) * scale * 1.28f; } }
    float EnRowHeight { get { return Style.MusicEn ? Math.Max(8, Style.MusicSize) * scale * 0.86f : 0f; } }
    float ExtraH { get { return zhExtra * ExtraRowHeight + enExtra * EnRowHeight; } }
    // 本句和上下句之间能调的那点额外行距（0 = 老间距；正数更松，负数更紧）
    float GapPx { get { return ExtraRowHeight * Math.Max(-40, Math.Min(80, Style.MusicGap)) / 100f; } }
    public static bool DumpNext;
    public static MusicHud Current;   // 唯一的歌词面板，调位置时要能直接喂样例
    public int AlphaPct = 100;        // 歌词面板整体不透明度（%）
    public static bool SongActive;   // 正在放带歌词的歌

    // ---- 布局模式（Shift+F5）：歌词面板也能单独拖 / 缩放 / 记住 ----
    const string LAYOUT_KEY = "music";
    int appliedLeft, appliedTop, appliedW, appliedH;
    public string AppliedRect { get { return appliedLeft + "," + appliedTop + " " + appliedW + "x" + appliedH; } }
    bool dragMove, dragSize;
    Point dragFrom;
    int dragWinLeft, dragWinTop;
    int dragZoom;

    public static void SetLayoutClickThrough(bool through)
    {
        var m = Current;
        if (m == null) return;
        try
        {
            int ex = Win32.GetWindowLong(m.Handle, Win32.GWL_EXSTYLE);
            if (through) ex |= Win32.WS_EX_TRANSPARENT;
            else ex &= ~Win32.WS_EX_TRANSPARENT;
            Win32.SetWindowLong(m.Handle, Win32.GWL_EXSTYLE, ex);
        }
        catch { }
    }

    void AttachLayoutMouse()
    {
        MouseDown += (s, e) =>
        {
            if (!Hud.LayoutEdit) return;
            dragFrom = Cursor.Position;
            dragZoom = Style.ZoomOf(LAYOUT_KEY);
            dragWinLeft = appliedLeft;
            dragWinTop = appliedTop;
            dragMove = e.Button == MouseButtons.Left;
            dragSize = e.Button == MouseButtons.Right;
        };
        MouseMove += (s, e) =>
        {
            if (!Hud.LayoutEdit || (!dragMove && !dragSize)) return;
            Point cur = Cursor.Position;
            int dx = cur.X - dragFrom.X, dy = cur.Y - dragFrom.Y;
            if (dragMove)
            {
                // 多屏：边界按整个桌面算，可以拖到别的显示器上
                var vs = Style.VirtualBounds();
                int vl = vs.Left - Style.OffXFor(LAYOUT_KEY), vt = vs.Top - Style.OffYFor(LAYOUT_KEY);
                int nx = dragWinLeft + dx, ny = dragWinTop + dy;
                if (nx < vl + 60 - appliedW) nx = vl + 60 - appliedW;
                if (nx > vl + vs.Width - 60) nx = vl + vs.Width - 60;
                if (ny < vt) ny = vt;
                if (ny > vt + vs.Height - 40) ny = vt + vs.Height - 40;
                if (nx == appliedLeft && ny == appliedTop) return;
                appliedLeft = nx; appliedTop = ny;
                try
                {
                    Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, nx + Style.OffXFor(LAYOUT_KEY), ny + Style.OffYFor(LAYOUT_KEY), 0, 0,
                        Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
                }
                catch { }
            }
            else
            {
                int hgt = Math.Max(80, appliedH);
                int nz = dragZoom + (int)Math.Round(dy * 100f / hgt * 1.6f);
                if (Math.Abs(nz - Style.ZoomOf(LAYOUT_KEY)) < 3) return;
                Style.SetZoom(LAYOUT_KEY, nz);
                try { Render(); } catch { }
            }
        };
        MouseUp += (s, e) =>
        {
            if (!dragMove && !dragSize) return;
            if (dragMove)
            {
                Style.SetFree(LAYOUT_KEY, appliedLeft + appliedW / 2, appliedTop + appliedH / 2);
                try { Style.RebaseLane(LAYOUT_KEY, Screen.FromPoint(Cursor.Position)); } catch { }
                try { ApplyStyle(); } catch { }   // 换屏后按新屏重算字号
                try { Render(); } catch { }
            }
            dragMove = dragSize = false;
            if (Hud.LayoutSaved != null) { try { Hud.LayoutSaved(); } catch { } }
        };
        MouseWheel += (s, e) =>
        {
            if (!Hud.LayoutEdit) return;
            Style.SetZoom(LAYOUT_KEY, Style.ZoomOf(LAYOUT_KEY) + (e.Delta > 0 ? 5 : -5));
            try { Render(); } catch { }
            if (Hud.LayoutSaved != null) { try { Hud.LayoutSaved(); } catch { } }
        };
        DoubleClick += (s, e) =>
        {
            if (!Hud.LayoutEdit) return;
            // 双击只切左右，不恢复默认：水平换到另一边，垂直位置原样保留
            Style.MusicSide = (Style.MusicSide == "left") ? "right" : "left";
            int keepTop = appliedTop;
            Style.ClearLayout(LAYOUT_KEY);
            try { ApplyStyle(); } catch { }
            try { Style.SetFree(LAYOUT_KEY, appliedLeft + appliedW / 2, keepTop + appliedH / 2); } catch { }
            try { Render(); } catch { }
            if (Hud.LayoutSaved != null) { try { Hud.LayoutSaved(); } catch { } }
        };
    }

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
        scale = Style.K(LAYOUT_KEY);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;
        Width = 600; Height = 400;
        SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        Show();
        AttachLayoutMouse();
        ApplyStyle();
        tmr = new System.Windows.Forms.Timer { Interval = 120 };   // 16ms ≈ 60fps：换句/滚动的动画才够顺   // 16ms ≈ 60fps：换句/滚动的动画才够顺（33ms 只有 7 帧，看着一顿一顿）
        tmr.Tick += (s, e) => Tick();
        tmr.Start();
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
        set
        {
            bool to = value;
            visibleOn = to;
            if (to) RaiseTopMost();
            Render();
        }
    }

    // 和字幕一样：游戏抢了置顶层级后要主动顶回来一次
    void RaiseTopMost()
    {
        if (Hud.SettingsOpen) return;
        try
        {
            Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0,
                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        }
        catch { }
    }

    // 英文行（原句）字号：全局英文字号 >0 就用它，否则按中文的 65%（老观感）
    float EnPx(float zhSize)
    {
        if (Style.EnMusic > 0) return Math.Max(9f, Style.EnMusic * scale);
        return zhSize * 0.65f;
    }

    public void ApplyStyle()
    {
        if (!IsHandleCreated) return;
        scale = Style.K(LAYOUT_KEY);   // 分辨率/缩放变了（或换了显示器）这里会跟着重算
        AlphaPct = 100;   // 歌词按「本句/上下句/歌名」分别上透明度，整窗不再统一压暗
        float size = Math.Max(8, Style.MusicSize) * scale;
        var scr = Style.ScrBoundsFor(LAYOUT_KEY);
        float hTitle = size * 0.75f * 1.6f;
        float hArtist = size * 0.5625f * 1.8f;
        float hDiv = 12f * scale;
        // 每句固定节距：中文一行 + 译文那一格（邻居行也留着空），切句时任何一行都不会跳高度
        // 关掉英文歌词后译文那一格高度归零，中文自己居中占满，整块面板跟着变矮
        float hZh = size * 1.30f;
        float hEn = Style.MusicEn ? Math.Max(size * 0.80f, EnPx(size) * 1.18f) : 0f;
        float hLine = hZh + hEn;
        int w = (int)(scr.Width * Math.Max(10, Style.MusicWidth) / 100f);
        // 末尾多留一个行高：滚动动画起始帧整体下移约一行，否则末句会被切掉
        float hBase = size * 0.30f + hTitle + hArtist + hDiv + size * 0.2f + hLine * 3 + GapPx * 2 + size * 0.25f;
        float extra = ExtraH;   // 当前句折行时往下加行，不往上顶
        int h = (int)(hBase + extra);
        veilTop = size * 0.30f;                     // 标题上方起
        veilBottom = size * 0.30f + hTitle + hArtist + hDiv + size * 0.2f + hLine * 3 + GapPx * 2 + extra;
        if (h > (int)(scr.Height * 0.7f)) h = (int)(scr.Height * 0.7f);
        // 窗口往外多长一截，正好贴到屏幕边缘：原生 contrastVeil 的 0.24 是落在屏幕边界上的，
        // 留边距的话渐变会在半路被窗口切出一道竖线
        int margin = (int)(scr.Width * 0.015f);
        int wWin = w + margin;
        // 文字右边界贴着屏幕边缘（只留 3px 防裁）：右边多出来的 margin 只给遮罩渐变用，
        // 不然文字离边还有 1.5% 屏宽（1920 下 29px、4K 下 58px）的空白带，看着像没卡住侧边
        padRight = 3f * scale;
        // 尺寸直接设成「缩放后」的，别先撑成原尺寸再被 UpdateLayeredWindow 缩回去；
        // 位置只算逻辑坐标，自定义位置由 LayoutDestFor 统一处理——直接改 Left/Top 就是屏上闪一下
        int zMusic = Style.ZoomOf(LAYOUT_KEY);
        int zw = Math.Max(1, wWin * zMusic / 100), zh = Math.Max(1, h * zMusic / 100);
        logW = wWin; logH = h;
        int wantL = Style.MusicSide == "left" ? 0 : scr.Width - wWin;
        // 顶边锚定在“不含折行那一行”的高度上算，多出来的行永远往下长，标题和上句不会动
        int center = (int)(scr.Height * Style.MusicTop / 100f);
        int wantT = Math.Max(0, Math.Min(scr.Height - h, center - (int)hBase / 2));
        logL = wantL; logT = wantT; logSet = true;
        // 位置+尺寸一次设到位（只改 Width/Height 会先在旧位置撑出一帧大图）
        try
        {
            if (IsHandleCreated)
            {
                var dpos = Hud.LayoutDestFor(LAYOUT_KEY, wWin, h, zw, zh, logL, logT);
                if (Left != dpos.X || Top != dpos.Y || Width != zw || Height != zh)
                {
                    Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, dpos.X, dpos.Y, zw, zh, Win32.SWP_NOACTIVATE);
                }
            }
        }
        catch { }
        Render();
    }

    // 接 worker 的 music 快照；null 表示本首歌结束/失配
    public void SetMusic(Dictionary<string, object> d, bool preview = false)
    {
        // 演示（自由布局/设置预览）不能覆盖真实快照，否则退出布局就被清空了
        if (!preview) realMusic = d;
        var m = MusicInfo.From(d);
        if (m == null)
        {
            if (loggedTitle != null) { loggedTitle = null; Hud.Log("[歌词] 清空（歌曲结束或失配）"); }
            Hud.MusicOwnReset();
            if (!preview && visibleOn) PanelVisible = false;   // 歌没了就把歌词收起，不用等游戏
            cur = null;
            animating = false;
            SongActive = false;
            RebuildLyricTexts(null);
            Render();
            return;
        }
        if (!preview && Style.MusicOwnOnly && !Hud.MusicOwnedNow())
        {
            if (hiddenOwnTitle != m.Title)
            {
                hiddenOwnTitle = m.Title;
                Hud.Log("[歌词] 跳过（判定为环境音乐，不是自己放的） " + m.Title);
            }
            if (cur != null || SongActive)
            {
                cur = null; animating = false; SongActive = false;
                RebuildLyricTexts(null);
                Render();
            }
            return;
        }
        // 歌词跟整块 HUD 一起显隐：认到真歌、用户也没手动收 HUD，就把面板放出来。
        // 游戏没启动时 hideHud 会把 UserHidden 置上，这里自然就不出歌词（要在桌面调歌词，把进程加进名单就行）。
        if (!preview && Style.MusicOn && !Hud.UserHidden && !visibleOn) PanelVisible = true;
        if (m.Title != loggedTitle)
        {
            loggedTitle = m.Title;
            Hud.MusicOwnReset();
            // 面板不显示时，靠这行能分清是"没收到歌"还是"收到了但没画"
            float eimb, edir;
            string ownTag = Hud.MusicEnvAvg(500, out eimb, out edir)
                ? " 来源 左右差=" + eimb.ToString("0.0") + "dB dir=" + edir.ToString("0.00") : " 来源 无采样";
            Hud.Log("[歌词] " + m.Title + " / " + m.Artist + " panel=" + visibleOn + " musicOn=" + Style.MusicOn + ownTag
                + " cues=" + m.Cues.Count + " win=" + Bounds.X + "," + Bounds.Y + " " + Bounds.Width + "x" + Bounds.Height
                + " screen=" + Style.ScrBounds().Width + "x" + Style.ScrBounds().Height);
        }
        SongActive = m.Cues.Count > 0;
        RebuildLyricTexts(m);
        bool changed = cur == null || cur.CurrentIndex != m.CurrentIndex
                       || cur.Title != m.Title || cur.Cues.Count != m.Cues.Count;
        if (cur == null || cur.Title != m.Title) ApplyStyle();
        cur = m;
        // 分页用的平滑时钟：快照里的 position 是这一帧的位置，本地按时间往后推，
        // 这样句内翻页才跟得上唱到哪（快照间隔内不至于停在上一页）
        posAnchorUs = Worker.NowUs(); posAnchorSong = m.AudioId ?? ""; posAnchorPos = m.Position; lastPageIdx = -1;
        UpdateExtraRow();
        setUs = Worker.NowUs();
        if (changed)
        {
            // 换句：先记下「上一句内容有多高 + 间距」，这次滚动的距离就按它走。
            // 不记下来的话，动画中途 slotContentH 已经变成新句的高度，位移会中途变，
            // 看起来就是滚到一半突然加速/回头
            animD = (slotContentH > 1f ? slotContentH : 0f) + GapPx;
            animStartUs = setUs;
            animating = true;
            try { if (tmr != null) tmr.Interval = 33; } catch { }
        }
        Render();
    }
    // 播放位置：快照值 + 距那次快照的本地时长（最多补 2 秒，暂停时不至于跑飞）
    double PosNow()
    {
        if (cur == null) return 0;
        double p = cur.Position;
        if (posAnchorUs > 0 && posAnchorSong == (cur.AudioId ?? ""))
        {
            double d = (Worker.NowUs() - posAnchorUs) / 1000000.0;
            if (d > 0 && d < 2.0) p = posAnchorPos + d;
        }
        return p;
    }

    // 固定框里当前该显示第几页（没开固定框、或这句一页就放得下，都返回 0）
    int CurrentPageIdx()
    {
        if (cur == null || !Style.MusicFixedBox) return 0;
        MusicCue c = null;
        for (int i = 0; i < cur.Cues.Count; i++)
            if (cur.Cues[i].Index == cur.CurrentIndex) { c = cur.Cues[i]; break; }
        if (c == null) return 0;
        int boxL = Math.Max(1, Math.Min(3, Style.MusicBoxLines));
        if (zhAllLines <= boxL) return 0;
        int pages = (zhAllLines + boxL - 1) / boxL;
        double span = c.End - c.Start;
        if (span <= 0.2) return 0;
        // 一句太短、分页后每页不到 0.9 秒：翻也看不清，干脆不翻，只显示第一页
        if (span / pages < 0.9) return 0;
        double prog = (PosNow() - c.Start) / span;
        if (prog < 0) prog = 0;
        if (prog > 1) prog = 1;
        int pi = (int)(prog * pages);
        if (pi > pages - 1) pi = pages - 1;
        if (pi < 0) pi = 0;
        return pi;
    }

    // 当前这句放不下就折行（一般在空格/标点处断）：面板往下多长几行，不缩字号也不加省略号
    const int MaxWrapLines = 3;
    void UpdateExtraRow()
    {
        int zhX = 0, enX = 0;
        zhAllLines = 1;
        // 固定框连"还没开始唱"的时候也是这么高，不然前奏/间奏面板会矮一行再长回来
        if (Style.MusicFixedBox) zhX = Math.Max(1, Math.Min(3, Style.MusicBoxLines)) - 1;
        if (cur != null)
        {
            MusicCue c = null;
            for (int i = 0; i < cur.Cues.Count; i++)
                if (cur.Cues[i].Index == cur.CurrentIndex) { c = cur.Cues[i]; break; }
            if (c != null)
            {
                float rowW = Math.Max(32f, (logW > 0 ? logW : Width) - padRight);
                float sz = Math.Max(8, Style.MusicSize) * scale;
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    string zh = c.Translation.Length > 0 ? c.Translation : c.Original;
                    zhAllLines = Math.Max(1, Wrap(g, zh, sz, rowW, 96).Count);
                    if (Style.MusicFixedBox)
                    {
                        // 固定框：不管这句多长，这一格永远是固定的几行高，长句超出的部分靠翻页
                        int boxL = Math.Max(1, Math.Min(3, Style.MusicBoxLines));
                        zhX = boxL - 1;
                    }
                    else
                        zhX = Math.Min(zhAllLines, MaxWrapLines) - 1;
                    // 英文原句改成单行跑马灯，不再折行占额外行
                    enX = 0;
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

    // 一句歌词拿来比较用的文本：有译文用译文，没有就用原句
    static string CueZh(MusicCue c)
    {
        if (c == null) return "";
        string s = c.Translation.Length > 0 ? c.Translation : c.Original;
        return (s ?? "").Trim();
    }

    public void ForceRender() { Render(); }

    // 渲染搬到后台线程：UpdateLayeredWindow 一次要 14~15ms（等 DWM 合成），
    // 以前这在 UI 线程里跑，一帧就堵住消息循环 15ms，鼠标消息全排在后面 = 卡。
    // 现在 UI 线程只负责把「该重画了」丢出去，渲染和上传都在线程池里做。
    int rendering;
    static long tR;   // 帧起始时间戳（日志已撤，Render 里还在用）
    readonly object renderLock = new object();   // 后台渲染和 SetMusic/ApplyStyle 里的直接渲染互斥
    void PostRender()
    {
        if (Interlocked.CompareExchange(ref rendering, 1, 0) != 0) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { Render(); }
            catch { }
            finally { Interlocked.Exchange(ref rendering, 0); }
        });
    }

    public void Tick()
    {
        long now = Worker.NowUs();
        tkCount++;
        if (tmr != null) tmr.Interval = enTickering ? 33 : 120;
        if (cur == null) return;
        if (cur.ValidUntilUs > 0 && now > cur.ValidUntilUs + 400000)
        {
            cur = null;
            animating = false;
            PostRender();
            return;
        }
        // 引擎没给 valid_until（或给 0）时，上面那条永远不成立：歌早停了，最后一句还挂在屏上。
        // 用「多久没收到新的歌快照」兜底，12 秒没有新快照就当这首结束了。
        if (cur.ValidUntilUs <= 0 && setUs > 0 && now - setUs > 12000000L)
        {
            cur = null;
            animating = false;
            SongActive = false;
            Hud.Log("[歌词] 超时收掉（12 秒没有新快照）");
            PostRender();
            return;
        }
        if (animating)
        {
            if (now - animStartUs >= 440000) { animating = false; if (tmr != null) tmr.Interval = 120; }
            else if (tmr != null && tmr.Interval != 33) tmr.Interval = 33;   // 动画 30fps：滚动看着没差别，CPU 省一半
            PostRender();
            return;
        }
        if (enTickering && now - lastEnUs >= 33000) { lastEnUs = now; PostRender(); }   // 英文在滚：30fps 就够，60fps 白烧 CPU
        // 固定框翻页：句内到时间点了就换下一页（100ms 查一次，页变了才重画）
        // Tick 现在是 16ms 一帧，页码别每帧都算
        if (now - lastPgCheckUs >= 100000)
        {
            lastPgCheckUs = now;
            int pg = CurrentPageIdx();
            if (pg != lastPageIdx) { lastPageIdx = pg; Render(); }
        }
        if (tmr != null) tmr.Interval = enTickering ? 33 : 120;
    }

    Bitmap bufFill, bufOut, bufDst;
    static Bitmap EnsureBuf(ref Bitmap b, int w, int h, bool clear)
    {
        if (b == null || b.Width != w || b.Height != h)
        {
            if (b != null) b.Dispose();
            b = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppArgb);
        }
        if (clear)
            using (var g0 = Graphics.FromImage(b)) g0.Clear(Color.Transparent);
        return b;
    }

    System.Windows.Forms.Timer tmr;
    int rcCount; long rcStatUs; int tkCount;
    public void Render()
    {
        lock (renderLock)
        {
        rcCount++;
        tR = Worker.NowUs();
        if (!IsHandleCreated) return;
        int w = logW > 0 ? logW : Width, h = logH > 0 ? logH : Height;
        // 三张中间位图复用：之前每帧 new 三张 w×h 的 32bpp 图（滚动时每秒 60 帧），
        // 分配 + GC 抖动很可观，鼠标都能感觉出来。尺寸没变就一直用同一批。
        var maskFill = EnsureBuf(ref bufFill, w, h, false);   // 后面紧跟 g.Clear(Black)，这里不用再清一遍
        var maskOut = EnsureBuf(ref bufOut, w, h, false);
        var outbmp = EnsureBuf(ref bufDst, w, h, false);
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
                if (visibleOn && (Style.MusicOn || Hud.MusicPreviewOn) && cur != null)
                {
                    Draw(g, go, rects, cols, w, h, true);    // 先画上/下句
                    Draw(g, go, rects, cols, w, h, false);   // 标题/歌手/分隔线/当前句压在上面
                }
            }
            Hud.CompositeRows(maskFill, maskOut, outbmp, rects, cols);
            if (visibleOn && (Style.MusicOn || Hud.MusicPreviewOn) && cur != null)
            {
                // 原生 contrastBounds：竖着只圈到歌词内容那一条（上下各 +18），横着一直铺到屏幕外缘
                int pad = (int)(18 * scale);
                int vy0 = Math.Max(0, (int)veilTop - pad);
                int vy1 = Math.Min(h, (int)veilBottom + pad);
                // 原生 canvivas 的 1920 逻辑坐标：右深 1450.8→1920，左深 0→469.2
                float scrW = Style.ScrBounds().Width;
                bool leftSide = Style.MusicSide == "left";
                float sa = (leftSide ? 0f : scrW * (1450.8f / 1920f)) - Left;
                float sb = (leftSide ? scrW * (469.2f / 1920f) : scrW) - Left;
                // 自定义位置时窗口不在屏幕边上，这层「从屏幕边往里渐隐」的遮罩没有意义
                // （右对齐一直是这么被算空的），左对齐也照同一个口径，别一边有一边没有
                if (Style.FreeOf(LAYOUT_KEY) == null)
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
        // 对齐：右对齐时文字贴窗口右边，左对齐时贴左边。
        // 没设自定义位置时这个方向同时也决定面板吸在哪条边（左对齐→贴左边，右对齐→贴右边），
        // 设了自定义位置就只影响框内文字往哪边靠，面板待在用户拖的地方
        alignRight = Style.MusicSide != "left";
        alignLeft = pad;
        float rowW = w - pad - (alignRight ? 0f : pad);   // 文字可用宽度
        float right = w - pad;
        float lx = alignLeft;                             // 左对齐时的起点

        float hTitle = size * 0.75f * 1.6f;
        float hArtist = size * 0.5625f * 1.8f;
        float hZh = size * 1.30f;     // 中文行占位
        float hEn = Style.MusicEn ? Math.Max(size * 0.80f, EnPx(size) * 1.18f) : 0f;   // 译文占位（关掉英文歌词就是 0）
        float hLine = hZh + hEn;      // 固定节距

        float y = size * 0.30f;
        // 上句向上滚出时会压到歌名下面那条横线：softPass（上/下句那一遍）整体裁到线以下，
        // 滚到线就切断，不再叠在歌名和线上。线本身在第二遍画，正好把切边盖住。
        System.Drawing.Drawing2D.GraphicsState gsClipG = null, gsClipGo = null;
        if (softPass)
        {
            // 往下再让一点：上句在碰到线之前就断，留一点空隙，不至于贴着线切开。
            // 但提前量不能超过「上句静止时离线的距离」（0.12×字号 + 英文行高），否则上句本身就被削顶
            float early = Math.Min(8f * scale, 0.10f * size);
            float divBottom = size * 0.30f + hTitle + hArtist + 6 * scale + Math.Max(1.5f, 2f * scale) + early;
            var crClip = new RectangleF(0, divBottom, w, Math.Max(1f, h - divBottom));
            gsClipG = g.Save();
            gsClipGo = go.Save();
            g.SetClip(crClip, System.Drawing.Drawing2D.CombineMode.Intersect);
            go.SetClip(crClip, System.Drawing.Drawing2D.CombineMode.Intersect);
        }
        if (!softPass)
        {
            RowR(g, go, cur.Title, size * 0.75f, FontStyle.Regular, titleC, y, hTitle, rowW, right, rects, cols, 0.72f);
            RowR(g, go, cur.Artist, size * 0.5625f, FontStyle.Regular, artistC, y + hTitle, hArtist, rowW, right, rects, cols, 0.82f);

            // 歌名/歌手下面那条分隔线：原来 96px 宽 + (46,46,48)，压在游戏暗画面上几乎看不见，
            // 现在按歌词块宽度的 45% 走（最长 360px）+ 提亮到 158 灰，粗细 2px
            Color divC = Color.FromArgb(255, 158, 160, 170);
            using (var lb = new SolidBrush(divC))
            {
                float lw = Math.Min(rowW * 0.45f, 360f * scale);
                if (lw < 96 * scale) lw = Math.Min(rowW, 96 * scale);
                float lxPos = alignRight ? right - lw : lx;
                var lr = new RectangleF(lxPos, y + hTitle + hArtist + 6 * scale, lw, Math.Max(1.5f, 2f * scale));
                g.FillRectangle(lb, lr);
                go.FillRectangle(lb, lr);
                rects.Add(lr);
                cols.Add(divC);
            }
        }
        y += hTitle + hArtist;
        y += 8 * scale + size * 0.12f;

        int k = -1;
        for (int i = 0; i < cur.Cues.Count; i++) if (cur.Cues[i].Index == cur.CurrentIndex) k = i;
        MusicCue prev = k > 0 ? cur.Cues[k - 1] : null;
        MusicCue curc = k >= 0 ? cur.Cues[k] : null;
        MusicCue next = (k >= 0 && k + 1 < cur.Cues.Count) ? cur.Cues[k + 1] : null;
        // 字幕库里有不少曲子整首只有两三句实词：同一句「我确定」会在 97s、129s 各出现一次，
        // 屏上就并排两条一模一样的字，看着像歌词对不上。上/下句和本句同文就不画；
        // 下句离本句超过 12 秒也别提前预告（那是几十秒后的另一句，不是这一句的下一句）。
        if (prev != null && curc != null && CueZh(prev) == CueZh(curc)) prev = null;
        if (next != null && curc != null && (CueZh(next) == CueZh(curc) || next.Start - curc.End > 12.0)) next = null;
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
        // ── 滚轮（老虎机鼓轮）模型 ──
        // 三格歌词挂在一个竖直鼓轮的圆周上，换句是鼓轮在转、不是整块平移：
        //   每格有自己的弧角 φ，屏幕位移 = R·sin(φ)，纵向高度 = 原高·cos(φ)。
        //   本句从下面转上来时先被压扁，转到正中（φ=0）才恢复原高。
        float rollAmt = Math.Min(1f, Math.Max(0f, Style.MusicArc / 100f));
        float dphi = Math.Min(1.45f, rollAmt * 2.2f);                       // 相邻两格的弧角（rad）
        float lineStep = hLine + GapPx;                                                  // 上句的节距：固定一格，跟本句几行无关
        float stepDown = Math.Max(hLine, slotContentH > 1f ? slotContentH : hLine) + GapPx;   // 下句按本句实际内容高，多行时不重叠
        float Rup = dphi > 0.01f ? lineStep / (float)Math.Sin(dphi) : 0f;
        float Rdn = dphi > 0.01f ? stepDown / (float)Math.Sin(dphi) : 0f;
        float pAnim = 1f;                                    // 1 = 已经停在正中
        if (animating)
        {
            float p = (Worker.NowUs() - animStartUs) / 420000f;
            if (p < 0) p = 0;
            if (p > 1) p = 1;
            // smootherstep：起步和收尾都更软，比 ease-out 二次方自然
            pAnim = p * p * p * (p * (p * 6f - 15f) + 10f);
        }
        float phiP = -dphi * pAnim;
        float phiC = dphi * (1f - pAnim);
        float phiN = dphi * (2f - pAnim);
        float rollPrev = Rup * ((float)Math.Sin(phiP) - (float)Math.Sin(-dphi));
        float rollMain = Rdn * (float)Math.Sin(phiC);
        float rollNext = Rdn * ((float)Math.Sin(phiN) - (float)Math.Sin(dphi));
        float ysPrev = (float)Math.Cos(phiP);
        float ysCur = (float)Math.Cos(phiC);
        float ysNext = (float)Math.Cos(phiN);

        // 上句 → 当前句 → 下句
        // 注意：上/下句在 softPass 那一遍画（先画上下句、当前句压在上面），
        // 当前句那遍算出来的内容高度存进 slotContentH，供下一遍用（同句内稳定，差一帧看不出来）
        y += hLine + GapPx;
        float curTop = y;                 // 本句那一格的顶（固定框里内容从这里往下排）
        // 上句严格放在「本句上方一格」的位置，换句时和本句一起沿弧线转，三格间距相等才像滚轮
        if (softPass && prev != null)
        {
            // 上句固定只占一行（超宽就截断加省略号）：折成两行的上句会顶到歌名那条线上被切掉，
            // 还会把本句整体往下挤，换句时整块跟着跳。一行高度恒定，滚轮节距才稳。
            float psz = animating ? size + (nbSize - size) * pAnim : nbSize;
            string ptxt = OneLine(g, Show(prev), psz, rowW);
            float stepUp = hZh + GapPx;
            float py = curTop - stepUp;
            if (animating && dphi > 0.01f)
                py += (stepUp / (float)Math.Sin(dphi)) * ((float)Math.Sin(phiP) - (float)Math.Sin(-dphi));
            Color pc = animating ? Mix2(main, neighbor, pAnim) : neighbor;
            ArcRow(g, go, ptxt, psz, pc, py, hZh, rowW, right, rects, cols, Style.MusicArc, +1, ysPrev);
        }
        if (curc != null && !softPass)
        {
            Color curColor = animating ? Mix2(neighbor, main, pAnim) : main;   // 从下面转上来时由暗转亮
            string zh = curc.Translation.Length > 0 ? curc.Translation : curc.Original;
            string en = Style.MusicEn && curc.Translation.Length > 0 ? curc.Original : "";
            int boxL = Math.Max(1, Math.Min(3, Style.MusicBoxLines));
            // 固定框：先把整句折成全部行（不丢字），再按框的行数分页；非固定框仍按老规矩最多 3 行
            var zl = Wrap(g, zh, size, rowW, Style.MusicFixedBox ? 64 : MaxWrapLines);
            if (zl.Count == 0) zl.Add(zh);
            int pageStart = 0, pageCount = zl.Count;
            if (Style.MusicFixedBox && zl.Count > boxL)
            {
                int pages = (zl.Count + boxL - 1) / boxL;
                double span = curc.End - curc.Start;
                // 每页不到 0.9 秒就别翻了（唱太快，翻了也读不到），只显示第一页
                if (span > 0.2 && span / pages < 0.9) pages = 1;
                double prog = span > 0.2 ? (PosNow() - curc.Start) / span : 0;
                if (pages <= 1) prog = 0;
                if (prog < 0) prog = 0;
                if (prog > 1) prog = 1;
                int pi = (int)(prog * pages);
                if (pi > pages - 1) pi = pages - 1;
                if (pi < 0) pi = 0;
                pageStart = pi * boxL;
                pageCount = Math.Min(boxL, zl.Count - pageStart);
            }
            // 英文那行不再按中文实际宽度收窄：左对齐时一直铺到窗口右边缘（也就是屏幕那侧边沿），
            // 右对齐时向左铺到左边缘。中文块多宽不影响英文能占多宽
            float enBand = alignRight ? right : Math.Max(rowW, right - alignLeft);

            float off = y + rollMain;
            // 固定框里本句从框顶往下排：单行时就贴在框顶，
            // 上句和本句的间距跟没开固定框时一样；要多松多紧交给「行距」调
            for (int i = 0; i < pageCount; i++)
            {
                float rh = i == 0 ? hZh : ExtraRowHeight;
                if (en.Length == 0 && pageCount == 1 && !Style.MusicFixedBox) rh = curSlot;   // 没有译文：中文占满整格居中
                RowR(g, go, zl[pageStart + i], size, FontStyle.Regular, curColor, off, rh, rowW, right, rects, cols, 0.92f, ysCur);
                off += rh;
            }
            float bottom = off + (en.Length > 0 ? hEn : 0f);   // 本句实际内容底（已含 rollMain）
            slotContentH = Math.Max(1f, bottom - (y + rollMain));
            // 英文原句一行到底：放得下就正常对齐，放不下就横向滚动（同卡片下方那条窄条）
            if (en.Length > 0)
            {
                if (Style.MusicEnScroll)
                    RowRTicker(g, go, en, EnPx(size), enC, off, hEn, enBand, right, rects, cols);
                else
                {
                    // 关掉滚动：一行到底，放不下就截断加省略号（不折行、不滚）
                    enTickering = false; enScrollKey = null;
                    RowREllipsis(g, go, en, EnPx(size), Style.EnFade(Style.EnCol(Style.EnColorMusic, enC), Style.EnAlphaMusic), off, hEn, enBand, right, rects, cols);

                }
            }

        }
        else if (curc == null && softPass)
        {
            if (held != null)
                // 本句唱完、下一句还没开始的空档：hold 住刚唱完那句。
                // 固定框里要和正常本句一样贴着框顶画（高度给 hZh），
                // 之前按 3 行整格居中，这一瞬间整块会往下掉一行，等下一句到了才回位
                RowR(g, go, Show(held), size, FontStyle.Regular, neighbor, y + rollMain,
                    Style.MusicFixedBox ? hZh : curSlot, rowW, right, rects, cols);
            else if (next != null)
            {
                // 还没到第一句（前奏）：把下一句直接摆在中间，不留空格
                RowR(g, go, Show(next), size, FontStyle.Regular, neighbor, y + rollMain, curSlot, rowW, right, rects, cols);
                next = null;
            }
        }
        y += curSlot + GapPx;
        if (softPass && next != null)
        {
            // 固定框：下句贴着本句「实际内容」的底边排（1 行句也不会在下面空掉两行），
            // 非固定框仍按整格走，保持老样子
            float ny = curTop + stepDown + rollNext;   // 下句同样严格一格，跟着轮子转
            // 下句也固定一行 + 省略号：长句硬截会把后半句直接吞掉，看着像掉字
            ArcRow(g, go, OneLine(g, Show(next), nbSize, rowW), nbSize, neighbor, ny, hZh, rowW, right, rects, cols, Style.MusicArc, -1, ysNext);
        }
        lastSlotH = curSlot;
        if (gsClipG != null) { g.Restore(gsClipG); go.Restore(gsClipGo); }
    }

    // 上/下句固定一行：超宽截断加省略号（带缓存，滚动时每帧都要用）
    static readonly Dictionary<string, string> oneLineCache = new Dictionary<string, string>();
    static string OneLine(Graphics g, string s, float fontPx, float maxW)
    {
        if (string.IsNullOrEmpty(s) || maxW <= 0) return s;
        string ck = s + "|" + (int)Math.Round(fontPx * 4) + "|" + (int)maxW;
        lock (oneLineCache) { string hit; if (oneLineCache.TryGetValue(ck, out hit)) return hit; }
        string t = s;
        using (var f = new Font("Microsoft YaHei UI", fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            if (g.MeasureString(t, f).Width > maxW)
            {
                int n = t.Length;
                while (n > 1 && g.MeasureString(t.Substring(0, n) + "…", f).Width > maxW) n--;
                t = t.Substring(0, n).TrimEnd() + "…";
            }
        }
        lock (oneLineCache)
        {
            if (oneLineCache.Count > 256) oneLineCache.Clear();
            oneLineCache[ck] = t;
        }
        return t;
    }

    // 折行：按宽度把一句拆成最多 maxLines 行；不加省略号，第二行太短时往回让几个字
    // Wrap 结果缓存：折行要跑多轮 MeasureString，同一句 + 同字号 + 同宽度结果是固定的
    static readonly Dictionary<string, List<string>> wrapCache = new Dictionary<string, List<string>>();
    static List<string> Wrap(Graphics g, string s, float fontPx, float maxW, int maxLines)
    {
        if (string.IsNullOrEmpty(s) || maxLines <= 0) return new List<string>();
        string ck = s + "|" + (int)Math.Round(fontPx * 4) + "|" + (int)maxW + "|" + maxLines;
        lock (wrapCache)
        {
            List<string> hit;
            if (wrapCache.TryGetValue(ck, out hit)) return new List<string>(hit);
        }
        var r = WrapCore(g, s, fontPx, maxW, maxLines);
        lock (wrapCache)
        {
            if (wrapCache.Count > 256) wrapCache.Clear();
            wrapCache[ck] = new List<string>(r);
        }
        return r;
    }

    static List<string> WrapCore(Graphics g, string s, float fontPx, float maxW, int maxLines)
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
            // 单行阈值放宽：只超出一点点（≤8%）就压在一行，交给 RowR 轻微横向收一下，
            // 不再为了几个字就把整句劈成两行（之前 1.02 倍宽也会被判成两行，换行滥用）
            float singleTol = maxW * 1.10f;
            int nEst = totalW <= singleTol ? 1 : (int)Math.Ceiling(totalW / maxW);
            if (nEst < 1) nEst = 1;
            if (nEst > maxLines) nEst = maxLines;
            float target = maxW;
            if (cjk0 && nEst > 1)
            {
                target = Math.Min(maxW, totalW / nEst * 1.06f);
            }
            float fitW = nEst == 1 ? singleTol : maxW;
            while (rest.Length > 0)
            {
                if (W(rest) <= fitW) { res.Add(rest); break; }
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
                // 标点不落到下一行开头：中文标点直接悬挂在本行末尾（允许略超出），只有空格/斜杠严格受限
                while (cut < rest.Length && IsBreakChar(rest[cut]))
                {
                    char bc = rest[cut];
                    bool hang = bc != ' ' && bc != '/' && bc != '／';
                    if (!hang && W(rest.Substring(0, cut + 1)) > maxW) break;
                    cut++;
                }
                // 中文：只有在两行时，第一行不要比第二行短，必要时再吞一个字（三行以上按均分走，别再拉扯）
                if (cjk && nEst == 2)
                    while (cut < rest.Length && W(rest.Substring(0, cut + 1)) <= maxW
                           && W(rest.Substring(0, cut)) < W(rest.Substring(cut)))
                        cut++;
                // 尾巴只剩一个字（孤字）会很难看：从本行往回让，让两行更匀

                while (cut > 4 && rest.Length - cut < 2 && W(rest.Substring(cut)) < maxW * 0.20f)
                    cut--;
                // 再来一遍：上面的“吞字/让字”可能把切点退回到标点前，标点仍然不许跑到下一行开头
                while (cut < rest.Length && IsBreakChar(rest[cut]))
                {
                    char bc2 = rest[cut];
                    bool hang2 = bc2 != ' ' && bc2 != '/' && bc2 != '／';
                    if (!hang2 && W(rest.Substring(0, cut + 1)) > maxW) break;
                    cut++;
                }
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

    // 英文原句一行到底：放得下就按对齐贴着放，放不下就横向滚（跟警用卡片下方那条窄条一个做法），
    // 不再因为差几个单词就往下一行折、把一句歌切成好几段。
    // 英文原句那条：整行先渲成一张位图（描边一次算完），滚动时只是平移贴图。
    // 以前的写法每帧要 8 次 DrawString 一条几百上千像素宽的长句，30fps 就把一个核吃满了
    Bitmap enBmp; string enKey;
    void RowRTicker(Graphics g, Graphics go, string text, float sizePx, Color c,
                    float y, float rowH, float rowW, float right,
                    List<RectangleF> rects, List<Color> cols)
    {
        if (string.IsNullOrEmpty(text)) return;
        float ring = Style.EnRing(Style.EnOutMusic, Style.OutMusic);
        int pad = (int)Math.Ceiling(Math.Max(0f, ring)) + 2;
        float tw, hh, by;
        using (var f = new Font("Microsoft YaHei UI", sizePx, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            tw = g.MeasureString(text, f).Width;
            hh = f.GetHeight(g);
            by = y + (rowH - hh) / 2f;
            string key = text + "|" + ((int)sizePx) + "|" + ((int)(ring * 10));
            if (enBmp == null || enKey != key)
            {
                if (enBmp != null) enBmp.Dispose();
                var nb = new Bitmap(Math.Max(8, (int)Math.Ceiling(tw) + pad * 2), Math.Max(8, (int)Math.Ceiling(hh) + pad * 2), PixelFormat.Format32bppArgb);
                using (var ng = Graphics.FromImage(nb))
                {
                    ng.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    using (var b2 = new SolidBrush(Color.White))
                    using (var sf2 = new StringFormat
                    {
                        Alignment = StringAlignment.Near,
                        LineAlignment = StringAlignment.Center,
                        FormatFlags = StringFormatFlags.NoWrap
                    })
                    {
                        var rr = new RectangleF(pad, pad, tw + 1, hh);
                        ng.DrawString(text, f, b2, rr, sf2);
                        if (ring > 0f)
                        {
                            int n = ring < 1.5f ? 8 : (ring < 3f ? 12 : 20);
                            for (int k2 = 0; k2 < n; k2++)
                            {
                                double a = Math.PI * 2 * k2 / n;
                                float dx = (float)(Math.Cos(a) * ring), dy = (float)(Math.Sin(a) * ring);
                                ng.DrawString(text, f, b2, new RectangleF(rr.X + dx, rr.Y + dy, rr.Width, rr.Height), sf2);
                            }
                        }
                    }
                }
                enBmp = nb; enKey = key;
            }
        }
        if (tw <= rowW)
        {
            float x0 = alignRight ? right - tw : alignLeft;
            g.DrawImage(enBmp, x0 - pad, by - pad);
            rects.Add(new RectangleF(x0, by, tw + 1, hh)); cols.Add(c);
            enTickering = false;
            enScrollKey = null;
            return;
        }
        if (enScrollKey != text) { enScrollKey = text; enScrollUs = Worker.NowUs(); }
        float span = tw - rowW;
        float speed = 44f * scale;
        float gapPx = 26f * scale;
        float cycle = (span + gapPx) / Math.Max(1f, speed);
        float tnow = (Worker.NowUs() - enScrollUs) / 1000000f;
        float off = (tnow % cycle) * speed;
        if (off > span) off = span;
        float clipX = alignRight ? right - rowW : alignLeft;
        var clip = new RectangleF(clipX, by, rowW, hh + 2f);
        var s1 = g.Save();
        g.SetClip(clip);
        g.DrawImage(enBmp, clipX - off - pad, by - pad);
        g.Restore(s1);
        rects.Add(clip); cols.Add(c);
        enTickering = true;
    }
    void RowREllipsis(Graphics g, Graphics go, string text, float sizePx, Color c,
                      float y, float rowH, float rowW, float right,
                      List<RectangleF> rects, List<Color> cols)
    {
        if (string.IsNullOrEmpty(text)) return;
        using (var f = new Font("Microsoft YaHei UI", sizePx, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var b = new SolidBrush(Color.White))
        using (var sf = new StringFormat
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap
        })
        {
            string t = text;
            if (g.MeasureString(t, f).Width > rowW)
            {
                int n = t.Length;
                while (n > 1 && g.MeasureString(t.Substring(0, n) + "…", f).Width > rowW) n--;
                t = t.Substring(0, n).TrimEnd() + "…";
            }
            float tw = Math.Min(rowW, g.MeasureString(t, f).Width);
            float hh = f.GetHeight(g);
            float x = alignRight ? right - tw : alignLeft;
            var r = new RectangleF(x, y + (rowH - hh) / 2, tw + 1, hh);
            Hud.DrawMasked(g, go, t, f, r, sf, b, Style.EnRing(Style.EnOutMusic, Style.OutMusic));
            rects.Add(r); cols.Add(c);
        }
    }    // 单行沿弧线画（模仿圆形轮盘）：每个字按它在行内的横向位置绕自身转一点，
// 并按曲率往下/往上浮——上句中间高两端低，下句中间低两端高，看起来像贴在一个球面前面
    // 单行沿弧线画（模仿圆形轮盘）：每个字按它在行内的横向位置绕自身转一点，
    // 并按曲率往下/往上浮——上句中间高两端低，下句中间低两端高，看起来像贴在一个球面前面。
    // 性能：弧行只在「文本/字号/弧度」变化时重画一次到离屏位图，滚动时只是搬图；
    // 逐字 DrawString 每帧重画过一次（一句 30 多字 × 每字 8~20 次描边 = 上千次），CPU 直接打满
    Bitmap arcBmpA, arcBmpB;
    string arcKeyA, arcKeyB;
    readonly object arcLock = new object();

    void ArcRow(Graphics g, Graphics go, string text, float sizePx, Color c,
                float y, float rowH, float rowW, float right,
                List<RectangleF> rects, List<Color> cols, float arcPct, int dir, float yScale = 1f)
    {
        if (rowH <= 0 || rowW <= 0) return;
        // 滚轮只做上下：行内不再左右弯，纵向压缩由调用方按 cos(弧角) 传进来
        RowR(g, go, text, sizePx, FontStyle.Regular, c, y, rowH, rowW, right, rects, cols, 1f, yScale);
        return;
        float sz = sizePx;
        string tt = Fit(g, ref sz, text, rowW, FontStyle.Regular);
        if (tt.Length == 0) return;

        float arcTw;
        using (var fm = new Font("Microsoft YaHei UI", sz, FontStyle.Regular, GraphicsUnit.Pixel))
            arcTw = Math.Min(rowW, g.MeasureString(tt, fm).Width);
        bool isPrev = dir > 0;
        string key = tt + "|" + ((int)sz) + "|" + ((int)(arcPct * 10)) + "|" + dir + "|" + ((int)rowW);
        Bitmap bmp;
        float hh;
        lock (arcLock)
        {
            bmp = isPrev ? arcBmpA : arcBmpB;
            if (bmp == null || key != (isPrev ? arcKeyA : arcKeyB) || bmp.Width < 4)
            {
                using (var f2 = new Font("Microsoft YaHei UI", sz, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    float hh0 = f2.GetHeight(g);
                    float total0 = g.MeasureString(tt, f2).Width;
                    // 真圆弧（炉石匹配转盘那种滚筒）：整行贴在一个圆上，每字切角 = asin(dx*sinθ)，下沉 = R(1-cos)
                    float thetaMax = (float)(arcPct / 100.0 * 10.0 * Math.PI / 180.0);   // 行内只留轻微倾斜，主弧感交给三行位置
                    float sinT = (float)Math.Sin(thetaMax);
                    float tw0m = Math.Min(rowW, total0);
                    float half0m = Math.Max(1f, tw0m / 2f);
                    float rad0 = half0m / Math.Max(0.001f, sinT);
                    float maxDrop = rad0 * (1f - (float)Math.Sqrt(Math.Max(0f, 1f - sinT * sinT)));
                    int bw = (int)Math.Ceiling(tw0m + maxDrop * 1.2f + hh0 * sinT + 10f);
                    int bh = (int)Math.Ceiling(hh0 + maxDrop * 2f + 8f);
                    var nb = new Bitmap(Math.Max(8, bw), Math.Max(8, bh), PixelFormat.Format32bppArgb);
                    using (var ng = Graphics.FromImage(nb))
                    {
                        ng.SmoothingMode = SmoothingMode.AntiAlias;
                        ng.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        using (var b2 = new SolidBrush(Color.White))
                        using (var sf2 = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                        {
                            float tw0 = Math.Min(rowW, total0);
                            float half0 = Math.Max(1f, tw0 / 2f);
                            float cx0 = tw0 / 2f;
                            float cur0 = 0;
                            for (int i = 0; i < tt.Length; i++)
                            {
                                string ch = tt.Substring(i, 1);
                                float cw = g.MeasureString(ch, f2).Width;
                                float ccx = cur0 + cw / 2f;
                                float dx = (ccx - cx0) / half0;
                                if (dx < -1f) dx = -1f; else if (dx > 1f) dx = 1f;
                                float angR = (float)Math.Asin(dx * sinT);
                                float deg = angR * 180f / (float)Math.PI;
                                float dy = dir * rad0 * (1f - (float)Math.Cos(angR));
                                var st = ng.Save();
                                ng.TranslateTransform(ccx + hh0 * sinT + 5f, bh / 2f + dy);
                                ng.RotateTransform(deg);
                                ng.DrawString(ch, f2, b2, new RectangleF(-cw / 2f, -hh0 / 2f, cw + 2f, hh0), sf2);
                                ng.Restore(st);
                                cur0 += cw;
                            }
                        }
                    }
                    if (isPrev) { if (arcBmpA != null) arcBmpA.Dispose(); arcBmpA = nb; arcKeyA = key; }
                    else { if (arcBmpB != null) arcBmpB.Dispose(); arcBmpB = nb; arcKeyB = key; }
                    bmp = nb;
                }
            }
            hh = bmp.Height;
            // 轮盘：中间行最前，上下句等比缩小并向中间靠（弧线上的上下刻度）
            float rollF = Math.Min(1f, Math.Max(0f, arcPct / 100f));
            float sc = 1f - 0.18f * rollF;
            float offX = 0f;   // 鼓面投影不做水平位移，只做远近缩放
            int bx = (int)Math.Round(alignRight ? right - arcTw : alignLeft);
            float by = y + (rowH - hh) / 2f;
            float kx0 = bx + bmp.Width / 2f, ky0 = by + bmp.Height / 2f;
            var st0 = g.Save();
            g.TranslateTransform(kx0 + offX, ky0);
            g.ScaleTransform(sc, sc * yScale);   // 鼓面纵向压缩由调用方按 cos(弧角) 给
            g.TranslateTransform(-kx0, -ky0);
            g.DrawImage(bmp, bx, by);
            g.Restore(st0);
            rects.Add(new RectangleF(kx0 - bmp.Width * sc / 2f + offX, ky0 - bmp.Height * sc / 2f, bmp.Width * sc, bmp.Height * sc));
            cols.Add(c);
        }
    }
    // 行缓存：同一行文字（含描边）只画一次，之后整块贴图。
    // 之前每次 Render 都要对每行做 8 次 DrawString 描边，滚动/换句时每帧重来，4K 字号下每帧要十几毫秒
    static readonly Dictionary<string, Bitmap[]> rowCache = new Dictionary<string, Bitmap[]>();

    // 两个颜色按进度混，用来做「本句↔上下句」之间的连续过渡
    static Color Mix2(Color a, Color b, float t)
    {
        if (t <= 0f) return a;
        if (t >= 1f) return b;
        return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }
    void RowR(Graphics g, Graphics go, string text, float sizePx, FontStyle st, Color c,
              float y, float rowH, float rowW, float right,
              List<RectangleF> rects, List<Color> cols, float minScale = 1f, float yScale = 1f)
    {
        rowCalls++;
        if (text == null || text.Length == 0) return;
        float sz = sizePx;
        string t = Fit(g, ref sz, text, rowW, st, minScale);
        if (t.Length == 0) return;
        float ring = Style.EnRing(Style.EnOutMusic, Style.OutMusic);
        int pad = (int)Math.Ceiling(Math.Max(0f, ring)) + 2;
        float hh, tw;
            var f = GetFont(sz, st);
        {
            hh = f.GetHeight(g);
            tw = Math.Min(rowW, g.MeasureString(t, f).Width);
            string key = t + "|" + ((int)sz) + "|" + (int)st + "|" + ((int)(ring * 10));
            Bitmap[] pair = null;
            lock (rowCache) { rowCache.TryGetValue(key, out pair); }
            if (pair == null)
            {
                var nf = new Bitmap(Math.Max(8, (int)Math.Ceiling(tw) + pad * 2), Math.Max(8, (int)Math.Ceiling(hh) + pad * 2), PixelFormat.Format32bppArgb);
                var no = new Bitmap(nf.Width, nf.Height, PixelFormat.Format32bppArgb);
                using (var gf = Graphics.FromImage(nf))
                using (var goo = Graphics.FromImage(no))
                using (var b2 = new SolidBrush(Color.White))
                using (var sf2 = new StringFormat
                {
                    Alignment = StringAlignment.Near,
                    LineAlignment = StringAlignment.Center,
                    FormatFlags = StringFormatFlags.NoWrap
                })
                {
                    gf.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    goo.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    var rr = new RectangleF(pad, pad, tw + 1, hh);
                    gf.DrawString(t, f, b2, rr, sf2);
                    if (ring > 0f)
                    {
                        int n = ring < 1.5f ? 8 : (ring < 3f ? 12 : 20);
                        for (int i = 0; i < n; i++)
                        {
                            double a = Math.PI * 2 * i / n;
                            float dx = (float)(Math.Cos(a) * ring), dy = (float)(Math.Sin(a) * ring);
                            goo.DrawString(t, f, b2, new RectangleF(rr.X + dx, rr.Y + dy, rr.Width, rr.Height), sf2);
                        }
                    }
                }
                pair = new Bitmap[] { nf, no };
                lock (rowCache)
                {
                    if (rowCache.Count > 96)
                    {
                        foreach (var kv in rowCache) { try { kv.Value[0].Dispose(); kv.Value[1].Dispose(); } catch { } }
                        rowCache.Clear();
                    }
                    rowCache[key] = pair;
                }
            }
            float x = alignRight ? right - tw : alignLeft;
            float by = y + (rowH - hh) / 2f;
            float dh = pair[0].Height * yScale;
            float dby = by - pad + (pair[0].Height - dh) / 2f;
            var dst = new RectangleF(x - pad, dby, pair[0].Width, dh);
            g.DrawImage(pair[0], dst);
            if (ring > 0f) go.DrawImage(pair[1], dst);
            rects.Add(new RectangleF(x, by + hh * (1f - yScale) / 2f, tw + 1, hh * yScale));
            cols.Add(c);
        }
    }
    // 单行自适应：不缩字号、也不加省略号——放不下就直接按字切（标题/歌手允许小幅缩到 minScale）
    // 字体对象池：以前每帧每行都 new Font 一次，GDI 字体对象的创建/销毁本身要几十微秒
    static readonly Dictionary<string, Font> fontPool = new Dictionary<string, Font>();
    static Font GetFont(float sz, FontStyle st)
    {
        int q = Math.Max(4, (int)Math.Round(sz * 4f));   // 0.25px 粒度，避免浮点抖动把池撑爆
        string k = q + "|" + (int)st;
        lock (fontPool)
        {
            Font f;
            if (fontPool.TryGetValue(k, out f)) return f;
            f = new Font("Microsoft YaHei UI", q / 4f, st, GraphicsUnit.Pixel);
            fontPool[k] = f;
            return f;
        }
    }

    // Fit 结果缓存：MeasureString 是 draw 里最贵的一环，缩字号最多循环 26 次、
    // 放不下还要逐字回退，一次长句能测几十遍。同一句 + 同一宽度 + 同一字号的结果是固定的，
    // 算一次就够，后面每帧直接取。
    static long fitHit, fitMiss, rowCalls;
    static readonly Dictionary<string, string> fitText = new Dictionary<string, string>();
    static readonly Dictionary<string, float> fitSize = new Dictionary<string, float>();

    static string Fit(Graphics g, ref float size, string s, float maxW, FontStyle st, float minScale = 1f)
    {
        string ck = s + "|" + (int)Math.Round(size * 4) + "|" + (int)maxW + "|" + (int)st + "|" + (int)(minScale * 100);
        lock (fitText)
        {
            string hit;
            if (fitText.TryGetValue(ck, out hit)) { fitHit++; size = fitSize[ck]; return hit; }
        }
        fitMiss++;
        float sz = size;
        string r = FitCore(g, ref sz, s, maxW, st, minScale);
        size = sz;
        lock (fitText)
        {
            if (fitText.Count > 512) { fitText.Clear(); fitSize.Clear(); }
            fitText[ck] = r; fitSize[ck] = sz;
        }
        return r;
    }

    static string FitCore(Graphics g, ref float size, string s, float maxW, FontStyle st, float minScale)
    {
        float sz = size;
        if (minScale < 1f)
        {
            for (int i = 0; i < 26 && sz > size * minScale; i++)
            {
                if (g.MeasureString(s, GetFont(sz, st)).Width <= maxW) { size = sz; return s; }
                sz *= 0.94f;
            }
            if (sz < size * minScale) sz = size * minScale;
            size = sz;
        }
        {
            var f2 = GetFont(sz, st);
            if (g.MeasureString(s, f2).Width <= maxW) { size = sz; return s; }
            string t = s;
            while (t.Length > 1 && g.MeasureString(t, f2).Width > maxW)
                t = t.Substring(0, t.Length - 1);
            return t;
        }
    }

    // DIB 复用：以前每帧都新建一张 4MB 的 DIB、逐行 CopyMemory、再删掉，
    // 那段固定开销就是那十几毫秒的大半。尺寸不变就一直用同一张，并且整块一次拷完。
    static IntPtr dibDc, dibObj, dibOld, dibBits;
    static int dibW, dibH;

    void Apply(Bitmap bmp)
    {
        int baseW = bmp.Width, baseH = bmp.Height;
        bool owned;
        bmp = Hud.LayoutBitmap(bmp, LAYOUT_KEY, Hud.LayoutEdit, out owned);
        int w = bmp.Width, h = bmp.Height;

        IntPtr screenDc = Win32.GetDC(IntPtr.Zero);
        if (dibDc == IntPtr.Zero || dibW != w || dibH != h)
        {
            if (dibObj != IntPtr.Zero)
            {
                Win32.SelectObject(dibDc, dibOld);
                Win32.DeleteObject(dibObj);
                Win32.DeleteDC(dibDc);
                dibObj = IntPtr.Zero; dibDc = IntPtr.Zero;
            }
            var bmi = new Win32.BITMAPINFO();
            bmi.bmiHeader.biSize = Marshal.SizeOf(typeof(Win32.BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = w;
            bmi.bmiHeader.biHeight = -h;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = 0;
            dibDc = Win32.CreateCompatibleDC(screenDc);
            dibObj = Win32.CreateDIBSection(dibDc, ref bmi, 0, out dibBits, IntPtr.Zero, 0);
            if (dibObj != IntPtr.Zero) dibOld = Win32.SelectObject(dibDc, dibObj);
            dibW = w; dibH = h;
        }
        if (dibObj == IntPtr.Zero)
        {
            Win32.ReleaseDC(IntPtr.Zero, screenDc);
            if (owned) bmp.Dispose();
            return;
        }
        try
        {
            var rc = new Rectangle(0, 0, w, h);
            var data = bmp.LockBits(rc, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                if (data.Stride == w * 4)
                    Win32.CopyMemory(dibBits, data.Scan0, (IntPtr)(w * 4 * h));
                else
                    for (int y = 0; y < h; y++)
                        Win32.CopyMemory(dibBits + y * w * 4, data.Scan0 + y * data.Stride, (IntPtr)(w * 4));
            }
            finally { bmp.UnlockBits(data); }

            var size = new Win32.SIZE(w, h);
            var src = new Win32.POINT(0, 0);
            var pos = Hud.LayoutDestFor(LAYOUT_KEY, baseW, baseH, w, h, logSet ? logL : Left, logSet ? logT : Top);
            if (Hud.LayoutEdit && dragMove)
                pos = new Point(appliedLeft, appliedTop);
            try
            {
                if (Left != pos.X + Style.OffXFor(LAYOUT_KEY) || Top != pos.Y + Style.OffYFor(LAYOUT_KEY))
                    Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, pos.X + Style.OffXFor(LAYOUT_KEY), pos.Y + Style.OffYFor(LAYOUT_KEY), 0, 0,
                        Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
            }
            catch { }
            appliedLeft = pos.X; appliedTop = pos.Y; appliedW = w; appliedH = h;

            var dst = new Win32.POINT(pos.X + Style.OffXFor(LAYOUT_KEY), pos.Y + Style.OffYFor(LAYOUT_KEY));
            var blend = new Win32.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = (byte)(255 * Style.ClampAlpha(AlphaPct) / 100), AlphaFormat = 1 };
            Win32.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, dibDc, ref src, 0, ref blend, 2);
            {
                int tk = Environment.TickCount;
            }
        }
        finally
        {
            Win32.ReleaseDC(IntPtr.Zero, screenDc);
            if (owned) bmp.Dispose();
        }
    }
}

// ---------------- 设置窗口（实时生效） ----------------

class SettingsForm : Form
{
    NumericUpDown subSize, enSize, musSize;
    NumericUpDown enLane, enMusic, enPlate, enExtra;
    NumericUpDown enOutRadio, enOutPlate, enOutExtra, enOutLane, enOutMusic;
    Button enColRadio, enColPlate, enColExtra, enColLane, enColMusic;
    NumericUpDown enAlphaRadio, enAlphaPlate, enAlphaExtra, enAlphaLane, enAlphaMusic;
    Button subColor, musColor, musColor2, musColor3;
    CheckBox subSideL, subSideR, npcSideL2, npcSideR2;
    CheckBox musOn, musEn, musEnScroll, musFixBox, musOwn, autoGame, capOn, exitWithGame, runStartup, policeOn, checkLibs;
    CheckBox hideEnCb;
    RadioButton stepR025, stepR05, stepR10;
    RadioButton npcGainA, npcGainB, npcGainC;   // 路人识别强度：宽松 / 标准 / 严格
    TextBox focusKeyBox;                         // 方位聚焦键（步行）
    TextBox focusCarBox;                         // 方位聚焦键（车上）

    void SetFocusKeyVal(int idx, string val, TextBox box)
    {
        if (idx == 0) Style.FocusKey = val; else Style.FocusKeyCar = val;
        box.Text = val;
        Hud.Log("focus key " + (idx == 0 ? "walk" : "car") + " -> " + val);
        try { if (Hud.ReloadNpcLockKey != null) Hud.ReloadNpcLockKey(); } catch { }
    }
        CheckBox policeExtra, polCapOn, polStatusOn, polCapSplitCk;
    Button policeCapBtn;
        Button policeAdjBtn;
    CheckBox hookCmd;
    CheckBox brRadio, brNpc, brPolice, brMusic;
        NumericUpDown outRadio, outNpc, outPolice, outMusic;
    NumericUpDown policeSize;
    CheckBox polSideL, polSideR, polSideC; string polSideVal = "left";
    CheckBox polCardAlignL, polCardAlignC, polCardAlignR; string polCardAlignVal = "left"; NumericUpDown polCardW;
    TrackBar npcAlphaBar2;                            // 路人车道的透明度（左右/上下改由布局模式拖）
    TrackBar subAlphaBar, polAlphaBar, musAlphaBar, musPrevAlphaBar, musTitleAlphaBar;
    Label subAlphaVal, npcAlphaVal2, polAlphaVal, musAlphaVal, musPrevAlphaVal, musTitleAlphaVal;
    GroupBox gsBox, gmBox, gseBox, gpBox, gbBox, gdBox;
    List<CheckBox> dispBtns;          // 显示：跟随游戏 / 主屏 / 屏 1..N
    List<string> dispModes;
    Panel musPosPanel, enPanel;
    Button enToggle;
    bool enOpen;      // 英文字号那一组是否展开（默认收起）
    Label enHintLbl;
    Button musPosBtn, resetBtn, closeBtn, moreBtn, quitBtn;
    Label tipLbl;
    ToolTip tipStartup;
    Button brApply;
    float uiScale = 1f;
    bool subPosOpen, polPosOpen, musPosOpen;
    CheckBox preRadioCk, preNpcCk;   // 主条 / 路人各自的「显示前缀」
    CheckBox npcTagCk, npcTagLtr, npcTagNum;   // 路人编号：开关 + 字母/数字

    CheckBox musSideL, musSideR; string musSideVal = "right";
    TrackBar musWidthBar, musTopBar, musGapBar, musArcBar;
    Label musWidthVal, musTopVal, musGapVal, musArcVal;
    Color subCol = Color.White, musCol = Color.White, musCol2 = Color.White, musCol3 = Color.White;
    bool loading, applying;

    public SettingsForm()
    {
        Text = "GtaSub 设置 · v" + Program.Ver;
        AutoScaleMode = AutoScaleMode.None;
        float s;
        using (var g0 = Graphics.FromHwnd(IntPtr.Zero)) s = g0.DpiX / 96f;
        // 面板大小按分辨率算，不让人手动切档次：收起时约占工作区高 68%、宽 40%，但不低于系统 DPI 给的尺寸
        float sDpi = s;
        try
        {
            // 以鼠标所在那块屏为准。远程串流/虚拟显示器（如 2376x1080）抢占主屏时，
            // 主屏口径会把面板算成一半大，人却在 4K 那块屏上看，于是“界面又变小了”。
            var wa0 = Style.PickScreen().WorkingArea;
            float kH = wa0.Height * 0.63f / 610f;    // 610 = 设计高度（收起状态）
            float kW = wa0.Width * 0.34f / 600f;
            s = Math.Max(sDpi, Math.Min(kH, kW));
        }
        catch { }
        float u = s / sDpi;   // 超出 DPI 的那部分由字号一起跟上，否则框大了字还是小的
        Font = new Font("Microsoft YaHei UI", 9f);
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        ShowInTaskbar = true;

        var gs = new GroupBox { Text = "字幕", Left = 14, Top = 12, Width = 572, Height = 170 };
        gsBox = gs;
        capOn = new CheckBox { Text = "显示字幕（Shift+F7 也可以切）", Left = 18, Top = 24, Width = 320, Height = 26, Checked = Style.CaptionsOn };
        gs.Controls.Add(capOn);
        // 电台主条和路人车道不再共用一套「先选调谁、再拖滑块」的开关：
        // 位置、贴边、微调各自排一行，屏上在动哪一条一眼就能看出来
        gs.Controls.Add(Lbl("字号", 18, 60, 52));
        subSize = new NumericUpDown { Left = 76, Top = 58, Width = 90, Minimum = 10, Maximum = 96, Value = Style.SubSize };
        gs.Controls.Add(subSize);
        // 每个英文字幕行的字号都在下面「英文字号」那一组里单独设，这里只留 tooltip 句柄
        var tipEn = new ToolTip();
        gs.Controls.Add(Lbl("颜色", 200, 60, 52));
        subColor = new Button { Left = 252, Top = 56, Width = 64, Height = 28, FlatStyle = FlatStyle.Flat };
        subColor.Click += (s2, e) => PickColor(1);
        gs.Controls.Add(subColor);
        // 描边粗细（屏幕像素，0 = 不描）：电台主条一个、路人车道一个
        gs.Controls.Add(Lbl("电台描边", 322, 60, 66));
        outRadio = new NumericUpDown
        {
            Left = 390, Top = 58, Width = 50, Minimum = 0, Maximum = 8,
            DecimalPlaces = 1, Increment = 0.5m, Value = (decimal)Style.OutRadio
        };
        outRadio.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        gs.Controls.Add(outRadio);
        gs.Controls.Add(Lbl("路人描边", 444, 60, 66));
        outNpc = new NumericUpDown
        {
            Left = 512, Top = 58, Width = 50, Minimum = 0, Maximum = 8,
            DecimalPlaces = 1, Increment = 0.5m, Value = (decimal)Style.OutNpc
        };
        outNpc.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        gs.Controls.Add(outNpc);
        // 左右对齐：电台一条、路人一条，各点各的。上下位置一律在布局模式（Shift+F5）里拖
        var tipSubSide = new ToolTip();

        gs.Controls.Add(Lbl("电台", 18, 96, 40));
        subSideL = new CheckBox
        {
            Text = "左对齐", Left = 66, Top = 94, Width = 64, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = Style.SubSide == "left"
        };

        subSideR = new CheckBox
        {
            Text = "右对齐", Left = 134, Top = 94, Width = 64, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = Style.SubSide == "right"
        };
        subSideL.Click += (s2, e) => { subSideL.Checked = true; subSideR.Checked = false; Apply(); };
        subSideR.Click += (s2, e) => { subSideR.Checked = true; subSideL.Checked = false; Apply(); };
        gs.Controls.Add(subSideL); gs.Controls.Add(subSideR);

        // 透明度直接摆在对应那一行，不用展开「字幕微调」去找
        gs.Controls.Add(Lbl("电台透明度", 204, 94, 76));
        subAlphaBar = new TrackBar
        {
            Left = 284, Top = 90, Width = 198, Height = 32,
            Minimum = 0, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 5, LargeChange = 10, Value = Style.ClampAlpha(Style.SubAlpha)
        };
        subAlphaBar.ValueChanged += (s2, e) => { if (!loading) ApplyScope("main"); if (subAlphaVal != null) subAlphaVal.Text = Style.ClampAlpha(subAlphaBar.Value) + "%"; };
        gs.Controls.Add(subAlphaBar);
        subAlphaVal = new Label { Left = 488, Top = 96, Width = 56, Text = Style.ClampAlpha(Style.SubAlpha) + "%", AutoSize = false };
        gs.Controls.Add(subAlphaVal);

        gs.Controls.Add(Lbl("路人", 18, 128, 40));
        npcSideL2 = new CheckBox
        {
            Text = "左对齐", Left = 66, Top = 126, Width = 64, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = Style.NpcSide == "left"
        };
        npcSideR2 = new CheckBox
        {
            Text = "右对齐", Left = 134, Top = 126, Width = 64, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = Style.NpcSide == "right"
        };
        npcSideL2.Click += (s2, e) => { npcSideL2.Checked = true; npcSideR2.Checked = false; Apply(); };
        npcSideR2.Click += (s2, e) => { npcSideR2.Checked = true; npcSideL2.Checked = false; Apply(); };
        gs.Controls.Add(npcSideL2); gs.Controls.Add(npcSideR2);

        gs.Controls.Add(Lbl("路人透明度", 204, 126, 76));
        npcAlphaBar2 = new TrackBar
        {
            Left = 284, Top = 122, Width = 198, Height = 32,
            Minimum = 0, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 5, LargeChange = 10, Value = Style.ClampAlpha(Style.NpcAlpha)
        };
        npcAlphaBar2.ValueChanged += (s2, e) =>
        {
            if (!loading) Style.NpcAlpha = Style.ClampAlpha(npcAlphaBar2.Value);
            if (npcAlphaVal2 != null) npcAlphaVal2.Text = Style.ClampAlpha(npcAlphaBar2.Value) + "%";
            ApplyScope("npc");
        };
        gs.Controls.Add(npcAlphaBar2);
        npcAlphaVal2 = new Label { Left = 488, Top = 128, Width = 56, Text = Style.ClampAlpha(Style.NpcAlpha) + "%", AutoSize = false };
        gs.Controls.Add(npcAlphaVal2);

        // 双击复位会把字幕带回这里选的那一边，先讲清楚，免得以为程序乱跳
        tipSubSide.SetToolTip(subSideL, "这两句都靠屏幕左边。\n布局模式（Shift+F5）里双击字幕条 = 切到另一边，高度保留不动。");
        tipSubSide.SetToolTip(subSideR, "这两句都靠屏幕右边。");
        tipSubSide.SetToolTip(npcSideL2, "路人车道靠屏幕左边，和电台那条互不影响。");
        tipSubSide.SetToolTip(npcSideR2, "路人车道靠屏幕右边，和电台那条互不影响。");
        tipSubSide.SetToolTip(subAlphaBar, "电台主条整体淡一点，0% = 完全看不见。只重画这一条，不卡。");
        tipSubSide.SetToolTip(npcAlphaBar2, "路人车道整体淡一点，和电台那条各调各的。");

        // 位置完全交给布局模式：这里不再放「字幕微调」（左右/上下偏移），少一层折叠

        // 多路同时显示已固定开启（电台走主条，路人/电话另开一条贴在它上面，互不顶掉）

        // 警用电台不再单开一条车道：它的字统一走「警情面板」旁边那条普通字幕条（可叠三行）

        // 英文字幕和歌词英文是同一个开关，两个勾都是它的镜像，文案统一成「带英文」
        hideEnCb = new CheckBox
        {
            Text = "字幕带英文",
            Left = 430, Top = 158, Width = 136, Height = 26,
            Checked = !Style.HideEn
        };
        hideEnCb.Click += (s2, e) =>
        {
            // 这一个勾只是英文开关的镜像：点它等于点歌词那个勾，两边同时变
            loading = true;
            musEn.Checked = hideEnCb.Checked;
            loading = false;
            Apply();
        };

        // 这个勾挂在下面「英文字幕」的展开面板里（enPanel），这里只统一文案，不重复 Add
        hideEnCb.Text = "字幕和歌词都显示英文（Shift+F11）";
        tipEn.SetToolTip(hideEnCb, "Shift+F11 也能切。勾掉就不画英文行；五种字幕的英文字号在下面各自调。");

        // 一键演示：把所有字幕条同时放出来 8 秒，看彼此会不会压
        var demoBtn = new Button { Text = "多路演示（F6）", Left = 18, Top = 182, Width = 120, Height = 26 };
        demoBtn.Click += (s2, e) => { try { Style.CaptionsOn = true; Style.Raise(); Hud.FirePreviewAll(); } catch { } };
        gs.Controls.Add(demoBtn);

        // 自由布局：每条字幕条单独拖位置 / 缩放，拖完自动记住（和 Shift+F5 等价）
        var layoutBtn = new Button { Text = "自由布局（F5）", Left = 146, Top = 182, Width = 130, Height = 26 };
        layoutBtn.Click += (s2, e) => { try { Hud.ToggleLayout(); } catch { } };
        gs.Controls.Add(layoutBtn);
        var tipLayout = new ToolTip();
        tipLayout.SetToolTip(layoutBtn,
            "打开后每条字幕条（主字幕 / 警情卡片 / 警用副条各条 / 路人 / 歌词）都会画上虚线框并显示名字：\n" +
            "左键拖动 = 挪位置，右键上下拖 = 缩放，滚轮 = 缩放，双击某条 = 复位它。\n" +
            "松手就写进 ini，下次启动保持。再按一次 Shift+F5 退出。");


        // 说话人前缀：主条（电台）和路人各一个开关，跟警用那条的开关互不影响
        gs.Controls.Add(Lbl("前缀", 18, 152, 52));
        preRadioCk = new CheckBox
        {
            Text = "电台显示前缀", Left = 76, Top = 150, Width = 118, Height = 26,
            Checked = Style.SpeakerModeMain != 2
        };
        preNpcCk = new CheckBox
        {
            Text = "路人显示前缀", Left = 200, Top = 150, Width = 118, Height = 26,
            Checked = Style.SpeakerModeNpc != 2
        };
        var tipPre = new ToolTip();
        tipPre.SetToolTip(preRadioCk, "主条（电台）台词前面那截说话人名字（「电台：」）；勾掉只留台词");
        tipPre.SetToolTip(preNpcCk, "路人车道的说话人名字（「路人：」「路人 A：」）；勾掉只留台词");
        preRadioCk.Click += (s2, e) => { if (!loading) Apply(); };
        preNpcCk.Click += (s2, e) => { if (!loading) Apply(); };
        gs.Controls.Add(preRadioCk);
        gs.Controls.Add(preNpcCk);

        npcTagCk = new CheckBox
        {
            Text = "路人带编号", Left = 326, Top = 182, Width = 96, Height = 26,
            Checked = Style.NpcTagOn
        };
        npcTagLtr = new CheckBox
        {
            Text = "字母", Left = 424, Top = 182, Width = 50, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = Style.NpcTagStyle == 0
        };
        npcTagNum = new CheckBox
        {
            Text = "数字", Left = 476, Top = 182, Width = 50, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = Style.NpcTagStyle == 1
        };
        tipPre.SetToolTip(npcTagCk, "路人前缀后面跟的编号（路人A / 路人1）；关掉就只写「路人：」，只靠颜色区分是谁");
        tipPre.SetToolTip(npcTagLtr, "编号用字母：路人A、路人B…");
        tipPre.SetToolTip(npcTagNum, "编号用数字：路人1、路人2…");
        npcTagCk.Click += (s2, e) => { if (!loading) Apply(); };
        npcTagLtr.Click += (s2, e) => { npcTagLtr.Checked = true; npcTagNum.Checked = false; if (!loading) Apply(); };
        npcTagNum.Click += (s2, e) => { npcTagNum.Checked = true; npcTagLtr.Checked = false; if (!loading) Apply(); };
        gs.Controls.Add(npcTagCk);
        gs.Controls.Add(npcTagLtr);
        gs.Controls.Add(npcTagNum);

        // 前缀行右边本来想写一句「编号长什么样」，但「路人显示前缀」这个勾是自适应的，
        // 字体放大后会往右吃掉这段空白，写上去反而被压掉半个字，所以这行只留勾，说明放 tooltip

        // 布局模式怎么用原来只藏在按钮 tooltip 里，直接写在面板底部
        var gsHint = new Label
        {
            Left = 18, Top = 212, Width = 540, Height = 20, AutoSize = false,
            ForeColor = SystemColors.GrayText,
            Text = "位置在 Shift+F5 里拖：左键挪、右键上下拖 / 滚轮缩放、双击复位，松手即存"
        };
        gs.Controls.Add(gsHint);

        Controls.Add(gs);

        var gm = new GroupBox { Text = "歌词", Left = 14, Top = 156, Width = 572, Height = 162 };
        gmBox = gm;
        var tipMus = new ToolTip { AutoPopDelay = 15000, InitialDelay = 250, ReshowDelay = 120 };
        musOn = new CheckBox { Text = "显示歌词", Left = 18, Top = 24, Width = 110, Height = 26, Checked = Style.MusicOn };
        tipMus.SetToolTip(musOn, "关掉就不出歌词面板，引擎照样在认歌。热键 Shift+F9 也可以切。");
        gm.Controls.Add(musOn);
        musEn = new CheckBox { Text = "带英文", Left = 136, Top = 24, Width = 96, Height = 26, Checked = Style.MusicEn };
        tipMus.SetToolTip(musEn, "歌词里同时显示英文原句。热键 Shift+F11。");
        gm.Controls.Add(musEn);
        musOwn = new CheckBox { Text = "只显示自己放的", Left = 240, Top = 24, Width = 180, Height = 26, Checked = Style.MusicOwnOnly };
        tipMus.SetToolTip(musOwn, "只出玩家车里电台放的音乐。街上店铺、别人车里放的歌不出歌词。\r\n判据和上游 2.2.5.2 一样：左右声道电平差超过 8 dB 就当真不是自己放的（自己放的是平衡的立体声直通）。\r\n上车后要等一秒多才恢复，属正常。正常听歌有漏显示就关掉这个开关。");
        gm.Controls.Add(musOwn);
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
        // 歌词描边（屏幕像素，0 = 不描）
        musEnScroll = new CheckBox { Text = "英文长句横向滚动（所有英文行）", Left = 400, Top = 94, Width = 226, Height = 26, Checked = Style.MusicEnScroll };
        musEnScroll.CheckedChanged += (s2, e) => { if (!loading) Apply(); };
        // 固定框：这一格高度不随句子长短变，长中文句按时间轴分页
        musFixBox = new CheckBox { Text = "歌词固定框（长句自动分页）", Left = 18, Top = 122, Width = 268, Height = 26, Checked = Style.MusicFixedBox };
        musFixBox.CheckedChanged += (s2, e) => { if (!loading) Apply(); };
        var tipFixBox = new ToolTip();
        tipFixBox.SetToolTip(musFixBox, "开启后歌词这一格高度固定（默认 2 行），长中文句放不下就按时间轴自动分页，面板不会一句高一句低。\n关闭 = 老行为：最多折 3 行，面板高度跟着句子变。");
        gm.Controls.Add(musFixBox);
        // 这一行右边原来空着，把「固定框到底改了什么」写在表面
        gm.Controls.Add(new Label
        {
            Left = 300, Top = 124, Width = 254, Height = 24, AutoSize = false,
            ForeColor = SystemColors.GrayText, Text = "高度钉死，长句按时间轴翻页"
        });
        gm.Controls.Add(Lbl("描边", 302, 96, 34));
        outMusic = new NumericUpDown
        {
            Left = 338, Top = 94, Width = 50, Minimum = 0, Maximum = 8,
            DecimalPlaces = 1, Increment = 0.5m, Value = (decimal)Style.OutMusic
        };
        outMusic.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        gm.Controls.Add(outMusic);

        gm.Controls.Add(Lbl("对齐", 18, 96, 52));
        musSideVal = Style.MusicSide == "right" ? "right" : "left";
        musSideL = new CheckBox
        {
            Text = "左对齐", Left = 76, Top = 94, Width = 108, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = musSideVal == "left"
        };
        musSideR = new CheckBox
        {
            Text = "右对齐", Left = 190, Top = 94, Width = 108, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = musSideVal == "right"
        };
        musSideL.Click += (s2, e) => { musSideVal = "left"; musSideL.Checked = true; musSideR.Checked = false; Style.ClearFree("music"); Apply(); };
        musSideR.Click += (s2, e) => { musSideVal = "right"; musSideR.Checked = true; musSideL.Checked = false; Style.ClearFree("music"); Apply(); };
        // 布局模式里双击歌词面板 = 清掉位置记忆、回默认贴边，用户容易被吓一跳，这里先讲清楚
        var tipMusSide = new ToolTip();
        tipMusSide.SetToolTip(musSideL, "歌词贴屏幕左边。\n布局模式（Shift+F5）里双击歌词面板 = 切到另一边，高度保留不动。");
        tipMusSide.SetToolTip(musSideR, "歌词贴屏幕右边。\n布局模式（Shift+F5）里双击歌词面板 = 切到另一边，高度保留不动。");
        gm.Controls.Add(musSideL);
        gm.Controls.Add(musSideR);

        musPosBtn = new Button { Text = "歌词微调…", Left = 396, Top = 92, Width = 118, Height = 26 };
        // 走「警用字幕调整」那套模态弹窗：七条滑块塞在面板里会把设置窗拉很长
        musPosBtn.Click += (s2, e) => { OpenMusicAdjust(); };
        tipMusSide.SetToolTip(musPosBtn, "Shift+F5 进布局模式可以自由拖歌词面板；\n双击它 = 清掉手动位置，回到上面选的贴左/贴右。");
        gm.Controls.Add(musPosBtn);

        musPosPanel = new Panel { Left = 0, Top = 0, Width = 566, Height = 250, Visible = true, AutoScroll = true };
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
        musPosPanel.Controls.Add(Lbl("本句不透明度", 18, 80, 104));
        musAlphaBar = new TrackBar
        {
            Left = 130, Top = 76, Width = 346, Height = 32,
            Minimum = 0, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 5, LargeChange = 10, Value = Style.ClampAlpha(Style.MusicAlpha)
        };
        musAlphaBar.ValueChanged += (s2, e) => { if (!loading) ApplyScope("music"); };
        musPosPanel.Controls.Add(musAlphaBar);
        musAlphaVal = new Label { Left = 484, Top = 80, Width = 76, Text = Style.ClampAlpha(Style.MusicAlpha) + "%", AutoSize = false };
        musPosPanel.Controls.Add(musAlphaVal);

        musPosPanel.Controls.Add(Lbl("相邻句不透明度", 18, 114, 104));
        musPrevAlphaBar = new TrackBar
        {
            Left = 130, Top = 110, Width = 346, Height = 32,
            Minimum = 0, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 5, LargeChange = 10, Value = Style.ClampAlpha(Style.MusicPrevAlpha)
        };
        musPrevAlphaBar.ValueChanged += (s2, e) => { if (!loading) ApplyScope("music"); };
        musPosPanel.Controls.Add(musPrevAlphaBar);
        musPrevAlphaVal = new Label { Left = 484, Top = 114, Width = 76, Text = Style.ClampAlpha(Style.MusicPrevAlpha) + "%", AutoSize = false };
        musPosPanel.Controls.Add(musPrevAlphaVal);

        musPosPanel.Controls.Add(Lbl("歌名不透明度", 18, 148, 104));
        musTitleAlphaBar = new TrackBar
        {
            Left = 130, Top = 144, Width = 346, Height = 32,
            Minimum = 0, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 5, LargeChange = 10, Value = Style.ClampAlpha(Style.MusicTitleAlpha)
        };
        musTitleAlphaBar.ValueChanged += (s2, e) => { if (!loading) ApplyScope("music"); };
        musPosPanel.Controls.Add(musTitleAlphaBar);
        musTitleAlphaVal = new Label { Left = 484, Top = 148, Width = 76, Text = Style.ClampAlpha(Style.MusicTitleAlpha) + "%", AutoSize = false };
        musPosPanel.Controls.Add(musTitleAlphaVal);

        // 行距：本句和上/下句之间留多宽。0 = 老间距，往右更松（最多 +80% 行高），往左更紧（最少 -40%）
        musPosPanel.Controls.Add(Lbl("行距", 18, 182, 52));
        musGapBar = new TrackBar
        {
            Left = 76, Top = 178, Width = 400, Height = 32,
            Minimum = -40, Maximum = 80, TickStyle = TickStyle.None,
            SmallChange = 5, LargeChange = 10, Value = Math.Max(-40, Math.Min(80, Style.MusicGap))
        };
        musGapBar.ValueChanged += (s2, e) =>
        {
            if (loading) return;
            Style.MusicGap = musGapBar.Value;
            musGapVal.Text = GapWord(musGapBar.Value);
            // 只重画歌词这一块：走 Apply() 会把所有字幕条全量重画，拖着就卡
            try { var mh2 = MusicHud.Current; if (mh2 != null) mh2.ApplyStyle(); } catch { }
        };
        musPosPanel.Controls.Add(musGapBar);
        musGapVal = new Label { Left = 484, Top = 182, Width = 76, Text = GapWord(Style.MusicGap), AutoSize = false };
        musPosPanel.Controls.Add(musGapVal);

        // 弧度：上下句沿弧线排（模仿圆形轮盘），0 = 直排
        musPosPanel.Controls.Add(Lbl("弧度", 18, 216, 52));
        musArcBar = new TrackBar
        {
            Left = 76, Top = 212, Width = 400, Height = 32,
            Minimum = 0, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 5, LargeChange = 10, Value = Math.Max(0, Math.Min(100, Style.MusicArc))
        };
        musArcBar.ValueChanged += (s2, e) =>
        {
            if (loading) return;
            Style.MusicArc = musArcBar.Value;
            musArcVal.Text = musArcBar.Value == 0 ? "关闭" : musArcBar.Value + "%";
            try { var mh3 = MusicHud.Current; if (mh3 != null) mh3.ApplyStyle(); } catch { }
        };
        musPosPanel.Controls.Add(musArcBar);
        musArcVal = new Label { Left = 484, Top = 216, Width = 76, Text = (Style.MusicArc == 0 ? "关闭" : Style.MusicArc + "%"), AutoSize = false };
        musPosPanel.Controls.Add(musArcVal);
        // 这组滑块不再上屏（改成 OpenMusicAdjust 弹窗），控件对象仍保留：
        // SyncFromStyle 还会往里写值，删了会 NRE。
        musPosPanel.Bounds = new Rectangle(0, 0, 566, 250);
        musPosPanel.Visible = false;
        var tipBar = new ToolTip();
        tipBar.SetToolTip(musWidthBar, "面板占屏幕宽度的百分比：往右拖＝更宽");
        tipBar.SetToolTip(musTopBar, "垂直位置：往左拖＝往上，往右拖＝往下");
        tipBar.SetToolTip(musGapBar, "本句和上句、下句之间的间距。\n默认 = 老版距离；往右更松，往左更紧（开歌词固定框时这首歌整体高度跟着变）。");
        Controls.Add(gm);

        // ---- 英文字号：每条字幕的英文行各设一份，0 = 自动（按各自中文字号的比例）----
        // 平时收起（只留一行按钮），点开才露五个框，免得设置面板一上来就很长
        var gse = new GroupBox { Text = "英文字幕", Left = 14, Top = 300, Width = 572, Height = 46 };
        gseBox = gse;
        enHintLbl = new Label
        {
            Left = 18, Top = 19, Width = 420, Height = 22, AutoSize = false,
            Text = "0 = 自动：中文的 68%（歌词 65%）", ForeColor = Color.FromArgb(120, 120, 125)
        };
        var enHint = enHintLbl;
        gse.Controls.Add(enHint);
        enToggle = new Button { Left = 456, Top = 17, Width = 92, Height = 26, Text = "展开 ▾" };
        enToggle.Click += (s2, e) => { enOpen = !enOpen; LayoutPanels(); };
        gse.Controls.Add(enToggle);
        enPanel = new Panel { Left = 0, Top = 50, Width = 566, Height = 182, Visible = false };
        gse.Controls.Add(enPanel);
        // 一张五行的小表：每行一种英文字幕，管它自己的字号 / 描边 / 透明度
        foreach (var hp in new[] { new object[] { "字号(0=自动)", 96, 100 }, new object[] { "描边", 196, 52 },
                                    new object[] { "透明(%)", 292, 56 }, new object[] { "颜色", 372, 52 } })
        {
            var hdr = Lbl((string)hp[0], (int)hp[1], 0, (int)hp[2]);
            hdr.Height = 20;   // 别压到下面第一行输入框的上边沿
            enPanel.Controls.Add(hdr);
        }

        enPanel.Controls.Add(Lbl("电台英文", 18, 28, 76));
        enSize = new NumericUpDown { Left = 100, Top = 24, Width = 52, Minimum = 0, Maximum = 96, Value = Style.EnSize };
        enSize.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        enPanel.Controls.Add(enSize);
        enOutRadio = new NumericUpDown { Left = 196, Top = 24, Width = 52, Minimum = -1, Maximum = 8, DecimalPlaces = 1, Increment = 0.5m, Value = (decimal)Style.EnOutRadio };
        enOutRadio.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        enPanel.Controls.Add(enOutRadio);
        enAlphaRadio = new NumericUpDown { Left = 292, Top = 24, Width = 52, Minimum = 0, Maximum = 100, Value = Style.EnAlphaRadio };
        enAlphaRadio.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        enPanel.Controls.Add(enAlphaRadio);
        enColRadio = new Button { Left = 372, Top = 24, Width = 58, Height = 22, FlatStyle = FlatStyle.Flat };
        enPanel.Controls.Add(enColRadio);
        WireEnColor(enColRadio, () => Style.EnColorRadio, v => Style.EnColorRadio = v, Style.SubColor);

        enPanel.Controls.Add(Lbl("警用电台", 18, 54, 76));
        enPlate = new NumericUpDown { Left = 100, Top = 50, Width = 52, Minimum = 0, Maximum = 96, Value = Style.EnPolicePlate };
        enPlate.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        enPanel.Controls.Add(enPlate);
        enOutPlate = new NumericUpDown { Left = 196, Top = 50, Width = 52, Minimum = -1, Maximum = 8, DecimalPlaces = 1, Increment = 0.5m, Value = (decimal)Style.EnOutPlate };
        enOutPlate.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        enPanel.Controls.Add(enOutPlate);
        enAlphaPlate = new NumericUpDown { Left = 292, Top = 50, Width = 52, Minimum = 0, Maximum = 100, Value = Style.EnAlphaPlate };
        enAlphaPlate.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        enPanel.Controls.Add(enAlphaPlate);
        enColPlate = new Button { Left = 372, Top = 50, Width = 58, Height = 22, FlatStyle = FlatStyle.Flat };
        enPanel.Controls.Add(enColPlate);
        WireEnColor(enColPlate, () => Style.EnColorPlate, v => Style.EnColorPlate = v, Color.White);

        enPanel.Controls.Add(Lbl("警用副条", 18, 80, 76));
        enExtra = new NumericUpDown { Left = 100, Top = 76, Width = 52, Minimum = 0, Maximum = 96, Value = Style.EnPoliceExtra };
        enExtra.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        enPanel.Controls.Add(enExtra);
        enOutExtra = new NumericUpDown { Left = 196, Top = 76, Width = 52, Minimum = -1, Maximum = 8, DecimalPlaces = 1, Increment = 0.5m, Value = (decimal)Style.EnOutExtra };
        enOutExtra.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        enPanel.Controls.Add(enOutExtra);
        enAlphaExtra = new NumericUpDown { Left = 292, Top = 76, Width = 52, Minimum = 0, Maximum = 100, Value = Style.EnAlphaExtra };
        enAlphaExtra.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        enPanel.Controls.Add(enAlphaExtra);
        enColExtra = new Button { Left = 372, Top = 76, Width = 58, Height = 22, FlatStyle = FlatStyle.Flat };
        enPanel.Controls.Add(enColExtra);
        WireEnColor(enColExtra, () => Style.EnColorExtra, v => Style.EnColorExtra = v, Style.PoliceExtraColor);

        enPanel.Controls.Add(Lbl("路人英文", 18, 106, 76));
        enLane = new NumericUpDown { Left = 100, Top = 102, Width = 52, Minimum = 0, Maximum = 96, Value = Style.EnLane };
        enLane.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        enPanel.Controls.Add(enLane);
        enOutLane = new NumericUpDown { Left = 196, Top = 102, Width = 52, Minimum = -1, Maximum = 8, DecimalPlaces = 1, Increment = 0.5m, Value = (decimal)Style.EnOutLane };
        enOutLane.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        enPanel.Controls.Add(enOutLane);
        enAlphaLane = new NumericUpDown { Left = 292, Top = 102, Width = 52, Minimum = 0, Maximum = 100, Value = Style.EnAlphaLane };
        enAlphaLane.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        enPanel.Controls.Add(enAlphaLane);
        enColLane = new Button { Left = 372, Top = 102, Width = 58, Height = 22, FlatStyle = FlatStyle.Flat };
        enPanel.Controls.Add(enColLane);
        WireEnColor(enColLane, () => Style.EnColorLane, v => Style.EnColorLane = v, Style.SubColor);

        enPanel.Controls.Add(Lbl("歌词英文", 18, 132, 76));
        enMusic = new NumericUpDown { Left = 100, Top = 128, Width = 52, Minimum = 0, Maximum = 96, Value = Style.EnMusic };
        enMusic.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        enPanel.Controls.Add(enMusic);
        enOutMusic = new NumericUpDown { Left = 196, Top = 128, Width = 52, Minimum = -1, Maximum = 8, DecimalPlaces = 1, Increment = 0.5m, Value = (decimal)Style.EnOutMusic };
        enOutMusic.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        enPanel.Controls.Add(enOutMusic);
        enAlphaMusic = new NumericUpDown { Left = 292, Top = 128, Width = 52, Minimum = 0, Maximum = 100, Value = Style.EnAlphaMusic };
        enAlphaMusic.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        enPanel.Controls.Add(enAlphaMusic);
        enColMusic = new Button { Left = 372, Top = 128, Width = 58, Height = 22, FlatStyle = FlatStyle.Flat };
        enPanel.Controls.Add(enColMusic);
        WireEnColor(enColMusic, () => Style.EnColorMusic, v => Style.EnColorMusic = v, Style.MusicColor);

        hideEnCb.Left = 18; hideEnCb.Top = 150; hideEnCb.Width = 300;
        enPanel.Controls.Add(hideEnCb);
        musEnScroll.Left = 340; musEnScroll.Top = 150; musEnScroll.Width = 226;
        enPanel.Controls.Add(musEnScroll);
        var tipEn2 = new ToolTip();
        tipEn2.SetToolTip(enSize, "主字幕条（电台/警用牌匾那条）的英文行字号，逻辑像素；0 = 中文的 68%");
        tipEn2.SetToolTip(enLane, "路人车道那行英文的字号；0 = 车道中文的 68%");
        tipEn2.SetToolTip(enMusic, "歌词面板里英文原句那一行；0 = 歌词中文的 65%");
        tipEn2.SetToolTip(enPlate, "警用牌匾下面那行英文；0 = 牌匾中文的 68%");
        tipEn2.SetToolTip(enExtra, "警用副条（普通字幕条）的英文行；0 = 它自己中文的 68%");
        Controls.Add(gse);

        var gp = new GroupBox { Text = "警情面板（三块各管各的开关）", Left = 14, Top = 444, Width = 572, Height = 268 };
        gpBox = gp;
        policeOn = new CheckBox { Text = "警用电台这一路（总开关）", Left = 18, Top = 24, Width = 520, Height = 26, Checked = Style.PoliceOn };
        gp.Controls.Add(policeOn);
        // 三块可以各自关：状态卡 / 卡片下方的字幕条 / 额外那条普通字幕条
        polStatusOn = new CheckBox { Text = "警用卡片（状态信息：目视 / 载具 / 嫌犯 / 支援）", Left = 18, Top = 50, Width = 520, Height = 26, Checked = Style.PoliceStatusOn };
        polStatusOn.CheckedChanged += (s2, e) => { if (!loading) Apply(); };
        gp.Controls.Add(polStatusOn);
        polCapOn = new CheckBox { Text = "卡片下方的字幕（带调度徽标的窄条）", Left = 18, Top = 76, Width = 368, Height = 26, Checked = Style.PoliceCapOn };
        polCapOn.CheckedChanged += (s2, e) => { if (!loading) Apply(); };
        gp.Controls.Add(polCapOn);
        // 与卡片分离：拆成独立一条（lane_cap），位置/缩放/透明度全归自己，卡片怎么变都不牵动它
        polCapSplitCk = new CheckBox { Text = "字幕与卡片分离（可单独拖）", Left = 280, Top = 130, Width = 284, Height = 26, Checked = Style.PoliceCapSplit };
        polCapSplitCk.Click += (s2, e) => { if (!loading) Apply(); };
        new ToolTip().SetToolTip(polCapSplitCk,
            "勾上以后这条窄字幕不再画在卡片里，而是自己一条：\nShift+F5 可以单独拖动、右键上下拖缩放、双击复位。\n卡片的大小、对齐、位置再怎么变都不影响它；卡片没有数据时它照样显示。");
        gp.Controls.Add(polCapSplitCk);
        policeCapBtn = new Button { Text = "调这条字幕…", Left = 396, Top = 76, Width = 118, Height = 26 };
        policeCapBtn.Click += (s2, e) => OpenPoliceCapAdjust();
        gp.Controls.Add(policeCapBtn);
        // 额外加一条普通字幕条：警用电台的内容用普通条样式再显示一遍，和牌匾、状态卡共存
        policeExtra = new CheckBox { Text = "额外加一条普通字幕条（中间那条纯文字）", Left = 18, Top = 102, Width = 360, Height = 26, Checked = Style.PoliceExtra };
        policeExtra.CheckedChanged += (s2, e) => { if (!loading) Apply(); };
        gp.Controls.Add(policeExtra);
        policeAdjBtn = new Button { Text = "调整字幕…", Left = 396, Top = 100, Width = 118, Height = 26 };
        policeAdjBtn.Click += (s2, e) => OpenPoliceAdjust();
        gp.Controls.Add(policeAdjBtn);
        gp.Controls.Add(Lbl("卡片大小", 18, 132, 62));
        // 整块警情面板（卡片、追捕状态卡、里面的字与留白）统一缩放，100% = 原生大小
        policeSize = new NumericUpDown
        {
            Left = 84, Top = 130, Width = 62, Minimum = 50, Maximum = 300, Increment = 5,
            Value = Math.Max(50, Math.Min(300, (int)Math.Round(Style.PoliceSize * 100f / 16f)))
        };
        gp.Controls.Add(policeSize);
        gp.Controls.Add(Lbl("%", 148, 132, 18));
        // 警用描边（卡片字幕和那条普通条共用，屏幕像素，0 = 不描）
        gp.Controls.Add(Lbl("描边", 170, 132, 36));
        outPolice = new NumericUpDown
        {
            Left = 208, Top = 130, Width = 56, Minimum = 0, Maximum = 8,
            DecimalPlaces = 1, Increment = 0.5m, Value = (decimal)Style.OutPolice
        };
        outPolice.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        gp.Controls.Add(outPolice);
        gp.Controls.Add(Lbl("卡片位置", 18, 162, 60));
        polSideVal = Style.PolicePos == "right" ? "right" : (Style.PolicePos == "center" ? "center" : "left");
        polSideL = new CheckBox
        {
            Text = "屏幕左侧", Left = 84, Top = 162, Width = 92, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = polSideVal == "left"
        };
        polSideC = new CheckBox
        {
            Text = "屏幕中间", Left = 180, Top = 162, Width = 92, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = polSideVal == "center"
        };
        polSideR = new CheckBox
        {
            Text = "屏幕右侧", Left = 276, Top = 162, Width = 92, Height = 26,
            Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter,
            Checked = polSideVal == "right"
        };
        polSideL.Click += (s2, e) => { polSideVal = "left"; polSideL.Checked = true; polSideC.Checked = false; polSideR.Checked = false; Style.ClearFree("police"); Apply(); };
        polSideC.Click += (s2, e) => { polSideVal = "center"; polSideL.Checked = false; polSideC.Checked = true; polSideR.Checked = false; Style.ClearFree("police"); Apply(); };
        polSideR.Click += (s2, e) => { polSideVal = "right"; polSideL.Checked = false; polSideC.Checked = false; polSideR.Checked = true; Style.ClearFree("police"); Apply(); };
        gp.Controls.Add(polSideL);
        gp.Controls.Add(polSideC);
        gp.Controls.Add(polSideR);

        // 「卡片微调 ▾」那个可展开块已经拆掉了：点开只有透明度 / 对齐 / 宽度三项，
        // 还得先点一下才看得见。三项现在直接摆在面板上，不再藏一层。

        // 不透明度：整块警用卡片（含追捕状态卡和卡片里的字幕）一起淡
        gp.Controls.Add(Lbl("卡片透明度", 18, 232, 76));
        polAlphaBar = new TrackBar
        {
            Left = 96, Top = 228, Width = 380, Height = 32,
            Minimum = 0, Maximum = 100, TickStyle = TickStyle.None,
            SmallChange = 5, LargeChange = 10, Value = Style.ClampAlpha(Style.PoliceAlpha)
        };
        // 透明度只动这一块：拖动滑块时只重画警用那两块，不跑整套 Apply（那会把所有字幕条
        // 的 4K 位图全重画一遍，就是拖起来发卡的根源）
        polAlphaBar.ValueChanged += (s2, e) =>
        {
            if (loading) return;
            Style.PoliceAlpha = Style.ClampAlpha(polAlphaBar.Value);
            polAlphaVal.Text = Style.PoliceAlpha + "%";
            try { if (Hud.PoliceHud != null) Hud.PoliceHud.ApplyStyle(); if (Hud.PoliceCapHud != null) Hud.PoliceCapHud.ApplyStyle(); } catch { }
            try { if (Hud.PoliceExtraHud != null) Hud.PoliceExtraHud.ApplyStyle(); } catch { }
        };
        gp.Controls.Add(polAlphaBar);
        polAlphaVal = new Label { Left = 484, Top = 232, Width = 96, Text = Style.ClampAlpha(Style.PoliceAlpha) + "%", AutoSize = false };
        gp.Controls.Add(polAlphaVal);

        // —— 卡片对齐 + 固定宽度 ——
        // 卡片宽本来跟着支援芯片数量在 300~400 之间跳，贴左时右边缘来回伸缩，看着像卡片在自己动。
        // 这里定一个宽，再选字往哪边靠，位置就钉死了。
        polCardAlignVal = Style.PoliceCardAlign == "right" ? "right" : (Style.PoliceCardAlign == "center" ? "center" : "left");
        gp.Controls.Add(Lbl("卡片对齐", 18, 194, 68));
        polCardAlignL = new CheckBox { Text = "左", Left = 88, Top = 194, Width = 56, Height = 24, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Checked = polCardAlignVal == "left" };
        polCardAlignC = new CheckBox { Text = "中", Left = 150, Top = 194, Width = 56, Height = 24, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Checked = polCardAlignVal == "center" };
        polCardAlignR = new CheckBox { Text = "右", Left = 212, Top = 194, Width = 56, Height = 24, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Checked = polCardAlignVal == "right" };
        polCardAlignL.Click += (s2, e) => { polCardAlignVal = "left"; polCardAlignL.Checked = true; polCardAlignC.Checked = false; polCardAlignR.Checked = false; Apply(); };
        polCardAlignC.Click += (s2, e) => { polCardAlignVal = "center"; polCardAlignL.Checked = false; polCardAlignC.Checked = true; polCardAlignR.Checked = false; Apply(); };
        polCardAlignR.Click += (s2, e) => { polCardAlignVal = "right"; polCardAlignL.Checked = false; polCardAlignC.Checked = false; polCardAlignR.Checked = true; Apply(); };
        gp.Controls.Add(polCardAlignL);
        gp.Controls.Add(polCardAlignC);
        gp.Controls.Add(polCardAlignR);

        gp.Controls.Add(Lbl("卡片宽度", 300, 194, 68));
        polCardW = new NumericUpDown
        {
            Left = 372, Top = 192, Width = 78, Minimum = 0, Maximum = 800,
            Increment = 1, Value = Math.Max(0, Math.Min(800, Style.PoliceCardW))
        };
        polCardW.ValueChanged += (s2, e) => { if (!loading) ApplyScope("police"); };
        gp.Controls.Add(polCardW);
        gp.Controls.Add(Lbl("0 = 自动", 456, 194, 96));
        var tipPolice = new ToolTip();
        tipPolice.SetToolTip(policeSize, "整块警情面板的统一缩放：卡片、追捕状态卡、卡片里的字和留白一起放大缩小；100% = 原生大小");
        tipPolice.SetToolTip(policeOn, "警用这一路的总开关：关掉后警用电台、状态卡、卡片下方字幕条、额外条全部不显示，内容也不回到底部主字幕条");
        tipPolice.SetToolTip(polStatusOn, "只关那张状态卡（报告目视 / 最后位置 / 载具 / 嫌犯 / 外观 / 支援芯片）；卡片下方的字幕条、额外条不受影响");
        tipPolice.SetToolTip(policeExtra, "屏幕中间那条没有底板的纯文字；关了它，卡片和卡片下方的字幕条照旧");
        tipPolice.SetToolTip(polCapOn, "带调度徽标的那条窄字幕（中英对照）；关了整条不画，状态卡照旧");
        tipPolice.SetToolTip(polSideL, "点左/右会清掉你在自由布局里给「警情卡片」拖出来的固定位置，回到贴左/贴右对齐");
        tipPolice.SetToolTip(polSideR, "点左/右会清掉你在自由布局里给「警情卡片」拖出来的固定位置，回到贴左/贴右对齐");
        tipPolice.SetToolTip(policeAdjBtn, "这条字幕条的字号 / 颜色 / 左右位置 / 上下微调，带预览");
        tipPolice.SetToolTip(polAlphaBar, "整块警情卡片一起变淡：状态卡、卡片里的字、卡片下方那条字幕都跟着走；0% = 只剩极淡的轮廓");
        tipPolice.SetToolTip(polCardW, "0 = 跟着内容自动伸缩；填了数字就固定这个宽度（会随上面「卡片大小」一起缩放）");
        tipPolice.SetToolTip(polCardAlignL, "固定宽度之后，卡片里的字往哪边靠");
        tipPolice.SetToolTip(polCardAlignC, "固定宽度之后，卡片里的字往哪边靠");
        tipPolice.SetToolTip(polCardAlignR, "固定宽度之后，卡片里的字往哪边靠");
        Controls.Add(gp);

        // 显示：字幕贴在哪块屏。单屏用户留着「跟随游戏」即可；
        // 多屏想固定在副屏，就点对应的屏号（钉死后不跟游戏跑）。
        // 这一组收进「设置…」弹窗：主窗口只留字幕/歌词/警情三块
        gdBox = new GroupBox { Text = "显示（字幕贴在哪块屏）", Left = 14, Top = 604, Width = 572, Height = 50 };
        gdBox.Controls.Add(Lbl("模式", 18, 18, 44));
        dispBtns = new List<CheckBox>();
        dispModes = new List<string>();
        {
            int bx2 = 76;
            Action<string, string, int> mkDisp = (tx2, md2, w2) =>
            {
                string mm = md2;
                var cb = new CheckBox
                {
                    Text = tx2, Left = bx2, Top = 14, Width = w2, Height = 26,
                    Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter
                };
                cb.Click += (s2, e) => { Style.SetScreenMode(mm); Apply(); SyncScreenButtons(); };
                gdBox.Controls.Add(cb);
                dispBtns.Add(cb);
                dispModes.Add(mm);
                bx2 += w2 + 6;
            };
            mkDisp("跟随游戏", "auto", 96);
            mkDisp("记住位置", "fixed", 96);
        }
        Controls.Add(gdBox);

        // 识别分支：五路各自开关，关掉哪路哪路就不再上屏（引擎照常在跑，只是不画）
        // 这一组和开机/联动一起收进「设置…」弹窗，主窗口只留字幕/歌词/警情三块
        var gb = new GroupBox { Text = "识别分支（单独关掉吵的那一路）", Left = 14, Top = 588, Width = 572, Height = 250 };
        gbBox = gb;
        brRadio = new CheckBox { Text = "电台播音", Left = 18, Top = 24, Width = 118, Height = 26, Checked = Style.BrRadio };
        brNpc = new CheckBox { Text = "路人闲聊", Left = 150, Top = 24, Width = 118, Height = 26, Checked = Style.BrNpc };
        brPolice = new CheckBox { Text = "警用电台", Left = 282, Top = 24, Width = 118, Height = 26, Checked = Style.PoliceOn };
        brMusic = new CheckBox { Text = "音乐歌词", Left = 414, Top = 24, Width = 118, Height = 26, Checked = Style.MusicOn };
        gb.Controls.Add(brRadio);
        gb.Controls.Add(brNpc);
        gb.Controls.Add(brPolice);
        gb.Controls.Add(brMusic);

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
        tipBr.SetToolTip(brPolice, "等同「警情面板」开关：关掉后警用电台不再弹板，也不会回到底部字幕条");
        tipBr.SetToolTip(brMusic, "等同「歌词」开关：关掉后右侧歌词面板整个不出现");
        // 采集端要不要先下混：杜比/空间音效会把对白散到环绕和高度声道，这里混成一路才听得清；
        // 但老版本是原样多声道交给引擎，某些机器（尤其虚拟声卡、双声道上混成 7.1 的）反而更准，
        // 所以留一个开关，关掉就回到 1.5.5 的行为。改动要重启 GtaSub 才生效（采集在启动时定格式）。
        // 路人识别强度：只写 npc 库的 silence_db，别的库一概不碰
        gb.Controls.Add(Lbl("路人识别", 18, 152, 72));
        npcGainA = new RadioButton { Text = "宽松", Left = 94, Top = 148, Width = 70, Height = 24 };
        npcGainB = new RadioButton { Text = "标准", Left = 166, Top = 148, Width = 70, Height = 24 };
        npcGainC = new RadioButton { Text = "严格", Left = 238, Top = 148, Width = 60, Height = 24 };
        npcGainA.Checked = Style.NpcGain <= 0;
        npcGainC.Checked = Style.NpcGain == 2;
        npcGainB.Checked = Style.NpcGain == 1;
        // 单选按钮在同一父容器里会自动互斥：这组和「识别步长」那组必须各套一个 Panel，
        // 否则选路人强度会把步长的选中清掉，反之亦然（同父 GroupBox 就算同一组）。
        var npcGainPanel = new Panel { Left = 92, Top = 146, Width = 210, Height = 28, BackColor = Color.Transparent };
        gb.Controls.Add(npcGainPanel);
        foreach (var rb in new[] { npcGainA, npcGainB, npcGainC })
        {
            rb.Left -= 92; rb.Top -= 146;
            npcGainPanel.Controls.Add(rb);
            rb.CheckedChanged += (s2, e) =>
            {
                if (loading) return;
                Style.NpcGain = npcGainA.Checked ? 0 : (npcGainC.Checked ? 2 : 1);
            };
        }
        tipBr.SetToolTip(npcGainA, "静音阈值 -65 dB（上游原值），外加把匹配窗口放宽到 2.2 秒、句尾延续 1.8 秒（另外两档是 1.75 / 1.0）。\n街对面、楼上、远处小声断续的说话都更容易认出来，台词出得最全。\n适合看乐子——不嫌碎嘴、就想听街上都在聊什么的时候用这档。\n代价是「人走远了字幕还在走」在这一档最容易遇到。");
        tipBr.SetToolTip(npcGainB,
            "静音阈值 -57 dB，介于宽松与严格之间；匹配窗口 1.75 秒、句尾延续 1.0 秒，和严格档一样紧。\n"
            + "注意这一档没有单独实测：窗口比宽松档短 0.45 秒，凑票更难，实际听感会偏向严格那一侧。\n"
            + "想要明确效果就用宽松或严格这两档，它们各自有日志依据。");
        tipBr.SetToolTip(npcGainC, "静音阈值 -50 dB：只认身边的说话声，一转身就没字幕。\n代价是本来就小声的对话（街角、掩体后）会直接不出。\n严格档还会关掉联想补全：引擎没听清时不再按上下文补一句，只出真听到的。\n三档都只改 npc 库，点「应用到引擎（重启）」才写进 engine.json 并重启识别。");

        // 锁定键：点一下框，再按想要的键就改；组合键、单键都行（单键会全局占用）
        // 聚焦键分两个：车上和车下是游戏里两套不同的动作，各设一个
        gb.Controls.Add(Lbl("聚焦键（按住）", 18, 178, 96));
        gb.Controls.Add(Lbl("步行", 120, 178, 40));
        focusKeyBox = new TextBox
        {
            Left = 164, Top = 176, Width = 90, Height = 24, ReadOnly = true,
            Text = Style.FocusKey, BackColor = Color.White, TextAlign = HorizontalAlignment.Center
        };
        gb.Controls.Add(focusKeyBox);
        gb.Controls.Add(Lbl("车上", 260, 178, 40));
        focusCarBox = new TextBox
        {
            Left = 304, Top = 176, Width = 90, Height = 24, ReadOnly = true,
            Text = string.IsNullOrEmpty(Style.FocusKeyCar) ? "同步行" : Style.FocusKeyCar,
            BackColor = Color.White, TextAlign = HorizontalAlignment.Center
        };
        gb.Controls.Add(focusCarBox);
        tipBr.SetToolTip(focusKeyBox,
            "步行时按住这个键（够 0.3 秒）才进方位聚焦：只显示你正对着那个方向的台词，侧后方的人静默；松开就恢复。\n"
            + "鼠标右键、中键、侧键都能设（在框里按一下那个键），也能设键盘单键。\n"
            + "钩子不吞键——游戏照常收到这个键。");
        tipBr.SetToolTip(focusCarBox,
            "车上聚焦用这个键。车上和车下的聚焦在游戏里是两套不同的动作，所以分开设。\n"
            + "两个键都能用：任意一个按住都进聚焦，各按各的退出。\n"
            + "显示「同步行」＝不用独立键，跟步行那个一样。");
        Action<TextBox, int> bindFocusBox = (box, idx) =>
        {
            box.MouseDown += (s2, e) =>
            {
                string full = null;
                if (e.Button == MouseButtons.Right) full = "RButton";
                else if (e.Button == MouseButtons.Middle) full = "MButton";
                else if (e.Button == MouseButtons.XButton1) full = "Mouse4";
                else if (e.Button == MouseButtons.XButton2) full = "Mouse5";
                if (full == null) return;
                SetFocusKeyVal(idx, full, box);
            };
            box.KeyDown += (s2, e) =>
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                if (e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.Menu) return;
                if (e.KeyCode == Keys.None) return;
                string mods = "";
                if ((e.Modifiers & Keys.Shift) != 0) mods += "Shift+";
                if ((e.Modifiers & Keys.Control) != 0) mods += "Ctrl+";
                if ((e.Modifiers & Keys.Alt) != 0) mods += "Alt+";
                SetFocusKeyVal(idx, mods + e.KeyCode.ToString(), box);
            };
        };
        bindFocusBox(focusKeyBox, 0);
        bindFocusBox(focusCarBox, 1);

        // 多声道智能下混已固定开启（不再给开关）：杜比/空间音效设备离了它会压掉左右两侧的人声，
        // 而且方位（聚焦要用的左右/前后比）就是在这段里顺带算出来的，关掉等于把聚焦也关掉
        Style.Downmix = true;

        // 识别步长：引擎多久算一次（越小越及时，越费 CPU）。改的是 engine.json 的 interval
        // 用三个单选而不是下拉框：下拉在这台机器上总被莫名其妙的失活收回去，选项本来也只有三个
        var stepLbl = Lbl("识别步长", 18, 86, 72);
        gb.Controls.Add(stepLbl);
        // 三个档不写「最快/标准/省电」这种一档压一档的说法：三档都是正常可选项，
        // 差别只在「出字多快」和「吃多少 CPU」的取舍，标签直接写各自的适用场合
        stepR025 = new RadioButton { Text = "0.25 秒（追字幕）", Left = 94, Top = 82, Width = 140, Height = 24 };
        stepR05 = new RadioButton { Text = "0.5 秒（日常）", Left = 236, Top = 82, Width = 126, Height = 24 };
        stepR10 = new RadioButton { Text = "1.0 秒（低频）", Left = 364, Top = 82, Width = 176, Height = 24 };
        stepR025.Checked = Style.EngineStep <= 0.35;
        stepR10.Checked = Style.EngineStep >= 0.75;
        stepR05.Checked = !stepR025.Checked && !stepR10.Checked;
        var stepPanel = new Panel { Left = 92, Top = 80, Width = 452, Height = 28, BackColor = Color.Transparent };
        gb.Controls.Add(stepPanel);
        foreach (var rb in new[] { stepR025, stepR05, stepR10 })
        {
            rb.Left -= 92; rb.Top -= 80;
            stepPanel.Controls.Add(rb);
            rb.CheckedChanged += (s2, e) =>
            {
                if (loading) return;
                Style.EngineStep = stepR025.Checked ? 0.25 : (stepR10.Checked ? 1.0 : 0.5);
                Style.EngineStepRadio = Style.EngineStep;   // 电台跟主档走，不再固定 0.5
            };
        }
        tipBr.SetToolTip(stepLbl,
            "占整机的大概值（任务管理器口径，语音不断时；0.25 档 / 0.5 档）：\n"
            + "· 主流 6 核 12 线程（i5-12400、R5 5600 这类）：约 22% / 14%\n"
            + "· 中间 8 核 16 线程但单核一般（R7 5700X、i7-11700 这类）：约 19% / 12%\n"
            + "· 高配 8 核 16 线程（7800X3D、9800X3D 这类）：约 14% / 9%\n"
            + "基准：9800X3D 单核 Cinebench R23 约 2100 分。单核越低、线程越少，占整机的比例就成比例升高；\n"
            + "想精确看自己机器：任务管理器里 GtaSub 那几个进程的合计就是它。内存另算，常驻约 2 GB。");
        tipBr.SetToolTip(stepR025, "每 2 秒算 8 次，字幕几乎跟着嘴出；电台（新闻/DJ/播客）也按 0.25 秒算，最跟手。\r\n实测是唯一明显更吃 CPU 的一档（约比 0.5 秒档多 6 成）。\r\n改完点「应用到引擎（重启）」才写进各库 engine.json 并重启识别。");
        tipBr.SetToolTip(stepR05, "每 2 秒算 4 次，出字比说话晚不到半句；电台也按 0.5 秒算。\r\n实测占用和 1.0 秒档几乎一样，所以想省也别降到 1.0，用这档就行。");
        tipBr.SetToolTip(stepR10, "每 2 秒算 2 次；电台也会一起变慢到 1.0 秒。\r\n实测占用并不比 0.5 秒档低多少，换来的是出字更慢，只在不想让引擎频繁算的时候用。");
        Controls.Add(gb);

        autoGame = new CheckBox { Text = "跟随游戏显示字幕：检测到游戏才显示，退出后收起（识别一直在听）", Left = 18, Top = 652, Width = 560, Height = 26, Checked = Style.AutoGame };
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
            Style.HookWanted = hookCmd.Checked;
            UpdateHookHint();
            Apply();
        };
        checkLibs = new CheckBox { Text = "启动时检查字幕库完整性（缺库会弹提示；关掉＝不再提醒）", Left = 18, Top = 748, Width = 552, Height = 26, Checked = Style.CheckLibs };
        Controls.Add(checkLibs);
        tipStartup = new ToolTip { AutoPopDelay = 12000, InitialDelay = 300, ReshowDelay = 100 };
        tipStartup.SetToolTip(runStartup,
            "勾上：往 HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run 写一条 GtaSub = 当前 exe 路径，" +
            "登录后自动在后台待命，之后开游戏才会自动出字幕。\r\n" +
            "不勾：开机不会启动，必须先手动打开 GtaSub，游戏里才有字幕。\r\n" +
            "注意：exe 换过目录或重新编译到别处，这个勾选会指向旧路径，要重新勾一次。");


        moreBtn = new Button { Text = "设置…（开机 / 联动 / 识别分支 / 字幕库）", Left = 14, Top = 706, Width = 380, Height = 28 };
        moreBtn.Click += (s2, e) => OpenMore();
        Controls.Add(moreBtn);
        // 这些开关平时藏起来，点“更多设置”才在独立小窗里露面
        autoGame.Visible = exitWithGame.Visible = runStartup.Visible = hookCmd.Visible =
            checkLibs.Visible = false;
        var reset = new Button { Text = "恢复默认", Left = 14, Top = 734, Width = 120, Height = 30 };
        reset.Click += (s2, e) => ResetDefaults();
        Controls.Add(reset);
        var close = new Button { Text = "关闭面板", Left = 462, Top = 734, Width = 124, Height = 30 };
        close.Click += (s2, e) => { Hud.PreviewOff(); Hide(); };
        Controls.Add(close);
        var tip = new Label
        {
            Text = "Shift + F5 布局 · F6 演示 · F7 字幕 · F8 设置\nF9 歌词 · F10 跟随 · F11 英文",
            Left = 148, Top = 768, Width = 312, Height = 46,
            AutoSize = false,
            Font = new Font("Microsoft YaHei UI", 8f),
            ForeColor = Color.Gray
        };
        Controls.Add(tip);

        subSize.ValueChanged += (s2, e) => Apply();
        enSize.ValueChanged += (s2, e) => { if (!loading) Apply(); };
        musSize.ValueChanged += (s2, e) => ApplyScope("music");
        musOn.CheckedChanged += (s2, e) =>
        {
            if (loading) return;
            loading = true; brMusic.Checked = musOn.Checked; loading = false;
            Apply();
        };
        musEn.CheckedChanged += (s2, e) => Apply();
        musOwn.CheckedChanged += (s2, e) => { if (!loading) Apply(); };
        policeOn.CheckedChanged += (s2, e) =>
        {
            if (loading) return;
            loading = true; brPolice.Checked = policeOn.Checked; loading = false;
            Apply();
        };
        policeSize.ValueChanged += (s2, e) => ApplyScope("police");
        subSideL.CheckedChanged += (s2, e) => { if (subSideL.Checked && subSideR.Checked) subSideR.Checked = false; if (!loading) Style.ClearFree("main"); Apply(); };
        subSideR.CheckedChanged += (s2, e) => { if (subSideR.Checked && subSideL.Checked) subSideL.Checked = false; if (!loading) Style.ClearFree("main"); Apply(); };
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
        checkLibs.CheckedChanged += (s2, e) => Apply();
        musWidthBar.ValueChanged += (s2, e) =>
        {
            musWidthVal.Text = musWidthBar.Value + "% 屏宽";
            ApplyScope("music");
        };
        musTopBar.ValueChanged += (s2, e) =>
        {
            musTopVal.Text = TopWord(musTopBar.Value);
            ApplyScope("music");
        };

        // 手动按 DPI 放大布局（WinForms 自动缩放对无设计器窗体不可靠）
        resetBtn = reset; closeBtn = close; tipLbl = tip; uiScale = s;
        AutoScroll = true;   // 面板放大后展开“位置微调”可能比屏幕还高，超出部分走滚动条
        ScaleAll(this, s);
        ScaleFonts(this, u);
        LayoutPanels();

        // ---- 退出按钮：贴「关闭」左边放，必须在缩放之后定位，否则 ScaleAll 会再算一遍 ----
        quitBtn = new Button();
        quitBtn.Text = "退出 GtaSub";
        quitBtn.Font = close.Font;
        quitBtn.Width = Math.Max(90, close.Width);
        quitBtn.Height = close.Height;
        quitBtn.Top = moreBtn.Top;
        quitBtn.Height = moreBtn.Height;
        quitBtn.Left = moreBtn.Right + 8;
        quitBtn.Width = close.Right - quitBtn.Left;
        quitBtn.Click += (s2, e) =>
        {
            if (MessageBox.Show(this, "确定退出 GtaSub？采集和引擎会一起停掉。", "退出", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                Hud.QuitApp();
        };
        Controls.Add(quitBtn);
        quitBtn.BringToFront();

        var scr = Style.PickScreen().WorkingArea;
        Left = scr.Left + (scr.Width - Width) / 2;
        Top = scr.Top + (scr.Height - Height) / 2;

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
        Hud.Log(string.Format("settings dpi={0:F2} client={1}x{2} bounds={3} screen={4}", s, ClientSize.Width, ClientSize.Height, Bounds, Style.PickScreen().Bounds));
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
        // 灰字说明已经收进悬停提示，这里只留日志
        Hud.Log("hook 目标: " + (string.IsNullOrEmpty(Style.LauncherCmd) ? "(未选)" : Style.LauncherCmd));
    }

    // 警用字幕（普通字幕条形式）的调整窗：字号 / 颜色 / 左右位置 / 微调，带预览。
    // 只动普通条这一套参数，牌匾那套（字号/左右/微调）仍在设置面板里就地调。
    public void OpenPoliceAdjustForTest() { OpenPoliceAdjust(); }

    // 开发自测：直接把「设置…」小窗弹出来，用来核对识别分支/步长那一块的排版
    public void OpenMoreForTest() { OpenMore(); }

    // 开发自测：展开「英文字号」那一组，方便截图核对排版
    public void OpenEnForTest() { enOpen = true; LayoutPanels(); }
    public void OpenCapForTest() { OpenPoliceCapAdjust(); }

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
        OpenMusicAdjust();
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
            // 这三个只管文字在固定框里靠哪边：整条的位置不受它们影响，
            // 想挪位置进布局模式（Shift+F5）直接拖，记住的坐标写在 ini 的 free_extraN。
            var sideL2 = new CheckBox { Text = "左对齐", Left = 76, Top = 90, Width = 104, Height = 26, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Checked = sideVal == "left" };
            var sideC2 = new CheckBox { Text = "居中", Left = 188, Top = 90, Width = 104, Height = 26, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Checked = sideVal == "center" };
            var sideR2 = new CheckBox { Text = "右对齐", Left = 300, Top = 90, Width = 104, Height = 26, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Checked = sideVal == "right" };
            sideL2.Click += (a, b) => { sideVal = "left"; sideL2.Checked = true; sideC2.Checked = false; sideR2.Checked = false; };
            sideC2.Click += (a, b) => { sideVal = "center"; sideL2.Checked = false; sideC2.Checked = true; sideR2.Checked = false; };
            sideR2.Click += (a, b) => { sideVal = "right"; sideL2.Checked = false; sideC2.Checked = false; sideR2.Checked = true; };
            f.Controls.Add(sideL2); f.Controls.Add(sideC2); f.Controls.Add(sideR2);
            var sideTip2 = new ToolTip();
            sideTip2.SetToolTip(sideL2, "长句、短句都从框的左边开始排，左边缘不会左右跳");
            sideTip2.SetToolTip(sideC2, "每句都以框的中心对齐（默认）");
            sideTip2.SetToolTip(sideR2, "每句都贴到框的右边，右边缘不会左右跳");
            sideTip2.SetToolTip(sideL2, sideTip2.GetToolTip(sideL2) + "\n这一条整块的位置只由布局模式拖动决定，换对齐方式不会挪位置");

            // 新句怎么上屏：叠在最下层（最多三条）还是直接替换最老那句（始终一条）
            f.Controls.Add(Lbl("叠放", 18, 216, 52));
            var stackOn = new CheckBox { Text = "新句叠在最下层", Left = 76, Top = 214, Width = 150, Height = 26, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Checked = Style.PoliceExtraStack };
            var stackOff = new CheckBox { Text = "直接替换最老那句", Left = 232, Top = 214, Width = 160, Height = 26, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Checked = !Style.PoliceExtraStack };
            Action pickStack = () => { stackOn.Checked = Style.PoliceExtraStack; stackOff.Checked = !Style.PoliceExtraStack; };
            stackOn.Click += (a, b) => { Style.PoliceExtraStack = true; pickStack(); };
            stackOff.Click += (a, b) => { Style.PoliceExtraStack = false; pickStack(); };
            f.Controls.Add(stackOn); f.Controls.Add(stackOff);
            var stackTip = new ToolTip();
            stackTip.SetToolTip(stackOn, "老句依次往上顶，新句落在最下层；屏上最多三条，排满后最老那条消失、整块往上收一格");
            stackTip.SetToolTip(stackOff, "屏上最多三条；排满后新句直接换掉最老（最上面）那条的字，三行位置不动、不跳");

            // 前缀：只有一个开关——要不要在台词前面挂「调度中心：」这截名字。
            // 名字本身照旧归一到短名（Central/heli dispatch → 调度中心），不再分「完整/简短」两档
            f.Controls.Add(Lbl("前缀", 18, 172, 52));
            var preOn = new CheckBox { Text = "显示前缀", Left = 76, Top = 170, Width = 240, Height = 26, Appearance = Appearance.Button, TextAlign = ContentAlignment.MiddleCenter, Checked = preVal != 2 };
            Action pickPre = () => { preOn.Checked = preVal != 2; };
            preOn.Click += (a, b) => { preVal = preOn.Checked ? 1 : 2; pickPre(); };
            f.Controls.Add(preOn);
            var preTip = new ToolTip();
            preTip.SetToolTip(preOn, "勾上＝台词前面带「调度中心：」「警员：」这截名字；\r\n勾掉＝只显示台词本身，名字完全不画。");

            // 不透明度：这条副字幕条单独淡，不影响警用卡片
            f.Controls.Add(Lbl("副条透明度", 16, 128, 80));
            var barA = new TrackBar { Left = 96, Top = 124, Width = 280, Height = 32, Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, SmallChange = 5, LargeChange = 10, Value = alphaVal };
            var valA = new Label { Left = 386, Top = 128, Width = 112, AutoSize = false, Text = alphaVal + "%" };
            barA.ValueChanged += (a, b) => { alphaVal = Style.ClampAlpha(barA.Value); valA.Text = alphaVal + "%"; };
            f.Controls.Add(barA); f.Controls.Add(valA);

            sizeBox.ValueChanged += (a, b) => { sizeVal = (int)sizeBox.Value; };
            colBtn.Click += (a, b) =>
            {
                using (var dlg = new ColorDialog())
                {
                    dlg.FullOpen = true;
                    dlg.Color = colVal;
                    if (dlg.ShowDialog(f) != DialogResult.OK) return;
                    colVal = dlg.Color;
                    SetSwatch(colBtn, colVal);
                }
            };

var okBtn = new Button { Text = "确定", Left = 386, Top = 258, Width = 116, Height = 30 };
            var cancelBtn = new Button { Text = "取消", Left = 262, Top = 258, Width = 116, Height = 30 };
            var resetBtn2 = new Button { Text = "恢复默认", Left = 18, Top = 258, Width = 120, Height = 30 };
            resetBtn2.Click += (a, b) =>
            {
                sizeVal = 27; colVal = Color.FromArgb(250, 250, 250);
                sideVal = "center"; sxVal = 0; syVal = 0;
                alphaVal = 100;
                preVal = 1; pickPre();   // 默认显示前缀，名字自动归一成短名
                Style.PoliceExtraStack = true; pickStack();
                sizeBox.Value = 27; SetSwatch(colBtn, colVal);
                sideL2.Checked = false; sideR2.Checked = false;   // 都不选 = 居中
                barA.Value = 100; valA.Text = "100%";
            };
            okBtn.Click += (a, b) => { f.DialogResult = DialogResult.OK; };
            cancelBtn.Click += (a, b) => { f.DialogResult = DialogResult.Cancel; };
            f.Controls.Add(okBtn); f.Controls.Add(cancelBtn); f.Controls.Add(resetBtn2);
            f.AcceptButton = okBtn;
            f.CancelButton = cancelBtn;
            ScaleAll(f, s);
            f.ClientSize = new Size((int)(520 * s), (int)(320 * s));

            // 屏上实时预览：改字号/颜色/位置立刻反映到真的那条字幕上，取消就退回原值
            int oSize = Style.PoliceExtraSize;
            System.Drawing.Color oCol = Style.PoliceExtraColor;
            string oSide = Style.PoliceExtraSide;
            int oSX = Style.PoliceExtraShiftX, oSY = Style.PoliceExtraShiftY;
            int oAlpha = Style.PoliceExtraAlpha;
            int oMode = Style.SpeakerMode;
            bool oStack = Style.PoliceExtraStack;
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
            barA.ValueChanged += (a, b) => live();
            sizeBox.ValueChanged += (a, b) => live();
            preOn.Click += (a, b) => live();
            sideL2.Click += (a, b) => live();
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
                Style.PoliceExtraStack = oStack;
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

    // 卡片下方那条窄字幕的独立调节：字号/描边/透明/左右/上下，都不再带动状态卡
    void OpenPoliceCapAdjust()
    {
        float s = uiScale;
        int scaleVal = Math.Max(30, Math.Min(300, Style.PoliceCapScale));
        int outVal = (int)Math.Round(Math.Max(0f, Math.Min(6f, Style.OutPoliceCap)) * 10f);
        int alphaVal = Style.ClampAlpha(Style.PoliceCapAlpha);
        int sxVal = Math.Max(-100, Math.Min(100, Style.PoliceCapShiftX));
        int syVal = Math.Max(-100, Math.Min(100, Style.PoliceCapShiftY));

        using (var f = new Form())
        {
            f.Text = "GtaSub · 卡片下方字幕";
            f.TopMost = true;
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.StartPosition = FormStartPosition.CenterParent;
            f.MinimizeBox = false; f.MaximizeBox = false; f.ShowInTaskbar = false;
            f.Font = new Font("Microsoft YaHei UI", 9f);

            f.Controls.Add(Lbl("字号", 18, 18, 52));
            var barS = new TrackBar { Left = 76, Top = 14, Width = 300, Height = 32, Minimum = 30, Maximum = 300, TickStyle = TickStyle.None, SmallChange = 5, LargeChange = 20, Value = scaleVal };
            var valS = new Label { Left = 386, Top = 18, Width = 120, AutoSize = false, Text = scaleVal + "%（=卡片）" };
            f.Controls.Add(barS); f.Controls.Add(valS);

            f.Controls.Add(Lbl("描边", 18, 62, 52));
            var barO = new TrackBar { Left = 76, Top = 58, Width = 300, Height = 32, Minimum = 0, Maximum = 60, TickStyle = TickStyle.None, SmallChange = 1, LargeChange = 5, Value = outVal };
            var valO = new Label { Left = 386, Top = 62, Width = 112, AutoSize = false, Text = (outVal / 10f).ToString("0.0") + " px" };
            f.Controls.Add(barO); f.Controls.Add(valO);

            f.Controls.Add(Lbl("字幕透明度", 16, 106, 80));
            var barA = new TrackBar { Left = 96, Top = 102, Width = 280, Height = 32, Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, SmallChange = 5, LargeChange = 10, Value = alphaVal };
            var valA = new Label { Left = 386, Top = 106, Width = 112, AutoSize = false, Text = alphaVal + "%" };
            f.Controls.Add(barA); f.Controls.Add(valA);



            var okBtn = new Button { Text = "确定", Left = 386, Top = 150, Width = 116, Height = 30 };
            var cancelBtn = new Button { Text = "取消", Left = 262, Top = 150, Width = 116, Height = 30 };
            var resetBtn2 = new Button { Text = "恢复默认", Left = 18, Top = 150, Width = 120, Height = 30 };
            resetBtn2.Click += (a, b) =>
            {
                barS.Value = 100; barO.Value = 10; barA.Value = 100;
            };
            okBtn.Click += (a, b) => { f.DialogResult = DialogResult.OK; };
            cancelBtn.Click += (a, b) => { f.DialogResult = DialogResult.Cancel; };
            f.Controls.Add(okBtn); f.Controls.Add(cancelBtn); f.Controls.Add(resetBtn2);
            f.AcceptButton = okBtn;
            f.CancelButton = cancelBtn;
            ScaleAll(f, s);
            f.ClientSize = new Size((int)(520 * s), (int)(206 * s));

            int oScale = Style.PoliceCapScale, oOut10 = (int)Math.Round(Style.OutPoliceCap * 10f);
            int oAlpha2 = Style.PoliceCapAlpha, oSX = Style.PoliceCapShiftX, oSY = Style.PoliceCapShiftY;
            Action live = () =>
            {
                Style.PoliceCapScale = scaleVal;
                Style.OutPoliceCap = outVal / 10f;
                Style.PoliceCapAlpha = Style.ClampAlpha(alphaVal);
                Style.PoliceCapShiftX = sxVal;
                Style.PoliceCapShiftY = syVal;
                try { if (Hud.PoliceHud != null) Hud.PoliceHud.ApplyStyle(); if (Hud.PoliceCapHud != null) Hud.PoliceCapHud.ApplyStyle(); } catch { }
            };
            barS.ValueChanged += (a, b) => { scaleVal = barS.Value; valS.Text = scaleVal + "%（=卡片）"; live(); };
            barO.ValueChanged += (a, b) => { outVal = barO.Value; valO.Text = (outVal / 10f).ToString("0.0") + " px"; live(); };
            barA.ValueChanged += (a, b) => { alphaVal = Style.ClampAlpha(barA.Value); valA.Text = alphaVal + "%"; live(); };

            Hud.PreviewOwnerVisible = true;
            Hud.PreviewAdjust(false, true);
            bool adjOk = f.ShowDialog(this) == DialogResult.OK;
            Hud.PreviewOff();
            if (!adjOk)
            {
                Style.PoliceCapScale = oScale; Style.OutPoliceCap = oOut10 / 10f;
                Style.PoliceCapAlpha = oAlpha2; Style.PoliceCapShiftX = oSX; Style.PoliceCapShiftY = oSY;
                try { if (Hud.PoliceHud != null) Hud.PoliceHud.ApplyStyle(); if (Hud.PoliceCapHud != null) Hud.PoliceCapHud.ApplyStyle(); } catch { }
                return;
            }
        }

        Style.PoliceCapScale = scaleVal;
        Style.OutPoliceCap = outVal / 10f;
        Style.PoliceCapAlpha = Style.ClampAlpha(alphaVal);
        Style.PoliceCapShiftX = sxVal;
        Style.PoliceCapShiftY = syVal;
        Style.Raise();
        // 分离模式下这条在独立窗口里，改完得让它自己按新样式重画一次
        try { if (Hud.PoliceCapHud != null) Hud.PoliceCapHud.ApplyStyle(); } catch { }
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

    // 只缩字号不动坐标：ScaleAll 管尺寸，这个管文字，两个一起按同一比例走才不变形
    static void ScaleFonts(Control root, float r)
    {
        if (r <= 0f || Math.Abs(r - 1f) < 0.001f) return;
        var list = new List<KeyValuePair<Control, Font>>();
        CollectFonts(root, list);
        for (int i = 0; i < list.Count; i++)
        {
            Control c = list[i].Key; Font f = list[i].Value;
            try { c.Font = new Font(f.FontFamily, Math.Max(6f, f.SizeInPoints * r), f.Style); } catch { }
        }
    }

    static void CollectFonts(Control c, List<KeyValuePair<Control, Font>> list)
    {
        list.Add(new KeyValuePair<Control, Font>(c, c.Font));
        foreach (Control ch in c.Controls) CollectFonts(ch, list);
    }

    public void SyncAutoGame()
    {
        loading = true;
        autoGame.Checked = Style.AutoGame;
        loading = false;
    }

    // 歌词微调：复用「警用字幕调整」那套模态弹窗（确定/取消 + 屏上实时预览）
    void OpenMusicAdjust()
    {
        float s = uiScale;
        int oW = Style.MusicWidth, oT = Style.MusicTop;
        int oA = Style.ClampAlpha(Style.MusicAlpha);
        int oPA = Style.ClampAlpha(Style.MusicPrevAlpha);
        int oTA = Style.ClampAlpha(Style.MusicTitleAlpha);
        int oGap = Style.MusicGap, oArc = Style.MusicArc;

        using (var f = new Form())
        {
            f.Text = "GtaSub · 歌词调整";
            f.TopMost = true;
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.StartPosition = FormStartPosition.CenterParent;
            f.MinimizeBox = false; f.MaximizeBox = false; f.ShowInTaskbar = false;
            f.Font = new Font("Microsoft YaHei UI", 9f);

            f.Controls.Add(Lbl("宽度", 18, 18, 52));
            var barW = new TrackBar { Left = 76, Top = 14, Width = 300, Height = 32, Minimum = 12, Maximum = 45, TickStyle = TickStyle.None, SmallChange = 1, LargeChange = 3, Value = Math.Max(12, Math.Min(45, oW)) };
            var valW = new Label { Left = 386, Top = 18, Width = 112, AutoSize = false, Text = barW.Value + "% 屏宽" };
            f.Controls.Add(barW); f.Controls.Add(valW);

            f.Controls.Add(Lbl("高低", 18, 58, 52));
            var barT = new TrackBar { Left = 76, Top = 54, Width = 300, Height = 32, Minimum = 5, Maximum = 95, TickStyle = TickStyle.None, SmallChange = 1, LargeChange = 5, Value = Math.Max(5, Math.Min(95, oT)) };
            var valT = new Label { Left = 386, Top = 58, Width = 112, AutoSize = false, Text = TopWord(barT.Value) };
            f.Controls.Add(barT); f.Controls.Add(valT);

            f.Controls.Add(Lbl("本句", 18, 98, 52));
            var barA = new TrackBar { Left = 76, Top = 94, Width = 300, Height = 32, Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, SmallChange = 5, LargeChange = 10, Value = oA };
            var valA = new Label { Left = 386, Top = 98, Width = 112, AutoSize = false, Text = oA + "%" };
            f.Controls.Add(barA); f.Controls.Add(valA);

            f.Controls.Add(Lbl("上下句", 18, 138, 52));
            var barPA = new TrackBar { Left = 76, Top = 134, Width = 300, Height = 32, Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, SmallChange = 5, LargeChange = 10, Value = oPA };
            var valPA = new Label { Left = 386, Top = 138, Width = 112, AutoSize = false, Text = oPA + "%" };
            f.Controls.Add(barPA); f.Controls.Add(valPA);

            f.Controls.Add(Lbl("歌名", 18, 178, 52));
            var barTA = new TrackBar { Left = 76, Top = 174, Width = 300, Height = 32, Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, SmallChange = 5, LargeChange = 10, Value = oTA };
            var valTA = new Label { Left = 386, Top = 178, Width = 112, AutoSize = false, Text = oTA + "%" };
            f.Controls.Add(barTA); f.Controls.Add(valTA);

            f.Controls.Add(Lbl("行距", 18, 218, 52));
            var barG = new TrackBar { Left = 76, Top = 214, Width = 300, Height = 32, Minimum = -40, Maximum = 80, TickStyle = TickStyle.None, SmallChange = 5, LargeChange = 10, Value = Math.Max(-40, Math.Min(80, oGap)) };
            var valG = new Label { Left = 386, Top = 218, Width = 112, AutoSize = false, Text = GapWord(barG.Value) };
            f.Controls.Add(barG); f.Controls.Add(valG);

            f.Controls.Add(Lbl("弧度", 18, 258, 52));
            var barR = new TrackBar { Left = 76, Top = 254, Width = 300, Height = 32, Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, SmallChange = 5, LargeChange = 10, Value = Math.Max(0, Math.Min(100, oArc)) };
            var valR = new Label { Left = 386, Top = 258, Width = 112, AutoSize = false, Text = barR.Value == 0 ? "关闭" : barR.Value + "%" };
            f.Controls.Add(barR); f.Controls.Add(valR);

            // 改值只动歌词这一块：把旧面板的滑块同步过去，再走 ApplyScope("music")，
            // 跟原来拖内嵌滑块是同一条路，避免两套值打架
            Action apply = () =>
            {
                loading = true;
                musWidthBar.Value = barW.Value; musWidthVal.Text = barW.Value + "% 屏宽";
                musTopBar.Value = barT.Value; musTopVal.Text = TopWord(barT.Value);
                musAlphaBar.Value = barA.Value; musAlphaVal.Text = barA.Value + "%";
                musPrevAlphaBar.Value = barPA.Value; musPrevAlphaVal.Text = barPA.Value + "%";
                musTitleAlphaBar.Value = barTA.Value; musTitleAlphaVal.Text = barTA.Value + "%";
                musGapBar.Value = barG.Value; musGapVal.Text = GapWord(barG.Value);
                musArcBar.Value = barR.Value; musArcVal.Text = barR.Value == 0 ? "关闭" : barR.Value + "%";
                loading = false;
                ApplyScope("music");
            };

            barW.ValueChanged += (a, b) => { valW.Text = barW.Value + "% 屏宽"; apply(); };
            barT.ValueChanged += (a, b) => { valT.Text = TopWord(barT.Value); apply(); };
            barA.ValueChanged += (a, b) => { valA.Text = barA.Value + "%"; apply(); };
            barPA.ValueChanged += (a, b) => { valPA.Text = barPA.Value + "%"; apply(); };
            barTA.ValueChanged += (a, b) => { valTA.Text = barTA.Value + "%"; apply(); };
            barG.ValueChanged += (a, b) => { valG.Text = GapWord(barG.Value); apply(); };
            barR.ValueChanged += (a, b) => { valR.Text = barR.Value == 0 ? "关闭" : barR.Value + "%"; apply(); };

            var okBtn = new Button { Text = "确定", Left = 386, Top = 300, Width = 116, Height = 30 };
            var cancelBtn = new Button { Text = "取消", Left = 262, Top = 300, Width = 116, Height = 30 };
            var resetBtn2 = new Button { Text = "恢复默认", Left = 18, Top = 300, Width = 120, Height = 30 };
            resetBtn2.Click += (a, b) =>
            {
                barW.Value = 23; barT.Value = 48;
                barA.Value = 100; barPA.Value = 45; barTA.Value = 55;
                barG.Value = 0; barR.Value = 30;
            };
            okBtn.Click += (a, b) => { f.DialogResult = DialogResult.OK; };
            cancelBtn.Click += (a, b) => { f.DialogResult = DialogResult.Cancel; };
            f.Controls.Add(okBtn); f.Controls.Add(cancelBtn); f.Controls.Add(resetBtn2);
            f.AcceptButton = okBtn; f.CancelButton = cancelBtn;
            ScaleAll(f, s);
            f.ClientSize = new Size((int)(520 * s), (int)(360 * s));

            // 屏上实时预览：开着样例字幕，取消就退回原值
            Hud.PreviewMusic(true);
            var ok = f.ShowDialog(this) == DialogResult.OK;
            Hud.PreviewMusic(false);
            if (!ok)
            {
                Style.MusicWidth = oW; Style.MusicTop = oT;
                Style.MusicAlpha = oA; Style.MusicPrevAlpha = oPA; Style.MusicTitleAlpha = oTA;
                Style.MusicGap = oGap; Style.MusicArc = oArc;
                try { var mh = MusicHud.Current; if (mh != null) mh.ApplyStyle(); } catch { }
                return;
            }
            Style.Raise();
        }
    }

    // 位置微调是折叠的：展开时才把组撑高，并把下面的控件整体下推
    void LayoutPanels()
    {
        if (gsBox == null) return;
        float k = uiScale;
        // 卡片微调那块已经拆成面板上的常驻行，不再有展开/收起
        musPosBtn.Text = musPosOpen ? "歌词微调 ▴" : "歌词微调 ▾";
        enPanel.Visible = enOpen;
        if (enHintLbl != null)
        {
            enHintLbl.Visible = true;   // 别隐藏，藏了上面会空出一条
            enHintLbl.Text = enOpen ? "0 = 自动；描边 -1 = 跟中文同粗；颜色点选，右键恢复" : "0 = 自动：中文的 68%（歌词 65%）";
        }
        enToggle.Text = enOpen ? "收起 ▴" : "展开 ▾";
        int gsH = 240, gmH = 162, gseH = enOpen ? 240 : 46, gpH = 268;
        gsBox.Height = (int)(gsH * k);
        gmBox.Top = (int)((12 + gsH + 8) * k);
        gmBox.Height = (int)(gmH * k);
        gseBox.Top = (int)((12 + gsH + 8 + gmH + 8) * k);
        gseBox.Height = (int)(gseH * k);
        gpBox.Top = (int)((12 + gsH + 8 + gmH + 8 + gseH + 8) * k);
        gpBox.Height = (int)(gpH * k);
        // 识别分支收进「设置…」弹窗：主窗口不再占位
        gbBox.Visible = false;
        gbBox.Height = 0;
        gdBox.Visible = false;   // 「显示」跟识别分支一起放进「设置…」弹窗
        gbBox.Top = (int)((12 + gsH + 8 + gmH + 8 + gseH + 8 + gpH + 8) * k);
        int y = 12 + gsH + 8 + gmH + 8 + gseH + 8 + gpH + 8 + 10;
        moreBtn.Top = (int)(y * k);
        if (quitBtn != null)
        {
            quitBtn.Top = moreBtn.Top;
            quitBtn.Height = moreBtn.Height;
            quitBtn.Left = moreBtn.Right + 8;
            quitBtn.Width = Math.Max(90, closeBtn.Right - quitBtn.Left);
        }
        int by = y + 34;
        resetBtn.Top = (int)(by * k);
        closeBtn.Top = (int)(by * k);
        tipLbl.Top = (int)((by + 6) * k);
        // 内容想要多大就报多大，但窗口本身不超出工作区：超出部分交给 AutoScroll 滚
        int wantW = (int)(600 * k), wantH = (int)((by + 66) * k);
        try
        {
            var wa = Screen.FromControl(this).WorkingArea;
            int capW = Math.Max(360, wa.Width - 60);
            int capH = Math.Max(320, wa.Height - 36);   // 只留一点边，别为了几像素就把整张面板变成滚动条
            AutoScrollMinSize = new Size(wantW, wantH);
            ClientSize = new Size(Math.Min(wantW, capW), Math.Min(wantH, capH));
        }
        catch { ClientSize = new Size(wantW, wantH); }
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
            f.MinimizeBox = false; f.MaximizeBox = false; f.ShowInTaskbar = false; f.TopMost = true;
            f.Font = new Font("Microsoft YaHei UI", 9f);

            var movers = new Control[] { autoGame, exitWithGame, runStartup, hookCmd, checkLibs, gbBox, gdBox };
            var oldTop = new int[movers.Length];
            for (int i = 0; i < movers.Length; i++) oldTop[i] = movers[i].Top;

            int[,] pos = new int[,] {
                {18,20,520,26}, {18,48,520,26}, {18,76,552,26},
                {18,102,552,26}, {18,130,552,26},
                {6,160,572,250}, {6,418,572,50} };
            for (int i = 0; i < movers.Length; i++)
            {
                f.Controls.Add(movers[i]);
                movers[i].Visible = true;
                movers[i].Bounds = new Rectangle((int)(pos[i,0] * s), (int)(pos[i,1] * s),
                                                 (int)(pos[i,2] * s), (int)(pos[i,3] * s));
            }
            var ok = new Button { Text = "关闭", Left = (int)(18 * s), Top = (int)(592 * s), Width = (int)(120 * s), Height = (int)(30 * s) };
            ok.Click += (a, b) => f.DialogResult = DialogResult.OK;
            f.Controls.Add(ok);
            f.AcceptButton = ok; f.CancelButton = ok;

            // 游戏识别：认哪些进程算游戏在跑。第三方启动器（jaxe 及各站私有组）exe 名千奇百怪，
            // 让用户自己指定，或者按一次「取当前窗口」自动把前台进程名加进来
            var gid = new GroupBox { Text = "游戏识别（跟随游戏启停靠这个名单）", Left = (int)(14 * s), Top = (int)(476 * s), Width = (int)(572 * s), Height = (int)(104 * s) };
            var procLbl = new Label { Text = "进程名", Left = (int)(18 * s), Top = (int)(30 * s), Width = (int)(60 * s), Height = (int)(22 * s), AutoSize = false };
            var procBox = new TextBox { Left = (int)(82 * s), Top = (int)(26 * s), Width = (int)(302 * s), Text = Style.GameProcess ?? "" };
            var grabBtn = new Button { Text = "取当前窗口", Left = (int)(394 * s), Top = (int)(24 * s), Width = (int)(160 * s), Height = (int)(28 * s) };
            procBox.TextChanged += (a, b) => { Style.GameProcess = procBox.Text; };
            grabBtn.Click += (a, b) =>
            {
                // 不能用 GetForegroundWindow：这时前台就是设置窗自己，会把自己抓进来。
                // 改成扫所有大窗口，按面积和标题挑最像游戏的那个
                string pn = Program.GuessGameProcess();
                if (pn.Length == 0) { MessageBox.Show(f, "没找到像游戏的大窗口，先把游戏开着再点。", "GtaSub"); return; }
                string cur = (procBox.Text ?? "").Trim().TrimEnd(',');
                bool has = false;
                foreach (var it in cur.Split(','))
                    if (it.Trim().Length > 0 && it.Trim().ToLowerInvariant() == pn.ToLowerInvariant()) has = true;
                if (!has)
                    procBox.Text = cur + (cur.Length > 0 ? "," : "") + pn;
            };
            gid.Controls.Add(procLbl); gid.Controls.Add(procBox); gid.Controls.Add(grabBtn);
            f.Controls.Add(gid);

            // 每个开关都挂一条白话说明，鼠标停上去能看到“它是干嘛的、和别的什么关系”
            var tips = new ToolTip { AutoPopDelay = 15000, InitialDelay = 250, ReshowDelay = 120 };
            tips.SetToolTip(autoGame, "GtaSub 已经在跑之后的行为：检测到游戏启动就显示字幕并开始识别，游戏退出就隐藏并停止识别。\r\n不勾＝GtaSub 一启动就常驻显示、引擎一直在跑。");
            tips.SetToolTip(exitWithGame, "游戏退出后顺手把 GtaSub 也关掉，不留在后台。\r\n下次开游戏靠「开机自启」或「随游戏一起打开」之一把它拉起来。");
            tips.SetToolTip(runStartup, "写 HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run 一个 GtaSub 项：登录 Windows 后在后台待命。\r\n和「随游戏一起打开」二选一即可；exe 换过目录要重新勾一次。");
            tips.SetToolTip(hookCmd, "往当前启动器脚本（如 series-x.cmd）末尾写一行，开游戏时顺带拉起 GtaSub，平时不占后台。\r\n和「开机自启」二选一即可；启动器更新覆盖脚本后要重新勾。");
            tips.SetToolTip(checkLibs, "启动时核对 GameSub 下的字幕库，缺哪路提示哪路；关掉＝不再提醒。");
            tips.SetToolTip(procBox, "认哪些进程算游戏在跑：支持 * 通配，多个用逗号分隔。\r\n启动器名字对不上就切到游戏窗口点「取当前窗口」。");
            tips.SetToolTip(grabBtn, "切到游戏窗口再点这里，自动把前台那个进程名加进名单。");
            f.ClientSize = new Size((int)(600 * s), (int)(640 * s));
            // 弹出来就把焦点拿到本窗口、直接落在步长下拉上：
            // 窗口没激活时，第一次点击会被 Windows 吃掉只用来激活，看着就像“要点两下才展开”。
            f.Shown += (a, b) => { f.Activate(); };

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
            f.Shown += (s2, e2) => { Hud.SettingsOpen = true; Hud.SetCaptionsOnTop(false); };
            f.FormClosed += (s2, e2) => { Hud.SettingsOpen = Visible; Hud.SetCaptionsOnTop(true); };
            f.ShowDialog(this);
        }
        Apply();
    }

    // 步长那行灰字：说人话，用任务管理器里的总 CPU 百分比，不提“核”
    static string StepHintText(double step)
    {
        // 只讲这一档的取舍，不再用「最快/最省」把另外两档说成次选；
        // 末行说明电台、警情两路有各自的固定步长，选了也不影响它们
        // 实测（16 核机器，整机百分比）：0.25 约 13%、0.5 约 8%、1.0 约 8%。
        // 也就是说 0.5 和 1.0 的占用几乎一样，0.25 才是明显更吃的那档（约多 6 成）。
        // 但绝对百分比跟核数、CPU 型号强相关，别人的机器不会是同一个数，
        // 所以这里只写「相对关系」和去哪自己核对，不写死百分比。
        string fixedLine = "\n电台跟着这一档算；警情固定 0.25 秒。占用看你核数（任务管理器 GtaSub 合计）。";
        if (step <= 0.35) return "每 2 秒算 8 次 · 出字最早；三档里只有这档明显更吃 CPU（约多 6 成）。" + fixedLine;
        if (step >= 0.75) return "每 2 秒算 2 次 · 比日常档省不了多少，只是出字更慢；只想听个大概时用这档。" + fixedLine;
        return "每 2 秒算 4 次 · 出字晚不到半句；占用和 1.0 档差不多，日常优先选这档。" + fixedLine;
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

    static string GapWord(int v)
    {
        if (v == 0) return "默认";
        return (v > 0 ? "松 +" : "紧 ") + v + "%";
    }

    // 把 Style 的真实值刷回控件：F9 热键或外部改动后，开关不会再显示成旧状态
    // （否则用户点一下，界面看起来就是“弹回去”）
    void SyncScreenButtons()
    {
        if (dispBtns == null || dispModes == null) return;
        string cur = string.IsNullOrEmpty(Style.ScreenMode) ? "auto" : Style.ScreenMode.Trim();
        for (int i = 0; i < dispBtns.Count && i < dispModes.Count; i++)
            dispBtns[i].Checked = string.Equals(cur, dispModes[i], StringComparison.OrdinalIgnoreCase);
    }

    public void SyncFromStyle()
    {
        if (applying) return;
        SyncScreenButtons();
        loading = true;
        try
        {
            subSize.Value = Clamp(subSize, Style.SubSize);
            enSize.Value = Clamp(enSize, Style.EnSize);
            enLane.Value = Clamp(enLane, Style.EnLane);
            enMusic.Value = Clamp(enMusic, Style.EnMusic);
            enPlate.Value = Clamp(enPlate, Style.EnPolicePlate);
            if (enOutRadio != null) {
                enOutRadio.Value = (decimal)Style.EnOutRadio; enOutPlate.Value = (decimal)Style.EnOutPlate;
                enOutExtra.Value = (decimal)Style.EnOutExtra; enOutLane.Value = (decimal)Style.EnOutLane;
                enOutMusic.Value = (decimal)Style.EnOutMusic;
                enAlphaRadio.Value = Style.EnAlphaRadio; enAlphaPlate.Value = Style.EnAlphaPlate;
                enAlphaExtra.Value = Style.EnAlphaExtra; enAlphaLane.Value = Style.EnAlphaLane;
                enAlphaMusic.Value = Style.EnAlphaMusic;
                PaintEnColor(enColRadio, Style.EnColorRadio); PaintEnColor(enColPlate, Style.EnColorPlate);
                PaintEnColor(enColExtra, Style.EnColorExtra); PaintEnColor(enColLane, Style.EnColorLane);
                PaintEnColor(enColMusic, Style.EnColorMusic);
            }
            enExtra.Value = Clamp(enExtra, Style.EnPoliceExtra);
            capOn.Checked = Style.CaptionsOn;
            if (preRadioCk != null) preRadioCk.Checked = Style.SpeakerModeMain != 2;
            if (preNpcCk != null) preNpcCk.Checked = Style.SpeakerModeNpc != 2;
            if (npcTagCk != null) npcTagCk.Checked = Style.NpcTagOn;
            if (npcTagLtr != null) npcTagLtr.Checked = Style.NpcTagStyle == 0;
            if (npcTagNum != null) npcTagNum.Checked = Style.NpcTagStyle == 1;
            brRadio.Checked = Style.BrRadio;
            if (npcGainA != null) npcGainA.Checked = Style.NpcGain <= 0;
            if (npcGainC != null) npcGainC.Checked = Style.NpcGain == 2;
            if (npcGainB != null) npcGainB.Checked = Style.NpcGain == 1;
            brNpc.Checked = Style.BrNpc;
            brPolice.Checked = Style.PoliceOn;
            brMusic.Checked = Style.MusicOn;
            outRadio.Value = (decimal)Style.OutRadio; outNpc.Value = (decimal)Style.OutNpc;
            outPolice.Value = (decimal)Style.OutPolice; outMusic.Value = (decimal)Style.OutMusic;
            policeExtra.Checked = Style.PoliceExtra;
            polStatusOn.Checked = Style.PoliceStatusOn;
        polCapOn.Checked = Style.PoliceCapOn;
            if (polCapSplitCk != null) polCapSplitCk.Checked = Style.PoliceCapSplit;
            
            musOn.Checked = Style.MusicOn;
            musEn.Checked = Style.MusicEn;
            musEnScroll.Checked = Style.MusicEnScroll;
            if (musFixBox != null) musFixBox.Checked = Style.MusicFixedBox;
            if (hideEnCb != null) hideEnCb.Checked = Style.MusicEn;
            musSize.Value = Clamp(musSize, Style.MusicSize);
            musSideVal = Style.MusicSide == "right" ? "right" : "left";
            musSideL.Checked = musSideVal == "left"; musSideR.Checked = musSideVal == "right";
            musWidthBar.Value = Math.Max(musWidthBar.Minimum, Math.Min(musWidthBar.Maximum, Style.MusicWidth));
            musWidthVal.Text = musWidthBar.Value + "% 屏宽";
            musTopBar.Value = Math.Max(musTopBar.Minimum, Math.Min(musTopBar.Maximum, Style.MusicTop));
            musTopVal.Text = TopWord(musTopBar.Value);
            if (musGapBar != null)
            {
                musGapBar.Value = Math.Max(musGapBar.Minimum, Math.Min(musGapBar.Maximum, Style.MusicGap));
                musArcBar.Value = Math.Max(0, Math.Min(100, Style.MusicArc));
                musArcVal.Text = musArcBar.Value == 0 ? "关闭" : musArcBar.Value + "%";
                musGapVal.Text = GapWord(musGapBar.Value);
            }
            autoGame.Checked = Style.AutoGame;
            exitWithGame.Checked = Style.ExitWithGame;
            checkLibs.Checked = Style.CheckLibs;
            runStartup.Checked = IsStartupEnabled();
            hookCmd.Checked = HasHook(Style.LauncherCmd);
            UpdateHookHint();
            LoadSubSliders();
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

    // 「英文字幕」那一列颜色块：左键挑色，右键回到「跟中文同色」
    void WireEnColor(Button b, Func<Color> get, Action<Color> set, Color fallback)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.Click += (s2, e2) =>
        {
            Color cur = get();
            using (var dlg = new ColorDialog { FullOpen = true, Color = cur.IsEmpty ? fallback : cur })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                set(dlg.Color);
                PaintEnColor(b, get());
                Apply();
            }
        };
        b.MouseUp += (s2, e2) =>
        {
            if (e2.Button != MouseButtons.Right) return;
            set(Color.Empty);
            PaintEnColor(b, Color.Empty);
            Apply();
        };
        PaintEnColor(b, get());
    }

    static void PaintEnColor(Button b, Color c)
    {
        if (b == null) return;
        if (c.IsEmpty)
        {
            b.Text = "默认";
            b.BackColor = Color.FromArgb(238, 238, 238);
            b.ForeColor = Color.FromArgb(96, 96, 96);
            return;
        }
        SetSwatch(b, c);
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
        Style.SubSize = 27; Style.EnSize = 0; Style.SubPos = "bottom"; Style.SubColor = Color.FromArgb(250, 250, 250);
        Style.EnPolicePlate = 0; Style.EnPoliceExtra = 0; Style.EnLane = 0; Style.EnMusic = 0;
        Style.SpeakerColor = Color.FromArgb(243, 141, 189);
        Style.CaptionsOn = true;
        Style.SpeakerModeMain = 1; Style.SpeakerModeNpc = 1;
        if (preRadioCk != null) preRadioCk.Checked = true;
        if (preNpcCk != null) preNpcCk.Checked = true;
        Style.NpcTagOn = true; Style.NpcTagStyle = 0;
        if (npcTagCk != null) npcTagCk.Checked = true;
        if (npcTagLtr != null) npcTagLtr.Checked = true;
        if (npcTagNum != null) npcTagNum.Checked = false;
        Style.BrRadio = true; Style.BrNpc = true;
        Style.AutoGame = true; Style.ExitWithGame = true;
        Style.MusicOn = true; Style.MusicEn = true;
        Style.MusicSize = 37; Style.MusicSide = "right"; Style.MusicEnScroll = true;
        Style.MusicFixedBox = true; Style.MusicBoxLines = 3;
        Style.MusicColor = Color.FromArgb(0, 255, 128);
        Style.MusicPrevColor = Color.FromArgb(255, 255, 255);
        Style.MusicTitleColor = Color.FromArgb(255, 255, 255);
        Style.MusicWidth = 23; Style.MusicTop = 48;
        subSize.Value = 27; enSize.Value = 0; capOn.Checked = true;
        enLane.Value = 0; enMusic.Value = 0; enPlate.Value = 0; enExtra.Value = 0;
        enOutRadio.Value = -1; enOutPlate.Value = -1; enOutExtra.Value = -1; enOutLane.Value = -1; enOutMusic.Value = -1;
        enAlphaRadio.Value = 100; enAlphaPlate.Value = 100; enAlphaExtra.Value = 100; enAlphaLane.Value = 100; enAlphaMusic.Value = 100;
        Style.EnColorRadio = Style.EnColorPlate = Style.EnColorExtra = Style.EnColorLane = Style.EnColorMusic = Color.Empty;
        PaintEnColor(enColRadio, Color.Empty); PaintEnColor(enColPlate, Color.Empty); PaintEnColor(enColExtra, Color.Empty);
        PaintEnColor(enColLane, Color.Empty); PaintEnColor(enColMusic, Color.Empty);
        brRadio.Checked = true; brNpc.Checked = true; brPolice.Checked = true; brMusic.Checked = true;
        Style.PoliceOn = true; Style.PoliceSize = 16; Style.PolicePos = "left";   // 100%
        Style.PoliceCardW = 0; Style.PoliceCardAlign = "left";
        policeOn.Checked = true; policeSize.Value = 100; polSideVal = "left"; polSideL.Checked = true; polSideC.Checked = false; polSideR.Checked = false;
        polCardAlignVal = "left"; if (polCardAlignL != null) { polCardAlignL.Checked = true; polCardAlignC.Checked = false; polCardAlignR.Checked = false; }
        if (polCardW != null) polCardW.Value = 0;
        Style.PoliceExtra = false; Style.PoliceCapOn = true;
        Style.PoliceCapSplit = false;
        Style.MultiLane = true;
        Style.EngineStep = 0.25; if (stepR025 != null) stepR025.Checked = true;
        // 以下三项原先没写默认值：点「恢复默认」时 UI 不变、Style 也不变，等于点了没反应
        Style.NpcGain = 0; if (npcGainA != null) npcGainA.Checked = true;                 // 宽松（本机固化值，engine.json 也是 -65）
        Style.MusicOwnOnly = false; if (musOwn != null) musOwn.Checked = false;           // 只显示自己放的 = 关
        Style.FocusKey = "RButton"; Style.FocusKeyCar = "";                               // 步行右键长按，车上同步行
        if (focusKeyBox != null) focusKeyBox.Text = Style.FocusKey;
        if (focusCarBox != null) focusCarBox.Text = "同步行";
        Style.OutRadio = 1f; Style.OutNpc = 1f; Style.OutPolice = 1f; Style.OutMusic = 1f;
        Style.OutPoliceCap = 1f; Style.PoliceCapScale = 100; Style.PoliceCapAlpha = 100;
        Style.PoliceCapShiftX = 0; Style.PoliceCapShiftY = 0;
        outRadio.Value = 1; outNpc.Value = 1; outPolice.Value = 1; outMusic.Value = 1;
        Style.PoliceExtraSize = 30; Style.PoliceExtraColor = Color.FromArgb(250, 250, 250);
        Style.PoliceExtraSide = "center"; Style.PoliceExtraShiftX = 0; Style.PoliceExtraShiftY = 0;
        policeExtra.Checked = false;
        Style.SubSide = "center"; subSideL.Checked = false; subSideR.Checked = false;
        Style.SubShiftX = 0; Style.SubShiftY = 0; Style.PoliceShiftX = 0; Style.PoliceShiftY = -30; Style.NpcShiftX = 0; Style.NpcShiftY = 0;
        Style.AutoScale = true;
        Style.CheckLibs = true; checkLibs.Checked = true;
        autoGame.Checked = true; exitWithGame.Checked = true;
        if (npcAlphaBar2 != null) npcAlphaBar2.Value = 100;
        if (npcAlphaVal2 != null) npcAlphaVal2.Text = "100%";
        Style.NpcSide = "center"; Style.NpcPos = "bottom";
        if (npcSideL2 != null) npcSideL2.Checked = false;
        if (npcSideR2 != null) npcSideR2.Checked = false;
        if (subAlphaBar != null) subAlphaBar.Value = 100;
        if (subAlphaVal != null) subAlphaVal.Text = "100%";

        musOn.Checked = true; musEn.Checked = true; if (hideEnCb != null) hideEnCb.Checked = true; musSize.Value = 37; musSideVal = "right"; musSideR.Checked = true; musSideL.Checked = false;
        musWidthBar.Value = 23; musTopBar.Value = 48;
        musWidthVal.Text = "23% 屏宽"; musTopVal.Text = TopWord(48);
        Style.MusicGap = 0; musGapBar.Value = 0; musGapVal.Text = GapWord(0);
        Style.MusicArc = 30; musArcBar.Value = 30; musArcVal.Text = "30%";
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

    // 改完设置后的重画一律排到消息泵下一轮再干。
    // 一张 4K 宽的字幕条位图就要几十毫秒，RefreshAll + RefreshPreview 串起来是 5~6 张，
    // 直接在当前事件里跑，点一下按钮鼠标指针就会顿住——用户感知就是「点对齐鼠标都卡」。
    bool redrawPending;
    void QueueRedraw()
    {
        if (redrawPending) return;
        redrawPending = true;
        Action work = () =>
        {
            redrawPending = false;
            try { Hud.RefreshAll(); } catch { }
            try { Hud.RefreshPreview(); } catch { }
        };
        try
        {
            if (IsHandleCreated) BeginInvoke(work);
            else { redrawPending = false; work(); }
        }
        catch { redrawPending = false; }
    }

    // 只重画某一块（拖透明度、字号这类滑块走这里）。按 scope 合并，同一帧里连拖多次只画一次。
    // music 走歌词自己的 ApplyStyle，其余交给 Hud.RefreshScope。
    readonly HashSet<string> pendingScopes = new HashSet<string>();
    void QuickRefresh(string scope)
    {
        if (scope == "all") { QueueRedraw(); return; }
        if (pendingScopes.Contains(scope)) return;
        pendingScopes.Add(scope);
        Action work = () =>
        {
            var sc = new List<string>(pendingScopes);
            pendingScopes.Clear();
            foreach (var s in sc)
            {
                try
                {
                    if (s == "music") { var mh = MusicHud.Current; if (mh != null) mh.ApplyStyle(); }
                    else Hud.RefreshScope(s);
                }
                catch { }
            }
        };
        try
        {
            if (IsHandleCreated) BeginInvoke(work);
            else { pendingScopes.Clear(); work(); }
        }
        catch { pendingScopes.Clear(); }
    }

    void Apply()
    {
        ApplyScope(null);
    }

    // scope = null 全量重画；main / npc / police / music 只重画那一块（拖滑块用）
    void ApplyScope(string scope)
    {
        if (loading || applying) return;
        applying = true;
        try
        {
            Style.SubSize = (int)subSize.Value;
            Style.EnSize = (int)enSize.Value;
            Style.EnOutRadio = (float)enOutRadio.Value; Style.EnOutPlate = (float)enOutPlate.Value;
            Style.EnOutExtra = (float)enOutExtra.Value; Style.EnOutLane = (float)enOutLane.Value;
            Style.EnOutMusic = (float)enOutMusic.Value;
            Style.EnAlphaRadio = (int)enAlphaRadio.Value; Style.EnAlphaPlate = (int)enAlphaPlate.Value;
            Style.EnAlphaExtra = (int)enAlphaExtra.Value; Style.EnAlphaLane = (int)enAlphaLane.Value;
            Style.EnAlphaMusic = (int)enAlphaMusic.Value;
            // 上下位置不再由面板写：用户在哪（布局模式拖的）就留在哪
            Style.CaptionsOn = capOn.Checked;
            Style.SpeakerModeMain = preRadioCk.Checked ? 1 : 2;
            Style.SpeakerModeNpc = preNpcCk.Checked ? 1 : 2;
            Style.NpcTagOn = npcTagCk.Checked;
            Style.NpcTagStyle = npcTagNum.Checked ? 1 : 0;
            Style.MultiLane = true;   // 多路同时显示固定开着
            Style.EngineStep = stepR025.Checked ? 0.25 : (stepR10.Checked ? 1.0 : 0.5);
            Style.EngineStepRadio = Style.EngineStep;   // 电台跟主档：选 0.25 时电台也 0.25
            Style.NpcGain = npcGainA.Checked ? 0 : (npcGainC.Checked ? 2 : 1);
            var rl = Hud.ReloadNpcLockKey;
            if (rl != null) { try { rl(); } catch { } }
            Style.BrRadio = brRadio.Checked;
            Style.BrNpc = brNpc.Checked;
            // 警用 / 歌词 在「识别分支」和各自分组里各有一个勾，本来就指同一个开关：
            // 点哪个都行，另一个跟着走（早先是 && 写回，结果一个没勾上就把另一个也按死，再也打不开）
            Style.PoliceOn = brPolice.Checked;
            Style.MusicOn = brMusic.Checked;
            Style.MusicOwnOnly = musOwn.Checked;
            loading = true;
            policeOn.Checked = Style.PoliceOn; brPolice.Checked = Style.PoliceOn;
            musOn.Checked = Style.MusicOn; brMusic.Checked = Style.MusicOn;
            musOwn.Checked = Style.MusicOwnOnly;
            loading = false;
            // 注意：这里不要再把 out*/字号 的值写回控件。早先写回的是 Style 里的旧值，
            // 结果用户点数字框上下箭头（或输入）后立刻被 Apply 改回原值，看起来「点了没反应」。
            Style.EnSize = (int)enSize.Value;
            Style.EnLane = (int)enLane.Value;
            Style.EnMusic = (int)enMusic.Value;
            Style.EnPolicePlate = (int)enPlate.Value;
            Style.EnPoliceExtra = (int)enExtra.Value;
            Style.OutRadio = (float)outRadio.Value; Style.OutNpc = (float)outNpc.Value;
            Style.OutPolice = (float)outPolice.Value; Style.OutMusic = (float)outMusic.Value;
            // 英文字幕就一个状态：字幕条和歌词都跟它走（hideEnCb 只是镜像显示）
            Style.MusicEn = musEn.Checked;
            loading = true;
            if (hideEnCb != null) hideEnCb.Checked = Style.MusicEn;
            loading = false;
            Style.MusicSize = (int)musSize.Value;
            // 改「对齐」只换字贴哪边，面板本身留在原地：没拖过（没有锚点）时先把当前实际位置
            // 固化成锚点，不然后面 wantL 一算就把整块歌词甩到屏幕另一侧
            if (Style.MusicSide != musSideVal)
            {
                try
                {
                    var mh0 = MusicHud.Current;
                    if (mh0 != null && !Style.FreeOf("music").HasValue && mh0.Width > 8)
                        Style.SetFree("music", mh0.Left + mh0.Width / 2, mh0.Top + mh0.Height / 2);
                }
                catch { }
            }
            Style.MusicSide = musSideVal;
            Style.MusicEnScroll = musEnScroll.Checked;
            Style.MusicFixedBox = musFixBox.Checked;
            Style.MusicWidth = musWidthBar.Value;
            Style.MusicTop = musTopBar.Value;
            if (musGapBar != null)
            {
                Style.MusicGap = musGapBar.Value;
                musGapVal.Text = GapWord(Style.MusicGap);
            }
            if (musArcBar != null)
            {
                Style.MusicArc = musArcBar.Value;
                musArcVal.Text = Style.MusicArc == 0 ? "关闭" : Style.MusicArc + "%";
            }
            Style.AutoGame = autoGame.Checked;
            Style.ExitWithGame = exitWithGame.Checked;
            Style.AutoScale = true;
            Style.CheckLibs = checkLibs.Checked;
            Style.PoliceSize = Math.Max(8, Math.Min(48, (int)Math.Round(16f * (int)policeSize.Value / 100f)));
            Style.PolicePos = polSideVal;
            Style.PoliceCardAlign = polCardAlignVal;
            if (polCardW != null) Style.PoliceCardW = (int)polCardW.Value;
            Style.PoliceExtra = policeExtra.Checked;
            Style.PoliceStatusOn = polStatusOn.Checked;
        Style.PoliceCapOn = polCapOn.Checked;
            Style.PoliceCapSplit = polCapSplitCk.Checked;
            
            // 两组并列：电台和路人各自从自己的控件取值，谁也不覆盖谁
            { string sv = subSideL.Checked ? "left" : (subSideR.Checked ? "right" : "center"); Style.SubSide = sv; }
            { string sv2 = npcSideL2.Checked ? "left" : (npcSideR2.Checked ? "right" : "center"); Style.NpcSide = sv2; }
            Style.SubAlpha = Style.ClampAlpha(subAlphaBar.Value);
            if (npcAlphaBar2 != null) Style.NpcAlpha = Style.ClampAlpha(npcAlphaBar2.Value);
            Style.PoliceAlpha = Style.ClampAlpha(polAlphaBar.Value);
            Style.MusicAlpha = Style.ClampAlpha(musAlphaBar.Value);
            Style.MusicPrevAlpha = Style.ClampAlpha(musPrevAlphaBar.Value);
            Style.MusicTitleAlpha = Style.ClampAlpha(musTitleAlphaBar.Value);
            if (subAlphaVal != null) subAlphaVal.Text = Style.ClampAlpha(Style.SubAlpha) + "%";
            if (npcAlphaVal2 != null) npcAlphaVal2.Text = Style.ClampAlpha(Style.NpcAlpha) + "%";
            if (polAlphaVal != null) polAlphaVal.Text = Style.PoliceAlpha + "%";
            if (musAlphaVal != null) musAlphaVal.Text = Style.MusicAlpha + "%";
            if (musPrevAlphaVal != null) musPrevAlphaVal.Text = Style.MusicPrevAlpha + "%";
            if (musTitleAlphaVal != null) musTitleAlphaVal.Text = Style.MusicTitleAlpha + "%";
            if (runStartup.Checked != IsStartupEnabled()) SetStartup(runStartup.Checked);
            Style.Raise();
            SyncScreenButtons();
            // 「与卡片分离」一勾/一取消就立刻生效：把字幕搬到独立那条（或收回卡片里）
            try { if (Hud.PoliceHud != null) Hud.PoliceHud.SyncCapLane(); } catch { }
            if (scope == null) QueueRedraw();   // 立刻按新开关重画，但不占住这次点击（见上面的说明）
            else QuickRefresh(scope);
        }
        finally { applying = false; }
    }

    // 切换「调电台 / 调路人」：把那一套的高低、左右、透明度读回滑条上（不写回 Style，避免互相覆盖）
    void LoadSubSliders()
    {
        bool was = loading;
        loading = true;
        try
        {
            int al = Style.ClampAlpha(Style.SubAlpha);
            if (subAlphaBar != null) subAlphaBar.Value = Math.Max(subAlphaBar.Minimum, Math.Min(subAlphaBar.Maximum, al));
            if (subAlphaVal != null) subAlphaVal.Text = al + "%";

            // 路人那一套：各自读回自己的控件
            int na = Style.ClampAlpha(Style.NpcAlpha);
            if (npcAlphaBar2 != null) npcAlphaBar2.Value = Math.Max(npcAlphaBar2.Minimum, Math.Min(npcAlphaBar2.Maximum, na));
            if (npcAlphaVal2 != null) npcAlphaVal2.Text = na + "%";

            if (subSideL != null) subSideL.Checked = Style.SubSide == "left";
            if (subSideR != null) subSideR.Checked = Style.SubSide == "right";
            if (npcSideL2 != null) npcSideL2.Checked = Style.NpcSide == "left";
            if (npcSideR2 != null) npcSideR2.Checked = Style.NpcSide == "right";
        }
        finally { loading = was; }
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
    public const string Ver = "1.6.0";   // 版本号：发出去之后更新只换 exe，这里能看出对方跑的是哪版
    // 引擎 resources.json 的绝对路径：客户端要拿它旁边的 npc/speaker_keys.json
    public static string ResourcesFile = "";

    static string Get(Dictionary<string, string> ini, string k, string dflt)
    {
        string v;
        return ini.TryGetValue(k, out v) && v.Length > 0 ? v : dflt;
    }

    static float LoadF(Dictionary<string, string> ini, string k, float dflt)
    {
        float v;
        return float.TryParse(Get(ini, k, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : dflt;
    }

    static Color LoadC(Dictionary<string, string> ini, string k)
    {
        string v = Get(ini, k, "");
        return v.Length == 0 ? Color.Empty : Style.Parse(v, Color.Empty);
    }

    static int LoadI(Dictionary<string, string> ini, string k, int dflt)
    {
        int v;
        return int.TryParse(Get(ini, k, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : dflt;
    }

    static string LogPath;
    static Mutex SingleInstance;   // 单实例互斥体，进程存活期间一直挂着

    // 设置面板点「应用到引擎」时调：重写分支清单 + 重启 worker（引擎只在启动时读清单）
    public static Action ApplyBranches;

    // 把识别步长写进各库的 engine.json（interval，秒）；police 那一路保持原生的 0.25。
    // 首次改写前留一份 .bak-step，改坏了能直接还原。
    static string WriteEngineStep(string resourcesPath, double step, double radioStep)
    {
        var done = new List<string>();
        try
        {
            if (string.IsNullOrEmpty(resourcesPath) || !File.Exists(resourcesPath)) return "";
            string dir = Path.GetDirectoryName(resourcesPath);
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var doc = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(resourcesPath, Encoding.UTF8));
            object ro;
            if (doc == null || !doc.TryGetValue("resources", out ro)) return "";
            var arr = ro as System.Collections.IEnumerable;
            if (arr == null) return "";
            string val = step.ToString("0.##", CultureInfo.InvariantCulture);
            foreach (var o in arr)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                string id = d.ContainsKey("id") ? Convert.ToString(d["id"], CultureInfo.InvariantCulture) : "";
                string cfg = d.ContainsKey("config") ? Convert.ToString(d["config"], CultureInfo.InvariantCulture) : "";
                if (cfg.Length == 0) continue;
                if (id == "police" || id == "police_unified") continue;   // 追捕那一路保持原生步长
                string thisVal = id == "radio" ? radioStep.ToString("0.##", CultureInfo.InvariantCulture) : val;
                string f2 = Path.Combine(dir, cfg);
                if (!File.Exists(f2)) continue;
                string txt = File.ReadAllText(f2, Encoding.UTF8);
                string bak = f2 + ".bak-step";
                if (!File.Exists(bak)) { try { File.WriteAllText(bak, txt, new UTF8Encoding(false)); } catch { } }
                string nt = Regex.Replace(txt, "\"interval\"\\s*:\\s*[0-9.]+", "\"interval\": " + thisVal);
                if (nt != txt) { File.WriteAllText(f2, nt, new UTF8Encoding(false)); done.Add(id); }
                else done.Add(id);
            }
        }
        catch (Exception ex) { Hud.Log("write engine step failed: " + ex.Message); }
        return string.Join(",", done.ToArray());
    }

    // 路人识别强度 → npc 库 engine.json 的 silence_db（宽松 -65 / 标准 -57 / 严格 -50）。
    // 只碰 id == "npc" 那一条，别的库一个字都不动；首次改写前留 .bak-silence。
    static string WriteNpcSilence(string resourcesPath, int gain)
    {
        var done = new List<string>();
        try
        {
            if (string.IsNullOrEmpty(resourcesPath) || !File.Exists(resourcesPath)) return "";
            double db = gain <= 0 ? -65.0 : (gain == 2 ? -50.0 : -57.0);
            // 宽松档单独回调灵敏度：匹配窗口拉回 2.2 秒、句尾延续 1.8 秒，
            // 远处小声/断续的话才凑得够票数。标准、严格保持紧设定（治「走远还续写」的代价只在宽松档放回来）。
            double win = gain <= 0 ? 2.2 : 1.75;
            double coast = gain <= 0 ? 1.8 : 1.0;
            string dir = Path.GetDirectoryName(resourcesPath);
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var doc = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(resourcesPath, Encoding.UTF8));
            object ro;
            if (doc == null || !doc.TryGetValue("resources", out ro)) return "";
            var arr = ro as System.Collections.IEnumerable;
            if (arr == null) return "";
            string val = db.ToString("0.#", CultureInfo.InvariantCulture);
            string winVal = win.ToString("0.##", CultureInfo.InvariantCulture);
            string coastVal = coast.ToString("0.##", CultureInfo.InvariantCulture);
            foreach (var o in arr)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                string id = d.ContainsKey("id") ? Convert.ToString(d["id"], CultureInfo.InvariantCulture) : "";
                string cfg = d.ContainsKey("config") ? Convert.ToString(d["config"], CultureInfo.InvariantCulture) : "";
                if (cfg.Length == 0 || id != "npc") continue;
                string f2 = Path.Combine(dir, cfg);
                if (!File.Exists(f2)) continue;
                string txt = File.ReadAllText(f2, Encoding.UTF8);
                string bak = f2 + ".bak-silence";
                if (!File.Exists(bak)) { try { File.WriteAllText(bak, txt, new UTF8Encoding(false)); } catch { } }
                string nt = Regex.Replace(txt, "\"silence_db\"\\s*:\\s*-?[0-9.]+", "\"silence_db\": " + val);
                nt = Regex.Replace(nt, "\"window\"\\s*:\\s*[0-9.]+", "\"window\": " + winVal);
                nt = Regex.Replace(nt, "\"coast\"\\s*:\\s*[0-9.]+", "\"coast\": " + coastVal);
                if (nt != txt) { File.WriteAllText(f2, nt, new UTF8Encoding(false)); done.Add(id); }
            }
        }
        catch (Exception ex) { Hud.Log("write npc silence failed: " + ex.Message); }
        return string.Join(",", done.ToArray());
    }

    // 分支开关 → resources.json 里哪条库。改清单只改我们自己那份副本,改清单只改我们自己那份副本，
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
    // 缺什么给什么补法：reset-audio 要走四库增量，其余走库包
    static string FixSteps()
    {
        if (LibResetOnly)
            return "1) 装 2026.12.7 的四库增量（v2.1），它会把 reset-audio.sqlite 写进 police\\\r\n" +
                   "2) 或从装好的机器拷 GameSub\\police\\reset-audio.sqlite（45 KB）\r\n" +
                   "3) 装完重启 GtaSub\r\n\r\n" +
                   "这个文件不用下警察库包，官方库包里没有它。\r\n" +
                   "缺个别库不影响其他库，只是那部分内容没字幕。";
        return "1) 去网盘下这个库包（警察库单独那个 zip），不要下引擎全量包\r\n" +
               "2) 解压后把 radio / music / npc / police 文件夹覆盖到 GameSub\\ 下\r\n" +
               "3) 确认 GameSub\\resources.json 里这些库是 \"enabled\": true\r\n\r\n" +
               "缺个别库不影响其他库，只是那部分内容没字幕。";
    }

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
            f.ClientSize = new Size((int)(560 * s), (int)(394 * s));
            var tb = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Left = (int)(14 * s), Top = (int)(14 * s),
                Width = (int)(532 * s), Height = (int)(262 * s),
                Text = "字幕库文件不全：\r\n\r\n" + string.Join("\r\n", problems.ToArray()) +
                       "\r\n\r\n补法：\r\n" + FixSteps() +
                       "\r\n\r\n要别人帮看：点下面的「复制诊断信息」，把复制到的整段发过去。\r\n" +
                       "里面有版本 / 引擎路径 / 启用分支 / 每个缺件旁边那个文件夹的现状，\r\n" +
                       "能看出是多套了一层，还是压根没解压完。"
            };
            var ok = new Button { Text = "确定", Left = (int)(296 * s), Top = (int)(348 * s), Width = (int)(110 * s), Height = (int)(30 * s) };
            var never = new Button { Text = "不再提醒", Left = (int)(416 * s), Top = (int)(348 * s), Width = (int)(130 * s), Height = (int)(30 * s) };
            var cp = new Button { Text = "复制诊断信息", Left = (int)(14 * s), Top = (int)(286 * s), Width = (int)(140 * s), Height = (int)(30 * s) };
            var op = new Button { Text = "打开引擎目录", Left = (int)(162 * s), Top = (int)(286 * s), Width = (int)(124 * s), Height = (int)(30 * s) };
            var hint = new Label
            {
                Text = "「不再提醒」= 以后启动不再检查库完整性，设置面板里可以重新打开",
                Left = (int)(14 * s), Top = (int)(322 * s), Width = (int)(532 * s), Height = (int)(20 * s),
                AutoSize = false, Font = new Font("Microsoft YaHei UI", 8f), ForeColor = Color.Gray
            };
            cp.Click += (a, b) =>
            {
                string txt = LibDiagCtx + "\r\n缺件：\r\n" + (LibDiagBody.Length > 0 ? LibDiagBody : "（无）");
                try { Clipboard.SetText(txt); cp.Text = "已复制"; }
                catch { cp.Text = "复制失败，请手选上面的字"; }
            };
            op.Click += (a, b) =>
            {
                try
                {
                    if (LibRoot.Length > 0 && Directory.Exists(LibRoot)) Process.Start("explorer.exe", "\"" + LibRoot + "\"");
                }
                catch { }
            };
            ok.Click += (a, b) => { f.Tag = "ok"; f.Close(); };
            never.Click += (a, b) => { f.Tag = "never"; f.Close(); };
            f.Controls.Add(tb); f.Controls.Add(cp); f.Controls.Add(op);
            f.Controls.Add(ok); f.Controls.Add(never); f.Controls.Add(hint);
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
        ini["en_size"] = Style.EnSize.ToString(CultureInfo.InvariantCulture);
        ini["en_police_plate_size"] = Style.EnPolicePlate.ToString(CultureInfo.InvariantCulture);
        ini["en_police_extra_size"] = Style.EnPoliceExtra.ToString(CultureInfo.InvariantCulture);
        foreach (var kv in new string[][] {
            new[] { "en_out_radio", Style.EnOutRadio.ToString(CultureInfo.InvariantCulture) },
            new[] { "en_out_plate", Style.EnOutPlate.ToString(CultureInfo.InvariantCulture) },
            new[] { "en_out_extra", Style.EnOutExtra.ToString(CultureInfo.InvariantCulture) },
            new[] { "en_out_lane", Style.EnOutLane.ToString(CultureInfo.InvariantCulture) },
            new[] { "en_out_music", Style.EnOutMusic.ToString(CultureInfo.InvariantCulture) },
            new[] { "en_alpha_radio", Style.EnAlphaRadio.ToString(CultureInfo.InvariantCulture) },
            new[] { "en_alpha_plate", Style.EnAlphaPlate.ToString(CultureInfo.InvariantCulture) },
            new[] { "en_alpha_extra", Style.EnAlphaExtra.ToString(CultureInfo.InvariantCulture) },
            new[] { "en_alpha_lane", Style.EnAlphaLane.ToString(CultureInfo.InvariantCulture) },
            new[] { "en_alpha_music", Style.EnAlphaMusic.ToString(CultureInfo.InvariantCulture) } })
            ini[kv[0]] = kv[1];
        ini["en_color_radio"] = Style.EnColorRadio.IsEmpty ? "" : Style.ToHex(Style.EnColorRadio);
        ini["en_color_plate"] = Style.EnColorPlate.IsEmpty ? "" : Style.ToHex(Style.EnColorPlate);
        ini["en_color_extra"] = Style.EnColorExtra.IsEmpty ? "" : Style.ToHex(Style.EnColorExtra);
        ini["en_color_lane"] = Style.EnColorLane.IsEmpty ? "" : Style.ToHex(Style.EnColorLane);
        ini["en_color_music"] = Style.EnColorMusic.IsEmpty ? "" : Style.ToHex(Style.EnColorMusic);
        ini["en_lane_size"] = Style.EnLane.ToString(CultureInfo.InvariantCulture);
        ini["en_music_size"] = Style.EnMusic.ToString(CultureInfo.InvariantCulture);
        ini["subs"] = Style.CaptionsOn ? "on" : "off";
        ini["font_size"] = Style.SubSize.ToString(CultureInfo.InvariantCulture);
        ini["position"] = Style.SubPos;
        ini["sub_color"] = Style.ToHex(Style.SubColor);
        ini["speaker_color"] = Style.ToHex(Style.SpeakerColor);
        ini["music"] = Style.MusicOn ? "on" : "off";
        ini["music_own"] = Style.MusicOwnOnly ? "on" : "off";
        ini["music_en"] = Style.MusicEn ? "on" : "off";
        ini["music_size"] = Style.MusicSize.ToString(CultureInfo.InvariantCulture);
        ini["music_side"] = Style.MusicSide;
        ini["music_en_scroll"] = Style.MusicEnScroll ? "on" : "off";
        ini["music_fixedbox"] = Style.MusicFixedBox ? "on" : "off";
        ini["music_box_lines"] = Style.MusicBoxLines.ToString(CultureInfo.InvariantCulture);
        ini["music_color"] = Style.ToHex(Style.MusicColor);
        ini["music_prev_color"] = Style.ToHex(Style.MusicPrevColor);
        ini["music_title_color"] = Style.ToHex(Style.MusicTitleColor);
        ini["music_width"] = Style.MusicWidth.ToString(CultureInfo.InvariantCulture);
        ini["music_top"] = Style.MusicTop.ToString(CultureInfo.InvariantCulture);
        ini["music_gap"] = Style.MusicGap.ToString(CultureInfo.InvariantCulture);
        ini["music_arc"] = Style.MusicArc.ToString(CultureInfo.InvariantCulture);
        ini["auto_game"] = Style.AutoGame ? "on" : "off";
        ini["exit_with_game"] = Style.ExitWithGame ? "on" : "off";
        ini["auto_scale"] = Style.AutoScale ? "on" : "off";
        ini["check_libs"] = Style.CheckLibs ? "on" : "off";
        ini["launcher_cmd"] = Style.LauncherCmd ?? "";
        ini["game_process"] = Style.GameProcess ?? "";
        ini["game_title"] = Style.GameTitle ?? "";
        ini["screen"] = string.IsNullOrEmpty(Style.ScreenMode) ? "auto" : Style.ScreenMode;
        foreach (var lk in Style.LayoutKeys)
        {
            var bsc = Style.LaneBound(lk);
            if (bsc != null) ini["lsrc_" + lk] = Style.LaneScrIxOf(lk).ToString(CultureInfo.InvariantCulture);
            else ini.Remove("lsrc_" + lk);
        }
        ini["hook_on"] = Style.HookWanted ? "on" : "off";
        ini["version"] = Program.Ver;   // 排查问题时先看这行，确认对方跑的是哪版
        ini["police"] = Style.PoliceOn ? "on" : "off";
        ini["br_radio"] = Style.BrRadio ? "on" : "off";
        ini["br_npc"] = Style.BrNpc ? "on" : "off";
        ini["police_size"] = Style.PoliceSize.ToString(CultureInfo.InvariantCulture);
        ini["police_side"] = Style.PolicePos;
        ini["police_card_w"] = Style.PoliceCardW.ToString(CultureInfo.InvariantCulture);
        ini["police_card_align"] = Style.PoliceCardAlign;
        ini["police_status"] = Style.PoliceStatusOn ? "on" : "off";
            ini["police_cap"] = Style.PoliceCapOn ? "on" : "off";
        ini["cap_split"] = Style.PoliceCapSplit ? "on" : "off";
        ini["police_extra"] = Style.PoliceExtra ? "on" : "off";
        ini["police_extra_stack"] = Style.PoliceExtraStack ? "on" : "off";
        
        ini["engine_step"] = Style.EngineStep.ToString("0.##", CultureInfo.InvariantCulture);
        ini["engine_step_radio"] = Style.EngineStepRadio.ToString("0.##", CultureInfo.InvariantCulture);
        ini["npc_gain"] = Style.NpcGain.ToString(CultureInfo.InvariantCulture);
        ini["npc_lock_key"] = Style.NpcLockKey;
        ini["focus_key"] = Style.FocusKey;
        ini["focus_key_car"] = Style.FocusKeyCar;
        ini["out_radio"] = Style.OutRadio.ToString(CultureInfo.InvariantCulture);
        ini["out_npc"] = Style.OutNpc.ToString(CultureInfo.InvariantCulture);
        ini["out_police"] = Style.OutPolice.ToString(CultureInfo.InvariantCulture);
        ini["out_music"] = Style.OutMusic.ToString(CultureInfo.InvariantCulture);
        ini["out_police_cap"] = Style.OutPoliceCap.ToString(CultureInfo.InvariantCulture);
        ini["cap_scale"] = Style.PoliceCapScale.ToString(CultureInfo.InvariantCulture);
        ini["cap_alpha"] = Style.PoliceCapAlpha.ToString(CultureInfo.InvariantCulture);
        ini["cap_sx"] = Style.PoliceCapShiftX.ToString(CultureInfo.InvariantCulture);
        ini["cap_sy"] = Style.PoliceCapShiftY.ToString(CultureInfo.InvariantCulture);
        ini["sub_alpha"] = Style.SubAlpha.ToString(CultureInfo.InvariantCulture);
        ini["police_alpha"] = Style.PoliceAlpha.ToString(CultureInfo.InvariantCulture);
        ini["police_extra_alpha"] = Style.PoliceExtraAlpha.ToString(CultureInfo.InvariantCulture);
        ini["music_alpha"] = Style.MusicAlpha.ToString(CultureInfo.InvariantCulture);
        ini["music_prev_alpha"] = Style.MusicPrevAlpha.ToString(CultureInfo.InvariantCulture);
        ini["music_title_alpha"] = Style.MusicTitleAlpha.ToString(CultureInfo.InvariantCulture);
        ini["speaker_mode"] = Style.SpeakerMode.ToString(CultureInfo.InvariantCulture);
        ini["speaker_mode_main"] = Style.SpeakerModeMain.ToString(CultureInfo.InvariantCulture);
        ini["speaker_mode_npc"] = Style.SpeakerModeNpc.ToString(CultureInfo.InvariantCulture);
        ini["npc_tag_on"] = Style.NpcTagOn ? "1" : "0";
        ini["npc_tag_style"] = Style.NpcTagStyle.ToString(CultureInfo.InvariantCulture);
        
        ini["police_extra_size"] = Style.PoliceExtraSize.ToString(CultureInfo.InvariantCulture);
        ini["police_extra_color"] = Style.ToHex(Style.PoliceExtraColor);
        ini["police_extra_side"] = Style.PoliceExtraSide;
        ini["police_extra_shift_x"] = Style.PoliceExtraShiftX.ToString(CultureInfo.InvariantCulture);
        ini["police_extra_shift_y"] = Style.PoliceExtraShiftY.ToString(CultureInfo.InvariantCulture);
        ini["sub_side"] = Style.SubSide;
        ini["sub_shift_x"] = Style.SubShiftX.ToString(CultureInfo.InvariantCulture);
        ini["sub_shift_y"] = Style.SubShiftY.ToString(CultureInfo.InvariantCulture);
        ini["npc_alpha"] = Style.NpcAlpha.ToString(CultureInfo.InvariantCulture);
        ini["npc_pos"] = Style.NpcPos;
        ini["npc_side"] = Style.NpcSide;
        ini["npc_shift_x"] = Style.NpcShiftX.ToString(CultureInfo.InvariantCulture);
        ini["npc_shift_y"] = Style.NpcShiftY.ToString(CultureInfo.InvariantCulture);
        ini["police_shift_x"] = Style.PoliceShiftX.ToString(CultureInfo.InvariantCulture);
        ini["police_shift_y"] = Style.PoliceShiftY.ToString(CultureInfo.InvariantCulture);
        // 布局模式里每条车道拖出来的位置和缩放
        var lkAll = new List<string>(Style.LayoutKeys);
        foreach (var kv in Style.Free) if (!lkAll.Contains(kv.Key)) lkAll.Add(kv.Key);
        foreach (var kv in Style.Zoom) if (!lkAll.Contains(kv.Key)) lkAll.Add(kv.Key);
        foreach (var lk in lkAll)
        {
            var fp = Style.FreeOf(lk);
            if (fp.HasValue)
                ini["free_" + lk] = fp.Value.X.ToString(CultureInfo.InvariantCulture) + "," + fp.Value.Y.ToString(CultureInfo.InvariantCulture);
            else ini.Remove("free_" + lk);
            int[] eg = Style.EdgeOf(lk);
            if (eg != null) ini["edge_" + lk] = eg[0] + "," + eg[1] + "," + eg[2] + (eg[3] > 0 ? "," + eg[3] : "");
            else ini.Remove("edge_" + lk);
            int zm = Style.ZoomOf(lk);
            if (zm != 100) ini["zoom_" + lk] = zm.ToString(CultureInfo.InvariantCulture);
            else ini.Remove("zoom_" + lk);
        }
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
        bool moreTest = false;
        bool enTest = false;
        bool capTest = false;
        string posTest = null;
        bool posOffTest = false;
        bool musicTest = false;
        bool policeTest = false;
        bool laneTest = false;
        bool pallTest = false;
        bool laneShortTest = false;
        bool expireTest = false;
        bool previewTest = false;
        bool musFlashTest = false;
        bool layoutTest = false;
        bool layCycle = false;
        foreach (var a in args)
        {
            if (a == "--console") hud = false;
            else if (a == "--hud") hud = true;
            else if (a == "--dump") { hud = true; dump = true; }
            else if (a == "--debug") Worker.DebugRaw = true;
            else if (a == "--demo") { hud = true; demo = true; Hud.Tint = true; }
            else if (a == "--settings") { hud = true; openSettingsOnStart = true; }
            else if (a == "--poladj") { hud = true; openSettingsOnStart = true; polAdjTest = true; }
            else if (a == "--moretest") { hud = true; openSettingsOnStart = true; moreTest = true; }
        else if (a == "--entest") { hud = true; openSettingsOnStart = true; enTest = true; }
        else if (a == "--captest") { hud = true; openSettingsOnStart = true; capTest = true; }
            else if (a == "--pospol") { hud = true; openSettingsOnStart = true; posTest = "police"; }
            else if (a == "--possub") { hud = true; openSettingsOnStart = true; posTest = "sub"; }
            else if (a == "--posmus") { hud = true; openSettingsOnStart = true; posTest = "music"; }
            else if (a == "--posboth") { hud = true; openSettingsOnStart = true; posTest = "both"; }
            else if (a == "--posoff") { hud = true; openSettingsOnStart = true; posTest = "sub"; posOffTest = true; }
            else if (a == "--musictest") { hud = true; musicTest = true; }
            else if (a == "--poltest") { hud = true; policeTest = true; }
            else if (a == "--lanetest") { hud = true; laneTest = true; }
            else if (a == "--laneshort") { hud = true; laneTest = true; laneShortTest = true; }
            else if (a == "--stacktest") { hud = true; laneTest = true; Hud.StackLog = true; }
            else if (a == "--expiretest") { hud = true; expireTest = true; Hud.StackLog = true; }
            else if (a == "--previewtest") { hud = true; previewTest = true; }
            else if (a == "--mustest") { hud = true; musicTest = true; musFlashTest = true; }
            else if (a == "--layouttest") { hud = true; laneTest = true; layoutTest = true; }
            else if (a == "--layonly") { hud = true; layoutTest = true; }   // 只进布局截图，不带 laneTest（laneTest 会强制打开警用额外条）
            else if (a == "--laycycle") { hud = true; layCycle = true; }   // 进布局再退出，验证样例条有没有残留
            else if (a == "--palltest") { hud = true; pallTest = true; }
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
        Style.EnSize = int.Parse(Get(ini, "en_size", "0"), CultureInfo.InvariantCulture);
        Style.EnPolicePlate = int.Parse(Get(ini, "en_police_plate_size", "0"), CultureInfo.InvariantCulture);
        Style.EnOutRadio = LoadF(ini, "en_out_radio", -1); Style.EnOutPlate = LoadF(ini, "en_out_plate", -1);
        Style.EnOutExtra = LoadF(ini, "en_out_extra", -1); Style.EnOutLane = LoadF(ini, "en_out_lane", -1);
        Style.EnOutMusic = LoadF(ini, "en_out_music", -1);
        Style.EnAlphaRadio = LoadI(ini, "en_alpha_radio", 100); Style.EnAlphaPlate = LoadI(ini, "en_alpha_plate", 100);
        Style.EnAlphaExtra = LoadI(ini, "en_alpha_extra", 100); Style.EnAlphaLane = LoadI(ini, "en_alpha_lane", 100);
        Style.EnAlphaMusic = LoadI(ini, "en_alpha_music", 100);
        Style.EnColorRadio = LoadC(ini, "en_color_radio"); Style.EnColorPlate = LoadC(ini, "en_color_plate");
        Style.EnColorExtra = LoadC(ini, "en_color_extra"); Style.EnColorLane = LoadC(ini, "en_color_lane");
        Style.EnColorMusic = LoadC(ini, "en_color_music");
        Style.EnPoliceExtra = int.Parse(Get(ini, "en_police_extra_size", "0"), CultureInfo.InvariantCulture);
        Style.EnLane = int.Parse(Get(ini, "en_lane_size", "0"), CultureInfo.InvariantCulture);
        Style.EnMusic = int.Parse(Get(ini, "en_music_size", "0"), CultureInfo.InvariantCulture);
        Style.MusicOn = Get(ini, "music", "on") != "off";
        Style.MusicOwnOnly = Get(ini, "music_own", "off") == "on";
        Style.MusicEn = Get(ini, "music_en", "on") != "off";
        Style.CaptionsOn = Get(ini, "subs", "on") != "off";
        Style.MusicSize = int.Parse(Get(ini, "music_size", "37"), CultureInfo.InvariantCulture);
        Style.MusicSide = Get(ini, "music_side", "right");
        Style.MusicEnScroll = Get(ini, "music_en_scroll", "on") != "off";
        Style.MusicFixedBox = Get(ini, "music_fixedbox", "on") != "off";
        try { Style.MusicBoxLines = int.Parse(Get(ini, "music_box_lines", "3"), CultureInfo.InvariantCulture); } catch { Style.MusicBoxLines = 3; }
        if (Style.MusicBoxLines < 1 || Style.MusicBoxLines > 3) Style.MusicBoxLines = 3;
        Style.MusicColor = Style.Parse(Get(ini, "music_color", "#00FF80"), Color.FromArgb(0, 255, 128));
        // 上下行/歌名颜色没配过就按本行色派生，保持和旧版观感一致
        Style.MusicPrevColor = Style.Parse(Get(ini, "music_prev_color", "#FFFFFF"), Color.FromArgb(255, 255, 255));
        Style.MusicTitleColor = Style.Parse(Get(ini, "music_title_color", "#FFFFFF"), Color.FromArgb(255, 255, 255));
        Style.MusicWidth = int.Parse(Get(ini, "music_width", "23"), CultureInfo.InvariantCulture);
        Style.MusicTop = int.Parse(Get(ini, "music_top", "48"), CultureInfo.InvariantCulture);
        try { Style.MusicGap = int.Parse(Get(ini, "music_gap", "0"), CultureInfo.InvariantCulture); } catch { Style.MusicGap = 0; }
        if (Style.MusicGap < -40) Style.MusicGap = -40;
        if (Style.MusicGap > 80) Style.MusicGap = 80;
        try { Style.MusicArc = int.Parse(Get(ini, "music_arc", "30"), CultureInfo.InvariantCulture); } catch { Style.MusicArc = 30; }
        if (Style.MusicArc < 0) Style.MusicArc = 0;
        if (Style.MusicArc > 100) Style.MusicArc = 100;
        Style.PoliceOn = Get(ini, "police", "on") != "off";
        Style.BrRadio = Get(ini, "br_radio", "on") != "off";
        Style.BrNpc = Get(ini, "br_npc", "on") != "off";
        Style.Downmix = true;   // 智能下混固定开启（选项已删）
        try { Style.PoliceSize = int.Parse(Get(ini, "police_size", "16"), CultureInfo.InvariantCulture); } catch { Style.PoliceSize = 16; }
        Style.PolicePos = Get(ini, "police_side", "left");
        if (Style.PolicePos != "left" && Style.PolicePos != "right" && Style.PolicePos != "center") Style.PolicePos = "left";
        Style.PoliceCardW = LoadI(ini, "police_card_w", 0);
        if (Style.PoliceCardW < 0) Style.PoliceCardW = 0; if (Style.PoliceCardW > 800) Style.PoliceCardW = 800;
        Style.PoliceCardAlign = Get(ini, "police_card_align", "left");
        if (Style.PoliceCardAlign != "left" && Style.PoliceCardAlign != "right" && Style.PoliceCardAlign != "center") Style.PoliceCardAlign = "left";
        Style.PoliceStatusOn = Get(ini, "police_status", "on") == "on";
        Style.PoliceCapOn = Get(ini, "police_cap", "on") == "on";
        Style.PoliceCapSplit = Get(ini, "cap_split", "off") == "on";
        Style.PoliceExtra = Get(ini, "police_extra", "off") == "on";
        Style.PoliceExtraStack = Get(ini, "police_extra_stack", "on") == "on";
        Style.MultiLane = true;   // 不再给开关，固定多路
        double esp; if (!double.TryParse(Get(ini, "engine_step", "0.25"), NumberStyles.Float, CultureInfo.InvariantCulture, out esp)) esp = 0.5;
        if (esp < 0.2) esp = 0.2; if (esp > 2.0) esp = 2.0;
        Style.EngineStep = esp;
        double espR; if (!double.TryParse(Get(ini, "engine_step_radio", "0.5"), NumberStyles.Float, CultureInfo.InvariantCulture, out espR)) espR = 0.5;
        if (espR < 0.2) espR = 0.2; if (espR > 2.0) espR = 2.0;
        // 电台不再单独固定 0.5 秒：跟用户选的那一档走（选 0.25 就是 0.25），
        // 老 ini 里的 engine_step_radio 只当兼容读取，读进来后直接对齐主档
        Style.EngineStepRadio = Style.EngineStep;
        Style.NpcGain = LoadI(ini, "npc_gain", 1);
        string npcLockCfg = Get(ini, "npc_lock_key", "Shift+F12");
        if (!string.IsNullOrEmpty(npcLockCfg)) Style.NpcLockKey = npcLockCfg;
        string focusCfg = Get(ini, "focus_key", "RButton");
        if (!string.IsNullOrEmpty(focusCfg)) Style.FocusKey = focusCfg;
        Style.FocusKeyCar = Get(ini, "focus_key_car", "");
        if (Style.NpcGain < 0) Style.NpcGain = 0;
        if (Style.NpcGain > 2) Style.NpcGain = 2;
        // 描边粗细：没配过就是 1px（跟老版本观感一致）
        Style.OutRadio = Style.ParsePx(Get(ini, "out_radio", "1"), 1f);
        Style.OutNpc = Style.ParsePx(Get(ini, "out_npc", "1"), 1f);
        Style.OutPolice = Style.ParsePx(Get(ini, "out_police", "1"), 1f);
        Style.OutMusic = Style.ParsePx(Get(ini, "out_music", "1"), 1f);
        Style.OutPoliceCap = Style.ParsePx(Get(ini, "out_police_cap", "1"), 1f);
        Style.PoliceCapScale = Math.Max(30, Math.Min(300, int.Parse(Get(ini, "cap_scale", "100"), CultureInfo.InvariantCulture)));
        Style.PoliceCapAlpha = Style.ClampAlpha(int.Parse(Get(ini, "cap_alpha", "100"), CultureInfo.InvariantCulture));
        Style.PoliceCapShiftX = Math.Max(-100, Math.Min(100, int.Parse(Get(ini, "cap_sx", "0"), CultureInfo.InvariantCulture)));
        Style.PoliceCapShiftY = Math.Max(-100, Math.Min(100, int.Parse(Get(ini, "cap_sy", "0"), CultureInfo.InvariantCulture)));
        Style.SubAlpha = Style.ClampAlpha(int.Parse(Get(ini, "sub_alpha", "100"), CultureInfo.InvariantCulture));
        Style.PoliceAlpha = Style.ClampAlpha(int.Parse(Get(ini, "police_alpha", "100"), CultureInfo.InvariantCulture));
        Style.PoliceExtraAlpha = Style.ClampAlpha(int.Parse(Get(ini, "police_extra_alpha", "100"), CultureInfo.InvariantCulture));
        Style.MusicAlpha = Style.ClampAlpha(int.Parse(Get(ini, "music_alpha", "100"), CultureInfo.InvariantCulture));
        Style.MusicPrevAlpha = Style.ClampAlpha(int.Parse(Get(ini, "music_prev_alpha", "100"), CultureInfo.InvariantCulture));
        Style.MusicTitleAlpha = Style.ClampAlpha(int.Parse(Get(ini, "music_title_alpha", "100"), CultureInfo.InvariantCulture));
        try { Style.SpeakerMode = Math.Max(0, Math.Min(2, int.Parse(Get(ini, "speaker_mode", "1"), CultureInfo.InvariantCulture))); } catch { Style.SpeakerMode = 1; }
        try { Style.SpeakerModeMain = Math.Max(1, Math.Min(2, int.Parse(Get(ini, "speaker_mode_main", "1"), CultureInfo.InvariantCulture))); } catch { Style.SpeakerModeMain = 1; }
        try { Style.SpeakerModeNpc = Math.Max(1, Math.Min(2, int.Parse(Get(ini, "speaker_mode_npc", "1"), CultureInfo.InvariantCulture))); } catch { Style.SpeakerModeNpc = 1; }
        Style.NpcTagOn = Get(ini, "npc_tag_on", "1") != "0";
        try { Style.NpcTagStyle = int.Parse(Get(ini, "npc_tag_style", "0"), CultureInfo.InvariantCulture) == 1 ? 1 : 0; } catch { Style.NpcTagStyle = 0; }
        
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
        Style.NpcAlpha = Style.ClampAlpha(int.Parse(Get(ini, "npc_alpha", "100"), CultureInfo.InvariantCulture));
        Style.NpcPos = Get(ini, "npc_pos", "bottom");
        Style.NpcSide = Get(ini, "npc_side", "center");
        try { Style.NpcShiftX = int.Parse(Get(ini, "npc_shift_x", "0"), CultureInfo.InvariantCulture); } catch { Style.NpcShiftX = 0; }
        try { Style.NpcShiftY = int.Parse(Get(ini, "npc_shift_y", "0"), CultureInfo.InvariantCulture); } catch { Style.NpcShiftY = 0; }
        try { Style.PoliceShiftY = int.Parse(Get(ini, "police_shift_y", "-30"), CultureInfo.InvariantCulture); } catch { Style.PoliceShiftY = 0; }
        // 布局模式记住的位置/缩放
        Style.Free.Clear();
        Style.Edge.Clear();
        Style.Zoom.Clear();
        var known = new List<string>(Style.LayoutKeys);
        foreach (var kv in ini)
        {
            string ik = kv.Key;
            string lk;
            if (ik.StartsWith("free_")) lk = ik.Substring(5);
            else if (ik.StartsWith("zoom_")) lk = ik.Substring(5);
            else if (ik.StartsWith("edge_")) lk = ik.Substring(5);
            else continue;
            if (!known.Contains(lk)) continue;
            if (ik.StartsWith("edge_"))
            {
                var ep = kv.Value.Split(',');
                int el, et, ew, eh = 0;
                if ((ep.Length == 3 || ep.Length == 4) &&
                    int.TryParse(ep[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out el) &&
                    int.TryParse(ep[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out et) &&
                    int.TryParse(ep[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ew))
                {
                    if (ep.Length == 4) int.TryParse(ep[3].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out eh);
                    Style.SetEdge(lk, el, et, ew, eh);
                }
            }
            else if (ik.StartsWith("free_"))
            {
                var pp = kv.Value.Split(',');
                int fx, fy;
                if (pp.Length == 2 &&
                    int.TryParse(pp[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out fx) &&
                    int.TryParse(pp[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out fy))
                    Style.SetFree(lk, fx, fy);
            }
            else
            {
                int zv;
                if (int.TryParse(kv.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out zv) && zv != 100)
                    Style.SetZoom(lk, zv);
            }
        }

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

        ResourcesFile = resources;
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
        Style.AutoScale = true;                     // 固定打开：按屏幕分辨率自动缩放，不再做开关
        Style.LauncherCmd = Get(ini, "launcher_cmd", "");
        Style.HookWanted = Get(ini, "hook_on", "off") == "on";
        // 启动器更新（larp 换版本）会整个覆盖 series-x.cmd，把挂钩行冲掉：勾过就自动补回去
        if (Style.HookWanted && !string.IsNullOrEmpty(Style.LauncherCmd) && File.Exists(Style.LauncherCmd)
            && !SettingsForm.HasHook(Style.LauncherCmd))
        {
            string herr = SettingsForm.WriteHook(Style.LauncherCmd);
            Hud.Log("hook: 启动器脚本被覆盖，已自动补回 " + Style.LauncherCmd + (herr == null ? "" : "（失败：" + herr + "）"));
        }
        string gameProcs = Get(ini, "game_process", "gta6,gtavi,gtav,larp,jaxe,cnf,foxhound,darner");
        string cleaned = Program.CleanProcList(gameProcs);
        if (cleaned != gameProcs)
        {
            gameProcs = cleaned;
            ini["game_process"] = cleaned;
            try { SaveIni(iniPath, ini); } catch { }
        }
        Style.GameProcess = gameProcs;
        Style.GameTitle = Get(ini, "game_title", "Grand Theft Auto,Vice");
        // 字幕贴哪块屏：auto 跟游戏主窗口走；fixed 记住位置（每条字幕钉在自己那块屏）
        Style.ScreenMode = Get(ini, "screen", "auto");
        {
            string sm0 = (Style.ScreenMode ?? "").Trim().ToLowerInvariant();
            if (sm0 != "auto" && sm0 != "fixed") Style.ScreenMode = "fixed";   // 老配置 primary/1/2/3 一律当「记住位置」
            foreach (var lk in Style.LayoutKeys)
            {
                int si;
                if (int.TryParse(Get(ini, "lsrc_" + lk, ""), out si) && si >= 0) Style.LaneScrIx[lk] = si;
            }
        }

        Console.OutputEncoding = new UTF8Encoding(false);
        Say("GtaSub " + Ver + " 启动");
        Say("  引擎 : " + python);
        try
        {
            // 引擎包里带 engine-build.txt 就报出版本：出问题时一眼能看出对方装的是新引擎还是 12-06 的老包。
            // 老包没有这个文件，这里不报错，只提示一句。
            string engRoot = string.IsNullOrEmpty(app) ? "" : Path.GetDirectoryName(app.TrimEnd(Path.DirectorySeparatorChar));
            string buildFile = engRoot.Length == 0 ? "" : Path.Combine(engRoot, "engine-build.txt");
            if (buildFile.Length > 0 && File.Exists(buildFile))
                Say("  构建 : " + File.ReadAllLines(buildFile)[0].Trim());
            else if (engRoot.Length > 0)
                Say("  构建 : 引擎包没有版本标识（12-06 老包），建议换成新版 GtaSub_Engine_1.5.9.zip");
        }
        catch { }
        if (useRes)
        {
            Say("  库   : " + resources + " (" + libSummary + ")");
            if (engineRes[0] != resources)
                Say("  清单 : " + engineRes[0] + "（按分支开关生成；官方 resources.json 没动）");
        }
        else Say("  库   : " + db + " (" + (new FileInfo(db).Length / 1048576) + " MB)");
        Say("  跟随 : " + (Style.AutoGame ? "字幕跟着游戏走（检测到 [" + gameProcs + "] 才显示，退出就收起），识别常驻不跟游戏" : "关，字幕一直显示，识别常驻不跟游戏"));
        Say("  分支 : 电台=" + (Style.BrRadio ? "开" : "关")
            + " 路人=" + (Style.BrNpc ? "开" : "关") + " 警用=" + (Style.PoliceOn ? "开" : "关")
            + " 歌词=" + (Style.MusicOn ? "开" : "关"));

        // 库不全：明确告诉缺哪个文件、补哪个包，而不是干等一首歌没字幕
        if (libProblems.Count > 0)
        {
            foreach (var s in libProblems) Say("  [缺] " + s);
            // 复制诊断用：别人报「库不全」时，这几行 + 缺件明细就够定位了
            string engDir = "";
            try { engDir = Path.GetDirectoryName(Path.GetDirectoryName(python)); } catch { }
            LibDiagCtx =
                "GtaSub " + Ver + "\r\n" +
                "引擎目录 : " + engDir + "\r\n" +
                "清单     : " + resources + "\r\n" +
                (engineRes[0] != resources ? "按分支生成 : " + engineRes[0] + "\r\n" : "") +
                "分支     : 电台=" + (Style.BrRadio ? "开" : "关") + " 路人=" + (Style.BrNpc ? "开" : "关")
                    + " 警用=" + (Style.PoliceOn ? "开" : "关") + " 歌词=" + (Style.MusicOn ? "开" : "关") + "\r\n" +
                "系统     : " + OsText() + "  "
                    + Screen.PrimaryScreen.Bounds.Width + "x" + Screen.PrimaryScreen.Bounds.Height;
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
            Say("  设备 : " + lp.DevName);
        Say("  多声道 : 本机按声道能量智能下混成单声道（固定开启，杜比/空间音效对策）");
            // 把所有活动输出设备列出来：出问题时把这几行发过来就能判断是不是抓错了设备
            try
            {
                var all = Loopback.ActiveDevices();
                for (int i = 0; i < all.Count; i++)
                    Say("         [" + (i + 1) + "] " + Loopback.DeviceName(all[i]));
            }
            catch { }

            var w = new Worker(python, app, db, cfg, captions, offsetMs, iniPath, useRes ? engineRes[0] : "");
            w.AudioChannels = lp.Channels;
            w.AudioMask = lp.ChannelMask;
            w.OnStatus += s => Say("[引擎] " + s);
            w.OnCaption += (src, tr, until, spk, kind, chans, voice) =>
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
                w.OnCaption += (src, tr, until, spk, kind, chans, voice) =>
                {
                    // 多路同时显示：引擎每一路都带着自己的 kind / 文本 / 到期时间，
                    // 这一支就按路分发——警用走牌匾，路人走独立车道，电台走主条，
                    // 歌词只走右侧面板。默认不开，开了才有第二第三条同时挂屏。
                    if (Style.MultiLane && chans != null && chans.Count > 0)
                    {
                        int shown = 0;
                        foreach (var c in chans)
                        {
                            string k = (c.Kind ?? "").Length > 0 ? c.Kind : c.Channel;
                            if (!Style.BranchOn(k)) continue;
                            long cu = c.Until > 0 ? c.Until : Worker.NowUs() + 6000000;
                            // 歌词有自己的面板（右边的歌词条），不进字幕车道
                            if (k == "music") continue;
                            if (k == "police")
                            {
                                if (polRef == null || !Style.PoliceOn) continue;
                                string pl = c.Speaker.Length > 0 ? c.Speaker : "警用电台";
                                string pg = Hud.PoliceSpeaker(c.Source, c.Speaker, c.SpeakerRole);
                                if (pg.Length > 0) pl = pg;
                                string cs = c.Source, ct = c.Trans;
                                try { polRef.BeginInvoke((Action)(() => polRef.ShowCaption(cs, ct, cu, pl))); } catch { }
                                if (xpolRef != null && Style.PoliceExtra)
                                    try { xpolRef.BeginInvoke((Action)(() => Hud.ShowExtra(cs, ct, cu, pl))); } catch { }
                                shown++;
                                continue;
                            }
                            string cl = (c.Speaker ?? "").Length > 0 ? c.Speaker : KindLabel(k);
                            string s2 = c.Source, t2 = c.Trans;
                            if (k == "npc")
                            {
                                var lane = Hud.LaneWanted("npc") ? (Hud.Lane("npc") ?? Hud.EnsureLane("npc", Style.SubSize, Style.SubPos)) : null;
                                if (lane != null)
                                {
                                    try
                                    {
                                        lane.BeginInvoke((Action)(() =>
                                        {
                                            var t = Hud.PickNpcLane(t2, s2, Style.SubSize, Style.SubPos) ?? lane;
                                            t.ShowCaption(s2, t2, cu, cl, c.Voice);
                                        }));
                                    }
                                    catch { }
                                    shown++;
                                    continue;
                                }
                            }
                            // 其余（电台 / 未知类型）走主字幕条；同一时刻只留最新一路
                            try { hudRef.BeginInvoke((Action)(() => hudRef.ShowCaption(s2, t2, cu, cl, c.Voice))); } catch { }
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
                            string pg = Hud.PoliceSpeaker(pol.Source, pol.Speaker, pol.SpeakerRole);
                            if (pg.Length > 0) pl = pg;
                            long pu = pol.Until > 0 ? pol.Until : Worker.NowUs() + 6000000;
                            if (polRef != null && Style.PoliceOn)
                            {
                                string ps = pol.Source, pt = pol.Trans;
                                try { polRef.BeginInvoke((Action)(() => polRef.ShowCaption(ps, pt, pu, pl))); } catch { }
                                // 额外那条普通字幕条：同一句再画一遍，跟牌匾同时存在
                                if (xpolRef != null && Style.PoliceExtra)
                                    try { xpolRef.BeginInvoke((Action)(() => Hud.ShowExtra(ps, pt, pu, pl))); } catch { }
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
                                try { xpolRef.BeginInvoke((Action)(() => Hud.ShowExtra(src, tr, until, pl2))); } catch { }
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
                    string vk = voice ?? "";
                    try { hudRef.BeginInvoke((Action)(() => hudRef.ShowCaption(src, tr, until, label, vk))); } catch { }
                };
            }
            // 歌词面板这时候还没建（在下面的 hud 初始化里），不能直接订阅；
            // 用一个短周期定时器等它建好再挂上，否则 music 事件永远没人接
            {
                var wr = w;
                System.Threading.Timer th2 = null;
                th2 = new System.Threading.Timer(delegate(object st)
                {
                    try
                    {
                        var mm3 = MusicHud.Current;
                        if (mm3 == null) return;
                        if (th2 != null) th2.Dispose();
                        wr.OnMusic += d =>
                        {
                            try { mm3.BeginInvoke((Action)(() => mm3.SetMusic(d))); } catch { }
                        };
                    }
                    catch { }
                }, null, 400, 400);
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
                // 静音看门狗：先看"采到数据但一直静音"（默认设备被切到没出声的 HDMI 最常见），
            // 8 秒以上没声音就去别的活动输出设备上逐个试听，谁有声音就切过去
            var watch = new Thread(() =>
            {
                var lp2 = lp;
                int silent = 0;
                int switches = 0;
                bool toldSpatial = false;
                while (true)
                {
                    Thread.Sleep(2000);
                    if (loop != lp2) return;
                    bool loud = Worker.NowUs() - lp2.LastLoudUs < 2500000;
                    if (loud) { silent = 0; continue; }
                    silent += 2;
                    if (silent == 6)
                        Say("[提示] 6 秒没采到声音：设备 " + lp2.DevName + "（" + lp2.FmtDesc + "），确认游戏在出声、默认输出没被切走");
                    // 设备电平表有动静、回环却是静的 → 音频是在回环取样点之后才做了空间化，
                    // 开杜比/Atmos 时最常见。这种情况改权重没有意义，只能提示用户关掉空间音效。
                    if (silent >= 6 && !toldSpatial)
                    {
                        float mp = lp2.MeterPeak();
                        if (mp > 0.01f)
                        {
                            toldSpatial = true;
                            Say("[采集] 设备在放音（电平 " + mp.ToString("F3") + "），但回环采到的是静音："
                                + "这台设备的空间音效 / 杜比增强会让回环抓不到声音。"
                                + "请到 声音设置 → 输出设备 → 空间音效 改成「关」，或换一个没有空间音效的输出设备。");
                            try
                            {
                                var c1 = Hud.Current;
                                if (c1 != null) c1.ShowCaption("", "空间音效（杜比/Atmos）会让识别抓不到声音：声音设置 → 空间音效 → 关", Worker.NowUs() + 8000000);
                            }
                            catch { }
                        }
                    }
                    if (silent >= 15 && switches < 2 && !lp2.SwitchBusy)
                    {
                        lp2.SwitchBusy = true;
                        try
                        {
                            string note, info2;
                            var pick = Loopback.FindLoudDevice(null, out note);
                            if (pick != null && lp2.SwitchTo(pick, out info2))
                            {
                                Say("[采集] 原设备一直没声音，已自动切到 " + lp2.DevName + "（" + lp2.FmtDesc + "）");
                                try
                                {
                                    var c0 = Hud.Current;
                                    if (c0 != null) c0.ShowCaption("", "已切到有声音的输出设备：" + lp2.DevName, Worker.NowUs() + 5000000);
                                }
                                catch { }
                                silent = 0;
                                switches++;
                            }
                            else
                            {
                                Say("[采集] 没找到其它在出声的设备（" + note + "），继续听当前的 " + lp2.DevName);
                                silent = 10;   // 别每 2 秒扫一遍
                            }
                        }
                        catch (Exception ex) { Say("[采集] 换设备失败：" + ex.Message); silent = 6; }
                        lp2.SwitchBusy = false;
                    }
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

        Hud.StopEngine = stopEngine;   // 托盘/设置里退出时先停引擎，别让 python 留在后台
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
                string stepLibs = WriteEngineStep(resources, Style.EngineStep, Style.EngineStepRadio);
                if (stepLibs.Length > 0) tell("识别步长 " + Style.EngineStep.ToString("0.##", CultureInfo.InvariantCulture) + " 秒已写入 " + stepLibs);
                string npcLib = WriteNpcSilence(resources, Style.NpcGain);
                if (npcLib.Length > 0) tell("路人识别强度已写入 " + npcLib);
                if (worker != null)
                {
                    stopEngine();
                    startEngine();
                    tell("分支与步长已应用，引擎已重启");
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
            xph.ExtraSlot = 0;
            while (Hud.ExtraLanes.Count < 1) Hud.ExtraLanes.Add(null);
            Hud.ExtraLanes[0] = xph;
            // 多路同时显示：路人/电话单独一条车道（默认不开，按 ini 决定建不建）
            if (Style.MultiLane) { Hud.EnsureLane("npc", fontSize, pos); }
            mh = new MusicHud();
            MusicHud.Current = mh;
            if (!Style.CaptionsOn) { try { h.SetVisible(false); ph.SetVisible(false); xph.SetVisible(false); } catch { } }
            if (!Style.PoliceOn) { try { ph.SetVisible(false); } catch { }
                try { xph.SetVisible(false); } catch { } }
            if (!Style.PoliceExtra) { try { xph.SetVisible(false); } catch { } }
            // 游戏不在时把 HUD 整块收起来（透明窗口不发光也不拦鼠标，但没必要留着）
            Action hideHud = () =>
            {
                Hud.UserHidden = true;
                try { if (h == null || !h.PreviewForce) h.SetVisible(false); } catch { }
                try { if (ph == null || !ph.PreviewForce) ph.SetVisible(false); } catch { }
                try { if (xph == null || !xph.PreviewForce) xph.SetVisible(false); } catch { }
                try { Hud.ApplyLanes(); } catch { }
                // 歌词跟 HUD 一起收；歌没了 SetMusic(null) 自己也会收
                try { if (mh != null) mh.PanelVisible = false; } catch { }
            };
            Action showHud = () =>
            {
                Hud.UserHidden = false;
                try { h.SetVisible(Style.CaptionsOn || h.PreviewForce); } catch { }
                try { ph.SetVisible(Style.CaptionsOn && (Style.PoliceOn || ph.PreviewForce)); } catch { }
                try { xph.SetVisible(Style.CaptionsOn && ((Style.PoliceOn && Style.PoliceExtra) || xph.PreviewForce)); } catch { }
                try { Hud.ApplyLanes(); } catch { }
                try { if (mh != null) mh.PanelVisible = Style.MusicOn && mh.HasSong; } catch { }
            };
            var settings = new SettingsForm();
            settings.VisibleChanged += (s2, e2) => { Hud.SettingsOpen = settings.Visible; Hud.SetCaptionsOnTop(!settings.Visible); };
            settings.FormClosed += (s2, e2) => { Hud.SettingsOpen = false; };
            Action showSettings = () =>
            {
                try
                {
                    Hud.Log("show settings (visible=" + settings.Visible + ")");
                    settings.SyncFromStyle();
                    if (!settings.Visible) settings.Show();
                    // 每次都重新居中，避免被 SW_RESTORE 挪到边上
                    var scr = Style.ScrBounds();
                    // 兜底：万一屏幕矩形还是异常（0x0），别把面板算到屏幕外
                    if (scr.Width <= 1 || scr.Height <= 1) scr = Screen.PrimaryScreen.Bounds;
                    settings.Location = new Point(scr.X + (scr.Width - settings.Width) / 2, scr.Y + (scr.Height - settings.Height) / 2);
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
                    if (moreTest) { var tM = new System.Windows.Forms.Timer { Interval = 400 }; tM.Tick += (s5, e5) => { tM.Stop(); try { settings.OpenMoreForTest(); } catch { } }; tM.Start(); }
                    if (enTest) { var tE = new System.Windows.Forms.Timer { Interval = 400 }; tE.Tick += (s5, e5) => { tE.Stop(); try { settings.OpenEnForTest(); } catch { } }; tE.Start(); }
                    if (capTest) { var tC = new System.Windows.Forms.Timer { Interval = 900 }; tC.Tick += (s5, e5) => { tC.Stop(); try { settings.OpenCapForTest(); } catch { } }; tC.Start(); }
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
                    // 多路显示中途打开：缺哪条车道就补哪条
                    if (Style.MultiLane)
                    {
                        if (Hud.Lane("npc") == null) Hud.EnsureLane("npc", fontSize, pos);
                    }
                    Hud.ApplyLanes();
                    if (mh != null) mh.ApplyStyle();
                    if (!Style.AutoGame) { try { showHud(); } catch { } }   // 切到常驻时把 HUD 放出来
                    SaveIni(iniPath, ini);
                }
                catch (Exception ex) { Say("设置应用失败: " + ex.Message); }
            };
            // 布局模式里拖完/缩完就落盘，下次启动照样生效
            Hud.LayoutSaved = () =>
            {
                try { SaveIni(iniPath, ini); } catch { }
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
                        Hud.ApplyLanes();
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
                Say("英文字幕（字幕+歌词）: " + (Style.MusicEn ? "开" : "关"));
            };
            Hud.ReloadNpcLockKey += () =>
            {
                try { h.RegisterNpcLock(); } catch { }
            };
            Hud.ToggleCaptions += () =>
            {
                Style.CaptionsOn = !Style.CaptionsOn;
                if (!Style.CaptionsOn) { try { Hud.ClearAllCaptions(); } catch { } }
                // 歌词面板也归 F7 管：屏上看得见的东西，一个开关就该全收掉
                try { if (mh != null) mh.PanelVisible = Style.CaptionsOn && Style.MusicOn; } catch { }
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
            // Shift+F6：只演示「多行叠字」——警用追加条 3 行 + 路人 2 行，直接一次铺开
            // 按一次开、再按一次才关；不自动消失
            Hud.PreviewAll += () =>
            {
                try
                {
                    // 演示同样要看得见：游戏不在也先把 HUD 放出来，关掉演示时再还原
                    if (!Hud.DemoActive) { Hud.DemoPrevHidden = Hud.UserHidden; Hud.UserHidden = false; }
                    if (Hud.DemoActive)                    // 已经在演示：这一下就是关
                    {
                        Hud.DemoActive = false;
                        Hud.UserHidden = Hud.DemoPrevHidden;   // 还原演示前的收起状态（游戏不在时回到「不显示」）
                        Hud.DemoUntilUs = 0;
                        Hud.DemoPush = true;
                        try
                        {
                            if (Hud.DemoTimer != null) { try { Hud.DemoTimer.Stop(); Hud.DemoTimer.Dispose(); } catch { } Hud.DemoTimer = null; }
                            // 连按几次 F6 会留下多个「逐句新增」定时器：以前只停最后那一个引用，
                            // 旧定时器还在往里喂样例，关掉演示后字和框照样往外冒。这里全停掉。
                            foreach (var t in Hud.DemoTimers) { try { t.Stop(); t.Dispose(); } catch { } }
                            Hud.DemoTimers.Clear();
                            if (ph != null) { try { ph.ClearDemoStatus(); ph.ReleaseStatusAlive(); } catch { } }
                            // 布局还开着：关演示不能把布局样例也撤了，否则只剩一排空框。把布局样例补回来。
                            // 不在布局里才做全清（lane_npc / lane_npc2 / lane_cap 也在内），避免残留。
                            if (Hud.LayoutEdit) { try { Hud.PreviewAdjust(true, true); } catch { } }
                            else Hud.ClearDemoAll();
                            if (mh != null) { try { Hud.StopMusicDemo(); Hud.MusicPreviewOn = false; mh.PanelVisible = Style.MusicOn && mh.realMusic != null && !Hud.UserHidden; mh.SetMusic(mh.realMusic); } catch { } }
                        }
                        finally { Hud.DemoPush = false; }
                        Hud.StopDemoFill();
                        Hud.Log("preview all: off");
                        return;
                    }
                    showHud();
                    Hud.DemoActive = true;
                    long until = Worker.NowUs() + 3600000000;   // 一小时后兜底失效，平时靠再按一次关
                    Hud.DemoUntilUs = until;

                    // 演示要把五路都放出来：电台主条、路人车道、警用副条、警情卡、歌词面板。
                    // 单独一条主条是必须的——「位置微调」里的「调主条」就是拿它当靶子，
                    // 少了它，调主条和调路人看着就是同一条在动。
                    Hud.DemoPush = true;   // 演示期间主条默认吞真实字幕，这里必须放行，否则样例压根不显示
                    try { h.PreviewForce = true; h.ShowCaption("Attention all units, this is the demo radio broadcast.", "各单位注意，这里是电台主条演示，这条是给「调主条」用的样例。", until, "电台"); h.SetVisible(true); }
                    catch { }
                    finally { Hud.DemoPush = false; }
                    try
                    {
                        if (ph != null)
                        {
                            ph.PreviewForce = true;
                            ph.EnterDemoStatus();       // 只在开场喂一次假状态，之后由 StartDemoFill 一步步往上加
                            ph.SetVisible(true);
                            Hud.StartDemoFill();
                        }
                    }
                    catch { }
                    try
                    {
                        if (mh != null)
                        {
                            Hud.MusicPreviewOn = true;
                            mh.PanelVisible = true;
                            mh.SetMusic(Program.DemoMusic(1), true);   // preview：不写真实快照，也不被「只显自己放的歌」挡掉
                            mh.ApplyStyle();
                            Hud.StartMusicDemo();                      // 演示里也要换句，才看得到滚动
                        }
                    }
                    catch { }

                    // 像正常使用那样一句一句进来：每来一句就多一条，警用满三行后挤掉最老
                    string[] pZh = new string[]
                    {
                        "各单位注意，嫌疑人正往海滩方向，收紧包围圈。",
                        "正在派出战术单位前往你处。",
                        "所有单位请通过无线电报到。",
                        "嫌犯已下车，步行向海滩方向逃窜。"
                    };
                    string[] nZh = new string[]
                    {
                        "老兄，这城市一天比一天离谱。你看见那家伙了吗？",
                        "不好意思，我认错人了，你继续。",
                        "快看，那边好像出事了。"
                    };
                    string[] nEn = new string[]
                    {
                        "Man, this city gets weirder every day. Did you see that guy?",
                        "Sorry, my mistake. Carry on.",
                        "Hey, looks like something happened over there."
                    };
                    // 卡片自己那块字幕板也要喂样例，否则演示里「显示卡片下方的字幕」勾/不勾看不出区别
                    string[] pEn = new string[]
                    {
                        "All units, suspect heading for the beach. Tighten the perimeter.",
                        "Dispatching tactical units to your location.",
                        "All units, check in over the radio.",
                        "Suspect is out of the vehicle, fleeing on foot toward the beach."
                    };
                    Action<string> pushP = (zh) => Hud.ShowExtra("", zh, until, "调度中心");
                    Action<string, string> pushN = (zh, en) =>
                    {
                        var l = Hud.PickNpcLane(zh, en, Style.SubSize, Style.SubPos);
                        if (l == null) return;
                        l.SetVisible(true);
                        l.ShowCaption(en, zh, until, "路人");
                        l.ApplyStyle();
                    };
                    int step = 0;
                    Action stepOnce = () =>
                    {
                        if (step < pZh.Length) pushP(pZh[step]);
                        if (step < pZh.Length && ph != null)
                        {
                            // 卡片下的字幕板跟引擎真实下发一样逐句换：中文 + 英文原句
                            ph.ShowCaption(step < pEn.Length ? pEn[step] : "", pZh[step], until, "调度中心");
                        }
                        if (step < nZh.Length) pushN(nZh[step], nEn[step]);
                        step++;
                        try { Hud.TickExtras(); } catch { }
                    };

                    // 第一句立刻出，之后每 1200ms 再来一句，能看清是「新增一条」而不是换字
                    Hud.DemoPush = true;
                    try { stepOnce(); } finally { Hud.DemoPush = false; }
                    var tp = new System.Windows.Forms.Timer { Interval = 1200 };
                    tp.Tick += (s3, e3) =>
                    {
                        try
                        {
                            if (!Hud.DemoActive) { tp.Stop(); tp.Dispose(); return; }
                            Hud.DemoPush = true;
                            try
                            {
                                if (step <= pZh.Length) stepOnce();
                                else { try { Hud.TickExtras(); } catch { } }   // 全出完后只维持，不再重推
                            }
                            finally { Hud.DemoPush = false; }
                        }
                        catch { }
                    };
                    tp.Start();
                    Hud.DemoTimer = tp;
                    Hud.DemoTimers.Add(tp);
                    Hud.Log("preview all: on (逐句新增)");
                }
                catch (Exception ex) { Hud.Log("preview all failed: " + ex.Message); }
            };
            var timer = new System.Windows.Forms.Timer { Interval = 100 };
            timer.Tick += (s, e) =>
            {
                // 布局里正拖着条：先别跑周期刷新。这几下每 100ms 会把几条 4K 位图整块重建，
                // 手被带得一顿一顿，歌词的滚动定时器也跟着排不上队。松手当帧会补一次全量重画。
                if (Hud.LayoutEdit && System.Windows.Forms.Control.MouseButtons != MouseButtons.None)
                {
                    // 字幕条先不刷（位置归手管），歌词该滚还得滚
                    if (mh != null) { try { mh.Tick(); } catch { } }
                    return;
                }
                h.Tick(); if (ph != null) ph.Tick(); if (xph != null) xph.Tick(); Hud.TickLanes(); Hud.TickExtras(); Hud.DiagStuck(); Hud.SweepStale();
            };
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
            if (musFlashTest && mh != null)
            {
                // 自测「自定义位置下点左/右按钮会不会闪回」：反复 ApplyStyle（等同改设置），
                // 外面按 30ms 采窗口矩形，正常应该只有 1 个坐标
                var tf = new System.Windows.Forms.Timer { Interval = 700 };
                int n = 0;
                tf.Tick += (s5, e5) =>
                {
                    if (++n > 8) { tf.Stop(); tf.Dispose(); Hud.Log("[musflash] done"); return; }
                    mh.ApplyStyle();
                    Hud.Log("[musflash] apply# " + n + " win=" + mh.Left + "," + mh.Top + " " + mh.Width + "x" + mh.Height);
                };
                tf.Start();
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
                // --musicticker：喂一句超长英文，验证「不折行、横向滚动」
                if (Array.IndexOf(args, "--musicticker") >= 0)
                {
                    long tk = Worker.NowUs();
                    json = "{\"event\":\"music\",\"music\":{\"title\":\"Ticker Test\",\"artist\":\"GtaSub\","
                        + "\"audio_id\":\"ticker\",\"instrumental\":false,\"current_index\":7,"
                        + "\"position_seconds\":0.5,\"playout_us\":" + tk + ",\"valid_until_us\":" + until + ","
                        + "\"cues\":[{\"index\":7,\"start_seconds\":0.0,\"end_seconds\":6.0,"
                        + "\"original\":\"Every single chain you break tonight becomes a part of who you are and where you go from here\","
                        + "\"translation\":\"你今晚挣断的每一道锁链，都会成为你的一部分\"}]}}";
                }
                // --musicwrap：上句 / 本句都是长中文（都会折成两行），用来看多行时的排版
                if (Array.IndexOf(args, "--musicwrap") >= 0)
                {
                    long wk = Worker.NowUs();
                    json = "{\"event\":\"music\",\"music\":{\"title\":\"Wrap Layout Test\",\"artist\":\"GtaSub\","
                        + "\"audio_id\":\"wrap\",\"instrumental\":false,\"current_index\":11,"
                        + "\"position_seconds\":0.6,\"playout_us\":" + wk + ",\"valid_until_us\":" + until + ","
                        + "\"cues\":[{\"index\":10,\"start_seconds\":0.0,\"end_seconds\":5.0,"
                        + "\"original\":\"If you love somebody, you have to learn to let them fly away\","
                        + "\"translation\":\"若你爱一个人就要学会放手让他飞向远方\"},"
                        + "{\"index\":11,\"start_seconds\":5.0,\"end_seconds\":12.0,"
                        + "\"original\":\"Because love is not about locking someone inside your own little world\","
                        + "\"translation\":\"因为爱不是把对方锁在自己的世界里不让他出去\"},"
                        + "{\"index\":12,\"start_seconds\":12.0,\"end_seconds\":20.0,"
                        + "\"original\":\"One day you will understand what these words really mean\","
                        + "\"translation\":\"总有一天你会明白这句话真正的意思\"}]}}";
                }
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
            if (Array.IndexOf(args, "--layoutmusic") >= 0)
            {
                // 自测：先有真歌 → 进自由布局 → 退出，看歌词面板还回不回来
                var mh2 = MusicHud.Current;
                mh2.PanelVisible = true;
                mh2.SetMusic(Program.DemoMusic(2));
                Hud.Log("[测试] 布局前 hasSong=" + mh2.HasSong + " title=" + mh2.TitleOf);
                Hud.ToggleLayout();
                Hud.Log("[测试] 布局中 hasSong=" + mh2.HasSong + " title=" + mh2.TitleOf);
                Hud.ToggleLayout();
                Hud.Log("[测试] 退出后 hasSong=" + mh2.HasSong + " title=" + mh2.TitleOf + " panel=" + mh2.PanelVisible);
                DumpMusicSoon(mh2);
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

            if (Array.IndexOf(args, "--polpreviewcycle") >= 0)
            {
                // 自测：真卡在 → 开警用预览（续命）→ 关预览（应把计时还回去）
                int step = 0;
                var t = new System.Windows.Forms.Timer { Interval = 1200 };
                t.Tick += (s, e) =>
                {
                    step++;
                    try
                    {
                        if (step == 1)
                        {
                            var st2 = new Dictionary<string, object>();
                            st2["wantedStyle"] = new Dictionary<string, object> { { "state", "pursuit" } };
                            st2["visual"] = new Dictionary<string, object> { { "state", "visual" } };
                            st2["suspects"] = new Dictionary<string, object> { { "label", "2 名嫌犯" } };
                            Hud.PoliceHud.SetStatusForTest(st2);
                            Hud.Log("[测试] 已有真卡");
                        }
                        else if (step == 4)
                        {
                            Hud.PreviewAdjust(false, true);
                            Hud.Log("[测试] 预览打开（真卡续命中）");
                        }
                        else if (step == 8)
                        {
                            Hud.PreviewAdjust(false, false);
                            Hud.Log("[测试] 预览关闭");
                        }
                        else if (step == 9)
                        {
                            t.Stop();
                            Application.Exit();
                        }
                    }
                    catch (Exception ex) { Hud.Log("[测试] 出错 " + ex.Message); }
                };
                t.Start();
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
                if (Array.IndexOf(args, "--polsparse") >= 0)
                {
                    // 信息很少的卡：只有「追捕」头 + 没有位置/载具/嫌犯/支援
                    var sp = new Dictionary<string, object>();
                    sp["wantedStyle"] = new Dictionary<string, object> { { "state", "pursuit" } };
                    sp["visual"] = new Dictionary<string, object> { { "state", "visual" } };
                    sp["suspects"] = new Dictionary<string, object> { { "label", "2 名嫌犯" } };
                    sp["appearance"] = new Dictionary<string, object> { { "description", "男性 · 中等身材" } };
                    ph.SetStatusForTest(sp);
                }
                else ph.EnterDemoStatus();
                Hud.DumpNextPolice = true;
                ph.ShowCaption("Suspect vehicle heading north on Bayside Avenue. All nearby units set up a roadblock!",
                               "各单位注意，嫌疑车辆正沿滨海大道向北逃窜，请就近单位设卡拦截！",
                               Worker.NowUs() + 60000000, "调度中心");
            }

            if (laneTest && laneShortTest)
            {
                // 只挂路人这一条，专看「极短中文 + 超长英文」怎么排。
                // 用定时器反复补一次字幕：启动瞬间 HUD 可能还没上屏，靠重发保证能落 dump。
                var lShort = Hud.Lane("npc") ?? Hud.EnsureLane("npc", fontSize, pos);
                int tickShort = 0;
                var tShort = new System.Windows.Forms.Timer { Interval = 1500 };
                tShort.Tick += (s7, e7) =>
                {
                    try
                    {
                        tickShort++;
                        string padTail = new string(' ', tickShort % 2);
                        Hud.DumpLaneName = "npc";
                        Hud.DumpNextLane = true;
                        lShort.SetVisible(true);
                        string envEn = Environment.GetEnvironmentVariable("GTS_LANE_EN");
                        string envZh = Environment.GetEnvironmentVariable("GTS_LANE_ZH");
                        lShort.ShowCaption((envEn ?? "Oh man, this city gets weirder every single day. Did you even see what that guy just did back there?") + padTail,
                                           envZh ?? "哦。", Worker.NowUs() + 30000000, "路人");
                        lShort.ApplyStyle();
                        h.ShowCaption("Hey, what's up Vice City? This is Omar Apollo, and you're tuned in to Worldwide FM.",
                                      "嘿，罪恶城，都好吗？", Worker.NowUs() + 30000000, "电台");
                        tShort.Stop();
                    }
                    catch { }
                };
                tShort.Start();
            }
            else if (laneTest)
            {
                // 多路车道自测：主条放电台，另一条放路人，两条同时挂屏看堆叠
                var laneT = Hud.Lane("npc") ?? Hud.EnsureLane("npc", fontSize, pos);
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
                // 先把主条/车道 dump 的重复下发做掉（带尾空格的同一句会被当成新句，
                // 若放在叠字自测之后，会把刚换上屏的第三句又顶回老句，干扰观察）
                Hud.DumpNextLane = true;
                laneT.ShowCaption("Man, this city gets weirder every day. Did you see that guy? ",
                                  "老兄，这城市一天比一天离谱。你看见那家伙了吗？",
                                  Worker.NowUs() + 60000000, "路人");
                Hud.DumpNext = true;
                h.ShowCaption("Hey, what's up Vice City? This is Omar Apollo, and you're tuned in to Worldwide FM. ",
                              "嘿，罪恶城，都好吗？我是 Omar Apollo，你正在收听全球FM。",
                              Worker.NowUs() + 60000000, "电台");
                // 路人叠字自测：第二句紧跟着来，应该另起一条叠在上面（同屏最多两条）
                {
                    var l2 = Hud.PickNpcLane("不好意思，我认错人了，你继续。", "Sorry, my mistake. Carry on.", fontSize, pos);
                    l2.SetVisible(true);
                    l2.ShowCaption("Sorry, my mistake. Carry on.", "不好意思，我认错人了，你继续。", Worker.NowUs() + 60000000, "路人");
                    l2.ApplyStyle();
                }
                // 第三句：应该挤掉先上屏的那条（最老那句），屏上仍然只有两行路人
                {
                    var l3 = Hud.PickNpcLane("快看，那边好像出事了。", "Hey, looks like something happened over there.", fontSize, pos);
                    l3.SetVisible(true);
                    l3.ShowCaption("Hey, looks like something happened over there.", "快看，那边好像出事了。", Worker.NowUs() + 60000000, "路人");
                    l3.ApplyStyle();
                }
                // 警用牌匾挂上；警用电台的话走自己那条车道（不再叠普通条，免得两条重字）
                // 警用牌匾挂上；警用电台的话改走「警情旁边那条普通字幕条」，叠字自测也在那条上做
                Style.PoliceExtra = true;
                ph.ShowCaption("Suspect vehicle heading north on Bayside Avenue. All nearby units set up a roadblock.",
                               "各单位注意，嫌疑车辆正沿滨海大道向北逃窜，请就近单位设卡拦截。",
                               Worker.NowUs() + 60000000, "调度中心");
                ph.ApplyStyle();
                // 叠字自测：三句警用先后落到额外普通字幕条上，应该一条条往上叠（最多 3 行）
                Hud.ShowExtra("", "所有单位注意，嫌疑人正往海滩方向，收紧包围圈。",
                              Worker.NowUs() + 60000000, "调度中心");
                Hud.ShowExtra("", "正在派出战术单位前往你处。",
                              Worker.NowUs() + 60000000, "调度中心");
                Hud.ShowExtra("", "所有单位请通过无线电报到。",
                              Worker.NowUs() + 60000000, "调度中心");
            }

            if (expireTest)
            {
                // 离场自测：三句先后上屏，A 最早到期。A 离场时不许挪位去压 B/C
                Style.CaptionsOn = true; Style.PoliceOn = true; Style.PoliceExtra = true;
                string[] exZh = { "自测A：这句最先到期，离场时不许挪位。", "自测B：第二句，A 走了我要往上收一格。", "自测C：第三句，最新的一句在最下面。", "自测D：第四句，三条满了应该挤掉最老那句。" };
                long[] exLife = { 12000000L, 18000000L, 24000000L, 30000000L };
                int exStep = 0;
                var exT = new System.Windows.Forms.Timer { Interval = 1500 };
                exT.Tick += (s2, e2) =>
                {
                    try
                    {
                        if (exStep >= exZh.Length) { exT.Stop(); exT.Dispose(); return; }
                        Hud.ShowExtra("", exZh[exStep], Worker.NowUs() + exLife[exStep], "调度中心");
                        Hud.Log("expiretest push " + exStep);
                        exStep++;
                    }
                    catch { }
                };
                exT.Start();
            }

            bool demoMode = demo || policeTest || laneTest || previewTest;
            if (layoutTest)
            {
                var lt = new System.Windows.Forms.Timer { Interval = 2500 };
                lt.Tick += (s2, e2) =>
                {
                    lt.Stop(); lt.Dispose();
                    try { Hud.ToggleLayout(); Hud.Log("layouttest toggled"); } catch (Exception ex) { Hud.Log("layouttest toggle failed " + ex.Message); }
                    var shot = new System.Windows.Forms.Timer { Interval = 1800 };
                    shot.Tick += (s3, e3) =>
                    {
                        shot.Stop(); shot.Dispose();
                        try
                        {
                            var b = Style.ScrBounds();
                            using (var bmp = new Bitmap(b.Width, b.Height))
                            {
                                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(b.Location, Point.Empty, b.Size);
                                bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "layout-test.png"), System.Drawing.Imaging.ImageFormat.Png);
                            }
                            Hud.Log("layouttest shot saved");
                        }
                        catch (Exception ex) { Hud.Log("layouttest shot failed " + ex.Message); }
                    };
                    shot.Start();
                };
                lt.Start();
            }
            if (layCycle)
            {
                var c1 = new System.Windows.Forms.Timer { Interval = 2500 };
                c1.Tick += (s8, e8) =>
                {
                    c1.Stop(); c1.Dispose();
                    try { Hud.ToggleLayout(); Hud.Log("laycycle in"); } catch (Exception ex8) { Hud.Log("laycycle in fail " + ex8.Message); }
                    var c2 = new System.Windows.Forms.Timer { Interval = 4000 };
                    c2.Tick += (s9, e9) =>
                    {
                        c2.Stop(); c2.Dispose();
                        try { Hud.ToggleLayout(); Hud.Log("laycycle out"); } catch (Exception ex9) { Hud.Log("laycycle out fail " + ex9.Message); }
                        int pass = 0;
                        var c3 = new System.Windows.Forms.Timer { Interval = 2000 };
                        c3.Tick += (s10, e10) =>
                        {
                            pass++;
                            try
                            {
                                var bb = Style.ScrBounds();
                                using (var bmp2 = new Bitmap(bb.Width, bb.Height))
                                {
                                    using (var g2 = Graphics.FromImage(bmp2)) g2.CopyFromScreen(bb.Location, Point.Empty, bb.Size);
                                    bmp2.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "laycycle-" + pass + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                                }
                                Hud.Log("laycycle shot " + pass);
                            }
                            catch (Exception ex10) { Hud.Log("laycycle shot fail " + ex10.Message); }
                            if (pass >= 2) { c3.Stop(); c3.Dispose(); }
                        };
                        c3.Start();
                    };
                    c2.Start();
                };
                c1.Start();
            }
            if (pallTest)
            {
                var pt = new System.Windows.Forms.Timer { Interval = 2500 };
                pt.Tick += (s6, e6) =>
                {
                    pt.Stop(); pt.Dispose();
                    try { Hud.FirePreviewAll(); Hud.Log("palltest fired"); } catch (Exception ex6) { Hud.Log("palltest fail " + ex6.Message); }
                    var ps = new System.Windows.Forms.Timer { Interval = 3500 };
                    ps.Tick += (s7, e7) =>
                    {
                        ps.Stop(); ps.Dispose();
                        try
                        {
                            var b3 = Style.ScrBounds();
                            using (var b4 = new Bitmap(b3.Width, b3.Height))
                            {
                                using (var g4 = Graphics.FromImage(b4)) g4.CopyFromScreen(b3.Location, Point.Empty, b3.Size);
                                b4.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pall-test.png"), System.Drawing.Imaging.ImageFormat.Png);
                            }
                            Hud.Log("palltest shot saved");
                        }
                        catch (Exception ex7) { Hud.Log("palltest shot fail " + ex7.Message); }
                    };
                    ps.Start();
                };
                pt.Start();
            }            bool seenGame = false;
            int absentSec = 0;
            long lastTryUs = 0;
            bool failHinted = false;

            var watch = new System.Windows.Forms.Timer { Interval = 2000 };
            bool hudUp = false;
            watch.Tick += (s, e) =>
            {
                if (demoMode)
                {
                    if (worker == null && !policeTest && !laneTest && !previewTest) startEngine();   // poltest 只画样例，不起引擎
                    return;
                }

                // 采集的是整台电脑的扬声器回环，跟游戏进程无关：
                // 引擎一律常驻跑，要不要认游戏只决定「字幕窗亮不亮」
                bool running = GameRunning(gameProcs);
                if (running) { seenGame = true; absentSec = 0; }
                else if (seenGame) absentSec += 2;

                if (worker == null)
                {
                    // 启动失败（比如引擎路径不对）别每 2 秒重试，等 15 秒再来
                    if (Worker.NowUs() - lastTryUs >= 15000000L)
                    {
                        lastTryUs = Worker.NowUs();
                        Hud.Log("start engine (always on)");
                        startEngine();
                        if (worker == null && !failHinted)
                        {
                            failHinted = true;
                            try { h.ShowCaption("", "GtaSub · 采集或引擎启动失败，请检查设置里的路径", Worker.NowUs() + 8000000); } catch { }
                        }
                    }
                }

                if (!Style.AutoGame)
                {
                    if (!hudUp) { try { showHud(); } catch { } hudUp = true; }
                    return;
                }

                if (running && !hudUp)
                {
                    showHud(); hudUp = true;
                    try { h.ShowCaption("", "GtaSub · 已连接游戏音频，等待电台信号", Worker.NowUs() + 5000000); } catch { }
                }
                else if (!running && seenGame && absentSec >= 6 && hudUp)
                {
                    Hud.Log("game gone -> hide hud (engine keeps running)");
                    try { h.ShowCaption("", "", 0); } catch { }
                    try { mh.SetMusic(null); } catch { }
                    hideHud(); hudUp = false;
                }

                if (!running && seenGame && absentSec >= 10 && Style.ExitWithGame)
                {
                    Say("游戏已退出，GtaSub 随之退出");
                    watch.Stop();
                    Application.Exit();
                }
            };

            // 启动时先把引擎拉起来：不管有没有开游戏，都在听电脑的声音
            bool gameUp = GameRunning(gameProcs);
            if (gameUp) seenGame = true;
            startEngine();
            if (!demoMode && (gameUp || !Style.AutoGame))
            {
                showHud(); hudUp = true;
                if (gameUp) h.ShowCaption("", "GtaSub · 等待电台信号", Worker.NowUs() + 4000000);
            }
            else
            {
                Hud.Log("engine on, hud hidden until game detected: " + gameProcs);
                hideHud();
            }
            watch.Start();

            // 顶层守护：把「此刻有内容」的那几条每 900ms 重新顶一次 z-order。
            // 只动 z-order，不重画也不挪位置；游戏周期性抢回 TopMost 后能自己浮上来。
            var topo = new System.Windows.Forms.Timer { Interval = 900 };
            topo.Tick += (s6, e6) => { try { Hud.ReassertTop(false); } catch { } };
            topo.Start();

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

    // 系统版本：没带 manifest 的 exe 用 Environment.OSVersion 会报成 6.2（Win8），改读注册表
    static string OsText()
    {
        try
        {
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                if (k != null)
                {
                    string pn = Convert.ToString(k.GetValue("ProductName", ""), CultureInfo.InvariantCulture);
                    string dv = Convert.ToString(k.GetValue("DisplayVersion", ""), CultureInfo.InvariantCulture);
                    string bt = Convert.ToString(k.GetValue("CurrentBuildNumber", ""), CultureInfo.InvariantCulture);
                    string s = (pn + " " + dv).Trim();
                    if (bt.Length > 0) s += " build " + bt;
                    if (s.Length > 0) return s;
                }
            }
        }
        catch { }
        return Environment.OSVersion.VersionString;
    }

    // 缺库诊断：对话框里只显示前 3 个缺件，复制诊断时给全，并带上每个缺件旁边的目录现状
    static string LibRoot = "";       // 清单所在目录（GameSub 根），「打开引擎目录」用
    static string LibDiagCtx = "";    // 版本 / 引擎路径 / 清单 / 分支，启动时填
    static string LibDiagBody = "";   // 每个库缺哪些文件 + 目录现状
    static bool LibResetOnly = false; // 缺的全是 reset-audio.sqlite（要四库增量，不是库包）

    // 一个缺件旁边到底有什么：目录在不在、有没有同名前缀文件、是不是多套了一层文件夹
    static string DiagNeighbour(string root, string rel)
    {
        try
        {
            string full = Path.Combine(root, rel.Replace('/', '\\'));
            string dir = Path.GetDirectoryName(full);
            if (string.IsNullOrEmpty(dir)) return "";
            if (!Directory.Exists(dir)) return "→ 目录不存在";
            string stem = Path.GetFileNameWithoutExtension(full);
            string head = stem.Length > 6 ? stem.Substring(0, 6) : stem;
            var hits = new List<string>();
            foreach (var f in Directory.GetFiles(dir))
            {
                string n = Path.GetFileName(f);
                if (head.Length == 0 || n.IndexOf(head, StringComparison.OrdinalIgnoreCase) < 0) continue;
                long len = 0;
                try { len = new FileInfo(f).Length; } catch { }
                hits.Add(n + " " + (len / 1024) + "KB");
                if (hits.Count >= 3) break;
            }
            string dn = Path.GetFileName(dir);
            string extra = Directory.Exists(Path.Combine(dir, dn)) ? "（疑似多套一层：" + dn + "\\" + dn + "）" : "";
            if (hits.Count == 0) return "→ 目录在，没有同名前缀文件" + extra;
            return "→ 目录里现有 " + string.Join(", ", hits.ToArray()) + extra;
        }
        catch (Exception ex) { return "→ " + ex.Message; }
    }

    // 检查 resources.json 里启用的库，文件是否齐；返回问题列表，summary 给日志用
    static List<string> CheckLibraries(string resJson, out string summary)
    {
        var problems = new List<string>();
        var diagParts = new List<string>();
        int missAll = 0, missReset = 0;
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
            LibRoot = root;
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
                    sb.Append("  ").Append(id).Append(" 库缺 ").Append(miss.Count).Append(" 个文件\r\n");
                    // reset-audio.sqlite 不是官方库包里的东西，是 2026.12.7 的 v2.1 四库增量带进来的，别让人去下库包
                    bool resetAudio = false, otherFile = false;
                    foreach (var m in miss)
                    {
                        missAll++;
                        if (m.EndsWith("reset-audio.sqlite", StringComparison.OrdinalIgnoreCase)) { resetAudio = true; missReset++; }
                        else otherFile = true;
                    }
                    if (pk != null && otherFile)
                    {
                        sb.Append("    要补 ").Append(pk).Append(" 这个库包\r\n");
                        sb.Append("    增量包只加新内容、不更新数据库，缺的这个文件得用库包补\r\n");
                    }
                    if (resetAudio)
                    {
                        sb.Append("    reset-audio.sqlite 来自 2026.12.7 的 v2.1 四库增量\r\n");
                        sb.Append("    警察库包里没有它，下库包补不到\r\n");
                    }
                    int cnt = Math.Min(3, miss.Count);
                    for (int i = 0; i < cnt; i++) sb.Append("    · ").Append(miss[i]).Append("\r\n");
                    if (miss.Count > 3) sb.Append("    · 等共 ").Append(miss.Count).Append(" 个\r\n");
                    problems.Add(sb.ToString().TrimEnd('\r', '\n'));

                    // 诊断明细：不截断，每条后面跟一句旁边目录的现状
                    var dg = new StringBuilder();
                    dg.Append("[").Append(id).Append("] 缺 ").Append(miss.Count).Append(" 个");
                    if (pk != null) dg.Append("；要补 ").Append(pk).Append("-*.zip");
                    dg.Append("\r\n");
                    foreach (var m in miss) dg.Append("    ").Append(m).Append("  ").Append(DiagNeighbour(root, m)).Append("\r\n");
                    diagParts.Add(dg.ToString());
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
        LibDiagBody = string.Join("", diagParts.ToArray());
        LibResetOnly = missAll > 0 && missReset == missAll;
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
        foreach (var raw in (list ?? Style.GameProcess ?? "").Split(','))
        {
            var t = raw.Trim();
            if (t.Length > 0) names.Add(t);
        }
        var titles = new List<string>();
        foreach (var raw in (Style.GameTitle ?? "").Split(','))
        {
            var t = raw.Trim();
            if (t.Length > 0) titles.Add(t);
        }
        if (names.Count == 0 && titles.Count == 0) return false;
        Process[] all;
        try { all = Process.GetProcesses(); } catch { return false; }
        // 名单放宽以后最容易误伤的就是自己（进程名里也带 gta），先把自己排掉
        int selfId = Process.GetCurrentProcess().Id;
        // 还有自己这套目录下的常驻进程：引擎的 python 一直开着，GtaSub 要是装在
        // D:\Games\GTA6\GtaSub 这种路径里，它的路径天然含 gta6，会被下面「按目录匹配」
        // 当成游戏本体，于是游戏关了 GameRunning 还永远为 true，跟随/退出全失效
        string selfRoot = "";
        try { selfRoot = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'); } catch { }
        foreach (var p in all)
        {
            try
            {
                if (p.Id == selfId || IsDeskApp(p.ProcessName)) continue;   // 名单里写了浏览器/播放器也不认
                string n = p.ProcessName;
                string path = "";
                try { path = p.MainModule.FileName; } catch { }
                if (path.Length > 0 && selfRoot.Length > 0
                    && path.StartsWith(selfRoot + "\\", StringComparison.OrdinalIgnoreCase)) continue;   // 自己这套目录里的东西，一律不算游戏
                bool scriptHost = IsScriptHost(n);   // python.exe 这类宿主永远不是游戏本体
                foreach (var cand in names)
                {
                    if (NameHit(n, cand)) { Style.GameHwnd = SafeHwnd(p); Hud.Log("[跟随] 命中依据 进程名 " + n + " 含 " + cand); NoteGameHit(n); return true; }
                    // 有些启动器 exe 名是随机串（jaxe / 各站私有组），改按所在目录匹配一次
                    if (!scriptHost && path.Length > 0 && NameHit(path, cand) && cand.Length >= 4) { Style.GameHwnd = SafeHwnd(p); Hud.Log("[跟随] 命中依据 路径 " + path + " 含 " + cand); NoteGameHit(n); return true; }
                }
                string title = p.MainWindowTitle;
                if (!string.IsNullOrEmpty(title) && titles.Count > 0 && !IsDeskApp(n) && IsBigWindow(p.MainWindowHandle))
                    foreach (var cand in titles)
                        if (cand.Length >= 4 && title.IndexOf(cand, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            Hud.Log("[跟随] 命中依据 标题「" + title + "」含「" + cand + "」进程 " + n);
                            Style.GameHwnd = SafeHwnd(p); NoteGameHit(n);   // 字幕贴游戏所在那块屏要用
                            return true;
                        }
            }
            catch { }
            finally { try { p.Dispose(); } catch { } }
        }
        // 游戏没了就把句柄清掉：字幕留在最后出现的那块屏，不会自己跳回主屏
        if (Style.GameProcHit.Length > 0) { Style.GameProcHit = ""; try { Hud.Log("[跟随] 游戏进程已全部消失"); } catch { } } Style.GameHwnd = IntPtr.Zero;
        return false;
    }

    static void NoteGameHit(string n) { if (string.Equals(Style.GameProcHit, n, StringComparison.OrdinalIgnoreCase)) return; Style.GameProcHit = n ?? ""; try { Hud.Log("[跟随] 命中游戏进程 " + Style.GameProcHit); } catch { } }

    static IntPtr SafeHwnd(Process p)
    {
        try { return p.MainWindowHandle; } catch { return IntPtr.Zero; }
    }

    // 解释器/脚本宿主：路径里就算带 GTA6 也不是游戏本体（引擎的 python 常年挂着）
    static bool IsScriptHost(string n)
    {
        if (string.IsNullOrEmpty(n)) return false;
        n = n.ToLowerInvariant();
        return n == "python" || n == "pythonw" || n == "py" || n == "pyw"
            || n == "wscript" || n == "cscript";
    }

    // 名单项可以是纯名字（子串命中）、带 * 的通配，或完整文件名
    static bool NameHit(string name, string cand)
    {
        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(cand)) return false;
        if (cand.IndexOf('*') >= 0 || cand.IndexOf('?') >= 0)
        {
            var rx = "^" + Regex.Escape(cand).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            try { return Regex.IsMatch(name, rx, RegexOptions.IgnoreCase); } catch { return false; }
        }
        if (name.IndexOf(cand, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return cand.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 && name.Length >= 4;
    }

    // 标题匹配只认大窗口：浏览器标签页里带 GTA 字样不算游戏
    static bool IsDeskApp(string name)
    {
        string n = (name ?? "").ToLowerInvariant();
        switch (n)
        {
            case "chrome": case "msedge": case "firefox": case "opera": case "brave":
            case "iexplore": case "code": case "notepad": case "explorer": case "vlc":
            case "qqbrowser": case "360se": case "360chrome": case "sogouexplorer":
            case "ucbrowser": case "maxthon": case "chromium": case "msedgewebview2":
            case "potplayermini64": case "mpc-hc64": case "qq": case "wechat":
            case "nvidia overlay": case "nvcontainer": case "nvidia app": case "nvsphelper64":
            case "textinputhost": case "applicationframehost": case "shellexperiencehost":
            case "searchhost": case "startmenuexperiencehost": case "widgetservice":
            case "lockapp": case "systemsettings": case "taskmgr": case "doubao":
            case "weixin": case "wechatappex": case "wechatwebview":
            case "dingtalk": case "wps": case "wpp": case "et":
                return true;
        }
        return n.IndexOf("overlay", StringComparison.OrdinalIgnoreCase) >= 0
            || n.IndexOf("browser", StringComparison.OrdinalIgnoreCase) >= 0;   // qmbrowser 这类变体也算浏览器
    }

    static bool IsBigWindow(IntPtr h)
    {
        if (h == IntPtr.Zero) return false;
        try
        {
            var r = new Win32.RECT();
            if (!Win32.GetWindowRect(h, out r)) return false;
            var scr = Style.ScrBounds();
            int w = r.R - r.L, hh = r.B - r.T;
            return w >= scr.Width * 0.6 && hh >= scr.Height * 0.6;
        }
        catch { return false; }
    }

    // 「取当前窗口」用：扫所有顶层大窗口，挑最像游戏的那个（排除自己、浏览器、播放器）。
    // 不能直接取前台窗口——点按钮的瞬间前台是设置窗自己。
    public static string GuessGameProcess()
    {
        try
        {
            string self = Process.GetCurrentProcess().ProcessName;
            int selfPid = Process.GetCurrentProcess().Id;
            var scr = Style.ScrBounds();
            double scrArea = Math.Max(1.0, (double)scr.Width * scr.Height);
            string best = ""; double bestScore = -1;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == selfPid) continue;
                    if (p.MainWindowHandle == IntPtr.Zero) continue;
                    string n = p.ProcessName;
                    if (n.Equals(self, StringComparison.OrdinalIgnoreCase)) continue;
                    if (IsDeskApp(n)) continue;
                    var r = new Win32.RECT();
                    if (!Win32.GetWindowRect(p.MainWindowHandle, out r)) continue;
                    int w = r.R - r.L, hh = r.B - r.T;
                    if (w < 400 || hh < 300) continue;
                    double cover = (double)w * hh / scrArea;
                    string t = p.MainWindowTitle ?? "";
                    double score = cover;
                    if (t.IndexOf("Grand Theft Auto", StringComparison.OrdinalIgnoreCase) >= 0) score += 5;
                    if (t.IndexOf("Vice", StringComparison.OrdinalIgnoreCase) >= 0) score += 2;
                    if (cover >= 0.55) score += 1;
                    else if (t.IndexOf("Grand Theft Auto", StringComparison.OrdinalIgnoreCase) < 0
                             && t.IndexOf("Vice", StringComparison.OrdinalIgnoreCase) < 0) continue;   // 不够大又不是 GTA，别认
                    if (score > bestScore) { bestScore = score; best = n; }
                }
                catch { }
            }
            return best;
        }
        catch { return ""; }
    }

    // 名单里混进来的自己、空的、逗号重复，启动时清一遍
    public static string CleanProcList(string list)
    {
        var outp = new StringBuilder();
        string self = Process.GetCurrentProcess().ProcessName;
        foreach (var raw in (list ?? "").Split(','))
        {
            string it = raw.Trim();
            if (it.Length == 0) continue;
            if (it.Equals(self, StringComparison.OrdinalIgnoreCase)) continue;
            string low = it.ToLowerInvariant();
            bool dup = false;
            foreach (var have in outp.ToString().Split(','))
                if (have.Trim().ToLowerInvariant() == low) { dup = true; break; }
            if (dup) continue;
            if (outp.Length > 0) outp.Append(',');
            outp.Append(it);
        }
        return outp.ToString();
    }

    // 取当前前台窗口的进程名（设置里「取当前窗口」用）
    public static string ForegroundProcessName()
    {
        try
        {
            IntPtr h = Win32.GetForegroundWindow();
            if (h == IntPtr.Zero) return "";
            uint pid;
            Win32.GetWindowThreadProcessId(h, out pid);
            if (pid == 0) return "";
            using (var p = Process.GetProcessById((int)pid)) return p.ProcessName;
        }
        catch { return ""; }
    }
}

