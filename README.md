# douyin-wait · 等回复时刷抖音

等 Codex 写完代码，顺手刷几条抖音，回过神才发现回复早就好了。**douyin-wait 让这次刷视频跟着一轮对话开始和结束。**

在 Windows 桌面版 Codex 中发送提示词后，程序会打开一个独立的抖音网页窗口，尝试播放第一条视频。你自己划下一条。回复完成或你中断任务时，窗口自动关闭。如果你还在看视频，程序会尝试切回原来的 Codex 窗口。

> **安装前先看**　当前版本依赖 64 位 Windows、Edge WebView2 和特定 Office 组件。自动开关窗口由 Codex Hooks 触发。只复制 `SKILL.md` 无法启用这个功能。

## 主要功能

| 发生了什么 | 程序怎么做 |
| --- | --- |
| 在前台的 Codex 窗口发送提示词 | 收到 `UserPromptSubmit` 后打开[抖音推荐页](https://www.douyin.com/?recommend=1)，尝试播放首条可见视频 |
| Codex 回复完成，或你中断任务 | 收到 `Stop` 或 `Interrupt` 后，按会话和轮次关闭对应的等待窗口 |
| 会话结束或原来的 Codex 窗口消失 | 收到 `SessionEnd` 或检测到原窗口已关闭时，关闭等待窗口 |
| 等待满 30 分钟 | 即使任务仍在运行，也会关闭等待窗口，Codex 继续处理任务 |
| 你已经切去其他应用 | 等待窗口照常关闭，不主动抢回焦点 |
| 多个任务同时运行 | 同一 Windows 登录会话中最多显示一个等待窗口，后来的任务不会另开一个 |

程序只控制自己创建的窗口，不会关闭你在浏览器里打开的抖音标签页。它不自动划视频，也不会代你登录。

## 安装方法

### 1. 检查环境

使用支持 [Hooks](https://developers.openai.com/codex/hooks/) 的 Windows 桌面版 Codex，准备好 64 位 PowerShell、.NET Framework 4.x 的 x64 编译器和 [Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)。

[构建脚本](scripts/build.ps1)和[窗口程序](scripts/Wait.cs)都从以下固定目录查找 64 位 Office 的 Power Query 组件。先在 PowerShell 中检查文件是否齐全。

```powershell
$bin = Join-Path $env:ProgramFiles 'Microsoft Office\root\Office16\ADDINS\Microsoft Power Query for Excel Integrated\bin'
$files = @(
    "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    "$bin\Microsoft.Web.WebView2.Core.dll"
    "$bin\Microsoft.Web.WebView2.WinForms.dll"
    "$bin\WebView2Loader.dll"
)
$files | Where-Object { -not (Test-Path -LiteralPath $_ -PathType Leaf) }
```

没有输出表示这四个文件都在。如果列出缺失路径，先补齐对应组件。只有 WebView2 Runtime 仍然无法满足当前版本对 Office DLL 的依赖。若组件装在其他位置，需要同时调整两个源文件中的路径再编译。

### 2. 放入目标项目并编译

在 GitHub 上选择 **Code → Download ZIP**，解压后将包含 [SKILL.md](SKILL.md) 的目录命名为 `douyin-wait`，放进目标项目的 `.agents\skills\` 目录。如果目录不存在，先创建它。下面以 `C:\Projects\demo` 为例。

```text
C:\Projects\demo\
└── .agents\skills\douyin-wait\
    ├── SKILL.md
    ├── agents\openai.yaml
    └── scripts\
        ├── Wait.cs
        └── build.ps1
```

在**目标项目根目录**打开 PowerShell，运行以下命令。后续命令也从这里执行。

```powershell
& .\.agents\skills\douyin-wait\scripts\build.ps1
```

脚本生成 `scripts\Wait.exe` 并自动执行一次 `check`。成功时会打印 WebView2 运行时版本和 WinForms 程序集信息。此时还没有注册自动触发规则。

### 3. 注册四个项目钩子

下面的 PowerShell 片段使用本机的绝对路径生成 `.codex\hooks.json`。示例采用不含空格和特殊字符的项目路径。若项目已有这个文件，片段只显示待合并的配置，保留原文件。

```powershell
$exe = (Resolve-Path -LiteralPath '.\.agents\skills\douyin-wait\scripts\Wait.exe' -ErrorAction Stop).Path
if ($exe -match '[^\p{L}\p{N}_.:\\-]') { throw '此示例需要不含空格和特殊字符的路径。' }
$hooks = [ordered]@{}
foreach ($event in 'UserPromptSubmit', 'Stop', 'Interrupt', 'SessionEnd') {
    $handler = @{ type = 'command'; command = "$exe hook"; timeout = 3 }
    $hooks[$event] = @(@{ hooks = @($handler) })
}
$json = @{ hooks = $hooks } | ConvertTo-Json -Depth 8
$path = Join-Path (Get-Location).Path '.codex\hooks.json'
if (Test-Path -LiteralPath $path) {
    $json
} else {
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $path))
    [IO.File]::WriteAllText($path, $json, [Text.UTF8Encoding]::new($false))
}
```

**已有配置时**，把输出中 `hooks` 下缺少的事件加入原文件。若同名事件已经存在，把包含 `Wait.exe hook` 的规则组追加到该事件的数组里，每个事件只保留一份本工具的规则。移动项目后也要更新这四条路径。

### 4. 在 Codex 中审核

用 Codex 打开目标项目，确认你信任该项目的本地配置。打开 **设置 → Hooks**，核对四条命令都指向刚编译的 `Wait.exe hook`，再逐条审核并信任。建议先启用三个关窗事件，最后启用 `UserPromptSubmit`。

如果列表为空，确认打开的是目标项目，检查[项目的信任设置](https://developers.openai.com/codex/config-reference/)，再重新打开项目。Codex 能发现[技能](https://developers.openai.com/codex/skills/)和允许钩子执行是两个独立步骤。

## 使用方法

保持 Codex 桌面窗口在前台，像平时一样发送问题。**不用在每条提示词前加 `$douyin-wait`**。首次访问时，抖音可能要求登录、验证或点击播放。你可以提前关掉等待窗口，Codex 会继续处理任务。

如需临时暂停，在目标项目根目录运行

```powershell
New-Item -ItemType File -Path '.\.agents\skills\douyin-wait\scripts\paused' -Force | Out-Null
```

已打开的等待窗口也会关闭。要从下一次提问恢复，移除这个标记文件

```powershell
Remove-Item -LiteralPath '.\.agents\skills\douyin-wait\scripts\paused'
```

要长期停用，在 Codex 的 Hooks 设置中禁用本项目的四条 `Wait.exe` 规则。

## 输入与输出示例

### 示例一　发送一条普通提示词

**输入**　你在 Codex 中发送「帮我梳理这个项目的目录结构，并说明程序从哪里开始执行。」

**可见输出**　桌面出现「抖音 · 等待 Codex 回复」窗口，你可以滚动切换视频。Codex 完成回复后，窗口关闭。如果你仍在看抖音，程序会尝试切回原窗口，项目分析结果显示在原对话里。回复很快时，窗口可能在视频加载前就已关闭。

### 示例二　检查本机依赖

**PowerShell 输入**

```powershell
& .\.agents\skills\douyin-wait\scripts\Wait.exe check
```

**一次实际运行的输出**（版本号因电脑而异）

```text
158.0.4370.61
Microsoft.Web.WebView2.WinForms, Version=1.0.2365.46, Culture=neutral, PublicKeyToken=2a8ab48044d2601e
```

这个命令只检查组件能否加载。要验证自动开关，请在 Codex 桌面端发起一次任务，等窗口出现后中断任务，确认窗口随之关闭。

## 使用边界与隐私

- 前台检测依据是进程名 `Codex` 或 `ChatGPT`。在浏览器、终端或编辑器里发消息通常不会打开等待窗口。Windows 也可能限制自动切回前台。
- 钩子从标准输入读取事件 JSON，程序只使用 `hook_event_name`、`session_id` 和 `turn_id`，不会把提示词或回复正文发给抖音。
- 独立网页窗口会连接抖音，登录状态和缓存保存在 `%LOCALAPPDATA%\CodexDouyinWait\WebView2`。它与日常浏览器的登录状态分开，关窗后这些数据仍会保留。
