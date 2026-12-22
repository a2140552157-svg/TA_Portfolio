// PM（Pierson-Moskowitz）频谱 + Hasselmann 方向扩展函数 + Box-Muller 初始谱 h0(k)
// 以及时间演化与复数旋转（±i）构造 8 通道 MRT 打包频谱

import { COMMON_MATH_GLSL } from './common.js';

export const INIT_SPECTRUM_FRAG = /* glsl */ `
precision highp float;
precision highp int;

layout(location = 0) out vec4 outH0;

uniform int uResolution;
uniform float uLengthScale;
uniform float uWindSpeed;
uniform float uWindAngle;
uniform float uDepth;
uniform float uCutLow;
uniform float uCutHigh;
uniform float uSwell;
uniform float uShortWaveFade;
uniform float uCascadeSeed;
uniform float uAmpScale;

${COMMON_MATH_GLSL}

// 精确 gamma 比例近似用于 cos^(2s)(theta/2) 方向归一化常数
// Integral_{-pi}^{pi} cos^{2s}(theta/2) dtheta = 2*pi * 4^{-s} * Gamma(2s+1) / Gamma(s+1)^2
float directionalNorm(float s) {
    // 使用 Stirling 高阶渐近式（s >= 0.5 时误差 < 0.3%）
    float sp = max(s, 0.5);
    float integral = sqrt(4.0 * PI / (sp + 0.25)) * (1.0 + 0.0625 / (sp + 0.5));
    return 1.0 / max(integral, 1.0e-5);
}

// Pierson-Moskowitz (1964) 全向角频率能量谱 S_PM(omega)
// S_PM(omega) = alpha * g^2 / omega^5 * exp(-0.74 * (g / (omega * U))^4)
float piersonMoskowitz(float omega, float windSpeed) {
    const float alpha = 0.0081;
    const float beta  = 0.74;
    float w = max(omega, 1.0e-4);
    float w0 = GRAVITY / max(windSpeed, 0.5);
    float r = w0 / w;
    float r2 = r * r;
    float exponent = -beta * r2 * r2;
    if (exponent < -60.0) return 0.0;
    return (alpha * GRAVITY * GRAVITY / pow(w, 5.0)) * exp(exponent);
}

// Hasselmann (1980) 方向扩展函数 D(omega, deltaTheta) + 涌浪聚焦
float directionalSpread(float omega, float omegaPeak, float theta, float windAngle, float swell) {
    float dTheta = theta - windAngle;
    // 归一化到 [-pi, pi]
    dTheta = atan(sin(dTheta), cos(dTheta));
    float ratio = omega / max(omegaPeak, 1.0e-4);
    float s = (ratio < 1.0)
        ? 6.97 * pow(max(ratio, 0.05), 4.06)
        : 9.77 * pow(max(ratio, 0.05), -2.33);
    s = clamp(s + 16.0 * tanh(max(ratio, 0.0)) * swell * swell, 0.6, 36.0);

    float cosHalf = abs(cos(dTheta * 0.5));
    float baseD = directionalNorm(s) * pow(max(cosHalf, 1.0e-5), 2.0 * s);

    // 保留少量逆风/侧向交叉微浪，让海面层次自然不生硬
    float crossMix = mix(0.06, 0.015, clamp(swell, 0.0, 1.0));
    return mix(baseD, 1.0 / TAU, crossMix);
}

// 相邻级联之间的能量守恒平滑带通窗（防止能量重复计算或断层）
float bandWindow(float k, float kLow, float kHigh) {
    float lowMask = (kLow <= 0.001)
        ? smoothstep(0.0, 0.003, k)
        : smoothstep(kLow * 0.90, kLow * 1.10, k);
    float highMask = 1.0 - smoothstep(kHigh * 0.90, kHigh * 1.10, k);
    return clamp(lowMask * highMask, 0.0, 1.0);
}

// 计算某一波矢 k 对应的初始静态谱复振幅 h0(k)
vec2 computeH0(ivec2 texel, vec2 kVec, uint seed) {
    float k = length(kVec);
    if (k < 1.0e-5) return vec2(0.0);

    float band = bandWindow(k, uCutLow, uCutHigh);
    if (band <= 1.0e-6) return vec2(0.0);

    vec2 disp = dispersion(k, uDepth);
    float omega = disp.x;
    float dOmegaDk = disp.y;

    float omegaPeak = 0.877 * GRAVITY / max(uWindSpeed, 0.5);
    float sPM = piersonMoskowitz(omega, uWindSpeed);

    // 极高频毛细波平滑抑制（避免超过网格 Nyquist 产生混叠闪烁）
    float damp = exp(-k * k * uShortWaveFade * uShortWaveFade);

    float theta = atan(kVec.y, kVec.x);
    float dirD = directionalSpread(omega, omegaPeak, theta, uWindAngle, uSwell);

    // 角频率谱 -> 二维波数谱 Jacobian: Psi(k) = S(omega) * (dOmega/dk / k) * D(omega, theta)
    float dk = TAU / uLengthScale;
    float psiK = sPM * (dOmegaDk / k) * dirD * damp * band;

    // Box-Muller 高斯随机复数 xi = (g1 + i*g2)
    vec2 gauss = boxMullerGaussian(texel, seed);

    // Parseval 能量精确归一化：
    // E[|h0(k)|^2] = 0.5 * Psi(k) * dk^2，叠加共轭项后总方差严格等于 int S_PM(w) dw
    float amp = 0.5 * sqrt(max(psiK, 0.0)) * dk * uAmpScale;
    return gauss * amp;
}

void main() {
    ivec2 coord = ivec2(gl_FragCoord.xy);
    int halfN = uResolution / 2;
    float dk = TAU / uLengthScale;

    // 当前波矢 k 与其相反波矢 -k（用于预存 h0*(-k) 减少时间演化贴图读取）
    vec2 m = vec2(coord - halfN);
    vec2 kVec = m * dk;

    // 为保证 h0*(-k) 与坐标 (-m) 处计算的 h0(-k) 完全一致，用镜像整数坐标索引同一随机种子
    ivec2 negCoord = (ivec2(uResolution) - coord) % uResolution;
    uint seed = uint(uCascadeSeed) * 747796405u + 2891336453u;

    vec2 h0     = computeH0(coord, kVec, seed);
    vec2 h0Neg  = computeH0(negCoord, -kVec, seed);

    // RG = h0(k), BA = h0*(-k)
    outH0 = vec4(h0, cConj(h0Neg));
}
`;

// 时间演化 + 利用复数旋转 (±i) 构造水平波尖浪挤压 (Dx, Dz) 与全套斜率/雅可比导数
export const EVOLVE_SPECTRUM_FRAG = /* glsl */ `
precision highp float;
precision highp int;

layout(location = 0) out vec4 outSpec0;
layout(location = 1) out vec4 outSpec1;

uniform sampler2D uH0Tex;
uniform int uResolution;
uniform float uLengthScale;
uniform float uDepth;
uniform float uTime;

${COMMON_MATH_GLSL}

void main() {
    ivec2 coord = ivec2(gl_FragCoord.xy);
    int halfN = uResolution / 2;
    float dk = TAU / uLengthScale;

    vec2 kVec = vec2(coord - halfN) * dk;
    float kLen = length(kVec);

    if (kLen < 1.0e-5) {
        outSpec0 = vec4(0.0);
        outSpec1 = vec4(0.0);
        return;
    }

    vec4 h0Packed = texelFetch(uH0Tex, coord, 0);
    vec2 h0      = h0Packed.xy;
    vec2 h0ConjM = h0Packed.zw;

    // 色散相角演化：h~(k, t) = h0(k) e^{-i*w*t} + h0*(-k) e^{+i*w*t}
    // 对应的空间逆变换 exp(+i k·x) 产生沿 +k（风向）前进的波浪 cos(k·x - w*t)
    float omega = dispersion(kLen, uDepth).x;
    float phase = omega * uTime;
    vec2 ePos = cExp(phase);
    vec2 eNeg = vec2(ePos.x, -ePos.y);

    vec2 hT = cMul(h0, eNeg) + cMul(h0ConjM, ePos);

    // 核心：复数旋转（乘以 +i）构造水平波尖浪挤压（Gerstner / Trochoidal 尖峰效果）
    // 在 exp(+i k·x) 约定下：
    //   D~x(k) = +i * (kx / k) * h~(k) -> 波峰两侧质点向峰顶聚拢，形成尖浪峰与宽浪谷！
    //   D~z(k) = +i * (kz / k) * h~(k)
    vec2 kNorm = kVec / kLen;
    vec2 ihT = cMulI(hT);

    vec2 Dx = ihT * kNorm.x;
    vec2 Dz = ihT * kNorm.y;

    // 高度一阶斜率导数（同样通过复数旋转 +i * k_axis 获得）
    vec2 dhdx = ihT * kVec.x;
    vec2 dhdz = ihT * kVec.y;

    // 水平位移一阶偏导（乘以 (i*k_a)*(i*k_b/k) = -(k_a * k_b / k)）
    // 用于构建精确的 2D 雅可比矩阵，同时服务于挤压法线与波峰破碎白沫检测
    vec2 dDxdx = -hT * (kVec.x * kNorm.x);
    vec2 dDzdz = -hT * (kVec.y * kNorm.y);
    vec2 dDxdz = -hT * (kVec.x * kNorm.y);

    // MRT 实部/虚部紧凑打包：一次 2 附件 IFFT 同时还原全部 8 个实值物理场！
    // Spec0.RG -> (h,    Dx)      Spec0.BA -> (Dz,    dh/dx)
    // Spec1.RG -> (dh/dz, dDx/dx) Spec1.BA -> (dDz/dz, dDx/dz)
    outSpec0 = vec4(cPack(hT, Dx),     cPack(Dz, dhdx));
    outSpec1 = vec4(cPack(dhdz, dDxdx), cPack(dDzdz, dDxdz));
}
`;
