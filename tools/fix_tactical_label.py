# -*- coding: utf-8 -*-
"""把支援单位显示名里的「战术出动」改成「战术单位」。"""
P = r'E:\xl\Veyra-2.2.4\GameSub\app\gamesub\police_metadata.py'
old = "'战术单位': '战术出动', '战术支援': '战术出动',"
new = "'战术单位': '战术单位', '战术支援': '战术单位',"

raw = open(P, encoding='utf-8', newline='').read()
crlf = '\r\n' in raw
sb = raw.replace('\r\n', '\n')
assert sb.count(old) == 1, '命中 %d 次' % sb.count(old)
sb = sb.replace(old, new)
if crlf:
    sb = sb.replace('\n', '\r\n')
open(P, 'w', encoding='utf-8', newline='').write(sb)
print('已改：', new)

# 复核
for i, line in enumerate(open(P, encoding='utf-8').read().splitlines(), 1):
    if '战术' in line and '出动' in line:
        print(i, line.strip())