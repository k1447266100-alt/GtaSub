# -*- coding: utf-8 -*-
"""路人编号：同一个人不再因为「安静了一会儿」被让号，只有池子占满才回收最久没说话的。"""
import sys

SRC = r'E:\xl\GtaSub\GtaSub.cs'
raw = open(SRC, 'rb').read()
bom = raw.startswith(b'\xef\xbb\xbf')
text = raw.decode('utf-8-sig').replace('\r\n', '\n')

OLD_FIELDS = """    // 路人 A/B/C…：固定 8 个编号的池子，谁先开口谁占一个，12 秒不再开口就释放。
    // 以前是「每换一次人就 ++ 一个新号」，序号只增不减，玩久了会叠到 K、L、M 甚至双字母，
    // 一转头同一个人回来也可能拿到新号。
    const int NpcSlotN = 8;
"""

NEW_FIELDS = """    // 路人 A/B/C…：固定 10 个编号的池子，谁先开口谁占一个。
    // 同一个人（同一个 voice 别名）中途停顿再开口还是原来那个号，不会因为「安静了一会儿」就被让出去；
    // 只有 10 个号都被占满、又来了新人时，才回收最久没说话的那个。
    // 以前是「每换一次人就 ++ 一个新号」，序号只增不减，玩久了会叠到 K、L、M 甚至双字母。
    const int NpcSlotN = 10;
"""

OLD_TAKE = """    static int TakeNpcSlot(string key, long now)
    {
        const long holdUs = 12000000L;   // 12 秒没再开口就把这个号让出去
        int idle = -1, lru = 0;
        for (int i = 0; i < NpcSlotN; i++)
        {
            if (NpcSlotKey[i] == key) { NpcSlotUs[i] = now; return i; }
            if (NpcSlotKey[i] == null || now - NpcSlotUs[i] > holdUs)
            {
                if (idle < 0 || NpcSlotUs[i] < NpcSlotUs[idle]) idle = i;
            }
            if (NpcSlotUs[i] < NpcSlotUs[lru]) lru = i;
        }
        int s = idle >= 0 ? idle : lru;
        NpcSlotKey[s] = key;
        NpcSlotUs[s] = now;
        return s;
    }
"""

NEW_TAKE = """    static int TakeNpcSlot(string key, long now)
    {
        int lru = 0, free = -1;
        for (int i = 0; i < NpcSlotN; i++)
        {
            if (NpcSlotKey[i] == key) { NpcSlotUs[i] = now; return i; }
            if (NpcSlotKey[i] == null) { if (free < 0) free = i; }
            else if (NpcSlotUs[i] < NpcSlotUs[lru]) lru = i;
        }
        int s = free >= 0 ? free : lru;
        NpcSlotKey[s] = key;
        NpcSlotUs[s] = now;
        return s;
    }
"""

OLD_CMT = """    // 取一个编号槽位：同一个人（同一个 voice 别名）拿回原来那个；没有就占空闲的；
    // 全满就抢最久没说话的那个。编号因此永远在 A..NpcSlotN 之间，不会无限往上叠。
"""

NEW_CMT = """    // 取一个编号槽位：同一个人（同一个 voice 别名）永远拿回原来那个号，中间停顿多久都不让；
    // 只有号码全被占满、又来了新人时，才抢「最久没说话」的那个。编号因此永远在 A..NpcSlotN 之间。
"""

for old, new, name in ((OLD_FIELDS, NEW_FIELDS, 'fields'), (OLD_TAKE, NEW_TAKE, 'TakeNpcSlot'), (OLD_CMT, NEW_CMT, 'comment')):
    n = text.count(old)
    if n != 1:
        print(f'锚点 {name} 命中 {n} 次，中止')
        sys.exit(1)
    text = text.replace(old, new)

out = text.replace('\n', '\r\n')
open(SRC, 'wb').write((b'\xef\xbb\xbf' if bom else b'') + out.encode('utf-8'))
print('已改：槽位 10 个，不再按 12 秒释放')