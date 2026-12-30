# 通知截图格式与质量压缩功能方案

日期：2026-12-25。状态：需求与设计文档，待实施；本文不代表功能已经实现或验证。

适用项目：BetterGI 当前源码仓库。

核对基线：分支 `LCB-68.0-LCB23.3-NBGI-fix19-DF4.8`，提交 `c1c80d99bbbae98f56985107bd1953fa6c25c3a8`。

## 1. 目标与范围

通知设置增加“通知截图图片模式”和“通知截图图片质量”两项。图片模式提供 JPEG、PNG，默认 JPEG；JPEG 质量默认 70，可在 1–100 之间调整。质量压缩通过图片编码减少体积，不改变输入图片的宽度、高度、裁剪区域或宽高比。

本次仅形成文档。后续实施范围限于通知配置、设置页、通知图片编码及直接发送调用点，不涉及游戏识别图像、截图来源、远程桌面预览、助手或服务端改造。

与 DF4.8 的关系：保留既有分辨率缩放能力，并将其与质量编码明确区分。新增质量选项本身不触发缩放；“保持原始分辨率 + JPEG + 质量 70”作为新配置的默认组合。用户单独选择旧分辨率缩放时，尺寸变化来自该独立选项，不属于“仅质量压缩”。

## 2. 参考依据与现状

参考资料：[auto-bgi 通知截图与图片压缩实现参考](../../../auto-bgi/通知截图与图片压缩实现参考.md)，原文件位于 `D:/GitHub/bcmdy/auto-bgi/通知截图与图片压缩实现参考.md`。

参考实现直接将捕获的图片以 JPEG、质量 70 编码，各渠道发送编码后的字节，没有通知截图缩放。本文借鉴“一次编码、原尺寸、质量可配置”的思路，不照搬其桌面抓屏、固定临时文件、去重锁或通知协议。

参考文档的 1920×1080 样本为 JPEG 约 265 KiB、对应 PNG 约 1.79 MiB，仅能说明这一样本的差异；这是参考文档记录的数据，本次没有重新测量，不能据此承诺 BetterGI 截图的固定大小或压缩比例。

### 2.1 当前公共链路

| 位置 | 已核对的行为 |
| --- | --- |
| [NotificationConfig.cs](../../BetterGenshinImpact/Service/Notification/NotificationConfig.cs) | `IncludeScreenShot` 默认开启；`ScreenshotSize` 默认 `Width1280`。尚无全局图片模式、JPEG 质量设置。 |
| [NotificationScreenshotCompressor.cs](../../BetterGenshinImpact/Service/Notification/NotificationScreenshotCompressor.cs) | DF4.8 按 16:9 目标框等比缩小，不放大；通过 `Resize` 修改图片尺寸，不控制编码格式或质量。`None` 才保持原尺寸。 |
| [NotificationService.cs](../../BetterGenshinImpact/Service/Notification/NotificationService.cs) | 普通通知和测试通知均调用 `CompressScreenshotIfNeeded`；普通通知可自动补充截图，也可使用调用方提供的图片。 |
| [BaseNotificationData.cs](../../BetterGenshinImpact/Service/Notification/Model/BaseNotificationData.cs) | `Screenshot` 是 `Image<Rgb24>`，属于像素图像，尚没有固定文件格式；其 JSON 转换器另行编码。 |
| [NotificationSettingsPage.xaml](../../BetterGenshinImpact/View/Pages/NotificationSettingsPage.xaml) | 已有“通知时包含截图”和“通知截图压缩分辨率”；关闭自动截图时禁用分辨率选择。 |
| [AllConfig.cs](../../BetterGenshinImpact/Core/Config/AllConfig.cs) | `ScreenshotSize` 改动不重建通知器，每次发送读取；配置保存使用既有变更跟踪。 |

因此，“现有通知截图都是 PNG”不适用于全部渠道。当前格式在渠道编码阶段才确定：

| 当前格式 | 渠道及直接入口 |
| --- | --- |
| PNG | [TelegramNotifier.cs](../../BetterGenshinImpact/Service/Notifier/TelegramNotifier.cs)、[FeishuNotifier.cs](../../BetterGenshinImpact/Service/Notifier/FeishuNotifier.cs)、[OneBotNotifier.cs](../../BetterGenshinImpact/Service/Notifier/OneBotNotifier.cs)、[WindowsUwpNotifier.cs](../../BetterGenshinImpact/Service/Notifier/WindowsUwpNotifier.cs)。 |
| JPEG | [WorkWeixinNotifier.cs](../../BetterGenshinImpact/Service/Notifier/WorkWeixinNotifier.cs)、[EmailNotifier.cs](../../BetterGenshinImpact/Service/Notifier/EmailNotifier.cs)、[WebhookNotifier.cs](../../BetterGenshinImpact/Service/Notifier/WebhookNotifier.cs)、[QqNotifier.cs](../../BetterGenshinImpact/Service/Notifier/QqNotifier.cs)、[WechatClawbotNotifier.cs](../../BetterGenshinImpact/Service/Notifier/WechatClawbotNotifier.cs)。目前没有统一可调质量。 |
| JPEG（JSON/base64） | [ImageToBase64Converter.cs](../../BetterGenshinImpact/Service/Notification/Converter/ImageToBase64Converter.cs)，被 `BaseNotificationData.Screenshot` 和 WebSocket 通知使用。 |
| 可选 PNG/JPEG/WebP | [DiscordWebhookNotifier.cs](../../BetterGenshinImpact/Service/Notifier/DiscordWebhookNotifier.cs)、[DiscordBotNotifier.cs](../../BetterGenshinImpact/Service/Notifier/DiscordBotNotifier.cs)；独立配置 `DiscordWebhookImageEncoder` 默认 `Jpeg`。 |

Telegram 另有独立兜底：先编码 PNG，超过源码中的 `MaxPhotoSize = 10 * 1024 * 1024` 阈值后改用质量 85 的 JPEG，仍超限则反复缩至副本尺寸的 80%。实施“仅质量压缩”时也必须调整该路径，否则即使关闭 DF4.8 缩放，仍可能改变输出尺寸。此处阈值是当前源码事实，不代表已核实平台最新限制。

## 3. 用户操作与设置

沿用现有通知设置页、控件和布局，将新选项放在“通知时包含截图”下方，与已有分辨率选项相邻。

| 设置 | 控件与取值 | 默认值 | 说明文案 |
| --- | --- | --- | --- |
| 通知截图图片模式 | 下拉框：`JPEG（推荐）`、`PNG（无损）` | JPEG | “JPEG 可通过调整质量减小图片体积；PNG 保留无损图像。” |
| 通知截图图片质量 | 整数滑块，步长 1，显示当前值；范围 1–100 | 70 | “仅适用于 JPEG。数值越低，通常体积越小、细节越少；保持图片分辨率。” |
| 通知截图分辨率 | 复用 DF4.8 下拉框与全部分辨率档位；将“原图”项显示为“保持原始分辨率” | 新配置：保持原始分辨率 | “单独控制尺寸缩放；选择保持原始分辨率时，只按图片模式和质量编码。” |

交互规则：

- JPEG 模式启用质量滑块；PNG 模式禁用质量滑块，并显示“PNG 为无损格式，不使用 JPEG 质量设置”。切回 JPEG 恢复此前质量值。
- “通知时包含截图”关闭时，新增控件与分辨率控件一样禁用，保留当前设置；不因切换开关重置配置。
- 保留现有开关对自动补充截图的语义。本次不改变调用方主动提供截图的既有处理规则。
- 沿用现有保存机制；用户调整后，下一次发送及“测试通知”读取新设置，不增加确认弹窗或额外保存步骤。
- 质量数值是编码器参数，不是“保留百分比”或“压缩率”。JPEG 质量 100 仍不能标注为无损。
- 全部新 UI 文案使用现有 `{i18n:T 简体原文}` / `I18nService`，翻译进入 `User/I18n/{lang}.json`；不新增游戏识别文本或 `.resx`。

## 4. 配置与升级兼容

以下是拟新增字段，不表示当前配置已包含这些字段：

| 字段 | 类型 | 默认与校验 |
| --- | --- | --- |
| `ScreenshotFormat` | 通知专用枚举 `NotificationScreenshotFormat`：`Jpeg`、`Png` | 默认 `Jpeg`；未知枚举回到 `Jpeg`，不能因未知值阻断通知。 |
| `ScreenshotJpegQuality` | 整数 | 默认 70；有效范围 1–100；越界整数限制到边界，缺失字段使用 70。 |
| `ScreenshotSize` | 保留现有枚举和全部值 | 新配置与缺失字段默认 `None`；已保存的合法值保留。 |

配置示意，沿用项目既有序列化约定；此处用枚举数字表示：

```json
{
  "IncludeScreenShot": true,
  "ScreenshotFormat": 0,
  "ScreenshotJpegQuality": 70,
  "ScreenshotSize": 0
}
```

拟定枚举值：`Jpeg = 0`、`Png = 1`；`ScreenshotSize = 0` 已表示 `None`。

升级规则：

1. 缺少新增字段的旧配置获得 JPEG、质量 70，所有原有通知渠道、凭据、订阅和其他配置保留。
2. 已保存 `ScreenshotSize = Width1280` 等值时，不自动清空或覆盖。旧版本保存的默认值与用户主动选择的值无法可靠区分，不应猜测来源。
3. 因此，升级后保留旧缩放值的用户仍会得到缩放图片。要使用“仅质量压缩”，将独立分辨率选项设为“保持原始分辨率”；不能宣称仅新增质量字段就让所有旧配置保持原尺寸。
4. 新质量和图片模式在发送开始时读取一次，形成该次通知的配置快照；发送过程中调整设置影响下一次通知，不能使同一通知的不同渠道采用前后不同的全局设置。
5. 新字段沿用 `ScreenshotSize` 的处理方式：参与既有配置持久化，但不因调整质量或全局模式而重建通知器。

### 4.1 Discord 既有独立格式

为保留已有 WebP 能力，Discord 原格式下拉框增加“跟随通知截图图片模式”，新配置及缺失旧字段时默认跟随。已有明确 PNG/JPEG/WebP 值保留并回显为渠道设置，不能静默覆盖。

优先级明确为：Discord 已保存或用户选择的独立格式优先；“跟随”使用全局格式。选用 JPEG 时统一使用 `ScreenshotJpegQuality`；显式 WebP 保持既有编码行为，不在本次新增 WebP 质量功能。原格式控件补充“独立选择将覆盖全局图片模式”的说明。

因此，全局设置覆盖所有跟随它的图片渠道；Discord 显式格式是有界面的保留例外，不能继续让旧字段在用户不知情时覆盖全局设置。实施时须同时核对 Discord Bot 与 Webhook。

## 5. 图片处理设计

### 5.1 编码与分辨率分离

默认链路：

```text
获取或接收原始截图
  → 读取本次通知配置
  → 分辨率为“保持原始分辨率”：直接保留原图宽高
  → 按 JPEG/PNG 与质量编码
  → 将相同编码结果交给各通知渠道
  → 发送完成后按既有规则释放资源
```

若用户明确选择旧分辨率档位，则保留独立 DF4.8 缩放步骤，再编码。质量编码函数自身不得调用 `Resize`、`Crop`、`Pad` 或其他改变尺寸的方法。

“保持原尺寸”比较的是编码输入图片与解码输出图片的像素宽高，包含普通游戏截图、调用方自带图片及一条龙汇总拼图。不把图片强制转换为 16:9，也不重新捕获整张桌面或更改 DPI 配置。

### 5.2 复用现有 ImageSharp

现有 `Image<Rgb24>` 可以直接编码，建议继续使用项目已使用的 SixLabors.ImageSharp，不新增图片库或 `System.Drawing` 抓屏流程。

JPEG 拟使用：

```csharp
new JpegEncoder
{
    Quality = normalizedQuality,
    ColorType = JpegEncodingColor.YCbCrRatio420
}
```

这只是编码参数示意，不是本次提交的产品实现。API 名称和质量范围已核对本机 ImageSharp 3.1.6、3.1.7 的 XML API 文档；实施时仍应以项目实际解析的依赖版本为准。

4:2:0 会减少色度信息，属于 JPEG 有损编码，不改变输出图片的像素宽高；不将其暴露为额外用户设置。JPEG 70 是本方案默认值，不能依赖编码器自己的默认质量。

PNG 使用无损编码，不应用 JPEG 质量值，也不通过调色板量化或降低颜色深度模拟“质量压缩”。PNG 编码器的压缩级别属于另一种参数，本次不增加该选项。

### 5.3 共享结果与并发

建议在通知内部准备编码结果，包含图片字节、格式、扩展名和 MIME；由单次通知持有，不落入用户配置或对外新增 JSON 字段。

- 同一通知使用相同格式和质量的渠道共用一次编码；Discord 显式不同格式时，最多按实际需要的格式各编码一次。
- 各渠道以共享字节创建各自的流和请求内容，不能共享可变流位置，也不能在发送阶段修改公共图片。
- 原图直接编码，不先保存 PNG 再解码为 JPEG，不对已经有损编码的结果重复解码压缩。
- 复用既有 `NotificationService` 的图片释放和通知管理器在途发送机制；内存结果随本次发送结束释放。
- Windows 原生通知仍使用其现有独立临时文件方式，只需让扩展名及内容匹配实际格式；不照搬固定 `jt.jpg` 文件。

## 6. 各渠道接入与超限

| 渠道类型 | 后续适配要求 |
| --- | --- |
| Telegram、飞书、邮件、Discord 等上传 | 使用实际编码字节，文件名与图片 MIME 一致。`JPEG → .jpg / image/jpeg`，`PNG → .png / image/png`。保留各自协议字段和鉴权方式。 |
| 企业微信、OneBot | base64 从最终字节生成；MD5 等校验也基于同一字节，不能保留 PNG 编码或对另一份图片计算校验。 |
| Webhook、WebSocket | base64 使用该次通知的编码结果。保留原有字段名称、大小写、结构及 base64 字符串形态，不新增 data URI 前缀或修改接收端协议。 |
| QQ、微信 Clawbot CDN | 发送最终字节，保留上传协议既有的 `application/octet-stream`；有文件名的地方随格式更新。不能一律改为图片 MIME。 |
| Windows 原生通知 | 图片文件内容、后缀与 Toast 引用一致。 |
| 不发送截图的通知渠道 | 保持现有文本通知行为，不为了统一图片模式增加上传或外部存储。 |

`ImageToBase64Converter` 当前自行编码 JPEG。后续必须连同 WebSocket 序列化入口纳入同一次编码结果，避免用户选 PNG 后 JSON 通知仍为 JPEG，或用户质量设置未生效。可以使用通知专用序列化适配复用结果；不得因此更改其他图像序列化场景。

超限和失败规则：

- 不为满足渠道大小限制而自动降低分辨率、裁剪或改换用户选择的格式。Telegram 现有超限缩放循环在新链路中必须移除或绕开，不能继续作为隐式兜底。
- 本次也不增加自动逐级降低质量、目标 KiB、自动换格式或无限重试。按用户配置编码；确实超限时，沿用渠道失败反馈，给出具体原因，并提示可降低 JPEG 质量。
- 图片步骤失败时，能独立发送的文本仍应发送；单个渠道失败不阻断其他渠道。通知测试不能把图片失败显示为成功，日志区分文本送达与图片未送达。
- 不把平台最终显示尺寸作为编码尺寸的唯一证据。验收检查上传前字节解码后的宽高；平台可能自行处理媒体，项目不承诺控制接收端行为。

## 7. 后续最小实施位置

| 文件或目录 | 必要职责 |
| --- | --- |
| `Service/Notification/NotificationConfig.cs` | 新字段、默认值、归一化；保留既有配置。 |
| `View/Pages/NotificationSettingsPage.xaml` 及对应 ViewModel | 模式下拉、质量滑块、可用状态、分辨率说明；Discord 跟随模式。 |
| `Core/Config/AllConfig.cs` | 新字段保存并由发送端实时读取，避免无谓重建通知器。 |
| `Service/Notification/NotificationService.cs` | 普通与测试通知共用配置快照和编码准备；分辨率缩放与质量编码分离。 |
| `Service/Notification/NotificationScreenshotCompressor.cs` | 保留旧缩放能力；新配置默认原尺寸，不能把质量参数塞进缩放计算。 |
| 通知内部编码辅助类与 `Model/BaseNotificationData.cs` | 持有并复用本次通知的编码结果，内部字段不参与对外 JSON。 |
| `Service/Notifier/*Notifier.cs` 直接图片调用点 | 消费最终字节，适配文件名、MIME、base64、MD5；处理 Telegram 超限路径。 |
| `Converter/ImageToBase64Converter.cs` 及 WebSocket 序列化入口 | 统一通知编码结果，保持现有对外 JSON 形态。 |
| `User/I18n/{lang}.json` | 新增与调整的 UI 文案翻译。 |
| `Test/BetterGenshinImpact.UnitTest/ServiceTests/NotificationTests/` | 后续按影响增加编码、配置、请求内容与边界验证；保留旧缩放用例。 |

上述为未来实施定位，本次不修改这些产品文件，不修改补丁文件，不构建或运行游戏。

## 8. 后续验收标准

以下均为待实施验收项，本次没有执行产品行为验收。

| 场景 | 应验证的结果 |
| --- | --- |
| 全新配置、旧配置缺少新增字段 | JPEG、质量 70；全新配置及缺失分辨率字段保持原尺寸。 |
| 旧配置已保存分辨率或 Discord 独立格式 | 合法值保留并准确回显；无静默覆盖，旧缩放与渠道格式例外可见。 |
| JPEG 质量 1、70、100 | 每个值进入实际编码器；JPEG 可解码，宽高与编码输入一致；100 不标为无损。 |
| 1920×1080、3840×2160、非 16:9、小图、汇总拼图 | 选择保持原尺寸时，编码和全部上传前字节的解码宽高完全一致，无放大或缩小。 |
| 同一原始复杂截图质量 50、70、90 | 分别从同一原图编码，记录大小，检查 JPEG 质量参数与可辨识细节；不使用已经压缩的图片重编码比较，不要求固定压缩比。 |
| JPEG / PNG 切换 | 字节格式、后缀、MIME 同步；PNG 不使用质量值，切回 JPEG 恢复原质量；PNG 解码像素保持一致。 |
| 已经使用 JPEG 的渠道 | 新质量实际生效；不只修复原先 PNG 的渠道。 |
| Webhook / WebSocket | base64 解码格式与设置一致；字段与结构兼容现有接收端。 |
| Telegram 超限 | 保持原尺寸、所选格式和质量；具体失败可见，不循环缩小，不显示图片发送成功。 |
| Discord Bot / Webhook | 跟随全局时格式一致；显式格式保留；JPEG 使用统一质量，旧 WebP 仍可使用。 |
| 多渠道并发、连续通知、发送中更改设置 | 同一配置结果复用、各自流独立，无字节覆盖或资源提前释放；下一条通知使用新配置。 |
| 无截图、自动截图关闭、图片编码或单渠道失败 | 文本路径正常；失败有具体反馈；不影响其他独立渠道，不改变已有截图来源和开关语义。 |
| UI 与配置保存 | 默认值、启用/禁用、重启回显、切换模式后的质量保留均正确，操作沿用原设置页。 |
| DF4.8 独立分辨率缩放 | 原档位继续可用；只有明确选择档位才进行对应缩放；质量选项本身不参与尺寸计算。 |

完成条件是设置、编码、上传内容与实际通知入口一致；仅编译通过或单独生成 JPEG 文件不代表所有渠道完成。

## 9. 本次交付状态

本次完成参考资料阅读、当前源码只读核对和功能方案编写。未修改通知配置、UI、编码器、渠道代码或运行数据，未实施产品功能，也未声称通知发送或压缩效果已经验证。
