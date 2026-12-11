# -*- coding: utf-8 -*-
"""路人字母第二轮修复：续写同一句时沿用上一句的字母，不再占用新号。

实测（--lanetest 探针）：
  voice=vA -> A
  轮次 key=#-1 -> B  extend=True   ← 同一句的第二次下发，凭空多出一个 B
  voice=vA -> A
  voice=vB -> C                    ← B 被白白占掉，第三个人本该是 B
"""
import os

P = r'E:\xl\GtaSub\GtaSub.cs'
OLD = '''        npcTagText = t;
        // 有声音别名就按别名认人；没有就按「换人轮次」认，和颜色用的是同一个判断
        string lk = voiceKey.Length > 0 ? voiceKey : "#" + npcTagTurn.ToString();'''
NEW = '''        npcTagText = t;
        // 续写同一句（识别窗口把同一句重发一遍，文本只是变长/变短）就沿用上一句的字母，
        // 不再占号：否则同一人的第二句会凭空多出一个字母，把后面真换人的编号往后挤
        if (extend && voiceKey.Length == 0 && npcLetter.Length > 0) return npcTag;
        // 有声音别名就按别名认人；没有就按「换人轮次」认，和颜色用的是同一个判断
        string lk = voiceKey.Length > 0 ? voiceKey : "#" + npcTagTurn.ToString();'''

raw = open(P, encoding='utf-8', newline='').read()
crlf = '\r\n' in raw
sb = raw.replace('\r\n', '\n')
assert sb.count(OLD) == 1, '锚点命中 %d 次' % sb.count(OLD)
sb = sb.replace(OLD, NEW)
if crlf:
    sb = sb.replace('\n', '\r\n')
open(P, 'w', encoding='utf-8', newline='').write(sb)
print('GtaSub.cs 已改：续写沿用字母')