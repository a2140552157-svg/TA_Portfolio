#ifndef SUPERSTORM_COMMON_INCLUDED
#define SUPERSTORM_COMMON_INCLUDED

// ============================================================================
// Horizon Forbidden West (GDC 2022, Andrew Schneider) 实时体积超级风暴共享数学库
// 统一供 CloudDensity / CloudExer / CloudShadow / CloudReproject / CloudBlend 复用
// ============================================================================

float2 SuperstormRotate2D(float2 p, float angleRad)
{
    float s, c;
    sincos(angleRad, s, c);
    return float2(p.x * c - p.y * s, p.x * s + p.y * c);
}

// 径向映射到 6 个同心环 [0, 5]（内环窄而快，外环宽而慢，符合真实中气旋 Rankine 涡流分布 - Slide 61）
float GetSuperstormRingCoord(float rNorm)
{
    return pow(max(saturate(rNorm), 0.0001), 0.72) * 5.0;
}

float GetSuperstormRingSpeedByIndex(int ringIdx, float4 speedsA, float4 speedsB)
{
    if (ringIdx <= 0) return speedsA.x;
    if (ringIdx == 1) return speedsA.y;
    if (ringIdx == 2) return speedsA.z;
    if (ringIdx == 3) return speedsA.w;
    if (ringIdx == 4) return speedsB.x;
    return speedsB.y;
}

// 共用环间过渡区，让云带、密度噪声和重投影使用同一组环权重。
float GetSuperstormRingBlend(float ringCoord,out int idx0,out int idx1)
{
    float coord = clamp(ringCoord,0.0,4.999);
    idx0 = (int)floor(coord);
    idx1 = min(idx0 + 1,5);
    return smoothstep(0.30,0.70,frac(coord));
}

float GetSuperstormRingSpeedContinuous(float rNorm, float4 speedsA, float4 speedsB)
{
    int idx0, idx1;
    float overlap = GetSuperstormRingBlend(GetSuperstormRingCoord(rNorm),idx0,idx1);
    float s0 = GetSuperstormRingSpeedByIndex(idx0, speedsA, speedsB);
    float s1 = GetSuperstormRingSpeedByIndex(idx1, speedsA, speedsB);
    return lerp(s0,s1,overlap);
}

float GetSuperstormInflowScale(float rNorm,float stormRadius)
{
    return rcp(stormRadius * max(rNorm,0.12)); // 涡眼附近的径向采样位移随半径减小
}

float GetSuperstormBandSpeed(float ringSpeed,float outerSpeed,float differential)
{
    return lerp(outerSpeed,ringSpeed,saturate(differential));
}

float GetSuperstormBodyFlowWeight(float rNorm,float stormBlend)
{
    return (1.0 - smoothstep(0.79,1.10,rNorm)) * smoothstep(0.0,0.5,stormBlend); // 云体内部接管普通云的运动，交界逐渐归还
}

float GetSuperstormSurroundingFlowWeight(float rNorm,float radiusRatio,float stormBlend)
{
    float fadeStart = lerp(1.46,radiusRatio,0.40);
    float annulus = smoothstep(1.25,1.46,rNorm) * (1.0 - smoothstep(fadeStart,radiusRatio,rNorm));
    return annulus * smoothstep(0.0,0.5,stormBlend); // 周围云在环带内联动，向风暴中心和远处天空都渐弱
}

// Slide 85 增强版（预计算倒数与幂次快路径）：零额外 Raymarch 的风暴眼内部点光源散射
float EvaluateSuperstormInternalLightInv(
    float3 samplePosWS,
    float3 lightPosWS,
    float invRadiusXZ,
    float invRadiusY,
    float sampleHeight01,
    float invLightHeight01,
    float broadPower,
    float corePower,
    float fineDensity,
    float pseudoAttenScale)
{
    float3 delta = samplePosWS - lightPosWS;
    float3 normDelta = float3(
        delta.x * invRadiusXZ,
        delta.y * invRadiusY,
        delta.z * invRadiusXZ);
    float dSq = dot(normDelta, normDelta);
    if (dSq >= 1.0) return 0.0;
    float d1Norm = sqrt(dSq);
    float invD = saturate(1.0 - d1Norm);

    // 1) 双瓣势能：宽范围染亮涡眼凹壁与周围云缝 + 紧凑炽热中心核（对标图 2 / Slide 82 & 95）
    float broadGlow = pow(invD, broadPower);
    float hotCore = pow(invD, corePower) * 2.2;
    float potentialEnergy = broadGlow + hotCore;

    // 2) 凹陷漏斗高度权重：核心凹壁与涡眼顶幕通透，最外最底处自然衰减
    float heightGradient = lerp(0.32, 1.15, saturate(sampleHeight01 * invLightHeight01));

    // 3) 伪异质云雾自遮挡（Slide 85 精髓）：薄云缝隙爆亮出红色裂纹，厚重花菜凸包阻光压暗
    float thinMask = 1.0 - saturate(fineDensity * pseudoAttenScale);
    float pseudoAttenuation = lerp(0.05, 1.0, pow(thinMask, 1.45));
    // 涡眼最深处核心区即使遇到薄雾也维持强烈内散射，避免核心发黑
    pseudoAttenuation = max(pseudoAttenuation, hotCore * 0.32);

    return potentialEnergy * heightGradient * pseudoAttenuation;
}

float EvaluateSuperstormInternalLight(
    float3 samplePosWS,
    float3 lightPosWS,
    float radiusXZ,
    float radiusY,
    float sampleHeight01,
    float lightHeight01,
    float falloffPower,
    float fineDensity,
    float pseudoAttenScale)
{
    return EvaluateSuperstormInternalLightInv(
        samplePosWS,
        lightPosWS,
        rcp(max(radiusXZ, 1.0)),
        rcp(max(radiusY, 1.0)),
        sampleHeight01,
        rcp(max(lightHeight01, 0.05)),
        max(falloffPower * 0.55, 1.2),
        max(falloffPower * 2.1, 4.0),
        fineDensity,
        pseudoAttenScale);
}

#endif
