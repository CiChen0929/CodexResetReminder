# Codex Reset Reminder

![Widget with example values](detail.png)

A small Windows widget for Codex. The ring shows the remaining five-hour allowance. The clock counts down to the expected reset. A selectable alarm and desktop notification mark the scheduled time.

## Getting started

1. Download the unsigned **CodexResetReminder.exe** from [Releases](https://github.com/CiChen0929/CodexResetReminder/releases). Run it on Windows 10 or 11 with .NET Framework 4.8.
2. Use Codex locally to generate usage data. Hover to see the reset time, drag to move, double-click to hide, and click the tray icon to restore.
3. Right-click for **Usage details**, **Alert sound**, or **Start at sign-in**. Optional sign-in startup starts in the tray.

Choose Morning light, a classical arrangement, or import a local WAV or MP3. Keep the file in place. Music previews last up to 12 seconds. Real alarms play from the beginning and loop for up to five minutes. Stop or snooze for five minutes from the popup. Short chimes and silent mode are also available.

Chinese Windows display languages select Simplified Chinese. All others select English. Restart the widget after switching languages.

## Local data and limitations

Every 5 seconds the widget checks recent logs in `%CODEX_HOME%\sessions` or `%USERPROFILE%\.codex\sessions` for five-hour and weekly usage. When the Microsoft Store version of Codex is running, the widget also requests account usage from Codex via its local app server once per minute, on opening Usage details, and on Refresh now. This read-only online check does not send model prompts. Data older than three minutes is hidden. Times are local. Missing, delayed or changed log records can affect the display. Alerts use the recorded reset time and cannot confirm server availability or change quotas. A missed alert can appear on the next launch.

To uninstall, disable sign-in startup, exit from the tray and remove the executable and its settings folder at `%LOCALAPPDATA%\CodexResetReminder`. This is an independent utility.

## Build

Run `.\build.ps1` in Windows PowerShell to produce `bin\CodexResetReminder.exe`. Run `.\test.ps1` for offline tests covering usage updates, reset timing, snooze persistence and embedded sounds.

---

## 中文说明

这款 Windows 小悬浮窗显示 Codex 五小时剩余额度和重置倒计时。到达本机记录的预计重置时间时，程序播放所选闹铃并弹窗提醒。错过的提醒可在下次启动时补发。

1. 从[发布页](https://github.com/CiChen0929/CodexResetReminder/releases)下载未签名的 **CodexResetReminder.exe**，在安装了 .NET Framework 4.8 的 Windows 10 或 11 上运行。
2. 在本机使用 Codex 产生用量记录。悬停查看重置时间，拖动调整位置，双击隐藏，单击托盘图标找回。
3. 右键打开「用量详情」查看五小时和每周额度，也可设置「提醒声音」或开启「登录时启动」。自启时默认收在托盘。

在「提醒声音」中选择晨光、古典与改编，或导入本地 WAV / MP3。请保留原文件。试听最多 12 秒，正式闹铃从头播放，循环最多 5 分钟。可点击「停止」或「5 分钟后再响」。另可选择短提示音或静音。

启动时按 Windows 显示语言自动匹配。中文环境显示简体中文，其他语言显示英文。修改系统显示语言后请重启程序。

程序每 5 秒检查本机日志。运行微软商店版 Codex 时，程序每分钟通过 Codex 客户端在线只读查询额度，打开用量详情或点击「立即刷新」也会查询。查询不会发送模型请求。超过三分钟未更新的数据会隐藏。记录延迟、缺失或格式变化可能影响显示。实际额度以 Codex 为准，程序不会操作账户或重置额度。

卸载时先取消「登录时启动」，从托盘退出，再删除程序和 `%LOCALAPPDATA%\CodexResetReminder` 设置目录。自行构建请在 Windows PowerShell 运行 `.\build.ps1`，输出位于 `bin\CodexResetReminder.exe`。运行 `.\test.ps1` 可离线检查用量更新、重置计时、延后提醒和内置音效。

## Audio credits / 闹铃来源

Morning light is an original instrumental generated with Sound. The other three excerpts are synthesized arrangements based on public-domain editions of [Pachelbel, Canon, Archiv für Musikwissenschaft I, 1919](https://imslp.org/wiki/Canon_and_Gigue_in_D_Major_(Pachelbel,_Johann)) and [Beethoven, Für Elise, Ludwig Nohl, Neue Briefe Beethovens, 1867](https://imslp.org/wiki/Fur_elise). The rock backing is a new arrangement. No third-party recordings are included. Re-render the classical excerpts with Python and NumPy using classical.py.
