// Stockham Auto-Sort Radix-2 GPU IFFT（MRT 双附件并行）
// + 空间场组装（位移、雅可比矩阵、精确挤压斜率与二阶矩）+ 持久泡沫衰减 + 法线 MipMap

import { COMMON_MATH_GLSL } from './common.js';

export const FFT_BUTTERFLY_FRAG = /* glsl */ `
precision highp float;
precision highp int;

layout(location = 0) out vec4 out0;
layout(location = 1) out vec4 out1;

uniform sampler2D uIn0;
uniform sampler2D uIn1;
uniform int uResolution;
uniform int uHalfSize;     // 当前碟形阶段半跨度: 1, 2, 4, ..., N/2
uniform int uDirection;    // 0 = 水平行变换 (X), 1 = 垂直列变换 (Z)

${COMMON_MATH_GLSL}

void main() {
    ivec2 coord = ivec2(gl_FragCoord.xy);
    int idx = (uDirection == 0) ? coord.x : coord.y;

    int subN   = uHalfSize << 1;
    int group  = idx / subN;
    int subIdx = idx - group * subN;
    int top    = subIdx & (uHalfSize - 1);

    int i0 = group * uHalfSize + top;
    int i1 = i0 + (uResolution >> 1);

    ivec2 c0 = (uDirection == 0) ? ivec2(i0, coord.y) : ivec2(coord.x, i0);
    ivec2 c1 = (uDirection == 0) ? ivec2(i1, coord.y) : ivec2(coord.x, i1);

    // 逆傅里叶变换旋转因子 W = exp(+i * 2*PI * subIdx / subN)
    float angle = TAU * float(subIdx) / float(subN);
    vec2 twiddle = vec2(cos(angle), sin(angle));

    vec4 a0 = texelFetch(uIn0, c0, 0);
    vec4 b0 = texelFetch(uIn0, c1, 0);
    vec4 a1 = texelFetch(uIn1, c0, 0);
    vec4 b1 = texelFetch(uIn1, c1, 0);

    out0 = vec4(
        a0.xy + cMul(twiddle, b0.xy),
        a0.zw + cMul(twiddle, b0.zw)
    );
    out1 = vec4(
        a1.xy + cMul(twiddle, b1.xy),
        a1.zw + cMul(twiddle, b1.zw)
    );
}
`;

// 将 IFFT 结果组装为可硬件线性过滤 + MipMap 的两张核心贴图：
// - outDisp  : (Dx * lambda, h, Dz * lambda, Jacobian)
// - outSlope : (sx, sz, sx^2, sz^2) —— 保留一阶斜率与二阶矩，支持精确方差法线 MipMap！
export const ASSEMBLE_MAPS_FRAG = /* glsl */ `
precision highp float;
precision highp int;

layout(location = 0) out vec4 outDisp;
layout(location = 1) out vec4 outSlope;

uniform sampler2D uField0;
uniform sampler2D uField1;
uniform float uChoppiness;

void main() {
    ivec2 coord = ivec2(gl_FragCoord.xy);

    // 频域以 N/2 为零频中心，需乘以 (-1)^(x+z) 棋盘格符号还原空间相位
    float signFix = (((coord.x + coord.y) & 1) == 0) ? 1.0 : -1.0;

    vec4 f0 = texelFetch(uField0, coord, 0) * signFix;
    vec4 f1 = texelFetch(uField1, coord, 0) * signFix;

    // 解包全部 8 个实值场
    float h      = f0.x;
    float Dx     = f0.y;
    float Dz     = f0.z;
    float dhdx   = f0.w;
    float dhdz   = f1.x;
    float dDxdx  = f1.y;
    float dDzdz  = f1.z;
    float dDxdz  = f1.w;

    float lam = uChoppiness;

    // 水平挤压位移
    vec2 dispXZ = vec2(Dx, Dz) * lam;

    // 精确 2D 雅可比矩阵 J = [[Jxx, Jxz], [Jxz, Jzz]]
    float jxx = 1.0 + lam * dDxdx;
    float jzz = 1.0 + lam * dDzdz;
    float jxz = lam * dDxdz;
    float jacobian = jxx * jzz - jxz * jxz;

    // 由切向量叉乘 T_v × T_u 直接推出挤压后的精确表面法线
    //   T_u = (jxx, dhdx, jxz),  T_v = (jxz, dhdz, jzz)
    //   N_x = -dhdx * jzz + dhdz * jxz
    //   N_z = -dhdz * jxx + dhdx * jxz
    //   N_y = jacobian
    float nx = -dhdx * jzz + dhdz * jxz;
    float nz = -dhdz * jxx + dhdx * jxz;
    float nySafe = max(jacobian, 0.24); // 防止极端折叠时法线翻转或除以 0

    // 转换到斜率空间 (sx = -Nx/Ny, sz = -Nz/Ny) 并安全钳位，保证 FP16 下 sx^2 不溢出
    vec2 slope = clamp(vec2(-nx, -nz) / nySafe, vec2(-6.0), vec2(6.0));
    vec2 slopeSq = slope * slope;

    outDisp  = vec4(dispXZ.x, h, dispXZ.y, jacobian);
    outSlope = vec4(slope.x, slope.y, slopeSq.x, slopeSq.y);
}
`;

// 独立的 Ping-Pong 持续白沫更新 Pass（避免读写同一张纹理触发 WebGL 反馈循环）
export const FOAM_UPDATE_FRAG = /* glsl */ `
precision highp float;
precision highp int;

layout(location = 0) out vec4 outFoam;

uniform sampler2D uField1;
uniform sampler2D uPrevFoam;
uniform float uChoppiness;
uniform float uFoamBias;
uniform float uFoamDecay;
uniform float uDeltaTime;
uniform float uCascadeFoamWeight;

void main() {
    ivec2 coord = ivec2(gl_FragCoord.xy);
    float signFix = (((coord.x + coord.y) & 1) == 0) ? 1.0 : -1.0;

    vec4 f1 = texelFetch(uField1, coord, 0) * signFix;
    float dDxdx = f1.y;
    float dDzdz = f1.z;
    float dDxdz = f1.w;

    float lam = uChoppiness;
    float jxx = 1.0 + lam * dDxdx;
    float jzz = 1.0 + lam * dDzdz;
    float jxz = lam * dDxdz;
    float jacobian = jxx * jzz - jxz * jxz;

    // 雅可比折叠触发白沫（波峰挤压越剧烈，J 越小，白沫越厚）
    float instantFoam = clamp((-jacobian + uFoamBias) * 2.1, 0.0, 1.0) * uCascadeFoamWeight;
    float prevF = texelFetch(uPrevFoam, coord, 0).r;
    float decayed = max(prevF - uDeltaTime * uFoamDecay, 0.0);
    float foam = clamp(max(decayed, instantFoam), 0.0, 1.0);

    // 计算 2D 雅可比最小特征值（捕捉单向尖锐挤压波脊）
    float trace = jxx + jzz;
    float disc = sqrt(max((jxx - jzz) * (jxx - jzz) + 4.0 * jxz * jxz, 0.0));
    float minEig = 0.5 * (trace - disc);
    float ridgeFoam = clamp((-minEig + uFoamBias + 0.14) * 1.85, 0.0, 1.0) * uCascadeFoamWeight;

    outFoam = vec4(foam, instantFoam, ridgeFoam, 1.0);
}
`;
