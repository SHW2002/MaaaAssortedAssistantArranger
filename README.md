# Maaa Assorted Assistant Arranger

[English](README.md) | [简体中文](README_CN.md)

A Windows desktop hub for running daily game assistants in sequence, monitoring their processes, and handling notifications and cleanup. MAAA is independent of [MAA](https://github.com/MaaAssistantArknights/MaaAssistantArknights), and can orchestrate MAA alongside other tools.

## Features

- Launch executable tools or registered URIs, with arguments, delays, process monitoring, and per-task timeouts.
- Run individual tasks or an ordered task chain; add, disable, configure, and delete tasks in the UI.
- Start automatically at login within a configured time window, optionally at a randomized time.
- Mute audio and lower brightness through Twinkle Tray, with optional restoration on completion.
- Send configurable webhook notifications, or relay assistant webhooks to collect richer execution logs.
- Generate AI summaries through configurable providers, with separate HTTP proxy settings per provider.
- Record task execution and export logs.
- Switch between system, light, and dark appearance, with live updates and a saved preference. The title bar shows the installed version.
- Enable **UDP proxying per task**, using a bundled component built from open-source networking code; see [UDP proxy setup](docs/udp-proxy.md).
- Optionally shut down Windows after successful completion.

## Install and run

Download a Windows x64 package from [Releases](https://github.com/SHthemW/MaaaAssortedAssistantArranger/releases), extract the whole archive, and run `MaaaAssortedAssistantArranger.exe`. Framework-dependent packages require the .NET 8 Desktop and ASP.NET Core runtimes.

The first launch creates `appsettings.Local.json` beside the executable. UI changes are saved automatically. To migrate settings, close MAAA and copy this file to the new program directory. The file contains service credentials; keep it private.

Choose **跟随系统 / 浅色 / 深色** under **设置 → 主题**. Existing configurations default to following the Windows app theme; manual selection takes effect immediately, including the title bar and help window.

### Task settings

Each task's **配置** button opens its settings:

| Field | Purpose |
| --- | --- |
| Task name | Human-readable name used in logs and notifications. |
| Tool path | Executable path, or a registered URI such as `bettergi://startOneDragon`. |
| Arguments | Arguments passed to executable launches. |
| Monitored process | Process name, with or without `.exe`. The task waits for it to appear and exit. UDP proxying requires a monitored process. |
| Processes to close (**结束时关闭**) | Comma- or semicolon-separated names, with optional `.exe` suffixes. At task completion, timeout, or stop, MAAA closes the launched assistant if still running and all processes matching these names. Built-in tasks prefill their game or emulator. Clear the field to remove all additional targets. |
| Delay | Milliseconds to wait before launching the task. |
| Timeout | Maximum minutes to wait for the monitored process, or for the launched program when only additional cleanup is configured. The chain continues after a timeout or cleanup error. |
| Log monitoring | Off by default. The inactivity window defaults to 10 minutes. Each external log received at the current task's relay URL restarts its window. If the window expires first, MAAA force-stops the task and continues the chain. |
| UDP proxy | Off by default. Game presets select target processes automatically; other tasks follow the monitored process. Optional exact `.exe` filenames override automatic selection. Configure an unauthenticated SOCKS5 endpoint. Administrator privileges and the Windows Packet Filter driver are required. |

With the monitored process field blank, MAAA waits for the launched process to exit when log monitoring or additional cleanup is configured. Otherwise it completes the task after launch. For a URI that opens an existing assistant instance, set a monitored process to track completion and include the assistant's process name in the cleanup list if it should close.

For the built-in Arknights task, leave the monitored process blank and keep the default emulator cleanup list to track `MAA.exe` through automatic updates. MAAA waits for the updater and the relaunched assistant from the same installation and includes their time in the task report. If the updater exits without restarting MAA, the task reports a failure.

Only enabled tasks participate in a chain. When the queue finishes, notification and summary settings apply even if the final task timed out or was terminated. Automatic shutdown still requires all tasks to succeed.

For Star Rail, leave **自定义(可空)** empty: the preset targets `StarRail.exe` automatically. The monitored process can be `StarRail`, and the upstream is the actual FlClash SOCKS5/mixed port, for example `127.0.0.1:7890`. **生效进程** previews the exact targets. Keep FlClash running and disable **运行前关闭 FlClash** for this setup.

### Scheduling and quiet operation

Enabling login startup registers the current executable in Windows Task Scheduler with `--autorun`. An automatic launch outside the allowed time window exits silently. An end time earlier than the start time represents an overnight window. Moving the executable requires re-registering startup.

Audio, brightness, and shutdown can be limited to automatic runs. Brightness control requires a running Twinkle Tray instance. Restoration uses the state captured before MAAA changed it. UDP tasks require the scheduled task to run with highest privileges.

### Webhooks and AI summaries

Webhook requests use the configured JSON template; `__TIME__` and `__CONTENT__` expand to the log time and content. You can filter notification categories or send only the final AI summary. The webhook relay listens on its configured port (default `5058`), records requests, and forwards them to the configured original URL.

After enabling the relay, use **复制任务中转地址** (Copy task relay URL) in each task's settings and paste the URL into that assistant's webhook settings. The URL identifies the task for AI summaries and log monitoring. Requests to the older shared URL still appear in the run log and are forwarded.

MAAA requests a completion status separately for each task in the finished queue, with only one AI request in flight at a time. Each task gets up to 10 retries with 15 seconds between attempts. MAAA adds the task names and measured durations to a single report in queue order and flags tasks that received no usable AI result.

AI settings include provider, API key and URL, model, prompts, thinking, temperature, streaming, and per-request timeout. HTTP proxy settings belong to the selected provider. The latest-log test replays the most recent saved set of task prompts using the current settings.

For local inference, place the Windows llama.cpp release and its required DLLs in `components/llama.cpp/` beside MAAA and put GGUF model files in `models/`. Restart MAAA to refresh the model list, then select **本地模型** (Local model) and choose a GGUF file. MAAA uses the local engine on loopback with a 32K context, loads the selected model once per report, and frees it after the report completes. Local task summaries use deterministic sampling.

When a custom summary prompt specifies a reply format with both **完成情况** (completion state) and **详细信息** (details), MAAA renders the state with an emoji and lists confirmed successes and failures, two items per line. It pads the left column so the `|` separators align as closely as the display font allows. Each task's duration appears on a separate line below its name.

### Logs

Click **打开日志文件夹** (Open Log Folder) in the run log panel to open the log folder in File Explorer.

Session logs are saved to `logs/session-*.log`, AI prompts to `logs/aiprompt-*.log`, and exported logs to `logs/runtime-*.log`. Session and prompt logs are retained for five days by default.

## Development

Requirements: Windows x64, .NET 8 SDK, CMake 3.23+, Visual Studio 2022 Build Tools with the MSVC v143 C++ workload and a Windows SDK.

```powershell
dotnet build
dotnet test src/Tests/MaaaAssortedAssistantArranger.Tests.csproj
ctest --test-dir artifacts/native-udp -C Release --output-on-failure
dotnet publish -c Release -r win-x64 --self-contained false
```

The .NET build also compiles the native UDP component using CMake and vendored sources. Publishing requires Go 1.26+, downloads verified driver/Mihomo sources, builds the upstream with full-size UDP receive buffers, and bundles its complete corresponding source. Task startup automatically prepares a missing driver. A local FlClash upstream is followed through a task-owned exit without rewriting FlClash rules. If the SDK workload resolver fails, set `$env:MSBuildEnableWorkloadResolver='false'` before building.

Every publish creates an archive in `bin/Release-Archives/` named `MaaaAssortedAssistantArranger-win-x64-{portable|self-contained}-yyMMdd-HHmmss.zip`. The package includes the native component, its corresponding source, licenses, and UDP documentation; private local settings are excluded.

Source is organized under `src/`: WPF views and view models, models, services, tests, and `Native/UdpProxy/`. Legacy batch scripts remain in `src/batch/`.

## Open-source UDP component

The component reuses the native router from [ProxiFyre 2.6.4](https://github.com/wiresock/proxifyre/tree/v2.6.4), the Windows Packet Filter API, and Microsoft GSL. It is compiled as `components/udp/MaaaUdpProxy.exe`, with no ProxiFyre GUI, Windows service, C++/CLI assembly, or external ProxiFyre installation. See [third-party notices](docs/third-party/NOTICE.md) for licenses, pinned sources, and local adaptations.
