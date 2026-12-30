using System;
using System.IO;
using System.Threading.Tasks;
using BetterGenshinImpact.Helpers;
using BetterGenshinImpact.Service.Notification.Model;
using BetterGenshinImpact.Service.Notifier.Exception;
using BetterGenshinImpact.Service.Notifier.Interface;
using Microsoft.Toolkit.Uwp.Notifications;
using SixLabors.ImageSharp;

namespace BetterGenshinImpact.Service.Notifier;

public class WindowsUwpNotifier : INotifier
{
    public string Name => "Windows通知";

    public async Task SendAsync(BaseNotificationData data)
    {
        if (AssistantPresentation.Hidden) return Task.CompletedTask;
        var toastBuilder = new ToastContentBuilder();

        if (data.Screenshot != null)
        {
            var encoded = data.EncodedScreenshot
                          ?? throw new NotifierException("通知截图编码失败，无法发送 Windows 通知图片");
            string uniqueFileName = $"notification_image_{Guid.NewGuid()}.{encoded.Extension}";
            string imagePath = Path.Combine(TempManager.GetTempDirectory(), uniqueFileName);
            await File.WriteAllBytesAsync(imagePath, encoded.Bytes);
            toastBuilder.AddHeroImage(new Uri(imagePath));
        }

        if (!string.IsNullOrEmpty(data.Message))
        {
            toastBuilder.AddText(data.Message);
        }

        toastBuilder.Show(toast =>
        {
            toast.Group = data.Event.ToString();
            toast.ExpirationTime = DateTime.Now.AddHours(12);
        });
    }
}
