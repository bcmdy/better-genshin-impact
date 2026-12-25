using System;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace BetterGenshinImpact.Service.Notification;

/// <summary>
/// 通知截图压缩目标。None 表示不压缩（保持原图）。
/// 其余项为常用 16:9 分辨率宽（高由 16:9 推算）。
/// </summary>
public enum NotificationScreenshotSize
{
    None = 0,
    Width1920 = 1920,
    Width1600 = 1600,
    Width1280 = 1280,
    Width960 = 960,
    Width640 = 640,
}

/// <summary>
/// 通知截图按目标 16:9 分辨率等比缩小。
/// 只缩小分辨率，不改编码格式；不压缩时直接保留原图。
/// </summary>
public static class NotificationScreenshotCompressor
{
    public const int TargetAspectWidth = 16;
    public const int TargetAspectHeight = 9;
    public const NotificationScreenshotSize DefaultSize = NotificationScreenshotSize.Width1280;
    /// <summary>新配置与缺失分辨率字段的默认档位：保持原始分辨率，仅按图片模式与质量编码。</summary>
    public const NotificationScreenshotSize DefaultNewConfigSize = NotificationScreenshotSize.None;

    /// <summary>将配置值归一化到已定义的压缩目标；未知值回落到新配置默认（保持原尺寸）。</summary>
    public static NotificationScreenshotSize NormalizeSize(NotificationScreenshotSize size)
        => Enum.IsDefined(size) ? size : DefaultNewConfigSize;

    /// <summary>根据目标分辨率获取宽高；None 或无有效目标时返回 null。</summary>
    public static (int Width, int Height)? GetTargetSize(NotificationScreenshotSize size)
    {
        var normalized = NormalizeSize(size);
        if (normalized == NotificationScreenshotSize.None)
        {
            return null;
        }

        var width = (int)normalized;
        return (width, width * TargetAspectHeight / TargetAspectWidth);
    }

    /// <summary>
    /// 计算等比缩放后的尺寸：按目标宽度与高度分别取较小的缩放比，确保不拉伸且不超过目标 16:9 框。
    /// 不压缩时返回原尺寸；结果不会大于原图，也不会缩到 0。
    /// </summary>
    public static (int Width, int Height) ComputeScaledSize(int width, int height, NotificationScreenshotSize size)
    {
        if (width <= 0 || height <= 0)
        {
            return (Math.Max(1, width), Math.Max(1, height));
        }

        var target = GetTargetSize(size);
        if (target == null)
        {
            return (width, height);
        }

        var ratio = Math.Min((double)target.Value.Width / width, (double)target.Value.Height / height);
        if (ratio >= 1.0)
        {
            return (width, height);
        }

        return (
            Math.Max(1, (int)Math.Round(width * ratio, MidpointRounding.AwayFromZero)),
            Math.Max(1, (int)Math.Round(height * ratio, MidpointRounding.AwayFromZero))
        );
    }

    /// <summary>
    /// 按目标 16:9 分辨率原地缩小截图。返回是否实际改变了尺寸。
    /// None、空图、目标大于原图或尺寸没有变化时不处理。
    /// </summary>
    public static bool TryScale(Image<Rgb24>? image, NotificationScreenshotSize size)
    {
        if (image == null || image.Width <= 0 || image.Height <= 0)
        {
            return false;
        }

        if (NormalizeSize(size) == NotificationScreenshotSize.None)
        {
            return false;
        }

        var (targetWidth, targetHeight) = ComputeScaledSize(image.Width, image.Height, size);
        if (targetWidth == image.Width && targetHeight == image.Height)
        {
            return false;
        }

        image.Mutate(context => context.Resize(targetWidth, targetHeight));
        return true;
    }
}
