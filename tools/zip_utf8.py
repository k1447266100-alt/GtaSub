# -*- coding: utf-8 -*-
"""把目录压成 zip，条目名一律 UTF-8 并置 bit 11，避免 Windows 资源管理器/7-Zip 显示乱码。

用法: python zip_utf8.py <源目录> <目标zip> [压缩级别 0-9]
0 = 只存储（大包最快），默认 6
"""
import os
import sys
import zipfile

src, dst = sys.argv[1], sys.argv[2]
level = int(sys.argv[3]) if len(sys.argv) > 3 else 6
comp = zipfile.ZIP_STORED if level == 0 else zipfile.ZIP_DEFLATED

count = 0
total = 0
with zipfile.ZipFile(dst, 'w', comp, compresslevel=(None if level == 0 else level)) as z:
    for root, dirs, files in os.walk(src):
        dirs.sort()
        files.sort()
        for name in files:
            full = os.path.join(root, name)
            rel = os.path.relpath(full, src).replace(os.sep, '/')
            zi = zipfile.ZipInfo.from_file(full, rel)
            zi.compress_type = comp
            zi.flag_bits |= 0x800            # 显式声明 UTF-8
            with open(full, 'rb') as f, z.open(zi, 'w', force_zip64=True) as w:
                while True:
                    b = f.read(1 << 20)
                    if not b:
                        break
                    w.write(b)
            count += 1
            total += os.path.getsize(full)
print('打包 %d 个文件，原始 %.1f MB → %s' % (count, total / 1048576.0, dst))