namespace TaoLive.App;

/// <summary>台名归一口径（全量审核 2026-12-08 三现合并）：去首尾空格→大写→去空格。
/// 种子灌台、频道映射、健康账共用同一把钥匙；注意 DbChannelCatalog.TicketOf 语义不同（unknown→PendingFix）不在此列。</summary>
public static class ChannelKey
{
    public static string Of(string name) => name.Trim().ToUpperInvariant().Replace(" ", "");
}
