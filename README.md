# Codex Reset Reminder

![Widget with example values](detail.png)

A small Windows widget for Codex. The ring shows the remaining five-hour allowance. The clock counts down to the expected reset. Three chimes and a desktop notification mark the scheduled time.

## Getting started

1. Download the unsigned **CodexResetReminder.exe** from [Releases](https://github.com/CiChen0929/CodexResetReminder/releases). Run it on Windows 10 or 11 with .NET Framework 4.8.
2. Use Codex locally to generate usage data. Hover to see the reset time, drag to move, double-click to hide, and click the tray icon to restore.
3. Right-click for **Usage details**, **Play three chimes**, or **Start at sign-in**. Optional sign-in startup starts in the tray.

Chinese Windows display languages select Simplified Chinese. All others select English. Restart the widget after switching languages.

## Local data and limitations

Every 15 seconds the widget checks recent logs in `%CODEX_HOME%\sessions` or `%USERPROFILE%\.codex\sessions` for five-hour and weekly usage. No network calls or model requests are made. Times are local. Missing, delayed or changed log records can affect the display. Alerts use the recorded reset time and cannot confirm server availability or change quotas. A missed alert can appear on the next launch.

To uninstall, disable sign-in startup, exit from the tray and remove the executable and its settings folder at `%LOCALAPPDATA%\CodexResetReminder`. This is an independent utility.

## Build

Run `.\build.ps1` in Windows PowerShell to produce `bin\CodexResetReminder.exe`.

---

## 中文说明

这款 Windows 小悬浮窗显示 Codex 五小时剩余额度和重置倒计时。到达本机记录的预计重置时间时，程序响三声并弹窗提醒。错过的提醒可在下次启动时补发。

1. 从[发布页](https://github.com/CiChen0929/CodexResetReminder/releases)下载未签名的 **CodexResetReminder.exe**，在安装了 .NET Framework 4.8 的 Windows 10 或 11 上运行。
2. 在本机使用 Codex 产生用量记录。悬停查看重置时间，拖动调整位置，双击隐藏，单击托盘图标找回。
3. 右键打开「用量详情」查看五小时和每周额度，也可试听三声或开启「登录时启动」。自启时默认收在托盘。

启动时按 Windows 显示语言自动匹配。中文环境显示简体中文，其他语言显示英文。修改系统显示语言后请重启程序。

程序每 15 秒检查本机 Codex 会话日志，不联网，不调用模型。记录延迟、缺失或格式变化可能影响显示。实际额度以 Codex 为准，程序不会操作账户或重置额度。

卸载时先取消「登录时启动」，从托盘退出，再删除程序和 `%LOCALAPPDATA%\CodexResetReminder` 设置目录。自行构建请在 Windows PowerShell 运行 `.\build.ps1`，输出位于 `bin\CodexResetReminder.exe`。
