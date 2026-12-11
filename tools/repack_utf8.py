# -*- coding: utf-8 -*-
"""把已有 zip 重新写一遍：条目名按 GBK 还原成正确中文，并以 UTF-8 标志位写回。

用法: python repack_utf8.py <旧zip> <新zip>
内容不解压到磁盘，逐条流式搬运；原条目怎么压缩的就怎么压。
"""
import shutil
import sys
import zipfile


def fix_name(info):
    name = info.filename
    if info.flag_bits & 0x800:
        return name
    if not any(ord(c) > 127 for c in name):
        return name
    try:
        return info.orig_filename.encode('cp437').decode('gbk')
    except Exception:
        return name


src, dst = sys.argv[1], sys.argv[2]
done = 0
with zipfile.ZipFile(src) as zi, zipfile.ZipFile(dst, 'w') as zo:
    for info in zi.infolist():
        name = fix_name(info)
        ni = zipfile.ZipInfo(name, date_time=info.date_time)
        ni.compress_type = info.compress_type
        ni.external_attr = info.external_attr
        if info.is_dir():
            zo.writestr(ni, b'')
        else:
            with zi.open(info) as f, zo.open(ni, 'w', force_zip64=True) as w:
                shutil.copyfileobj(f, w, 1 << 20)
        done += 1
print('重写 %d 条 → %s' % (done, dst))