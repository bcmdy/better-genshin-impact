using System.Threading;
using System.Threading.Tasks;
using static BetterGenshinImpact.GameTask.Common.TaskControl;
using BetterGenshinImpact.GameTask.Common.Element.Assets;
using BetterGenshinImpact.GameTask.Model.Area;
using BetterGenshinImpact.GameTask.AutoFight.Assets;
using System.Linq;
using BetterGenshinImpact.Core.Recognition;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using BetterGenshinImpact.GameTask.Common;
using BetterGenshinImpact.GameTask.Common.BgiVision;
using BetterGenshinImpact.Core.Input;
using static Vanara.PInvoke.User32;

namespace BetterGenshinImpact.GameTask.Common.Job;

public class NetworkRecovery
{
    public string Name => "断网恢复";
    
    private static RecognitionObject GetConfirmRa(bool isOcrMatch = false,params string[] targetText)
    {
        using var screenArea = CaptureToRectArea();
        return GetConfirmRa(screenArea, isOcrMatch, targetText);
    }

    private static RecognitionObject GetConfirmRa(ImageRegion screenArea, bool isOcrMatch = false, params string[] targetText)
    {
        var x = (int)(screenArea.Width * 0.3);
        var y = (int)(screenArea.Height * 0.1);
        var width = (int)(screenArea.Width * 0.65);
        var height = (int)(screenArea.Height * 0.87);

        return isOcrMatch ? RecognitionObject.OcrMatch(x, y, width, height, targetText) :
            RecognitionObject.Ocr(x, y, width, height);
    }

    /// <summary>
    /// 供快速拖动环境恢复在连续多次开图失败后检测画面是否存在明确断线提示或登录入口。
    /// </summary>
    internal static string? FindDisconnectPromptText(ImageRegion screen, bool allowLoginPrompt)
    {
        var ocrRegions = screen.FindMulti(GetConfirmRa(screen));
        try
        {
            return NetworkRecoveryDecisions.MatchDisconnectPromptText(
                ocrRegions.Select(t => t.Text), allowLoginPrompt);
        }
        finally
        {
            foreach (var region in ocrRegions) region.Dispose();
        }
    }

    private static string NormalizeOcrText(string? text)
        => string.IsNullOrWhiteSpace(text) ? string.Empty : string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

    /// <summary>
    /// 当前画面是否需要按登录按钮进入游戏（登录、进入游戏确认）。
    /// 月卡/原石领取属于游戏内弹窗，不应被当成登录门；地图、更换队伍、烹饪、F1、
    /// 派遣等界面上的“确认/取消”同样不是登录入口，统一交由返回主界面流程收起。
    /// </summary>
    private static bool IsLoginScreen(ImageRegion screen)
    {
        using var chooseEnter = screen.Find(RecognitionAssets.Get("GameLoading", "ChooseEnterGame", screen));
        if (chooseEnter.IsExist()) return true;
        using var enterGame = screen.Find(RecognitionAssets.Get("GameLoading", "EnterGame", screen));
        return enterGame.IsExist();
    }

    /// <summary>
    /// 受保护环境恢复期间推进或退出已知的游戏内遮挡界面。
    /// 恢复暂停会挂起自动剧情等实时触发器，不能像启动时那样仅“让位”给它们；
    /// 对话、探索派遣、可关闭弹窗需要在这里主动收尾，未知界面保持不盲按。
    /// </summary>
    private static async Task CloseKnownRecoverUiAsync(CancellationToken ct)
    {
        using var screen = CaptureToRectArea();
        if (Bv.IsInMainUi(screen)) return;

        if (Bv.IsInTalkUi(screen))
        {
            var talkOptions = new ChooseTalkOptionTask();
            if (await talkOptions.ClickChatExitUntilMainUi(ct, 6)) return;
            await talkOptions.SelectLastOptionUntilEnd(ct, null, 6);
            await Task.Delay(300, ct);
            return;
        }

        if (FindExpeditionCollectButton(screen) is { } collect)
        {
            Logger.LogInformation("[网络恢复] 识别到探索派遣界面，尝试领取并退出");
            collect.Click();
            collect.Dispose();
            await Task.Delay(1100, ct);
            using var afterCollect = CaptureToRectArea();
            if (FindExpeditionRecommitButton(afterCollect) is { } recommit)
            {
                recommit.Click();
                recommit.Dispose();
                await Task.Delay(500, ct);
            }
            InputHub.Foreground.Keyboard.KeyPress(VK.VK_ESCAPE);
            await Task.Delay(500, ct);
            return;
        }

        if (Bv.IsInAnyClosableUi(screen) || Bv.IsInPromptDialog(screen))
        {
            InputHub.Foreground.Keyboard.KeyPress(VK.VK_ESCAPE);
            await Task.Delay(500, ct);
        }
    }

    private static Region? FindExpeditionCollectButton(ImageRegion screen)
    {
        var region = screen.Find(RecognitionAssets.Get("AutoSkip", "Collect", screen.Width, screen.Height));
        return region.IsEmpty() ? null : region;
    }

    private static Region? FindExpeditionRecommitButton(ImageRegion screen)
    {
        var region = screen.Find(RecognitionAssets.Get("AutoSkip", "Re", screen.Width, screen.Height));
        return region.IsEmpty() ? null : region;
    }

    //完成任务标志
    public static bool RecoveryNetworkDone = false;

    public static async Task Start(CancellationToken ct, bool verifyMainUi = false, bool clearSuspend = true,
        int mainUiAttempts = 60)
    {
        ct.ThrowIfCancellationRequested();
        RecoveryNetworkDone = false;

        var aa =await NewRetry.WaitForElementDisappear(
            GetConfirmRa(true,"连接超时","连接已断开","网络错误","无法登录服务器","提示","通知"),
            screen => {
                var confirm = screen.FindMulti(GetConfirmRa(screen));
                try
                {
                    // 游戏内半透明断线弹窗覆盖在主界面上时左上角派蒙图标仍可能可见，
                    // 仅当未匹配到明确断线文案（如普通“提示/通知”）时才因在主界面跳过点击。
                    if (verifyMainUi && BetterGenshinImpact.GameTask.Common.BgiVision.Bv.IsInMainUi(screen)
                        && NetworkRecoveryDecisions.MatchDisconnectPromptText(
                            confirm.Select(t => t.Text), allowLoginPrompt: false) == null)
                    {
                        return;
                    }
                    var confirmDone = confirm.LastOrDefault(t =>
                    {
                        var normalized = NormalizeOcrText(t.Text);
                        return Regex.IsMatch(normalized, "确认")
                               || Regex.IsMatch(normalized, "点击进入")
                               || Regex.IsMatch(normalized, "重新连接");
                    });
                    if (confirmDone != null)
                    {
                        Logger.LogWarning("点击: {confirmDone.Text}",confirmDone.Text);
                        confirmDone.Click();
                    }
                }
                finally
                {
                    foreach (var region in confirm) region.Dispose();
                }
            },
            ct,
            3,
            1000
        );

        // if (!aa)
        // {
        //     return;
        // }

        await Task.Delay(1000, ct);

        await NewRetry.WaitForElementDisappear(
            GetConfirmRa(true,"连接超时","连接已断开","网络错误","无法登录服务器","提示","通知"),
            screen => {
                var confirm = screen.FindMulti(GetConfirmRa(screen));
                try
                {
                    if (verifyMainUi && BetterGenshinImpact.GameTask.Common.BgiVision.Bv.IsInMainUi(screen)
                        && NetworkRecoveryDecisions.MatchDisconnectPromptText(
                            confirm.Select(t => t.Text), allowLoginPrompt: false) == null)
                    {
                        return;
                    }
                    var confirmDone = confirm.LastOrDefault(t =>
                    {
                        var normalized = NormalizeOcrText(t.Text);
                        return Regex.IsMatch(normalized, "确认") || Regex.IsMatch(normalized, "重新连接");
                    });
                    if (confirmDone != null)
                    {
                        Logger.LogWarning("点击: {confirmDone.Text}",confirmDone.Text);
                        confirmDone.Click();
                    }
                }
                finally
                {
                    foreach (var region in confirm) region.Dispose();
                }
            },
            ct,
            3,
            1000
        );

        var mainUiAppeared = await NewRetry.WaitForElementAppear(
            ElementAssets.Instance.PaimonMenuRo,
            ()  => {

                if (RecoveryNetworkDone && !IsSuspendedByWindow)
                {
                    Logger.LogWarning("回到主页-1:{RecoveryNetworkDone} - {IsSuspendedByWindow}",RecoveryNetworkDone,IsSuspendedByWindow);
                    return;//回到主页一次后，后续异步执行的所有操作都取消
                }
                if (clearSuspend) IsSuspendedByNetwork = true;
                using var ra = CaptureToRectArea();
                // 受保护恢复只在仍未到主界面时处理登录按钮，避免返回大世界后继续盲点。
                if (verifyMainUi && BetterGenshinImpact.GameTask.Common.BgiVision.Bv.IsInMainUi(ra)) return;
                Logger.LogWarning("[网络恢复] 正在等待游戏返回主界面");

                // 白名单：只有确认是登录界面才点登录按钮。其余游戏内界面
                // （地图、更换队伍、烹饪制作、F1、对话、派遣等）不点这里的 OCR 结果，
                // 由受保护恢复的界面收尾和 ReturnMainUiTask 按 Esc 收起。
                if (!IsLoginScreen(ra)) return;

                // 月卡/原石领取界面用固定位置关闭，避免误点“确认/取消”以外的登录 OCR 结果。
                if (Bv.IsInBlessingOfTheWelkinMoon(ra)
                    || !ra.Find(ElementRecognition.Get("Primogem", ra)).IsEmpty())
                {
                    GameCaptureRegion.GameRegion1080PPosClick(100, 100);
                    return;
                }

                var tips = ra.Find(ElementAssets.Instance.MiMenuRo);
                if (tips.IsExist())
                {
                    tips.Click();
                    tips.Dispose();
                }
                
                var enter =
                    ra.FindMulti(GetConfirmRa());
                var enterDone = enter.FirstOrDefault(t =>
                    Regex.IsMatch(t.Text, "^确认$")  || Regex.IsMatch(t.Text, "^取消$") || 
                    Regex.IsMatch(t.Text, "点击进入"));
                if (enterDone != null)
                {
                    enterDone.Click();
                    enterDone.Dispose();
                }
                
                var enterG = enter.FirstOrDefault(t =>
                    Regex.IsMatch(t.Text, "登录其他账号"));
                if (enterG != null)
                {
                    enterG.ClickTo(0,-enterG.Height);
                    enterG.Dispose();
                }                

                var exit = enter.FirstOrDefault(t =>
                    Regex.IsMatch(t.Text, "忘记密码"));
                if (exit != null)
                {
                    GameCaptureRegion.GameRegion1080PPosClick(1257,258); 
                }
            },
            ct,
            mainUiAttempts,
            1000
        );
        
        ct.ThrowIfCancellationRequested();
        // 确认是登录界面时由上面的点击逻辑推进，停手等待下一轮；
        // 游戏内对话、派遣和弹窗由受保护恢复主动收尾，不能交给已暂停的自动跳过。
        if (verifyMainUi && !mainUiAppeared)
        {
            using var pending = CaptureToRectArea();
            if (IsLoginScreen(pending)) return;
        }
        if (verifyMainUi) await CloseKnownRecoverUiAsync(ct);
        Logger.LogInformation("[网络恢复] 正在确认主界面，尚未解除暂停");
        await new ReturnMainUiTask().Start(ct);
        ct.ThrowIfCancellationRequested();
        if (verifyMainUi)
        {
            using var screen = CaptureToRectArea();
            if (!BetterGenshinImpact.GameTask.Common.BgiVision.Bv.IsInMainUi(screen)) return;
        }
        if (!clearSuspend) return; // 快速拖动模式由真实开图/关图响应确认后统一解除。
        GameCaptureRegion.GameRegion1080PPosClick(960, 540);
        IsSuspendedByNetwork = false;
        RecoveryNetworkDone = true;
        IsSuspendedByWindow = false;
    }
}
