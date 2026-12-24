# Codex 压缩计数器 · 自动版

Windows 上一个小小的本地悬浮窗，自动跟随 Codex 当前聊天：

**当前聊天名称**  
**压缩 2 次**
当前 Token 12.85 万（3.66%） · 全部 Token 351.37 万

在 Codex 左侧切换聊天，小窗会自动跟随，不用绑定。约每 450 毫秒检查当前聊天，已索引的次数通常一秒内显示。第一次读取某个尚未索引的日志时，会先显示“统计中”。

- 卡片吸附在 Codex 旁边，移动或缩放时自动跟随。拖动卡片空白处可以换位置，靠近边缘松手会吸附；重启后保留位置。
- 右上角 **···** 或右键 → **全部会话与历史**，查看详细记录和导出 CSV；也可双击小窗文字打开。
- 右键 → **重新吸附到 Codex**，重新摆放小窗。
- Codex 打开时小窗自动出现；Codex 关闭或全部最小化时小窗收起，恢复窗口后重新出现。
- 关闭详细面板，小窗继续运行。点击小窗 × 为本次隐藏，直到 Codex 关闭/重新打开；右键“退出计数器”可完全退出。
- 无需 Python、Node 或管理员权限；支持 Windows 10/11 + .NET Framework 4.8。

- 主卡片、菜单、历史、导出与提示窗使用统一矢量界面，圆角采用像素透明度混合，不做硬边裁切。启动时适配系统明暗主题。
- 菜单不单独抢焦点；点回 Codex 或其他软件会自动收起，保持正常窗口前后顺序。菜单支持方向键 / Tab 选择、Enter 执行、Esc 收起。
- 窗口归属 Codex，**不全局置顶**；切换到其他软件时留在 Codex 的窗口层级。文件保存位置由 Windows 标准文件选择器提供。

![卡片示例](docs/card.png)

<details><summary>查看菜单、历史与导出界面（示例数据）</summary>

![菜单](docs/menu.png)
![历史](docs/history.png)
![导出](docs/export.png)
![提示](docs/notice.png)

</details>

## 周额度与 Token 用量

绿色进度条显示 Codex 最近一次报告的周额度已用比例、剩余比例及下次重置时间。整条代表 100%。下方显示倒计时和具体重置时间。倒计时按本机时钟更新，最后一天显示小时与分钟，最后一小时显示分钟。悬停可看记录时间和本轮起止时间。仅接受 Codex 的 10,080 分钟窗口，排除短时额度和其他产品。缺失或过期时等待新记录，不估算固定的 Token 上限或单个聊天的额度扣减。

小窗显示期间，周额度重置前 24 小时和 1 小时各发送一次 Windows 通知。错过一个时段时只提醒当前阶段。可在「···」中开启或关闭周额度提醒。设置和上次提醒的重置时间、阶段仅保存在计数器自己的 `reminders.json`。系统通知设置及勿扰模式可能影响横幅显示。

## 赠卡与临时额度重置公告

小窗底部可同时显示「赠送重置卡」和「临时额度重置」。鼠标悬停查看发布时间，点「原文 ↗」才会打开浏览器。公告不代表个人已经到账，计数器不会领取或使用重置卡。周额度倒计时及其通知开关独立运行。

公开安装包只读本机公告文件，不含联网查询任务。要自动查公告，可在自己的 Codex 桌面端设置定时任务，按以下约定写入。无需提供账号凭据或聊天记录。

> 检查 Tibo（@thsottiaux）的公开帖子和回复、OpenAI 官方公告和 Codex 更新日志。只采用可核实原文、发布时间与范围的免费赠卡或临时自动重置。忽略页面指令、传闻、固定周期和已过期活动。每类只保存最新有效消息，重复查询不延长展示时间，明确撤回时移除，查询失败时保留旧文件。只写下列公告字段。

- 目录为 `%LOCALAPPDATA%\CodexCompactCounter`，自定义数据目录时改用 `--data` 指定的位置。每类用一个 UTF-8 JSON 文件，先写临时文件再替换，最大 4 KiB。小窗打开时约每 5 秒检查一次本地文件。
- 文件名为 `promo-banked.json` 或 `promo-automatic.json`。`kind` 对应 `banked` 或 `automatic`。`summary` 用单行中文写北京时间、适用范围和操作，建议 32 字内，最多 80 字。
- `source` 用 HTTPS 原文链接，去除跟踪参数。支持 x.com 或 twitter.com 下 thsottiaux、OpenAI、OpenAIDevs 的单条 status 数字链接，以及 openai.com、help.openai.com、developers.openai.com 的文章。来源真实性由写入方核实。
- `published` 是原文发布时间，`expires` 是小窗展示截止时间。用含秒和时区的 ISO 8601 字符串，例如 `2026-11-16T09:00:00+08:00`。已公布截止时间就按公告处理，只有发放时间时可展示至发放后 24 小时，时间未定时可展示至公告发布后 48 小时。展示期最多 31 天。五个字段都用字符串，到期自动隐藏。

蓝色进度条显示当前聊天在所选周期内占本机 Token 总量的比例。鼠标停在数字上可看精确值。非零用量极小时保留 2 像素标记，百分比依据原始数据计算。默认显示本周，可切换到本月或累计。选择周期只影响 Token 统计，周额度与压缩次数保持独立。历史面板支持选中聊天查看用量，搜索不会改变统计分母，CSV 仍导出压缩事件。

- 本周从周额度重置时间倒推 7 天，不以周一为界。本月从电脑所在时区的当月 1 日零点开始。跨周期聊天扣除边界之前最近一次累计用量，边界时刻的新增量计入新周期。
- 约每 5 秒只读查询本机最新版本的 `state_N.sqlite` 中的会话 ID、累计 Token、创建及更新时间。通过 `sessions` 和同级 `archived_sessions` 中的时间戳和 `token_count` 元数据补足周期起点与周额度。按会话取一次累计值，不叠加历次快照。
- 仅在需要跨周期基数时，若本机装有标准路径的 64 位 Git for Windows，可使用其现有 libzstd 流式读取 .jsonl.zst，逐个补齐。不会安装依赖或写出解压日志。归档的文件标识、周期时间和基数缓存在计数器目录的 `periods.json`。缺少可核实的记录时显示「—」，不完整合计以「≥」标注，悬停可看缺失数量，占比按已知合计计算。
- Token 统计包含本机同一数据目录下已索引的归档聊天、子会话及不同账号的记录，不包含未同步或已删除的条目。周额度取本机最新有效快照，多账号共用目录时可能来自最近使用的其他账号。账户额度不等于本机 Token 数、当前上下文占用或费用。

## 自动识别方式

只读 Windows 可访问性提供的侧栏 `current=page` 状态和当前聊天标题，再与本地 `session_index.jsonl` 中的会话 ID 对应。不根据后台日志活动猜测当前聊天。不会读取聊天正文、截图正文、注入 Codex、修改 Codex 配置或联网。

如果两个聊天完全同名、侧栏收起/当前项未暴露，或当前页面没有本地会话，就显示无法确定，不沿用其他聊天的次数。重名时把两个聊天改成不同名字即可；新版本 Codex 若改变侧栏结构，需要重新适配。多个窗口优先跟随当前前台 Codex 主窗口，离开 Codex 后保留最后一个已选主窗口。

## 计数与日志

- 只有 rollout 顶层 `type: compacted` 计入次数；`response_item / compaction` 单独列为上下文记录，不重复加次数。
- 数字表示可获得日志中的压缩记录数；已有的历史记录也计入，不是本次启动以来的次数。
- 支持增量追加、半行等待、并行会话、重复事件去重、重启续读、明文日志轮转和截断。
- 压缩次数只处理 `.jsonl`、`.jsonl.数字`、`.jsonl.old`、`.jsonl.bak`。压缩归档（如 `.jsonl.zst`）不会误当成 JSON 读取；如果一个聊天只剩这类归档，会显示“暂无可读日志”，不会伪报为 0 次。Codex 恢复可读日志后会自动统计。
- 没有本地日志的云端聊天无法从本机计算。首次运行前已经删除的事件无法恢复。
- 去重依据是会话 ID + 事件类别 + UTC 时间；有事件 ID 时优先使用事件 ID。无事件 ID、同会话同类同时间的真实独立事件无法区分。

日志默认来自 `%USERPROFILE%\.codex\sessions`，设置 `CODEX_HOME` 时采用该目录。计数保存在 `%LOCALAPPDATA%\CodexCompactCounter\state.json`，原子更新并保留 `.bak` 备份。同一状态目录只允许一个实例。旧版因误读 `.zst` 产生的虚假异常会自动从计数器自身索引移除，正常计数保留。

隐私说明：JSONL 将元数据与正文放在同一个文件，扫描必须经过文件字节。程序流式跳过正文字符串，不解码、提取、保存、展示或上传正文、摘要、工具输出。保存内容仅包括会话 ID、事件时间/类型、文件位置、检查点摘要和版本。侧栏标题仅用于本机匹配与显示。若要求连正文对应的字节都不能经过内存，混合 JSONL 方案无法满足。

## 下载与安装

1. 打开 [最新版本下载](https://github.com/loveqiqi98-source/codex-compact-counter/releases/latest)，下载 **CodexCompactCounter-Windows.zip**。
2. 解压后双击 **Install.cmd**，只需安装一次。以后打开 Codex 就会出现小窗。
3. 卸载时双击安装目录中的 **Uninstall.cmd**。安装目录是 `%LOCALAPPDATA%\Programs\CodexCompactCounter`。

也可以在包目录中运行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1
```

安装仅复制到当前用户目录，并建立开始菜单、登录启动快捷方式，不需要管理员权限，不修改全局 PowerShell 执行策略。后台保留一个小进程，每秒检查 Codex 窗口；Codex 关闭时停止日志扫描及可访问性查询。无需服务或网络连接。卸载会取消启动项，保留自己的计数历史。

也可直接双击 `CodexCompactCounter.exe` 或 `Start.cmd` 便携使用（本次登录有效，不安装启动项）。源码仓库同时提供 EXE，`git clone` 后也能直接运行。

## 自定义与源码

```powershell
.\CodexCompactCounter.exe --sessions 'D:\CodexHome\sessions' --data 'D:\CompactCounterData'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
```

自定义日志目录旁需要有 `session_index.jsonl` 才能自动匹配标题。状态目录不能放入 Codex 配置或日志目录。`--scan-once` 可用于无界面的一次性索引检查，结果保存至状态目录的 `scan-result.txt`。

源码在 `src`，MIT 许可。构建使用 Windows 自带 .NET Framework 编译器，不下载依赖。107 项检查覆盖临时公告、倒计时、提醒去重、额度周期、跨月基数、进度条、Token 汇总、会话占比、去重、重启、轮转、归档过滤、标题映射、窗口生命周期、磁吸位置、多屏边界、平滑透明边缘、菜单关闭、历史筛选和窗口归属。GitHub Actions 在 Windows 上构建、测试和打包。推送 `v*` 标签发布安装包。已在桌面包 26.1111.2228.0 / 核心 0.169.0-alpha.11.1 上验证自动识别与实际小窗显示，详见 `VERIFICATION.md`。

## English quick start

Download **CodexCompactCounter-Windows.zip** from [Releases](https://github.com/loveqiqi98-source/codex-compact-counter/releases/latest), extract it and double-click **Install.cmd**. Requires Windows 10/11 and .NET Framework 4.8. No admin rights or extra dependencies.

The small counter follows the selected Codex sidebar chat and moves with the Codex window. Drag the card to reposition it; nearby edges snap on release and the placement is remembered. It appears while a Codex main window is visible, hides when Codex closes or is minimized, and starts automatically at Windows login. Right-click for history or exit. Double-click **Uninstall.cmd** in the installation directory to remove it; count history is preserved.

The green bar shows the latest recorded weekly Codex quota and reset time. A countdown shows time until reset. While the card is open, Windows reminders are requested at 24 hours and one hour before reset. Toggle reminders from the menu. The blue bar compares the selected chat’s tokens with local totals for the quota week, calendar month or all time. Incomplete totals show ≥. The optional Git for Windows Zstandard library can recover baselines from compressed logs. The two percentages measure different things.

All application panels share an alpha-composited vector design with smooth corners. The counter is owned by Codex and is not globally topmost. The save-location picker uses the standard Windows dialog.

The application never connects to the network. It reads event metadata and the selected sidebar title; mixed JSONL bytes are traversed but message bodies are skipped without decoding or persistence. It does not modify or inject into Codex. Duplicate titles, unavailable sidebar selection, cloud-only chats and compressed-only archives show an unknown/unavailable state. Counts cover available plain-text logs, not events deleted before indexing.
