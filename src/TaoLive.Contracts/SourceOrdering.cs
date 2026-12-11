using System.Collections.Generic;
using System.Linq;

namespace TaoLive.Contracts;

/// <summary>
/// 选源排序统一口径（老板 2026-12-11 令「录制没走播放的链路，碰到源死就不管了」）：
/// 播放与录制共用同一份排序——判死源沉底，其余按质量分降序、链路序升序。
/// 背景：探活只看清单响应，盗播死源（清单 200、分片全 404）曾凭高分压过官方源；
/// 分片级死活由运行期实锤（录制 SourceUnavailableException 换源 / 播放换线），
/// 排序层只做一件事：已判死的源不再排在前排。
/// </summary>
public static class SourceOrdering
{
    public static IEnumerable<SourceInfo> Order(IEnumerable<SourceInfo> sources)
        => sources
            .OrderBy(s => s.Status == SourceStatus.Dead ? 1 : 0)
            .ThenByDescending(s => s.QualityScore)
            .ThenBy(s => s.Priority);
}
