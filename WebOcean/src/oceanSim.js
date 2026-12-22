import * as THREE from 'three';
import { FULLSCREEN_VERT } from './shaders/common.js';
import { INIT_SPECTRUM_FRAG, EVOLVE_SPECTRUM_FRAG } from './shaders/spectrum.js';
import { FFT_BUTTERFLY_FRAG, ASSEMBLE_MAPS_FRAG, FOAM_UPDATE_FRAG } from './shaders/fft.js';

// 四级联互质周期（米）：避免不同层级波浪周期重叠产生网格感平铺
export const CASCADE_CONFIGS = [
    {
        name: 'C0 巨浪/涌浪',
        length: 437.0,
        cutLow: 0.0001,
        cutHigh: 0.35,
        shortWaveFade: 0.02,
        choppinessScale: 1.05,
        foamWeight: 0.88,
        seed: 101.0,
    },
    {
        name: 'C1 大中风浪',
        length: 113.0,
        cutLow: 0.35,
        cutHigh: 1.40,
        shortWaveFade: 0.02,
        choppinessScale: 1.0,
        foamWeight: 1.0,
        seed: 211.0,
    },
    {
        name: 'C2 中小碎浪',
        length: 29.0,
        cutLow: 1.40,
        cutHigh: 5.50,
        shortWaveFade: 0.02,
        choppinessScale: 0.90,
        foamWeight: 0.78,
        seed: 307.0,
    },
    {
        name: 'C3 毛细微浪',
        length: 7.3,
        cutLow: 5.50,
        cutHigh: 76.0,
        shortWaveFade: 0.024,
        choppinessScale: 0.62,
        foamWeight: 0.38,
        seed: 409.0,
    },
];

function createComputeMaterial(fragmentShader, uniforms) {
    return new THREE.RawShaderMaterial({
        glslVersion: THREE.GLSL3,
        vertexShader: FULLSCREEN_VERT,
        fragmentShader,
        uniforms,
        depthTest: false,
        depthWrite: false,
    });
}

export class FourCascadeFFTOcean {
    constructor(renderer, resolution = 256) {
        this.renderer = renderer;
        this.resolution = resolution;
        this.logN = Math.log2(resolution) | 0;
        if ((1 << this.logN) !== resolution) {
            throw new Error(`FFT 分辨率必须是 2 的幂次，当前为: ${resolution}`);
        }

        const gl = renderer.getContext();
        const hasFloatRT = Boolean(gl.getExtension('EXT_color_buffer_float'));
        const hasHalfFloatRT = Boolean(gl.getExtension('EXT_color_buffer_half_float'));
        if (!hasFloatRT && !hasHalfFloatRT) {
            throw new Error('当前 WebGL2 环境不支持浮点离屏渲染目标 (EXT_color_buffer_float)。');
        }

        // 频谱与蝶形 FFT 优先使用 32-bit 浮点保证最高数值精度（全部使用 texelFetch，无需线性过滤）
        this.fftType = hasFloatRT ? THREE.FloatType : THREE.HalfFloatType;
        // 最终位移 / 斜率方差 / 白沫贴图使用 FP16，原生支持 WebGL2 三线性 + 各向异性 MipMap
        this.mapType = THREE.HalfFloatType;
        this.maxAnisotropy = Math.min(renderer.capabilities.getMaxAnisotropy(), 16);

        this.quadScene = new THREE.Scene();
        this.quadCam = new THREE.OrthographicCamera(-1, 1, 1, -1, 0, 1);
        this.quadGeom = new THREE.PlaneGeometry(2, 2);
        this.quadMesh = new THREE.Mesh(this.quadGeom);
        this.quadMesh.frustumCulled = false;
        this.quadScene.add(this.quadMesh);

        this.spectrumDirty = true;
        this.simTime = 0.0;

        this.initMaterials();
        this.cascades = CASCADE_CONFIGS.map((cfg) => this.createCascadeTargets(cfg));
        this.clearFoamBuffers();
    }

    initMaterials() {
        this.initSpecMat = createComputeMaterial(INIT_SPECTRUM_FRAG, {
            uResolution: { value: this.resolution },
            uLengthScale: { value: 100.0 },
            uWindSpeed: { value: 14.5 },
            uWindAngle: { value: 0.6 },
            uDepth: { value: 500.0 },
            uCutLow: { value: 0.0 },
            uCutHigh: { value: 100.0 },
            uSwell: { value: 0.42 },
            uShortWaveFade: { value: 0.02 },
            uCascadeSeed: { value: 101.0 },
            uAmpScale: { value: 1.0 },
        });

        this.evolveMat = createComputeMaterial(EVOLVE_SPECTRUM_FRAG, {
            uH0Tex: { value: null },
            uResolution: { value: this.resolution },
            uLengthScale: { value: 100.0 },
            uDepth: { value: 500.0 },
            uTime: { value: 0.0 },
        });

        this.butterflyMat = createComputeMaterial(FFT_BUTTERFLY_FRAG, {
            uIn0: { value: null },
            uIn1: { value: null },
            uResolution: { value: this.resolution },
            uHalfSize: { value: 1 },
            uDirection: { value: 0 },
        });

        this.assembleMat = createComputeMaterial(ASSEMBLE_MAPS_FRAG, {
            uField0: { value: null },
            uField1: { value: null },
            uChoppiness: { value: 1.2 },
        });

        this.foamMat = createComputeMaterial(FOAM_UPDATE_FRAG, {
            uField1: { value: null },
            uPrevFoam: { value: null },
            uChoppiness: { value: 1.2 },
            uFoamBias: { value: 0.52 },
            uFoamDecay: { value: 0.34 },
            uDeltaTime: { value: 0.016 },
            uCascadeFoamWeight: { value: 1.0 },
        });
    }

    createCascadeTargets(cfg) {
        const N = this.resolution;

        // 静态初始频谱 h0(k) 与 h0*(-k)
        const h0RT = new THREE.WebGLRenderTarget(N, N, {
            type: this.fftType,
            format: THREE.RGBAFormat,
            minFilter: THREE.NearestFilter,
            magFilter: THREE.NearestFilter,
            wrapS: THREE.ClampToEdgeWrapping,
            wrapT: THREE.ClampToEdgeWrapping,
            depthBuffer: false,
            stencilBuffer: false,
            generateMipmaps: false,
        });

        // 2 个双附件 MRT Ping-Pong 目标用于同时执行全部 8 个实值场的 Stockham IFFT
        const makeFftRT = () => new THREE.WebGLRenderTarget(N, N, {
            count: 2,
            type: this.fftType,
            format: THREE.RGBAFormat,
            minFilter: THREE.NearestFilter,
            magFilter: THREE.NearestFilter,
            wrapS: THREE.ClampToEdgeWrapping,
            wrapT: THREE.ClampToEdgeWrapping,
            depthBuffer: false,
            stencilBuffer: false,
            generateMipmaps: false,
        });
        const fftRT = [makeFftRT(), makeFftRT()];

        // 最终组装 MRT: [0] = 位移 + Jacobian, [1] = 斜率 + 斜率二阶矩（自动生成三线性各向异性 MipMap）
        const assembleRT = new THREE.WebGLRenderTarget(N, N, {
            count: 2,
            type: this.mapType,
            format: THREE.RGBAFormat,
            minFilter: THREE.LinearMipmapLinearFilter,
            magFilter: THREE.LinearFilter,
            wrapS: THREE.RepeatWrapping,
            wrapT: THREE.RepeatWrapping,
            depthBuffer: false,
            stencilBuffer: false,
            generateMipmaps: true,
        });
        assembleRT.textures[0].anisotropy = this.maxAnisotropy;
        assembleRT.textures[1].anisotropy = this.maxAnisotropy;

        // 持久白沫 Ping-Pong（自动生成 MipMap 避免远景颗粒闪烁）
        const makeFoamRT = () => {
            const rt = new THREE.WebGLRenderTarget(N, N, {
                type: this.mapType,
                format: THREE.RGBAFormat,
                minFilter: THREE.LinearMipmapLinearFilter,
                magFilter: THREE.LinearFilter,
                wrapS: THREE.RepeatWrapping,
                wrapT: THREE.RepeatWrapping,
                depthBuffer: false,
                stencilBuffer: false,
                generateMipmaps: true,
            });
            rt.texture.anisotropy = this.maxAnisotropy;
            return rt;
        };
        const foamRT = [makeFoamRT(), makeFoamRT()];

        return {
            cfg,
            h0RT,
            fftRT,
            assembleRT,
            foamRT,
            foamReadIdx: 0,
            latestFoamTex: foamRT[0].texture,
        };
    }

    clearFoamBuffers() {
        const prevTarget = this.renderer.getRenderTarget();
        const prevClearColor = new THREE.Color();
        this.renderer.getClearColor(prevClearColor);
        const prevAlpha = this.renderer.getClearAlpha();

        this.renderer.setClearColor(0x000000, 0.0);
        for (const c of this.cascades) {
            for (const rt of c.foamRT) {
                this.renderer.setRenderTarget(rt);
                this.renderer.clear(true, false, false);
            }
        }
        this.renderer.setClearColor(prevClearColor, prevAlpha);
        this.renderer.setRenderTarget(prevTarget);
    }

    markSpectrumDirty() {
        this.spectrumDirty = true;
    }

    renderQuad(material, target) {
        this.quadMesh.material = material;
        this.renderer.setRenderTarget(target);
        this.renderer.render(this.quadScene, this.quadCam);
    }

    update(params, dt) {
        const clampedDt = Math.min(Math.max(dt, 0.0), 0.05);
        this.simTime += clampedDt;

        const prevTarget = this.renderer.getRenderTarget();
        const prevAutoClear = this.renderer.autoClear;
        this.renderer.autoClear = false;

        const windRad = THREE.MathUtils.degToRad(params.windAngleDeg);

        // 1. 仅当风速/风向/涌浪等频谱参数变化时重建四级联静态初始谱 h0(k)
        if (this.spectrumDirty) {
            for (const c of this.cascades) {
                const u = this.initSpecMat.uniforms;
                u.uLengthScale.value = c.cfg.length;
                u.uWindSpeed.value = params.windSpeed;
                u.uWindAngle.value = windRad;
                u.uDepth.value = params.depth;
                u.uCutLow.value = c.cfg.cutLow;
                u.uCutHigh.value = c.cfg.cutHigh;
                u.uSwell.value = params.swell;
                u.uShortWaveFade.value = c.cfg.shortWaveFade;
                u.uCascadeSeed.value = c.cfg.seed;
                u.uAmpScale.value = 1.0;
                this.renderQuad(this.initSpecMat, c.h0RT);
            }
            this.spectrumDirty = false;
        }

        // 2. 每帧对四级联分别执行：时间演化+复数旋转 -> Stockham 2D IFFT -> 位移/斜率方差组装 -> 白沫更新
        for (const c of this.cascades) {
            const cfg = c.cfg;

            // (a) 频域时间演化与 8 通道复数旋转打包
            const eu = this.evolveMat.uniforms;
            eu.uH0Tex.value = c.h0RT.texture;
            eu.uLengthScale.value = cfg.length;
            eu.uDepth.value = params.depth;
            eu.uTime.value = this.simTime;
            this.renderQuad(this.evolveMat, c.fftRT[0]);

            // (b) Stockham Auto-Sort 2D IFFT（先水平 X，再垂直 Z，无需位反转）
            let srcIdx = 0;
            const bu = this.butterflyMat.uniforms;
            for (let dir = 0; dir <= 1; dir++) {
                bu.uDirection.value = dir;
                for (let stage = 0; stage < this.logN; stage++) {
                    const dstIdx = 1 - srcIdx;
                    bu.uHalfSize.value = 1 << stage;
                    bu.uIn0.value = c.fftRT[srcIdx].textures[0];
                    bu.uIn1.value = c.fftRT[srcIdx].textures[1];
                    this.renderQuad(this.butterflyMat, c.fftRT[dstIdx]);
                    srcIdx = dstIdx;
                }
            }

            const finalFft = c.fftRT[srcIdx];
            const effectiveChop = params.choppiness * cfg.choppinessScale;

            // (c) 组装位移/雅可比 + 斜率与二阶矩（硬件生成 MipMap）
            const au = this.assembleMat.uniforms;
            au.uField0.value = finalFft.textures[0];
            au.uField1.value = finalFft.textures[1];
            au.uChoppiness.value = effectiveChop;
            this.renderQuad(this.assembleMat, c.assembleRT);

            // (d) 独立 Ping-Pong 持续白沫更新
            const readIdx = c.foamReadIdx;
            const writeIdx = 1 - readIdx;
            const fu = this.foamMat.uniforms;
            fu.uField1.value = finalFft.textures[1];
            fu.uPrevFoam.value = c.foamRT[readIdx].texture;
            fu.uChoppiness.value = effectiveChop;
            fu.uFoamBias.value = params.foamBias;
            fu.uFoamDecay.value = params.foamDecay;
            fu.uDeltaTime.value = clampedDt;
            fu.uCascadeFoamWeight.value = cfg.foamWeight;
            this.renderQuad(this.foamMat, c.foamRT[writeIdx]);

            c.foamReadIdx = writeIdx;
            c.latestFoamTex = c.foamRT[writeIdx].texture;
        }

        // 切回原渲染目标时会触发最后一张 foamRT 的 mipmap 更新
        this.renderer.setRenderTarget(prevTarget);
        this.renderer.autoClear = prevAutoClear;
    }

    getDispTextures() {
        return this.cascades.map((c) => c.assembleRT.textures[0]);
    }

    getSlopeTextures() {
        return this.cascades.map((c) => c.assembleRT.textures[1]);
    }

    getFoamTextures() {
        return this.cascades.map((c) => c.latestFoamTex);
    }

    dispose() {
        for (const c of this.cascades) {
            c.h0RT.dispose();
            c.fftRT[0].dispose();
            c.fftRT[1].dispose();
            c.assembleRT.dispose();
            c.foamRT[0].dispose();
            c.foamRT[1].dispose();
        }
        this.initSpecMat.dispose();
        this.evolveMat.dispose();
        this.butterflyMat.dispose();
        this.assembleMat.dispose();
        this.foamMat.dispose();
        this.quadGeom.dispose();
    }
}
