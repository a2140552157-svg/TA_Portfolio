using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class BurstSequenceController
{
    private static Transform FindMeteorRockChild(Transform root)
    {
        if (root == null) return null;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child == null) continue;
            string n = child.name;
            if (n.IndexOf("BowShock", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Fragment", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                continue;
            }
            if (n.IndexOf("MeteorRock", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("陨石", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Rock", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return child;
            }
        }
        return null;
    }

    private void EvaluateMeteorEmergence(float timeSec)
    {
        if (meteorEmergence == null || !meteorEmergence.enabled)
        {
            RestoreMeteorEmergence();
            return;
        }

        if (!Application.isPlaying && (!previewInEditMode || !meteorEmergence.previewInEditMode))
        {
            RestoreMeteorEmergence();
            return;
        }

        float start = meteorEmergence.startTime;
        float end = Mathf.Max(meteorEmergence.endTime, start + 0.05f);
        float span = end - start;
        bool inWindow = timeSec >= start && timeSec <= end;
        float u = inWindow ? Mathf.Clamp01((timeSec - start) / span) : (timeSec < start ? 0f : 1f);

        // 超级风暴云洞动态炸开 + 炽热金橙白核联动（纯非破坏性全局脉冲覆盖；YHSmoke 已独立至 yhSmokeTrack 轨道控制）
        if (inWindow && meteorEmergence.linkCloudEyeBreach)
        {
            float eyeOpen = meteorEmergence.eyeOpenCurve != null
                ? Mathf.Clamp01(meteorEmergence.eyeOpenCurve.Evaluate(u))
                : 1f;
            float colorBlend = meteorEmergence.glowColorBlendCurve != null
                ? Mathf.Clamp01(meteorEmergence.glowColorBlendCurve.Evaluate(u))
                : eyeOpen;

            if (eyeOpen > 0.001f || colorBlend > 0.001f)
            {
                cloudEyePulseActive = true;
                CloudExerRendererFeatureV3.SetSuperstormPulse(this, new CloudExerRendererFeatureV3.SuperstormCinematicPulse
                {
                    active = true,
                    eyeOpenAmount = eyeOpen,
                    eyeRadiusBoost = meteorEmergence.eyeRadiusBoost * eyeOpen,
                    glowIntensityAdd = meteorEmergence.glowIntensityAdd * eyeOpen,
                    glowColorBlend = colorBlend,
                    breachGlowColor = meteorEmergence.breachGlowColor,
                    breachCoreColor = meteorEmergence.breachCoreColor
                });
            }
            else
            {
                ClearOnlyCloudEyePulse();
            }
        }
        else
        {
            ClearOnlyCloudEyePulse();
        }
    }

    private void EvaluateYHSmoke(float timeSec)
    {
        if (yhSmokeTrack == null || !yhSmokeTrack.enabled)
        {
            RestoreYHSmoke();
            return;
        }

        if (!Application.isPlaying && (!previewInEditMode || !yhSmokeTrack.previewInEditMode))
        {
            RestoreYHSmoke();
            return;
        }

        Transform root = ResolveYHSmokeRoot();
        if (root == null)
        {
            if (hasAppliedMeteorState) RestoreYHSmoke();
            return;
        }

        EnsureYHSmokeSnapshot(root, ResolveYHSmokeRock(root));

        float start = yhSmokeTrack.startTime;
        float end = Mathf.Max(yhSmokeTrack.endTime, start + 0.05f);
        bool inWindow = timeSec >= start && timeSec <= end;

        if (!inWindow)
        {
            if (yhSmokeTrack.hideOutsideWindow)
            {
                if (root.gameObject.activeSelf)
                {
                    root.gameObject.SetActive(false);
                }
                meteorWasVisibleInPlay = false;
                lastMeteorAgeInPlay = -1f;
            }
            else
            {
                RestoreYHSmoke();
            }
            return;
        }

        float span = end - start;
        float u = Mathf.Clamp01((timeSec - start) / span);
        float meteorAgeSec = Mathf.Max(0f, timeSec - start);
        float baseSizeMul = Mathf.Max(0.01f, yhSmokeTrack.overallScale);

        if (yhSmokeTrack.drivePlungeTrajectory)
        {
            float diveT = (yhSmokeTrack.diveProgressCurve != null && yhSmokeTrack.diveProgressCurve.length > 0)
                ? Mathf.Clamp01(yhSmokeTrack.diveProgressCurve.Evaluate(u))
                : u;
            float curveScaleMul = (yhSmokeTrack.scaleCurve != null && yhSmokeTrack.scaleCurve.length > 0)
                ? Mathf.Max(0.01f, yhSmokeTrack.scaleCurve.Evaluate(u))
                : 1f;

            FixedCameraBasis basis = ResolveFixedYHSmokeCameraBasis(yhSmokeTrack.followMainCameraAxis);
            Vector2 startVp = yhSmokeTrack.startViewport;
            Vector2 endVp = yhSmokeTrack.startViewport + yhSmokeTrack.endViewportDelta;
            Vector3 startPos = basis.ProjectViewportPoint(yhSmokeTrack.spawnDistance, startVp, yhSmokeTrack.useScreenViewportAnchor, yhSmokeTrack.lateralOffset);
            Vector3 endPos = basis.ProjectViewportPoint(yhSmokeTrack.endDistance, endVp, yhSmokeTrack.useScreenViewportAnchor, yhSmokeTrack.lateralOffset);

            // 严格沿世界空间 3D 直线 startPos -> endPos 推进：透视投影下画面轨迹与 3D 速度方向全程 100% 笔直，绝不拐弯
            Vector3 targetPos = Vector3.Lerp(startPos, endPos, diveT);

            root.position = targetPos;
            root.localScale = MeteorBaseScale(root) * (baseSizeMul * curveScaleMul);

            if (yhSmokeTrack.alignMeteorForward)
            {
                // MeteorBowShock 局部 -Z 为迎风鼻尖，+Z 为拖尾方向：全程共线指向起点高空
                Vector3 tailDir = startPos - endPos;
                if (tailDir.sqrMagnitude < 0.0001f)
                {
                    tailDir = targetPos - basis.origin;
                }
                if (tailDir.sqrMagnitude < 0.0001f)
                {
                    tailDir = basis.forward;
                }
                tailDir.Normalize();
                Vector3 upRef = Vector3.Cross(tailDir, basis.right).sqrMagnitude > 0.001f ? basis.up : Vector3.forward;
                root.rotation = Quaternion.LookRotation(tailDir, upRef);
            }
            else
            {
                root.rotation = savedMeteorRot;
            }
        }
        else
        {
            root.position = savedMeteorPos;
            root.rotation = savedMeteorRot;
            root.localScale = MeteorBaseScale(root) * baseSizeMul;
        }

        if (appliedRockVisual != null)
        {
            if (yhSmokeTrack.rockSpinSpeed.sqrMagnitude > 0.0001f)
            {
                appliedRockVisual.localRotation = savedRockLocalRot * Quaternion.Euler(yhSmokeTrack.rockSpinSpeed * meteorAgeSec);
            }
            else
            {
                appliedRockVisual.localRotation = savedRockLocalRot;
            }
        }

        if (Application.isPlaying)
        {
            bool restarted = !meteorWasVisibleInPlay || meteorAgeSec + 0.05f < lastMeteorAgeInPlay;
            if (!root.gameObject.activeSelf)
            {
                root.gameObject.SetActive(true);
            }
            if (cachedMainBowShock != null) cachedMainBowShock.RefreshLodNow();
            if (cachedMainFragments != null) cachedMainFragments.RefreshLodNow();
            if (restarted && cachedMeteorParticles != null)
            {
                for (int i = 0; i < cachedMeteorParticles.Length; i++)
                {
                    ParticleSystem ps = cachedMeteorParticles[i];
                    if (ps == null) continue;
                    ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ps.Play(false);
                }
            }
            meteorWasVisibleInPlay = true;
            lastMeteorAgeInPlay = meteorAgeSec;
        }
        else
        {
            if (!root.gameObject.activeSelf)
            {
                root.gameObject.SetActive(true);
            }
            if (cachedMainBowShock != null) cachedMainBowShock.RefreshLodNow();
            if (cachedMainFragments != null) cachedMainFragments.RefreshLodNow();
            if (yhSmokeTrack.simulateParticlesInEditMode && cachedMeteorParticles != null)
            {
                for (int i = 0; i < cachedMeteorParticles.Length; i++)
                {
                    ParticleSystem ps = cachedMeteorParticles[i];
                    if (ps == null) continue;
                    ps.Simulate(meteorAgeSec, withChildren: false, restart: true, fixedTimeStep: false);
                }
            }
        }
    }

    public bool AlignYHSmokeToDefault()
    {
        if (yhSmokeTrack == null) yhSmokeTrack = new YHSmokeTrack();
        float targetStart = 1.55f;
        float targetEnd = Mathf.Max(
            4.87f,
            meteorEmergence != null ? meteorEmergence.endTime : 4.87f,
            targetStart + 0.5f);
        yhSmokeTrack.startTime = targetStart;
        yhSmokeTrack.endTime = targetEnd;
        if (totalDuration < yhSmokeTrack.endTime)
        {
            totalDuration = yhSmokeTrack.endTime;
        }
        return true;
    }

    public bool AlignMeteorTrackToExplosion()
    {
        if (meteorEmergence == null) meteorEmergence = new MeteorEmergenceTrack();
        float baseStart = stageCutTime > 0.05f ? stageCutTime : 1.18f;
        meteorEmergence.startTime = baseStart;
        meteorEmergence.endTime = Mathf.Max(totalDuration, baseStart + 4.02f);
        if (totalDuration < meteorEmergence.endTime)
        {
            totalDuration = meteorEmergence.endTime;
        }
        return true;
    }

    public CloudEyeScreenSpaceMeteor ResolveGiantMeteor()
    {
        if (giantMeteor != null && giantMeteor.targetMeteor != null)
        {
            return giantMeteor.targetMeteor;
        }

        if (cachedFallbackGiantMeteor != null)
        {
            return cachedFallbackGiantMeteor;
        }

        if (!searchedFallbackGiantMeteor || !Application.isPlaying)
        {
            Scene sc = gameObject.scene;
            if (sc.IsValid() && sc.isLoaded)
            {
                GameObject[] roots = sc.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    GameObject root = roots[i];
                    if (root == null || root.name != "陨石") continue;
                    if (root.GetComponent<ParticleSystem>() != null) continue;
                    CloudEyeScreenSpaceMeteor comp = root.GetComponent<CloudEyeScreenSpaceMeteor>();
                    if (comp != null)
                    {
                        cachedFallbackGiantMeteor = comp;
                        searchedFallbackGiantMeteor = true;
                        break;
                    }
                }
            }
            if (Application.isPlaying)
            {
                searchedFallbackGiantMeteor = true;
            }
        }
        return cachedFallbackGiantMeteor;
    }

    public void RestoreGiantMeteor()
    {
        if (appliedGiantMeteor != null)
        {
            appliedGiantMeteor.ClearTimelineControl(this);
            appliedGiantMeteor = null;
        }
    }

    private void EvaluateGiantMeteor(float timeSec)
    {
        if (giantMeteor == null || !giantMeteor.enabled)
        {
            RestoreGiantMeteor();
            return;
        }

        if (!Application.isPlaying && (!previewInEditMode || !giantMeteor.previewInEditMode))
        {
            RestoreGiantMeteor();
            return;
        }

        CloudEyeScreenSpaceMeteor meteor = ResolveGiantMeteor();
        if (meteor == null)
        {
            RestoreGiantMeteor();
            return;
        }

        if (appliedGiantMeteor != null && !ReferenceEquals(appliedGiantMeteor, meteor))
        {
            appliedGiantMeteor.ClearTimelineControl(this);
        }
        appliedGiantMeteor = meteor;

        float start = giantMeteor.startTime;
        float end = Mathf.Max(giantMeteor.endTime, start + 0.05f);
        bool inWindow = timeSec >= start && timeSec <= end;
        float s3Start = giantMeteor.stage3StartTime;
        float s3End = Mathf.Max(giantMeteor.stage3EndTime, s3Start + 0.05f);
        bool inStage3 = IsInStage3Window(timeSec);
        float pb = inStage3 ? Stage3PullbackProgress(timeSec) : 0f;

        if (!inWindow && !inStage3)
        {
            if (giantMeteor.hideOutsideWindow)
            {
                meteor.SetTimelineControl(this, new CloudEyeScreenSpaceMeteor.TimelineControlState
                {
                    active = true,
                    visible = false,
                    screenRatioMultiplier = 1f,
                    viewportOffsetDelta = Vector2.zero
                });
            }
            else
            {
                RestoreGiantMeteor();
            }
            ApplyStage2OuterSkirtSpreadOverride(timeSec);
            return;
        }

        float span = end - start;
        float u = Mathf.Clamp01((timeSec - start) / span);
        float scaleMul = giantMeteor.scaleMultiplierCurve != null
            ? Mathf.Max(0.01f, giantMeteor.scaleMultiplierCurve.Evaluate(u))
            : 1f;

        bool useStage2 = false;
        Vector3 stage2Dir = Vector3.up;
        float stage2HalfAngle = 46f;
        Vector3 stage2HorizFwd = Vector3.forward;
        if (inStage3 || giantMeteor.stage2OverrideEnabled)
        {
            float switchTime = (giantMeteor.stage2SyncWithCameraCut && cameraCutPullback != null && cameraCutPullback.enabled)
                ? cameraCutPullback.startTime
                : giantMeteor.stage2SwitchTime;
            if (inStage3 || timeSec >= switchTime - 0.0001f)
            {
                useStage2 = true;
                // 取出切场后纯净的世界水平前向（不受相机震荡或甩镜顿挫影响，陨石稳稳钉在天空云洞里）
                Vector3 horizFwd = Vector3.forward;
                if (TryGetCutPullbackControlPoints(
                        out _,
                        out _,
                        out _,
                        out _,
                        out Quaternion cutStartRot,
                        out _,
                        out _))
                {
                    Vector3 f = cutStartRot * Vector3.forward;
                    f.y = 0f;
                    if (f.sqrMagnitude > 1e-4f) horizFwd = f.normalized;
                }
                else
                {
                    Camera cam = ResolveRecoilCamera();
                    if (cam != null)
                    {
                        Vector3 f = cam.transform.forward;
                        f.y = 0f;
                        if (f.sqrMagnitude < 1e-4f)
                        {
                            f = -cam.transform.up;
                            f.y = 0f;
                        }
                        if (f.sqrMagnitude > 1e-4f) horizFwd = f.normalized;
                    }
                }

                float yawOffsetDeg = inStage3 ? giantMeteor.stage3YawOffsetDeg : giantMeteor.stage2YawOffsetDeg;
                if (Mathf.Abs(yawOffsetDeg) > 1e-3f)
                {
                    horizFwd = (Quaternion.AngleAxis(yawOffsetDeg, Vector3.up) * horizFwd).normalized;
                }

                stage2HorizFwd = horizFwd;
                // 云洞圆心方向由 stage2ElevationDeg 决定；陨石球心在其正上方额外抬升 stage2LiftDegrees（实现“陨石在云洞上方往下压”）
                float holeElevDeg = Mathf.Clamp(giantMeteor.stage2ElevationDeg, 10f, 125f);
                float holeElevRad = holeElevDeg * Mathf.Deg2Rad;
                Vector3 holeCenterDir = (horizFwd * Mathf.Cos(holeElevRad) + Vector3.up * Mathf.Sin(holeElevRad)).normalized;
                float elevDeg;
                if (inStage3)
                {
                    giantMeteor.EnsureStage4MeteorDescent();
                    float u3 = Mathf.Clamp01((timeSec - s3Start) / (s3End - s3Start));
                    float eased3 = Mathf.Pow(u3, Mathf.Clamp(giantMeteor.stage3DescentPower, 0.25f, 5f));
                    elevDeg = Mathf.Clamp(Mathf.Lerp(giantMeteor.stage3ElevationStartDeg, giantMeteor.stage3ElevationEndDeg, eased3), 5f, 130f);
                    stage2HalfAngle = Mathf.Clamp(Mathf.Lerp(giantMeteor.stage3AngularRadiusStartDeg, giantMeteor.stage3AngularRadiusEndDeg, eased3), 8f, 66f);
                    if (pb > 0f)
                    {
                        float targetElev = giantMeteor.stage3PullbackElevationDeg;
                        float targetHalfAngle = giantMeteor.stage3PullbackAngularRadiusDeg;
                        if (giantMeteor.stage4MeteorDescentEnabled)
                        {
                            float d = Stage4MeteorDescentProgress(timeSec);
                            targetElev -= giantMeteor.stage4MeteorDescentDegrees * d;
                            targetHalfAngle += giantMeteor.stage4MeteorAngularRadiusGrowDeg * d;
                        }
                        elevDeg = Mathf.Clamp(Mathf.Lerp(elevDeg, targetElev, pb), 5f, 130f);
                        stage2HalfAngle = Mathf.Clamp(Mathf.Lerp(stage2HalfAngle, targetHalfAngle, pb), 8f, 66f);
                    }
                    Stage3CurrentMeteorElevationDeg = elevDeg;
                    Stage3CurrentMeteorAngularRadiusDeg = stage2HalfAngle;
                }
                else
                {
                    float s2End = Mathf.Max(end, cameraCutPullback != null ? cameraCutPullback.endTime : end, switchTime + 0.1f);
                    float s2U = Mathf.Clamp01((timeSec - switchTime) / Mathf.Max(s2End - switchTime, 0.0001f));
                    // 柔和压境曲线（前中段稳沉压下）
                    float pressEased = 1f - (1f - s2U) * (1f - s2U);
                    elevDeg = Mathf.Clamp(giantMeteor.stage2ElevationDeg + giantMeteor.stage2LiftDegrees - giantMeteor.stage2DescentDegrees * pressEased, 5f, 130f);
                    stage2HalfAngle = Mathf.Clamp(giantMeteor.stage2AngularRadiusDeg * (1f + giantMeteor.stage2ScaleGrowth * pressEased), 8f, 66f);
                }
                float elevRad = elevDeg * Mathf.Deg2Rad;
                stage2Dir = (horizFwd * Mathf.Cos(elevRad) + Vector3.up * Mathf.Sin(elevRad)).normalized;

                // 同步叠加切场后独立的超级风暴漩涡云扩环/前移/压低覆写（仅 >= 3.05s 生效，绝不动前半段与全局资产）
                if (giantMeteor.stage2StormCloudOverride)
                {
                    CloudExerRendererFeatureV3.SuperstormCinematicPulse pulse = CloudExerRendererFeatureV3.ActiveSuperstormPulse;
                    if (!pulse.active)
                    {
                        pulse = new CloudExerRendererFeatureV3.SuperstormCinematicPulse
                        {
                            active = true,
                            eyeOpenAmount = 1f,
                            eyeRadiusBoost = meteorEmergence != null ? meteorEmergence.eyeRadiusBoost : 0.14f,
                            glowIntensityAdd = meteorEmergence != null ? meteorEmergence.glowIntensityAdd : 26f,
                            glowColorBlend = 1f,
                            breachGlowColor = meteorEmergence != null ? meteorEmergence.breachGlowColor : new Color(1.00f, 0.42f, 0.08f, 1f),
                            breachCoreColor = meteorEmergence != null ? meteorEmergence.breachCoreColor : new Color(1.00f, 0.90f, 0.62f, 1f)
                        };
                    }
                    pulse.radiusMultiplier = Mathf.Clamp(giantMeteor.stage2StormRadiusMultiplier, 0.3f, 3.2f);
                    pulse.eyeRadiusBoost += giantMeteor.stage2StormEyeRadiusBoost;
                    if (giantMeteor.stage2AlignStormToMeteor)
                    {
                        Camera alignCam = ResolveRecoilCamera();
                        Vector3 alignOrigin = alignCam != null ? alignCam.transform.position : transform.position;
                        pulse.alignCenterToSkyDir = true;
                        pulse.alignOriginWS = alignOrigin;
                        pulse.alignSkyDir = holeCenterDir;
                        pulse.centerOffsetXZ = new Vector2(stage2HorizFwd.x, stage2HorizFwd.z) * giantMeteor.stage2StormAlignOffsetForward;
                    }
                    else
                    {
                        pulse.alignCenterToSkyDir = false;
                        pulse.centerOffsetXZ = new Vector2(stage2HorizFwd.x, stage2HorizFwd.z) * giantMeteor.stage2StormCenterForwardOffset;
                    }
                    pulse.bottomHeightOffset = giantMeteor.stage2StormBottomHeightOffset;
                    pulse.funnelDroopAdd = giantMeteor.stage2StormFunnelDroopAdd;
                    pulse.glowIntensityAdd += inStage3 ? giantMeteor.stage3StormGlowBoost : giantMeteor.stage2StormGlowBoost;
                    cloudEyePulseActive = true;
                    CloudExerRendererFeatureV3.SetSuperstormPulse(this, pulse);
                }
            }
        }

        float bottomGlowStrength = inStage3 ? giantMeteor.stage3BottomGlowStrength : 0f;
        float lookProgress = inStage3 ? Stage4LookProgress(timeSec) : 0f;
        if (lookProgress > 0f) bottomGlowStrength = Mathf.Lerp(bottomGlowStrength, giantMeteor.stage4BottomGlowStrength, lookProgress);

        bool useFrontCloudOcc = !inStage3 && useStage2 && giantMeteor.stage2UseStormFrontCloudOcclusion;
        bool pureSolid = inStage3 || (useStage2 && !useFrontCloudOcc && giantMeteor.stage2PureSolidEntity);
        Vector2 frontDirXZ = new Vector2(stage2HorizFwd.x, stage2HorizFwd.z);
        if (frontDirXZ.sqrMagnitude > 1e-4f) frontDirXZ.Normalize();
        else frontDirXZ = Vector2.up;
        meteor.SetTimelineControl(this, new CloudEyeScreenSpaceMeteor.TimelineControlState
        {
            active = true,
            visible = true,
            screenRatioMultiplier = useStage2 ? 1f : scaleMul,
            viewportOffsetDelta = giantMeteor.viewportOffsetDelta,
            useStage2Override = useStage2,
            overrideMeteorVfx = inStage3,
            meteorVfxEnabled = giantMeteor.stage3EnableMeteorVfx,
            vaporForwardTiltDeg = inStage3 ? giantMeteor.stage3VaporTiltDeg : 0f,
            stage3BottomGlowStrength = bottomGlowStrength,
            stage2SkyDirection = stage2Dir,
            stage2AngularRadiusDeg = stage2HalfAngle,
            stage2OverrideCloudComposite = useFrontCloudOcc || pureSolid || giantMeteor.stage2OverrideCloudComposite,
            stage2CloudOcclusion = useFrontCloudOcc ? giantMeteor.stage2FrontCloudStrength : (pureSolid ? 0f : giantMeteor.stage2CloudOcclusion),
            stage2GlowWrap = useFrontCloudOcc ? giantMeteor.stage2FrontCloudGlowWrap : (pureSolid ? 0f : giantMeteor.stage2GlowWrap),
            stage2AerialHaze = useFrontCloudOcc ? 0f : (pureSolid ? 0f : giantMeteor.stage2AerialHaze),
            stage2FrontOnlyOcclusion = useFrontCloudOcc,
            stage2FrontPlaneDirXZ = frontDirXZ,
            stage2FrontCutoffRatio = giantMeteor.stage2FrontCloudCutoff,
            stage2FrontFeatherRatio = 0.24f
        });
        ApplyStage2OuterSkirtSpreadOverride(timeSec);
    }

    private void ApplyStage2OuterSkirtSpreadOverride(float timeSec)
    {
        if (giantMeteor == null)
        {
            return;
        }

        float switchTime = (giantMeteor.stage2SyncWithCameraCut && cameraCutPullback != null && cameraCutPullback.enabled)
            ? cameraCutPullback.startTime
            : giantMeteor.stage2SwitchTime;
        bool applyStage1SkipNormal = giantMeteor.stage1SkipNormalClouds
            && timeSec < switchTime - 0.0001f;
        bool applySeamless = giantMeteor.stage2OverrideEnabled
            && giantMeteor.stage2SeamlessCloudMerge
            && timeSec >= switchTime - 0.0001f;
        bool applySkirtSpread = giantMeteor.stage2OverrideOuterSkirtSpread
            && timeSec >= giantMeteor.stage2OuterSkirtSpreadTime - 0.0001f;

        if (!applyStage1SkipNormal && !applySeamless && !applySkirtSpread)
        {
            return;
        }

        CloudExerRendererFeatureV3.SuperstormCinematicPulse pulse = CloudExerRendererFeatureV3.ActiveSuperstormPulse;
        pulse.active = true;
        pulse.skipNormalClouds = applyStage1SkipNormal;
        if (applySeamless)
        {
            pulse.stage2SeamlessBlend = 1f;
            pulse.stage2EdgeErosion = Mathf.Clamp(giantMeteor.stage2EdgeErosionStrength, 0f, 1.6f);
            pulse.stage2HeightMerge = Mathf.Clamp01(giantMeteor.stage2HeightMergeStrength);
        }
        if (applySkirtSpread)
        {
            pulse.overrideOuterSkirtSpread = true;
            pulse.outerSkirtSpread = Mathf.Clamp(giantMeteor.stage2StormOuterSkirtSpread, 0f, 1.5f);
        }
        cloudEyePulseActive = true;
        CloudExerRendererFeatureV3.SetSuperstormPulse(this, pulse);
    }

    public bool AlignGiantMeteorAfterExplosion()
    {
        if (giantMeteor == null) giantMeteor = new GiantMeteorTrack();
        if (cameraBumpySway == null) cameraBumpySway = new CameraBumpySwayTrack();
        float explosionTime = stageCutTime > 0.05f
            ? stageCutTime
            : (meteorEmergence != null ? meteorEmergence.startTime : 1.18f);
        float start = Mathf.Round((explosionTime + 0.16f) * 100f) * 0.01f;
        float end = Mathf.Max(totalDuration, meteorEmergence != null ? meteorEmergence.endTime : 5.07f, start + 1.0f);
        giantMeteor.startTime = start;
        giantMeteor.endTime = end;
        return true;
    }
}
