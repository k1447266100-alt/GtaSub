# -*- coding: utf-8 -*-
"""给路人字幕加一条独立追踪日志 npc-trace.log：说话人名、voice 别名、编号、文本。
用来定位「走远了还续两句」到底是同一 clip 内的后续 cue，还是重新识别出来的新句。"""
import sys

SRC = r'E:\xl\GtaSub\GtaSub.cs'
raw = open(SRC, 'rb').read()
bom = raw.startswith(b'\xef\xbb\xbf')
t = raw.decode('utf-8-sig').replace('\r\n', '\n')

# 1) 在 PickNpcTag 前加一个写日志的小方法
OLD_ANCHOR = """    // 取一个编号槽位：同一个人（同一个 voice 别名）永远拿回原来那个号，中间停顿多久都不让；"""
NEW_ANCHOR = """    // 路人字幕追踪日志（临时诊断用）：每句一行，方便核对「没听见声音却还在出字幕」
    internal static void NpcTrace(string s)
    {
        try
        {
            File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "npc-trace.log"),
                DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + "\\r\\n");
        }
        catch { }
    }

    // 取一个编号槽位：同一个人（同一个 voice 别名）永远拿回原来那个号，中间停顿多久都不让；"""

# 2) 在 ShowCaption 里调用 PickNpcTag 之后记录
OLD_CALL = """        if (IsNpcSpeaker(speaker)) PickNpcTag(line1);"""
NEW_CALL = """        if (IsNpcSpeaker(speaker)) PickNpcTag(line1);
        if (speaker.Length > 0)
        {
            string _tt = line1 ?? "";
            if (_tt.Length > 18) _tt = _tt.Substring(0, 18);
            NpcTrace("[句] spk=" + speaker + " v=" + (voiceKey.Length > 0 ? voiceKey : "-")
                + " tag=" + npcLetter + " t=" + _tt);
        }"""

for old, new, name in ((OLD_ANCHOR, NEW_ANCHOR, 'anchor'), (OLD_CALL, NEW_CALL, 'call')):
    n = t.count(old)
    if n != 1:
        print(f'锚点 {name} 命中 {n} 次，中止')
        sys.exit(1)
    t = t.replace(old, new)

open(SRC, 'wb').write((b'\xef\xbb\xbf' if bom else b'') + t.replace('\n', '\r\n').encode('utf-8'))
print('已加 npc-trace.log 追踪')