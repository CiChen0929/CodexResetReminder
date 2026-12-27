# Codex Reset Reminder

![Widget with example values](detail.png)

A small Windows widget for Codex. The ring shows the remaining five-hour allowance. The clock counts down to the expected reset. A selectable alarm and desktop notification mark the scheduled time.

## Getting started

1. Download the unsigned **CodexResetReminder.exe** from [Releases](https://github.com/CiChen0929/CodexResetReminder/releases). Run it on Windows 10 or 11 with .NET Framework 4.8.
2. Sign in once with ChatGPT in the Microsoft Store version of Codex. You can then quit the desktop app and run the widget on its own. Hover to see the reset time, drag to move, double-click to hide, and click the tray icon to restore.
3. Right-click for **Usage details**, **Alert sound**, or **Start at sign-in**. Optional sign-in startup starts in the tray.

Right-click **Software updates** to check now, see the last successful check, disable automatic checks or restore a skipped version. By default, the widget checks the latest stable release on GitHub once every 24 hours while running. Failed checks retry after an hour. The request contains no Codex credentials or usage data. **Later** defers the prompt to the next daily check. Only **Update now** downloads the EXE. You can cancel during download. The widget verifies its size, SHA-256 digest from GitHub, assembly name and version, then replaces the executable and restarts with your settings. If the new process fails to confirm startup within 30 seconds, the helper attempts to restore and restart the previous version. Use a writable local folder. Releases are unsigned, so verification relies on GitHub and the repository owner. Versions before 1.3.0 require a manual upgrade.

Choose Morning light, a classical arrangement, or import a local WAV or MP3. Keep the file in place. Music previews last up to 12 seconds. Real alarms play from the beginning and loop for up to five minutes. Stop or snooze for five minutes from the popup. Short chimes and silent mode are also available.

Chinese Windows display languages select Simplified Chinese. All others select English. Restart the widget after switching languages.

## Local data and limitations

The widget locates the installed Codex command-line tool through Windows and runs it briefly every minute, on opening Usage details and on Refresh now. This requires internet access and a valid local sign-in. No model prompts are sent. The widget automatically follows the current Codex account. On detecting a switch or sign-out it clears the previous quota, countdown and alarms. It saves a local hash of the email and workspace name to detect changes, without storing passwords or access tokens. Data older than three minutes is hidden. Alerts use the recorded local reset time and cannot confirm availability or change quotas. A missed alert can appear on the next launch.

To uninstall, disable sign-in startup, exit from the tray and remove the executable and its settings folder at `%LOCALAPPDATA%\CodexResetReminder`. This is an independent utility.

## Build

Run `.\build.ps1` in Windows PowerShell to produce `bin\CodexResetReminder.exe`. Run `.\test.ps1` for offline tests covering usage updates, reset timing, snooze persistence and embedded sounds.

---

## 中文说明

这款 Windows 小悬浮窗显示 Codex 五小时剩余额度和重置倒计时。到达本机记录的预计重置时间时，程序播放所选闹铃并弹窗提醒。错过的提醒可在下次启动时补发。

1. 从[发布页](https://github.com/CiChen0929/CodexResetReminder/releases)下载未签名的 **CodexResetReminder.exe**，在安装了 .NET Framework 4.8 的 Windows 10 或 11 上运行。
2. 先在微软商店版 Codex 登录 ChatGPT 账号。之后可以完全退出 Codex 桌面端，单独运行悬浮窗。悬停查看重置时间，拖动调整位置，双击隐藏，单击托盘图标找回。
3. 右键打开「用量详情」查看五小时和每周额度，也可设置「提醒声音」或开启「登录时启动」。自启时默认收在托盘。

在「提醒声音」中选择晨光、古典与改编，或导入本地 WAV / MP3。请保留原文件。试听最多 12 秒，正式闹铃从头播放，循环最多 5 分钟。可点击「停止」或「5 分钟后再响」。另可选择短提示音或静音。

启动时按 Windows 显示语言自动匹配。中文环境显示简体中文，其他语言显示英文。修改系统显示语言后请重启程序。

右键进入「软件更新」，可查看当前版本和上次成功检查的时间、手动检查更新、关闭自动检查或撤销跳过。默认在运行时每 24 小时检查一次 GitHub 正式版，失败后 1 小时再试。检查请求不包含 Codex 登录信息或额度数据。「稍后提醒」会推迟至下一次日常检查。只有点击「立即更新」才会下载，下载期间可取消。程序核对文件大小、GitHub 提供的 SHA-256、程序集名称和版本号，再原位替换并重启，保留已有设置。若新版在 30 秒内未确认启动，更新助手会尝试恢复并启动旧版。请把 EXE 放在有写入权限的本地文件夹。程序未签名，校验依赖 GitHub 和仓库发布者。低于 v1.3.0 的版本需要手动升级一次。

程序通过 Windows 安装记录找到 Codex 自带的命令行工具，每分钟短暂启动一次来联网查询额度。打开用量详情或点击「立即刷新」也会查询。请保留 Codex 安装和有效登录。查询不发送模型请求。悬浮窗自动跟随当前 Codex 账号。检测到换号或退出登录时会清除旧额度、倒计时和待响提醒。右键查看当前账号，点击「立即刷新」可提前检查。程序仅用邮箱与工作区名称的本地组合哈希识别账号变化，不保存密码或访问令牌。超过三分钟未更新的数据会隐藏。提醒依据本机记录的预计重置时间，实际额度以 Codex 为准。

卸载时先取消「登录时启动」，从托盘退出，再删除程序和 `%LOCALAPPDATA%\CodexResetReminder` 设置目录。自行构建请在 Windows PowerShell 运行 `.\build.ps1`，输出位于 `bin\CodexResetReminder.exe`。运行 `.\test.ps1` 可离线检查用量更新、重置计时、延后提醒和内置音效。

## Audio credits / 闹铃来源

Morning light is an original instrumental generated with Sound. The other three excerpts are synthesized arrangements based on public-domain editions of [Pachelbel, Canon, Archiv für Musikwissenschaft I, 1919](https://imslp.org/wiki/Canon_and_Gigue_in_D_Major_(Pachelbel,_Johann)) and [Beethoven, Für Elise, Ludwig Nohl, Neue Briefe Beethovens, 1867](https://imslp.org/wiki/Fur_elise). The rock backing is a new arrangement. No third-party recordings are included. Re-render the classical excerpts with Python and NumPy using classical.py.
