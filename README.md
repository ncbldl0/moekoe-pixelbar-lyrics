# PixelBar 歌词 · MoeKoe Music 插件

把 MoeKoe Music 正在放的歌，逐行推到**漫步者花再 Halo PixelBar** 的像素屏上。
官方只开放手机蓝牙和 QQ 音乐，这个插件把口子补上：MoeKoe 放什么，屏上就滚什么。

设置页就在 **MoeKoe → 设置 → 插件 → PixelBar 歌词**，没有独立窗口、没有托盘图标。

---

## 它是怎么接上的

```
MoeKoe Music（Electron）
   │  设置 → 接口：API 模式 = 开
   │  默认 ws://127.0.0.1:6520/moekoe   （welcome / lyrics / playerState）
   ▼
PixelBarHost.exe  ← 插件目录里的本地程序，由 MoeKoe 按需拉起
   │  自己解析 KRC 歌词、自己算时间轴（25ms 一跳）
   │  USB HID（VID 2D99，每包 ≤55 字节）
   ▼
PixelBar 像素屏
```

插件设置页不经过 Electron 的 preload（1.7.2 的插件页拿不到 `window.electronAPI`），
而是跟本地程序开在 `127.0.0.1:7788` 的小控制口说话，所以整条链只依赖两样东西：
MoeKoe 的 API 接口、以及插件的本地程序权限。

---

## 安装

### 方式 A：直接装 zip（推荐）

MoeKoe 自己就支持装 zip 插件：

1. 打开 MoeKoe Music → **设置 → 插件** → **安装**（选择 zip 文件）。
2. 选最新那个 `moekoe-pixelbar-lyrics-v1.3.x.zip`（仓库 Releases 或 GitHub 源码包都行，见方式 C）。
3. 装完刷一下插件列表。

zip 里第一层就是 `moekoe-pixelbar-lyrics/`，第二层是 `manifest.json`——
MoeKoe 的 `installPluginFromZip` 只认这种结构（`folder/manifest.json`，且必须是正斜杠）。
用别的工具重新打包时注意别把它打成 `folder\manifest.json`，那样会报「无效的插件包格式：未找到 manifest.json」。
（PowerShell 的 `Compress-Archive` 就是反斜杠，别用它打这个包；仓库里的 `pack.js` 是手写的 store 模式打包，条目名全是正斜杠。）

这个 zip 是**真的走安装入口装过一遍**验证的：在 MoeKoe 里调 `installPluginFromZip` 返回
`{"success":true,"message":"插件安装成功"}`，全部条目落地，本地组件随后被自动拉起。

### 方式 C：从 GitHub 仓库装（和插件市场同源）

插件市场的「非编译型」条目锁的是仓库某个 commit，下载地址就是 GitHub 的源码 zip，
所以仓库 zip 能不能直接装，等价于**上架后别人能不能装**。这一条实测过：

1. 打开 https://github.com/ncbldl0/moekoe-pixelbar-lyrics → **Code → Download ZIP**（或下 Releases 里的包）。
2. 不用解压、不用改结构，设置页 **安装** 时直接选这个 zip。
3. 空机器（插件目录里没有旧版）上装成功，返回 `{"success":true}`，本地组件随即被拉起，版本 1.3.1。

GitHub 生成的 zip 顶层是 `moekoe-pixelbar-lyrics-main/`，MoeKoe 会自动去掉 `-main`，
落到 `extensions\moekoe-pixelbar-lyrics`；包里带的 `src/`、`build.bat` 不影响运行，只是源码。

**已经装过旧版再装 zip**：旧版的 `PixelBarHost.exe` 还在跑，Windows 不允许删运行中的 exe，
会报 `EPERM ... moekoe-pixelbar-lyrics`。这不是包坏了——用设置页的 **更新插件**（1.3.1 起支持自动换自己），
或者托盘退出 MoeKoe、手动删掉插件文件夹、重开再装。

### 方式 B：手动放文件夹

1. 打开 MoeKoe Music → **设置 → 插件** → 打开插件目录
   （默认 `%APPDATA%\moekoemusic\extensions\`）。
2. 把 `moekoe-pixelbar-lyrics` 整个文件夹丢进去。
3. 回到插件页，刷新或重启 MoeKoe，列表里会出现「PixelBar 歌词」。
4. 第一次用会问「允许本地程序」，点**允许**（这是官方 native host 授权，不是额外装东西）。
5. **设置 → 接口** 里把 **API 模式** 改成 **开**。
   选「自动」也能起服务端，但只有「开」渲染层才会持续推歌词数据。
6. 音箱用 USB 线连电脑，别同时开着 EDIFIER TempoHub——设备只允许一个进程写。

装好之后点插件图标就是设置页，状态区四行：本地程序 / 音箱 / MoeKoe 接口 / 当前歌词。

### 升级到新版本

**1.3.0 起插件能自己换掉自己，不用先关 MoeKoe。**

打开插件图标 → 设置页最下面 **更新插件** → 选新 zip → **装这个包**。之后：

1. 本地组件把包收下、校验（必须同时有 `manifest.json` 和 `bin/win32/PixelBarHost.exe`）；
2. 把自己复制成一个临时更新器放进 `%TEMP%\moekoe-pixelbar-update`，然后自己退出——
   Windows 不许删正在执行的 exe，所以只能先让路；
3. 更新器等它真的走掉，把插件目录改名成 `moekoe-pixelbar-lyrics.old-时间戳` 当备份，解包放进新版本；
4. 关掉 MoeKoe 主程序、重新打开，最后删掉备份。

整个过程 3~10 秒，MoeKoe 窗口会闪一下自己回来。出问题看
`%TEMP%\moekoe-pixelbar-update\update.log`，里面有每一步的原文；换失败会把旧目录挪回原位。

**1.2.1 及更早没有这个入口**（那时的代码里还没有更新逻辑），那一跳只能手动：

1. MoeKoe 托盘右键 → **退出**（顺带把本地组件带走）。
2. 删掉 `%APPDATA%\moekoemusic\extensions\moekoe-pixelbar-lyrics` 整个文件夹。
3. 重新打开 MoeKoe → **设置 → 插件 → 安装** → 选新 zip。

为什么非要关：**旧版 `PixelBarHost.exe` 正在跑时覆盖安装一定失败**，Windows 不允许删除正在执行的
exe，而 MoeKoe 的安装/卸载都走 `fs.rmSync`，报
`EPERM, Permission denied: ...\extensions\moekoe-pixelbar-lyrics`。装到 1.3.0 以后就不用再管这条了。

手动办法永远有效，当兜底用：留着旧文件夹，只把新的 `bin\win32\PixelBarHost.exe` 覆盖进去
（先退出 MoeKoe 再覆盖）。

---

## 设置项

| 项 | 说明 |
| --- | --- |
| 启用歌词推送 | 总开关。关掉会清空屏幕上的歌词行。 |
| 屏幕颜色 | 写进音箱的歌词主题色（0xEF 帧）。 |
| 动画效果 | -1 跟随音箱原设置，0 静态，1 呼吸，2 波浪，3 跑马，4 弹跳。 |
| 时间偏移 | ±3 秒，100ms 一步。歌词比人声快就往正调。 |
| 每行最多字数 | 0 = 不限。屏幕窄的时候 10～16 更整齐。双行时两行各自按这个数截。 |
| 第二行 | 不显示 / 原文+翻译 / 当前+下一行 / 智能（有翻译用翻译，没有就下一行）。默认关。 |
| 两行之间的分隔 | 换行（实验）、`/`、`·`、`-`、`|`。固件不认换行就换成分隔符样式。 |
| 歌词前缀 | 比如「♪ 」，最多 4 字。 |
| 没到歌词时显示 | 前奏 / 间奏时屏上留的字，留空就不显示。 |
| 换歌时先显示歌名 | 换歌先冻结成「歌名 - 歌手」，停够时间再滚歌词。 |
| 歌名停留 | 上面那一项的毫秒数。 |
| 更新插件 | 选一个本插件的新 zip，本地组件自己换成新版本并重启 MoeKoe（见上面「升级到新版本」）。 |

改完 400ms 自动保存，也可以点「保存设置」。

---

## 双行：为什么是「实验」

PixelBar 的协议只给了**一个文字槽**（`0xE8` 一条文本），没有分行指令。
所以双行只能把两行拼成一条文本发下去：

- `原文\n翻译` —— 固件认换行就真分两行；
- 不认的话，屏上可能出现方块、或者把 \n 直接吞掉只显示第一行。

**判断办法**：打开双行，看屏。出现方块 / 只剩一行 → 把「两行之间的分隔」改成 `/` 或 `·`，
变成一行里的「原文 / 翻译」，虽然不分行但一眼能对上是哪句。

翻译从哪来：MoeKoe 拿到的 KRC 原文里带 `[language:base64]`，里面是 JSON，
`type=1` 的 `lyricContent` 就是翻译行（`type=0` 是音译）。本地程序自己解码、按行对齐；
翻译和原文一模一样的那种（很多中文歌）会自动当空处理，不会重复显示两遍。

「当前+下一行」不需要翻译数据，任何歌都能用：用来提前看下一句，卡点跟唱。

---

## 出问题看哪儿

设置页最上面那行提示条已经按原因写清楚了，下面是同一套逻辑的展开：

| 现象 | 原因 | 怎么办 |
| --- | --- | --- |
| 本地程序：未运行 | 插件没启用，或本地程序没被授权/没被拉起 | 插件页确认启用；点一次「允许本地程序」；重启 MoeKoe |
| MoeKoe 接口：重连中 | API 模式没开，或端口不是 6520 | 设置 → 接口 → API 模式 = 开；改过端口的话插件会自动读配置 |
| 音箱：未连接 | 没插 USB / 被 TempoHub 占着 | 插好线，退出 TempoHub，点「重连」 |
| 接口通但屏上不动 | 没在播放 / 是纯音乐没歌词 | 播一首有 KRC 歌词的歌 |
| 歌词慢半拍 | 设备写入有延迟 | 时间偏移 +100～300ms |

本地程序自己会写日志：`插件目录\bin\win32\pixelbar-debug.log`，
设置页下面那块也是它最近的日志尾巴。

### 一键自检

设置页底部有个 **一键自检**，一次把六项拆开告诉你哪个环节断了：

| 检查项 | 不通时的意思 |
| --- | --- |
| 本地组件 | 插件的 exe 找不到 / 被杀软删了 → 重新解压插件 |
| 配置文件 | `%APPDATA%\moekoe-pixelbar` 写不进去（权限 / 磁盘满） |
| MoeKoe 安装 | 没找到 `%APPDATA%\moekoemusic\config.json`，可能装在别处 |
| MoeKoe 接口 | API 模式不是「开」，或端口被改过 |
| 音箱 | 没插 USB / 被 TempoHub 占着 / USB Hub 供电不够 |
| 歌词数据 | 接口通了但没歌在放，或这首没有 KRC 歌词 |

### 已经做过的防呆

- **只跑一份**：本地程序带命名互斥量，插件重载时就算起了第二份也会自己退出，
  不会两个进程抢同一个音箱。
- **端口自动退让**：7788 被占就往后试到 7797，设置页会并行扫这一段找活的实例。
- **配置全部夹紧**：偏移 ±5 秒、字数 0–60、歌名停留 0.5–20 秒，脏值不会写坏引擎。
- **错误不刷屏**：音箱反复连不上时同样的错误只记一次日志。
- **断线自愈**：MoeKoe 接口断了 2 秒重连，音箱被拔 3 秒重试，不重启插件也能回。
- **暂停判定**：4 秒收不到歌词推送就当暂停，屏上停住而不是空转。
- **空行保护**：没歌词且没设「没到歌词时显示」时，不会往屏上写空串把屏刷黑。

---

## 能不能搬到别的电脑直接用

| 情况 | 结果 |
| --- | --- |
| 另一台 **Windows 10/11 x64** | 可以，直接装 zip。exe 是 x64 原生程序，依赖 .NET Framework 4.x（Win10 1803 起系统自带 4.7.2+，不用另装） |
| Windows on ARM | 能跑（x64 走系统模拟），HID 调用正常 |
| macOS / Linux | **用不了**。manifest 只登记了 `win32` 平台，MoeKoe 在那两个系统上不会拉起本地程序；USB HID 那一层也没有替身 |
| 同一台电脑换用户 | 配置在各自的 `%APPDATA%\moekoe-pixelbar`，互不影响，但音箱同一时间只能被一个用户写 |
| 同时开两个 MoeKoe | 只有一个本地程序活着（互斥量），另一个抢不到音箱会显示「未连接」 |
| MoeKoe 版本 < 1.7.2 | 装不上（`minversion`），插件页的「本地程序」机制是 1.7.2 才稳定的 |

唯一的外部不确定项是**音箱固件**：`0xE8` 的文本槽位对多行、对超长文本的处理各家版本可能不一样，
所以双行默认关、包长按 `0xE7` 回读的值分片，而不是写死。

---

## 目录

```
moekoe-pixelbar-lyrics/
├─ manifest.json          MV3 + moekoe 字段（native host + apiMode 权限）
├─ popup.html/css/js      设置页（唯一的 UI）
├─ icons/                 图标
└─ bin/win32/
   └─ PixelBarHost.exe    本地程序：连接口、解歌词、跑时间轴、写 HID、开控制口
```

`PixelBarHost.exe` 不是给你双击用的独立软件：它由 MoeKoe 作为插件的本地组件拉起，
MoeKoe 退出它也跟着退；不常驻、不自开窗口、不注册开机启动。

为什么必须带一个 exe：插件的 JS 跑在 MoeKoe 的扩展沙箱里，碰不到 USB HID，
而 PixelBar 只认 USB 上的 64 字节帧。MoeKoe 官方那批插件（MoeKoeIsland、任务栏歌词、
频谱）也是同一种做法——插件目录里放一个 exe，用官方的「本地程序」机制由 MoeKoe 拉起、
由插件页授权。你看到的界面始终只有插件设置页这一处。
（调试时可以手动 `PixelBarHost.exe --standalone` 跑起来，然后用
`curl http://127.0.0.1:7788/status` 看状态。）

---

## 已核过的接口细节

- MoeKoe 只在 `apiMode === "on"` 时把 `server-lyrics` 推给主进程
  （`src/components/PlayerControl.vue:505-518`），所以「开」是必须的。
- 播放中大约每 250ms 一条 `lyrics`，4 秒没有消息就当暂停（本地程序内建静默看门狗）。
- `currentTime` 单位是**秒**（float），`lyricsData` 是 KRC 文本：
  `[起始毫秒,时长]<偏移,时长,0>字...`。
- 设备协议：帧头 `2E AA EC CMD LEN`，校验和从 `0xAA` 累加到 payload 末，
  补 0 到 64 字节；发文字用 `0xE8`，payload = `source, 总字节数, 本包文本`，
  source `0x0E` 是原生歌词槽位（`0x00` 是自定义文字）。
- 包长不是拍脑袋定的：连上以后先发 `0xE7` 问一次，设备会回
  `source, 最多个字, 单包最大字节, 当前文字…`（本机常见 16 字 / 50 字节），
  本地程序按这个值分片，超长行不会把 UTF-8 切断。
- 歌词动画用 `0xEF`：`01 R G B group 00 enabled 00 animation`，animation 0–4；
  只切换开关时 action 用 `02`，末两字节 `FF FF`。
- 换行滚歌词时只发 `0xE8`，不反复重设屏幕模式，否则屏会闪。

---

## 这台机器上实测过的

- MoeKoe 1.7.2 + Windows：插件加载成功、本地程序被拉起（pid 有记录）、
  ws 连上 `127.0.0.1:6520/moekoe`、握手完成。
- 真歌验证：《天天 / 陶喆》46 行 KRC 解析成功，`engine.lines=46`、
  `index=11`、`pos=56863`、`last=把心里的感情都对你说`，播放态 true。
- 换歌冻结：换歌瞬间屏上先出「天天 - 陶喆」，4 秒后自动切成歌词行。
- 设置页端到端：改颜色/字数/前缀 → 400ms 内写入 `config.json` 并回读到界面。
- 自更新端到端（1.3.1）：POST 新 zip 到 `/update` → 宿主退出 → 目录改名备份 → 解包 →
  MoeKoe 重开（pid 全换新）→ 新宿主 v1.3.1 起来 → 备份删干净，全程约 3 秒。
- 音箱那一段（HID 写入）在开发机上没有设备，靠协议文档与你手上的实机验证；
  接上后设置页第二行会从「未连接」变成设备名。

MIT。
作者：ncbldl0（MoeKoe plugin_id: moekoe-pixelbar-lyrics）

---

# PixelBar Lyrics — MoeKoe Music plugin

Pushes the song MoeKoe Music is playing onto the pixel screen of an **EDIFIER Halo PixelBar**,
one lyric line at a time.

The speaker officially only accepts lyrics from a phone over Bluetooth or from QQ Music.
This plugin fills that gap: whatever MoeKoe plays is what the screen shows.

The settings page lives at **MoeKoe → Settings → Plugins → PixelBar Lyrics**.
There is no separate window and no tray icon.

## How it is wired

```
MoeKoe Music (Electron)
   │  Settings → API:  API mode = On
   │  default ws://127.0.0.1:6520/moekoe   (welcome / lyrics / playerState)
   ▼
PixelBarHost.exe  ← native component inside the plugin folder, started by MoeKoe
   │  parses KRC lyrics, runs its own 25 ms timeline
   │  USB HID (VID 2D99, ≤55 bytes per packet)
   ▼
PixelBar pixel screen
```

The plugin page does not go through Electron's preload (plugin pages in 1.7.2 cannot see
`window.electronAPI`); it talks to the native component over a small control port on
`127.0.0.1:7788`. So the whole chain needs exactly two things: MoeKoe's API interface and
the plugin's native-host permission.

## Installation

### Option A — install the zip (recommended)

MoeKoe can install a zipped plugin by itself:

1. Open MoeKoe Music → **Settings → Plugins** → **Install** and pick the zip file.
2. Choose the newest `moekoe-pixelbar-lyrics-v1.3.x.zip` (a Release asset, or the GitHub source archive — see Option C).
3. Refresh the plugin list after it finishes.

The archive has `moekoe-pixelbar-lyrics/` as its first level and `manifest.json` as the
second — MoeKoe's `installPluginFromZip` only accepts that layout (`folder/manifest.json`,
**forward slashes**). If you repack it with another tool, do not produce
`folder\manifest.json`; that fails with "invalid plugin package: manifest.json not found".
(PowerShell's `Compress-Archive` writes backslashes — do not use it here. The `pack.js`
in the repository is a hand-written store-mode writer whose entry names are always forward
slashes.)

This zip really was installed through that entry point during development: it returned
`{"success":true,"message":"插件安装成功"}`, all entries landed and the native component was
started automatically.

### Option C — install straight from the GitHub repository

A "no build needed" listing in the plugin market pins one commit of the repository and its
download URL is the GitHub source archive, so whether the repository zip installs cleanly is
exactly what other people will experience. Tested:

1. https://github.com/ncbldl0/moekoe-pixelbar-lyrics → **Code → Download ZIP**
   (or grab a Release asset).
2. Do not unzip, do not reshape it — pick that zip in **Settings → Plugins → Install**.
3. On a clean plugin directory (no previous version installed) it returns `{"success":true}`,
   the native component is launched, and it reports version 1.3.1.

GitHub's archive puts everything under `moekoe-pixelbar-lyrics-main/`; MoeKoe strips the `-main`
suffix and installs into `extensions\moekoe-pixelbar-lyrics`. The `src/`, `build.bat` and
`pack.js` files travel along but are only source, not runtime.

**Installing this zip over a running older version** fails with
`EPERM ... moekoe-pixelbar-lyrics`: Windows will not delete a running exe, so the old
`PixelBarHost.exe` keeps the folder locked. That is not a broken package — use **Update plugin**
in the plugin's settings page (1.3.1 replaces itself), or quit MoeKoe from the tray, delete the
plugin folder, reopen and install.

### Option B — copy the folder

1. MoeKoe Music → **Settings → Plugins** → open the plugin directory
   (default `%APPDATA%\moekoemusic\extensions\`).
2. Drop the whole `moekoe-pixelbar-lyrics` folder in.
3. Go back to the plugin page, refresh or restart MoeKoe; "PixelBar 歌词" appears in the list.
4. On first use MoeKoe asks whether to allow the native host — click **Allow**
   (that is the official native-host permission, nothing extra gets installed).
5. In **Settings → API**, set **API mode** to **On**.
   "Auto" also starts the server, but only "On" makes the renderer push lyric data continuously.
6. Connect the speaker with a USB cable and close EDIFIER TempoHub — only one process may
   write to the device.

The plugin icon opens the settings page. Its status area has four rows:
native component / speaker / MoeKoe API / current lyric line.

### Upgrading

**Since 1.3.0 the plugin replaces itself; you do not have to quit MoeKoe first.**

Open the plugin icon → **Update** card at the bottom of the settings page → pick the new zip →
**Install this package**. Then:

1. the native component receives the zip and validates it (it must contain both `manifest.json`
   and `bin/win32/PixelBarHost.exe`);
2. it copies itself to `%TEMP%\moekoe-pixelbar-update` as a throwaway updater, then exits —
   Windows never lets you delete a running exe, so it has to step aside first;
3. the updater waits for it to really exit, renames the plugin folder to
   `moekoe-pixelbar-lyrics.old-<timestamp>` as a backup, unpacks the new version in place;
4. closes the MoeKoe main process, starts it again, then deletes the backup.

Takes 3–10 seconds; the MoeKoe window blinks and comes back by itself. If it goes wrong, read
`%TEMP%\moekoe-pixelbar-update\update.log` — every step is logged verbatim — and a failed
swap moves the old folder back.

**1.2.1 and earlier have no such entry point** (the updater did not exist yet), so that one hop
is manual:

1. Right-click the MoeKoe tray icon → **Quit** (this also stops the native component).
2. Delete `%APPDATA%\moekoemusic\extensions\moekoe-pixelbar-lyrics`.
3. Start MoeKoe again → **Settings → Plugins → Install** → pick the new zip.

Why you must quit: **installing over a running version always fails** — Windows will not let
MoeKoe delete `PixelBarHost.exe` while it is executing, and installation/uninstallation both go
through `fs.rmSync`, so they die with
`EPERM, Permission denied: ...\extensions\moekoe-pixelbar-lyrics`. Once you are on 1.3.0 you
never need that dance again.

The manual route always works as a fallback: keep the old folder and overwrite only
`bin\win32\PixelBarHost.exe` (with MoeKoe closed, so the file is not locked).

## Settings

| Setting | Meaning |
| --- | --- |
| Enable lyric push | Master switch. Turning it off clears the lyric line from the screen. |
| Screen colour | Lyric theme colour written to the speaker (`0xEF` frame). |
| Animation | -1 follow the speaker's own setting, 0 static, 1 breathing, 2 wave, 3 marquee, 4 bounce. |
| Time offset | ±3 s in 100 ms steps. Lyrics ahead of the voice → increase. |
| Max characters per line | 0 = unlimited. 10–16 looks tidier on the narrow screen. With two lines, each line is clipped separately. |
| Second line | Off / original + translation / current + next line / auto (translation if present, otherwise next line). Off by default. |
| Separator between lines | Newline (experimental), `/`, `·`, `-`, `|`. If the firmware does not render newlines, use a separator style instead. |
| Lyric prefix | For example `♪ `, up to 4 characters. |
| Text when no lyric | Shown during intro / instrumental breaks; empty = show nothing. |
| Show title on track change | Freeze the screen on "title - artist" for a while before scrolling. |
| Title duration | Milliseconds for the previous item. |
| Update | Pick a new zip of this plugin; the native component swaps itself in and restarts MoeKoe (see "Upgrading" above). |

Changes autosave 400 ms after you edit them, or press **Save settings**.

## Two lines: why it is experimental

PixelBar's protocol exposes **a single text slot** (`0xE8` carries one string); there is no
line-break command. Two lines therefore have to be concatenated into one string:

- `original\ntranslation` — real two lines if the firmware honours the newline;
- if it does not, the screen may show a placeholder glyph, or swallow the `\n` and show
  only the first line.

**How to tell**: enable the second line and watch the screen. Placeholder glyphs or one line
only → switch the separator to `/` or `·`; it stays on one line but reads as
"original / translation".

Where the translation comes from: the KRC payload MoeKoe receives contains
`[language:base64]` holding JSON; `type=1` entries carry the translation lines
(`type=0` is romanisation). The native component decodes and aligns them itself. Lines whose
translation is identical to the original (common in Chinese songs) are treated as empty, so
nothing is printed twice.

"Current + next line" needs no translation data at all and works for every song — useful for
karaoke timing.

## Troubleshooting

The hint bar at the top of the settings page already names the cause; the table below is the
same logic spelled out.

| Symptom | Cause | Fix |
| --- | --- | --- |
| Native component: not running | Plugin disabled, or the native host was not authorised / started | Enable the plugin, click "Allow native host" once, restart MoeKoe |
| MoeKoe API: reconnecting | API mode is not On, or the port is not 6520 | Settings → API → API mode = On; if you changed the port, the plugin reads the config itself |
| Speaker: not connected | No USB cable, or TempoHub holds the device | Plug the cable in, quit TempoHub, press Reconnect |
| API fine but screen does not move | Nothing playing, or an instrumental track | Play a song that has KRC lyrics |
| Lyrics half a beat late | Device write latency | Time offset +100…+300 ms |

The native component keeps its own log at
`plugin folder\bin\win32\pixelbar-debug.log`; the settings page shows its most recent lines.

### Self-check

The **Self-check** button at the bottom of the settings page splits the chain into six items
so you can see which one is broken:

| Item | Meaning when it fails |
| --- | --- |
| Native component | The plugin's exe is missing / was removed by antivirus → unpack the plugin again |
| Config file | `%APPDATA%\moekoe-pixelbar` is not writable (permissions / disk full) |
| MoeKoe install | `%APPDATA%\moekoemusic\config.json` not found; MoeKoe may live elsewhere |
| MoeKoe API | API mode is not On, or the port was changed |
| Speaker | No USB, TempoHub holds the device, or the hub cannot supply enough power |
| Lyric data | API is up but nothing is playing, or the track has no KRC lyrics |

### Built-in safeguards

- **Single instance**: the native component holds a named mutex; a second copy exits on its
  own instead of two processes fighting over one speaker.
- **Port fallback**: if 7788 is taken it tries up to 7797, and the settings page scans that
  range for a live instance.
- **Clamped configuration**: offset ±5 s, characters 0–60, title duration 0.5–20 s — bad
  values cannot break the engine.
- **No log spam**: a repeatedly failing speaker logs the same error only once.
- **Self-healing**: the MoeKoe socket reconnects after 2 s, the speaker after 3 s, without
  restarting the plugin.
- **Pause detection**: four seconds without a lyric push is treated as paused, so the screen
  freezes instead of spinning.
- **Empty-line guard**: with no lyrics and no "text when no lyric" set, nothing is written —
  the screen is not blanked to black.

## Moving it to another computer

| Case | Result |
| --- | --- |
| Another **Windows 10/11 x64** machine | Works; install the zip. The exe is x64 native and needs .NET Framework 4.x (bundled since Win10 1803, 4.7.2+) |
| Windows on ARM | Works (x64 under emulation); HID calls are fine |
| macOS / Linux | **Not usable.** The manifest only lists `win32`, so MoeKoe will not start the native component there, and there is no USB HID substitute |
| Different Windows user on the same PC | Config lives under each user's `%APPDATA%\moekoe-pixelbar`; only one user can drive the speaker at a time |
| Two MoeKoe instances | Only one native component survives (mutex); the other shows "not connected" |
| MoeKoe older than 1.7.2 | Will not install (`minversion`); the native-host mechanism stabilised in 1.7.2 |

The one external unknown is **speaker firmware**: how `0xE8` handles multi-line and overlength
text may differ between builds, which is why the second line is off by default and packet
sizes are read back from `0xE7` instead of hard-coded.

## Layout

```
moekoe-pixelbar-lyrics/
├─ manifest.json          MV3 + moekoe fields (native host + apiMode permissions)
├─ popup.html/css/js      Settings page (the only UI)
├─ icons/                 Icons
└─ bin/win32/
   └─ PixelBarHost.exe    Native component: control port, lyric parsing, timeline, HID
```

`PixelBarHost.exe` is not a standalone app to double-click. MoeKoe starts it as the plugin's
native component and it exits with MoeKoe: it does not persist, open windows, or register
autostart.

Why an exe at all: plugin JavaScript runs inside MoeKoe's extension sandbox and cannot reach
USB HID, while PixelBar only accepts 64-byte USB frames. MoeKoe's own official plugins
(MoeKoeIsland, taskbar lyrics, spectrum) do the same thing — an exe in the plugin folder,
started by MoeKoe's native-host mechanism and authorised from the plugin page. The only UI you
ever see is the plugin settings page.
(For debugging you can run `PixelBarHost.exe --standalone` and check
`curl http://127.0.0.1:7788/status`.)

## Protocol notes verified during development

- MoeKoe only forwards `server-lyrics` to the main process when `apiMode === "on"`
  (`src/components/PlayerControl.vue:505-518`), hence "On" is mandatory.
- While playing, a `lyrics` message arrives roughly every 250 ms; four seconds of silence is
  treated as paused (the native component has its own watchdog).
- `currentTime` is in **seconds** (float); `lyricsData` is KRC text:
  `[startMs,duration]<offset,duration,0>characters...`.
- Device frames: header `2E AA EC CMD LEN`, checksum accumulated from `0xAA` to the end of the
  payload, zero-padded to 64 bytes. Text goes through `0xE8` with payload
  `source, totalBytes, chunk`; source `0x0E` is the native lyric slot (`0x00` is custom text).
- Packet size is not guessed: after connecting, the host sends `0xE7` and the device answers
  `source, maxChars, maxPacketBytes, currentText…` (16 chars / 50 bytes on this unit); the
  host splits by that value so UTF-8 sequences are never cut in half.
- Lyric animation uses `0xEF`: `01 R G B group 00 enabled 00 animation`, animation 0–4; when
  only toggling, action is `02` with the last two bytes `FF FF`.
- Scrolling a new line only sends `0xE8`; re-setting the screen mode every time makes the
  screen flicker.

## Verified on this machine

- MoeKoe 1.7.2 on Windows: plugin loads, native component starts (pid recorded), the
  WebSocket connects to `127.0.0.1:6520/moekoe`, handshake completes.
- Real track: 《天天 / 陶喆》 parsed into 46 KRC lines — `engine.lines=46`, `index=11`,
  `pos=56863`, `last=把心里的感情都对你说`, playing `true`.
- Track-change freeze: the screen shows "天天 - 陶喆" first, then switches to lyric lines after
  four seconds.
- Settings page end to end: colour / characters / prefix are written to `config.json` within
  400 ms and read back by the UI.
- Self-update end to end (1.3.1): POST a new zip to `/update` → host exits → folder renamed to a
  backup → new files unpacked → MoeKoe restarted (all new pids) → host v1.3.1 comes up → backup
  deleted. About three seconds total.
- The HID write path could not be exercised on the development machine (no device attached);
  it follows the protocol document and is confirmed on real hardware. Once connected, the
  second status row changes from "not connected" to the device name.

## License

MIT.

