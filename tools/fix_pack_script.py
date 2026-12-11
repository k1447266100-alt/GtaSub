# -*- coding: utf-8 -*-
"""把打包模块.ps1 里的 CreateFromDirectory 换成 zip_utf8.py（中文条目名带 UTF-8 标志位）。"""
P = r'E:\xl\GtaSub\tools\打包模块.ps1'
old_pack = ('    [System.IO.Compression.ZipFile]::CreateFromDirectory($srcPath, $zipPath, '
            '[System.IO.Compression.CompressionLevel]::Optimal, $false)\n')
new_pack = ('    # 用 Python 打包：条目名写 UTF-8 并置 bit 11；.NET 的 CreateFromDirectory 不置位，\n'
            "    # 百度网盘/资源管理器一解压，中文名（说明-引擎包.txt 之类）就成乱码。\n"
            "    & python -X utf8 (Join-Path $PSScriptRoot 'zip_utf8.py') $srcPath $zipPath\n")

old_core = ('            [System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zipPath, '
            '[System.IO.Compression.CompressionLevel]::Optimal, $false)\n')
new_core = ("            & python -X utf8 (Join-Path $PSScriptRoot 'zip_utf8.py') $stage $zipPath\n")

raw = open(P, encoding='utf-8', newline='').read()
crlf = '\r\n' in raw
sb = raw.replace('\r\n', '\n')
for old, new in ((old_pack, new_pack), (old_core, new_core)):
    if sb.count(old) != 1:
        raise SystemExit('命中 %d 次：%r' % (sb.count(old), old[:60]))
    sb = sb.replace(old, new)
if crlf:
    sb = sb.replace('\n', '\r\n')
open(P, 'w', encoding='utf-8', newline='').write(sb)
print('打包模块.ps1 已改')