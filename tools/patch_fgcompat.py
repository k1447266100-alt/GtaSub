# -*- coding: utf-8 -*-
"""给 GtaSub 加「帧生成兼容（小黄鸭 / Lossless Scaling）」开关。"""
import sys

P = r'E:\xl\GtaSub\GtaSub.cs'
sb = open(P, encoding='utf-8', newline='').read().replace('\r\n', '\n')


def rep(old, new, cnt=1):
    global sb
    n = sb.count(old)
    if n != cnt:
        raise SystemExit('锚点命中 %d 次（期望 %d）：%r' % (n, cnt, old[:70]))
    sb = sb.replace(old, new)


# 1. 配置字段
rep('    public static bool AutoGame = true;       // 跟随游戏自动启停',
    '    public static bool AutoGame = true;       // 跟随游戏自动启停\n'
    '    public static bool FgCompat = false;      // 帧生成兼容（小黄鸭 / Lossless Scaling）：后台让路 + 降重绘节拍')

# 2. 采集线程优先级：立即生效的静态入口
rep('    IAudioClient client;',
    '    static Loopback cur;                    // 当前在采的实例（切开关时要能立刻改优先级）\n'
    '    IAudioClient client;')

rep('            thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "wasapi-loopback" };',
    '            thread = new Thread(Loop) { IsBackground = true, Priority = Style.FgCompat ? ThreadPriority.Normal : ThreadPriority.AboveNormal, Name = "wasapi-loopback" };\n'
    '            cur = this;')

rep('    void Loop()\n    {\n        var scratch = new float[8192];',
    '    // 帧生成兼容：采集线程别跟游戏抢时间片（切开关时立即生效）\n'
    '    public static void ApplyPriority()\n'
    '    {\n'
    '        try\n'
    '        {\n'
    '            if (cur != null && cur.thread != null && cur.thread.IsAlive)\n'
    '                cur.thread.Priority = Style.FgCompat ? ThreadPriority.Normal : ThreadPriority.AboveNormal;\n'
    '        }\n'
    '        catch { }\n'
    '    }\n\n'
    '    void Loop()\n    {\n        var scratch = new float[8192];')

# 3. 引擎进程优先级
rep('    Process proc;\n    Stream stdin;',
    '    static readonly List<Worker> Live = new List<Worker>();   // 已启动的引擎进程，切开关时要能立刻改优先级\n'
    '    Process proc;\n    Stream stdin;')

rep('    public static long NowUs()',
    '    // 帧生成兼容：引擎那几个 python 进程降到 BelowNormal，让游戏先拿 CPU\n'
    '    public static void ApplyPriority()\n'
    '    {\n'
    '        lock (Live)\n'
    '        {\n'
    '            for (int i = 0; i < Live.Count; i++)\n'
    '            {\n'
    '                var w = Live[i];\n'
    '                try\n'
    '                {\n'
    '                    if (w.proc != null && !w.proc.HasExited)\n'
    '                        w.proc.PriorityClass = Style.FgCompat ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal;\n'
    '                }\n'
    '                catch { }\n'
    '            }\n'
    '        }\n'
    '    }\n\n'
    '    public static long NowUs()')

rep('        proc = Process.Start(psi);',
    '        proc = Process.Start(psi);\n'
    '        lock (Live) Live.Add(this);\n'
    '        if (Style.FgCompat) { try { proc.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { } }')

# 4. 歌词面板重绘节拍
rep('    public static MusicHud Current;   // 唯一的歌词面板，调位置时要能直接喂样例',
    '    public static MusicHud Current;   // 唯一的歌词面板，调位置时要能直接喂样例\n'
    '    System.Windows.Forms.Timer tick;  // 重绘节拍：正常 33 ms（30 fps），帧生成兼容 50 ms（20 fps）\n'
    '\n'
    '    // 切开关后立即改节拍，不用重启\n'
    '    public static void SyncTick()\n'
    '    {\n'
    '        var c = Current;\n'
    '        if (c != null && c.tick != null) c.tick.Interval = Style.FgCompat ? 50 : 33;\n'
    '    }')

rep('        var t = new System.Windows.Forms.Timer { Interval = 33 };\n        t.Tick += (s, e) => Tick();\n        t.Start();',
    '        tick = new System.Windows.Forms.Timer { Interval = Style.FgCompat ? 50 : 33 };\n'
    '        tick.Tick += (s, e) => Tick();\n'
    '        tick.Start();')

# 5. 设置窗口控件
rep('    CheckBox musOn, musEn, musEnScroll, autoGame, capOn, exitWithGame, runStartup, policeOn, autoScale, checkLibs;',
    '    CheckBox musOn, musEn, musEnScroll, autoGame, capOn, exitWithGame, runStartup, policeOn, autoScale, checkLibs, fgCompat;')

rep('        checkLibs = new CheckBox { Text = "启动时检查字幕库完整性（缺库会弹提示；关掉＝不再提醒）", Left = 18, Top = 748, Width = 552, Height = 26, Checked = Style.CheckLibs };\n        Controls.Add(checkLibs);',
    '        checkLibs = new CheckBox { Text = "启动时检查字幕库完整性（缺库会弹提示；关掉＝不再提醒）", Left = 18, Top = 748, Width = 552, Height = 26, Checked = Style.CheckLibs };\n'
    '        Controls.Add(checkLibs);\n'
    '        fgCompat = new CheckBox { Text = "帧生成兼容（用小黄鸭 / Lossless Scaling 插帧时勾上）", Left = 18, Top = 772, Width = 552, Height = 26, Checked = Style.FgCompat };\n'
    '        Controls.Add(fgCompat);\n'
    '        fgCompat.CheckedChanged += (s2, e) => Apply();')

rep('        autoGame.Visible = exitWithGame.Visible = runStartup.Visible = hookCmd.Visible =\n            autoScale.Visible = checkLibs.Visible = startupHint.Visible = hookHint.Visible = false;',
    '        autoGame.Visible = exitWithGame.Visible = runStartup.Visible = hookCmd.Visible =\n            autoScale.Visible = checkLibs.Visible = fgCompat.Visible = startupHint.Visible = hookHint.Visible = false;')

# 6. 更多设置小窗：位置表扩一行，底下三块整体下移
rep('            var movers = new Control[] { autoGame, exitWithGame, runStartup, startupHint, hookCmd, hookHint, autoScale, checkLibs, gbBox, gdBox };',
    '            var movers = new Control[] { autoGame, exitWithGame, runStartup, startupHint, hookCmd, hookHint, autoScale, checkLibs, fgCompat, gbBox, gdBox };')

rep('                {18,188,552,26}, {38,212,540,18}, {18,238,552,26}, {18,266,552,26},\n                {6,300,572,186}, {6,604,572,50} };',
    '                {18,188,552,26}, {38,212,540,18}, {18,238,552,26}, {18,266,552,26},\n                {18,300,552,26},\n                {6,334,572,186}, {6,638,572,50} };')

rep('Left = (int)(14 * s), Top = (int)(494 * s), Width = (int)(572 * s), Height = (int)(104 * s) };',
    'Left = (int)(14 * s), Top = (int)(528 * s), Width = (int)(572 * s), Height = (int)(104 * s) };')

rep('var ok = new Button { Text = "关闭", Left = (int)(18 * s), Top = (int)(668 * s), Width = (int)(120 * s), Height = (int)(30 * s) };',
    'var ok = new Button { Text = "关闭", Left = (int)(18 * s), Top = (int)(702 * s), Width = (int)(120 * s), Height = (int)(30 * s) };')

rep('            f.ClientSize = new Size((int)(600 * s), (int)(716 * s));',
    '            f.ClientSize = new Size((int)(600 * s), (int)(750 * s));')

# 7. 提示文案
rep('            tips.SetToolTip(checkLibs, "启动时核对 GameSub 下的字幕库，缺哪路提示哪路；关掉＝不再提醒。");',
    '            tips.SetToolTip(checkLibs, "启动时核对 GameSub 下的字幕库，缺哪路提示哪路；关掉＝不再提醒。");\n'
    '            tips.SetToolTip(fgCompat, "用小黄鸭（Lossless Scaling）这类插帧工具时勾上，三件事一起让路：\\r\\n'
    '· 采集线程从「高于正常」降到「正常」，不再跟游戏抢 CPU 时间片\\r\\n'
    '· 引擎那几个 python 进程降到「低于正常」，游戏先算\\r\\n'
    '· 歌词面板重绘 30 fps → 20 fps，少占一层桌面合成\\r\\n'
    '字幕内容和识别结果都不变。不插帧别勾，勾了歌词滚动会稍钝。");')

# 8. 同步 / 重置 / 应用 / 存盘 / 读盘
rep('            checkLibs.Checked = Style.CheckLibs;',
    '            checkLibs.Checked = Style.CheckLibs;\n'
    '            fgCompat.Checked = Style.FgCompat;')

rep('        Style.CheckLibs = true; checkLibs.Checked = true;',
    '        Style.CheckLibs = true; checkLibs.Checked = true;\n'
    '        Style.FgCompat = false; fgCompat.Checked = false;')

rep('            Style.CheckLibs = checkLibs.Checked;',
    '            Style.CheckLibs = checkLibs.Checked;\n'
    '            Style.FgCompat = fgCompat.Checked;\n'
    '            try { MusicHud.SyncTick(); } catch { }\n'
    '            try { Loopback.ApplyPriority(); } catch { }\n'
    '            try { Worker.ApplyPriority(); } catch { }')

rep('        ini["check_libs"] = Style.CheckLibs ? "on" : "off";',
    '        ini["check_libs"] = Style.CheckLibs ? "on" : "off";\n'
    '        ini["fg_compat"] = Style.FgCompat ? "on" : "off";')

rep('        Style.AutoScale = Get(ini, "auto_scale", "on") != "off";',
    '        Style.AutoScale = Get(ini, "auto_scale", "on") != "off";\n'
    '        Style.FgCompat = Get(ini, "fg_compat", "off") == "on";')

open(P, 'w', encoding='utf-8', newline='').write(sb.replace('\n', '\r\n'))
print('patched ok, lines =', sb.count('\n') + 1)