# GtaSub

给 **PC 版 GTA VI** 用的**中文歌词 / 电台字幕外挂**。不绑定某个启动器或移植层——larp、CNF、foxhound、darner 这类都能用，官方启动器也行，只要游戏在 PC 上跑得起来、引擎能抓到它的音频。

游戏音频引擎里那条收音机、车载电台、商店音乐、路人闲聊、警用频道的声轨，被 [Veyra 本地化引擎（GameSub）](https://github.com/liusihang/Veyra-LocalizationPlus) 识别后，GtaSub 把中文字幕按游戏 HUD 的样子画在屏幕上：按当前播放位置走行、双语上下排、卡拉 OK 式逐句高亮。

当前版本 **v1.5.8**。

### 最近更新（v1.5.7 → v1.5.8）

- **版本号 1.5.8**：引擎里那个试验性的「工作集交还」开关已整段删除（它会把整个 Python 堆换进页面文件，进游戏第一次识别要真读盘，会卡一下）；性能与内存的正经优化都在，一个没少
- **跟随/退出又修一处**：游戏名单按「路径包含」匹配时，装在 `D:\Games\GTA6\GtaSub` 这类目录里的 GtaSub 会把自家常驻引擎 `GameSub\runtime\python.exe` 认成游戏（路径里就有 gta6），于是游戏关了 `GameRunning()` 仍恒为真、永远不退。现在自己这套目录下的进程一律跳过，`python/pywscript` 这类脚本宿主也不再走路径匹配
- **字幕跟着游戏走屏**：游戏开在副屏时字幕自动贴到那一块屏，字号按那块屏的分辨率换算；ini 里 `screen=auto / primary / 1 / 2` 可钉死
- **CPU 大降**：引擎四路识别共用一次分析，前端 10.8 → 4.0 ms/tick（-63%），命中率不变
- **内存大降**：police 库改懒加载目录（堆 653 MB → 1.7 MB）；numpy/BLAS 线程池钉成 1（每个 python 进程私有 1035 MB → 70 MB）
- **路人闲聊漏句**：放宽短句的投票门槛 + 整窗证据门槛 + 同组顺序预测补句，回放承认数 41 → 84 / 114
- **同一句话前缀颜色乱跳**：色号改按「场景 + 角色」稳定计算（`npc/speaker_keys.json`），20 秒独白全程不变色
- **引擎带版本标识**：`GameSub\engine-build.txt`，启动日志会打「构建 : …」，能一眼看出装的是不是旧引擎
- **可选内存诊断**：`GameSub\` 下建个空的 `mem-trace.on`，引擎每 5 秒记一次内存、每分钟一次对象普查到 `mem-trace.log`
- **警用卡片不再提前退场**：以前只按「状态有没有变」计时，播报还在继续、卡片也可能 50 秒被收；现在只要屏上还有警用字幕就一直续命，真静默 90 秒才退场
- **跟随游戏 / 退出游戏修好**：game_process= 里误填常驻程序（浏览器、播放器）会让检测永远成立，两个开关一起失灵；现在这类进程名直接跳过，且每次命中/消失都写 hud-debug.log 的 [跟随] 行
- **警用车道整条删除**：「多线」里单独给警电台北上的那条车道取消，警电台北上只走牌匾 + 额外普通字幕条，少一条要调的框
- **旧警情会自动清空**：卡片连续 3 分钟没露过面，就把上一轮的警情档案（状态快照、见过的时间戳）一起丢掉，避免新一轮追捕先闪一遍旧信息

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
| `GtaSub_v1.5.8.zip` | 主程序 exe、ini、说明、源码、更新脚本 | ~340 KB | 是 | [Releases](https://github.com/k1447266100-alt/GtaSub/releases) |
| `GtaSub_Engine_1.5.8.zip` | `GameSub\` 引擎本体（app / libs / runtime / ui） | 97.8 MB | 是 | [Releases](https://github.com/k1447266100-alt/GtaSub/releases) |
| `GtaSub_Engine_patch_1.5.8.zip` | 已有旧引擎的人只覆盖这一包（14 个 py + npc 两份 json + 构建标识） | 0.35 MB | 升级用 | [Releases](https://github.com/k1447266100-alt/GtaSub/releases) |
| `GameSub_Lib_radio.zip` | 电台、新闻、播客字幕库 | 35.5 MB | 推荐 | [Releases](https://github.com/k1447266100-alt/GtaSub/releases) |
| `GameSub_Lib_music.zip` | 音乐歌词库 | 49.2 MB | 推荐 | [Releases](https://github.com/k1447266100-alt/GtaSub/releases) |
| `GameSub_Lib_npc.zip` | 路人闲聊、电话通话库 | 79.2 MB | 可选 | [Releases](https://github.com/k1447266100-alt/GtaSub/releases) |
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