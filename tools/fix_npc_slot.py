# -*- coding: utf-8 -*-
"""路人编号从「无限递增」改成固定槽位池：最多 8 个号，12 秒不开口就释放。"""
import io, sys

SRC = r'E:\xl\GtaSub\GtaSub.cs'

raw = open(SRC, 'rb').read()
bom = raw.startswith(b'\xef\xbb\xbf')
text = raw.decode('utf-8-sig')
text = text.replace('\r\n', '\n')

OLD_FIELDS = """    // 路人 A/B/C…：按「第一次开口」的顺序发字母，同一个 voice 永远同一个字母；
    // 连续 20 秒没有路人台词就清空，下一句从 A 重新开始（换了场景/换了人不会接着往下排）
    static readonly Dictionary<string, int> NpcVoiceLetter = new Dictionary<string, int>(StringComparer.Ordinal);
    static int npcLetterSeq = 0;
    static long lastNpcUs = 0;
    string npcLetter = "";
    static int npcTagTurn = -1;
"""

NEW_FIELDS = """    // 路人 A/B/C…：固定 8 个编号的池子，谁先开口谁占一个，12 秒不再开口就释放。
    // 以前是「每换一次人就 ++ 一个新号」，序号只增不减，玩久了会叠到 K、L、M 甚至双字母，
    // 一转头同一个人回来也可能拿到新号。
    const int NpcSlotN = 8;
    static readonly string[] NpcSlotKey = new string[NpcSlotN];
    static readonly long[] NpcSlotUs = new long[NpcSlotN];
    static long lastNpcUs = 0;
    string npcLetter = "";
    int npcSlot = -1;
    static int npcTagTurn = -1;
"""

OLD_PICK = """    Color PickNpcTag(string text)
    {
        string t = (text ?? "").Trim();
        long now = Worker.NowUs();
        if (lastNpcUs != 0 && now - lastNpcUs > 20000000L)
        {
            NpcVoiceLetter.Clear(); npcLetterSeq = 0; npcTagTurn = -1; npcLetter = "";
        }
        lastNpcUs = now;
        if (voiceKey.Length > 0)
        {
            // 引擎下发了声音别名：同一个人永远同一个颜色，不靠轮换猜
            npcTag = VoiceTagColor(voiceKey);
            npcTagText = t;
            // 字母也按别名发：之前这里直接返回、不设 npcLetter，同一人第一句只剩「路人：」，
            // 等某句退回空 voice 又按轮次从头数，下一句就成了「路人B」
            int vi;
            if (!NpcVoiceLetter.TryGetValue(voiceKey, out vi)) { vi = npcLetterSeq++; NpcVoiceLetter[voiceKey] = vi; }
            npcLetter = NpcLetterName(vi);
            return npcTag;
        }
        bool extend = npcTagText.Length > 0 && t.Length > 0 &&
            (t.IndexOf(npcTagText, StringComparison.Ordinal) >= 0 || npcTagText.IndexOf(t, StringComparison.Ordinal) >= 0);
        if (!extend)
        {
            npcTagTurn++;
            npcTag = NpcTagPalette[((npcTagTurn % NpcTagPalette.Length) + NpcTagPalette.Length) % NpcTagPalette.Length];
        }
        npcTagText = t;
        // 续写同一句（识别窗口把同一句重发一遍，文本只是变长/变短）就沿用上一句的字母，
        // 不再占号：否则同一人的第二句会凭空多出一个字母，把后面真换人的编号往后挤
        if (extend && voiceKey.Length == 0 && npcLetter.Length > 0) return npcTag;
        // 有声音别名就按别名认人；没有就按「换人轮次」认，和颜色用的是同一个判断
        string lk = voiceKey.Length > 0 ? voiceKey : "#" + npcTagTurn.ToString();
        int li;
        if (!NpcVoiceLetter.TryGetValue(lk, out li)) { li = npcLetterSeq++; NpcVoiceLetter[lk] = li; }
        npcLetter = NpcLetterName(li);
        return npcTag;
    }
"""

NEW_PICK = """    // 取一个编号槽位：同一个人（同一个 voice 别名）拿回原来那个；没有就占空闲的；
    // 全满就抢最久没说话的那个。编号因此永远在 A..NpcSlotN 之间，不会无限往上叠。
    static int TakeNpcSlot(string key, long now)
    {
        const long holdUs = 12000000L;   // 12 秒没再开口就把这个号让出去
        int idle = -1, lru = 0;
        for (int i = 0; i < NpcSlotN; i++)
        {
            if (NpcSlotKey[i] == key) { NpcSlotUs[i] = now; return i; }
            if (NpcSlotKey[i] == null || now - NpcSlotUs[i] > holdUs)
            {
                if (idle < 0 || NpcSlotUs[i] < NpcSlotUs[idle]) idle = i;
            }
            if (NpcSlotUs[i] < NpcSlotUs[lru]) lru = i;
        }
        int s = idle >= 0 ? idle : lru;
        NpcSlotKey[s] = key;
        NpcSlotUs[s] = now;
        return s;
    }

    Color PickNpcTag(string text)
    {
        string t = (text ?? "").Trim();
        long now = Worker.NowUs();
        if (lastNpcUs != 0 && now - lastNpcUs > 20000000L)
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
"""

for old, new, name in ((OLD_FIELDS, NEW_FIELDS, 'fields'), (OLD_PICK, NEW_PICK, 'PickNpcTag')):
    n = text.count(old)
    if n != 1:
        print(f'锚点 {name} 命中 {n} 次，中止')
        sys.exit(1)
    text = text.replace(old, new)

out = text.replace('\n', '\r\n')
open(SRC, 'wb').write((b'\xef\xbb\xbf' if bom else b'') + out.encode('utf-8'))
print(f'已改（BOM={bom}），剩余 NpcVoiceLetter 引用 {text.count("NpcVoiceLetter")} 处')