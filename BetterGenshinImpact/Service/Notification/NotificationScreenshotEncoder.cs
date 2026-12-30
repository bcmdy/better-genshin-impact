using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using BetterGenshinImpact.Service.Notification.Model;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;

namespace BetterGenshinImpact.Service.Notification;

/// <summary>
/// 通知截图图片模式。只决定编码格式，不改变图片尺寸。
/// </summary>
public enum NotificationScreenshotFormat
{
    Jpeg = 0,
    Png = 1,
}

/// <summary>
/// 单次通知一致的截图编码配置快照。
/// </summary>
public sealed record NotificationScreenshotEncodingOptions(
    NotificationScreenshotFormat Format,
    int JpegQuality);

public static class NotificationScreenshotEncodingDefaults
{
    /// <summary>未提供配置快照时的兜底选项：JPEG、质量 70。</summary>
    public static NotificationScreenshotEncodingOptions Options { get; } =
        new(NotificationScreenshotFormat.Jpeg, NotificationScreenshotEncoder.DefaultJpegQuality);
}


/// <summary>
/// 单次通知编码后的截图结果，供所有参与图片发送的通知渠道共享。
/// 字节只读；各渠道自行创建独立的流或请求内容，不共享可变流位置。
/// </summary>
public sealed class EncodedNotificationScreenshot
{
    public EncodedNotificationScreenshot(
        byte[] bytes,
        NotificationScreenshotFormat format,
        string extension,
        string mimeType)
    {
        Bytes = bytes;
        Format = format;
        Extension = extension;
        MimeType = mimeType;
    }

    public byte[] Bytes { get; }

    public NotificationScreenshotFormat Format { get; }

    /// <summary>不含点的文件扩展名，如 jpg / png / webp。</summary>
    public string Extension { get; }

    public string MimeType { get; }

    public string FileName => $"screenshot.{Extension}";

    public string ToBase64() => Convert.ToBase64String(Bytes);
}

/// <summary>
/// 通知截图编码辅助：按图片模式与 JPEG 质量把像素图编码为最终字节。
/// 不调用 Resize / Crop / Pad 等改变尺寸的方法。
/// </summary>
public static class NotificationScreenshotEncoder
{
    public const int DefaultJpegQuality = 70;
    public const int MinJpegQuality = 1;
    public const int MaxJpegQuality = 100;

    /// <summary>未知枚举值回落到 JPEG，避免损坏配置阻断通知。</summary>
    public static NotificationScreenshotFormat NormalizeFormat(NotificationScreenshotFormat format)
        => format == NotificationScreenshotFormat.Png ? NotificationScreenshotFormat.Png : NotificationScreenshotFormat.Jpeg;

    /// <summary>越界整数限制到 1–100。</summary>
    public static int NormalizeJpegQuality(int quality)
        => Math.Clamp(quality, MinJpegQuality, MaxJpegQuality);

    /// <summary>从通知配置读取本次发送的配置快照。</summary>
    public static NotificationScreenshotEncodingOptions CreateOptions(NotificationConfig? config)
    {
        if (config == null)
        {
            return new NotificationScreenshotEncodingOptions(NotificationScreenshotFormat.Jpeg, DefaultJpegQuality);
        }

        return new NotificationScreenshotEncodingOptions(
            NormalizeFormat(config.ScreenshotFormat),
            NormalizeJpegQuality(config.ScreenshotJpegQuality));
    }

    /// <summary>
    /// 编码为本次通知的最终图片字节。PNG 为无损编码，不使用 JPEG 质量值。
    /// </summary>
    public static EncodedNotificationScreenshot Encode(
        Image<Rgb24> image,
        NotificationScreenshotEncodingOptions options)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(options);

        using var ms = new MemoryStream();
        if (NormalizeFormat(options.Format) == NotificationScreenshotFormat.Png)
        {
            image.Save(ms, new PngEncoder());
            return new EncodedNotificationScreenshot(ms.ToArray(), NotificationScreenshotFormat.Png, "png", "image/png");
        }

        image.Save(ms, new JpegEncoder
        {
            Quality = NormalizeJpegQuality(options.JpegQuality),
            ColorType = JpegEncodingColor.YCbCrRatio420
        });
        return new EncodedNotificationScreenshot(ms.ToArray(), NotificationScreenshotFormat.Jpeg, "jpg", "image/jpeg");
    }

    /// <summary>按指定扩展名与 MIME 包装已编码的字节（用于 Discord 显式格式）。</summary>
    public static EncodedNotificationScreenshot Wrap(
        byte[] bytes,
        string extension,
        string mimeType,
        NotificationScreenshotFormat format)
    {
        return new EncodedNotificationScreenshot(bytes, NormalizeFormat(format), extension, mimeType);
    }

    /// <summary>
    /// 按渠道独立指定的图片格式重新编码（用于 Discord 显式选择 PNG/JPEG/WebP）。
    /// 全局格式或“跟随”时直接复用本次通知已编码的结果。
    /// </summary>
    public static async Task<EncodedNotificationScreenshot?> ResolveForChannelAsync(
        BaseNotificationData notificationData,
        string? channelImageFormat,
        NotificationScreenshotEncodingOptions? encodingOptions = null,
        CancellationToken cancellationToken = default)
    {
        var screenshot = notificationData.Screenshot;
        if (screenshot == null)
        {
            return null;
        }

        var format = channelImageFormat?.Trim();
        if (string.IsNullOrEmpty(format) ||
            string.Equals(format, DiscordImageFormatNames.FollowGlobal, StringComparison.OrdinalIgnoreCase))
        {
            return notificationData.EncodedScreenshot
                   ?? Encode(screenshot, encodingOptions ?? NotificationScreenshotEncodingDefaults.Options);
        }

        if (string.Equals(format, DiscordImageFormatNames.Png, StringComparison.OrdinalIgnoreCase))
        {
            var cached = notificationData.EncodedScreenshot;
            if (cached?.Format == NotificationScreenshotFormat.Png)
            {
                return cached;
            }

            using var ms = new MemoryStream();
            await screenshot.SaveAsync(ms, new PngEncoder(), cancellationToken);
            return Wrap(ms.ToArray(), "png", "image/png", NotificationScreenshotFormat.Png);
        }

        if (string.Equals(format, DiscordImageFormatNames.WebP, StringComparison.OrdinalIgnoreCase))
        {
            var cached = notificationData.EncodedScreenshot;
            if (cached?.Extension == "webp")
            {
                return cached;
            }

            using var ms = new MemoryStream();
            await screenshot.SaveAsync(ms, new WebpEncoder(), cancellationToken);
            return Wrap(ms.ToArray(), "webp", "image/webp", NotificationScreenshotFormat.Jpeg);
        }

        // 显式 JPEG 使用统一质量，确保与全局 JPEG 质量设置一致
        var jpegCached = notificationData.EncodedScreenshot;
        if (jpegCached?.Format == NotificationScreenshotFormat.Jpeg)
        {
            return jpegCached;
        }

        return Encode(screenshot, encodingOptions ?? NotificationScreenshotEncodingDefaults.Options);
    }
}

/// <summary>
/// Discord 渠道独立图片格式选项名称。
/// </summary>
public static class DiscordImageFormatNames
{
    public const string FollowGlobal = "跟随通知截图图片模式";
    public const string Png = "Png";
    public const string Jpeg = "Jpeg";
    public const string WebP = "WebP";
}
