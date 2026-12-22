// 天空穹顶渲染着色器（与海洋反射共享 evalSky 函数）

import { SKY_GLSL } from './common.js';

export const SKY_VERT = /* glsl */ `
precision highp float;

out vec3 vWorldDir;

void main() {
    vWorldDir = position;
    vec4 mvPos = modelViewMatrix * vec4(position, 1.0);
    gl_Position = projectionMatrix * mvPos;
}
`;

export const SKY_FRAG = /* glsl */ `
precision highp float;

in vec3 vWorldDir;
out vec4 fragColor;

uniform vec3 uSunDir;
uniform vec3 uZenithColor;
uniform vec3 uHorizonColor;
uniform vec3 uSunColor;
uniform float uSunIntensity;
uniform float uCloudDensity;
uniform float uTime;
uniform float uExposure;

${SKY_GLSL}

void main() {
    vec3 dir = normalize(vWorldDir);
    vec3 sky = evalSky(
        dir,
        uSunDir,
        uZenithColor,
        uHorizonColor,
        uSunColor,
        uSunIntensity,
        uCloudDensity,
        uTime,
        true
    );
    vec3 mapped = linearToSRGB(acesToneMap(sky * uExposure));
    fragColor = vec4(mapped, 1.0);
}
`;
