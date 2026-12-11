# -*- coding: utf-8 -*-
"""路人前缀：有 voice 别名时也要分配字母，让同一个人从头到尾同一个「路人X」。

原逻辑只在 voice 为空的分支里发字母，引擎一旦下发了 voice（我们加了 speaker_keys
之后基本都下发），字母就永远不产生 —— 第一句只剩「路人：」；等哪句退回空 voice
又从头按轮次发，于是同一人下一句忽然成了「路人B」。
"""
import io
import os

P = r'E:\xl\GtaSub\GtaSub.cs'
OLD = '''        if (voiceKey.Length > 0)
        {
            // 引擎下发了声音别名：同一个人永远同一个颜色，不靠轮换猜
            npcTag = VoiceTagColor(voiceKey);
            npcTagText = t;
            return npcTag;
        }'''
NEW = '''        if (voiceKey.Length > 0)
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
        }'''

raw = open(P, encoding='utf-8', newline='').read()
crlf = '\r\n' in raw
sb = raw.replace('\r\n', '\n')
assert sb.count(OLD) == 1, '锚点命中 %d 次' % sb.count(OLD)
sb = sb.replace(OLD, NEW)
if crlf:
    sb = sb.replace('\n', '\r\n')
open(P, 'w', encoding='utf-8', newline='').write(sb)
print('GtaSub.cs 已改：voice 分支补字母分配')