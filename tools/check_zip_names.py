# -*- coding: utf-8 -*-
"""检查 zip 条目名编码：是否设置了 UTF-8 标志位（bit 11），以及按 GBK 解码后是不是正常中文。"""
import zipfile

PKGS = [
    r'E:\xl\GtaSub\dist\网盘发布\GtaSub_Engine_1.5.9.zip',
    r'E:\xl\GtaSub\dist\网盘发布\GameSub_库_电台.zip',
    r'E:\xl\GtaSub\dist\网盘发布\GtaSub_v1.5.9.zip',
]

for p in PKGS:
    print('=' * 20)
    print(p)
    try:
        z = zipfile.ZipFile(p)
    except Exception as e:
        print('  打不开:', e)
        continue
    bad_utf8 = 0
    shown = 0
    for i in z.infolist():
        name = i.filename
        utf8 = bool(i.flag_bits & 0x800)
        nonascii = any(ord(c) > 127 for c in name)
        if nonascii and not utf8:
            bad_utf8 += 1
        if nonascii and shown < 6:
            shown += 1
            alt = ''
            try:
                alt = i.orig_filename.encode('cp437').decode('gbk')
            except Exception:
                pass
            print('  utf8flag=%s  name=%r  gbk=%r' % (utf8, name, alt))
    print('  条目总数 %d，非 ASCII 且未标 UTF-8 的 %d 个' % (len(z.infolist()), bad_utf8))
    z.close()