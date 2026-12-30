using BetterGenshinImpact.Core.Input;
using BetterGenshinImpact.Core.Recognition;
using BetterGenshinImpact.GameTask.AutoGeniusInvokation.Exception;
using BetterGenshinImpact.GameTask.Common;
using BetterGenshinImpact.GameTask.Common.BgiVision;
using Microsoft.Extensions.Logging;
using System;
using static BetterGenshinImpact.GameTask.Common.TaskControl;
using static Vanara.PInvoke.User32;

namespace BetterGenshinImpact.GameTask.AutoSkip;

public class OneKeyExpeditionTask
{
    /// <summary>执行一键领取与再次派遣，返回是否确认已退出派遣页面。</summary>
    public bool Run()
    {
        var completed = false;
        try
        {
            SystemControl.ActivateWindow();

            for (int i = 0; i < 2; i++)
            {
                // 1.全部领取
                var region = CaptureToRectArea(true);
                // Cv2.ImWrite($"log/ts.png", region.SrcMat);
                var ra = region.Find(RecognitionAssets.Get("AutoSkip", "Collect", region.Width, region.Height));
                if (!ra.IsEmpty())
                {
                    ra.Click();
                    Logger.LogInformation("探索派遣：{Text}", "全部领取");
                    Sleep(1100);
                    // 2.重新派遣
                    NewRetry.Do(() =>
                    {
                        Sleep(1);
                        region = CaptureToRectArea(true);
                        var ra2 = region.Find(RecognitionAssets.Get("AutoSkip", "Re", region.Width, region.Height));
                        if (ra2.IsEmpty())
                        {
                            throw new RetryException("未检测到弹出菜单");
                        }
                        else
                        {
                            ra2.Click();
                            Logger.LogInformation("探索派遣：{Text}", "再次派遣");
                        }
                    }, TimeSpan.FromSeconds(1), 3);

                    // 3.退出派遣页面 ESC
                    Sleep(500);
                    InputHub.Foreground.Keyboard.KeyPress(VK.VK_ESCAPE);
                    Sleep(500);
                    using var afterExit = CaptureToRectArea();
                    completed = Bv.IsInMainUi(afterExit) || Bv.IsInTalkUi(afterExit);
                    Logger.LogInformation("探索派遣：{Text}", completed ? "完成" : "已发送退出但未确认主界面");
                    break;
                }
                else
                {
                    Logger.LogInformation("探索派遣：{Text}", "未找到领取按钮");
                    if (i == 0)
                    {
                        Logger.LogInformation("探索派遣：{Text}", "等待1s后重试");
                        Sleep(1000);
                    }
                    continue;
                }
            }
        }
        catch (Exception e)
        {
            Logger.LogInformation(e.Message);
        }
        finally
        {
            TaskContext.Instance().Runtime?.MaskWindowDrawingBoard.ClearAll();
        }
        return completed;
    }
}
