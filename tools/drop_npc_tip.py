# -*- coding: utf-8 -*-
"""删掉路人那一路的悬停说明。"""

P = r'E:\xl\GtaSub\GtaSub.cs'
old = '        tipBr.SetToolTip(brNpc, "路人街头闲聊和电话对话；四路里其实最省的一条，关掉主要是嫌吵，省不了多少 CPU");\n'

raw = open(P, encoding='utf-8', newline='').read()
crlf = '\r\n' in raw
sb = raw.replace('\r\n', '\n')
if sb.count(old) != 1:
    raise SystemExit('命中 %d 次' % sb.count(old))
sb = sb.replace(old, '')
if crlf:
    sb = sb.replace('\n', '\r\n')
open(P, 'w', encoding='utf-8', newline='').write(sb)
print('removed')