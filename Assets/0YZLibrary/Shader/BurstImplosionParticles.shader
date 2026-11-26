Shader "Custom/URP/BurstImplosionParticles"
{
    Properties
    {
        [Header(Implosion Flow)]
        [ToggleUI] _AutoPlay ("自动循环流动(编辑模式实时可见)", Float) = 1
        _Progress            ("手动汇入进度(关闭自动循环时生效)", Range(0.0, 2.0)) = 0.0
        _FlowSpeed           ("汇入流动速度", Range(0.1, 3.0)) = 0.68

        [Space(10)]
        [Header(3D Perspective And Spiral Trajectory)]
        _SpawnRadius   ("外圈出生半径", Range(1.5, 18.0)) = 6.2
        _SwirlAngle    ("逆时针螺旋扭转角(度, 正=逆时针汇入)", Range(-360.0, 360.0)) = 128.0
        _RadialPower   ("向心加速曲线(越大越往爆心急吸)", Range(0.6, 3.0)) = 1.45
        _DepthSpread   ("3D前景透视景深(越大近大远小越强)", Range(0.0, 12.0)) = 4.6
        _DepthPower    ("景深收拢曲线", Range(0.5, 3.0)) = 1.25
        _CoreRadius    ("爆心消失半径", Range(0.0, 0.5)) = 0.05

        [Space(10)]
        [Header(Particle Size And Velocity Stretch)]
        _ParticleSize  ("粒子基础大小", Range(0.01, 0.35)) = 0.085
        _StretchScale  ("沿轨迹运动拖尾拉伸", Range(0.0, 40.0)) = 14.0
        _CoreSharpness ("粒子锐利度(越高越像星铁脆光点)", Range(0.5, 4.0)) = 1.8

        [Space(10)]
        [Header(HDR Colors Outer Crimson To Inner Pink)]
        [HDR] _OuterColor  ("外圈深绯红/洋红粒子色", Color) = (2.4, 0.16, 0.38, 1)
        [HDR] _MidColor    ("中段亮粉紫粒子色", Color) = (2.6, 0.62, 1.55, 1)
        [HDR] _InnerColor  ("爆心近处亮白粉粒子色", Color) = (3.4, 1.95, 2.75, 1)
        _GlobalIntensity   ("整体亮度倍率", Range(0.1, 3.0)) = 1.15
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+1"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "DisableBatching" = "True"
        }

        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "BurstImplosionParticles"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;  // xy: [-0.5, 0.5] 单粒子面片顶点
                float2 uv         : TEXCOORD0; // [0, 1] 粒子 UV
                float4 seed       : TEXCOORD1; // x: 相位, y: 初始角度[0,1], z: 半径随机, w: 景深/大小/色彩个性
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 localUV     : TEXCOORD0; // [-1, 1] 粒子中心坐标系
                half3  color       : COLOR;     // 预计算 HDR 颜色 + 生命周期淡入淡出
            };

            CBUFFER_START(UnityPerMaterial)
                float _AutoPlay;
                float _Progress;
                float _FlowSpeed;

                float _SpawnRadius;
                float _SwirlAngle;
                float _RadialPower;
                float _DepthSpread;
                float _DepthPower;
                float _CoreRadius;

                float _ParticleSize;
                float _StretchScale;
                float _CoreSharpness;

                half4 _OuterColor;
                half4 _MidColor;
                half4 _InnerColor;
                float _GlobalIntensity;
            CBUFFER_END

            // 计算粒子在 View Space 下相对爆发点的 3D 逆时针螺旋汇入偏移
            float3 EvalSpiralOffsetVS(float age, float4 seed, float spawnRad, float swirlRad, float maxSafeZ)
            {
                float remain = max(1.0 - age, 0.0001);

                // 外圈出生 -> 加速收拢进爆发中心
                float r = _CoreRadius + spawnRad * lerp(0.55, 1.40, seed.z) * pow(remain, _RadialPower);

                // 逆时针大弧线轨迹（右->上->左，左下->右下->右，贴合参考图绿线走势）
                float theta = seed.y * 6.2831853 + swirlRad * pow(max(age, 0.0001), 0.85);
                float s, c;
                sincos(theta, s, c);

                // 3D 透视景深：外圈粒子更靠近相机(+Z)，向内汇入时潜入爆发点深度(0)，透视投影天然近大远小
                float zFront = min(_DepthSpread * lerp(0.15, 1.0, seed.w) * pow(remain, _DepthPower), maxSafeZ);

                return float3(c * r, s * r, zFront);
            }

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.localUV = i.uv * 2.0 - 1.0;

                float4 seed = i.seed;
                float  randA = frac(seed.w * 3.173 + seed.z * 1.917);
                float  randB = frac(seed.w * 7.319 + seed.x * 2.411);

                // 1. 每颗粒子独立的循环生命周期 age ∈ [0, 1]（0=外圈前景, 1=吸入爆心）
                float speedMul = lerp(0.72, 1.38, randA);
                float baseTime = (_AutoPlay > 0.5) ? _Time.y : _Progress;
                float age      = frac(baseTime * _FlowSpeed * speedMul + seed.x);

                // 2. 获取爆发点 View Space 中心与安全前景深度上限（防穿近裁剪面）
                float4x4 objToWorld = GetObjectToWorldMatrix();
                float    objScale   = length(objToWorld._m00_m10_m20);
                float3   centerVS   = TransformWorldToView(objToWorld._m03_m13_m23);
                float    distToCam  = max(-centerVS.z, 0.5);
                float    maxSafeZ   = max(distToCam * 0.72, 0.0);

                float spawnRad = _SpawnRadius * objScale;
                float swirlRad = radians(_SwirlAngle);

                // 3. 3D 轨迹采样 + 真实透视投影屏幕切线速度（把 Z 景深潜入产生的透视收束一并计入拉伸方向！）
                float3 pos0  = EvalSpiralOffsetVS(age, seed, spawnRad, swirlRad, maxSafeZ);
                float3 pos1  = EvalSpiralOffsetVS(min(age + 0.012, 0.999), seed, spawnRad, swirlRad, maxSafeZ);
                float3 vs0   = centerVS + pos0;
                float3 vs1   = centerVS + pos1;
                float  z0    = max(-vs0.z, 0.1);
                float  z1    = max(-vs1.z, 0.1);
                float2 vel2D = (vs1.xy * rcp(z1) - vs0.xy * rcp(z0)) * z0;

                float  velLen = length(vel2D);
                float2 fwd2D  = (velLen > 1e-5) ? (vel2D * rcp(velLen)) : float2(1.0, 0.0);
                float2 side2D = float2(-fwd2D.y, fwd2D.x);

                // 4. 尺寸与运动拖尾拉伸（外圈近处速度大、拖尾长；越靠近爆心越收短变脆）
                float fadeIn   = smoothstep(0.0, 0.14, age);
                float fadeOut  = 1.0 - smoothstep(0.84, 1.0, age);
                float sizeLife = fadeIn * lerp(1.0, 0.35, age * age);
                float baseSize = _ParticleSize * objScale * lerp(0.45, 1.45, randB) * sizeLife;

                // 近前景粒子拉伸更强，模拟强透视高速掠过感
                float stretch  = 1.0 + velLen * _StretchScale * lerp(0.55, 1.55, seed.w);
                float2 quadOff = fwd2D  * (i.positionOS.x * baseSize * stretch)
                               + side2D * (i.positionOS.y * baseSize);

                float3 finalPosVS = centerVS + pos0 + float3(quadOff, 0.0);
                o.positionHCS     = mul(UNITY_MATRIX_P, float4(finalPosVS, 1.0));

                // 5. 颜色随汇入进度演进：外圈深绯红/洋红 -> 中段亮粉紫 -> 爆心亮白粉
                half  cT1     = (half)smoothstep(0.05, 0.62, age);
                half  cT2     = (half)smoothstep(0.55, 0.96, age);
                half3 baseCol = lerp(_OuterColor.rgb, _MidColor.rgb, cT1);
                baseCol       = lerp(baseCol, _InnerColor.rgb, cT2);

                // 少量高亮白粉火花点缀（还原参考图里零星白亮颗粒与深红火星层次）
                half sparkBoost = (half)lerp(0.65, 1.45, randB * randB);
                half alphaLife  = (half)(fadeIn * fadeOut * _GlobalIntensity) * sparkBoost;
                o.color         = baseCol * i.color.rgb * (i.color.a * alphaLife);

                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // 简洁锐利的高速火星/星屑形状：前端略亮、后端轻柔拖尾
                float2 uv = i.localUV;
                float  r2 = dot(uv, uv);
                clip(1.0 - r2);

                half shape = pow(max(1.0h - (half)r2, 0.0001h), (half)_CoreSharpness);
                // 头部(uv.x > 0)更亮更脆，尾部(uv.x < 0)柔化渐隐
                half headBias = saturate(0.78h + (half)uv.x * 0.35h);

                half3 finalRGB = i.color * (shape * headBias);
                return half4(finalRGB, 1.0h);
            }
            ENDHLSL
        }
    }
}
