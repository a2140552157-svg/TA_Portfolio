#ifndef YZ_BURST_PARTICLE_COMMON_HLSL
#define YZ_BURST_PARTICLE_COMMON_HLSL

// 零 SFU（无 sin/cos）纯 ALU 哈希：跨 PC / 移动端精度一致，替代高开销 sin 哈希
float4 BurstHash41(float p)
{
    float4 p4 = frac(p * float4(0.1031, 0.1030, 0.0973, 0.1099));
    p4 += dot(p4, p4.wzxy + 33.33);
    return frac((p4.xxyz + p4.yzzw) * p4.zywx);
}

float4 BurstHash42(float2 p)
{
    float4 p4 = frac(p.xyxy * float4(0.1031, 0.1030, 0.0973, 0.1099));
    p4 += dot(p4, p4.wzxy + 33.33);
    return frac((p4.xxyz + p4.yzzw) * p4.zywx);
}

// 预计算多股 3D 二次贝塞尔弧线控制点与散布基向量（仅算 1 次，位置与解析切线共享）
// 0.00~0.44 右侧主弧 | 0.44~0.70 下侧/左下弧 | 0.70~0.88 左侧/左上弧 | 0.88~1.00 360° 零散弧
void ComputeMultiStreamControlPoints(
    float4 seed, float streamSel, float L, float spread,
    float startDropY, float archHeight, float depthSpread, float maxSafeZ,
    float randD, float randE,
    out float3 p0, out float3 p1, out float2 scatterBase)
{
    float z0     = min(depthSpread * lerp(0.18, 1.0, seed.z), maxSafeZ);
    float z1     = z0 * 0.44;
    float lenMul = lerp(0.72, 1.26, randD);
    float localSpread = spread;

    if (streamSel < 0.44)
    {
        p0 = float3(L * lenMul, L * startDropY, z0);
        p1 = float3(L * 0.46,   L * archHeight, z1);
    }
    else if (streamSel < 0.70)
    {
        float sub = (streamSel - 0.44) * 3.8461538;
        float sx  = lerp(-0.85, 0.28, sub);
        p0 = float3(L * sx * lenMul, -L * lerp(0.68, 0.92, randE) * lenMul, z0);
        p1 = float3(L * (sx * 0.35 + 0.16), -L * 0.36, z1);
        localSpread = spread * 1.15;
    }
    else if (streamSel < 0.88)
    {
        float sub = (streamSel - 0.70) * 5.5555556;
        float sy  = lerp(0.72, -0.18, sub);
        p0 = float3(-L * 0.92 * lenMul, L * sy * lenMul, z0);
        p1 = float3(-L * 0.40, L * (sy * 0.55 + archHeight * 0.58), z1);
        localSpread = spread * 1.05;
    }
    else
    {
        float ang = seed.y * 6.2831853 + randD * 1.3;
        float s0, c0;
        sincos(ang, s0, c0);
        // 用和角公式由单次 sincos 推出 ang + 0.55（cos(0.55)=0.85252452, sin(0.55)=0.52268723）
        float s1 = s0 * 0.85252452 + c0 * 0.52268723;
        float c1 = c0 * 0.85252452 - s0 * 0.52268723;
        float r0 = L * lerp(0.65, 1.22, randE);
        p0 = float3(c0 * r0, s0 * r0 * 0.78, z0 * 0.85);
        p1 = float3(c1 * r0 * 0.52, s1 * r0 * 0.46, z1);
        localSpread = spread * 0.85;
    }

    scatterBase = float2(
        (seed.y - 0.5) * 2.0 * localSpread * 0.78,
        (randE  - 0.5) * 2.0 * localSpread
    );
}

// 仅求位置（红方片使用）
float3 EvalMultiStreamPos(float u, float3 p0, float3 p1, float2 scatterBase)
{
    float  invU       = max(1.0 - u, 0.0001);
    float  spreadFade = pow(invU, 1.35);
    float3 pos        = (invU * invU) * p0 + (2.0 * invU * u) * p1;
    pos.xy           += scatterBase * spreadFade;
    return pos;
}

// 同步求位置与解析切线增量 dPos = dB/du * 0.015（白色流光粒子使用，省去整整一次重复曲线求值与 pow）
void EvalMultiStreamPosAndStep(float u, float3 p0, float3 p1, float2 scatterBase, out float3 pos0, out float3 pos1)
{
    float  invU       = max(1.0 - u, 0.0001);
    float  spreadFade = pow(invU, 1.35);
    float2 scatterOff = scatterBase * spreadFade;

    pos0     = (invU * invU) * p0 + (2.0 * invU * u) * p1;
    pos0.xy += scatterOff;

    float3 dPosDu = (-2.0 * invU) * p0 + (2.0 * (1.0 - 2.0 * u)) * p1;
    dPosDu.xy    -= scatterOff * (1.35 * rcp(invU));
    pos1          = pos0 + dPosDu * 0.015;
}

#endif
