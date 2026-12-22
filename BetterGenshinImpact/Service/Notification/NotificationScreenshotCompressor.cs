using System;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace BetterGenshinImpact.Service.Notification;

/// <summary>
/// 通知截图按比例缩放。只缩小分辨率，编码格式仍由各通知渠道决定。
/// </summary>
public static class NotificationScreenshotCompressor
{
    /// <summary>允许的最小缩放比例（百分比）。</summary>
    public const int MinScalePercent = 10;

    /// <summary>最大缩放比例（百分比），100 表示保持原始尺寸。</summary>
    public const int MaxScalePercent = 100;

    /// <summary>默认缩放比例（百分比），适度缩小以减小通知图片体积，同时保持文字可读。</summary>
    public const int DefaultScalePercent = 80;

    /// <summary>
    /// 将配置的比例归一化到允许范围；越界值回落到默认值（80%），避免异常配置把截图缩得过小。
    /// </summary>
    public static int NormalizeScalePercent(int scalePercent)
        => scalePercent is < MinScalePercent or > MaxScalePercent ? DefaultScalePercent : scalePercent;

    /// <summary>
    /// 计算按比例缩放后的尺寸：宽高同比例缩小，结果至少为 1 像素。
    /// 比例无效或为 100% 时返回原始尺寸。
    /// </summary>
    public static (int Width, int Height) ComputeScaledSize(int width, int height, int scalePercent)
    {
        if (width <= 0 || height <= 0)
        {
            return (Math.Max(1, width), Math.Max(1, height));
        }

        var percent = NormalizeScalePercent(scalePercent);
        if (percent >= MaxScalePercent)
        {
            return (width, height);
        }

        var scaledWidth = Math.Max(1, (int)Math.Round(width * percent / 100.0, MidpointRounding.AwayFromZero));
        var scaledHeight = Math.Max(1, (int)Math.Round(height * percent / 100.0, MidpointRounding.AwayFromZero));
        return (scaledWidth, scaledHeight);
    }

    /// <summary>
    /// 按配置的比例原地缩小截图。返回是否实际改变了尺寸。
    /// 空图、100% 或尺寸没有变化时不处理。
    /// </summary>
    public static bool TryScale(Image<Rgb24>? image, int scalePercent)
    {
        if (image == null || image.Width <= 0 || image.Height <= 0)
        {
            return false;
        }

        var (width, height) = ComputeScaledSize(image.Width, image.Height, scalePercent);
        if (width == image.Width && height == image.Height)
        {
            return false;
        }

        // 宽高已经按同一比例算好，这里按目标尺寸精确缩放。
        image.Mutate(context => context.Resize(new ResizeOptions
        {
            Size = new Size(width, height),
            Mode = ResizeMode.Stretch
        }));
        return true;
    }
}
