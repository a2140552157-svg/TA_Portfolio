// 公共 GLSL 片段：复数代数、PCG 哈希与 Box-Muller 高斯随机数、海洋色散关系、共享物理天空

export const FULLSCREEN_VERT = /* glsl */ `
precision highp float;
in vec3 position;
in vec2 uv;
out vec2 vUv;

void main() {
    vUv = uv;
    gl_Position = vec4(position.xy, 0.0, 1.0);
}
`;

export const COMMON_MATH_GLSL = /* glsl */ `
const float PI  = 3.14159265358979323846;
const float TAU = 6.28318530717958647692;
const float GRAVITY = 9.81;

// 复数乘法: (a + bi)(c + di) = (ac - bd) + (ad + bc)i
vec2 cMul(vec2 a, vec2 b) {
    return vec2(a.x * b.x - a.y * b.y, a.x * b.y + a.y * b.x);
}

// 复数共轭
vec2 cConj(vec2 a) {
    return vec2(a.x, -a.y);
}

// 乘以虚数单位 i（逆时针旋转 90°）: i * (a + bi) = -b + ai
vec2 cMulI(vec2 a) {
    return vec2(-a.y, a.x);
}

// 欧拉公式单位复数旋转: e^{i * theta}
vec2 cExp(float theta) {
    return vec2(cos(theta), sin(theta));
}

// 将两个实值场的频谱打包到一个复数通道中: Z(k) = A(k) + i * B(k)
// 由于 A、B 在频域满足共轭对称（Hermitian），一次复数 IFFT 可同时输出实部 A(x) 与虚部 B(x)
vec2 cPack(vec2 a, vec2 b) {
    return vec2(a.x - b.y, a.y + b.x);
}

// PCG 3D 无符号整数哈希（高质量伪随机源，避免频域相关条纹）
uvec3 pcg3d(uvec3 v) {
    v = v * 1664525u + 1013904223u;
    v.x += v.y * v.z;
    v.y += v.z * v.x;
    v.z += v.x * v.y;
    v ^= v >> 16u;
    v.x += v.y * v.z;
    v.y += v.z * v.x;
    v.z += v.x * v.y;
    return v;
}

// [0, 1) 均匀分布浮点转换（保留 24-bit 尾数精度）
vec2 uvec2ToFloat01(uvec2 h) {
    return vec2(h >> 8u) * (1.0 / 16777216.0);
}

// Box-Muller 变换：生成一对独立标准正态高斯随机数 N(0, 1)
vec2 boxMullerGaussian(ivec2 coord, uint seed) {
    uvec3 h = pcg3d(uvec3(uint(coord.x), uint(coord.y), seed));
    vec2 u = uvec2ToFloat01(h.xy);
    // 严格防止 u.x == 0 导致 log(0) 产生 -Inf / NaN
    float u1 = max(u.x, 1.0e-7);
    float u2 = u.y;
    float r = sqrt(-2.0 * log(u1));
    float theta = TAU * u2;
    return r * vec2(cos(theta), sin(theta));
}

// 深水/有限水深重力-毛细波联合色散关系
// 返回 x = 角频率 omega(k), y = 群速度 d(omega)/dk
vec2 dispersion(float k, float depth) {
    const float sigmaOverRho = 7.4e-5; // 海水表面张力系数 / 密度 (m^3/s^2)
    float kh = clamp(k * depth, 0.0, 20.0);
    float th = tanh(kh);
    float ch = cosh(kh);
    float sech2 = 1.0 / (ch * ch);
    float term = GRAVITY * k + sigmaOverRho * k * k * k;
    float omega = sqrt(max(term * th, 1.0e-12));
    float dTerm = GRAVITY + 3.0 * sigmaOverRho * k * k;
    float dOmega = (dTerm * th + term * depth * sech2) / max(2.0 * omega, 1.0e-6);
    return vec2(omega, dOmega);
}
`;

export const SKY_GLSL = /* glsl */ `
// 共享大气散射天空函数（天空穹顶与海洋水面反射共用同一解析模型，海天无缝融合）
vec3 hashSky22(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.xxy + p3.yzz) * p3.zyx);
}

float valueNoise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    float a = hashSky22(i).x;
    float b = hashSky22(i + vec2(1.0, 0.0)).x;
    float c = hashSky22(i + vec2(0.0, 1.0)).x;
    float d = hashSky22(i + vec2(1.0, 1.0)).x;
    return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

float skyFbm(vec2 p) {
    float v = 0.0;
    float a = 0.5;
    mat2 rot = mat2(0.80, 0.60, -0.60, 0.80);
    for (int i = 0; i < 4; i++) {
        v += a * valueNoise(p);
        p = rot * p * 2.07 + vec2(17.1, 31.7);
        a *= 0.5;
    }
    return v;
}

vec3 evalSky(
    vec3 dir,
    vec3 sunDir,
    vec3 zenithColor,
    vec3 horizonColor,
    vec3 sunColor,
    float sunIntensity,
    float cloudDensity,
    float time,
    bool includeSunDisc
) {
    vec3 d = normalize(dir);
    float up = max(d.y, 0.0);
    float sunElev = sunDir.y;
    float dayFactor = smoothstep(-0.18, 0.25, sunElev);
    float sunsetFactor = smoothstep(-0.08, 0.16, sunElev) * (1.0 - smoothstep(0.18, 0.55, sunElev));

    // Rayleigh 渐变：天顶深湛蓝至地平线暖雾收束，避免暖色泛滥吞没整片天空
    float horizonPow = pow(1.0 - up, 5.4);
    float midMix = pow(1.0 - up, 2.2) * 0.24;
    vec3 sky = mix(zenithColor, horizonColor, clamp(horizonPow + midMix * (1.0 - dayFactor * 0.45), 0.0, 1.0));

    // 太阳方位附近的柔和暖色地平线霞光
    float cosTheta = dot(d, sunDir);
    float sunAzimuthGlow = pow(max(cosTheta, 0.0), 6.0) * pow(1.0 - up, 3.6);
    sky += sunColor * sunAzimuthGlow * (0.28 + 0.52 * sunsetFactor) * max(dayFactor, 0.16);

    // Henyey-Greenstein Mie 前向散射光晕（收敛系数避免高空发白）
    float g = 0.84;
    float g2 = g * g;
    float miePhase = (1.0 - g2) / (4.0 * 3.14159265 * pow(max(1.0 + g2 - 2.0 * g * cosTheta, 0.002), 1.5));
    float mieMask = mix(0.18, 1.0, pow(1.0 - up, 1.4));
    sky += sunColor * miePhase * 0.055 * sunIntensity * mieMask * (0.32 + 0.68 * dayFactor);

    // 柔和分层卷云 / 积云（增强明暗层次与迎光金边）
    if (d.y > 0.01 && cloudDensity > 0.001) {
        vec2 cloudUv = d.xz / (d.y + 0.14) * 0.85 + vec2(time * 0.005, time * 0.002);
        float c1 = skyFbm(cloudUv);
        float c2 = skyFbm(cloudUv * 2.35 - vec2(time * 0.0035, 0.0));
        float cloud = smoothstep(0.46, 0.78, c1 * 0.76 + c2 * 0.30);
        float fade = smoothstep(0.01, 0.16, d.y) * smoothstep(1.0, 0.22, length(cloudUv) * 0.085);
        float cLit = smoothstep(0.30, 0.88, c1 * 0.7 + c2 * 0.3);
        float sunForward = pow(max(cosTheta, 0.0), 8.0);
        vec3 cloudShadow = mix(zenithColor * 0.95, horizonColor * 0.56, 0.48);
        vec3 cloudSun = sunColor * (0.88 + sunForward * 1.15) * (0.32 + 0.68 * dayFactor);
        vec3 cloudCol = mix(cloudShadow, cloudSun + horizonColor * 0.22, cLit * 0.75 + 0.18);
        sky = mix(sky, cloudCol, cloud * cloudDensity * fade * 0.78);
    }

    // 夜间柔和星点
    if (dayFactor < 0.25 && d.y > 0.02) {
        vec2 starCell = floor(d.xz / (d.y + 0.35) * 140.0);
        vec3 sh = hashSky22(starCell);
        float star = pow(sh.x, 28.0) * smoothstep(0.02, 0.32, d.y) * (1.0 - dayFactor * 4.0);
        sky += vec3(0.78, 0.88, 1.0) * star * 1.9;
    }

    // 太阳 / 月亮本体圆盘
    if (includeSunDisc) {
        float disc = smoothstep(0.99962, 0.99986, cosTheta);
        float corona = pow(max(cosTheta, 0.0), 260.0);
        sky += sunColor * (disc * 20.0 + corona * 1.35) * sunIntensity;
    }

    // 地平线以下延后柔和渐变，消除海天交界处 1~2px 的暗色细线
    if (dir.y < -0.025) {
        vec3 below = mix(horizonColor, zenithColor * 0.22, smoothstep(0.025, 0.50, -dir.y));
        sky = below;
    }

    return max(sky, vec3(0.0));
}

// ACES Filmic 色调映射（Narkowicz 2015 拟合）
vec3 acesToneMap(vec3 x) {
    const float a = 2.51;
    const float b = 0.03;
    const float c = 2.43;
    const float d = 0.59;
    const float e = 0.14;
    return clamp((x * (a * x + b)) / (x * (c * x + d) + e), 0.0, 1.0);
}

// 线性空间到 sRGB 编码
vec3 linearToSRGB(vec3 c) {
    vec3 lo = c * 12.92;
    vec3 hi = 1.055 * pow(max(c, vec3(0.0)), vec3(1.0 / 2.4)) - 0.055;
    return mix(lo, hi, step(vec3(0.0031308), c));
}
`;
