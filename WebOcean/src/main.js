import * as THREE from 'three';
import { OrbitControls } from '../vendor/three/OrbitControls.js';
import { FourCascadeFFTOcean, CASCADE_CONFIGS } from './oceanSim.js';
import { OCEAN_VERT, OCEAN_FRAG } from './shaders/ocean.js';
import { SKY_VERT, SKY_FRAG } from './shaders/sky.js';

const PRESETS = {
    golden: {
        label: '黄金午后',
        sunElevation: 16,
        sunAzimuth: 160,
        zenithColor: '#0c3b7a',
        horizonColor: '#e2b584',
        sunColor: '#ffd49b',
        sunIntensity: 2.65,
        cloudDensity: 0.48,
        exposure: 0.90,
        deepColor: '#011329',
        shallowColor: '#054466',
        scatterColor: '#17b5aa',
        windSpeed: 15.0,
        swell: 0.44,
        choppiness: 1.34,
    },
    noon: {
        label: '晴朗正午',
        sunElevation: 52,
        sunAzimuth: 148,
        zenithColor: '#0d4e9e',
        horizonColor: '#98c7ea',
        sunColor: '#fff6e8',
        sunIntensity: 2.55,
        cloudDensity: 0.42,
        exposure: 0.88,
        deepColor: '#011b38',
        shallowColor: '#05638c',
        scatterColor: '#20c4ba',
        windSpeed: 13.0,
        swell: 0.36,
        choppiness: 1.22,
    },
    storm: {
        label: '烈风夕阳',
        sunElevation: 8,
        sunAzimuth: 168,
        zenithColor: '#10203a',
        horizonColor: '#c96f4a',
        sunColor: '#ff9658',
        sunIntensity: 2.95,
        cloudDensity: 0.78,
        exposure: 0.96,
        deepColor: '#010d1b',
        shallowColor: '#052c40',
        scatterColor: '#19998d',
        windSpeed: 20.0,
        swell: 0.56,
        choppiness: 1.52,
    },
    night: {
        label: '月夜涛声',
        sunElevation: 24,
        sunAzimuth: 158,
        zenithColor: '#040a18',
        horizonColor: '#162944',
        sunColor: '#a7c6ff',
        sunIntensity: 1.5,
        cloudDensity: 0.28,
        exposure: 1.18,
        deepColor: '#010811',
        shallowColor: '#062038',
        scatterColor: '#287ea6',
        windSpeed: 13.5,
        swell: 0.48,
        choppiness: 1.22,
    },
};

const DEFAULT_PARAMS = {
    preset: 'golden',
    windSpeed: 15.0,
    windAngleDeg: 36,
    swell: 0.44,
    depth: 500,
    choppiness: 1.34,
    heightScale: 1.0,
    foamBias: 0.72,
    foamDecay: 0.28,
    foamStrength: 1.18,
    sunElevation: 16,
    sunAzimuth: 160,
    useVarianceMip: true,
    normalVarianceScale: 1.0,
    baseRoughness: 0.032,
    debugMode: 0,
    paused: false,
    timeScale: 1.0,
    cascadeEnabled: [true, true, true, true],
};

function createRadialOceanGeometry(radialSegs = 200, angularSegs = 256, maxRadius = 2800) {
    const positions = [];
    const indices = [];

    // 圆心顶点
    positions.push(0, 0, 0);

    // 指数非均匀径向环：近处极密（~0.2m）保证尖峰清晰，远处平滑延展至海天交界
    for (let r = 1; r <= radialSegs; r++) {
        const t = r / radialSegs;
        const radius = maxRadius * (0.015 * t + 0.985 * Math.pow(t, 3.6));
        for (let a = 0; a < angularSegs; a++) {
            const theta = (a / angularSegs) * Math.PI * 2.0;
            positions.push(Math.cos(theta) * radius, 0, Math.sin(theta) * radius);
        }
    }

    // 第 1 环扇形连接圆心
    for (let a = 0; a < angularSegs; a++) {
        const nextA = (a + 1) % angularSegs;
        indices.push(0, 1 + nextA, 1 + a);
    }

    // 外圈四边形网格
    for (let r = 1; r < radialSegs; r++) {
        const ringStart = 1 + (r - 1) * angularSegs;
        const nextRingStart = 1 + r * angularSegs;
        for (let a = 0; a < angularSegs; a++) {
            const nextA = (a + 1) % angularSegs;
            const i0 = ringStart + a;
            const i1 = ringStart + nextA;
            const i2 = nextRingStart + a;
            const i3 = nextRingStart + nextA;
            indices.push(i0, i1, i3);
            indices.push(i0, i3, i2);
        }
    }

    const geom = new THREE.BufferGeometry();
    geom.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
    geom.setIndex(indices);
    return geom;
}

function sunAnglesToDir(elevDeg, azimDeg, outVec) {
    const elev = THREE.MathUtils.degToRad(elevDeg);
    const azim = THREE.MathUtils.degToRad(azimDeg);
    const cosE = Math.cos(elev);
    return outVec.set(
        Math.sin(azim) * cosE,
        Math.sin(elev),
        Math.cos(azim) * cosE
    ).normalize();
}

function hexToLinearVec3(hex) {
    const c = new THREE.Color(hex);
    return new THREE.Vector3(c.r, c.g, c.b);
}

function showError(msg) {
    const el = document.getElementById('error-banner');
    if (el) {
        el.textContent = msg;
        el.hidden = false;
    }
    console.error(msg);
}

function init() {
    const container = document.getElementById('canvas-wrap');
    const params = structuredClone(DEFAULT_PARAMS);

    const renderer = new THREE.WebGLRenderer({
        antialias: true,
        powerPreference: 'high-performance',
    });
    if (!renderer.capabilities.isWebGL2) {
        showError('需要 WebGL2 浏览器环境才能运行四级联 GPU FFT 海洋模拟。');
        return;
    }
    renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
    renderer.setSize(window.innerWidth, window.innerHeight);
    // 我们在海洋/天空着色器中统一执行 ACESFilmic 与线性->sRGB，确保海天颜色绝对一致
    renderer.toneMapping = THREE.NoToneMapping;
    renderer.outputColorSpace = THREE.LinearSRGBColorSpace;
    container.appendChild(renderer.domElement);

    const scene = new THREE.Scene();
    const camera = new THREE.PerspectiveCamera(50, window.innerWidth / window.innerHeight, 0.25, 8500);
    camera.position.set(0, 7.6, 34);

    const controls = new OrbitControls(camera, renderer.domElement);
    controls.target.set(0, 1.5, -18);
    controls.enableDamping = true;
    controls.dampingFactor = 0.06;
    controls.minDistance = 6;
    controls.maxDistance = 420;
    controls.maxPolarAngle = Math.PI * 0.486;
    controls.update();

    let sim;
    try {
        sim = new FourCascadeFFTOcean(renderer, 256);
    } catch (err) {
        showError(err.message || String(err));
        return;
    }

    const sunDir = sunAnglesToDir(params.sunElevation, params.sunAzimuth, new THREE.Vector3());
    const presetData = PRESETS[params.preset];

    // 共享大气天空穹顶
    const skyMat = new THREE.ShaderMaterial({
        glslVersion: THREE.GLSL3,
        vertexShader: SKY_VERT,
        fragmentShader: SKY_FRAG,
        side: THREE.BackSide,
        depthWrite: false,
        uniforms: {
            uSunDir: { value: sunDir.clone() },
            uZenithColor: { value: hexToLinearVec3(presetData.zenithColor) },
            uHorizonColor: { value: hexToLinearVec3(presetData.horizonColor) },
            uSunColor: { value: hexToLinearVec3(presetData.sunColor) },
            uSunIntensity: { value: presetData.sunIntensity },
            uCloudDensity: { value: presetData.cloudDensity },
            uTime: { value: 0 },
            uExposure: { value: presetData.exposure },
        },
    });
    const skyMesh = new THREE.Mesh(new THREE.SphereGeometry(6200, 48, 28), skyMat);
    skyMesh.frustumCulled = false;
    scene.add(skyMesh);

    // 海洋径向网格与着色器（外半径延伸至 3900m 配合精确空气透视彻底隐藏海平线边）
    const oceanGeom = createRadialOceanGeometry(200, 256, 3900);
    const oceanMat = new THREE.ShaderMaterial({
        glslVersion: THREE.GLSL3,
        vertexShader: OCEAN_VERT,
        fragmentShader: OCEAN_FRAG,
        side: THREE.FrontSide,
        uniforms: {
            uDisp0: { value: null },
            uDisp1: { value: null },
            uDisp2: { value: null },
            uDisp3: { value: null },
            uSlope0: { value: null },
            uSlope1: { value: null },
            uSlope2: { value: null },
            uSlope3: { value: null },
            uFoam0: { value: null },
            uFoam1: { value: null },
            uFoam2: { value: null },
            uFoam3: { value: null },
            uCascadeLengths: {
                value: new THREE.Vector4(
                    CASCADE_CONFIGS[0].length,
                    CASCADE_CONFIGS[1].length,
                    CASCADE_CONFIGS[2].length,
                    CASCADE_CONFIGS[3].length
                ),
            },
            uCascadeEnabled: { value: new THREE.Vector4(1, 1, 1, 1) },
            uCamSnapXZ: { value: new THREE.Vector2(0, 0) },
            uCamPos: { value: camera.position.clone() },
            uHeightScale: { value: params.heightScale },
            uTime: { value: 0 },
            uWindAngle: { value: THREE.MathUtils.degToRad(params.windAngleDeg) },
            uSunDir: { value: sunDir.clone() },
            uZenithColor: { value: hexToLinearVec3(presetData.zenithColor) },
            uHorizonColor: { value: hexToLinearVec3(presetData.horizonColor) },
            uSunColor: { value: hexToLinearVec3(presetData.sunColor) },
            uSunIntensity: { value: presetData.sunIntensity },
            uCloudDensity: { value: presetData.cloudDensity },
            uExposure: { value: presetData.exposure },
            uDeepColor: { value: hexToLinearVec3(presetData.deepColor) },
            uShallowColor: { value: hexToLinearVec3(presetData.shallowColor) },
            uScatterColor: { value: hexToLinearVec3(presetData.scatterColor) },
            uBaseRoughness: { value: params.baseRoughness },
            uNormalVarianceScale: { value: params.normalVarianceScale },
            uUseVarianceMip: { value: params.useVarianceMip ? 1 : 0 },
            uDebugMode: { value: params.debugMode },
            uFoamStrength: { value: params.foamStrength },
        },
    });
    const oceanMesh = new THREE.Mesh(oceanGeom, oceanMat);
    oceanMesh.frustumCulled = false;
    scene.add(oceanMesh);

    function applyPreset(key) {
        const p = PRESETS[key];
        if (!p) return;
        params.preset = key;
        params.sunElevation = p.sunElevation;
        params.sunAzimuth = p.sunAzimuth;
        params.windSpeed = p.windSpeed;
        params.swell = p.swell;
        params.choppiness = p.choppiness;

        const z = hexToLinearVec3(p.zenithColor);
        const h = hexToLinearVec3(p.horizonColor);
        const s = hexToLinearVec3(p.sunColor);

        skyMat.uniforms.uZenithColor.value.copy(z);
        skyMat.uniforms.uHorizonColor.value.copy(h);
        skyMat.uniforms.uSunColor.value.copy(s);
        skyMat.uniforms.uSunIntensity.value = p.sunIntensity;
        skyMat.uniforms.uCloudDensity.value = p.cloudDensity;
        skyMat.uniforms.uExposure.value = p.exposure;

        oceanMat.uniforms.uZenithColor.value.copy(z);
        oceanMat.uniforms.uHorizonColor.value.copy(h);
        oceanMat.uniforms.uSunColor.value.copy(s);
        oceanMat.uniforms.uSunIntensity.value = p.sunIntensity;
        oceanMat.uniforms.uCloudDensity.value = p.cloudDensity;
        oceanMat.uniforms.uExposure.value = p.exposure;
        oceanMat.uniforms.uDeepColor.value.copy(hexToLinearVec3(p.deepColor));
        oceanMat.uniforms.uShallowColor.value.copy(hexToLinearVec3(p.shallowColor));
        oceanMat.uniforms.uScatterColor.value.copy(hexToLinearVec3(p.scatterColor));

        sim.markSpectrumDirty();
        syncControlsUI();
    }

    function bindOceanTextures() {
        const disps = sim.getDispTextures();
        const slopes = sim.getSlopeTextures();
        const foams = sim.getFoamTextures();
        for (let i = 0; i < 4; i++) {
            oceanMat.uniforms[`uDisp${i}`].value = disps[i];
            oceanMat.uniforms[`uSlope${i}`].value = slopes[i];
            oceanMat.uniforms[`uFoam${i}`].value = foams[i];
        }
    }

    // 预热若干帧以形成自然的初始持久白沫轨迹
    sim.update(params, 0.016);
    for (let i = 0; i < 6; i++) {
        sim.update(params, 0.16);
    }
    bindOceanTextures();

    // ---- UI 绑定 ----
    const uiRefs = {};
    const panel = document.getElementById('control-panel');
    const toggleBtn = document.getElementById('panel-toggle');
    toggleBtn.addEventListener('click', () => {
        const collapsed = panel.classList.toggle('collapsed');
        toggleBtn.textContent = collapsed ? '参数调校' : '收起面板';
    });

    function bindSlider(id, valId, key, format, marksSpectrum = false) {
        const input = document.getElementById(id);
        const label = document.getElementById(valId);
        uiRefs[key] = { input, label, format };
        input.addEventListener('input', () => {
            params[key] = parseFloat(input.value);
            label.textContent = format(params[key]);
            if (marksSpectrum) sim.markSpectrumDirty();
        });
    }

    bindSlider('ctrl-windSpeed', 'val-windSpeed', 'windSpeed', (v) => `${v.toFixed(1)} m/s`, true);
    bindSlider('ctrl-windAngle', 'val-windAngle', 'windAngleDeg', (v) => `${Math.round(v)}°`, true);
    bindSlider('ctrl-swell', 'val-swell', 'swell', (v) => v.toFixed(2), true);
    bindSlider('ctrl-choppiness', 'val-choppiness', 'choppiness', (v) => v.toFixed(2), false);
    bindSlider('ctrl-heightScale', 'val-heightScale', 'heightScale', (v) => v.toFixed(2), false);
    bindSlider('ctrl-foamStrength', 'val-foamStrength', 'foamStrength', (v) => v.toFixed(2), false);
    bindSlider('ctrl-sunElev', 'val-sunElev', 'sunElevation', (v) => `${Math.round(v)}°`, false);
    bindSlider('ctrl-sunAzim', 'val-sunAzim', 'sunAzimuth', (v) => `${Math.round(v)}°`, false);
    bindSlider('ctrl-timeScale', 'val-timeScale', 'timeScale', (v) => `${v.toFixed(2)}×`, false);

    const varianceToggle = document.getElementById('ctrl-varianceMip');
    varianceToggle.addEventListener('change', () => {
        params.useVarianceMip = varianceToggle.checked;
        oceanMat.uniforms.uUseVarianceMip.value = params.useVarianceMip ? 1 : 0;
    });

    const pauseBtn = document.getElementById('btn-pause');
    pauseBtn.addEventListener('click', () => {
        params.paused = !params.paused;
        pauseBtn.textContent = params.paused ? '继续模拟' : '暂停海浪';
        pauseBtn.classList.toggle('active', params.paused);
    });

    document.getElementById('btn-reset').addEventListener('click', () => {
        Object.assign(params, structuredClone(DEFAULT_PARAMS));
        applyPreset(DEFAULT_PARAMS.preset);
        camera.position.set(0, 7.6, 34);
        controls.target.set(0, 1.5, -18);
        controls.update();
        pauseBtn.textContent = '暂停海浪';
        pauseBtn.classList.remove('active');
        syncControlsUI();
    });

    const presetBtns = Array.from(document.querySelectorAll('[data-preset]'));
    presetBtns.forEach((btn) => {
        btn.addEventListener('click', () => applyPreset(btn.dataset.preset));
    });

    const debugBtns = Array.from(document.querySelectorAll('[data-debug]'));
    debugBtns.forEach((btn) => {
        btn.addEventListener('click', () => {
            params.debugMode = parseInt(btn.dataset.debug, 10);
            oceanMat.uniforms.uDebugMode.value = params.debugMode;
            debugBtns.forEach((b) => b.classList.toggle('active', b === btn));
        });
    });

    const cascadeChecks = [0, 1, 2, 3].map((idx) => {
        const el = document.getElementById(`ctrl-c${idx}`);
        el.addEventListener('change', () => {
            params.cascadeEnabled[idx] = el.checked;
        });
        return el;
    });

    function syncControlsUI() {
        for (const [key, ref] of Object.entries(uiRefs)) {
            ref.input.value = String(params[key]);
            ref.label.textContent = ref.format(params[key]);
        }
        varianceToggle.checked = params.useVarianceMip;
        oceanMat.uniforms.uUseVarianceMip.value = params.useVarianceMip ? 1 : 0;
        oceanMat.uniforms.uDebugMode.value = params.debugMode;
        presetBtns.forEach((b) => b.classList.toggle('active', b.dataset.preset === params.preset));
        debugBtns.forEach((b) => b.classList.toggle('active', parseInt(b.dataset.debug, 10) === params.debugMode));
        cascadeChecks.forEach((el, idx) => { el.checked = params.cascadeEnabled[idx]; });
    }
    syncControlsUI();

    window.addEventListener('resize', () => {
        const w = window.innerWidth;
        const h = window.innerHeight;
        camera.aspect = w / h;
        camera.updateProjectionMatrix();
        renderer.setSize(w, h);
    });

    // ---- 调试辅助接口（方便检查运行状态与视角）----
    window.__OCEAN_APP__ = {
        params,
        setCamera(pos, target) {
            camera.position.set(pos[0], pos[1], pos[2]);
            controls.target.set(target[0], target[1], target[2]);
            controls.update();
        },
        setDebugMode(mode) {
            params.debugMode = mode;
            oceanMat.uniforms.uDebugMode.value = mode;
            syncControlsUI();
        },
        setPreset(key) {
            applyPreset(key);
        },
        setVarianceMip(enabled) {
            params.useVarianceMip = enabled;
            syncControlsUI();
        },
        getStats() {
            return {
                fftType: sim.fftType === THREE.FloatType ? 'RGBA32F' : 'RGBA16F',
                resolution: sim.resolution,
                maxAnisotropy: sim.maxAnisotropy,
                simTime: sim.simTime,
                fps: currentFps,
            };
        },
    };

    // ---- 主循环 ----
    const fpsEl = document.getElementById('hud-fps');
    const precisionEl = document.getElementById('hud-precision');
    if (precisionEl) {
        precisionEl.textContent = sim.fftType === THREE.FloatType ? 'RGBA32F FFT' : 'RGBA16F FFT';
    }

    let lastTime = performance.now();
    let fpsFrames = 0;
    let fpsTimer = 0;
    let currentFps = 0;

    function animate(now) {
        requestAnimationFrame(animate);
        const dt = Math.min((now - lastTime) * 0.001, 0.05);
        lastTime = now;

        controls.update();
        if (camera.position.y < 1.8) camera.position.y = 1.8;

        const simDt = params.paused ? 0.0 : dt * params.timeScale;
        sim.update(params, simDt);
        bindOceanTextures();

        sunAnglesToDir(params.sunElevation, params.sunAzimuth, sunDir);
        skyMat.uniforms.uSunDir.value.copy(sunDir);
        skyMat.uniforms.uTime.value = sim.simTime;
        skyMesh.position.copy(camera.position);

        // 径向网格中心跟随相机（按 0.5m 步长对齐，避免平移相机时近景顶点滑动）
        const snapStep = 0.5;
        const snapX = Math.floor(camera.position.x / snapStep) * snapStep;
        const snapZ = Math.floor(camera.position.z / snapStep) * snapStep;
        oceanMat.uniforms.uCamSnapXZ.value.set(snapX, snapZ);
        oceanMat.uniforms.uCamPos.value.copy(camera.position);
        oceanMat.uniforms.uHeightScale.value = params.heightScale;
        oceanMat.uniforms.uTime.value = sim.simTime;
        oceanMat.uniforms.uWindAngle.value = THREE.MathUtils.degToRad(params.windAngleDeg);
        oceanMat.uniforms.uSunDir.value.copy(sunDir);
        oceanMat.uniforms.uFoamStrength.value = params.foamStrength;
        oceanMat.uniforms.uCascadeEnabled.value.set(
            params.cascadeEnabled[0] ? 1 : 0,
            params.cascadeEnabled[1] ? 1 : 0,
            params.cascadeEnabled[2] ? 1 : 0,
            params.cascadeEnabled[3] ? 1 : 0
        );

        renderer.render(scene, camera);

        fpsFrames++;
        fpsTimer += dt;
        if (fpsTimer >= 0.5) {
            currentFps = Math.round(fpsFrames / fpsTimer);
            if (fpsEl) fpsEl.textContent = `${currentFps} FPS`;
            fpsFrames = 0;
            fpsTimer = 0;
        }
    }

    requestAnimationFrame(animate);
}

init();
