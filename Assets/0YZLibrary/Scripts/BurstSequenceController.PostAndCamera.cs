using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class BurstSequenceController
{
    private bool stage4EndExplosionFramesActive;

    public void GetStage4EndExplosionFramesWindow(out float start, out float end)
    {
        start = end = 0f;
        if (giantMeteor == null) return;
        giantMeteor.EnsureStage4EndExplosionFrames();
        giantMeteor.stage4EndExplosionFrames.GetWindow(Mathf.Min(totalDuration, Stage3VisualEndTime()), out start, out end);
    }

    private void ClearStage4EndExplosionFrames()
    {
        if (!stage4EndExplosionFramesActive) return;
        BurstImpactOverrideState.ClearEndExplosionFrames(this);
        stage4EndExplosionFramesActive = false;
    }

    private void EvaluateStage4EndExplosionFrames(float timeSec)
    {
        GetStage4EndExplosionFramesWindow(out float start, out float end);
        var layer = giantMeteor?.stage4EndExplosionFrames;
        if (layer == null || !layer.enabled || !giantMeteor.enabled || layer.opacity <= 0.001f ||
            (!Application.isPlaying && (!previewInEditMode || !giantMeteor.previewInEditMode)) ||
            (layer.followShotEnd && (!giantMeteor.stage3Enabled || !giantMeteor.stage3PullbackEnabled)) ||
            timeSec < start || (layer.holdLastFrame ? timeSec > end + 0.0001f : timeSec >= end))
        {
            ClearStage4EndExplosionFrames();
            return;
        }

        int count = layer.ActiveFrameCount;
        if (count == 0)
        {
            ClearStage4EndExplosionFrames();
            return;
        }
        float fps = Mathf.Clamp(layer.frameRate, 4f, 60f);
        int idx = Mathf.Clamp(Mathf.FloorToInt((timeSec - start) * fps - 0.000001f), 0, count - 1);
        var tex = layer.GetActiveFrame(idx);
        float alpha = Mathf.Clamp01(layer.opacity);
        if (layer.fadeInDuration > 0f) alpha *= Mathf.Clamp01((timeSec - start) / layer.fadeInDuration);
        if (layer.fadeOutDuration > 0f) alpha *= Mathf.Clamp01((end - timeSec) / layer.fadeOutDuration);
        if (!tex || alpha <= 0.001f)
        {
            ClearStage4EndExplosionFrames();
            return;
        }

        var settings = new BurstImpactOverrideState.EndExplosionFramesSettings
        {
            active = true, coverAspect = layer.coverAspect, frameTexture = tex,
            opacity = alpha, brightness = layer.brightness, contrast = layer.contrast,
            zoomScale = 1f + idx * layer.zoomPerFrame,
            jitterUV = layer.jitterAmplitude * new Vector2(Mathf.Sin(idx * 17.3f), Mathf.Sin(idx * 31.7f))
        };
        BurstImpactOverrideState.SetEndExplosionFrames(this, settings);
        stage4EndExplosionFramesActive = true;
    }

    private bool stage4EndExposureActive;

    public void GetStage4EndExposureWindow(out float start, out float end)
    {
        start = end = 0f;
        if (giantMeteor == null) return;
        giantMeteor.EnsureStage4EndExposure();
        giantMeteor.stage4EndExposure.GetWindow(Mathf.Min(totalDuration, Stage3VisualEndTime()), out start, out end);
    }

    private void ClearStage4EndExposure()
    {
        if (!stage4EndExposureActive) return;
        BurstImpactOverrideState.ClearEndExposure(this);
        stage4EndExposureActive = false;
    }

    private void EvaluateStage4EndExposure(float timeSec)
    {
        GetStage4EndExposureWindow(out float start, out float end);
        var layer = giantMeteor?.stage4EndExposure;
        if (layer == null || !layer.enabled || !giantMeteor.enabled || layer.masterIntensity <= 0f ||
            (!Application.isPlaying && (!previewInEditMode || !giantMeteor.previewInEditMode)) ||
            (layer.followShotEnd && (!giantMeteor.stage3Enabled || !giantMeteor.stage3PullbackEnabled)) ||
            timeSec < start || timeSec > end + 0.0001f)
        {
            ClearStage4EndExposure();
            return;
        }

        float u = Mathf.Clamp01((timeSec - start) / Mathf.Max(0.05f, end - start));
        float intensity = Mathf.Clamp01(layer.masterIntensity);
        if (layer.holdEndFadeOut > 0.001f) intensity *= Mathf.SmoothStep(0f, 1f, (end - timeSec) / layer.holdEndFadeOut);
        float p = Mathf.Pow(u, Mathf.Clamp(layer.surgePower, 0.25f, 5f)) * intensity;
        if (p <= 0.0005f)
        {
            ClearStage4EndExposure();
            return;
        }
        float whiteoutP = Mathf.Pow(Mathf.InverseLerp(Mathf.Clamp(layer.whiteoutStart, 0f, 0.98f), 1f, u), Mathf.Clamp(layer.whiteoutPower, 0.25f, 4f));
        var meteor = appliedGiantMeteor;
        if (layer.trackMeteorBottom && !meteor) meteor = ResolveGiantMeteor();
        bool track = layer.trackMeteorBottom && meteor;
        BurstImpactOverrideState.SetEndExposure(this, new BurstImpactOverrideState.EndExposureSettings
        {
            active = true, progress = p, whiteoutProgress = whiteoutP, trackMeteorBottom = track,
            meteorCenterWS = track ? meteor.CurrentWorldCenter : default, meteorRadius = track ? meteor.CurrentWorldRadius : 0f,
            bottomRadiusRatio = layer.bottomRadiusRatio, centerOffsetUV = layer.centerOffsetUV, fallbackCenterUV = layer.fallbackCenterUV,
            curRadius = Mathf.Lerp(layer.startRadius, layer.endRadius, p), coreRadius = Mathf.Lerp(layer.startCoreRadius, layer.endCoreRadius, p),
            widthScale = layer.widthScale, upwardBias = layer.upwardBias, exposureBoost = layer.maxExposureBoost,
            radialBlurStrength = layer.radialBlurStrength, radialHighlightBias = layer.radialHighlightBias,
            rayStrength = layer.rayStrength, rayCount = layer.rayCount, raySharpness = layer.raySharpness, rayTime = (timeSec - start) * layer.raySpinSpeed,
            coreGlow = layer.coreGlow, midGlow = layer.midGlow, outerGlow = layer.outerGlow,
            whiteoutStrength = layer.whiteoutStrength * intensity, maxHdrClamp = layer.maxHdrClamp,
            coreColor = layer.coreColor, midColor = layer.midColor, outerColor = layer.outerColor
        });
        stage4EndExposureActive = true;
    }

    private bool stage4ImpactFrame6Active;

    private void ClearStage4ImpactFrame6()
    {
        if (!stage4ImpactFrame6Active) return;
        BurstImpactOverrideState.ClearImpactFrame6(this);
        stage4ImpactFrame6Active = false;
    }

    private bool EvaluateStage4ImpactFrame6(float timeSec)
    {
        giantMeteor?.EnsureStage4ImpactFrame6();
        var layer = giantMeteor?.stage4ImpactFrame6;
        if (layer == null || !giantMeteor.enabled || !layer.enabled || layer.masterIntensity <= 0.001f ||
            (!Application.isPlaying && (!previewInEditMode || !giantMeteor.previewInEditMode)) ||
            (layer.followPullbackStart && (!giantMeteor.stage3Enabled || !giantMeteor.stage3PullbackEnabled)))
        {
            ClearStage4ImpactFrame6();
            return false;
        }
        layer.GetWindow(giantMeteor.stage3PullbackStartTime, out float start, out float end);
        if (timeSec < start || timeSec >= end)
        {
            ClearStage4ImpactFrame6();
            return false;
        }
        float fps = Mathf.Clamp(layer.frameRate, 4f, 120f);
        int idx = Mathf.Clamp(Mathf.FloorToInt((timeSec - start) * fps), 0, 5);
        if (idx < 5 && timeSec - start >= (idx + 1) / fps - 0.000001f) idx++; // 消除整帧边界的浮点舍入误差
        var style = layer.frames[idx];
        Vector3 worldOrigin = default;
        bool track = layer.trackGiantMeteor && appliedGiantMeteor != null && appliedGiantMeteor.TryGetTimelineWorldCenter(out worldOrigin);
        BurstImpactOverrideState.SetImpactFrame6(this, new BurstImpactOverrideState.ImpactFrame6Settings
        {
            active = true, masterIntensity = Mathf.Clamp01(layer.masterIntensity), frameIndex = idx,
            useWorldOrigin = track, worldOrigin = worldOrigin, fallbackCenterUV = layer.fallbackCenterUV, scratchTexture = layer.scratchTextureOverride,
            twoToneOnly = style.twoToneOnly, darkColor = style.darkColor, midColor = style.midColor, lightColor = style.lightColor,
            lowThreshold = style.lowThreshold, highThreshold = style.highThreshold, edgeSoftness = style.edgeSoftness,
            lumaContrast = layer.lumaContrast, thresholdBias = layer.thresholdBias, coreFocusBoost = style.coreFocusBoost,
            edgeInkStrength = layer.edgeInkStrength * style.edgeInkMul, brushNoiseStrength = layer.brushNoiseStrength * style.brushMul,
            slashMode = style.slashMode, slashIntensity = layer.slashIntensity * style.slashStrength, slashCount = style.slashCount,
            slashSharpness = style.slashSharpness, slashSeed = style.slashSeed, coreBurstRadius = style.coreBurstRadius, coreBurstStrength = style.coreBurstStrength,
            zoomPunch = style.zoomPunch * layer.zoomKickScale, jitterX = style.jitter.x * layer.zoomKickScale, jitterY = style.jitter.y * layer.zoomKickScale
        });
        stage4ImpactFrame6Active = true;
        return layer.suppressRetreatAirflowDuringImpact;
    }

    private void ClearOnlySpaceCollapsePost()
    {
        if (spaceCollapsePostActive)
        {
            spaceCollapsePostActive = false;
            BurstImpactOverrideState.ClearSpaceCollapse(this);
        }
    }

    private void EvaluateSpaceCollapsePost(float timeSec)
    {
        if (spaceCollapsePost == null || !spaceCollapsePost.enabled
            || timeSec < spaceCollapsePost.startTime || timeSec > spaceCollapsePost.endTime)
        {
            ClearOnlySpaceCollapsePost();
            return;
        }

        float span = Mathf.Max(spaceCollapsePost.endTime - spaceCollapsePost.startTime, 0.0001f);
        float u = Mathf.Clamp01((timeSec - spaceCollapsePost.startTime) / span);
        float masterInt = spaceCollapsePost.intensityCurve != null
            ? Mathf.Clamp01(spaceCollapsePost.intensityCurve.Evaluate(u))
            : 1f;

        if (masterInt <= 0.001f)
        {
            ClearOnlySpaceCollapsePost();
            return;
        }

        spaceCollapsePostActive = true;
        BurstImpactOverrideState.SetSpaceCollapse(this, new BurstImpactOverrideState.SpaceCollapseSettings
        {
            active = true,
            masterIntensity = masterInt,
            timelineTime = timeSec,
            useWorldOrigin = spaceCollapsePost.followControllerCenter,
            worldOrigin = spaceCollapsePost.followControllerCenter ? transform.position : Vector3.zero,
            fallbackCenterUV = new Vector2(0.5f, 0.5f),
            pullStrength = spaceCollapsePost.pullStrength,
            collapseRadius = spaceCollapsePost.collapseRadius,
            swirlStrength = spaceCollapsePost.swirlStrength,
            rippleAmplitude = spaceCollapsePost.rippleAmplitude,
            rippleFrequency = spaceCollapsePost.rippleFrequency,
            rippleSpeed = spaceCollapsePost.rippleSpeed,
            stretchBlurStrength = spaceCollapsePost.stretchBlurStrength,
            chromaticSplit = spaceCollapsePost.chromaticSplit,
            instabilityFlicker = spaceCollapsePost.instabilityFlicker,
            shakeAmplitude = spaceCollapsePost.shakeAmplitude,
            shakeFrequency = spaceCollapsePost.shakeFrequency,
            vignetteStrength = spaceCollapsePost.vignetteStrength,
            vignetteTint = spaceCollapsePost.vignetteTint
        });
    }

    private void ClearOnlyImpactPost()
    {
        if (impactPostActive)
        {
            impactPostActive = false;
            BurstImpactOverrideState.Clear(this);
        }
    }

    private void ClearOnlyBlackHolePost()
    {
        if (blackHolePostActive)
        {
            blackHolePostActive = false;
            BurstImpactOverrideState.ClearBlackHole(this);
        }
    }

    private void ClearOnlyMeteorDescentPost()
    {
        if (meteorDescentPostActive)
        {
            meteorDescentPostActive = false;
            BurstImpactOverrideState.ClearMeteorPost(this);
        }
    }

    private bool IsMeteorPostInWindow(MeteorDescentPostTrack post, float timeSec)
    {
        return post != null && post.enabled && timeSec >= post.startTime && timeSec <= post.endTime
            && (Application.isPlaying || (previewInEditMode && post.previewInEditMode));
    }

    private void EvaluateMeteorDescentPost(float timeSec, MeteorDescentPostTrack post, bool followGiantMeteor)
    {
        EvaluateMeteorDescentPost(timeSec, post, followGiantMeteor, post.startTime, post.endTime, 1f);
    }

    private void EvaluateMeteorDescentPost(float timeSec, MeteorDescentPostTrack post, bool followGiantMeteor, float start, float end, float intensity)
    {
        float u = Mathf.Clamp01((timeSec - start) / Mathf.Max(end - start, 0.0001f));
        float masterInt = (post.intensityCurve != null && post.intensityCurve.length > 0)
            ? Mathf.Clamp01(post.intensityCurve.Evaluate(u))
            : 1f;
        float scorchInt = (post.scorchCurve != null && post.scorchCurve.length > 0)
            ? Mathf.Clamp01(post.scorchCurve.Evaluate(u))
            : masterInt;

        ApplyMeteorDescentPost(timeSec, post, followGiantMeteor, u, masterInt * intensity, scorchInt * intensity);
    }

    private void ApplyMeteorDescentPost(float timeSec, MeteorDescentPostTrack post, bool followGiantMeteor, float u, float masterInt, float scorchInt)
    {
        float gain = Mathf.Max(1f, masterInt); // 渲染端将总强度限制在 1，超出部分只放大效果幅度。
        float warmGain = Mathf.Max(1f, scorchInt);
        if (masterInt <= 0.001f && scorchInt <= 0.001f)
        {
            ClearOnlyMeteorDescentPost();
            return;
        }

        Vector3 worldOrigin = Vector3.zero;
        bool trackWorld = false;
        if (post.followMeteorCenter)
        {
            if (followGiantMeteor)
            {
                trackWorld = appliedGiantMeteor != null && appliedGiantMeteor.TryGetTimelineWorldCenter(out worldOrigin);
            }
            else
            {
                Transform smokeRoot = ResolveYHSmokeRoot();
                trackWorld = smokeRoot != null && smokeRoot.gameObject.activeInHierarchy;
                if (trackWorld) worldOrigin = smokeRoot.position;
            }
        }

        meteorDescentPostActive = true;
        BurstImpactOverrideState.SetMeteorPost(this, new BurstImpactOverrideState.BlackHoleSettings
        {
            active = true,
            masterIntensity = masterInt,
            rainPostInfluence = ReferenceEquals(post, stage3DescentPost) && giantMeteor != null ? Mathf.Clamp01(giantMeteor.stage3BgRainPostInfluence) : 1f,
            warmSurgeIntensity = scorchInt,
            normalizedTime = u,
            timelineTime = timeSec,
            useWorldOrigin = trackWorld,
            worldOrigin = worldOrigin,
            fallbackCenterUV = new Vector2(0.5f, 0.5f),
            radialBlurStrength = post.radialBlurStrength * gain,
            chromaticSplit = post.chromaticSplit * gain,
            innerProtectRadius = post.innerProtectRadius,
            innerProtectSoftness = post.innerProtectSoftness,
            vignetteStrength = post.vignetteStrength * gain,
            vignetteStart = post.vignetteStart,
            vignetteSoftness = post.vignetteSoftness,
            vignetteColor = post.vignetteColor,
            exposureBoost = post.exposureBoost * warmGain,
            warmWashIntensity = post.warmWashIntensity * warmGain,
            coreGlowBoost = post.coreGlowBoost * warmGain,
            warmWashColor = post.warmWashColor,
            shakeAmplitude = 0f,
            shakeFrequency = 1f,
            shakeDecay = 1f,
            lensPunchStrength = 0f,
            radialTearStrength = 0f,
            heatHazeStrength = post.heatHazeStrength * gain,
            heatWaveFrequency = post.heatWaveFrequency,
            heatWaveSpeed = post.heatWaveSpeed,
            heatLocalFocus = post.heatLocalFocus,
            contrastBoost = post.contrastBoost * warmGain,
            anamorphicFlareStrength = post.anamorphicFlareStrength * warmGain,
            filmGrainStrength = ReferenceEquals(post, stage3DescentPost) && giantMeteor != null && giantMeteor.UseStage3Grain ? 0f : post.filmGrainStrength * gain
        });
    }

    private void EvaluateImpactPost(float timeSec)
    {
        if (impactPost == null || !impactPost.enabled
            || timeSec < impactPost.startTime || timeSec > impactPost.endTime)
        {
            ClearOnlyImpactPost();
            return;
        }

        float span = Mathf.Max(impactPost.endTime - impactPost.startTime, 0.0001f);
        float u = Mathf.Clamp01((timeSec - impactPost.startTime) / span);
        float masterInt = impactPost.intensityCurve != null
            ? Mathf.Clamp01(impactPost.intensityCurve.Evaluate(u))
            : 1f;

        if (masterInt <= 0.001f)
        {
            ClearOnlyImpactPost();
            return;
        }

        float warpInt = impactPost.warpCurve != null
            ? Mathf.Clamp01(impactPost.warpCurve.Evaluate(u))
            : masterInt;

        impactPostActive = true;
        BurstImpactOverrideState.Set(this, new BurstImpactOverrideState.Settings
        {
            active = true,
            useVolumeStyle = impactPost.useVolumeStyle,
            masterIntensity = masterInt,
            warpIntensity = warpInt,
            useTimelineClock = true,
            timelineTime = timeSec,
            useWorldOrigin = impactPost.followControllerCenter,
            worldOrigin = impactPost.followControllerCenter ? transform.position : Vector3.zero,
            fallbackCenterUV = new Vector2(0.5f, 0.5f),
            scratchTexture = impactPost.scratchTexture,
            radialWarpStrength = impactPost.radialWarpStrength,
            beamEdgeJagged = impactPost.beamEdgeJagged,
            angularTiling = impactPost.angularTiling,
            radialTiling = impactPost.radialTiling,
            spikeSharpness = impactPost.spikeSharpness,
            planarDirectionalMix = impactPost.planarDirectionalMix,
            innerProtectRadius = impactPost.innerProtectRadius,
            innerProtectSoftness = impactPost.innerProtectSoftness,
            radialBlurStrength = impactPost.radialBlurStrength,
            flickerFPS = impactPost.flickerFPS,
            chromaticSplit = impactPost.chromaticSplit,
            desaturate = impactPost.desaturate,
            contrast = impactPost.contrast,
            contrastPivot = impactPost.contrastPivot,
            exposure = impactPost.exposure,
            invertFlash = impactPost.invertFlash,
            coreFlashBoost = impactPost.coreFlashBoost,
            tintColor = impactPost.tintColor
        });
    }

    private void EvaluateBlackHolePost(float timeSec)
    {
        if (blackHolePost == null || !blackHolePost.enabled
            || timeSec < blackHolePost.startTime || timeSec > blackHolePost.endTime)
        {
            ClearOnlyBlackHolePost();
            return;
        }

        float span = Mathf.Max(blackHolePost.endTime - blackHolePost.startTime, 0.0001f);
        float u = Mathf.Clamp01((timeSec - blackHolePost.startTime) / span);
        float masterInt = blackHolePost.intensityCurve != null
            ? Mathf.Clamp01(blackHolePost.intensityCurve.Evaluate(u))
            : 1f;
        float warmInt = blackHolePost.warmSurgeCurve != null
            ? Mathf.Clamp01(blackHolePost.warmSurgeCurve.Evaluate(u))
            : masterInt;

        if (masterInt <= 0.001f && warmInt <= 0.001f)
        {
            ClearOnlyBlackHolePost();
            return;
        }

        blackHolePostActive = true;
        BurstImpactOverrideState.SetBlackHole(this, new BurstImpactOverrideState.BlackHoleSettings
        {
            active = true,
            masterIntensity = masterInt,
            warmSurgeIntensity = warmInt,
            normalizedTime = u,
            timelineTime = timeSec,
            useWorldOrigin = blackHolePost.followControllerCenter,
            worldOrigin = blackHolePost.followControllerCenter ? transform.position : Vector3.zero,
            fallbackCenterUV = new Vector2(0.5f, 0.5f),
            radialBlurStrength = blackHolePost.radialBlurStrength,
            chromaticSplit = blackHolePost.chromaticSplit,
            innerProtectRadius = blackHolePost.innerProtectRadius,
            innerProtectSoftness = blackHolePost.innerProtectSoftness,
            vignetteStrength = blackHolePost.vignetteStrength,
            vignetteStart = blackHolePost.vignetteStart,
            vignetteSoftness = blackHolePost.vignetteSoftness,
            vignetteColor = blackHolePost.vignetteColor,
            exposureBoost = blackHolePost.exposureBoost,
            warmWashIntensity = blackHolePost.warmWashIntensity,
            coreGlowBoost = blackHolePost.coreGlowBoost,
            warmWashColor = blackHolePost.warmWashColor,
            shakeAmplitude = blackHolePost.shakeAmplitude,
            shakeFrequency = blackHolePost.shakeFrequency,
            shakeDecay = blackHolePost.shakeDecay,
            lensPunchStrength = blackHolePost.lensPunchStrength,
            tearScratchTexture = blackHolePost.tearScratchTexture != null
                ? blackHolePost.tearScratchTexture
                : (impactPost != null ? impactPost.scratchTexture : null),
            radialTearStrength = blackHolePost.radialTearStrength,
            tearAngularTiling = blackHolePost.tearAngularTiling,
            tearSharpness = blackHolePost.tearSharpness,
            tearFlickerFPS = blackHolePost.tearFlickerFPS
        });
    }

    public bool AlignBlackHolePostToVoidTrack()
    {
        if (blackHolePost == null) blackHolePost = new BlackHolePostTrack();
        if (tracks != null)
        {
            for (int i = 0; i < tracks.Count; i++)
            {
                if (tracks[i] != null && tracks[i].kind == LayerKind.BurstBlackVoidBlast)
                {
                    blackHolePost.startTime = tracks[i].startTime;
                    blackHolePost.endTime = tracks[i].endTime;
                    return true;
                }
            }
        }
        if (stageCutTime > 0.001f)
        {
            blackHolePost.startTime = stageCutTime;
            blackHolePost.endTime = Mathf.Max(totalDuration, stageCutTime + 0.52f);
            return true;
        }
        return false;
    }

    public bool AlignCameraRecoilToVoidTrack()
    {
        if (cameraRecoil == null) cameraRecoil = new CameraRecoilTrack();
        if (tracks != null)
        {
            for (int i = 0; i < tracks.Count; i++)
            {
                if (tracks[i] != null && tracks[i].kind == LayerKind.BurstBlackVoidBlast)
                {
                    cameraRecoil.startTime = tracks[i].startTime;
                    float tailEnd = tracks[i].endTime + 0.64f;
                    cameraRecoil.endTime = Mathf.Min(Mathf.Max(totalDuration, tracks[i].endTime), tailEnd);
                    return true;
                }
            }
        }
        if (stageCutTime > 0.001f)
        {
            cameraRecoil.startTime = stageCutTime;
            cameraRecoil.endTime = Mathf.Min(Mathf.Max(totalDuration, stageCutTime + 1.02f), stageCutTime + 1.02f);
            return true;
        }
        return false;
    }

    private Camera ResolveRecoilCamera()
    {
        if (cameraRecoil != null && cameraRecoil.targetCamera != null)
        {
            return cameraRecoil.targetCamera.cameraType == CameraType.Game ? cameraRecoil.targetCamera : null;
        }

        Camera mainCam = Camera.main;
        if (mainCam != null && mainCam.cameraType == CameraType.Game)
        {
            return mainCam;
        }

        if (cachedFallbackCam != null && cachedFallbackCam.isActiveAndEnabled && cachedFallbackCam.cameraType == CameraType.Game)
        {
            return cachedFallbackCam;
        }

        cachedFallbackCam = FindObjectOfType<Camera>();
        if (cachedFallbackCam != null && cachedFallbackCam.cameraType == CameraType.Game)
        {
            return cachedFallbackCam;
        }

        return null;
    }

    private bool hasStage4CameraPose;
    private Pose stage4BasePose, stage4AppliedPose;
    private float stage4BaseFov, stage4AppliedFov;

    public void RestoreCameraRecoil()
    {
        if (!hasAppliedCameraRecoil) return;

        if (appliedCamRef != null)
        {
            Transform camTf = appliedCamRef.transform;
            // 拉镜跨度大，直接还原未被外部编辑的分量，避免反复加减产生漂移。
            if (hasStage4CameraPose && camTf.localPosition.Equals(stage4AppliedPose.position)) camTf.localPosition = stage4BasePose.position;
            else camTf.position -= appliedCamPosDelta;
            if (hasStage4CameraPose && camTf.localRotation.Equals(stage4AppliedPose.rotation)) camTf.localRotation = stage4BasePose.rotation;
            else if (appliedCamRotDelta != Quaternion.identity)
            {
                camTf.localRotation = Quaternion.Normalize(camTf.localRotation * Quaternion.Inverse(appliedCamRotDelta));
            }
            if (!appliedCamRef.orthographic)
            {
                if (hasStage4CameraPose && appliedCamRef.fieldOfView == stage4AppliedFov) appliedCamRef.fieldOfView = stage4BaseFov;
                else appliedCamRef.fieldOfView -= appliedCamFovDelta;
            }
        }

        hasStage4CameraPose = false;
        appliedCamRef = null;
        appliedCamPosDelta = Vector3.zero;
        appliedCamRotDelta = Quaternion.identity;
        appliedCamFovDelta = 0f;
        hasAppliedCameraRecoil = false;
    }

    private static void EvaluateShakeAxes(
        float t, float amp, float swayFreq, float bumpFreq, float pothole, float seed,
        float pitchDeg, float yawDeg, float rollDeg, float verticalBounce, float lateralLurch,
        out Vector3 eulerDeg, out Vector2 bounceLurch)
    {
        if (amp <= 1e-4f)
        {
            eulerDeg = Vector3.zero;
            bounceLurch = Vector2.zero;
            return;
        }
        float sf = Mathf.Max(0.2f, swayFreq);
        float bf = Mathf.Max(0.4f, bumpFreq);
        float ph = Mathf.Max(0f, pothole);
        float rollNoise = SampleBumpyAxis(t, sf, bf, ph, seed + 3.1f);
        float pitchNoise = SampleBumpyAxis(t, sf * 1.12f, bf * 1.08f, ph, seed + 19.7f);
        float yawNoise = SampleBumpyAxis(t, sf * 0.78f, bf * 0.85f, ph * 0.7f, seed + 41.3f);
        float bounceExtra = SampleBumpyAxis(t, sf * 1.25f, bf * 1.15f, ph, seed + 73.1f);
        eulerDeg = new Vector3(pitchNoise * pitchDeg * amp, yawNoise * yawDeg * amp, rollNoise * rollDeg * amp);
        bounceLurch = new Vector2(
            (pitchNoise * 0.65f + bounceExtra * 0.45f) * verticalBounce * amp,
            (rollNoise * 0.55f + yawNoise * 0.45f) * lateralLurch * amp);
    }

    private static float SampleBumpyAxis(float t, float swayFreq, float bumpFreq, float pothole, float seed)
    {
        // 1) 深沉大地低频震荡（气压与地震级重晃，沉稳有压迫感而非松散摇船）
        float seismicBase = (Mathf.PerlinNoise(t * swayFreq * 0.58f + seed, seed * 0.37f) - 0.5f) * 2f;
        float heavySway = (Mathf.PerlinNoise(t * swayFreq * 1.15f + seed * 1.73f, seed * 0.91f + 11.3f) - 0.5f) * 2f;
        // 2) 极端狂风/大气音爆中频拍击（约 6~9Hz，叠加气浪阵风包络，有紧绷冲击感而不发碎电钻颤）
        float gustEnvelope = Mathf.SmoothStep(0.28f, 0.85f, Mathf.PerlinNoise(t * swayFreq * 0.85f + seed * 0.63f, seed * 1.41f + 5.7f));
        float windBuffet = (Mathf.PerlinNoise(t * bumpFreq + seed * 2.41f, seed * 1.19f + 29.7f) - 0.5f) * 2f;
        // 3) 阵发性重气浪/冲击波拍击机身（急起沉落的非线性冲击脉冲）
        float shockRaw = Mathf.PerlinNoise(t * swayFreq * 1.65f + seed * 3.17f, seed * 0.77f + 47.2f);
        float shockPulse = 0f;
        if (shockRaw > 0.58f)
        {
            float k = (shockRaw - 0.58f) / 0.42f;
            shockPulse = k * k * 1.25f;
        }
        else if (shockRaw < 0.42f)
        {
            float k = (0.42f - shockRaw) / 0.42f;
            shockPulse = -k * k * 1.25f;
        }
        return seismicBase * 0.52f + heavySway * 0.44f + (windBuffet * (0.28f + 0.42f * gustEnvelope) + shockPulse * 0.55f) * pothole;
    }

    public bool TryGetCutPullbackControlPoints(
        out Camera resolvedCam,
        out Vector3 p0,
        out Vector3 p1,
        out Vector3 p2,
        out Quaternion startRot,
        out Quaternion endRot,
        out float resolvedStartFov)
    {
        resolvedCam = null;
        p0 = Vector3.zero;
        p1 = Vector3.zero;
        p2 = Vector3.zero;
        startRot = Quaternion.identity;
        endRot = Quaternion.identity;
        resolvedStartFov = 72f;

        if (cameraCutPullback == null) return false;

        Camera cam = cameraCutPullback.targetCamera != null && cameraCutPullback.targetCamera.cameraType == CameraType.Game
            ? cameraCutPullback.targetCamera
            : ResolveRecoilCamera();
        if (cam == null) return false;

        // 取出未叠加任何时间轴增量时的真实基准位姿（确保 SceneView Gizmo 与运行时 100% 一致）
        Transform camTf = cam.transform;
        Vector3 basePos = camTf.position;
        Quaternion baseLocalRot = camTf.localRotation;
        float baseFov = cam.fieldOfView;
        if (hasAppliedCameraRecoil && ReferenceEquals(appliedCamRef, cam))
        {
            basePos -= appliedCamPosDelta;
            if (appliedCamRotDelta != Quaternion.identity)
            {
                baseLocalRot = Quaternion.Normalize(baseLocalRot * Quaternion.Inverse(appliedCamRotDelta));
            }
            if (!cam.orthographic)
            {
                baseFov -= appliedCamFovDelta;
            }
        }

        Quaternion baseWorldRot = camTf.parent != null
            ? Quaternion.Normalize(camTf.parent.rotation * baseLocalRot)
            : baseLocalRot;

        // 计算基准水平前向（主相机原姿态几乎直望天顶，优先投影 forward，过短则用 -up 兜底，保证零跳变）
        Vector3 rawFwd = baseWorldRot * Vector3.forward;
        Vector3 horizFwd = new Vector3(rawFwd.x, 0f, rawFwd.z);
        if (horizFwd.sqrMagnitude < 1e-4f)
        {
            Vector3 rawUp = baseWorldRot * Vector3.up;
            horizFwd = new Vector3(-rawUp.x, 0f, -rawUp.z);
        }
        if (horizFwd.sqrMagnitude < 1e-4f)
        {
            horizFwd = Vector3.forward;
        }
        horizFwd.Normalize();

        if (cameraCutPullback.lockEndPose) horizFwd = Quaternion.AngleAxis(cameraCutPullback.endEuler.y,Vector3.up) * Vector3.forward;
        else horizFwd = (Quaternion.AngleAxis(cameraCutPullback.yawOffsetDegrees,Vector3.up) * horizFwd).normalized;
        Vector3 horizRight = Vector3.Cross(Vector3.up, horizFwd).normalized;

        // 若承接震退停驻位置与 FOV，则按 cut startTime 处震退偏移算出精准起飞点
        Vector3 recoilPosOffset = Vector3.zero;
        float inheritedFov = baseFov;
        if (cameraRecoil != null && cameraRecoil.enabled && cameraCutPullback.startTime >= cameraRecoil.startTime)
        {
            bool afterEnd = cameraCutPullback.startTime > cameraRecoil.endTime;
            if (!afterEnd || cameraRecoil.holdAtEnd)
            {
                float rSpan = Mathf.Max(cameraRecoil.endTime - cameraRecoil.startTime, 0.0001f);
                float rU = Mathf.Clamp01((cameraCutPullback.startTime - cameraRecoil.startTime) / rSpan);
                float rDisp = cameraRecoil.recoilCurve != null
                    ? Mathf.Max(0f, cameraRecoil.recoilCurve.Evaluate(rU))
                    : rU;

                if (cameraCutPullback.inheritRecoilStartPosition)
                {
                    Vector3 backDir;
                    if (cameraRecoil.pushAwayFromCenter)
                    {
                        Vector3 away = basePos - transform.position;
                        backDir = away.sqrMagnitude > 0.0001f ? away.normalized : -(baseWorldRot * Vector3.forward);
                    }
                    else
                    {
                        backDir = -(baseWorldRot * Vector3.forward);
                    }
                    recoilPosOffset = backDir * (cameraRecoil.recoilDistance * rDisp);
                }

                if (!cam.orthographic) inheritedFov = cameraRecoil.EvaluateFov(rU,rDisp);
            }
        }

        Vector3 offset = cameraCutPullback.startOffset;
        p0 = basePos + recoilPosOffset + horizRight * offset.x + Vector3.up * offset.y + horizFwd * offset.z;

        float backDist = Mathf.Max(0f, cameraCutPullback.pullbackDistance);
        float dropH = cameraCutPullback.dropHeight;
        float latEnd = cameraCutPullback.lateralOffset;

        p2 = p0 - horizFwd * backDist - Vector3.up * dropH + horizRight * latEnd;
        if (cameraCutPullback.lockEndPose)
        {
            p2 = cameraCutPullback.endPosition;
            Vector3 delta = p2 - p0;
            backDist = -Vector3.Dot(delta,horizFwd);
            dropH = -delta.y;
            latEnd = Vector3.Dot(delta,horizRight);
        }

        float bias = Mathf.Clamp(cameraCutPullback.arcDropBias, -1.5f, 1.5f);
        float knee = Mathf.Clamp(cameraCutPullback.arcKneePosition, 0.08f, 0.92f);
        float absBias = Mathf.Clamp01(Mathf.Abs(bias));
        // bias = 0 → 中点(直线)；bias > 0 → 前段快速下沉、后段拉平缓退(下凹弧线)；bias < 0 → 先平退再下坠(上凸弧线)
        float p1BackRatio = bias >= 0f
            ? Mathf.Lerp(0.5f, knee, absBias)
            : Mathf.Lerp(0.5f, 1f - knee, absBias);
        float p1DropRatio = 0.5f + 0.5f * bias;
        float p1Lat = latEnd * 0.5f + cameraCutPullback.lateralArcBulge;

        p1 = p0 - horizFwd * (backDist * p1BackRatio) - Vector3.up * (dropH * p1DropRatio) + horizRight * p1Lat;

        if (cameraCutPullback.lockEndPose)
        {
            Vector3 angles = cameraCutPullback.endEuler;
            endRot = Quaternion.Euler(angles);
            angles.x = Mathf.Max(-89f,angles.x - cameraCutPullback.liftDegrees);
            startRot = Quaternion.Euler(angles);
        }
        else
        {
            Quaternion baseYawLook = Quaternion.LookRotation(horizFwd,Vector3.up);
            startRot = Quaternion.Normalize(baseYawLook * Quaternion.Euler(cameraCutPullback.cutPitchDegrees,0f,cameraCutPullback.rollDegrees));
            endRot = Quaternion.Normalize(baseYawLook * Quaternion.Euler(cameraCutPullback.endPitchDegrees,0f,cameraCutPullback.rollDegrees));
        }
        resolvedStartFov = Mathf.Clamp(cameraCutPullback.inheritStartFov ? inheritedFov : cameraCutPullback.startFov,10f,150f);
        resolvedCam = cam;
        return true;
    }

    public static Vector3 EvaluateQuadraticBezier(Vector3 p0, Vector3 p1, Vector3 p2, float s)
    {
        float inv = 1f - s;
        return (inv * inv) * p0 + (2f * inv * s) * p1 + (s * s) * p2;
    }

    private Camera stage3StableCamera;
    private Vector3 stage3PullbackAnchorPosition, stage3StablePosition, stage3StableForward;

    private void EvaluateCameraRecoil(float timeSec)
    {
        stage3StableCamera = null;
        // 先严格抵消上一帧施加的增量，保证读取到的永远是相机真实基准姿态（绝不漂移或抢控制权）
        RestoreCameraRecoil();

        bool allowStage3Cam = giantMeteor != null && giantMeteor.enabled && giantMeteor.stage3Enabled && giantMeteor.stage3CameraEnabled
            && (Application.isPlaying || (previewInEditMode && giantMeteor.previewInEditMode))
            && timeSec >= giantMeteor.stage3StartTime - 0.0001f
            && (timeSec <= Stage3VisualEndTime() + 0.0001f || (cameraCutPullback != null && cameraCutPullback.holdAtEnd));
        bool allowCutPullback = cameraCutPullback != null && cameraCutPullback.enabled
            && (Application.isPlaying || (previewInEditMode && cameraCutPullback.previewInEditMode));
        if (allowCutPullback)
        {
            bool afterCutEnd = timeSec > cameraCutPullback.endTime;
            if (timeSec < cameraCutPullback.startTime || (afterCutEnd && !cameraCutPullback.holdAtEnd && !allowStage3Cam))
            {
                allowCutPullback = false;
            }
        }

        bool allowRecoil = !allowCutPullback && cameraRecoil != null && cameraRecoil.enabled
            && (Application.isPlaying || (previewInEditMode && cameraRecoil.previewInEditMode));
        bool beforeRecoil = allowRecoil && timeSec < cameraRecoil.startTime;
        if (allowRecoil)
        {
            bool afterEnd = timeSec > cameraRecoil.endTime;
            if (timeSec < cameraRecoil.startTime || (afterEnd && !cameraRecoil.holdAtEnd))
            {
                allowRecoil = false;
            }
        }

        bool stage3SwayWindow = allowStage3Cam && IsInStage3Window(timeSec);
        if (stage3SwayWindow) giantMeteor.EnsureStage4CameraShake(false, cameraBumpySway);
        float lookPb = stage3SwayWindow ? Stage4LookProgress(timeSec) : 0f;
        bool stage4ShakeActive = stage3SwayWindow && lookPb > 0f
            && giantMeteor.stage4CameraShake != null && giantMeteor.stage4CameraShake.enabled
            && (Application.isPlaying || (previewInEditMode && giantMeteor.previewInEditMode && giantMeteor.stage4CameraShake.previewInEditMode));
        bool stage3ShakeActive = stage3SwayWindow && lookPb < 1f
            && cameraBumpySway != null && cameraBumpySway.enabled
            && (Application.isPlaying || (previewInEditMode && cameraBumpySway.previewInEditMode))
            && giantMeteor.stage3ReuseCameraShake;
        bool allowSway = stage3SwayWindow
            ? (stage3ShakeActive || stage4ShakeActive)
            : (cameraBumpySway != null && cameraBumpySway.enabled
                && (Application.isPlaying || (previewInEditMode && cameraBumpySway.previewInEditMode))
                && timeSec >= cameraBumpySway.startTime && timeSec <= cameraBumpySway.endTime);

        if (!allowCutPullback && !allowRecoil && !beforeRecoil && !allowSway)
        {
            return;
        }

        Camera cam = null;
        if (allowCutPullback && cameraCutPullback.targetCamera != null && cameraCutPullback.targetCamera.cameraType == CameraType.Game)
        {
            cam = cameraCutPullback.targetCamera;
        }
        if (cam == null && (allowRecoil || beforeRecoil))
        {
            cam = ResolveRecoilCamera();
        }
        if (cam == null && allowSway && cameraBumpySway != null && cameraBumpySway.targetCamera != null && cameraBumpySway.targetCamera.cameraType == CameraType.Game)
        {
            cam = cameraBumpySway.targetCamera;
        }
        if (cam == null)
        {
            cam = ResolveRecoilCamera();
        }
        if (cam == null) return;

        Transform camTf = cam.transform;
        Vector3 totalPosDelta = Vector3.zero;
        Quaternion totalRotDelta = Quaternion.identity;
        float actualFovDelta = 0f;
        float clampedFov = cam.fieldOfView;
        Vector3 swayUpAxis = camTf.up;
        Vector3 swayRightAxis = camTf.right;
        float swayScale = 1f;

        if (allowCutPullback && TryGetCutPullbackControlPoints(
                out Camera cutCam,
                out Vector3 p0,
                out Vector3 p1,
                out Vector3 p2,
                out Quaternion startRot,
                out Quaternion endRot,
                out float resolvedStartFov))
        {
            if (cutCam != null)
            {
                cam = cutCam;
                camTf = cam.transform;
            }

            Vector3 desiredWorldPos;
            Quaternion desiredWorldRot;
            if (allowStage3Cam)
            {
                Vector3 horizFwd = endRot * Vector3.forward;
                horizFwd.y = 0f;
                horizFwd = horizFwd.sqrMagnitude > 1e-4f ? horizFwd.normalized : Vector3.forward;
                Vector3 horizRight = Vector3.Cross(Vector3.up, horizFwd).normalized;
                Vector3 offset = giantMeteor.stage3CameraOffset;
                Vector3 stage3BasePos = p2 + horizRight * offset.x + Vector3.up * offset.y + horizFwd * offset.z;
                Quaternion stage3BaseRot = Quaternion.Normalize(Quaternion.LookRotation(horizFwd, Vector3.up) * Quaternion.Euler(giantMeteor.stage3CameraPitchDeg, giantMeteor.stage3CameraYawOffsetDeg, 0f));
                Vector3 stableFwd = Vector3.ProjectOnPlane(stage3BaseRot * Vector3.forward, Vector3.up).normalized;
                if (stableFwd.sqrMagnitude < 1e-4f) stableFwd = horizFwd;
                // 保持第三镜世界锚点不动，后退时碎地/气浪/粒子自然留在原地拉开透视。
                stage3StableCamera = cam;
                stage3StablePosition = stage3BasePos;
                stage3StableForward = stableFwd;
                desiredWorldPos = stage3BasePos;
                desiredWorldRot = stage3BaseRot;
                float stage3Fov = giantMeteor.stage3CameraFov;
                float pb = Stage3PullbackProgress(timeSec);
                if (pb > 0f)
                {
                    Vector3 pullRight = Vector3.Cross(Vector3.up, stableFwd).normalized;
                    Vector3 pull = giantMeteor.stage3PullbackCameraOffset;
                    desiredWorldPos = stage3BasePos + pullRight * (pull.x * pb) + Vector3.up * (pull.y * pb) + stableFwd * (pull.z * pb);
                    float pitch = Mathf.Lerp(giantMeteor.stage3CameraPitchDeg, giantMeteor.stage3PullbackCameraPitchDeg, pb);
                    desiredWorldRot = Quaternion.Normalize(Quaternion.LookRotation(horizFwd, Vector3.up) * Quaternion.Euler(pitch, giantMeteor.stage3CameraYawOffsetDeg, 0f));
                    stage3Fov = Mathf.Lerp(stage3Fov, giantMeteor.stage3PullbackCameraFov, pb);
                }
                stage3PullbackAnchorPosition = desiredWorldPos;
                if (!cam.orthographic) clampedFov = Mathf.Clamp(stage3Fov, 10f, 150f);
            }
            else
            {
                float span = Mathf.Max(cameraCutPullback.endTime - cameraCutPullback.startTime, 0.0001f);
                float localT = Mathf.Max(0f, timeSec - cameraCutPullback.startTime);
                float u = Mathf.Clamp01(localT / span);

                float moveS = cameraCutPullback.MotionAt(u);
                float pitchS = moveS;
                if (cameraCutPullback.lockEndPose)
                {
                    float remaining = 1f - Mathf.Clamp01(localT / Mathf.Clamp(cameraCutPullback.pitchReturnSeconds,0.001f,span));
                    pitchS = 1f - remaining * remaining; // 前段快速压回，末端角速度归零
                }
                float fovS = cameraCutPullback.fovCurve != null
                    ? Mathf.Clamp01(cameraCutPullback.fovCurve.Evaluate(u))
                    : u;

                desiredWorldPos = EvaluateQuadraticBezier(p0, p1, p2, moveS);
                desiredWorldRot = Quaternion.Slerp(startRot,endRot,pitchS);

                // 切场瞬间绝对秒数临界阻尼冲量（与轨道总时长解耦，保证瞬间抽拽顿挫干脆利落）
                float peakSec = Mathf.Clamp(cameraCutPullback.whipImpulsePeakSec, 0.03f, 0.30f);
                float impulseT = localT / peakSec;
                float whipImpulse = (impulseT > 0f && impulseT < 14f)
                    ? impulseT * Mathf.Exp(1f - impulseT) * (1f - u * u)
                    : 0f;

                if (whipImpulse > 1e-4f && (Mathf.Abs(cameraCutPullback.whipPitchKick) > 1e-4f || Mathf.Abs(cameraCutPullback.whipRollKick) > 1e-4f))
                {
                    Quaternion whipKickRot = Quaternion.Euler(
                        cameraCutPullback.whipPitchKick * whipImpulse,
                        0f,
                        cameraCutPullback.whipRollKick * whipImpulse);
                    desiredWorldRot = Quaternion.Normalize(desiredWorldRot * whipKickRot);
                }
                if (!cam.orthographic)
                {
                    float targetFov = Mathf.Clamp(cameraCutPullback.targetFov, 10f, 150f);
                    float baseCutFov = Mathf.Lerp(resolvedStartFov, targetFov, fovS);
                    float overshootFov = cameraCutPullback.fovOvershoot * whipImpulse;
                    clampedFov = Mathf.Clamp(baseCutFov + overshootFov, 10f, 150f);
                }
            }

            Quaternion desiredLocalRot = camTf.parent != null
                ? Quaternion.Normalize(Quaternion.Inverse(camTf.parent.rotation) * desiredWorldRot)
                : desiredWorldRot;

            totalPosDelta = desiredWorldPos - camTf.position;
            totalRotDelta = Quaternion.Normalize(Quaternion.Inverse(camTf.localRotation) * desiredLocalRot);

            if (!cam.orthographic) actualFovDelta = clampedFov - cam.fieldOfView;

            swayUpAxis = desiredWorldRot * Vector3.up;
            swayRightAxis = desiredWorldRot * Vector3.right;
            swayScale = Mathf.Max(0f, cameraCutPullback.swayMultiplier);
        }
        else if (allowRecoil)
        {
            float span = Mathf.Max(cameraRecoil.endTime - cameraRecoil.startTime, 0.0001f);
            float localT = Mathf.Max(0f, timeSec - cameraRecoil.startTime);
            float u = Mathf.Clamp01(localT / span);

            float disp = cameraRecoil.recoilCurve != null
                ? Mathf.Max(0f, cameraRecoil.recoilCurve.Evaluate(u))
                : u;

            Vector3 backDir;
            if (cameraRecoil.pushAwayFromCenter)
            {
                Vector3 away = camTf.position - transform.position;
                backDir = away.sqrMagnitude > 0.0001f ? away.normalized : -camTf.forward;
            }
            else
            {
                backDir = -camTf.forward;
            }

            totalPosDelta += backDir * (cameraRecoil.recoilDistance * disp);

            if (!cam.orthographic)
            {
                clampedFov = cameraRecoil.EvaluateFov(u,disp);
                actualFovDelta = clampedFov - cam.fieldOfView;
            }

            // 临界阻尼冲击微仰抬头：起爆瞬间急扬（峰值约 u=0.14），随后无回弹平滑回正至 0°
            float pitchAmt = cameraRecoil.pitchKick;
            if (Mathf.Abs(pitchAmt) > 1e-4f && u > 0f && u < 1f)
            {
                float pT = u * 6.5f;
                float pitchEnv = pT * Mathf.Exp(1f - pT) * (1f - u * u);
                float pitchDeg = pitchAmt * pitchEnv;
                if (Mathf.Abs(pitchDeg) > 1e-4f)
                {
                    // Unity 左手系中绕局部 +X 轴负角为抬头（上仰）
                    totalRotDelta = Quaternion.AngleAxis(-pitchDeg, Vector3.right);
                }
            }
        }
        else if (beforeRecoil && !cam.orthographic)
        {
            clampedFov = cameraRecoil.EvaluateFov(0f,0f);
            actualFovDelta = clampedFov - cam.fieldOfView;
        }

        if (!stage3StableCamera && IsInStage3Window(timeSec))
        {
            stage3StableCamera = cam;
            stage3StablePosition = camTf.position + totalPosDelta;
            stage3PullbackAnchorPosition = stage3StablePosition;
            stage3StableForward = Vector3.ProjectOnPlane((camTf.rotation * totalRotDelta) * Vector3.forward, Vector3.up).normalized;
        }

        if (allowSway)
        {
            Vector3 finalEuler = Vector3.zero;
            Vector2 finalBL = Vector2.zero;
            bool applyBase = false;
            if (!stage3SwayWindow || stage3ShakeActive)
            {
                var sway = cameraBumpySway;
                float localT = Mathf.Max(0f, timeSec - sway.startTime);
                float env = 1f;
                if (stage3SwayWindow)
                    swayScale = giantMeteor.stage3CameraShakeMultiplier * Mathf.Lerp(0.8f, giantMeteor.stage3CameraShakeRamp, Stage3Progress(timeSec));
                else if (sway.envelopeCurve != null)
                    env = Mathf.Max(0f, sway.envelopeCurve.Evaluate(Mathf.Clamp01(localT / Mathf.Max(sway.endTime - sway.startTime, 0.0001f))));
                float amp = env * Mathf.Max(0f, sway.overallStrength) * swayScale;
                applyBase = swayScale > 1e-4f && amp > 1e-4f;
                if (applyBase)
                    EvaluateShakeAxes(localT, amp, sway.swayFrequency, sway.bumpFrequency, sway.potholeIntensity, sway.noiseSeed,
                        sway.pitchDegrees, sway.yawDegrees, sway.rollDegrees, sway.verticalBounce, sway.lateralLurch, out finalEuler, out finalBL);
            }

            if (lookPb > 0f)
            {
                Vector3 euler4 = Vector3.zero;
                Vector2 bl4 = Vector2.zero;
                if (stage4ShakeActive)
                {
                    var s4 = giantMeteor.stage4CameraShake;
                    float s4Start = giantMeteor.stage3PullbackStartTime;
                    float s4End = Mathf.Max(s4Start + 0.05f, Stage3VisualEndTime());
                    float s4LocalT = Mathf.Max(0f, timeSec - s4Start);
                    float s4Progress = Mathf.Clamp01(s4LocalT / (s4End - s4Start));
                    float kick = s4.pullbackKick * Mathf.Sin(Mathf.Clamp01(Stage3PullbackProgress(timeSec)) * Mathf.PI);
                    float amp4 = Mathf.Max(0f, s4.strength) * (Mathf.Lerp(s4.startScale, s4.endScale, s4Progress) + kick);
                    EvaluateShakeAxes(s4LocalT, amp4, s4.swayFrequency, s4.bumpFrequency, s4.potholeIntensity, s4.noiseSeed,
                        s4.pitchDegrees, s4.yawDegrees, s4.rollDegrees, s4.verticalBounce, s4.lateralLurch, out euler4, out bl4);
                }
                // 各自按本镜时间采样，只混合最终角度与位移，避免频率变化牵动噪声相位。
                finalEuler = Vector3.Lerp(finalEuler, euler4, lookPb);
                finalBL = Vector2.Lerp(finalBL, bl4, lookPb);
            }
            if (applyBase || finalEuler.sqrMagnitude > 1e-8f)
                totalRotDelta = Quaternion.Normalize(totalRotDelta * Quaternion.Euler(finalEuler));
            totalPosDelta += swayUpAxis * finalBL.x + swayRightAxis * finalBL.y;
        }

        bool hasRot = totalRotDelta != Quaternion.identity;
        if (totalPosDelta.sqrMagnitude <= 1e-10f && !hasRot && Mathf.Abs(actualFovDelta) <= 1e-5f)
        {
            return;
        }

        hasStage4CameraPose = stage3SwayWindow && giantMeteor.stage3PullbackEnabled && timeSec >= giantMeteor.stage3PullbackStartTime;
        if (hasStage4CameraPose)
        {
            stage4BasePose = new Pose(camTf.localPosition, camTf.localRotation);
            stage4BaseFov = cam.fieldOfView;
        }
        camTf.position += totalPosDelta;
        if (hasRot)
        {
            camTf.localRotation = Quaternion.Normalize(camTf.localRotation * totalRotDelta);
        }
        if (!cam.orthographic)
        {
            cam.fieldOfView = clampedFov;
        }

        if (hasStage4CameraPose)
        {
            stage4AppliedPose = new Pose(camTf.localPosition, camTf.localRotation);
            stage4AppliedFov = cam.fieldOfView;
        }
        appliedCamRef = cam;
        appliedCamPosDelta = totalPosDelta;
        appliedCamRotDelta = totalRotDelta;
        appliedCamFovDelta = actualFovDelta;
        // 用含抖动的最终机位校正近景，整条轨迹始终按相同深度比例投影。
        if (stage2RainPrepared && rainMid != null) rainMid.position = camTf.position * (1f - rainMid.localScale.x);
        if (stage2RainPrepared) PositionRainForeground(camTf.position);
        hasAppliedCameraRecoil = true;
    }

    private void ClearOnlyCloudEyePulse()
    {
        if (cloudEyePulseActive)
        {
            cloudEyePulseActive = false;
            CloudExerRendererFeatureV3.ClearSuperstormPulse(this);
        }
    }

    public void RestoreMeteorEmergence()
    {
        ClearOnlyCloudEyePulse();
    }

    public void RestoreYHSmoke()
    {
        if (!hasAppliedMeteorState) return;

        if (!Application.isPlaying && cachedMeteorParticles != null)
        {
            for (int i = 0; i < cachedMeteorParticles.Length; i++)
            {
                if (cachedMeteorParticles[i] != null)
                {
                    cachedMeteorParticles[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
        }

        if (appliedRockVisual != null)
        {
            appliedRockVisual.localRotation = savedRockLocalRot;
        }

        if (appliedMeteorRoot != null)
        {
            if (cachedMainBowShock != null)
            {
                cachedMainBowShock.RestoreParentSmokeLod();
            }
            appliedMeteorRoot.position = savedMeteorPos;
            appliedMeteorRoot.rotation = savedMeteorRot;
            appliedMeteorRoot.localScale = savedMeteorScale;
            if (appliedMeteorRoot.gameObject.activeSelf != savedMeteorActive)
            {
                appliedMeteorRoot.gameObject.SetActive(savedMeteorActive);
            }
        }

        appliedMeteorRoot = null;
        appliedRockVisual = null;
        cachedMeteorParticles = null;
        cachedMainBowShock = null;
        cachedMainFragments = null;
        hasAppliedMeteorState = false;
        meteorWasVisibleInPlay = false;
        lastMeteorAgeInPlay = -1f;
    }

    public Transform ResolveYHSmokeRoot()
    {
        if (yhSmokeTrack != null && yhSmokeTrack.targetRoot != null)
        {
            return yhSmokeTrack.targetRoot;
        }

        if (meteorEmergence != null && meteorEmergence.meteorRoot != null)
        {
            return meteorEmergence.meteorRoot;
        }

        if (cachedFallbackMeteorRoot != null)
        {
            return cachedFallbackMeteorRoot;
        }

        if (!searchedFallbackMeteorRoot || !Application.isPlaying)
        {
            Scene sc = gameObject.scene;
            if (sc.IsValid() && sc.isLoaded)
            {
                GameObject[] roots = sc.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    GameObject go = roots[i];
                    if (go != null && go.name == "YHSmoke")
                    {
                        cachedFallbackMeteorRoot = go.transform;
                        searchedFallbackMeteorRoot = true;
                        break;
                    }
                }
            }

            if (cachedFallbackMeteorRoot == null)
            {
                GameObject smokeObj = GameObject.Find("YHSmoke");
                if (smokeObj != null) cachedFallbackMeteorRoot = smokeObj.transform;
            }

            if (Application.isPlaying)
            {
                searchedFallbackMeteorRoot = true;
            }
        }

        return cachedFallbackMeteorRoot;
    }

    private Transform ResolveYHSmokeRock(Transform root)
    {
        if (yhSmokeTrack != null && yhSmokeTrack.rockVisual != null)
        {
            return yhSmokeTrack.rockVisual;
        }
        if (meteorEmergence != null && meteorEmergence.rockVisual != null)
        {
            return meteorEmergence.rockVisual;
        }
        return FindMeteorRockChild(root);
    }

    private Vector3 MeteorBaseScale(Transform root)
    {
        // 场景根节点 YHSmoke 用调校时的基础尺寸，避免把时间轴预览倍率再次乘入主陨石和克隆。
        if (root.parent == null && root.name == "YHSmoke" && yhSmokeTrack != null) return Vector3.one * (yhSmokeTrack.templateScale > 0f ? yhSmokeTrack.templateScale : YHSmokeTrack.DefaultTemplateScale);
        return hasAppliedMeteorState && root == appliedMeteorRoot ? savedMeteorScale : root.localScale;
    }

    private void EnsureYHSmokeSnapshot(Transform root, Transform explicitRock)
    {
        if (hasAppliedMeteorState && ReferenceEquals(appliedMeteorRoot, root))
        {
            Transform resolvedRock = explicitRock != null ? explicitRock : FindMeteorRockChild(root);
            if (!ReferenceEquals(appliedRockVisual, resolvedRock))
            {
                if (appliedRockVisual != null) appliedRockVisual.localRotation = savedRockLocalRot;
                appliedRockVisual = resolvedRock;
                savedRockLocalRot = resolvedRock != null ? resolvedRock.localRotation : Quaternion.identity;
            }
            return;
        }

        if (hasAppliedMeteorState)
        {
            RestoreYHSmoke();
        }

        if (root == null) return;

        appliedMeteorRoot = root;
        savedMeteorPos = root.position;
        savedMeteorRot = root.rotation;
        savedMeteorScale = MeteorBaseScale(root); // 预览中重新绑定时，保存和还原仍使用模板基础尺寸。
        savedMeteorActive = root.gameObject.activeSelf;

        appliedRockVisual = explicitRock != null ? explicitRock : FindMeteorRockChild(root);
        savedRockLocalRot = appliedRockVisual != null ? appliedRockVisual.localRotation : Quaternion.identity;
        cachedMeteorParticles = root.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
        cachedMainBowShock = root.GetComponentInChildren<MeteorBowShock>(includeInactive: true);
        cachedMainFragments = root.GetComponentInChildren<MeteorSecondaryFragments>(includeInactive: true);
        hasAppliedMeteorState = true;
        meteorWasVisibleInPlay = false;
        lastMeteorAgeInPlay = -1f;
    }

    private struct FixedCameraBasis
    {
        public Vector3 origin;
        public Vector3 forward;
        public Vector3 right;
        public Vector3 up;
        public float tanHalfFov;
        public float aspect;
        public bool ortho;
        public float orthoSize;
        public bool hasCamera;

        public Vector3 ProjectViewportPoint(float depth, Vector2 vp, bool useViewportAnchor, Vector2 lateralOffset)
        {
            Vector3 pos = origin + forward * depth;
            if (hasCamera && useViewportAnchor)
            {
                float halfH = ortho ? orthoSize : tanHalfFov * depth;
                float halfW = halfH * aspect;
                float ndcX = (vp.x - 0.5f) * 2f;
                float ndcY = (vp.y - 0.5f) * 2f;
                pos += right * (ndcX * halfW) + up * (ndcY * halfH);
            }
            pos += right * lateralOffset.x + up * lateralOffset.y;
            return pos;
        }
    }

    private FixedCameraBasis ResolveFixedYHSmokeCameraBasis(bool followMainCameraAxis)
    {
        FixedCameraBasis basis = new FixedCameraBasis
        {
            origin = transform.position,
            forward = Vector3.up,
            right = Vector3.right,
            up = Vector3.forward,
            aspect = 16f / 9f,
            ortho = false,
            orthoSize = 5f,
            hasCamera = false
        };

        if (!followMainCameraAxis) return basis;

        Camera cam = ResolveRecoilCamera();
        if (cam == null) return basis;

        // 读取已无损归位的基准相机，并直接锁定到爆炸震退定格后的最终视锥（u=1），
        // 保证所有陨石的 startPos 与 endPos 在世界空间纹丝不动，绝不因相机震退而中途折弯
        Transform camTf = cam.transform;
        basis.origin = camTf.position;
        basis.forward = camTf.forward;
        basis.right = camTf.right;
        basis.up = camTf.up;
        basis.aspect = Mathf.Max(cam.aspect, 0.1f);
        basis.ortho = cam.orthographic;
        basis.orthoSize = cam.orthographicSize;
        basis.hasCamera = true;
        float fov = cam.fieldOfView;

        if (cameraRecoil != null && cameraRecoil.enabled && cameraRecoil.holdAtEnd)
        {
            float endDisp = cameraRecoil.recoilCurve != null
                ? Mathf.Max(0f, cameraRecoil.recoilCurve.Evaluate(1f))
                : 1f;
            Vector3 backDir;
            if (cameraRecoil.pushAwayFromCenter)
            {
                Vector3 away = basis.origin - transform.position;
                backDir = away.sqrMagnitude > 0.0001f ? away.normalized : -basis.forward;
            }
            else
            {
                backDir = -basis.forward;
            }
            basis.origin += backDir * (cameraRecoil.recoilDistance * endDisp);

            if (!basis.ortho) fov = cameraRecoil.EvaluateFov(1f,endDisp);
        }

        if (!basis.ortho) basis.tanHalfFov = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
        return basis;
    }
}
