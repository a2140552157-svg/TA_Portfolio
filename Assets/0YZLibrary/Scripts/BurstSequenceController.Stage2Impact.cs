using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class BurstSequenceController
{
    //--------------------Stage 2 impact burst--------------------
    //--------------------坑口碎石突起--------------------
    private Mesh ridgeMesh;
    private Material ridgeMaterial;
    private static float RidgeArmAngle(int arm) => arm * Mathf.PI * 0.5f + (SwarmHash01(29,arm,0) - 0.5f) * 0.30f;
    private static float RidgeBend(int arm,int step) => (SwarmHash01(29,arm,step + 1) - 0.5f) * 0.16f;
    private static Mesh BuildRidgeMesh()
    {
        var vertices = new List<Vector3>(3000);
        var normals = new List<Vector3>(3000);
        var uv = new List<Vector3>(3000);
        var anchors = new List<Vector2>(3000);
        var directions = new List<Vector2>(3000);
        var shapes = new List<Vector4>(3000);
        var indices = new List<int>(3000);
        Vector3[] top = new Vector3[6], foot = new Vector3[6];
        int id = 0;
        Vector2 Radial(float angle) => new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));
        float Hash(int channel) => SwarmHash01(731,id,channel);
        void Slab(Vector2 anchor,Vector2 dir,int zone,float width,float depth,float taper,float weight)
        {
            // 局部 +Z 从外侧合页指向断口，顶面保持共面，侧裙埋到最大翘起高度以下。
            float w = width * 0.5f, tip = w * taper, bias = Hash(6);
            float shear = (Hash(7) - 0.5f) * w * 0.28f;
            float skirt = zone == 0 ? 0.35f : zone == 1 ? 0.22f : 0.18f;
            top[0] = new Vector3(-w,0,0);
            top[1] = new Vector3(w,0,0);
            top[2] = new Vector3(Mathf.Lerp(w,tip,0.6f) + shear * 0.6f,0,depth * (0.55f + Hash(8) * 0.22f));
            top[3] = new Vector3(tip * (0.64f + bias * 0.26f) + shear,0,depth);
            top[4] = new Vector3(-tip * (0.65f + Hash(9) * 0.26f) + shear,0,depth * (0.92f + Hash(10) * 0.08f));
            top[5] = new Vector3(-Mathf.Lerp(w,tip,0.62f) + shear * 0.62f,0,depth * (0.52f + Hash(11) * 0.27f));
            for (int j = 0; j < 6; j++) foot[j] = top[j] - Vector3.up * skirt;
            void Triangle(Vector3 a,Vector3 b,Vector3 c,float face)
            {
                Vector3 normal = Vector3.Cross(b - a,c - a).normalized;
                void Vertex(Vector3 v)
                {
                    indices.Add(vertices.Count);
                    vertices.Add(v);
                    normals.Add(normal);
                    uv.Add(new Vector3(id,v.y < 0f ? 0f : 1f,depth));
                    anchors.Add(anchor);
                    directions.Add(dir);
                    shapes.Add(new Vector4(zone,face,weight,bias));
                }
                Vertex(a);
                Vertex(b);
                Vertex(c);
            }
            for (int j = 0; j < 6; j++)
            {
                int k = (j + 1) % 6;
                float face = j == 3 ? 0.5f : 0f;
                Triangle(foot[j],top[j],foot[k],face);
                Triangle(foot[k],top[j],top[k],face);
                if (j == 0 || j == 5) continue;
                Triangle(top[0],top[k],top[j],1f);
                Triangle(foot[0],foot[j],foot[k],0f);
            }
            id++;
        }
        //--------------------错落坑沿--------------------
        float Boundary(int j) => (j + (SwarmHash01(37,j % 14,2) - 0.5f) * 0.36f) * (2f * Mathf.PI / 14f);
        for (int j = 0; j < 14; j++)
        {
            float a = Boundary(j), b = Boundary(j + 1);
            Vector2 outDir = Radial((a + b) * 0.5f);
            float outer = Mathf.Lerp(1.02f,1.16f,Hash(1)), inner = Mathf.Lerp(0.62f,0.76f,Hash(2));
            float width = 2f * outer * Mathf.Tan((b - a) * 0.5f) * (j == 4 || j == 11 ? 0.68f : 0.96f);
            Slab(outDir * outer,-outDir,0,width,outer - inner,inner / outer,j == 2 || j == 9 ? 1f : Mathf.Lerp(0.43f,0.86f,Hash(3)));
        }
        //--------------------两岸共用裂线，优先存入四条裂带的首对翻板--------------------
        float[] stops = { 1.15f,1.96f,2.65f,3.22f,3.68f };
        for (int step = 0; step < 4; step++)
        for (int arm = 0; arm < 4; arm++)
        {
            float angle = RidgeArmAngle(arm);
            Vector2 radial = Radial(angle), side = new Vector2(radial.y,-radial.x);
            float bend = RidgeBend(arm,step);
            Vector2 center = radial * ((stops[step] + stops[step + 1]) * 0.5f) + side * bend;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float depth = (0.38f - step * 0.068f) * Mathf.Lerp(0.82f,1.11f,Hash(1));
                float width = (stops[step + 1] - stops[step]) * Mathf.Lerp(0.91f,1f,Hash(2));
                Slab(center + side * (sign * (depth + 0.014f)),-sign * side,1,width,depth,0.98f,1f - step * 0.26f);
            }
        }
        //--------------------裂带间的零散碎板--------------------
        for (int j = 0; j < 14; j++)
        {
            float angle = (j % 4 + Mathf.Lerp(0.27f,0.73f,Hash(0))) * Mathf.PI * 0.5f;
            float distance = 1.52f + (j / 4) * 0.76f + Hash(1) * 0.38f;
            Slab(Radial(angle) * distance,-Radial(angle + Hash(2) - 0.5f),2,Mathf.Lerp(0.24f,0.56f,Hash(3)),Mathf.Lerp(0.10f,0.23f,Hash(4)),0.78f,Mathf.Lerp(0.3f,1f,Hash(5)));
        }
        var mesh = new Mesh { name = "Stage2 Crust Slabs", hideFlags = HideFlags.HideAndDontSave };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetUVs(0,uv);
        mesh.SetUVs(1,anchors);
        mesh.SetUVs(2,directions);
        mesh.SetUVs(3,shapes);
        mesh.SetTriangles(indices,0,false);
        mesh.bounds = new Bounds(Vector3.zero,new Vector3(80f,6f,80f));
        mesh.UploadMeshData(true);
        return mesh;
    }
    private readonly Stage2FracturedGround fracturedGround = new Stage2FracturedGround();
    private void ReleaseRidgeResources()
    {
        if (ridgeMesh != null)
        {
            if (Application.isPlaying) Destroy(ridgeMesh);
            else DestroyImmediate(ridgeMesh);
            ridgeMesh = null;
        }
        if (ridgeMaterial != null)
        {
            if (Application.isPlaying) Destroy(ridgeMaterial);
            else DestroyImmediate(ridgeMaterial);
            ridgeMaterial = null;
        }
    }

    private bool EnsureRidgeResources()
    {
        if (ridgeMaterial == null)
        {
            var shader = Resources.Load<Shader>("Stage2ImpactRidges");
            if (shader == null) return false;
            ridgeMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, enableInstancing = true };
            ridgeMesh = BuildRidgeMesh();
        }
        return true;
    }

    internal static void ConfigureRidgeMaterial(Material ridgeMaterial, ImpactBurstStyle style, Texture noise)
    {
        ridgeMaterial.SetTexture("_NoiseTex",noise != null ? noise : Texture2D.grayTexture);
        ridgeMaterial.SetVector("_BurstRidge",new Vector4(style.ridgeScale,style.craterRadius * style.ridgeRadius,style.ridgeTilt,style.ridgeGlow));
        ridgeMaterial.SetFloat("_RidgeDuration",Mathf.Max(style.craterDuration,0.2f));
        ridgeMaterial.SetVector("_SlabControls",new Vector4(style.ridgeHeight,style.ridgeSpread,0f,0f));
    }

    internal static MeshRenderer CreateRidges(string label, Transform parent, Mesh ridgeMesh, Material ridgeMaterial)
    {
        var go = new GameObject(label) { hideFlags = HideFlags.HideAndDontSave };
        go.transform.SetParent(parent,false);
        go.AddComponent<MeshFilter>().sharedMesh = ridgeMesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = ridgeMaterial;
        renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; // 石板用程序化着色，避免不同探针拆分实例批次
        renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.enabled = false;
        return renderer;
    }
    private Mesh burstMesh;
    private readonly List<int> nearImpactOrder = new List<int>(16);
    private Material burstMaterial;
    private MaterialPropertyBlock burstBlock;
    private static readonly int BurstDataId = Shader.PropertyToID("_BurstData");
    private static readonly int MidImpactId = Shader.PropertyToID("_MidImpact");
    private static readonly int BurstSecondsId = Shader.PropertyToID("_BurstSeconds");
    private static readonly int CloseFaceId = Shader.PropertyToID("_CloseFace");

    private void PrepareImpactBurst(SwarmSlot slot,float size,float seed)
    {
        if (burstMaterial == null)
        {
            Shader shader = Resources.Load<Shader>("Stage2MeteorBurst");
            if (shader == null) return;
            burstMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, enableInstancing = true };
            burstBlock = new MaterialPropertyBlock();
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            void Quad(float x,float y,float dx,float dy,float id)
            {
                int n = vertices.Count;
                vertices.Add(new Vector3(x,y,id));
                vertices.Add(new Vector3(x + dx,y,id));
                vertices.Add(new Vector3(x + dx,y + dy,id));
                vertices.Add(new Vector3(x,y + dy,id));
                indices.Add(n); indices.Add(n + 1); indices.Add(n + 2);
                indices.Add(n); indices.Add(n + 2); indices.Add(n + 3);
            }
            Quad(-1,-1,2,2,-1f); // 同一子网格先画裂坑，再叠加地浪和穹顶
            Quad(-1,-1,2,2,0);
            const int columns = 64, rows = 14;
            for (int shell = 0; shell < 2; shell++)
            {
                int first = vertices.Count;
                float shellId = shell == 0 ? 1f : 1.8f;
                for (int j = 0; j <= rows; j++)
                    for (int k = 0; k <= columns; k++)
                    {
                        vertices.Add(new Vector3((float)k / columns,(float)j / rows,shellId));
                        if (k == columns || j == rows) continue;
                        int n = first + j * (columns + 1) + k, next = n + columns + 1;
                        indices.Add(n); indices.Add(n + 1); indices.Add(next + 1);
                        indices.Add(n); indices.Add(next + 1); indices.Add(next);
                    }
            }
            Quad(-1,0,2,1,2.8f);
            Quad(-1,-1,2,2,2);
            Quad(-1,-1,2,2,2.6f);
            for (int id = 3; id < 43; id++) Quad(-1,-1,2,2,id);
            for (int id = 43; id < 67; id++)
                for (int face = 0; face < 8; face++)
                    for (int corner = 0; corner < 3; corner++)
                    {
                        indices.Add(vertices.Count);
                        vertices.Add(new Vector3(face,corner,id));
                    }
            burstMesh = new Mesh { name = "Stage2 Meteor Burst", hideFlags = HideFlags.HideAndDontSave };
            burstMesh.SetVertices(vertices);
            burstMesh.SetTriangles(indices,0,false);
            burstMesh.bounds = new Bounds(Vector3.up * 1.5f,new Vector3(80f,18f,80f));
            burstMesh.UploadMeshData(true);
        }
        if (slot.burst == null)
        {
            var go = new GameObject("Impact Burst") { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(rainImpactGroup,false);
            go.AddComponent<MeshFilter>().sharedMesh = burstMesh;
            slot.burst = go.AddComponent<MeshRenderer>();
            slot.burst.sharedMaterial = burstMaterial;
            slot.burst.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            slot.burst.receiveShadows = false;
        }
        slot.burst.enabled = false;
        slot.burst.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; // 自发光爆炸不读取探针，复用时也保持一致。
        slot.burst.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        slot.burst.transform.position = slot.rainTo + Vector3.up * 0.035f;
        slot.burst.transform.localScale = Vector3.one * size;
        slot.burstSeed = seed;
        var style = Stage2Rain.impact.burstStyle;
        if (style.craterRadius <= 0.001f || style.craterDuration <= 0.001f) return;
        if (!EnsureRidgeResources()) return;
        if (style.ridgeScale <= 0.001f) return;
        if (slot.burstRidges == null) slot.burstRidges = CreateRidges("Impact Ridges", rainImpactGroup, ridgeMesh, ridgeMaterial);
        slot.burstRidges.enabled = false;
        slot.burstRidges.transform.position = slot.rainTo;
        slot.burstRidges.transform.localScale = Vector3.one * size;
    }

    private void EvaluateImpactBurst(SwarmSlot slot,float elapsed,Stage2ImpactSettings cfg,bool midImpact)
    {
        float duration = Mathf.Max(cfg.burstDuration,0.05f);
        float totalDuration = cfg.burstStyle.craterRadius > 0.001f ? Mathf.Max(duration,cfg.burstStyle.craterDuration) : duration;
        bool visible = cfg.burstEnabled && elapsed >= 0f && elapsed < totalDuration;
        if (slot.burst.enabled != visible) slot.burst.enabled = visible;
        bool ridgeVisible = visible && slot.burstRidges != null && cfg.burstStyle.ridgeScale > 0.001f && cfg.burstStyle.craterRadius > 0.001f && elapsed < cfg.burstStyle.craterDuration;
        if (slot.burstRidges != null && slot.burstRidges.enabled != ridgeVisible) slot.burstRidges.enabled = ridgeVisible;
        if (!visible) return;
        SetImpactProperties(burstBlock, elapsed, duration, slot.burstSeed, cfg, midImpact, slot.closeFaceParams);
        slot.burst.SetPropertyBlock(burstBlock);
        if (ridgeVisible) slot.burstRidges.SetPropertyBlock(burstBlock);
    }

    internal static void SetImpactProperties(MaterialPropertyBlock burstBlock, float elapsed, float duration, float seed, Stage2ImpactSettings cfg, bool midImpact, Vector4 closeFace)
    {
        float t = elapsed / duration;
        burstBlock.SetVector(BurstDataId,new Vector4(t,seed,cfg.burstBrightness,cfg.burstDebris));
        burstBlock.SetFloat(BurstSecondsId,elapsed);
        burstBlock.SetFloat(MidImpactId,midImpact ? 1f : 0f);
        burstBlock.SetVector(CloseFaceId,closeFace);
    }

    //--------------------Shared impact fire--------------------
    private const int BurstFireCapacity = 180;
    private const float BurstFireDelay = 0.16f, BurstFireDrag = 2.5f, BurstFireGravity = 0.35f;
    private ParticleSystem burstFire;
    private Material burstFireMaterial;
    private ParticleSystem.Particle[] burstFireBuffer;
    private float burstFireTime = -1f;

    private void PrepareBurstFire()
    {
        if (burstFire == null)
        {
            Transform source = rainPoolSmokeSource;
            if (source == null || source == rainPoolTemplateRef || !source.TryGetComponent<ParticleSystem>(out _))
                source = rainPoolTemplateRef != null ? rainPoolTemplateRef.Find("Prefab_Smoke_Normal_Based_Lit_2") : null;
            if (source == null || !source.TryGetComponent<ParticleSystem>(out var smoke)) return;
            var renderer = source.GetComponent<ParticleSystemRenderer>();
            if (renderer == null || renderer.sharedMaterial == null) return;
            burstFire = Instantiate(smoke,rainImpactGroup,false);
            burstFire.name = "ImpactBurstFirePool";
            SetHideFlagsRecursive(burstFire.gameObject,HideFlags.HideAndDontSave);
            burstFire.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            burstFire.transform.localScale = Vector3.one;
            burstFire.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = burstFire.main;
            main.playOnAwake = false;
            main.prewarm = false;
            main.loop = false;
            main.stopAction = ParticleSystemStopAction.None;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.simulationSpeed = 1f;
            main.maxParticles = BurstFireCapacity;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.gravityModifier = BurstFireGravity;
            var emission = burstFire.emission;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 0f;
            emission.enabled = false;
            var shape = burstFire.shape;
            shape.enabled = false;
            var velocity = burstFire.velocityOverLifetime;
            velocity.enabled = false;
            var force = burstFire.forceOverLifetime;
            force.enabled = false;
            var noise = burstFire.noise;
            noise.enabled = false;
            var limit = burstFire.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.separateAxes = false;
            limit.limit = 10000f;
            limit.multiplyDragByParticleSize = false;
            limit.multiplyDragByParticleVelocity = false;
            limit.drag = BurstFireDrag;
            burstFireMaterial = new Material(renderer.sharedMaterial) { hideFlags = HideFlags.HideAndDontSave };
            burstFireMaterial.renderQueue = 3036; // Draw the ejected fire after the expanding dome.
            if (burstFireMaterial.HasProperty(FireAgeScaleId)) burstFireMaterial.SetFloat(FireAgeScaleId,0.9f);
            var fireRenderer = burstFire.GetComponent<ParticleSystemRenderer>();
            fireRenderer.sharedMaterial = burstFireMaterial;
            fireRenderer.enabled = true;
            fireRenderer.forceRenderingOff = false;
            fireRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            burstFireBuffer = new ParticleSystem.Particle[BurstFireCapacity];
        }
        burstFire.gameObject.SetActive(true);
    }

    private void EmitBurstFire(SwarmSlot slot,int index,float elapsed,Stage2ImpactSettings cfg,bool rebuild,ref int written)
    {
        int count = index < rainPoolNear ? cfg.burstFireCount : (cfg.burstFireCount + 1) / 2;
        float size = slot.burstScale > 0f ? slot.fireRadius : slot.burst.transform.localScale.x;
        Vector3 origin = slot.rainTo + Vector3.up * 0.3f;
        float decay = Mathf.Exp(-BurstFireDrag * elapsed), travel = (1f - decay) / BurstFireDrag;
        Vector3 terminal = Physics.gravity * (BurstFireGravity / BurstFireDrag);
        for (int j = 0; j < count && written < BurstFireCapacity; j++)
        {
            int key = index * 32 + j;
            float life = Mathf.Lerp(0.38f,0.72f,SwarmHash01(preparedRainSeed,key,30));
            if (elapsed >= life) continue;
            float azimuth = 2f * Mathf.PI * (slot.burstSeed + (j + SwarmHash01(preparedRainSeed,key,31) * 0.8f) / count);
            float elevation = Mathf.Lerp(12f,68f,SwarmHash01(preparedRainSeed,key,32)) * Mathf.Deg2Rad;
            float speed = size * Mathf.Lerp(2.2f,4.6f,SwarmHash01(preparedRainSeed,key,33));
            float horizontal = Mathf.Cos(elevation) * speed;
            Vector3 initial = new Vector3(Mathf.Cos(azimuth) * horizontal,Mathf.Sin(elevation) * speed,Mathf.Sin(azimuth) * horizontal);
            var particle = new ParticleSystem.Particle
            {
                position = origin + initial * travel + terminal * (elapsed - travel),
                velocity = initial * decay + terminal * (1f - decay),
                startLifetime = life, remainingLifetime = life - elapsed,
                startSize = size * cfg.burstFireScale * Mathf.Lerp(0.28f,0.55f,SwarmHash01(preparedRainSeed,key,34)),
                rotation = azimuth * Mathf.Rad2Deg, angularVelocity = Mathf.Lerp(-210f,210f,SwarmHash01(preparedRainSeed,key,35)),
                startColor = Color.white, randomSeed = (uint)(key + 1)
            };
            particle.rotation += particle.angularVelocity * elapsed;
            if (rebuild) burstFireBuffer[written++] = particle;
            else burstFire.Emit(new ParticleSystem.EmitParams { particle = particle, applyShapeToPosition = false },1);
        }
    }

    private void SetImpactHidden(SwarmSlot slot,bool hidden)
    {
        slot.impactHidden = hidden;
        if (!hidden && slot.bowShock != null) slot.bowShock.SetImpactFade(1f);
        foreach (var r in slot.bodyRenderers)
        {
            if (!r) continue;
            bool hideBody = hidden && (slot.bowShock == null || r.transform != slot.bowShock.transform);
            r.enabled = !hideBody;
            r.forceRenderingOff = hideBody;
        }
        foreach (var ps in slot.particles)
        {
            if (!ps) continue;
            var emission = ps.emission;
            emission.enabled = !hidden;
        }
    }
}
