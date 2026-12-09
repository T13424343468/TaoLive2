using System;

namespace TaoAura.Video;

/// <summary>
/// 画质档位（2026-12-08 老板定稿令：自然/标准/影院，无自定义旋钮、无功能开关，默认标准；
/// 同日增补令：再加一档「源画质」=原样直出，不做任何画质加工）。
/// 2026-12-08 逐帧逐像素调教令：每档=完整独立参数组（100 帧真实直播源逐像素寻优 + 肉眼对比图定案），
/// 不再是「标准档打折扣」——各档有自己的曝光目标/钳制、对比/饱和/局部缩放、gamma 与高光软肩。
/// </summary>
public enum AuraQualityPreset
{
    /// <summary>自然：贴原片——漂移重罚调出（漂移均值 -0.7%，高光比原片还少打满），局部映射关。</summary>
    Natural,
    /// <summary>标准：现值不动（默认档，映射产出原样直出）。</summary>
    Standard,
    /// <summary>影院：定向压暗 + 高对比——暗室观影取向（参数组待影院档寻优结论落地后刷新）。</summary>
    Cinema,
    /// <summary>源画质：原样直出（2026-12-08 老板增补令）——曝光/对比/饱和/局部/gamma/软肩全中性，
    /// 只保留信号必要通路（EOTF 标准与显示峰值随映射模型，HDR 源不糊）；统计照跑，加工全关。</summary>
    Source,
}

/// <summary>档位预设应用器（纯计算、无安卓依赖、可全测）：标准档零变化，不调=零差异。</summary>
public static class AuraQualityPresets
{
    /// <summary>每档独立缩放参数组（2026-12-08 逐帧寻优结论，tuned_*.json 同源）：
    /// 曝光增益拉比 / 对比缩放 / 饱和缩放 / 局部缩放 / 输出 gamma / 逐通道高光软肩拐点（0=关）；
    /// 画质增强批（2026-12-08 老板令 21 项）：时域降噪 / 空间降噪兜底 / 细节锐化 / 去色带 / 肤色保护 / 黑位抬离 / 色温偏移（源质档全 0=直出）。</summary>
    private readonly record struct PresetScales(
        float ExpPull, float ContrastScale, float SatScale, float LocalScale, float Gamma, float Shoulder,
        float Denoise, float Spatial, float Sharpen, float Deband, float SkinProt, float Black, float TempShift);

    private static readonly System.Collections.Generic.Dictionary<AuraQualityPreset, PresetScales> Scales = new()
    {
        // 自然档（第四轮 2026-12-08 19:4x 老板令「自然应贴近肉眼看到的真实场景」+「不能失真、肉眼看必须舒适」）：
        // 真实感=少加工：对比缩放 1.1→1.05、饱和缩放 1.15→1.08（贴肉眼不发艳）、锐化 0.45→0.35（少勾边）、
        // 色温 -0.02→-0.01（更中性）；曝光拉比/局部/gamma/软肩维持第三轮寻优值；
        // 增强：空间降噪关（搜参定 0）、去色带 1.2、肤色 0.6、黑位 0.005；
        // 验证口径：压碎 max ≤2%、裁剪 0%（黑保形软对比渲染链）
        // 远景清晰度（2026-12-09 老板令「远景清晰度有问题、画面不够清晰干净」）：锐化 0.35→0.45（细节增益 1.27→1.34）
        [AuraQualityPreset.Natural] = new(0.4f, 1.05f, 1.08f, 0.75f, 2.0f, 0.9f, 0f, 0f, 0.45f, 1.2f, 0.6f, 0.005f, -0.01f),
        // 标准档（第四轮同令「肉眼看必须舒适」）：对比缩放 1.3→1.2（收重对比防硬）、饱和缩放 1.15→1.1、锐化 0.45→0.4；
        // 其余维持第三轮寻优值；远景清晰度同令：锐化 0.4→0.5（细节增益 1.33→1.40）
        [AuraQualityPreset.Standard] = new(0.5f, 1.2f, 1.1f, 0.5f, 1.9f, 0.9f, 0f, 0f, 0.5f, 1.2f, 0.6f, 0.005f, -0.02f),
        // 影院档（第四轮老板令「影院应尽量达到影院那种 3D 的沉浸感」+「不能失真」）：
        // 3D 沉浸感=暗部下潜层次+色彩体积+局部纵深：对比缩放 1.1→1.2（暗部下潜出纵深，247 帧全池验证零违例）、
        // 饱和缩放 0.4→0.9（色彩体积回来，肤色有 SkinProt 0.5 保护不失真）、锐化 0.3→0.35、
        // 黑位 0.01→0.005（黑得下去才有沉浸感，抬黑发雾）；局部满强 1.0、gamma 1.9（压暗中低调=暗室取向）维持；
        // 远景清晰度同令：锐化 0.35→0.45
        [AuraQualityPreset.Cinema] = new(0.4f, 1.2f, 0.9f, 1.0f, 1.9f, 0.9f, 0f, 0.2f, 0.45f, 1.2f, 0.5f, 0.005f, -0.02f),
    };

    /// <summary>画质增强批参数（2026-12-08 老板令 21 项）：每档独立降噪/锐化/去色带/肤色/黑位/色温组；
    /// 源质档全 0=直出（加工全关口径）。打磨循环班可继续逐帧寻优调数值，结构不动。</summary>
    public readonly record struct EnhanceParams(
        float Denoise, float Spatial, float Sharpen, float Deband, float SkinProt, float Black, float TempShift);

    /// <summary>取档位的画质增强参数组（2026-12-08 老板令 21 项）：源质档全 0=直出，加工三档按 Scales 数值。</summary>
    public static EnhanceParams EnhanceOf(AuraQualityPreset preset)
    {
        if (preset == AuraQualityPreset.Source) return new(0f, 0f, 0f, 0f, 0f, 0f, 0f);
        var p = Scales[preset];
        // 老板 2026-12-08 13:0x 令「还原 注释下一个」：插帧已排除（vc37 真机实锤马赛克仍在），
        // 时域降噪=嫌疑第 2 位单变量定罪轮（vc38）——Denoise 恒 0：时域混块整链停（历史帧不挂不混），
        // 空间降噪/锐化/去色带/肤色/黑位/色温照走；复测后要恢复只改这一处。
        return new(0f, p.Spatial, p.Sharpen, p.Deband, p.SkinProt, p.Black, p.TempShift);
    }

    /// <summary>源码率（Mbps，⑲按源码率自适应力度，2026-12-08 老板令 21 项）：宿主从播放器码率元数据灌入；
    /// 未灌入=0=力度不缩放（保持档位原值）。逻辑本体在纯逻辑文件（引擎文件只在安卓目标编译，全测走本口）。</summary>
    public static float SourceBitrateMbps { get; private set; }

    /// <summary>宿主灌源码率（Mbps，⑲）：低码率源压缩痕迹重、增强力度上调；高码率源信息足、力度下调防过度加工。
    /// 0=清账（换源未探得沿防旧账串台，马赛克第一刀接线 2026-12-08）；负值忽略。</summary>
    public static void SetSourceBitrateMbps(float mbps)
    {
        if (mbps < 0f) return;
        SourceBitrateMbps = mbps;
    }

    /// <summary>码率自适应力度系数（⑲）：&lt;4M ×1.3（逐项封顶 1）、&gt;10M ×0.8、区间内与未灌入=1.0。
    /// 纯计算口，测试可直接断言。</summary>
    public static float BitrateStrengthScale =>
        SourceBitrateMbps <= 0f ? 1f :
        SourceBitrateMbps < 4f ? 1.3f :
        SourceBitrateMbps > 10f ? 0.8f : 1f;

    /// <summary>锐化专项码率系数（v25 真机令 2026-12-08「很强的马赛克感」）：低码率源压缩块是源生的，
    /// 锐化上调只会把块边沿勾得更黑更亮=马赛克感放大（真机 1.9M 源块效应重实锤）。低码率锐化改收敛 ×0.6，
    /// 压块靠降噪上调；高码率信息足仍 ×0.8 防过度加工；区间内与未灌入=1.0。纯计算口，测试可直接断言。</summary>
    public static float SharpenStrengthScale =>
        SourceBitrateMbps <= 0f ? 1f :
        SourceBitrateMbps < 4f ? 0.6f :
        SourceBitrateMbps > 10f ? 0.8f : 1f;

    /// <summary>设备屏幕亮度（0–1 归一，2026-12-09 老板令「联动设备亮度：设备最低亮度画面观感也必须保证，
    /// 应该自适应屏幕亮度」）：宿主从窗口覆写→系统亮度→兜底链灌入，手势调亮与系统亮度变化沿都跟；
    /// 0=未灌入=不联动（保持档位原值）。逻辑本体在纯逻辑文件（引擎文件只在安卓目标编译，全测走本口）。</summary>
    public static float ScreenBrightness { get; private set; }

    /// <summary>宿主灌屏幕亮度（0–1，2026-12-09 老板令）：负值忽略；&gt;1 钳到 1。0=清账（未灌入口防旧账串台）。</summary>
    public static void SetScreenBrightness(float brightness)
    {
        if (brightness < 0f) return;
        ScreenBrightness = Math.Clamp(brightness, 0f, 1f);
    }

    /// <summary>低亮度归一量（内部）：亮度 ≥0.5 或未灌入=0（不干预）；0.5→0.05 线性升到 1。</summary>
    private static float LowBrightnessAmount =>
        ScreenBrightness <= 0f || ScreenBrightness >= 0.5f
            ? 0f
            : (0.5f - ScreenBrightness) / 0.45f;

    /// <summary>低亮度对比收敛系数（2026-12-09 老板令「最低亮度观感也必须保证」）：屏幕越暗，人眼暗部
    /// 分辨率越差、对比加工越容易把暗细节压没——对比力度 ×(1→0.7) 线性收敛，暗部保形不压死；
    /// 亮度正常（≥0.5）与未灌入=1.0 不干预。纯计算口，测试可直接断言。</summary>
    public static float BrightnessContrastScale => 1f - 0.3f * LowBrightnessAmount;

    /// <summary>低亮度曝光增强系数（同令）：屏幕暗了整幅画面跟着暗，引擎按目标曝光的纠偏拉比
    /// ×(1→1.3) 线性增强，暗场提起来、亮场略收，最低亮度下画面依然看得清；亮度正常与未灌入=1.0。
    /// 纯计算口，测试可直接断言。</summary>
    public static float BrightnessExposureScale => 1f + 0.3f * LowBrightnessAmount;

    /// <summary>取档位增强参数并按源码率缩放力度（⑲按源码率自适应力度，2026-12-08 老板令 21 项；
    /// v25 真机令锐化拆专项）：降噪/空间/去色带/肤色四项乘码率系数——&lt;4M ×1.3、&gt;10M ×0.8、区间内与未灌入=原值；
    /// 锐化乘专项系数（低码率 ×0.6 收敛防勾块）。逐项封顶 1；黑位/色温为校准偏移量不缩放。源质档全 0 乘任何系数仍全 0=直出。</summary>
    public static EnhanceParams EnhanceScaledOf(AuraQualityPreset preset)
    {
        var ep = EnhanceOf(preset);
        float s = BitrateStrengthScale;
        float ss = SharpenStrengthScale;
        if (s == 1f && ss == 1f) return ep;
        return new(
            Math.Min(1f, ep.Denoise * s),
            Math.Min(1f, ep.Spatial * s),
            Math.Min(1f, ep.Sharpen * ss),
            Math.Min(1f, ep.Deband * s),
            Math.Min(1f, ep.SkinProt * s),
            ep.Black, ep.TempShift);
    }

    /// <summary>把档位预设套到一帧映射产出上。Standard 原样返回（逐字段相等，老板令「标准=现值不动」）；
    /// Source 档（源画质）加工全关：曝光/对比/饱和/局部/gamma/软肩全中性，只保留 EOTF 标准与显示峰值（信号必要通路）。
    /// 屏幕亮度自适应（2026-12-09 老板令）：低亮度下对比力度收敛、曝光纠偏拉比增强（暗部保形、画面提起），
    /// 亮度正常与未灌入系数恒 1=零差异；Source 档直出不联动。</summary>
    public static AuraHdrUniforms Apply(AuraHdrUniforms u, AuraQualityPreset preset)
    {
        if (preset == AuraQualityPreset.Source)
        {
            return u with
            {
                Exposure = 1f,
                Contrast = 1f,
                Saturation = 1f,
                LocalStrength = 0f,
                Gamma = 1f,
                Shoulder = 0f,
            };
        }
        var p = Scales[preset];
        float bc = BrightnessContrastScale;
        float be = BrightnessExposureScale;
        return u with
        {
            Exposure = 1f + (u.Exposure - 1f) * p.ExpPull * be,
            Contrast = 1f + (u.Contrast - 1f) * p.ContrastScale * bc,
            Saturation = 1f + (u.Saturation - 1f) * p.SatScale,
            LocalStrength = u.LocalStrength * p.LocalScale,
            Gamma = p.Gamma,
            Shoulder = p.Shoulder,
        };
    }
}
