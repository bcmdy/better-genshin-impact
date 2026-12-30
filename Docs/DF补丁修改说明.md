# DF 补丁修改说明

## 一、基线信息

- 基线：上游 `main-OldTeaBag-B192` 分支
- 补丁文件：位于 `.github/patches/`，由 `.github/workflows/sync-upstream-patch.yml` 选择应用
- 目标分支与编译版本：由同步工作流与构建脚本参数决定
- 改动规模：35 个文件（含本文档）

本文档汇总 DF 补丁相对上游基线的全部定制与修复内容。

## 二、发布流程改造

涉及文件：`.github/workflows/publish.yml`

将 GitHub Actions 发布流程改为“分支无关、默认发布、非草稿、边构建边追加”：

- `create-release` 输入默认值由 `false` 改为 `true`，描述改为“创建并发布 GitHub Release”。
- `validate` 只校验版本格式，不再校验仓库/分支限制、草稿与发布互斥、更新介绍必填；版本号兼容旧的 `release:` 前缀写法，去掉前缀后一律按发布处理。
- `release-notes` 仍为可选输入，说明为最多 12000 字符；留空时 Release 正文使用默认文案（Assets 下载提示、备份提醒、B 站视频介绍与使用教程、图文使用指南链接）。
- 新增早期 `create_release` 空壳任务：`needs: [validate]`，使用 `softprops/action-gh-release@v1` 创建非草稿 Release，`fail_on_unmatched_files: false`，任务本身始终执行，是否建 Release 由步骤条件 `inputs.create-release` 控制。
- `build_dist`、`build_installer`、`build_setup` 各自增加 `permissions: contents: write`，并在原有 `upload-artifact` 之后追加产物到同一个 Release：
  - `build_dist` 追加绿色版压缩包 `dist/BetterGI_v<version>.7z`
  - `build_installer` 追加安装器 `dist/BetterGI.Install.<version>.exe`
  - `build_setup` 追加安装向导 `BetterGI_Setup_v<version>.exe`
- 上述追加步骤均为 `draft: false`、`fail_on_unmatched_files: true`，任一构建任务失败不影响已上传产物保留在 Release 中。
- 原有末尾一次性上传附件的 `publish_release` 任务移除，由 `create_release` 空壳任务与各构建任务自行追加替代。
- 保持上游已有的 Kachina v2 分片安装包生成（`left.webp`、`icon.ico`、`split`）、`BetterGI_Split` 产物上传以及 Steambird 的 CAS/rclone 上传逻辑。

## 三、自动补丁同步工作流

涉及文件：`.github/workflows/sync-upstream-patch.yml`

新增自动同步上游并应用 DF 补丁的 workflow：

- 手动触发输入默认值（具体值以 workflow 定义为准）：
  - `upstream_branch`：上游仓库 `kaedelcb/better-genshin-impact` 的分支
  - `target_branch`：本仓库的目标业务分支
  - `patch_file`：`.github/patches/` 下的 DF 补丁文件
- 流程：检出本仓库获取补丁 → 检出上游 `kaedelcb/better-genshin-impact` 指定分支 → 使用 `git apply --3way` 应用补丁 → 提交 `自动补丁<DF版本>至<上游分支>` → 推送到本仓库的目标分支。
- 无文件变更时跳过提交。

## 四、通知截图压缩

涉及文件：

- `BetterGenshinImpact/Service/Notification/NotificationScreenshotCompressor.cs`
- `BetterGenshinImpact/Service/Notification/NotificationConfig.cs`
- `BetterGenshinImpact/Service/Notification/NotificationService.cs`
- `BetterGenshinImpact/Core/Config/AllConfig.cs`
- `BetterGenshinImpact/View/Pages/NotificationSettingsPage.xaml`
- `BetterGenshinImpact/User/I18n/en.json`、`it.json`、`ja.json`、`ru.json`
- `Test/BetterGenshinImpact.UnitTest/ServiceTests/NotificationTests/NotificationScreenshotCompressorTests.cs`

新增通知截图按目标分辨率压缩的能力：

- 新增 `NotificationScreenshotSize` 枚举与 `NotificationScreenshotCompressor`：
  - 选项：不压缩（原图）、1920×1080、1600×900、1280×720（默认）、960×540、640×360。
  - 只有截图超过目标分辨率时才等比缩小，不拉伸、不放大，结果至少 1 像素。
  - 选择“不压缩（原图）”时保持原图；未知配置值回落到默认 1280×720。
- `NotificationConfig` 增加 `ScreenshotSize` 属性（默认 `Width1280`），并对未知值自动归一化。
- `NotificationService` 在通知分发前统一调用 `CompressScreenshotIfNeeded`，覆盖普通通知 `NotifyAllNotifiersAsync` 与测试通知 `TestNotifierAsync`；所有通知渠道共享同一张处理后的截图。缩放失败时保留原图继续发送并记录调试日志。
- `AllConfig.OnNotificationPropertyChanged` 对 `ScreenshotSize` 直接返回，不触发 `RefreshNotifiers`；压缩目标在每次发送时实时读取，切换下拉项不会反复重建通知器。
- 通知设置页在“通知时包含截图”下方新增“通知截图压缩分辨率”下拉框，并在关闭截图时禁用该下拉框。
- 补充 en/it/ja/ru 四种语言文案与 `NotificationScreenshotCompressorTests` 单元测试。

## 五、启动等待与软恢复

涉及文件：

- `BetterGenshinImpact/Service/GameTaskStartupGate.cs`
- `BetterGenshinImpact/Service/ScriptService.Startup.cs`
- `Test/BetterGenshinImpact.UnitTest/ServiceTests/GameTaskStartupGateTests.cs`

解决普通任务启动等待时卡在地图、F1 冒险之证等非主界面只能等满 5 分钟超时的问题：

- `GameTaskStartupGate.PrepareAsync` / `PrepareWithResourceUpdateAsync` 新增可选参数 `softRecoverRepeatAfter`：
  - 未设置时保持默认“只软恢复一次”。
  - 设置后按间隔重试软恢复，且重复恢复不能顶掉超时：到达等待上限后仍按原规则结束等待。
  - 恢复函数即使立即返回（例如本次跳过），也会按间隔排下一次，不会每帧重入。
- `ScriptService.StartGameTask` 对普通任务（`waitForMainUi && restartCfg == null && overlayRecovery == null`）启用软恢复：30 秒后首次尝试，之后每 30 秒重试，直到超时；联机锄地组队阶段保持原有“只恢复一次再重启”的行为；远程冷启动前台交接仍由 `RemoteStartOverlayRecovery` 负责。
- `SoftRecoverToMainUiAsync` 增加原因参数，并在按 Esc 前判断画面：
  - 登录/进入游戏确认/月卡/原石领取界面由自动开门和启动检测处理，跳过本次软恢复。
  - 剧情对话由自动跳过推进，跳过本次软恢复，避免打断剧情或误开派蒙菜单。
  - 激活窗口后、实际发按键前再判断一次；截图暂不可用时按原规则继续恢复。
- 补充 4 项启动闸门测试：按间隔重试后仍超时、第二次恢复后就绪停止、未设置间隔时只恢复一次、跳过恢复时按间隔排期而不空转。
- 与上游窗口恢复门控的合并：上游新增 `canRecover` 参数、`StartupRecoveryDeferredException`（替代 `ResourceUpdateInterruptedRecoveryException`）、`windowRecoveryLogged` 与 `PrepareStartupWindow`，用于窗口最小化、暂停或未在前台时只等待新画面而不消耗恢复/重启机会。合并后软恢复条件为 `softRecoverNextDue` 到期且未超时且 `canRecover` 放行；`ScriptService.Startup` 的调用同时保留 DF 的 `softRecover` / `softRecoverAfter` / `softRecoverRepeatAfter` 与上游的 `canRecover`。

## 六、网络恢复与界面收尾

涉及文件：

- `BetterGenshinImpact/GameTask/Common/Job/NetworkRecovery.cs`
- `BetterGenshinImpact/GameTask/AutoTrackPath/TpTaskFastDrag.cs`

修复网络恢复暂停实时触发器后，对话、探索派遣和可关闭弹窗无法被自动处理的问题：

- `NetworkRecovery.IsLoginScreen` 收紧为只识别登录/进入游戏确认界面（`ChooseEnterGame`、`EnterGame`）；地图、更换队伍、烹饪、F1、派遣等游戏内界面不再被当成登录界面。
- 网络恢复等待主界面时：
  - 登录点击只在确认是登录界面时执行，不再对其它界面的 OCR“确认/取消”结果误点。
  - 月卡/原石领取界面改用固定位置 `(100,100)` 点击关闭。
  - 等待循环结束时不再以 `mainUiAppeared` 作为是否执行 `ReturnMainUiTask` 的唯一前提；仅在仍为登录界面时直接返回等待下一轮。
- 新增 `CloseKnownRecoverUiAsync`，在受保护恢复期间主动收尾已知界面：
  - 剧情对话：调用 `ChooseTalkOptionTask.ClickChatExitUntilMainUi` 或 `SelectLastOptionUntilEnd` 退出对话。
  - 探索派遣：识别并点击领取、再次派遣，再按 ESC 退出。
  - 可关闭界面/提示弹窗：按 ESC 收起。
  - 未知界面保持不盲按。
- `TpTaskFastDrag` 的环境探测同步增加相同处理：识别到对话、探索派遣、可关闭界面/提示弹窗时主动推进或退出；未知界面仍交给原有 60 秒保护逻辑。

## 七、探索派遣修复

涉及文件：

- `BetterGenshinImpact/GameTask/AutoPathing/PathExecutor.cs`
- `BetterGenshinImpact/GameTask/AutoSkip/OneKeyExpeditionTask.cs`
- `BetterGenshinImpact/GameTask/Common/Job/GoToAdventurersGuildTask.cs`

修复派遣失败后的冷却误更新、界面遗留与重试不足：

- `PathExecutor` 自动领取派遣：
  - 增加 `dispatchSucceeded` 标记，只有派遣流程真正成功后才更新 `_lastGetExpeditionRewardsTime` 五分钟冷却；失败不消耗冷却，允许再次触发。
  - 捕获异常时记录带异常对象的警告日志，并执行 `ReturnMainUiTask` 返回主界面后再继续原任务。
- `GoToAdventurersGuildTask`：
  - 重试次数由 1 次增加到 3 次；每次重试前先执行 `ReturnMainUiTask` 收尾上一次失败可能遗留的对话、派遣或异常弹窗。
  - `OneKeyExpeditionTask.Run()` 返回是否确认退出派遣界面；未完成时记录警告并执行 `ReturnMainUiTask`。
  - 收尾阶段若不在主界面：对话界面用选项退出；仍不在主界面且不在大地图时用 `ReturnMainUiTask` 兜底。
  - 与凯瑟琳对话的交互检查改为：已在对话界面时立即结束检查；仅在未进入对话时按交互键重试，重试耗尽才抛出失败。
- `OneKeyExpeditionTask.Run()` 改为返回 `bool`：发送退出后延时 500ms 再截图，只有确认处于主界面或对话界面才返回 `true`，否则记录“已发送退出但未确认主界面”并返回 `false`。

## 八、传送前额外等待

涉及文件：

- `BetterGenshinImpact/Core/Config/PathingPartyConfig.cs`
- `BetterGenshinImpact/GameTask/AutoPathing/PathExecutor.cs`
- `BetterGenshinImpact/View/Pages/View/ScriptGroupConfigView.xaml`
- `Docs/传送前等待时间修改文档.md`

在原有等待逻辑之外增加可选的传送前额外等待：

- `PathingPartyConfig` 新增 `PreTeleportDelayMs`，默认 `0` 毫秒。
- `PathExecutor` 在执行路径时判断：当前节点是尾节点（`nextWaypoint == null`）或下一节点是传送点（`nextWaypoint.Type == Teleport`）且 `PreTeleportDelayMs > 0` 时，记录日志并额外 `Delay(PreTeleportDelayMs, ct)`；不删除、不替换、不移动现有等待逻辑。
- `ScriptGroupConfigView.xaml` 的“等待设置”区域新增“传送前等待时间(ms)”输入框及说明文案；标题改为“等待设置(删除战后等待/简易策略等待/传送前额外等待)”。
- 新增 `Docs/传送前等待时间修改文档.md` 记录方案与范围。

## 九、版本号伪装与模型缓存隔离

涉及文件：

- `BetterGenshinImpact/Core/Config/CommonConfig.cs`
- `BetterGenshinImpact/Core/Config/Global.cs`
- `BetterGenshinImpact/Core/Recognition/ONNX/BgiOnnxModel.cs`
- `BetterGenshinImpact/View/Pages/CommonSettingsPage.xaml`
- `BetterGenshinImpact/ViewModel/Pages/CommonSettingsPageViewModel.cs`
- `BetterGenshinImpact/ViewModel/MainWindowViewModel.cs`

- `CommonConfig` 新增 `SoftwareVersionOverride`，默认值为程序真实版本号 `Global.RealVersion`；变更时同步写入 `Global.VersionOverride`。
- `Global` 将版本号拆分为 `RealVersion`（程序集信息版本）与可覆盖的 `Version`：`VersionOverride` 为空或仅空白时使用 `RealVersion`，否则使用去除首尾空白后的覆盖值。
- 通用设置页新增“版本号伪装”卡片：展示真实版本号、可编辑的伪装版本号输入框、重置按钮；页面初始化时若伪装版本号为空则填回真实版本号，重置命令恢复为真实版本号。
- `MainWindowViewModel` 在 `SoftwareVersionOverride` 变更时触发 `Title` 属性变更通知，让窗口标题及时刷新。
- `BgiOnnxModel` 模型缓存路径改为动态读取 `Global.Version`：`Cache/<版本>/Model/<模型名>`；`CachePath` 在访问时创建目录，模型注册时仅保存缓存目录名并触发一次路径创建。版本号伪装或版本变化后模型缓存按版本隔离。

## 十、构建脚本、忽略规则与文档

- 新增 DF 本地构建脚本：
  - `build-actions-local.ps1`：版本号由脚本参数 `$Version` 指定；清理目录 → `dotnet publish`（Release/FolderProfile）→ 清理 `.lib`/`.pdb`/ffmpeg dll → 复制到 `dist/BetterGI` → 使用 7z 或 `Compress-Archive` 打包。
  - `build-actions-new.ps1`：默认版本同上；支持 `-SkipClone`、`-SkipBuild`、`-SkipPackage`；克隆 map/scripts/publish 资源、同步版本、编译、整理发布文件并打包。
  - `clean.ps1`：清理构建临时目录并执行 `dotnet restore`。
- `.gitignore` 增加 `dist/` 忽略规则。
- 新增文档 `Docs/发布流程改造需求.md` 记录发布流程改造需求与实施方案。
- 新增文档 `Docs/传送前等待时间修改文档.md` 记录传送前等待时间方案。
- 新增文档 `Docs/DF补丁修改说明.md`（本文档）汇总 DF 补丁的定制与修复内容。

## 十一、已知遗留

以下为构建脚本中现存的历史遗留，DF 补丁未修改：

- `build-actions-local.ps1` 第 133 行引用未定义的 `$cor3Files`，该清理语句实际不生效。
- `build-actions-new.ps1` 第 139 行同步 `build-actions-local.ps1` 版本号时仍写死为旧的固定版本串，运行该脚本会把本地脚本默认版本号覆盖回旧值。

## 十二、文件清单

| 类别 | 文件 |
|---|---|
| 发布与同步 | `.github/workflows/publish.yml`、`.github/workflows/sync-upstream-patch.yml` |
| 通知截图压缩 | `BetterGenshinImpact/Service/Notification/NotificationConfig.cs`、`NotificationScreenshotCompressor.cs`、`NotificationService.cs`、`BetterGenshinImpact/Core/Config/AllConfig.cs`、`BetterGenshinImpact/View/Pages/NotificationSettingsPage.xaml`、`BetterGenshinImpact/User/I18n/{en,it,ja,ru}.json`、`Test/BetterGenshinImpact.UnitTest/ServiceTests/NotificationTests/NotificationScreenshotCompressorTests.cs` |
| 启动等待与软恢复 | `BetterGenshinImpact/Service/GameTaskStartupGate.cs`、`BetterGenshinImpact/Service/ScriptService.Startup.cs`、`Test/BetterGenshinImpact.UnitTest/ServiceTests/GameTaskStartupGateTests.cs` |
| 网络恢复与界面收尾 | `BetterGenshinImpact/GameTask/Common/Job/NetworkRecovery.cs`、`BetterGenshinImpact/GameTask/AutoTrackPath/TpTaskFastDrag.cs` |
| 探索派遣修复 | `BetterGenshinImpact/GameTask/AutoPathing/PathExecutor.cs`、`BetterGenshinImpact/GameTask/AutoSkip/OneKeyExpeditionTask.cs`、`BetterGenshinImpact/GameTask/Common/Job/GoToAdventurersGuildTask.cs` |
| 传送前额外等待 | `BetterGenshinImpact/Core/Config/PathingPartyConfig.cs`、`BetterGenshinImpact/GameTask/AutoPathing/PathExecutor.cs`、`BetterGenshinImpact/View/Pages/View/ScriptGroupConfigView.xaml`、`Docs/传送前等待时间修改文档.md` |
| 版本号伪装与模型缓存 | `BetterGenshinImpact/Core/Config/CommonConfig.cs`、`BetterGenshinImpact/Core/Config/Global.cs`、`BetterGenshinImpact/Core/Recognition/ONNX/BgiOnnxModel.cs`、`BetterGenshinImpact/View/Pages/CommonSettingsPage.xaml`、`BetterGenshinImpact/ViewModel/Pages/CommonSettingsPageViewModel.cs`、`BetterGenshinImpact/ViewModel/MainWindowViewModel.cs` |
| 构建脚本与文档 | `build-actions-local.ps1`、`build-actions-new.ps1`、`clean.ps1`、`.gitignore`、`Docs/发布流程改造需求.md`、`Docs/传送前等待时间修改文档.md`、`Docs/DF补丁修改说明.md` |
