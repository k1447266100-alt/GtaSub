# -*- coding: utf-8 -*-
"""手动锁定某个路人说话人：热键可设定，锁定后只显示他的字幕。"""
import sys

SRC = r'E:\xl\GtaSub\GtaSub.cs'
raw = open(SRC, 'rb').read()
bom = raw.startswith(b'\xef\xbb\xbf')
t = raw.decode('utf-8-sig').replace('\r\n', '\n')

E = []

# 1. Win32 修饰键常量
E.append((
"""    public const uint MOD_SHIFT = 0x0004;""",
"""    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_ALT = 0x0001;""",
))

# 2. Style 字段
E.append((
"""    // 路人识别强度：0 宽松(-65dB) / 1 标准(-57dB) / 2 严格(-50dB)，写进 npc 库的 silence_db。""",
"""    // 路人锁定键：按一下只显示当前这句的说话人，再按解锁（必须带修饰键，避免抢单键）
    public static string NpcLockKey = "Shift+F12";
    // 路人识别强度：0 宽松(-65dB) / 1 标准(-57dB) / 2 严格(-50dB)，写进 npc 库的 silence_db。""",
))

# 3. Hud 实例字段
E.append((
"""    string npcLetter = "";
    int npcSlot = -1;
    static int npcTagTurn = -1;""",
"""    string npcLetter = "";
    int npcSlot = -1;
    static int npcTagTurn = -1;
    // 锁定的说话人（voice 别名）；非空时只放行他一个人的路人字幕
    string npcLockKey = "";
    long npcLockUs = 0;""",
))

# 4. 热键注册
E.append((
"""            bool r7 = Win32.RegisterHotKey(Handle, HOTKEY_ID + 6, Win32.MOD_SHIFT | Win32.MOD_NOREPEAT, 0x74 /*F5 布局模式*/);
            Log("hotkey reg F8=" + r2 + " F9=" + r3 + " F10=" + r4 + " F11=" + r5 + " F6=" + r6 + " F5=" + r7);""",
"""            bool r7 = Win32.RegisterHotKey(Handle, HOTKEY_ID + 6, Win32.MOD_SHIFT | Win32.MOD_NOREPEAT, 0x74 /*F5 布局模式*/);
            bool r8 = RegisterNpcLock();
            Log("hotkey reg F8=" + r2 + " F9=" + r3 + " F10=" + r4 + " F11=" + r5 + " F6=" + r6 + " F5=" + r7 + " 锁定键(" + Style.NpcLockKey + ")=" + r8);""",
))

# 5. WndProc 分支
E.append((
"""            else if (id == HOTKEY_ID + 6)
            {
                ToggleLayout();
            }""",
"""            else if (id == HOTKEY_ID + 6)
            {
                ToggleLayout();
            }
            else if (id == HOTKEY_ID + 7)
            {
                ToggleNpcLock();
            }""",
))

# 6. 解析/注册/切换方法，插在 WndProc 之前
E.append((
"""    protected override void WndProc(ref Message m)
    {""",
"""    // 把 "Shift+F12" 这类字符串拆成 RegisterHotKey 要的修饰键 + 虚拟键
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

    // 按当前配置重新注册锁定键（改键后立刻生效，不用重启）
    public bool RegisterNpcLock()
    {
        try { Win32.UnregisterHotKey(Handle, HOTKEY_ID + 7); } catch { }
        uint mods, vk;
        if (!ParseHotkey(Style.NpcLockKey, out mods, out vk)) return false;
        return Win32.RegisterHotKey(Handle, HOTKEY_ID + 7, mods | Win32.MOD_NOREPEAT, vk);
    }

    // 锁定 / 解锁：锁的时候记下当前这句的说话人，之后只放行他
    public void ToggleNpcLock()
    {
        if (npcLockKey.Length > 0)
        {
            Log("npc lock off (was " + npcLockKey + ")");
            npcLockKey = "";
            return;
        }
        if (voiceKey.Length > 0)
        {
            npcLockKey = voiceKey;
            npcLockUs = Worker.NowUs();
            Log("npc lock on v=" + voiceKey + " t=" + line1);
        }
        else Log("npc lock: 当前这句没有声音身份，锁不了（引擎没给 voice）");
    }

    protected override void WndProc(ref Message m)
    {""",
))

# 7. ShowCaption 过滤
E.append((
"""        speaker = speakerTag ?? "";
        voiceKey = voiceId ?? "";""",
"""        speaker = speakerTag ?? "";
        voiceKey = voiceId ?? "";
        // 锁定了某个说话人：只放行他的路人字幕，别人直接吞掉；他 15 秒不出声就自动解锁
        if (npcLockKey.Length > 0)
        {
            if (Worker.NowUs() - npcLockUs > 15000000L)
            {
                Log("npc lock timeout v=" + npcLockKey);
                npcLockKey = "";
            }
            else if (IsNpcSpeaker(speaker))
            {
                if (voiceKey != npcLockKey) return;
                npcLockUs = Worker.NowUs();
            }
        }""",
))

# 8. ini 保存
E.append((
"""        ini["npc_gain"] = Style.NpcGain.ToString(CultureInfo.InvariantCulture);""",
"""        ini["npc_gain"] = Style.NpcGain.ToString(CultureInfo.InvariantCulture);
        ini["npc_lock_key"] = Style.NpcLockKey;""",
))

# 9. ini 读取
E.append((
"""        Style.NpcGain = LoadI(ini, "npc_gain", 1);""",
"""        Style.NpcGain = LoadI(ini, "npc_gain", 1);
        string lk = Get(ini, "npc_lock_key", "Shift+F12");
        if (!string.IsNullOrEmpty(lk)) Style.NpcLockKey = lk;""",
))

# 10. UI：锁定键输入框（放在多声道下移后）
E.append((
"""        downmixCb = new CheckBox
        {
            Text = "多声道智能下混（左右说话也不压；关掉＝原样多声道）",
            Left = 18, Top = 178, Width = 530, Height = 24, Checked = Style.Downmix
        };""",
"""        // 锁定键：点一下框，再按想要的组合键就改；只允许带 Shift/Ctrl/Alt
        gb.Controls.Add(Lbl("锁定键", 18, 210, 72));
        npcLockKeyBox = new TextBox
        {
            Left = 94, Top = 208, Width = 150, Height = 24, ReadOnly = true,
            Text = Style.NpcLockKey, BackColor = Color.White, TextAlign = HorizontalAlignment.Center
        };
        gb.Controls.Add(npcLockKeyBox);
        var lockHint = new Label
        {
            Text = "（点框后按新组合键；锁定期间只显示他一个人）",
            Left = 250, Top = 212, Width = 300, Height = 20, AutoSize = false,
            Font = new Font("Microsoft YaHei UI", 8f), ForeColor = Color.Gray
        };
        gb.Controls.Add(lockHint);
        tipBr.SetToolTip(npcLockKeyBox,
            "按这个键＝锁定当前正在说话的那个路人：之后只显示他的字幕，别人一律不出，再按一次解锁；\\n"
            + "他 15 秒不说话也会自动解锁。\\n"
            + "句子是引擎按「场景+角色」认人的，所以同一个人换到别的场景会被当成新身份，锁就自然失效了。");
        npcLockKeyBox.KeyDown += (s2, e) =>
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            if (e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.Menu) return;
            string mods = "";
            if ((e.Modifiers & Keys.Shift) != 0) mods += "Shift+";
            if ((e.Modifiers & Keys.Control) != 0) mods += "Ctrl+";
            if ((e.Modifiers & Keys.Alt) != 0) mods += "Alt+";
            if (mods.Length == 0 || e.KeyCode == Keys.None) { npcLockKeyBox.Text = "要带 Shift/Ctrl/Alt"; return; }
            string full = mods + e.KeyCode.ToString();
            Style.NpcLockKey = full;
            npcLockKeyBox.Text = full;
            Log("npc lock key -> " + full);
        };

        downmixCb = new CheckBox
        {
            Text = "多声道智能下混（左右说话也不压；关掉＝原样多声道）",
            Left = 18, Top = 178, Width = 530, Height = 24, Checked = Style.Downmix
        };""",
))

# 11. 控件字段
E.append((
"""    RadioButton npcGainA, npcGainB, npcGainC;   // 路人识别强度：宽松 / 标准 / 严格""",
"""    RadioButton npcGainA, npcGainB, npcGainC;   // 路人识别强度：宽松 / 标准 / 严格
    TextBox npcLockKeyBox;                       // 锁定说话人的热键""",
))

# 12. gb 高度 212 -> 240（主窗）
E.append((
"""    var gb = new GroupBox { Text = "识别分支（单独关掉吵的那一路）", Left = 14, Top = 588, Width = 572, Height = 212 };""",
"""    var gb = new GroupBox { Text = "识别分支（单独关掉吵的那一路）", Left = 14, Top = 588, Width = 572, Height = 240 };""",
))

# 13. 弹窗里同样加高
E.append((
"""                {6,300,572,212}, {6,604,572,50} };""",
"""                {6,300,572,240}, {6,604,572,50} };""",
))

# 14. Apply 时重新注册热键
E.append((
"""            Style.EngineStepRadio = Style.EngineStep;   // 电台跟主档：选 0.25 时电台也 0.25
            Style.NpcGain = npcGainA.Checked ? 0 : (npcGainC.Checked ? 2 : 1);""",
"""            Style.EngineStepRadio = Style.EngineStep;   // 电台跟主档：选 0.25 时电台也 0.25
            Style.NpcGain = npcGainA.Checked ? 0 : (npcGainC.Checked ? 2 : 1);
            var rl = Hud.ReloadNpcLockKey;
            if (rl != null) { try { rl(); } catch { } }""",
))

# 15. 事件声明
E.append((
"""    public static event Action ToggleCaptions;""",
"""    public static event Action ToggleCaptions;
    public static event Action ReloadNpcLockKey;   // 设置里改完锁定键，让 HUD 重新注册""",
))

# 16. Program 里绑定
E.append((
"""            Hud.ToggleCaptions += () =>
            {""",
"""            Hud.ReloadNpcLockKey += () =>
            {
                try { h.RegisterNpcLock(); } catch { }
            };
            Hud.ToggleCaptions += () =>
            {""",
))

for old, new in E:
    n = t.count(old)
    if n != 1:
        print('锚点命中', n, '次:', old.split('\n')[0][:70])
        sys.exit(1)
    t = t.replace(old, new)

open(SRC, 'wb').write((b'\xef\xbb\xbf' if bom else b'') + t.replace('\n', '\r\n').encode('utf-8'))
print('已应用', len(E), '处改动')