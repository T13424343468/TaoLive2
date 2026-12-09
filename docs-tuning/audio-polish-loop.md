# 音质打磨循环轮次账（老板 2026-12-09 22:1x 令「另一路去打磨音质 也是杜比」）

口径：音质单独成线循环打磨，质量标杆=杜比观感程度；与画质第五轮（taolive_engine_round5）并行，两线文件不重叠。
纪律对齐画质线 polish-loop.md：一轮内串行，调完一项落码进引擎才动下一项；每项改动有前后对照证据；硬红线=全测全绿零错零警、不引入爆音/破音/声画不同步、改动只进音频链路相关文件。
停止条件=达到杜比程度判读（参考音源同源对照+量化指标全过）前不出包不升版本号。

## 摸底结论（第 0 轮，2026-12-09 22:1x，实读代码）

**音频链路现状（手机主内核 ExoPlayerKernel.cs）**：
- 解码后通路：ExoPlayer DefaultRenderersFactory 覆写 BuildAudioSink → DefaultAudioSink.Builder → 音频处理器链 = [AudioGateProcessor（音画同出闸：首帧上屏前出等长静音）→ FingerprintAudioProcessor（对帧对音指纹旁路：透传+抽样，不改声音）] → 系统出口。
- **全链没有任何音质加工级**：无响度归一、无动态处理、无声场/虚拟化、无 EQ。现有两个处理器均为"不改声音"的旁路（闸门只做静音/直通，指纹只抽样）。
- 未设置 AudioAttributes（ExoPlayerKernel 无 SetAudioAttributes 调用；备用内核 MediaPlayerKernel 有 Usage=Media/ContentType=Movie，但主路径是 ExoPlayer）。
- 未启用音频卸载/环绕声透传相关配置；解码格式由 Media3 解码器池决定（SetEnableDecoderFallback(true) 已开）。
- 指纹处理器 OnConfigure 仅认 PCM16/PCM Float，透传原格式。

**瓶颈与可打磨项清单（按优先级）**：
1. **AudioAttributes 缺失**（P0，低成本）：主内核未声明 Usage=Media/ContentType=Movie，系统侧可能按默认策略处理（如音效引擎不激活、路由次优）。先补齐声明。
2. **响度一致性（P1）**：直播源响度参差，换台音量跳变；对标杜比需响度归一（LUFS 目标，如 -23 LUFS 或流媒体口径 -16~-14，待参考对照定标）。
3. **动态与削波（P1）**：需实测直播源动态范围与削波情况；对标杜比=动态保留+零削波。
4. **声场/人声清晰度/低频下潜（P2）**：依赖设备能力（空间音频/虚拟化器），需真机能力探针（AuraDeviceProbe 思路复用），沙箱无法判听感，须真机验收。
5. **杜比内容直通（P2）**：源若含 E-AC-3/AC-4，Media3 可解码直通；是否启用环绕透传取决于设备，属装配项非加工项。

**约束记录**：
- 沙箱无声卡，听感判读不可行；量化指标（LUFS/动态/频响/削波）用工具链对 PCM 数据算，真机听感验收呈老板。
- 画质线在班（AuraShaders.cs/AuraHdrModel.cs/AuraQualityPreset.cs 勿动）；本线只动音频相关文件（ExoPlayerKernel.cs/MediaPlayerKernel.cs/AudioFingerprinter.cs 及新增音频处理器文件）。
- 无 origin 勿 push；当轮改动当轮 commit（本地）；不出包。

## 轮次

### 第 0 轮（摸底完成，2026-12-09 22:1x）
- 结论如上：链路=纯透传，无任何音质加工级；P0=补 AudioAttributes，P1=响度归一+动态/削波实测，P2=声场与杜比直通探针。
- 下一步（第 1 轮）：①主内核补 AudioAttributes（Usage=Media/ContentType=Movie，与备用内核口径统一）；②建 PCM 量化工具链（LUFS/动态范围/削波/频响四指标，复用指纹旁路抽样思路），对真实直播源采样出基线账；③基线账出来后定响度目标与首轮参数，落码进引擎。

### 第 1 轮（完成，2026-12-09 22:14）
- AudioAttributes 落码：ExoPlayerKernel 补 Usage=Media/ContentType=Movie（handleAudioFocus=false 直播不抢焦），commit 2def1bf，与备用内核口径统一。
- CCTV-15 取片成功：预置库源直拉 15 秒样本（AAC LC 44.1kHz 双声道 ~96kbps），基线账落档 audio-baseline-cctv15.md——I=-18.0 LUFS、LRA=1.3、TP=-6.39dBTP、零削波。
- 下一步（第 2 轮）：响度归一级（LoudnessProcessor，目标 -16 LUFS、限幅 -1dBTP）落码进处理器链，前后对照证据落档。
