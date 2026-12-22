Shader "0YZLibrary/Stage3RisingParticles"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+25" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _ParticleTime, _Progress, _VisibleRatio, _RockRatio;
                float _WindMode;
                float4 _TravelPhase;     // x=碎石积分行程, y=星点积分行程, z>0.5 启用积分行程, w=上升加速曲线幂次
                float4 _VariationParams; // x=碎石随机大小, y=星点随机大小, z=随机速度幅度, w=随机升程差异
                float4 _TravelSplit;
                float4 _WindShape, _WindFlow; // 出生半径与终点散开范围，扇角、加速幂、终点深度、淡入
                float4 _Stage4Transition; // 第四镜显示比例、石块比例、外观进度、两镜共用粒子比例
                float4 _DepthRange, _SpreadAndHeight, _MotionParams;
                float4 _RockParams, _StarParams, _StarExtra;
                half4 _RockShadowColor, _RockLitColor, _RockRimColor;
                half4 _StarCoreColor, _StarOuterColor, _SparkColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 seed : TEXCOORD1;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half2 uv : TEXCOORD0;
                nointerpolation half4 data : TEXCOORD1; // 形态、强度、角相位、深度
                nointerpolation half2 up : TEXCOORD2;
            };

            float SpeedVariation(float amplitude, float seed)
            {
                return lerp(max(0.15, 1.0 - amplitude * 0.86), 1.0 + amplitude * 1.15, seed);
            }

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                float4 s = v.seed;
                float blend = _Stage4Transition.z;
                float visibility = lerp(s.x < _VisibleRatio ? 1.0 : 0.0, s.x < _Stage4Transition.x ? 1.0 : 0.0, blend);
                if (visibility <= 0) return o;
                bool rock = s.w < _RockRatio;
                bool nextRock = s.w < _Stage4Transition.y;
                if (blend > 0 && rock != nextRock)
                {
                    // 只在粒子不可见时切换轨迹，避免换型时速度和位置突跳。
                    float change = 0.3 + s.z * 0.4;
                    visibility *= smoothstep(0.04, 0.24, abs(blend - change));
                    if (blend >= change) rock = nextRock;
                }
                // s.x 同时是显示排序和初始相位，共用与额外粒子各自铺满一个周期，避免低密度镜头只剩低空粒子。
                float sharedRatio = _Stage4Transition.w;
                if (sharedRatio > 0 && sharedRatio < 1)
                    s.x = s.x < sharedRatio ? s.x / sharedRatio : (s.x - sharedRatio) / (1.0 - sharedRatio);
                float4 rnd = frac(s.yzyz * float4(19.13, 31.71, 8.75, 43.91) + s.wzyx * 5.73);
                float phase = s.z * TWO_PI;
                float speed = rock ? _MotionParams.x : _MotionParams.y;
                float travel = _TravelPhase.z > 0.5 ? (rock ? _TravelPhase.x : _TravelPhase.y) : _ParticleTime * speed;
                float phaseTravel = travel * SpeedVariation(max(0.0, _VariationParams.z), rnd.x);
                if (_TravelPhase.z > 0.5 && _TravelSplit.z != _TravelSplit.w)
                {
                    // 仅改变后续速度，避免用新随机倍率重算已走过的行程。
                    float travel4 = rock ? _TravelSplit.x : _TravelSplit.y;
                    phaseTravel = (travel - travel4) * SpeedVariation(_TravelSplit.z, rnd.x) + travel4 * SpeedVariation(_TravelSplit.w, rnd.x);
                }
                float life = frac(phaseTravel + s.x);
                // 起飞层保留原有逐粒子尺寸种子，另取升程随机数，避免近镜大颗粒重新洗牌。
                float independentRnd = frac(rnd.w * 5.13 + rnd.z * 2.71);
                float sizeRnd = _WindMode > 0.5 ? independentRnd : rnd.w;
                float sRand = rock ? max(0.0, _VariationParams.x) : max(0.0, _VariationParams.y);
                float sizeFactor = lerp(max(0.12, 1.0 - sRand * 0.95), 1.0 + sRand * 1.15, sizeRnd * sizeRnd);
                if (_WindMode <= 0.5 && rock) sizeFactor = lerp(max(0.12, 1.0 - sRand), 1.0 + sRand, sizeRnd * sizeRnd); // 默认恢复原碎石 0.35～1.65 倍
                float z01 = pow(rnd.y, rock ? 1.35 : 0.95);
                float2 depths = rock ? _DepthRange.xy : _DepthRange.zw;
                if (_WindMode > 0.5)
                {
                    float accel = max(0.5, _WindFlow.y);
                    float sCurve = pow(max(life, 1e-4), accel);
                    float ds = accel * pow(max(life, 1e-3), accel - 1.0);

                    float angle = 1.5707963 - (s.y - 0.5) * _WindFlow.x;
                    float ca, sa;
                    sincos(angle, sa, ca);

                    float zStart = lerp(depths.x, depths.y, pow(rnd.y, 0.9));
                    float zEnd = _WindFlow.z;
                    float rStart = lerp(_WindShape.x, _WindShape.y, rnd.w);
                    float spreadRand = lerp(0.52, 1.38, rnd.z);
                    float rxEnd = max(1.0, _WindShape.z) * spreadRand;
                    float ryEnd = max(1.0, _WindShape.w) * spreadRand;
                    float rxStart = rStart;
                    float ryStart = rStart * (_WindShape.w / max(1.0, _WindShape.z));

                    float freq = TWO_PI * lerp(0.8, 1.8, rnd.z);
                    float turb = _MotionParams.w * (rock ? 0.55 : 1.0);
                    float sn, cs;
                    sincos(freq * life + phase, sn, cs);
                    float turbEnv = life * (1.0 - 0.35 * life);
                    float dTurbEnv = 1.0 - 0.70 * life;
                    float turbVal = turb * sn * turbEnv;
                    float dTurbVal = turb * (cs * freq * turbEnv + sn * dTurbEnv);
                    float tx = -sa, ty = ca;

                    float rx = lerp(rxStart, rxEnd, sCurve);
                    float ry = lerp(ryStart, ryEnd, sCurve);
                    float x = ca * rx + tx * turbVal;
                    float y = sa * ry + ty * turbVal;
                    float z = lerp(zStart, zEnd, sCurve);

                    float dx = ca * (rxEnd - rxStart) * ds + tx * dTurbVal;
                    float dy = sa * (ryEnd - ryStart) * ds + ty * dTurbVal;
                    float dz = (zEnd - zStart) * ds;

                    float3 pos = mul(UNITY_MATRIX_MV, float4(x, y, z, 1)).xyz;
                    float depth = -pos.z;
                    if (depth <= _ProjectionParams.y) return o;

                    float fade = visibility * _WindFlow.w
                        * smoothstep(0.0, 0.14, life) * (1.0 - smoothstep(0.78, 1.0, life))
                        * smoothstep(0.0, 0.08, _Progress);
                    float nearMin = max(0.001, _StarExtra.w);
                    fade *= smoothstep(nearMin * 0.28, nearMin, depth);

                    float choice = frac(s.z * 23.17 + s.y * 11.35);
                    float kind = rock ? 0 : choice < _StarParams.y ? 1 : choice < _StarParams.y + _StarParams.z ? 2 : 3;
                    // 柔和距离尺寸补偿：远处风口可见、冲到镜前不至于巨型糊屏
                    float distScale = lerp(1.0, clamp(depth / 32.0, 0.35, 2.2), 0.45);
                    float size = (rock ? _RockParams.x : _StarParams.x) * sizeFactor * distScale;

                    float angleSpin = rock ? phase + _ParticleTime * (rnd.x < 0.5 ? -1 : 1) * _RockParams.y : (rnd.z - 0.5) * 0.48;
                    sincos(angleSpin, sn, cs);
                    float2 axis = float2(cs, sn);
                    float2 extent = float2(1, rock ? lerp(0.62, 1.48, rnd.y) : 1);
                    if (kind == 2) extent.y = lerp(1.35, 2.15, rnd.x);
                    if (kind == 3)
                    {
                        // 完整三维速度投影到屏幕空间，让流火星严格顺着吹向屏幕的径向风流拉丝，亮头朝向飞行方向
                        float3 velocity = mul((float3x3)UNITY_MATRIX_MV, float3(dx, dy, dz));
                        float2 dir = velocity.xy * depth + pos.xy * velocity.z;
                        axis = dot(dir, dir) > 1e-6 ? normalize(dir) : float2(0, 1);
                        extent = float2(_StarExtra.x * lerp(0.65, 1.55, life), 0.36);
                    }
                    float2 side = float2(-axis.y, axis.x);
                    float2 local = v.positionOS.xy * extent * size;
                    pos.xy += axis * local.x + side * local.y;
                    if (!rock) fade *= _StarExtra.y * (1 + _StarParams.w * sin(_ParticleTime * (8 + rnd.y * 14) + phase));
                    o.positionCS = mul(UNITY_MATRIX_P, float4(pos, 1));
                    o.uv = v.positionOS.xy * 2;
                    o.up = half2(axis.y, side.y);
                    o.data = half4(kind, fade, phase, depth);
                    return o;
                }

                float2 span = rock ? _SpreadAndHeight.xy : _SpreadAndHeight.zw;
                float nx = s.y * 2 - 1;
                if (rock) nx = sign(nx) * pow(abs(nx), 1.25);
                float freq = TWO_PI * lerp(0.7, 1.5, rnd.z);
                float sway = _MotionParams.w * (rock ? 0.35 : 1);
                float sn, cs;
                sincos(freq * life + phase, sn, cs);
                float swayDerivative = sn + freq * life * cs;
                float hRand = max(0.0, _VariationParams.w);
                float height = span.y * lerp(max(0.15, 1.0 - hRand * 1.05), 1.0 + hRand * 0.95, independentRnd);
                float exponent = _TravelPhase.w > 0.05 ? (_TravelPhase.w * (rock ? 0.95 : 1.05)) : (rock ? 0.82 : 0.90);
                float x = nx * span.x * lerp(0.45, 1.35, z01) + nx * _MotionParams.z * life * life + sway * sn * life;
                float y = lerp(-0.3, 0.45, rnd.z) + height * pow(life, exponent);
                float3 pos = mul(UNITY_MATRIX_MV, float4(x, y, lerp(depths.x, depths.y, z01), 1)).xyz;
                float depth = -pos.z;
                if (depth <= _ProjectionParams.y) return o;
                float fade = visibility * smoothstep(0, 0.12, life) * (1 - smoothstep(0.72, 1, life)) * smoothstep(0, 0.08, _Progress);
                fade *= smoothstep(0, max(0.001, _StarExtra.w), depth);
                float choice = frac(s.z * 23.17 + s.y * 11.35);
                float kind = rock ? 0 : choice < _StarParams.y ? 1 : choice < _StarParams.y + _StarParams.z ? 2 : 3;
                float size = (rock ? _RockParams.x : _StarParams.x) * sizeFactor;
                float angle = rock ? phase + _ParticleTime * (rnd.x < 0.5 ? -1 : 1) * _RockParams.y : (rnd.z - 0.5) * 0.48;
                sincos(angle, sn, cs);
                float2 axis = float2(cs, sn);
                float2 extent = float2(1, rock ? lerp(0.62, 1.48, rnd.y) : 1);
                if (kind == 2) extent.y = lerp(1.35, 2.15, rnd.x);
                if (kind == 3)
                {
                    // 对轨迹求导并投影到屏幕，让火星尖端顺着实际速度。
                    float dx = 2 * nx * _MotionParams.z * life + sway * swayDerivative;
                    float dy = height * exponent * pow(max(0.001, life), exponent - 1);
                    float3 velocity = mul((float3x3)UNITY_MATRIX_MV, float3(dx, dy, 0));
                    float2 dir = velocity.xy * depth + pos.xy * velocity.z;
                    axis = dot(dir, dir) > 1e-6 ? normalize(dir) : float2(0, 1);
                    extent = float2(_StarExtra.x, 0.38);
                }
                float2 side = float2(-axis.y, axis.x);
                float2 local = v.positionOS.xy * extent * size;
                pos.xy += axis * local.x + side * local.y;
                if (!rock) fade *= _StarExtra.y * (1 + _StarParams.w * sin(_ParticleTime * (8 + rnd.y * 14) + phase));
                o.positionCS = mul(UNITY_MATRIX_P, float4(pos, 1));
                o.uv = v.positionOS.xy * 2;
                o.up = half2(axis.y, side.y);
                o.data = half4(kind, fade, phase, depth);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half2 p = i.uv, a = abs(p);
                half amp = i.data.y;
                half r2 = dot(p, p);
                // 保留圆内的导数邻域，碎石轮廓仍使用原来的 fwidth。
                if (r2 >= 1 || amp == 0) discard;
                if (_StarExtra.z > 0.001)
                {
                    float raw = SampleSceneDepth(GetNormalizedScreenSpaceUV(i.positionCS));
                    amp *= saturate((LinearEyeDepth(raw, _ZBufferParams) - i.data.w) / _StarExtra.z);
                }
                half cut = saturate(1 - r2);
                if (i.data.x < 0.5h)
                {
                    half angle = atan2(p.y, p.x + 0.00001h), seed = i.data.z;
                    half radius = 0.65h + 0.16h * sin(angle * 3 + seed) + 0.11h * cos(angle * 4 - seed * 1.7h) + 0.06h * sin(angle * 6 + seed * 2.3h);
                    half d = radius - sqrt(r2);
                    half aa = clamp(fwidth(d) * 0.5h, 0.015h, 0.16h);
                    half alpha = amp * _RockParams.w * smoothstep(-aa, aa, d) * saturate(cut * 12);
                    half up = dot(p, i.up);
                    half3 stone = lerp(_RockShadowColor.rgb, _RockLitColor.rgb, smoothstep(-0.1h, 0.55h, up));
                    stone += _RockRimColor.rgb * (_RockParams.z * saturate(0.15h - up) * (1 - smoothstep(0, 0.095h, d)));
                    return half4(stone * alpha, alpha);
                }
                half3 rgb;
                half core = saturate(1 - r2 * 12);
                if (i.data.x < 1.5h)
                {
                    half2 rays = rcp(1 + a * a * 10) * rcp(1 + a.yx * a.yx * 125);
                    rgb = _StarOuterColor.rgb * (rays.x + rays.y) + _StarCoreColor.rgb * core;
                }
                else if (i.data.x < 2.5h)
                {
                    half d = dot(a, half2(1.15h, 0.95h));
                    rgb = _StarOuterColor.rgb * saturate(1 - d) + _StarCoreColor.rgb * (1 - smoothstep(0.25h, 0.64h, d));
                }
                else
                {
                    half body = saturate(1 - a.y * 1.6h);
                    rgb = (_SparkColor.rgb * body + _StarCoreColor.rgb * saturate(1 - abs(p.x - 0.28h) * 3 - a.y * 4)) * saturate(p.x + 0.72h);
                }
                return half4(rgb * (cut * cut * amp), 0);
            }
            ENDHLSL
        }
    }
}
