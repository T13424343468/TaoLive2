using TaoAura.Video;
using Xunit;

namespace TaoAura.Video.Tests;

/// <summary>
/// 画质三档预设用例（2026-12-08 老板定稿令：自然/标准/影院，默认标准）。
/// 2026-12-08 逐帧逐像素调教令：每档=完整独立参数组（100 帧真实直播源寻优 + 肉眼对比图定案）。
/// </summary>
public class AuraQualityPresetTests
{
    private static readonly AuraHdrUniforms Base = new(1.2f, 1.15f, 1.1f, 1000f, 0.6f, 0f, 2.2f);

    [Fact]
    public void Standard_IndependentParameterGroup()
    {
        // 标准档独立参数组（第四轮 2026-12-08 19:4x 老板令「肉眼看必须舒适」）：
        // 曝光拉比 0.5、对比缩放 1.2、饱和缩放 1.1、局部半强、gamma 1.9、软肩 0.9
        var u = AuraQualityPresets.Apply(Base, AuraQualityPreset.Standard);
        Assert.Equal(1f + (1.2f - 1f) * 0.5f, u.Exposure);
        Assert.Equal(1f + (1.15f - 1f) * 1.2f, u.Contrast);
        Assert.Equal(1f + (1.1f - 1f) * 1.1f, u.Saturation);
        Assert.Equal(0.3f, u.LocalStrength);               // 0.6×0.5
        Assert.Equal(1.9f, u.Gamma);
        Assert.Equal(0.9f, u.Shoulder);
        Assert.Equal(Base.PeakNits, u.PeakNits);
    }

    [Fact]
    public void Natural_IndependentParameterGroup()
    {
        // 自然档独立参数组（第四轮 2026-12-08 19:4x 老板令「自然应贴近肉眼看到的真实场景」）：
        // 曝光拉比 0.4、对比缩放 1.05、饱和缩放 1.08、局部 0.75、gamma 2.0、软肩 0.9
        var u = AuraQualityPresets.Apply(Base, AuraQualityPreset.Natural);
        Assert.Equal(1f + (1.2f - 1f) * 0.4f, u.Exposure);    // 曝光拉比 0.4（寻优结论维持）
        Assert.Equal(1f + (1.15f - 1f) * 1.05f, u.Contrast);  // 对比缩放 1.05（贴真实少加工）
        Assert.Equal(1f + (1.1f - 1f) * 1.08f, u.Saturation); // 饱和缩放 1.08（贴肉眼不发艳）
        Assert.Equal(0.45f, u.LocalStrength, 3);              // 局部 0.6×0.75
        Assert.Equal(2.0f, u.Gamma);                          // gamma 2.0（寻优结论）
        Assert.Equal(0.9f, u.Shoulder);                       // 软肩 0.9（第三轮寻优结论）
        Assert.Equal(Base.PeakNits, u.PeakNits);              // 峰值不动
    }

    [Fact]
    public void Natural_NearNeutral_StaysPutExceptGammaShoulder()
    {
        var neutral = new AuraHdrUniforms(1f, 1f, 1f, 0f, 0f, 0f, 2.2f);
        var u = AuraQualityPresets.Apply(neutral, AuraQualityPreset.Natural);
        Assert.Equal(1f, u.Exposure);        // 1.0 附近不动（方向不变只收幅度）
        Assert.Equal(1f, u.Contrast);
        Assert.Equal(1f, u.Saturation);
        Assert.Equal(0f, u.LocalStrength);
        Assert.Equal(2.0f, u.Gamma);         // 档位 gamma 独立
        Assert.Equal(0.9f, u.Shoulder);      // 软肩 0.9（第三轮寻优结论）
    }

    [Fact]
    public void Cinema_IndependentParameterGroup()
    {
        // 影院档独立参数组（第四轮 2026-12-08 19:4x 老板令「影院应尽量达到影院那种 3D 的沉浸感」）：
        // 曝光拉比 0.4、对比缩放 1.2（暗部下潜出纵深，247 帧全池验证零违例）、饱和缩放 0.9（色彩体积）、局部满强、gamma 1.9、软肩 0.9
        var u = AuraQualityPresets.Apply(Base, AuraQualityPreset.Cinema);
        Assert.Equal(1f + (1.2f - 1f) * 0.4f, u.Exposure);
        Assert.Equal(1f + (1.15f - 1f) * 1.2f, u.Contrast);
        Assert.Equal(1f + (1.1f - 1f) * 0.9f, u.Saturation);
        Assert.Equal(0.6f, u.LocalStrength);  // 0.6×1.0
        Assert.Equal(1.9f, u.Gamma);
        Assert.Equal(0.9f, u.Shoulder);
        Assert.Equal(Base.PeakNits, u.PeakNits);
    }

    [Fact]
    public void Cinema_GammaFixed()
    {
        var high = new AuraHdrUniforms(1f, 1f, 1f, 0f, 0f, 0f, 2.55f);
        var u = AuraQualityPresets.Apply(high, AuraQualityPreset.Cinema);
        Assert.Equal(1.9f, u.Gamma); // 档位 gamma 定值，不随输入漂
    }

    [Fact]
    public void Source_FullNeutral_KeepsSignalPath()
    {
        // 源质档（2026-12-08 老板令「关，直出音画」）：加工全关——曝光/对比/饱和/局部/gamma/软肩全中性；
        // 只保留信号必要通路（EOTF 标准、显示峰值随模型，HDR 源不糊）。
        var u = AuraQualityPresets.Apply(Base, AuraQualityPreset.Source);
        Assert.Equal(1f, u.Exposure);
        Assert.Equal(1f, u.Contrast);
        Assert.Equal(1f, u.Saturation);
        Assert.Equal(0f, u.LocalStrength);
        Assert.Equal(1f, u.Gamma);
        Assert.Equal(0f, u.Shoulder);
        Assert.Equal(Base.PeakNits, u.PeakNits);   // 显示峰值保留（信号通路）
        Assert.Equal(Base.Standard, u.Standard);   // EOTF 标准保留（信号通路）
    }

    [Fact]
    public void Source_EnhanceAllZero_DirectOut()
    {
        // 源质档画质增强批（2026-12-08 老板令 21 项）：降噪/锐化/去色带/肤色/黑位/色温全 0=直出。
        var e = AuraQualityPresets.EnhanceOf(AuraQualityPreset.Source);
        Assert.Equal(0f, e.Denoise);
        Assert.Equal(0f, e.Spatial);
        Assert.Equal(0f, e.Sharpen);
        Assert.Equal(0f, e.Deband);
        Assert.Equal(0f, e.SkinProt);
        Assert.Equal(0f, e.Black);
        Assert.Equal(0f, e.TempShift);
    }

    [Fact]
    public void ProcessingPresets_EnhanceActive()
    {
        // 加工三档（自然/标准/影院）：锐化/去色带/肤色在班（>0）；空间降噪允许寻优关断（4K 干净源无噪可去，全单项寻优 2026-12-08）；
        // 黑位与色温不越界。
        foreach (var preset in new[] { AuraQualityPreset.Natural, AuraQualityPreset.Standard, AuraQualityPreset.Cinema })
        {
            var e = AuraQualityPresets.EnhanceOf(preset);
            // vc38 定罪轮（老板 2026-12-08 13:0x 令）：时域降噪停用，Denoise 恒 0；其余项仍在班
            Assert.Equal(0f, e.Denoise);
            Assert.True(e.Spatial >= 0f, $"{preset} 空间降噪应非负（寻优可关断）");
            Assert.True(e.Sharpen > 0f, $"{preset} 锐化应在班");
            Assert.True(e.Deband > 0f, $"{preset} 去色带应在班");
            Assert.True(e.SkinProt > 0f && e.SkinProt <= 1f, $"{preset} 肤色保护应 in (0,1]");
            Assert.True(e.Black >= 0f && e.Black < 0.1f, $"{preset} 黑位抬离应温和");
            Assert.True(Math.Abs(e.TempShift) < 0.1f, $"{preset} 色温偏移应温和");
        }
    }

    [Fact]
    public void BitrateScale_NoInput_IsOne()
    {
        // ⑲按源码率自适应力度：未灌入=0=系数 1（档位原值），灌入区间内（4~10M）=系数 1。
        Assert.Equal(1f, AuraQualityPresets.BitrateStrengthScale);
        AuraQualityPresets.SetSourceBitrateMbps(6f);
        Assert.Equal(1f, AuraQualityPresets.BitrateStrengthScale);
        AuraQualityPresets.SetSourceBitrateMbps(0f);   // 0=清账（换源未探得沿防旧账串台）
        Assert.Equal(0f, AuraQualityPresets.SourceBitrateMbps);
        AuraQualityPresets.SetSourceBitrateMbps(-1f);  // 负值忽略
        Assert.Equal(0f, AuraQualityPresets.SourceBitrateMbps);
    }

    [Fact]
    public void BitrateScale_LowBitrate_BoostCapped()
    {
        // ⑲：<4M 低码率源压缩痕迹重，降噪/空间/去色带/肤色 ×1.3 且逐项封顶 1；
        // v25 真机令锐化拆专项：锐化上调勾压缩块边沿=马赛克感放大（真机 1.9M 源实锤），改收敛 ×0.6。
        try
        {
            AuraQualityPresets.SetSourceBitrateMbps(3f);
            Assert.Equal(1.3f, AuraQualityPresets.BitrateStrengthScale);
            Assert.Equal(0.6f, AuraQualityPresets.SharpenStrengthScale);
            var e = AuraQualityPresets.EnhanceScaledOf(AuraQualityPreset.Standard);
            Assert.Equal(0f, e.Denoise);   // vc38 定罪轮：时域降噪停用恒 0（缩放后仍 0）
            Assert.Equal(0f, e.Spatial);   // 全单项寻优 2026-12-08：空间降噪关断（缩放后仍 0）
            Assert.Equal(0.4f * 0.6f, e.Sharpen);
            Assert.Equal(1f, e.Deband);    // 1.2×1.3=1.56 → 逐项封顶 1
            Assert.Equal(0.6f * 1.3f, e.SkinProt);
            Assert.Equal(0.005f, e.Black);   // 第二轮寻优 2026-12-08：黑位 0.005
            Assert.Equal(-0.02f, e.TempShift);
            // 封顶：任意档位任意力度项 ≤1
            foreach (var preset in new[] { AuraQualityPreset.Natural, AuraQualityPreset.Standard, AuraQualityPreset.Cinema })
            {
                var p = AuraQualityPresets.EnhanceScaledOf(preset);
                Assert.True(p.Denoise <= 1f && p.Spatial <= 1f && p.Sharpen <= 1f && p.Deband <= 1f && p.SkinProt <= 1f, $"{preset} 低码率上调后应封顶 ≤1");
            }
        }
        finally { AuraQualityPresets.SetSourceBitrateMbps(0f); }
    }

    [Fact]
    public void BitrateScale_HighBitrate_Ease()
    {
        // ⑲：>10M 高码率源信息足，力度五项 ×0.8 防过度加工；源质档全 0 乘任何系数仍全 0=直出。
        try
        {
            AuraQualityPresets.SetSourceBitrateMbps(20f);
            Assert.Equal(0.8f, AuraQualityPresets.BitrateStrengthScale);
            var e = AuraQualityPresets.EnhanceScaledOf(AuraQualityPreset.Standard);
            Assert.Equal(0f, e.Denoise);   // vc38 定罪轮：时域降噪停用恒 0（缩放后仍 0）
            Assert.Equal(0f, e.Spatial);   // 全单项寻优 2026-12-08：空间降噪关断（缩放后仍 0）
            Assert.Equal(0.4f * 0.8f, e.Sharpen);
            Assert.Equal(1.2f * 0.8f, e.Deband);
            Assert.Equal(0.6f * 0.8f, e.SkinProt);
            var src = AuraQualityPresets.EnhanceScaledOf(AuraQualityPreset.Source);
            Assert.Equal(0f, src.Denoise);
            Assert.Equal(0f, src.Spatial);
            Assert.Equal(0f, src.Sharpen);
        }
        finally { AuraQualityPresets.SetSourceBitrateMbps(0f); }
    }

    [Fact]
    public void ScreenBrightness_NoInput_IsNoOp()
    {
        // 2026-12-09 老板令「自适应屏幕亮度」：未灌入=0=不联动，系数恒 1（档位原值零差异）。
        Assert.Equal(0f, AuraQualityPresets.ScreenBrightness);
        Assert.Equal(1f, AuraQualityPresets.BrightnessContrastScale);
        Assert.Equal(1f, AuraQualityPresets.BrightnessExposureScale);
    }

    [Fact]
    public void ScreenBrightness_SetClampsAndIgnoresNegative()
    {
        // 灌入口径：负值忽略；>1 钳到 1；0=清账。
        try
        {
            AuraQualityPresets.SetScreenBrightness(-0.5f);
            Assert.Equal(0f, AuraQualityPresets.ScreenBrightness);   // 负值忽略
            AuraQualityPresets.SetScreenBrightness(1.5f);
            Assert.Equal(1f, AuraQualityPresets.ScreenBrightness);   // 钳到 1
            AuraQualityPresets.SetScreenBrightness(0f);
            Assert.Equal(0f, AuraQualityPresets.ScreenBrightness);   // 0=清账
        }
        finally { AuraQualityPresets.SetScreenBrightness(0f); }
    }

    [Fact]
    public void ScreenBrightness_NormalBrightness_NoAdaptation()
    {
        // 亮度 ≥0.5：不干预，系数恒 1。
        try
        {
            AuraQualityPresets.SetScreenBrightness(0.5f);
            Assert.Equal(1f, AuraQualityPresets.BrightnessContrastScale);
            Assert.Equal(1f, AuraQualityPresets.BrightnessExposureScale);
            AuraQualityPresets.SetScreenBrightness(1f);
            Assert.Equal(1f, AuraQualityPresets.BrightnessContrastScale);
            Assert.Equal(1f, AuraQualityPresets.BrightnessExposureScale);
        }
        finally { AuraQualityPresets.SetScreenBrightness(0f); }
    }

    [Fact]
    public void ScreenBrightness_LowBrightness_ProtectsShadows()
    {
        // 2026-12-09 老板令「设备最低亮度画面观感也必须保证」：0.5→0.05 线性——
        // 对比力度 ×(1→0.7) 收敛（暗部不被压死）、曝光纠偏拉比 ×(1→1.3) 增强（画面提起来）。
        try
        {
            AuraQualityPresets.SetScreenBrightness(0.05f);
            Assert.Equal(0.7f, AuraQualityPresets.BrightnessContrastScale);
            Assert.Equal(1.3f, AuraQualityPresets.BrightnessExposureScale);
            AuraQualityPresets.SetScreenBrightness(0.275f);           // 区间中点≈一半力度
            Assert.Equal(0.85f, AuraQualityPresets.BrightnessContrastScale, 2);
            Assert.Equal(1.15f, AuraQualityPresets.BrightnessExposureScale, 2);
        }
        finally { AuraQualityPresets.SetScreenBrightness(0f); }
    }

    [Fact]
    public void ScreenBrightness_Apply_LowBrightnessAdaptsUniforms()
    {
        // Apply 折算：低亮度下曝光纠偏拉比增强、对比力度收敛；亮度正常与未灌入=零差异；Source 档直出不联动。
        var u = new AuraHdrUniforms(Exposure: 1.2f, Contrast: 1.3f, Saturation: 1f, PeakNits: 0f, LocalStrength: 0f, Standard: 1f, Gamma: 2f);
        try
        {
            // 未灌入：档位原值
            var baseU = AuraQualityPresets.Apply(u, AuraQualityPreset.Cinema);
            // 最低亮度：曝光偏差放大 ×1.3、对比偏差收敛 ×0.7
            AuraQualityPresets.SetScreenBrightness(0.05f);
            var lowU = AuraQualityPresets.Apply(u, AuraQualityPreset.Cinema);
            Assert.Equal(1f + (1.2f - 1f) * 0.4f * 1.3f, lowU.Exposure, 3);
            Assert.Equal(1f + (1.3f - 1f) * 1.2f * 0.7f, lowU.Contrast, 3);
            Assert.True(lowU.Exposure > baseU.Exposure, "低亮度曝光纠偏应增强");
            Assert.True(lowU.Contrast < baseU.Contrast, "低亮度对比力度应收敛");
            // Source 档直出：亮度联动不进直出口
            var src = AuraQualityPresets.Apply(u, AuraQualityPreset.Source);
            Assert.Equal(1f, src.Exposure);
            Assert.Equal(1f, src.Contrast);
            // 恢复正常亮度：与未灌入零差异
            AuraQualityPresets.SetScreenBrightness(0.8f);
            var norm = AuraQualityPresets.Apply(u, AuraQualityPreset.Cinema);
            Assert.Equal(baseU.Exposure, norm.Exposure, 5);
            Assert.Equal(baseU.Contrast, norm.Contrast, 5);
        }
        finally { AuraQualityPresets.SetScreenBrightness(0f); }
    }
}
