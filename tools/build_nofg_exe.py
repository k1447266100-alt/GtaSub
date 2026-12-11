# -*- coding: utf-8 -*-
"""从 8aa6112 之前的源码编一个不含帧生成开关的 exe（保留后来删掉路人悬停说明的改动）。"""
import os
import subprocess

REPO = r'E:\xl\GtaSub'
OUT = os.path.join(REPO, '_nofg')
os.makedirs(OUT, exist_ok=True)

# 1. 取加开关之前的 cs（e431618）
raw = subprocess.run(['git', 'show', 'e431618:GtaSub.cs'], cwd=REPO,
                     capture_output=True, check=True).stdout
txt = raw.decode('utf-8')
print('取出源码 %d 字符，含 fg_compat: %s' % (len(txt), 'fg_compat' in txt))

# 2. 应用 4affaf4 的删除（去掉路人那一路的悬停说明，措辞按该版本实际情况匹配）
nl = '\r\n' if '\r\n' in txt else '\n'
lines = txt.split(nl)
hits = [i for i, l in enumerate(lines) if l.lstrip().startswith('tipBr.SetToolTip(brNpc,')]
assert len(hits) == 1, '悬停说明命中 %d 行' % len(hits)
print('删掉：', lines[hits[0]].strip())
del lines[hits[0]]
txt = nl.join(lines)

# 3. 写出（UTF-8 无 BOM，保持原行尾）
cs = os.path.join(OUT, 'GtaSub.cs')
open(cs, 'w', encoding='utf-8', newline='').write(txt)

# 4. 编译
exe = os.path.join(OUT, 'GtaSub.exe')
cmd = [r'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe', '/nologo', '/unsafe',
       '/target:exe', '/optimize+', r'/win32icon:E:\xl\GtaSub\gtasub.ico',
       '/out:' + exe, '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll',
       '/r:System.Web.Services.dll', '/r:System.Web.Extensions.dll', 'GtaSub.cs']
r = subprocess.run(cmd, cwd=OUT, capture_output=True)
print(r.stdout.decode('gbk', 'replace').strip())
print(r.stderr.decode('gbk', 'replace').strip())
print('编译结果:', os.path.getsize(exe) if os.path.exists(exe) else '失败')