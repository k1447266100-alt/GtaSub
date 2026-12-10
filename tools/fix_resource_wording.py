# -*- coding: utf-8 -*-
"""把「路人最费 CPU」的旧口径改成实测口径：警用最费，歌词放歌时最费，路人最省。"""

JOBS = [
    (r'E:\xl\GtaSub\GtaSub.cs',
     'tipBr.SetToolTip(brNpc, "路人街头闲聊；最吵的一路，想清静就关这个");',
     'tipBr.SetToolTip(brNpc, "路人街头闲聊和电话对话；四路里其实最省的一条，关掉主要是嫌吵，省不了多少 CPU");'),
    (r'E:\xl\GtaSub\docs\使用说明.md',
     '- 省资源的大头是警用（约 1 GB 内存）和路人（npc 检索最费 CPU）；四路不能全关，引擎至少要有 1 路。',
     '- 省资源的大头是警用：内存约 1 GB，CPU 也是四路里最多的一条（警情固定每 0.25 秒算一次，比别的路快一倍）。'
     '音乐歌词只在放歌时最费（同一段素材实测 113 秒，其余三路 56～84 秒），不放歌几乎不占；路人反而是四路里最省的。'
     '四路不能全关，引擎至少要有 1 路。'),
    (r'E:\xl\GtaSub\docs\说明.txt',
     '  省资源的大头是警用（约 1 GB 内存）和路人（最费 CPU）；四路不能全关，至少留一路。',
     '  省资源的大头是警用：内存约 1 GB，CPU 也是四路里最多的（警情固定 0.25 秒算一次）；\n'
     '  歌词只在放歌时最费，不放歌几乎不占；路人反而是最省的一条。四路不能全关，至少留一路。'),
    (r'E:\xl\GtaSub\README.md',
     '- **识别分支改名**：「路人 / 电话」统一叫「路人闲聊」，电话归在它里面，说明补了「最吵的一路，想清静就关这个」',
     '- **识别分支改名**：「路人 / 电话」统一叫「路人闲聊」，电话归在它里面，说明写清了它是四路里最省的一条'
     '（真正吃 CPU 的是警用，以及放歌时的歌词）'),
]

for path, old, new in JOBS:
    raw = open(path, encoding='utf-8', newline='').read()
    crlf = '\r\n' in raw
    sb = raw.replace('\r\n', '\n')
    n = sb.count(old)
    if n != 1:
        raise SystemExit('%s 命中 %d 次：%r' % (path, n, old[:50]))
    sb = sb.replace(old, new)
    if crlf:
        sb = sb.replace('\n', '\r\n')
    open(path, 'w', encoding='utf-8', newline='').write(sb)
    print('ok', path)