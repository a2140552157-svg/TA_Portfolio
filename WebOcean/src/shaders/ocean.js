// 四级联 FFT 海洋渲染着色器
// 亮点：
//  1. 顶点按世界未位移坐标采样前三级联位移，远景平滑衰减防顶点抖动
//  2. 片元按未位移拉格朗日坐标 vRestXZ 采样四级联斜率贴图，使尖峰法线精准贴合波峰
//  3. 基于线性一阶/二阶矩 (E[s], E[s^2]) 的精确斜率方差 MipMap 过滤，驱动各向异性 GGX 粗糙度
//  4. 次表面散射透光 (SSS)、菲涅尔天光反射、各向异性阳光道、蕾丝残余白沫与海天空气透视

import { SKY_GLSL } from './common.js';

export const OCEAN_VERT = /* glsl */ `
precision highp float;

uniform sampler2D uDisp0;
uniform sampler2D uDisp1;
uniform sampler2D uDisp2;
uniform sampler2D uDisp3;

uniform vec4 uCascadeLengths;   // 四级联空间周期（米）
uniform vec4 uCascadeEnabled;   // 独立开关 (0 或 1)
uniform vec2 uCamSnapXZ;        // 跟随相机的对齐中心（防止顶点相对海浪滑动）
uniform vec3 uCamPos;
uniform float uHeightScale;

out vec3 vWorldPos;
out vec2 vRestXZ;
out float vWaveHeight;
out float vDist;

const vec2 OFF0 = vec2(0.0, 0.0);
const vec2 OFF1 = vec2(0.173, 0.319);
const vec2 OFF2 = vec2(0.419, 0.137);
const vec2 OFF3 = vec2(0.271, 0.593);

void main() {
    // 径向网格基准坐标 + 相机对齐偏移 = 世界静止拉格朗日海面坐标
    vec2 restXZ = position.xz + uCamSnapXZ;
    float dist = length(restXZ - uCamPos.xz);

    // 根据距离为顶点位移选择平滑的 Mip LOD，避免远处稀疏网格采样高频波产生抖动
    float lod0 = clamp(log2(max(dist / 220.0, 1.0)), 0.0, 5.0);
    float lod1 = clamp(log2(max(dist / 90.0,  1.0)), 0.0, 5.0);
    float lod2 = clamp(log2(max(dist / 35.0,  1.0)), 0.0, 5.0);
    float lod3 = clamp(log2(max(dist / 12.0,  1.0)), 0.0, 5.0);

    // 远景高频级联顶点位移平滑衰减（其法线和方差仍在片元着色器中 100% 保留！）
    float w2 = 1.0 - smoothstep(180.0, 620.0, dist);
    float w3 = 1.0 - smoothstep(28.0,  110.0, dist);
    float farFade = 1.0 - smoothstep(2000.0, 3600.0, dist);

    vec3 d0 = textureLod(uDisp0, restXZ / uCascadeLengths.x + OFF0, lod0).xyz * uCascadeEnabled.x;
    vec3 d1 = textureLod(uDisp1, restXZ / uCascadeLengths.y + OFF1, lod1).xyz * uCascadeEnabled.y;
    vec3 d2 = textureLod(uDisp2, restXZ / uCascadeLengths.z + OFF2, lod2).xyz * uCascadeEnabled.z * w2;
    vec3 d3 = textureLod(uDisp3, restXZ / uCascadeLengths.w + OFF3, lod3).xyz * uCascadeEnabled.w * w3;

    vec3 disp = (d0 + d1 + d2 + d3) * farFade;
    disp.y *= uHeightScale;

    vec3 worldPos = vec3(restXZ.x + disp.x, disp.y, restXZ.y + disp.z);

    vWorldPos = worldPos;
    vRestXZ = restXZ;
    vWaveHeight = disp.y;
    vDist = dist;

    gl_Position = projectionMatrix * viewMatrix * vec4(worldPos, 1.0);
}
`;

export const OCEAN_FRAG = /* glsl */ `
precision highp float;

in vec3 vWorldPos;
in vec2 vRestXZ;
in float vWaveHeight;
in float vDist;

out vec4 fragColor;

uniform sampler2D uDisp0;
uniform sampler2D uDisp1;
uniform sampler2D uDisp2;
uniform sampler2D uDisp3;

uniform sampler2D uSlope0;
uniform sampler2D uSlope1;
uniform sampler2D uSlope2;
uniform sampler2D uSlope3;

uniform sampler2D uFoam0;
uniform sampler2D uFoam1;
uniform sampler2D uFoam2;
uniform sampler2D uFoam3;

uniform vec4 uCascadeLengths;
uniform vec4 uCascadeEnabled;
uniform float uHeightScale;
uniform float uTime;
uniform float uWindAngle;

uniform vec3 uSunDir;
uniform vec3 uZenithColor;
uniform vec3 uHorizonColor;
uniform vec3 uSunColor;
uniform float uSunIntensity;
uniform float uCloudDensity;
uniform float uExposure;

uniform vec3 uDeepColor;
uniform vec3 uShallowColor;
uniform vec3 uScatterColor;
uniform float uBaseRoughness;
uniform float uNormalVarianceScale;
uniform int uUseVarianceMip;
uniform int uDebugMode;
uniform float uFoamStrength;

${SKY_GLSL}

const vec2 OFF0 = vec2(0.0, 0.0);
const vec2 OFF1 = vec2(0.173, 0.319);
const vec2 OFF2 = vec2(0.419, 0.137);
const vec2 OFF3 = vec2(0.271, 0.593);

// 各向异性 GGX 微表面法线分布函数 D(H)
float dGGXAniso(float NdotH, float TdotH, float BdotH, float ax, float az) {
    float a2 = ax * az;
    vec3 v = vec3(az * TdotH, ax * BdotH, a2 * NdotH);
    float v2 = dot(v, v);
    float w2 = a2 / max(v2, 1.0e-7);
    return a2 * w2 * w2 / 3.14159265;
}

// 各向异性 Smith-GGX 几何遮蔽可见性项 Vis
float visSmithGGXAniso(float NdotV, float NdotL, float TdotV, float BdotV, float TdotL, float BdotL, float ax, float az) {
    float ggxV = NdotL * length(vec3(ax * TdotV, az * BdotV, NdotV));
    float ggxL = NdotV * length(vec3(ax * TdotL, az * BdotL, NdotL));
    return 0.5 / max(ggxV + ggxL, 1.0e-5);
}

// 海面蕾丝状无缝泡沫遮罩（锐利网状气泡丝 + 沿风向拉丝条纹，拒绝发糊白斑）
float evalFoamPattern(vec2 restXZ, vec2 windDir) {
    vec2 perp = vec2(-windDir.y, windDir.x);
    vec2 aligned = vec2(dot(restXZ, windDir), dot(restXZ, perp));
    vec2 p1 = aligned * vec2(0.42, 0.92) + vec2(uTime * 0.06, 0.0);
    vec2 p2 = aligned * vec2(1.45, 2.35) - vec2(uTime * 0.04, uTime * 0.025);
    float n1 = skyFbm(p1);
    float n2 = skyFbm(p2 + n1 * 1.15);
    // 反向脊状噪声模拟气泡边缘拉丝网纹
    float web = 1.0 - abs(valueNoise(aligned * vec2(2.6, 3.4) + n1 * 1.8) * 2.0 - 1.0);
    float lace = smoothstep(0.56, 0.92, web) * smoothstep(0.28, 0.72, n2);
    float bubbles = smoothstep(0.52, 0.88, valueNoise(restXZ * 5.2 + n2 * 1.6)) * smoothstep(0.35, 0.78, n1);
    float core = smoothstep(0.44, 0.82, n1 * 0.45 + n2 * 0.65);
    return clamp(core * 0.58 + lace * 0.62 + bubbles * 0.42, 0.0, 1.0);
}

void main() {
    vec3 V = normalize(cameraPosition - vWorldPos);
    vec3 L = normalize(uSunDir);
    vec2 windDir = vec2(cos(uWindAngle), sin(uWindAngle));

    vec2 uv0 = vRestXZ / uCascadeLengths.x + OFF0;
    vec2 uv1 = vRestXZ / uCascadeLengths.y + OFF1;
    vec2 uv2 = vRestXZ / uCascadeLengths.z + OFF2;
    vec2 uv3 = vRestXZ / uCascadeLengths.w + OFF3;

    // 采样 4 级联的斜率与二阶矩贴图（硬件三线性 + 各向异性 MipMap 过滤）
    vec4 s0 = texture(uSlope0, uv0) * uCascadeEnabled.x;
    vec4 s1 = texture(uSlope1, uv1) * uCascadeEnabled.y;
    vec4 s2 = texture(uSlope2, uv2) * uCascadeEnabled.z;
    vec4 s3 = texture(uSlope3, uv3) * uCascadeEnabled.w;

    // 斜率空间无损叠加，重建世界法线（注意：不再重复对法线做简单线性混合）
    vec2 meanSlope = (s0.xy + s1.xy + s2.xy + s3.xy) * uHeightScale;
    vec3 N = normalize(vec3(-meanSlope.x, 1.0, -meanSlope.y));

    // 从各 Mip 层的线性期望 (E[s], E[s^2]) 精确还原被子像素过滤掉的法线方差 Var(s) = E[s^2] - E[s]^2
    float h2 = uHeightScale * uHeightScale;
    vec2 var0 = max(vec2(0.0), s0.zw - s0.xy * s0.xy) * uCascadeEnabled.x;
    vec2 var1 = max(vec2(0.0), s1.zw - s1.xy * s1.xy) * uCascadeEnabled.y;
    vec2 var2 = max(vec2(0.0), s2.zw - s2.xy * s2.xy) * uCascadeEnabled.z;
    vec2 var3 = max(vec2(0.0), s3.zw - s3.xy * s3.xy) * uCascadeEnabled.w;
    vec2 totalSlopeVar = (var0 + var1 + var2 + var3) * h2;

    // 将斜率方差转换为 Beckmann/GGX 等价各向异性粗糙度 alpha^2 = alpha0^2 + 2 * sigma^2
    float baseA2 = uBaseRoughness * uBaseRoughness;
    vec2 varTerm = (uUseVarianceMip == 1) ? (totalSlopeVar * 2.0 * uNormalVarianceScale) : vec2(0.0);
    float ax = clamp(sqrt(baseA2 + varTerm.x), 0.02, 0.72);
    float az = clamp(sqrt(baseA2 + varTerm.y), 0.02, 0.72);
    float roughEff = sqrt(ax * az);

    // 采样雅可比挤压度与持续白沫图
    float j0 = mix(1.0, texture(uDisp0, uv0).w, uCascadeEnabled.x);
    float j1 = mix(1.0, texture(uDisp1, uv1).w, uCascadeEnabled.y);
    float j2 = mix(1.0, texture(uDisp2, uv2).w, uCascadeEnabled.z);
    float j3 = mix(1.0, texture(uDisp3, uv3).w, uCascadeEnabled.w);
    float minJ = min(min(j0, j1), min(j2, j3));

    vec3 f0 = texture(uFoam0, uv0).rgb * uCascadeEnabled.x;
    vec3 f1 = texture(uFoam1, uv1).rgb * uCascadeEnabled.y;
    vec3 f2 = texture(uFoam2, uv2).rgb * uCascadeEnabled.z;
    vec3 f3 = texture(uFoam3, uv3).rgb * uCascadeEnabled.w;
    float foamBase = clamp(max(max(f0.x * 0.95, f1.x * 1.05), max(f2.x * 0.92, f3.x * 0.62)), 0.0, 1.0);
    float ridgeMask = clamp(max(f0.z, max(f1.z * 1.15, f2.z * 0.95)), 0.0, 1.0);
    float crestBoost = smoothstep(0.45, 1.65, vWaveHeight) * smoothstep(1.05, 0.48, minJ);
    float foamPattern = evalFoamPattern(vRestXZ, windDir);
    float foamRaw = foamBase * (0.28 + 1.05 * foamPattern)
                  + ridgeMask * smoothstep(0.28, 0.85, foamPattern) * 0.92
                  + crestBoost * smoothstep(0.32, 0.88, foamPattern) * 0.65;
    float foamMask = clamp(foamRaw * uFoamStrength, 0.0, 1.0);
    // 远景柔和减弱高频蕾丝颗粒，防止白沫摩尔纹
    foamMask *= mix(1.0, 0.62, smoothstep(260.0, 1800.0, vDist));

    // ---- 调试可视化模式 ----
    if (uDebugMode == 1) {
        // 法线世界空间可视化
        fragColor = vec4(linearToSRGB(N * 0.5 + 0.5), 1.0);
        return;
    } else if (uDebugMode == 2) {
        // 法线 MipMap 方差 / 等效粗糙度热力图（蓝=光滑近景Mip0, 绿黄=中景过滤, 橙红=高方差远景）
        float t = clamp(sqrt(totalSlopeVar.x + totalSlopeVar.y) * 3.8, 0.0, 1.0);
        vec3 heat = mix(vec3(0.05, 0.16, 0.58), vec3(0.08, 0.86, 0.55), smoothstep(0.0, 0.36, t));
        heat = mix(heat, vec3(1.0, 0.86, 0.14), smoothstep(0.34, 0.64, t));
        heat = mix(heat, vec3(1.0, 0.18, 0.08), smoothstep(0.62, 0.94, t));
        if (uUseVarianceMip == 0) heat = vec3(0.05, 0.16, 0.58);
        fragColor = vec4(linearToSRGB(heat), 1.0);
        return;
    } else if (uDebugMode == 3) {
        // 雅可比波尖挤压 & 白沫累积可视化（青=拉伸波谷, 白=折叠白沫）
        float comp = clamp(1.0 - minJ, 0.0, 1.0);
        vec3 col = mix(vec3(0.04, 0.24, 0.36), vec3(0.95, 0.38, 0.12), comp);
        col = mix(col, vec3(0.98, 0.99, 1.0), foamMask);
        fragColor = vec4(linearToSRGB(col), 1.0);
        return;
    } else if (uDebugMode == 4) {
        // 四级联能量贡献分层着色（红=C0巨浪, 橙=C1中浪, 绿=C2碎浪, 青蓝=C3微浪）
        vec3 cEnergy = vec3(0.0);
        float e0 = length(s0.xy);
        float e1 = length(s1.xy);
        float e2 = length(s2.xy);
        float e3 = length(s3.xy);
        cEnergy += vec3(0.95, 0.22, 0.22) * clamp(e0 * 3.0, 0.0, 1.0);
        cEnergy += vec3(0.96, 0.68, 0.15) * clamp(e1 * 2.6, 0.0, 1.0);
        cEnergy += vec3(0.18, 0.88, 0.44) * clamp(e2 * 2.2, 0.0, 1.0);
        cEnergy += vec3(0.15, 0.68, 1.00) * clamp(e3 * 1.9, 0.0, 1.0);
        fragColor = vec4(linearToSRGB(clamp(cEnergy * 0.65, 0.0, 1.0)), 1.0);
        return;
    }

    // ---- 物理海洋光照计算 ----
    float NdotV = clamp(dot(N, V), 0.002, 1.0);
    float NdotL = max(dot(N, L), 0.0);
    float sunVis = smoothstep(-0.04, 0.08, L.y);

    // 建立局部正交切线基（供各向异性 GGX 阳光道使用）
    vec3 T = normalize(vec3(1.0, 0.0, 0.0) - N * N.x);
    vec3 B = normalize(cross(N, T));

    // 水体 IOR 1.333 -> F0 = 0.02，结合等效粗糙度抑制远景掠射白边
    const float F0 = 0.02;
    float fresnel = F0 + (max(1.0 - roughEff * 0.55, F0) - F0) * pow(1.0 - NdotV, 5.0);
    fresnel = clamp(fresnel, 0.02, 0.96);

    // 1. 反射天空（采样同一解析大气函数，与天空圆盘和云层无缝一致）
    vec3 R = reflect(-V, N);
    R.y = max(R.y, 0.004);
    vec3 skyReflect = evalSky(
        R,
        L,
        uZenithColor,
        uHorizonColor,
        uSunColor,
        uSunIntensity,
        uCloudDensity,
        uTime,
        false
    );
    // 粗糙表面略微向天顶柔化反射对比（模拟微表面多方向反射积分）
    vec3 avgSky = mix(uHorizonColor, uZenithColor, 0.42);
    skyReflect = mix(skyReflect, avgSky, smoothstep(0.08, 0.55, roughEff) * 0.55);

    // 2. 各向异性 GGX 太阳直反射（波光粼粼的阳光道）
    vec3 H = normalize(V + L);
    float NdotH = max(dot(N, H), 0.0);
    float TdotH = dot(T, H);
    float BdotH = dot(B, H);
    float TdotV = dot(T, V);
    float BdotV = dot(B, V);
    float TdotL = dot(T, L);
    float BdotL = dot(B, L);
    float VdotH = max(dot(V, H), 0.0);

    float Fspec = F0 + (1.0 - F0) * pow(1.0 - VdotH, 5.0);
    float D = dGGXAniso(NdotH, TdotH, BdotH, ax, az);
    float Vis = visSmithGGXAniso(NdotV, NdotL, TdotV, BdotV, TdotL, BdotL, ax, az);
    // 软压缩阳光道过曝核心，保留层次丰富的金碎闪光
    vec3 rawSpec = vec3(D * Vis * Fspec * NdotL * 0.92);
    rawSpec = rawSpec / (1.0 + rawSpec * 0.085);
    vec3 sunSpec = uSunColor * uSunIntensity * sunVis * rawSpec;

    // 3. 深水吸收与次表面散射透光（SSS：收束在尖锐浪峰边缘，避免宽缓波面出现圆形绿斑）
    float crestHeight = smoothstep(0.15, 3.2, vWaveHeight);
    float thinCrest = pow(clamp((1.0 - minJ) * 1.15 + crestHeight * 0.52, 0.0, 1.0), 1.55);
    vec3 lightBent = normalize(L + N * 0.48);
    float backScatter = pow(clamp(dot(V, -lightBent), 0.0, 1.0), 4.0);
    float wrapSun = clamp((dot(N, L) + 0.45) / 1.45, 0.0, 1.0);

    // 结合天顶蓝环境光与波峰透射，让背光波谷呈深邃宝石蓝，迎光浪尖透出翡翠青
    float skyAmbient = clamp(0.45 + 0.55 * N.y, 0.0, 1.0);
    vec3 waterBody = mix(uDeepColor, uShallowColor, crestHeight * 0.48 + thinCrest * 0.22);
    vec3 ambientIrr = mix(uHorizonColor * 0.65, uZenithColor * 1.65, 0.62) * (0.48 + 0.42 * skyAmbient);
    vec3 sunDiffuse = uSunColor * uSunIntensity * sunVis * (wrapSun * 0.22);

    vec3 sss = uScatterColor * uSunColor * uSunIntensity * sunVis * (
        backScatter * thinCrest * 1.15 +
        pow(crestHeight, 2.2) * (0.14 + 0.34 * wrapSun) * (0.55 + 0.45 * (1.0 - NdotV))
    );

    // 近景轻微内部焦散闪动质感
    float causticFade = 1.0 - smoothstep(15.0, 110.0, vDist);
    if (causticFade > 0.01) {
        float c1 = valueNoise(vRestXZ * 0.9 + vec2(uTime * 0.35, -uTime * 0.2));
        float c2 = valueNoise(vRestXZ * 1.5 - vec2(uTime * 0.22, uTime * 0.31));
        float caust = pow(clamp(c1 * c2 * 2.2, 0.0, 1.0), 3.0) * causticFade * crestHeight;
        sss += uScatterColor * uSunColor * uSunIntensity * sunVis * caust * 0.35;
    }

    vec3 refractCol = waterBody * (ambientIrr + sunDiffuse) + sss;

    // 菲涅尔能量守恒混合反射与折射
    vec3 color = mix(refractCol, skyReflect, fresnel) + sunSpec;

    // 4. 白沫光照（受阳光漫射 + 天光柔和环境照明 + 微弱逆光透亮）
    if (foamMask > 0.001) {
        vec3 foamAlbedo = vec3(0.84, 0.90, 0.94);
        vec3 foamLight = ambientIrr * 0.95 + uSunColor * uSunIntensity * sunVis * (0.58 * max(dot(N, L), 0.18) + 0.15);
        vec3 foamColor = foamAlbedo * foamLight;
        color = mix(color, foamColor, foamMask * 0.92);
    }

    // 5. 海天一色空气透视（严格采用与天空穹顶相同的视线方向，彻底消除地平线接缝）
    vec3 horizonDir = normalize(vec3(-V.x, max(-V.y, 0.0), -V.z));
    vec3 fogColor = evalSky(
        horizonDir,
        L,
        uZenithColor,
        uHorizonColor,
        uSunColor,
        uSunIntensity,
        uCloudDensity,
        uTime,
        false
    );
    float fogAmount = 1.0 - exp(-pow(vDist * 0.00056, 1.38));
    fogAmount = clamp(max(fogAmount, smoothstep(2200.0, 3650.0, vDist)), 0.0, 1.0);
    color = mix(color, fogColor, fogAmount);

    vec3 mapped = linearToSRGB(acesToneMap(color * uExposure));
    fragColor = vec4(mapped, 1.0);
}
`;
