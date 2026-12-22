using BetterGenshinImpact.Service.Notification;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace BetterGenshinImpact.UnitTest.ServiceTests.NotificationTests;

public class NotificationScreenshotCompressorTests
{
    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1366, 768)]
    public void ComputeScaledSize_At100Percent_KeepsOriginalSize(int width, int height)
    {
        Assert.Equal((width, height), NotificationScreenshotCompressor.ComputeScaledSize(width, height, 100));
    }

    [Theory]
    [InlineData(1920, 1080, 50, 960, 540)]
    [InlineData(1920, 1080, 25, 480, 270)]
    [InlineData(1366, 768, 50, 683, 384)]
    [InlineData(3840, 2160, 10, 384, 216)]
    [InlineData(1920, 1080, 80, 1536, 864)]
    public void ComputeScaledSize_ScalesBothDimensionsByPercent(int width, int height, int percent, int expectedWidth, int expectedHeight)
    {
        Assert.Equal((expectedWidth, expectedHeight), NotificationScreenshotCompressor.ComputeScaledSize(width, height, percent));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(4, 2)]
    [InlineData(9, 5)]
    public void ComputeScaledSize_NeverReturnsZero(int width, int height)
    {
        var (scaledWidth, scaledHeight) = NotificationScreenshotCompressor.ComputeScaledSize(width, height, 10);
        Assert.True(scaledWidth >= 1);
        Assert.True(scaledHeight >= 1);
    }

    [Theory]
    [InlineData(0, 80)]
    [InlineData(-20, 80)]
    [InlineData(9, 80)]
    [InlineData(101, 80)]
    [InlineData(10, 10)]
    [InlineData(50, 50)]
    [InlineData(100, 100)]
    public void NormalizeScalePercent_OutOfRangeFallsBackToDefault(int input, int expected)
    {
        Assert.Equal(expected, NotificationScreenshotCompressor.NormalizeScalePercent(input));
    }

    [Fact]
    public void TryScale_ShrinksImageProportionally()
    {
        using var image = new Image<Rgb24>(200, 100, new Rgb24(10, 20, 30));

        Assert.True(NotificationScreenshotCompressor.TryScale(image, 50));
        Assert.Equal(100, image.Width);
        Assert.Equal(50, image.Height);
    }

    [Fact]
    public void TryScale_At100Percent_LeavesImageUnchanged()
    {
        using var image = new Image<Rgb24>(200, 100);

        Assert.False(NotificationScreenshotCompressor.TryScale(image, 100));
        Assert.Equal(200, image.Width);
        Assert.Equal(100, image.Height);
    }

    [Fact]
    public void TryScale_NullImage_ReturnsFalse()
    {
        Assert.False(NotificationScreenshotCompressor.TryScale(null, 50));
    }

    [Fact]
    public void NotificationConfig_DefaultsTo80Percent()
    {
        var config = new NotificationConfig();
        Assert.Equal(80, config.ScreenshotScalePercent);
    }

    [Theory]
    [InlineData(50, 50)]
    [InlineData(0, 80)]
    [InlineData(5, 80)]
    [InlineData(150, 80)]
    public void NotificationConfig_InvalidScalePercent_FallsBackToDefault(int input, int expected)
    {
        var config = new NotificationConfig { ScreenshotScalePercent = input };
        Assert.Equal(expected, config.ScreenshotScalePercent);
    }
}
