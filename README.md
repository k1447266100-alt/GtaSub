# GtaSub

给 **PC 版 GTA VI** 用的**中文歌词 / 电台字幕外挂**。不绑定某个启动器或移植层——larp、CNF、foxhound、darner 这类都能用，官方启动器也行，只要游戏在 PC 上跑得起来、引擎能抓到它的音频。

游戏音频引擎里那条收音机、车载电台、商店音乐、路人闲聊、警用频道的声轨，被 [Veyra 本地化引擎（GameSub）](https://github.com/liusihang/Veyra-LocalizationPlus) 识别后，GtaSub 把中文字幕按游戏 HUD 的样子画在屏幕上：按当前播放位置走行、双语上下排、卡拉 OK 式逐句高亮。

当前版本 **v1.5.9**。

### 最近更新（v1.5.8 → v1.5.9）

- **版本号 1.5.9**：设置窗整个重排，字幕 / 歌词 / 卡片三块微调改成可折叠，新增「显示」「识别分支」两块；这一版主要收掉「看不懂、点不准、字被切」这类毛病
- **英文字号拆成五个**：主条（电台 / 警用牌匾）、警用电台、警用副条、路人英文、歌词英文各一个字号，默认 0 = 自动（中文的 68%，歌词 65%）
- **英文行还能单独调**：每一项英文字幕有自己的描边、透明度、颜色，右键点色块即恢复默认
- **英文长句横向滚动**：超长英文不再压字号或截断，改成在那一行中文的宽度内左右滚；滚动范围跟中文走，英文再长也不会顶出框
- **Shift+F11 英文总开关**：一次关掉所有英文行，勾回来各自设置还在
- **前缀拆成独立开关**：电台、路人各一个「显示前缀」；警用电台原来的「完整 / 简洁」改成同一个开关，勾掉只留台词
- **路人带编号**：编号可切字母（路人A / 路人B）或数字（路人1 / 路人2），也能整个关掉只留「路人：」靠颜色区分；20 秒没新台词从 A 重来
- **识别分支改名**：「路人 / 电话」统一叫「路人闲聊」，电话归在它里面，说明写清了它是四路里最省的一条（真正吃 CPU 的是警用，以及放歌时的歌词）
- **显示：字幕贴哪块屏**：新增「模式」——跟随游戏（检测到游戏才显示，退出收起，识别一直在听）/ 记住位置（放哪就是哪，不管游戏开在哪块屏）；老配置自动认成「记住位置」
- **跨屏不糊**：进程改成 Per-Monitor V2，拖到缩放比不同的显示器上按那块屏的 DPI 重排，松开左键立即重绘
- **Shift+F10 跟随游戏开关**：一键在「跟随游戏」和「常驻」之间切，屏幕上回一句当前状态；顺手把七个快捷键在 README 里列全了
- **【史诗级更新】薯条上线**：程序终于有了自己的图标——一盒金色薯条，常驻托盘。右键就是打开设置、显示 / 隐藏字幕、歌词开关、英文行开关、多路演示、自由布局、退出。上面那些正经改动都算附带的，这一版真正值得纪念的是这盒薯条
- **退出按钮**：点「退出」会先问一句「确定退出 GtaSub？采集和引擎会一起停掉」，不再一点就全停
- **关闭面板**：主界面的「关闭」只关面板、不退出程序，按钮已改名
- **演示项写清快捷键**：「多路字幕演示（Shift+F6）」，不再单写 F6
- **微调按钮改名**：每个按钮标清调的是哪个对象，不再两个都叫「微调」
- **顶栏数字框露全**：展开时上沿不再被面板边缘切掉
- **缺库弹窗重做**：缺件按「库名 / 要补哪个包 / 具体路径」分三行列，附现场判断（目录不存在 / 目录在但没有同名前缀文件 / 疑似多套一层）；新增「复制诊断信息」「打开引擎目录」；reset-audio.sqlite 单独说明它出自 2026.12.7 的 v2.1 四库增量，警察库包里没有
- **系统版本不再报 6.2**：改读注册表 ProductName / DisplayVersion / CurrentBuildNumber，不再显示 Microsoft Windows NT 6.2.9200.0
- **老引擎会被点出来**：engine-build.txt 里没有版本标识（12-06 那批），启动时直接建议换成 GtaSub_Engine_1.5.9.zip
- **卡片单位名归一**：库里同一支部队有好几种写法，卡片统一叫法——空中单位 / 空中支援都写「空中支援」（以前写「直升机」，可固定翼和无人机也叫这个，不对），警犬单位 → 警犬、战术单位 → 战术、地面警力 → 警力
- **警情卡片漏显示**：有警情数据、卡片却没出来时自动补显示，并在日志留一行记录
- **引擎 build 4**：适配警察库 v2.1（police_metadata / police_sequence），resources.json 增登记 police_reset_audio；live / multi / veyra_worker 若干修正。新库必须配 build 4，旧库配新引擎照常跑
- **库包和全量包**：四个库包重打，已含 v2.1 四库增量的数据，警察包里带 reset-audio.sqlite（音乐 70.6 → 48.1 MB、路人 168.9 → 78.1 MB）；新增 GtaSub_1.5.9_全量.zip（3.37 GB，解压即用）

## 快捷键

- `Shift+F5` 自由布局：拖位置、改大小，放到哪就是哪
- `Shift+F6` 多路字幕演示：一次铺开警用追加条 + 路人两行，再按一次关
- `Shift+F7` 显示 / 隐藏字幕
- `Shift+F8` 打开设置
- `Shift+F9` 歌词开关
- `Shift+F10` 跟随游戏 开 / 关：关掉＝常驻，不管游戏在不在都显示
- `Shift+F11` 英文行开关：所有英文行一起开关

托盘图标右键里有其中常用的几项，剩下的记不住就用快捷键。


## 兼容性

GtaSub 只做两件事：判断游戏在不在前台，以及把字幕画上去。它不碰游戏的渲染、存档和输入，所以跟用哪个启动器无关。

- **默认认的进程名**：`gta6`、`gtavi`、`gtav`、`larp`、`cnf`、`foxhound`、`darner`
- **认不出来就加**：ini 里 `game_process=` 逗号分隔，把你的启动器 exe 名追加进去即可。只写游戏/启动器本身，别写浏览器、播放器、编辑器（QQBrowser、chrome、potplayermini64 这类加了也不认：它们常驻，一写进去「跟随游戏」「退出游戏」就永远不会触发）
- **兜底**：窗口标题含 `GTA VI` / `Grand Theft Auto VI` 也能认定
- **前提**：GameSub 引擎得能采到游戏音频。引擎那边抓不到声，字幕自然是空的——这跟启动器无关，是音频通道的问题

## 能干什么

- **电台 / 播客**：广告、新闻播报、节目串场，按播出顺序滚动
- **音乐歌词**：中文翻译 + 可选英文原句，按句同步；括号里的和声/背景音单独成行
- **路人 / 电话**：街头闲聊、手机通话，两句一组的对白按说话人交替高亮
- **警用频道**：dispatch 通报、警员回报、追捕状态，带单位与状态标签
- **警用再挂一条**：除警用卡片（徽标 + 频道色轨 + 追捕状态卡）之外，可以额外开一条和主字幕同款的警用字幕条，三者同屏共存；字号、颜色、贴左/居中/贴右、上下微调都在「调整字幕…」里改，带预览
- **多路同时显示**：勾上以后电台留在主条，路人/电话另起一条贴在主条上方，两路同时说话各占一行、互不顶掉；位置跟着主条走，撞到警用警用卡片会自动让开（默认关，勾上才生效）
- **识别分支开关**：四路识别可以单独关掉（显示层实时生效），也可以「应用到引擎」后重启，真正省掉那一路的解析开销
- **缺库提示**：字幕库不全时列出缺哪些文件、怎么补；点过「不再提醒」以后启动不再检查
- **随游戏一起打开**：设置里勾上，会往启动器脚本（`series-x.cmd` 这类）写一行，开游戏顺手把 GtaSub 拉起来；取消勾选会把那几行删干净

## 三个包，按需下

GtaSub 自己不携带引擎和字幕库，它们来自 Veyra 官方 Release。东西放一起才能跑。

最快的方式：[docs/下载说明.txt](docs/下载说明.txt) 里有目录树和最小安装组合，[docs/SHA256SUMS.txt](docs/SHA256SUMS.txt) 可以直接对着核哈希。

> **下载的 zip 解压出来是空的？** 那是 2026-12-09 之前的旧包（用 tar 打的，条目名是 `./` 开头的 GBK 编码，Windows 资源管理器读不了）。
> 现在 Release 里的包已经用标准 zip 重打，资源管理器可以直接打开。手上如果还是旧包，用 7-Zip 或 WinRAR 解压即可。
| 包 | 内容 | 体积 | 必装 | 下载 |
| --- | --- | --- | --- | --- |
| `GtaSub_v1.5.9.zip` | 主程序 exe、ini、说明、源码、更新脚本 | ~370 KB | 是 | [Releases](https://github.com/k1447266100-alt/GtaSub/releases) |
| `GtaSub_Engine_1.5.9.zip` | `GameSub\` 引擎本体（app / libs / runtime / ui） | 95.7 MB | 是 | [Releases](https://github.com/k1447266100-alt/GtaSub/releases) |
| `GtaSub_Engine_patch_1.5.9.zip` | 已有旧引擎的人只覆盖这一包（17 个 py + npc 两份 json + 构建标识） | 0.38 MB | 升级用 | [Releases](https://github.com/k1447266100-alt/GtaSub/releases) |
| `GameSub_Lib_radio.zip` | 电台、新闻、播客字幕库 | 34.5 MB | 推荐 | [Releases](https://github.com/k1447266100-alt/GtaSub/releases) |
| `GameSub_Lib_music.zip` | 音乐歌词库 | 48.1 MB | 推荐 | [Releases](https://github.com/k1447266100-alt/GtaSub/releases) |
| `GameSub_Lib_npc.zip` | 路人闲聊、电话通话库 | 78.1 MB | 可选 | [Releases](https://github.com/k1447266100-alt/GtaSub/releases) |
| `GameSub_Lib_police.zip` | 警用频道库 | 3.12 GB | 可选 | [网盘](https://pan.baidu.com/s/1uiTvqkgPl-2NcUTy-6J3rA?pwd=9qgw) |

四个库可以只下其中几个：缺哪一路就少哪一路字幕，其余照常工作；启动时会提示缺哪几个文件。

`GameSub_Lib_police.zip` 超过 GitHub Release 单文件 2 GB 的上限，只能走网盘。它也是内存占用的大头：四库齐全时引擎私有内存约 1 GB，只装 radio + music 约 160 MB。

每个包对应的 SHA-256 写在 Release 说明里，下完可以自己核一下。

### 网盘

百度网盘里有全部文件（主程序、引擎、四路库，含 3.12 GB 的 police）：<https://pan.baidu.com/s/1uiTvqkgPl-2NcUTy-6J3rA?pwd=9qgw> ，提取码 `9qgw`。

GitHub 直连慢、或 Release 附件下到一半断掉，就走这里。下完同样可以对着 [docs/SHA256SUMS.txt](docs/SHA256SUMS.txt) 核哈希。

放置方式：把 `GameSub\` 整个文件夹放在 `GtaSub.exe` 旁边，库里再各自一个子文件夹。

```
GtaSub\
├─ GtaSub.exe
├─ GtaSub.ini
└─ GameSub\
   ├─ app\  libs\  runtime\  ui\
   ├─ resources.json
   ├─ radio\   music\   npc\   police\
```

详细步骤见 [docs/使用说明.md](docs/使用说明.md)，配图见 [docs/三包分装指南.png](docs/三包分装指南.png)。

## 从源码构建

单文件 C#，只依赖 .NET Framework 自带的 WinForms / System.Web.Extensions，不需要装 SDK：

```
csc.exe /nologo /unsafe /target:exe /optimize+ /out:GtaSub.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll GtaSub.cs
```

`csc.exe` 在 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\`。覆盖正在运行的 exe 前先退出 GtaSub，否则报 CS0016。

## 配置

全部在 `GtaSub.ini`，设置窗口改完会写回同一份文件。`GtaSub.ini.example` 是默认模板，删掉 ini 再启动就会按默认值重建。

`python` / `app` / `resources` / `db` / `config` 留空表示自动用 exe 同级的 `GameSub\`，整个文件夹挪位置不用改配置。

## 目录

```
GtaSub.cs              主程序源码（单文件）
GtaSub.ini.example     配置模板
docs/                  使用说明、安装示意图、分装指南
tools/                 打包与更新脚本（PowerShell）
  updater.ps1            检查并增量更新
  导入官方库包.ps1        把官方数据库包导入 GameSub
  打包模块.ps1            生成发布包
```

## 与引擎的关系

GtaSub 是**外挂**，不是引擎的分支：它通过标准输入输出和 `GameSub` 对话，不改引擎源码，也不碰游戏的 `resources.json`。

- 引擎与字幕库：[liusihang/Veyra-LocalizationPlus](https://github.com/liusihang/Veyra-LocalizationPlus)
- 游戏移植层：不限。larp（派生自 VIctory）、CNF、foxhound、darner 等都在默认进程名里，其它启动器往 `game_process=` 追加即可

## 警用卡片里的字幕开关

设置「警情面板」里有三个层层包含的开关：

1. **显示警用卡片与追捕状态卡**：整块警情面板的总开关，关掉就什么都不弹。
2. **额外加一条普通字幕条**：在卡片之外多挂一条跟主字幕同款的双语条，和卡片、状态卡共存。
3. **显示卡片下方的字幕（警用电台文字）**：只关卡片里那一两行中英文字，调度徽标和追捕状态卡照旧，追捕信息不会消失。

## 许可

GPL-3.0，见 [LICENSE](LICENSE)。引擎与字幕库的版权归其原作者，本仓库只放自己写的这部分代码。

仓库不包含任何游戏文件、素材或提取数据；使用需要自备游戏本体。与游戏开发商、发行商无关。
## 开关都收在「设置…」里

主窗口只留字幕 / 歌词 / 警情面板三块。开机自启、随游戏一起打开、跟随游戏启停、自动缩放、字幕库检查、四路识别分支，全部收进底部「设置…」按钮弹出的独立窗口，点一下改完关掉即可。

## 不透明度

四类字幕各有一条独立的不透明度，互不影响，值写在 ini 里（`sub_alpha` / `police_alpha` / `police_extra_alpha` / `music_alpha`，100 = 不透明）；歌词再细分为三层（`music_alpha` 本句 / `music_prev_alpha` 上下句 / `music_title_alpha` 歌名+歌手）：

- 主字幕条（电台 / 路人车道）：字幕 → 位置微调 → 透明
- 歌词面板：歌词 → 位置微调 → 本句 / 上下句 / 歌名，三条分别调
- 警用卡片（含追捕状态卡和卡片里的字幕）：警情面板 → 位置微调 → 透明
- 警用电台副字幕条：警情面板 → 调整字幕… → 透明

拖动即时生效，屏上的样例也会跟着淡下去，方便对背景调。