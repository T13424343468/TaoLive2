# TaoLive 全仓编码规范审查发现清单（2026-12-09 23:1x 班）

> 依据：tao-code-standard v3.5 全量审查纪律（五.4 四维：规范落实/风格/更优写法/可疑写法）。
> 范围：src 全部 15 模块 211 文件 45285 行 + tests。机械扫描 + 核心模块（Session/Standby）逐行通读。
> 分级：红灯=必修才出包；黄灯=排后续批次逐个收口；绿灯=存档备查。

## 红灯

### 红1 无 BOM 源文件 82 个（家法「源码带BOM」）
排除 obj 生成件后 82 个源文件无 BOM。分布：TaoLive.Data 14、TaoLive.Services 9、TaoLive.Session 9、tests 11、TaoLive.Shim 6、TaoLive.Contracts 6、TaoLive.App 6、TaoLive.Win 6、TaoLive.Phone 4、TaoLive.Kernel.Android 3、TaoLive.Tv 3、TaoLive.Playback 2、TaoLive.Players 2、TaoLive.Kernel.Win 1。
整改：批量补 BOM 一笔 commit（改动隔离纪律一.8），补后编译+全测回归。

### 红2 非原子落盘 6 处（三.6 家法 tmp+move）
- src/TaoLive.Win/FrameProbeService.cs:202（台标缓存）
- src/TaoLive.Tv/FrameProbeService.cs:194（台标缓存）
- src/TaoLive.Phone/FrameProbeService.cs:194（台标缓存）
- src/TaoLive.Shim/Shims/TicketSupply.cs:950（票缓存账）
- src/TaoLive.Shim/Shims/Foundation.cs:355（watch_time.json 观看时长账）
- src/TaoLive.Shim/Shims/Foundation.cs:423（switch_affinity.json 换台亲和账）
- src/TaoLive.Shim/Shims/Catalog.cs:427（device_guid.txt 设备标识）
均为直接 WriteAllText，断电/崩溃即整本清零。账本类（watch_time/switch_affinity/票缓存）优先。Session.cs:196 已是 tmp+move 正确范式，照抄收敛。

### 红3 机制级断点（上轮已实锤，修复等老板拍板）
确认账挂装载账（LoadRaceWinnerAsync/ConfirmWinnerLoaded）+ 换屏终检帧时点错位（ContentCertify.VerifyFrame 流头帧 vs 在屏帧）+ 帧停升级沿不查热备 + 正播金字挂装载账。详见 goal.md 12-09 23:1x 段。

## 黄灯

### 黄1 裸 catch{} 全仓 139 处（五.5 统一收敛口径）
纯空吞 111 处 + 仅注释 28 处。分布：Kernel.Android 37、Phone 29、Tv 9、Kernel.Win 8、Shim 7、TaoAura.Video 7、App 4、Win 3、Session 3、Players 1。多数为释放/收尾防御性吞（try{Release()}catch{}），按规范一律视为违反三.2，用统一安全包装工具收敛（落日志或显式注释豁免账），不逐处手写零散补丁。

### 黄2 超 400 行文件 18 个（三.1）
Phone/MainActivity.cs 5712、Tv/MainActivity.cs 3739、AuraVideoPipeline.cs 2179、Phone/SettingsUi.cs 2013、ExoPlayerKernel.cs 1722、Win/MainWindow.xaml.cs 1404、Tv/SettingsUi.cs 1365、Phone/TouchUi.cs 1306、PlaybackSession.cs 1298、Shim/TicketSupply.cs 1120、Shim/Session.cs 792、AuraShaders.cs 656、StandbyWater.cs 645、ProbeScheduler.cs 557、App/SessionView.cs 435、Shim/Catalog.cs 434、Shim/Foundation.cs 428、App/AppHost.cs 425。遗产规模，拆分走变更闸门（五.3），不随本轮动。

### 黄3 单文件多顶层类型 12 个（三.1）
Shim/Session.cs 29 类、Contracts/Interfaces.cs 26、Dtos.cs 20、Repositories.cs 14、Entities.cs 13、Foundation.cs 11、Model.cs 8、Catalog.cs 7、L4Facades.cs 6、MiscRepositories.cs 4、ResourceService.cs 3、FeedParser.cs 3、StandbyWater.cs 3（StandbyWater/StandbyWaterOptions/HlsParser）。同上遗产口径。

### 黄4 同步等待 3 处（三.3，UI 链零命中）
- Shim/Catalog.cs:346 Fetch 同步等网络（GetAwaiter().GetResult()）——调用方 Tv/Phone MainActivity 均在 Task.Run 后台线程调用，不死锁；但类内已有异步口未用，建议收敛走异步口。
- Phone/SettingsUi.cs:551——后台 Task.Run 诊断页构建，已留档（2026-12-08 全量审核），打磨期收。
- Win/FrameProbeService.cs:272——Task.Run 包装解码，后台线程。

### 黄5 一.9 写死点名册 1 处
PlaybackSession.BuildLoadHeaders：nmtv.cn Referer 主机规则落代码（注释自证「存量升级库源行无 headers 字段同样生效」，属临时写死有据）。建议转档案/配置数据驱动，新主机规则入库不改码。

### 黄6 可疑写法 2 处
- TripleStandbyPool.AdoptStandby（139-163 行）：注释称「已在池或超容按幂等不动」，代码只查已在池、无容量检查——换线路径采纳旧源可致池内路数超 cap。实际场景多在池内幂等命中，影响有限，补齐口径。
- StandbyWater._originByProxyId 只增不清（ResetBufferLocked 不清，注释称按需拉取兜底保留）——长会话字典缓涨（每段一条 URL 映射，约 360 条/小时/路），建议加窗口清理口径。

## 绿灯（存档备查）

- async void 14 处全在 Win/MainWindow.xaml.cs 事件处理器，且每处带环形账兜异常（闸四修复 P2 在案），无越界。
- 事件订阅退订配对完整：Session.DisposePoolAsync 四事件退订、TripleStandbyPool.DisposeAsync 退订、DisposeAsync/Dispose 内核三事件退订（三.5 过）。
- Session 模块阈值常量集中（一.5 落实好）：MaxRaceSilentRebuilds=3、MaxStallSilentRebuilds=2、FailoverThrottleWindow=60s、RaceTimeout=15s、DeathStreakCap=3、ChaseLagSegments=6 等全提命名常量。
- 共享段库/热备水并发锁内进出（三.9 落实好），long 账 Interlocked.Read 防 32 位撕裂，写侧读侧同锁口径（2026-12-03 码审黄项修在案）。
- 无 TODO/HACK/FIXME 残留（一.4 过）；无 Thread.Sleep。
- 命名规范（二）抽查过：PascalCase 类型、_camelCase 私有字段、Async 后缀齐。
- 测试 221 绿（TaoAura.Video.Tests 86 + TaoLive.Tests 135）在案。
- 落盘正确范式在仓：Shim/Session.cs:196 tmp+move 可照抄。

## 统计

红灯 3（红1/红2 为本轮新发现，红3 为机制断点等拍板）；黄灯 6 项；绿灯 8 项。
