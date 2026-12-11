using Android.App;
using Android.Content;
using Android.OS;

namespace TaoLive2.Shell.Rec;

/// <summary>
/// 到点起录闹钟（Run#48770084754 实锤：进程被系统冻结（cached app freezer）时 10 秒泵不跑，
/// 拨钟到点 120 秒不起录——纯进程内计时器调度在后台不可靠，真机同样受 Doze/冻结约束）。
/// 预约落账即设 SetAlarmClock 精确闹钟（Doze 豁免、系统级唤醒）：到点拉起进程并起
/// 前台服务保在班，泵恢复跑动即按统一口径起录。竞速起录/留片单源机制不变——闹钟只负责
/// 「把进程叫醒」，起录判定仍走泵（提前量/并发上限/失败处置全在泵内，不旁路）。
/// 权限：Android 12 起 SetAlarmClock 须 SCHEDULE_EXACT_ALARM/USE_EXACT_ALARM
/// （Run#48780565055 实锤缺权限 SecurityException 闹钟设不上），清单已声明，此处设前核验留痕。
/// </summary>
public static class RecAlarm
{
    private const int RequestCode = 3001;

    /// <summary>按账本最早预约任务重设闹钟（覆盖式幂等）；无预约任务撤闹钟。
    /// 账本每次落盘（Save→Persist）都会走到这里，预约/恢复/状态变化自动跟上。</summary>
    public static void Reschedule(Context ctx, RecLedger ledger)
    {
        try
        {
            var am = ctx.GetSystemService(Context.AlarmService) as AlarmManager;
            if (am is null) return;
            var pi = PendingIntent.GetBroadcast(ctx, RequestCode,
                new Intent(ctx, typeof(RecAlarmReceiver)),
                PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
            var next = ledger.All
                .Where(t => t.State == RecTaskEntity.Booked)
                .OrderBy(t => t.StartEpoch)
                .FirstOrDefault();
            if (next is null) { am.Cancel(pi); return; }
            var triggerMs = (next.StartEpoch - RecPrefs.LeadSec - 5) * 1000L;  // 提前量再留 5s 唤醒余量
            if (triggerMs <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) return;  // 已进提前量窗口：泵自会处理
            if (OperatingSystem.IsAndroidVersionAtLeast(31) && !am.CanScheduleExactAlarms())
            {
                // 权限被拒（清单已声明，正常不会走到）：闹钟设不上=冻结进程到点无人唤醒，留痕取证
                Android.Util.Log.Error("RecAlarm", "exact alarm not permitted (SCHEDULE_EXACT_ALARM denied)");
                return;
            }
            am.SetAlarmClock(new AlarmManager.AlarmClockInfo(triggerMs, pi), pi);
            Android.Util.Log.Info("RecAlarm", $"alarm set at {triggerMs} for {next.Program}");
        }
        catch (Exception ex)
        {
            // 闹钟失败不拖垮预约：进程在前台时泵兜底，失败留痕取证
            Android.Util.Log.Error("RecAlarm", $"set failed: {ex.GetType().Name}: {ex.Message}");
        }
    }
}

/// <summary>闹钟到点：广播豁免冻结把进程叫醒，起前台服务保在班，泵立即拍一拍起录。</summary>
[BroadcastReceiver(Name = "com.taotv.shell.RecAlarmReceiver", Enabled = true, Exported = false)]
public class RecAlarmReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null) return;
        try
        {
            var i = new Intent(context, typeof(RecForegroundService));
            i.PutExtra("rec_title", "定时录制");
            i.PutExtra("rec_text", "到点起录");
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
                context.StartForegroundService(i);
            else
                context.StartService(i);
        }
        catch { /* 服务起不来时进程已被广播唤醒，泵仍可跑 */ }
        try { RecScheduler.I.Poke(); } catch { }
    }
}
