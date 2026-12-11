# -*- coding: utf-8 -*-
"""走远后字幕还在续：两处收紧。

1) conversation_completion.py：同组顺序预测在「一次真锁」之后只准猜一句。
   真锁到新句（observe 的 new_play 分支）才重新解锁，避免一路猜下去。
2) npc\\engine.json：coast 2.0 → 1.0，锁上后证据断档最多撑 1 秒，
   走远听不见时字幕尾巴不再拖两三句。
"""
import json
import os

P = r'E:\xl\Veyra-2.2.4\GameSub\app\gamesub\conversation_completion.py'
E = r'E:\xl\Veyra-2.2.4\GameSub\npc\engine.json'

raw = open(P, encoding='utf-8', newline='').read()
crlf = '\r\n' in raw
sb = raw.replace('\r\n', '\n')

edits = [
    # 状态位
    ('''        self.suspended = False
        self.prediction = None
        self.serial = 0''',
     '''        self.suspended = False
        self.prediction = None
        self.predicted_once = False
        self.serial = 0'''),
    # 真锁到新句时重新允许预测
    ('''        if new_play:
            self.used_bridge = False
            self.prediction = None
            self.serial += 1''',
     '''        if new_play:
            self.used_bridge = False
            self.prediction = None
            self.predicted_once = False
            self.serial += 1'''),
    # 预测入口加闸
    ('''        state = self.state
        a = state.anchor
        if a is None:
            return None''',
     '''        state = self.state
        a = state.anchor
        if a is None:
            return None
        # 一次真锁只猜一句：上一条猜完还没锁到新句，就不要再往下猜，
        # 否则人走远了听不见，字幕还按同组顺序一路续下去。
        if getattr(state, 'predicted_once', False):
            return None'''),
    # 猜成功置位
    ('''        return (start, duration + .10, cues, nid)''',
     '''        state.predicted_once = True
        return (start, duration + .10, cues, nid)'''),
]
for old, new in edits:
    assert sb.count(old) == 1, '锚点命中 %d 次：%r' % (sb.count(old), old.strip()[:40])
    sb = sb.replace(old, new)
if crlf:
    sb = sb.replace('\n', '\r\n')
open(P, 'w', encoding='utf-8', newline='').write(sb)
print('conversation_completion.py 已改')

cfg = json.load(open(E, encoding='utf-8'))
print('改前 coast =', cfg.get('coast'))
cfg['coast'] = 1.0
json.dump(cfg, open(E, 'w', encoding='utf-8'), ensure_ascii=False, indent=2)
print('改后 coast =', json.load(open(E, encoding='utf-8'))['coast'])