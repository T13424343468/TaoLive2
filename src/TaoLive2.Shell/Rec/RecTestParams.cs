namespace TaoLive2.Shell.Rec;

/// <summary>
/// 录制码率测试参数（老板令 2026-12-11：「在拉满带宽的前提下选择合适的码率去测试，作为测试参数，出包再改回来」）。
/// 文件式钩子：应用私有目录 files/test_bitrate.txt 存在且为正整数（bps）时生效——
/// 变体钉取按「不超测试码率的最大档」选源、预约空间估算按测试码率；
/// 交付包无此文件 = 16M 满档，口径不变（PRD 4.2 钉最高码率先连后录）。
/// 云测脚本按实测带宽选档后以 root 写入本文件；不缓存（S6 预约即触发首次读取，注入须同进程即刻生效），
/// 读失败/内容非法一律回退满档，不致命。
/// </summary>
public static class RecTestParams
{
    private const string FileName = "test_bitrate.txt";

    /// <summary>测试码率（bps）；null = 无测试参数，走满档口径。每次实读，不缓存。</summary>
    public static long? BitrateBps => TryRead();

    /// <summary>生效口径：预约空间估算与任务卡预计体积按测试码率，未生效按 16M 满档。</summary>
    public static long EstimateBitrateBps => BitrateBps ?? RecConst.DefaultBitrateBps;

    private static long? TryRead()
    {
        try
        {
            var path = Path.Combine(Application.Context!.FilesDir!.AbsolutePath!, FileName);
            if (!File.Exists(path)) return null;
            var text = File.ReadAllText(path).Trim();
            if (!long.TryParse(text, out var bps) || bps < 100_000) return null;   // 下限 0.1Mbps 防呆
            return Math.Min(bps, RecConst.DefaultBitrateBps);   // 测试参数只降不升，满档封顶
        }
        catch { return null; }   // 读失败回退满档（交付包口径），不致命
    }
}
