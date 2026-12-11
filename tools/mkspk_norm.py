# -*- coding: utf-8 -*-
"""重新生成 npc/speaker_keys.json：把 context_name 的 _partN 后缀归一。

原版 key = md5(context|role)。但库里同一段对话常被切成
  group_xxx_initiate_part1 / part2 / part3 / part4
四段，context 不同 → key 不同 → 同一个 NPC 的连续发言被当成四个人，编号一路换。
归一后按 base（去掉 _partN）生成，同一段对话的各个 part 共用一个身份。
"""
import sqlite3, json, hashlib, os, re, shutil, sys, collections

ROOT = r'E:\xl\Veyra-2.2.4\GameSub'
OUT = os.path.join(ROOT, r'npc\speaker_keys.json')

fp = sqlite3.connect(os.path.join(ROOT, r'npc\fingerprints.sqlite'))
sb = sqlite3.connect(os.path.join(ROOT, r'npc\subtitles.zh-Hans.sqlite'))

role = {}
for gid, pos, r in sb.execute('SELECT group_id,position,role FROM npc_group_clip'):
    if gid and pos is not None:
        role[(gid, int(pos))] = r or '?'

def base_of(c):
    return re.sub(r'_part\d+$', '', c)

def short(s):
    return hashlib.md5(s.encode('utf-8')).hexdigest()[:6]

out = {}
merged = 0
for aid, info in fp.execute('SELECT id,info FROM tracks'):
    i = json.loads(info)
    ctx = i.get('context_name')
    if not ctx:
        continue
    grp = i.get('canonical_group')
    pos = i.get('canonical_clip_position')
    r = role.get((grp, int(pos))) if (grp and pos is not None) else None
    if r is None:
        r = '?'
    b = base_of(ctx)
    if b != ctx:
        merged += 1
    out[aid] = short(b + '|' + r)

ident = collections.Counter(out.values())
print('写出', len(out), '条，身份数', len(ident), '，其中归一了 part 的条目', merged)

if os.path.exists(OUT):
    shutil.copyfile(OUT, OUT + '.bak')
with open(OUT, 'w', encoding='utf-8') as f:
    json.dump(out, f, ensure_ascii=False, separators=(',', ':'))
print('已写入', OUT, '%.2f MB' % (os.path.getsize(OUT) / 1048576))

# 校验：同一 base 的 part1..4 是否拿到同一个 key
demo = None
for aid, info in fp.execute('SELECT id,info FROM tracks'):
    i = json.loads(info)
    c = i.get('context_name') or ''
    if c.startswith('group_s4s_ambient_initiate_part'):
        demo = demo or {}
        demo[c] = out.get(aid)
if demo:
    for k in sorted(demo):
        print(' ', k, demo[k])
    print('  part 数', len(demo), '不同 key 数', len(set(demo.values())))