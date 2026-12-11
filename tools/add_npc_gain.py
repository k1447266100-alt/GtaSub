# -*- coding: utf-8 -*-
"""加「路人识别强度」三档设置（宽松/标准/严格），写进 npc 库 engine.json 的 silence_db。"""
import sys

SRC = r'E:\xl\GtaSub\GtaSub.cs'
raw = open(SRC, 'rb').read()
bom = raw.startswith(b'\xef\xbb\xbf')
t = raw.decode('utf-8-sig').replace('\r\n', '\n')

edits = []

# A. Style 字段
edits.append((
"""    // 识别步长（秒）：引擎每隔多久拿一个音频窗口去匹配。0.25 最快也最费 CPU，1.0 最省但出字慢半拍
    public static double EngineStep = 0.25;""",
"""    // 路人识别强度：0 宽松(-65dB) / 1 标准(-57dB) / 2 严格(-50dB)，写进 npc 库的 silence_db。
    // 只影响 npc 这一路：人走远、声音衰减到阈值以下就整窗判静音，不再出新句。
    public static int NpcGain = 1;
    // 识别步长（秒）：引擎每隔多久拿一个音频窗口去匹配。0.25 最快也最费 CPU，1.0 最省但出字慢半拍
    public static double EngineStep = 0.25;""",
))

# B. 控件字段
edits.append((
"""    RadioButton stepR025, stepR05, stepR10;""",
"""    RadioButton stepR025, stepR05, stepR10;
    RadioButton npcGainA, npcGainB, npcGainC;   // 路人识别强度：宽松 / 标准 / 严格""",
))

# C. 分组框加高
edits.append((
"""    var gb = new GroupBox { Text = "识别分支（单独关掉吵的那一路）", Left = 14, Top = 588, Width = 572, Height = 186 };""",
"""    var gb = new GroupBox { Text = "识别分支（单独关掉吵的那一路）", Left = 14, Top = 588, Width = 572, Height = 212 };""",
))

# D. 插入三档 + downmix 下移
edits.append((
"""        downmixCb = new CheckBox
        {
            Text = "多声道智能下混（左右说话也不压；关掉＝原样多声道）",
            Left = 18, Top = 150, Width = 530, Height = 24, Checked = Style.Downmix
        };""",
"""        // 路人识别强度：只写 npc 库的 silence_db，别的库一概不碰
        gb.Controls.Add(Lbl("路人识别", 18, 152, 72));
        npcGainA = new RadioButton { Text = "宽松", Left = 94, Top = 148, Width = 70, Height = 24 };
        npcGainB = new RadioButton { Text = "标准", Left = 166, Top = 148, Width = 70, Height = 24 };
        npcGainC = new RadioButton { Text = "严格", Left = 238, Top = 148, Width = 70, Height = 24 };
        npcGainA.Checked = Style.NpcGain <= 0;
        npcGainC.Checked = Style.NpcGain >= 2;
        npcGainB.Checked = Style.NpcGain == 1;
        foreach (var rb in new[] { npcGainA, npcGainB, npcGainC })
        {
            gb.Controls.Add(rb);
            rb.CheckedChanged += (s2, e) =>
            {
                if (loading) return;
                Style.NpcGain = npcGainA.Checked ? 0 : (npcGainC.Checked ? 2 : 1);
            };
        }
        tipBr.SetToolTip(npcGainA, "静音阈值 -65 dB（上游原值）：街对面、楼上、远处的路人说话也认。\\n台词出得最全，但「人走远了字幕还在走」就是在这一档最容易遇到。");
        tipBr.SetToolTip(npcGainB, "静音阈值 -57 dB：折中。走开一两步还认，再远就停。");
        tipBr.SetToolTip(npcGainC, "静音阈值 -50 dB：只认身边的说话声，一转身就没字幕。\\n代价是本来就小声的对话（街角、掩体后）会直接不出。\\n三档都只改 npc 库，点「应用到引擎（重启）」才写进 engine.json 并重启识别。");

        downmixCb = new CheckBox
        {
            Text = "多声道智能下混（左右说话也不压；关掉＝原样多声道）",
            Left = 18, Top = 178, Width = 530, Height = 24, Checked = Style.Downmix
        };""",
))

# E. ini 保存
edits.append((
"""        ini["engine_step_radio"] = Style.EngineStepRadio.ToString("0.##", CultureInfo.InvariantCulture);""",
"""        ini["engine_step_radio"] = Style.EngineStepRadio.ToString("0.##", CultureInfo.InvariantCulture);
        ini["npc_gain"] = Style.NpcGain.ToString(CultureInfo.InvariantCulture);""",
))

# F. ini 读取（带上下文，避免和另一处 EngineStepRadio 撞）
edits.append((
"""        // 电台不再单独固定 0.5 秒：跟用户选的那一档走（选 0.25 就是 0.25），
        // 老 ini 里的 engine_step_radio 只当兼容读取，读进来后直接对齐主档
        Style.EngineStepRadio = Style.EngineStep;""",
"""        // 电台不再单独固定 0.5 秒：跟用户选的那一档走（选 0.25 就是 0.25），
        // 老 ini 里的 engine_step_radio 只当兼容读取，读进来后直接对齐主档
        Style.EngineStepRadio = Style.EngineStep;
        Style.NpcGain = LoadI(ini, "npc_gain", 1);
        if (Style.NpcGain < 0) Style.NpcGain = 0;
        if (Style.NpcGain > 2) Style.NpcGain = 2;""",
))

# G. 回填 UI
edits.append((
"""        downmixCb.Checked = Style.Downmix;""",
"""        downmixCb.Checked = Style.Downmix;
            if (npcGainA != null) npcGainA.Checked = Style.NpcGain <= 0;
            if (npcGainC != null) npcGainC.Checked = Style.NpcGain >= 2;
            if (npcGainB != null) npcGainB.Checked = Style.NpcGain == 1;""",
))

# H. Apply 时从控件回读
edits.append((
"""            Style.EngineStepRadio = Style.EngineStep;   // 电台跟主档：选 0.25 时电台也 0.25""",
"""            Style.EngineStepRadio = Style.EngineStep;   // 电台跟主档：选 0.25 时电台也 0.25
            Style.NpcGain = npcGainA.Checked ? 0 : (npcGainC.Checked ? 2 : 1);""",
))

# I. 写引擎配置
edits.append((
"""    // 分支开关 → resources.json 里哪条库。""",
"""    // 路人识别强度 → npc 库 engine.json 的 silence_db（宽松 -65 / 标准 -57 / 严格 -50）。
    // 只碰 id == "npc" 那一条，别的库一个字都不动；首次改写前留 .bak-silence。
    static string WriteNpcSilence(string resourcesPath, int gain)
    {
        var done = new List<string>();
        try
        {
            if (string.IsNullOrEmpty(resourcesPath) || !File.Exists(resourcesPath)) return "";
            double db = gain <= 0 ? -65.0 : (gain >= 2 ? -50.0 : -57.0);
            string dir = Path.GetDirectoryName(resourcesPath);
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var doc = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(resourcesPath, Encoding.UTF8));
            object ro;
            if (doc == null || !doc.TryGetValue("resources", out ro)) return "";
            var arr = ro as System.Collections.IEnumerable;
            if (arr == null) return "";
            string val = db.ToString("0.#", CultureInfo.InvariantCulture);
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
                string nt = Regex.Replace(txt, "\\"silence_db\\"\\\\s*:\\\\s*-?[0-9.]+", "\\"silence_db\\": " + val);
                if (nt != txt) { File.WriteAllText(f2, nt, new UTF8Encoding(false)); done.Add(id); }
            }
        }
        catch (Exception ex) { Hud.Log("write npc silence failed: " + ex.Message); }
        return string.Join(",", done.ToArray());
    }

    // 分支开关 → resources.json 里哪条库。改清单只改我们自己那份副本,""",
))

# J. 调用点
edits.append((
"""                string stepLibs = WriteEngineStep(resources, Style.EngineStep, Style.EngineStepRadio);
                if (stepLibs.Length > 0) tell("识别步长 " + Style.EngineStep.ToString("0.##", CultureInfo.InvariantCulture) + " 秒已写入 " + stepLibs);""",
"""                string stepLibs = WriteEngineStep(resources, Style.EngineStep, Style.EngineStepRadio);
                if (stepLibs.Length > 0) tell("识别步长 " + Style.EngineStep.ToString("0.##", CultureInfo.InvariantCulture) + " 秒已写入 " + stepLibs);
                string npcLib = WriteNpcSilence(resources, Style.NpcGain);
                if (npcLib.Length > 0) tell("路人识别强度已写入 " + npcLib);""",
))

for old, new in edits:
    n = t.count(old)
    if n != 1:
        print('锚点命中', n, '次：', old.split('\n')[0][:70])
        sys.exit(1)
    t = t.replace(old, new)

open(SRC, 'wb').write((b'\xef\xbb\xbf' if bom else b'') + t.replace('\n', '\r\n').encode('utf-8'))
print('已应用', len(edits), '处改动')