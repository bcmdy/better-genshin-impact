using System.Text.Json;
using System.Text.Json.Serialization;
using BetterGenshinImpact.Service.Notification;
using BetterGenshinImpact.Service.Notification.Model;
using BetterGenshinImpact.Service.Notification.Model.Enum;
using BetterGenshinImpact.Service.Notifier;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace BetterGenshinImpact.UnitTest.ServiceTests.NotificationTests;

/// <summary>
/// 通知截图格式、质量与尺寸保持的行为验证。
/// </summary>
public class NotificationScreenshotEncoderTests
{
    [Fact]
    public void Config_Defaults_AreJpegQuality70AndOriginalResolution()
    {
        var config = new NotificationConfig();
        Assert.Equal(NotificationScreenshotFormat.Jpeg, config.ScreenshotFormat);
        Assert.Equal(70, config.ScreenshotJpegQuality);
        Assert.Equal(NotificationScreenshotSize.None, config.ScreenshotSize);
        Assert.Equal(DiscordImageFormatNames.FollowGlobal, config.DiscordWebhookImageEncoder);
    }

    [Fact]
    public void Config_NormalizesUnknownFormatAndOutOfRangeQuality()
    {
        var config = new NotificationConfig
        {
            ScreenshotFormat = (NotificationScreenshotFormat)99,
            ScreenshotJpegQuality = 500
        };
        Assert.Equal(NotificationScreenshotFormat.Jpeg, config.ScreenshotFormat);
        Assert.Equal(100, config.ScreenshotJpegQuality);

        config.ScreenshotJpegQuality = -10;
        Assert.Equal(1, config.ScreenshotJpegQuality);
    }

    [Fact]
    public void Config_DeserializesLegacyJsonWithoutNewFields()
    {
        var config = JsonSerializer.Deserialize<NotificationConfig>(
            "{\"IncludeScreenShot\":true,\"ScreenshotSize\":1280,\"FeishuWebhookUrl\":\"https://example.test\"}");
        Assert.NotNull(config);
        Assert.Equal(NotificationScreenshotFormat.Jpeg, config.ScreenshotFormat);
        Assert.Equal(70, config.ScreenshotJpegQuality);
        // 旧配置已保存的合法分辨率保留，不静默覆盖
        Assert.Equal(NotificationScreenshotSize.Width1280, config.ScreenshotSize);
        Assert.Equal("https://example.test", config.FeishuWebhookUrl);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(70)]
    [InlineData(100)]
    public void Encode_Jpeg_UsesQualityAndPreservesDimensions(int quality)
    {
        using var image = CreateComplexImage(517, 293);
        var options = new NotificationScreenshotEncodingOptions(NotificationScreenshotFormat.Jpeg, quality);

        var encoded = NotificationScreenshotEncoder.Encode(image, options);

        Assert.Equal("JPEG", Image.DetectFormat(encoded.Bytes).Name);
        Assert.Equal("jpg", encoded.Extension);
        Assert.Equal("image/jpeg", encoded.MimeType);
        Assert.Equal("screenshot.jpg", encoded.FileName);
        using var decoded = Image.Load<Rgb24>(encoded.Bytes);
        Assert.Equal(517, decoded.Width);
        Assert.Equal(293, decoded.Height);
    }

    [Fact]
    public void Encode_JpegQualityAffectsSizeWithoutChangingDimensions()
    {
        using var image = CreateComplexImage(640, 360);
        var low = NotificationScreenshotEncoder.Encode(image,
            new NotificationScreenshotEncodingOptions(NotificationScreenshotFormat.Jpeg, 50));
        var high = NotificationScreenshotEncoder.Encode(image,
            new NotificationScreenshotEncodingOptions(NotificationScreenshotFormat.Jpeg, 90));

        Assert.True(low.Bytes.Length < high.Bytes.Length);
        using var lowImage = Image.Load<Rgb24>(low.Bytes);
        using var highImage = Image.Load<Rgb24>(high.Bytes);
        Assert.Equal((640, 360), (lowImage.Width, lowImage.Height));
        Assert.Equal((640, 360), (highImage.Width, highImage.Height));
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(3840, 2160)]
    [InlineData(1234, 567)]
    [InlineData(16, 9)]
    public void Encode_Png_IsLosslessAndPreservesDimensions(int width, int height)
    {
        using var image = CreateComplexImage(width, height);
        var encoded = NotificationScreenshotEncoder.Encode(image,
            new NotificationScreenshotEncodingOptions(NotificationScreenshotFormat.Png, 1));

        Assert.Equal("PNG", Image.DetectFormat(encoded.Bytes).Name);
        Assert.Equal("png", encoded.Extension);
        Assert.Equal("image/png", encoded.MimeType);
        using var decoded = Image.Load<Rgb24>(encoded.Bytes);
        Assert.Equal(width, decoded.Width);
        Assert.Equal(height, decoded.Height);
        Assert.Equal(image[0, 0], decoded[0, 0]);
    }

    [Fact]
    public async Task BaseNotificationData_JsonUsesSharedEncodedBytes()
    {
        using var image = new Image<Rgb24>(32, 24, new Rgb24(12, 34, 56));
        var data = new BaseNotificationData
        {
            Event = NotificationEvent.Test.Code,
            Result = NotificationEventResult.Success,
            Screenshot = image
        };
        await NotificationService.PrepareScreenshotForTestingAsync(
            data,
            new NotificationScreenshotEncodingOptions(NotificationScreenshotFormat.Png, 70));

        var json = JsonSerializer.Serialize(data, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
        });
        using var doc = JsonDocument.Parse(json);
        var base64 = doc.RootElement.GetProperty("screenshot").GetString();
        Assert.Equal(data.EncodedScreenshot!.ToBase64(), base64);
        Assert.Equal("PNG", Image.DetectFormat(Convert.FromBase64String(base64!)).Name);
        Assert.False(doc.RootElement.TryGetProperty("encoded_screenshot", out _));
        Assert.False(doc.RootElement.TryGetProperty("screenshot_base64", out _));
    }

    [Fact]
    public async Task ResolveForChannelAsync_DiscordFollowsGlobalOrKeepsExplicitFormat()
    {
        using var image = CreateComplexImage(128, 72);
        var data = new BaseNotificationData { Screenshot = image };
        await NotificationService.PrepareScreenshotForTestingAsync(
            data,
            new NotificationScreenshotEncodingOptions(NotificationScreenshotFormat.Jpeg, 42));

        var follow = await NotificationScreenshotEncoder.ResolveForChannelAsync(
            data, DiscordImageFormatNames.FollowGlobal);
        Assert.Same(data.EncodedScreenshot, follow);

        var explicitPng = await NotificationScreenshotEncoder.ResolveForChannelAsync(
            data, nameof(DiscordWebhookNotifier.ImageEncoderEnum.Png));
        Assert.Equal("PNG", Image.DetectFormat(explicitPng!.Bytes).Name);
        Assert.Equal("screenshot.png", explicitPng.FileName);

        var explicitWebp = await NotificationScreenshotEncoder.ResolveForChannelAsync(
            data, nameof(DiscordWebhookNotifier.ImageEncoderEnum.WebP));
        Assert.Equal("Webp", Image.DetectFormat(explicitWebp!.Bytes).Name);
        Assert.Equal("image/webp", explicitWebp.MimeType);

        var explicitJpeg = await NotificationScreenshotEncoder.ResolveForChannelAsync(
            data, nameof(DiscordWebhookNotifier.ImageEncoderEnum.Jpeg));
        Assert.Same(data.EncodedScreenshot, explicitJpeg);
    }

    private static Image<Rgb24> CreateComplexImage(int width, int height)
    {
        var pixels = new byte[width * height * 3];
        new Random(20261225).NextBytes(pixels);
        return Image.LoadPixelData<Rgb24>(pixels, width, height);
    }
}
