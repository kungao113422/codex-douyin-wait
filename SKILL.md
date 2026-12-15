---
name: douyin-wait
description: 管理 Windows 上等待 Codex 回复时的抖音与哔哩哔哩（B 站）网页窗口。用户要启用、切换默认平台、暂停、恢复、检查或排查自动开关窗口时使用。
---

# 等回复时看抖音或哔哩哔哩

项目的 `.codex/hooks.json` 自动调用本技能的 `scripts/Wait.exe hook`。普通提问无需调用技能或手动启动播放器。仅在用户需要管理这个功能时执行下列操作。

- **切换平台**　每次提问会先显示 3 秒选择栏，点击即可立即打开。观看中也能在顶部切换。用户明确要求以后默认使用某个平台时，可将 `%LOCALAPPDATA%\CodexDouyinWait\platform.txt` 写为纯文本 `bilibili` 或 `douyin`，仅在用户明确要求时更改。此偏好按 Windows 用户共享，文件修改在下次开窗时生效。不要改写网页缓存。
- **暂停**　在本技能的 scripts 目录创建空文件 `paused`。已开的等待窗口也会自动退出。
- **恢复**　仅移除本技能自己的 `scripts/paused` 标记。检查项目四个事件是否都已注册，提醒用户在 Codex 设置的 Hooks 中亲自审核仍未信任的项。不要代写信任记录。
- **检查**　执行 `scripts/Wait.exe check` 验证 WebView2，检查暂停标记和项目钩子的路径。组件就绪、配置已发现、用户已信任和实际触发要分别确认。
- **修复**　若二进制丢失或 Office 更新导致加载失败，检查 64 位 Office 的 Power Query 组件、Edge WebView2 运行时和 .NET Framework，确认 `Wait.cs` 和 `Player.cs` 齐全后，使用同目录的 `build.ps1` 重新编译。保留其他钩子与设置。
- **停用**　可在设置里禁用本项目的四条 Wait.exe 规则。仅需要临时停止时使用暂停标记。

当 Codex 桌面窗口在前台时，UserPromptSubmit 启动独立选择窗口。首次默认抖音，之后自动沿用上次所选平台。抖音尝试播放首条可见视频，B 站打开首页供用户选片。Stop 和 Interrupt 按会话和轮次关窗，SessionEnd 负责会话结束清理。若等待窗口仍在前台则尝试切回原窗口。只允许一个等待窗口，关闭后本轮不会主动重开。若缺少结束信号，最迟 30 分钟自动关闭。

登录状态和缓存由 WebView2 保存在 `%LOCALAPPDATA%\CodexDouyinWait\WebView2`，不读取普通浏览器登录信息。遇到网站登录、验证或播放限制，由用户在窗口中操作。不要关闭用户其他窗口、自动滑动或代登录。
