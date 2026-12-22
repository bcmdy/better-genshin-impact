using BetterGenshinImpact.Service.Notification;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace BetterGenshinImpact.UnitTest.ServiceTests.NotificationTests;

public class NotificationScreenshotCompressorTests
{
    [Fact]
    public void DefaultSize_Is1280x720()
    {
        Assert.Equal(NotificationScreenshotSize.Width1280, NotificationScreenshotCompressor.DefaultSize);
        Assert.Equal((1280, 720), NotificationScreenshotCompressor.GetTargetSize(NotificationScreenshotCompressor.DefaultSize));
    }

    [Theory]
    [InlineData(NotificationScreenshotSize.None, null)]
    [InlineData(NotificationScreenshotSize.Width1920, 1920, 1080)]
    [InlineData(NotificationScreenshotSize.Width1600, 1600, 900)]
    [InlineData(NotificationScreenshotSize.Width1280, 1280, 720)]
    [InlineData(NotificationScreenshotSize.Width960, 960, 540)]
    [InlineData(NotificationScreenshotSize.Width640, 640, 360)]
    public void GetTargetSize_Returns16By9OrDefault(NotificationScreenshotSize size, int? width, int? height = null)
    {
        if (width == null)
        {
            Assert.Null(NotificationScreenshotCompressor.GetTargetSize(size));
        }
        else
        {
            Assert.Equal((width.Value, height!.Value), NotificationScreenshotCompressor.GetTargetSize(size));
        }
    }

    [Theory]
    [InlineData(1920, 1080, NotificationScreenshotSize.None, 1920, 1080)]
    [InlineData(1920, 1080, NotificationScreenshotSize.Width1920, 1920, 1080)]
    [InlineData(1920, 1080, NotificationScreenshotSize.Width1280, 1280, 720)]
    [InlineData(1920, 1080, NotificationScreenshotSize.Width960, 960, 540)]
    [InlineData(1920, 1080, NotificationScreenshotSize.Width640, 640, 360)]
    [InlineData(1600, 900, NotificationScreenshotSize.Width1280, 1280, 720)]
    public void ComputeScaledSize_For16By9Source_UsesTargetResolution(int width, int height, NotificationScreenshotSize size, int expectedWidth, int expectedHeight)
    {
        Assert.Equal((expectedWidth, expectedHeight), NotificationScreenshotCompressor.ComputeScaledSize(width, height, size));
    }

    [Theory]
    [InlineData(2560, 1080, NotificationScreenshotSize.Width1280, 1280, 540)]
    [InlineData(1600, 1200, NotificationScreenshotSize.Width1280, 960, 720)]
    [InlineData(1280, 720, NotificationScreenshotSize.Width1920, 1280, 720)]
    [InlineData(1366, 768, NotificationScreenshotSize.Width1280, 1280, 720)]
    [InlineData(3840, 2160, NotificationScreenshotSize.None, 3840, 2160)]
    public void ComputeScaledSize_KeepsAspectRatioAndNeverUpscales(int width, int height, NotificationScreenshotSize size, int expectedWidth, int expectedHeight)
    {
        Assert.Equal((expectedWidth, expectedHeight), NotificationScreenshotCompressor.ComputeScaledSize(width, height, size));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(4, 2)]
    [InlineData(9, 5)]
    public void ComputeScaledSize_NeverReturnsZero(int width, int height)
    {
        var (scaledWidth, scaledHeight) = NotificationScreenshotCompressor.ComputeScaledSize(width, height, NotificationScreenshotSize.Width640);
        Assert.True(scaledWidth >= 1);
        Assert.True(scaledHeight >= 1);
    }

    [Fact]
    public void NormalizeSize_UnknownValueFallsBackToDefault()
    {
        Assert.Equal(NotificationScreenshotCompressor.DefaultSize,
            NotificationScreenshotCompressor.NormalizeSize((NotificationScreenshotSize)9999));
    }

    [Fact]
    public void TryScale_ShrinksImageToTarget()
    {
        using var image = new Image<Rgb24>(1920, 1080, new Rgb24(10, 20, 30));

        Assert.True(NotificationScreenshotCompressor.TryScale(image, NotificationScreenshotSize.Width960));
        Assert.Equal(960, image.Width);
        Assert.Equal(540, image.Height);
    }

    [Fact]
    public void TryScale_None_LeavesImageUnchanged()
    {
        using var image = new Image<Rgb24>(1920, 1080);

        Assert.False(NotificationScreenshotCompressor.TryScale(image, NotificationScreenshotSize.None));
        Assert.Equal(1920, image.Width);
        Assert.Equal(1080, image.Height);
    }

    [Fact]
    public void TryScale_NullImage_ReturnsFalse()
    {
        Assert.False(NotificationScreenshotCompressor.TryScale(null, NotificationScreenshotSize.Width1280));
    }

    [Fact]
    public void NotificationConfig_DefaultsTo1280()
    {
        var config = new NotificationConfig();
        Assert.Equal(NotificationScreenshotSize.Width1280, config.ScreenshotSize);
    }

    [Fact]
    public void NotificationConfig_UnknownSize_FallsBackToDefault()
    {
        var config = new NotificationConfig { ScreenshotSize = (NotificationScreenshotSize)9999 };
        Assert.Equal(NotificationScreenshotSize.Width1280, config.ScreenshotSize);
    }
}
