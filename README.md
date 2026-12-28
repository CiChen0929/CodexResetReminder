# Codex Reset Reminder

![Widget with example values](detail.png)

A small Windows widget for Codex. The ring shows the remaining five-hour allowance. The clock counts down to the expected reset. A selectable alarm and desktop notification mark the scheduled time.

## Getting started

1. Download the unsigned **CodexResetReminder.exe** from [Releases](https://github.com/CiChen0929/CodexResetReminder/releases). Run it on Windows 10 or 11 with .NET Framework 4.8.
2. Sign in once with ChatGPT in the Microsoft Store version of Codex. You can then quit the desktop app and run the widget on its own. Hover to see the reset time, drag to move, double-click to hide, and click the tray icon to restore.
3. Right-click for **Usage details**, **Alert sound**, or **Start at sign-in**. Optional sign-in startup starts in the tray.

Right-click **Software updates** to check now, see the last successful check, disable automatic checks or restore a skipped version. By default, the widget checks the latest stable release on GitHub once every 24 hours while running. Failed checks retry after an hour. The request contains no Codex credentials or usage data. **Later** defers the prompt to the next daily check. Only **Update now** downloads the EXE. You can cancel during download. The widget verifies its size, SHA-256 digest from GitHub, assembly name and version, then replaces the executable and restarts with your settings. If the new process fails to confirm startup within 30 seconds, the helper attempts to restore and restart the previous version. Use a writable local folder. Releases are unsigned, so verification relies on GitHub and the repository owner. Versions before 1.3.0 require a manual upgrade.

**Ring while locked** is on by default. Turn it off in the right-click menu for popup-only reminders while locked, without replay on unlock. Silent mode and volume still apply. This option does not prevent sleep.

**Stay awake on AC** is also on by default. You can turn either option off independently from the right-click menu. Version 1.3.8 did not record an explicit off choice for AC power, so after upgrading you may need to turn it off once more. The widget requests system and process availability while an audible alarm is pending and the PC is plugged in. It allows locking and display timeout. It can increase power use. Manual sleep, lid closure, shutdown and OS power policies may prevent timely alerts. The widget refreshes on resume and retries interrupted reminders.

Under **Alert sound**, adjust the alarm volume (0–100%) independently of Windows. The slider works during playback. Fade in starts at 25% of the selected volume and reaches it over 3, 5, 10 or 15 seconds. Select Off for immediate playback at the chosen level. Defaults are 100% and 5 seconds. The ramp runs once per alert, including when a short sound repeats. Previews and imports use the same settings.

Choose Dawn · Variation 1 (default), Joy · Variation 7, Night · Aria, Metal pipe falling, or silent mode. You can also import a local WAV or MP3. Keep the file in place. Previews play the full audio once unless stopped. Alarms repeat only when another full play fits within five minutes. The five-minute limit still applies to long imports. Stop or snooze for five minutes from the popup. Removed presets and missing custom files fall back to Dawn. An early reset alarm requires a drop in usage and a reset time more than a minute later than the previous one. Preview and sound selection are disabled while a real reminder is open. The cancel snooze command shows the scheduled time.

Chinese Windows display languages select Simplified Chinese. All others select English. Restart the widget after switching languages.

## Local data and limitations

When usage is zero, a later reset time is accepted immediately without an early alarm, including after standby. Otherwise a drop in usage or a reset time shift of more than a minute before the scheduled reset triggers verification. The widget requests a reading about every 30 seconds and holds back the new values until at least three consistent readings span two minutes. Returning to the original usage trend or losing the connection cancels verification. Scheduled alarms still use the last confirmed time.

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

右键菜单中的「锁屏时响铃」默认开启。取消勾选后，锁屏期间到期的提醒只保留弹窗，解锁后不补响。静音和音量设置仍然有效。此开关不改变电脑睡眠行为。

「接电时保持运行」也默认开启。两个开关都能在右键菜单中单独关闭，重启后保留选择。v1.3.8 未单独记录接电选项的关闭状态，升级后如需关闭，请重新取消勾选。启用后，在接通电源且有待响闹铃时，程序请求 Windows 暂缓自动睡眠。仍可锁屏、熄屏，耗电会增加。拔电、静音、退出程序或没有待响提醒时释放请求。手动睡眠、合盖、关机或系统电源策略仍可能影响准时提醒。恢复运行后会刷新额度，并尝试补响被中断的提醒。

在「提醒声音」中拖动「闹铃音量」滑块（0–100%），播放时也能调整，不改变 Windows 或其他应用的音量。「渐响」从设定音量的 25% 开始，可选 3、5、10、15 秒或关闭。默认音量 100%，渐响 5 秒。每次提醒只渐响一次，短铃声循环时音量会继续上升。试听和导入的音频使用相同设置。

「提醒声音」提供晨光 · 变奏一（默认）、雀跃 · 变奏七、静夜 · 咏叹调、钢管掉落和静音。也可导入本地 WAV 或 MP3，请保留原文件。试听完整播放一次，可随时停止。正式闹铃最多播放 5 分钟，剩余时间不够完整播放一遍时不再循环，可停止或延后 5 分钟。旧版内置铃声和缺失的自定义文件自动回退到晨光 · 变奏一。用量下降且下一次重置时间比原计划推迟超过一分钟时，程序会先核实是否提前重置。正式提醒弹出期间暂停试听和换铃。右键菜单的「取消稍后提醒」会显示下次提醒时间。

启动时按 Windows 显示语言自动匹配。中文环境显示简体中文，其他语言显示英文。修改系统显示语言后请重启程序。

右键进入「软件更新」，可查看当前版本和上次成功检查的时间、手动检查更新、关闭自动检查或撤销跳过。默认在运行时每 24 小时检查一次 GitHub 正式版，失败后 1 小时再试。检查请求不包含 Codex 登录信息或额度数据。「稍后提醒」会推迟至下一次日常检查。只有点击「立即更新」才会下载，下载期间可取消。程序核对文件大小、GitHub 提供的 SHA-256、程序集名称和版本号，再原位替换并重启，保留已有设置。若新版在 30 秒内未确认启动，更新助手会尝试恢复并启动旧版。请把 EXE 放在有写入权限的本地文件夹。程序未签名，校验依赖 GitHub 和仓库发布者。低于 v1.3.0 的版本需要手动升级一次。

已用比例为零时，待机后返回的更晚重置时间会直接更新，不触发提前响铃。其他情况下，在原定重置时间前，已用比例下降或重置时间偏移超过一分钟时，悬浮窗会显示「正在核实额度变动」。核实期间约每 30 秒查询一次，至少三次一致读数覆盖两分钟才采用新数据。读数恢复正常或查询失败会取消本轮核实，正常到点提醒仍按已确认的时间触发。

程序通过 Windows 安装记录找到 Codex 自带的命令行工具，每分钟短暂启动一次来联网查询额度。打开用量详情或点击「立即刷新」也会查询。请保留 Codex 安装和有效登录。查询不发送模型请求。悬浮窗自动跟随当前 Codex 账号。检测到换号或退出登录时会清除旧额度、倒计时和待响提醒。右键查看当前账号，点击「立即刷新」可提前检查。程序仅用邮箱与工作区名称的本地组合哈希识别账号变化，不保存密码或访问令牌。超过三分钟未更新的数据会隐藏。提醒依据本机记录的预计重置时间，实际额度以 Codex 为准。

卸载时先取消「登录时启动」，从托盘退出，再删除程序和 `%LOCALAPPDATA%\CodexResetReminder` 设置目录。自行构建请在 Windows PowerShell 运行 `.\build.ps1`，输出位于 `bin\CodexResetReminder.exe`。运行 `.\test.ps1` 可离线检查用量更新、重置计时、延后提醒和内置音效。

## Audio credits / 闹铃来源

J. S. Bach, Goldberg Variations, BWV 988. Piano by Kimiko Ishizaka, Open Goldberg Variations ([CC0](https://creativecommons.org/publicdomain/zero/1.0/)). Edited for duration and loudness, with fades and mono MP3 conversion.

- [Variation 1](https://commons.wikimedia.org/wiki/File:Kimiko_Ishizaka_-_02_-_Variatio_1_a_1_Clav.ogg)
- [Variation 7](https://commons.wikimedia.org/wiki/File:Kimiko_Ishizaka_-_08_-_Variatio_7_a_1_ovvero_2_Clav.ogg)
- [Aria](https://commons.wikimedia.org/wiki/File:Kimiko_Ishizaka_-_01_-_Aria.ogg)

[Metal Pipe Falling on Concrete in Basement](https://freesound.org/people/RutgerMuller/sounds/104355/) by RutgerMuller ([CC0](https://creativecommons.org/publicdomain/zero/1.0/)). Trimmed, filtered, faded and converted to mono MP3. 钢管掉落音效使用 RutgerMuller 的 CC0 实录。
