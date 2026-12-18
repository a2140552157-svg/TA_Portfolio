using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

internal sealed class Stage2FracturedGround
{
    const float HalfW = 88f, Near = -2f, Far = 66f, Speed = 125f;
    //--------------------确定性分区，双精度裁剪后统一到毫米--------------------
    struct Point
    {
        public double x,z;
        public Point(double x,double z) { this.x = x; this.z = z; }
    }
    static double Area(List<Point> cell)
    {
        double sum = 0;
        Point a = cell[cell.Count - 1];
        foreach (Point b in cell)
        {
            sum += a.z * b.x - a.x * b.z;
            a = b;
        }
        return sum * 0.5;
    }

    static void Clip(List<Point> input, List<Point> output, double dx, double dz, double mid)
    {
        output.Clear();
        Point prev = input[input.Count - 1];
        double d0 = prev.x * dx + prev.z * dz - mid;
        foreach (Point next in input)
        {
            double d1 = next.x * dx + next.z * dz - mid;
            if (d0 * d1 < 0)
            {
                double k = d0 / (d0 - d1);
                output.Add(new Point(prev.x + (next.x - prev.x) * k, prev.z + (next.z - prev.z) * k));
            }
            if (d1 <= 0) output.Add(next);
            prev = next;
            d0 = d1;
        }
    }

    static List<List<Point>> Partition(bool detailed)
    {
        uint state = 91371;
        double Jitter()
        {
            state = unchecked(1664525u * state + 1013904223u);
            return 0.1 + (state >> 8) * (0.8 / 16777216.0);
        }
        int[] counts = { 14,14,16,16,17,18,18,19,20,20,20 };
        var seeds = new List<Point>(192);
        for (int row = 0; row < counts.Length; row++)
        {
            double z = Near + (Far - Near) * Math.Pow((row + 0.5) / counts.Length,1.5);
            double width = Math.Min(HalfW,Math.Max(18,z * 1.45) + 12);
            int side = width > 80 ? 0 : width > 63 ? 1 : 2;
            if (side == 0) width = HalfW;
            int inner = counts[row] - 2 * side;
            for (int i = -side; i < inner + side; i++)
            {
                double u = i + Jitter();
                double x = i < 0 ? -width + u * (HalfW - width) / side : i >= inner ? width + (u - inner) * (HalfW - width) / side : width * (2 * u / inner - 1);
                seeds.Add(new Point(x,Near + (Far - Near) * Math.Pow((row + Jitter()) / counts.Length,1.5)));
            }
        }
        double Random01() => (Jitter() - 0.1) * 1.25;
        if (detailed)
        {
            // 在视锥中央追加疏密不均的种子，部分成对分布。
            for (int n = 0; n < 210; n++)
            {
                double z = Near + 50 * Random01();
                double x = (Random01() * 2 - 1) * (10 + z * 1.05);
                if (n % 4 == 3)
                {
                    Point parent = seeds[seeds.Count - 1];
                    x = parent.x + 0.6 + Random01() * 1.6;
                    z = Math.Max(Near + 0.1, Math.Min(48, parent.z + Random01() * 3 - 1.5));
                }
                seeds.Add(new Point(x, z));
            }
        }
        var cells = new List<List<Point>>(seeds.Count);
        var a = new List<Point>(16);
        var b = new List<Point>(16);
        foreach (Point s in seeds)
        {
            a.Clear();
            a.Add(new Point(-HalfW,Near)); a.Add(new Point(-HalfW,Far));
            a.Add(new Point(HalfW,Far)); a.Add(new Point(HalfW,Near));
            foreach (Point t in seeds)
            {
                double dx = t.x - s.x, dz = t.z - s.z;
                if (dx == 0 && dz == 0) continue;
                double mid = ((s.x + t.x) * dx + (s.z + t.z) * dz) * 0.5;
                Clip(a, b, dx, dz, mid);
                var tmp = a; a = b; b = tmp;
            }
            bool central = detailed && s.z <= 48 && Math.Abs(s.x) < 16 + s.z * 1.25;
            Split(a, central && Area(a) > 6 && Random01() < 0.4 ? (Random01() < 0.32 ? 2 : 1) : 0);
        }

        void Split(List<Point> polygon, int cuts)
        {
            if (cuts > 0 && Area(polygon) > 4)
            {
                double angle = Random01() * Math.PI, dx = Math.Cos(angle), dz = Math.Sin(angle);
                double lo = double.MaxValue, hi = double.MinValue;
                foreach (Point p in polygon)
                {
                    double d = p.x * dx + p.z * dz;
                    lo = Math.Min(lo, d);
                    hi = Math.Max(hi, d);
                }
                double mid = lo + (hi - lo) * (0.21 + Random01() * 0.24);
                var left = new List<Point>(10);
                var right = new List<Point>(10);
                Clip(polygon, left, dx, dz, mid);
                Clip(polygon, right, -dx, -dz, -mid);
                if (Area(left) > 0.32 && Area(right) > 0.32)
                {
                    Split(left, 0);
                    Split(right, cuts - 1);
                    return;
                }
            }
            var cell = new List<Point>(polygon.Count);
            foreach (Point p in polygon)
            {
                var v = new Point(Math.Round(p.x, 3), Math.Round(p.z, 3));
                if (cell.Count == 0 || cell[cell.Count - 1].x != v.x || cell[cell.Count - 1].z != v.z) cell.Add(v);
            }
            if (cell.Count > 1 && cell[0].x == cell[cell.Count - 1].x && cell[0].z == cell[cell.Count - 1].z) cell.RemoveAt(cell.Count - 1);
            if (cell.Count >= 3 && Area(cell) > 0.00001) cells.Add(cell);
        }
        return cells;
    }
    //--------------------从原 Plane 的三角形恢复仿射 UV 和切线--------------------
    Transform plane;
    MeshRenderer original, ring, slabs, bed;
    Material surface, lava, burst;
    Vector3 origin;
    Quaternion rotation;
    Matrix4x4 planeMatrix;
    Mesh source;
    Vector2 uvOrigin, uvX, uvZ;
    Vector4 tangent;
    float wallScale;
    bool visible;
    readonly Vector4[] waves = new Vector4[16];
    readonly float[] arrival = new float[16];
    int count;
    static readonly int TimeId = Shader.PropertyToID("_FractureTime"), HeatId = Shader.PropertyToID("_BedHeat");
    static readonly int GlowId = Shader.PropertyToID("_GroundGlow");
    static readonly int BoundsId = Shader.PropertyToID("_FgHoleBounds");
    static readonly Vector4 Hole = new Vector4(HalfW,Near,Far,10f);
    Vector3 Local(Vector3 world) => Quaternion.Inverse(rotation) * (world - origin);
    Vector2 UV(Vector3 pos) => uvOrigin + uvX * pos.x + uvZ * pos.z;
    bool MapPlane(out Vector3[] outer)
    {
        outer = new Vector3[4];
        var vertices = source.vertices;
        var uvs = source.uv;
        var tangents = source.tangents;
        var indices = source.triangles;
        if (indices.Length < 3 || uvs.Length != vertices.Length || tangents.Length != vertices.Length) return false;
        int i = indices[0], j = indices[1], k = indices[2];
        Vector3 a = vertices[i], b = vertices[j] - a, c = vertices[k] - a;
        float det = b.x * c.z - b.z * c.x;
        if (Mathf.Abs(det) < 1e-7f) return false;
        Vector2 du = ((uvs[j] - uvs[i]) * c.z - (uvs[k] - uvs[i]) * b.z) / det;
        Vector2 dv = ((uvs[k] - uvs[i]) * b.x - (uvs[j] - uvs[i]) * c.x) / det;
        Vector2 Map(Vector3 p) => du * p.x + dv * p.z;
        uvOrigin = uvs[i] + Map(plane.InverseTransformPoint(origin) - a);
        uvX = Map(plane.InverseTransformVector(rotation * Vector3.right));
        uvZ = Map(plane.InverseTransformVector(rotation * Vector3.forward));
        wallScale = (uvX.magnitude + uvZ.magnitude) * 0.5f;
        Vector3 t = Quaternion.Inverse(rotation) * plane.TransformDirection((Vector3)tangents[i]);
        tangent = new Vector4(t.x,t.y,t.z,tangents[i].w);
        Bounds bounds = source.bounds;
        Vector3 min = bounds.min, max = bounds.max;
        Vector3[] corners = { new Vector3(min.x,0,min.z),new Vector3(min.x,0,max.z),new Vector3(max.x,0,max.z),new Vector3(max.x,0,min.z) };
        int first = 0;
        float best = float.MinValue;
        for (int n = 0; n < 4; n++)
        {
            Vector3 p = plane.InverseTransformPoint(origin + rotation * Corner(n));
            if (Mathf.Min(p.x - min.x,max.x - p.x) * plane.lossyScale.x < 10 || Mathf.Min(p.z - min.z,max.z - p.z) * plane.lossyScale.z < 10) return false;
            Vector3 dir = Quaternion.Inverse(rotation) * plane.TransformDirection(corners[n] - bounds.center);
            if (-dir.x - dir.z > best) { best = -dir.x - dir.z; first = n; }
        }
        for (int n = 0; n < 4; n++)
        {
            outer[n] = Local(plane.TransformPoint(corners[(n + first) % 4]));
            outer[n].y = 0;
        }
        return true;
    }
    static Vector3 Corner(int n,float pad = 0) => new Vector3(n < 2 ? -HalfW - pad : HalfW + pad,0,n == 0 || n == 3 ? Near - pad : Far + pad);
    static Mesh NewMesh(string name) => new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
    Mesh BuildRing(Vector3[] outer)
    {
        var mesh = NewMesh("Impact Ground Border");
        var verts = new Vector3[8];
        var uv = new Vector2[8];
        var normals = new Vector3[8];
        var tangents = new Vector4[8];
        var tris = new List<int>(24);
        for (int n = 0; n < 4; n++)
        {
            int j = (n + 1) % 4;
            verts[n] = outer[n]; verts[n + 4] = Corner(n);
            tris.Add(n); tris.Add(j); tris.Add(n + 4);
            tris.Add(n + 4); tris.Add(j); tris.Add(j + 4);
        }
        for (int n = 0; n < 8; n++) { uv[n] = UV(verts[n]); normals[n] = Vector3.up; tangents[n] = tangent; }
        mesh.vertices = verts; mesh.uv = uv; mesh.normals = normals; mesh.tangents = tangents; mesh.triangles = tris.ToArray();
        return mesh;
    }
    static Mesh BuildBed()
    {
        var mesh = NewMesh("Impact Lava Bed");
        var points = new Vector3[4];
        for (int i = 0; i < 4; i++) points[i] = Corner(i,4) - Vector3.up * 1.05f;
        mesh.vertices = points;
        mesh.triangles = new[] { 0,1,2,0,2,3 };
        return mesh;
    }
    //--------------------合并闭合地表与硬边断崖--------------------
    bool detailed = true;
    public void SetDetail(bool enabled)
    {
        if (detailed == enabled) return;
        detailed = enabled;
        if (!slabs) return;
        var filter = slabs.GetComponent<MeshFilter>();
        Mesh previous = filter.sharedMesh;
        filter.sharedMesh = BuildSlabs();
        Release(previous);
    }

    Mesh BuildSlabs()
    {
        int capacity = detailed ? 19000 : 7200;
        var verts = new List<Vector3>(capacity);
        var normals = new List<Vector3>(capacity);
        var tangents = new List<Vector4>(capacity);
        var uv = new List<Vector2>(capacity);
        var centers = new List<Vector2>(capacity);
        var shapes = new List<Vector4>(capacity);
        var edges = new List<Vector4>(capacity);
        var tris = new List<int>(capacity * 2);
        Vector3 Point3(Point v) => new Vector3((float)v.x,0,(float)v.z);
        foreach (var cell in Partition(detailed))
        {
            Vector3 center = Vector3.zero;
            float margin = HalfW, area = 0;
            Vector3 start = Point3(cell[0]);
            for (int i = 0; i < cell.Count; i++)
            {
                Vector3 a = Point3(cell[i]), b = Point3(cell[(i + 1) % cell.Count]);
                float weight = Vector3.Cross(a - start,b - start).y;
                center += (start + a + b) * weight;
                area += weight;
                margin = Mathf.Min(margin,Mathf.Min(HalfW - Mathf.Abs(a.x),Mathf.Min(a.z - Near,Far - a.z)));
            }
            center /= 3 * area;
            float radius = 0;
            foreach (Point v in cell) radius = Mathf.Max(radius,(Point3(v) - center).magnitude);
            float rand = Mathf.Repeat(center.x * 13.37f + center.z * 7.81f,1);
            float thickness = Mathf.Lerp(0.28f, 1.05f, Mathf.InverseLerp(0.65f, 3.7f, radius)) + rand * 0.1f;
            float inset = 0.12f + 0.1f * Mathf.Repeat(rand * 7.37f, 1f);
            Vector3 bottom = center - Vector3.up * thickness;
            Vector3 Bottom(Vector3 p) => bottom + (p - center) * (1f - inset);
            float mobility = Mathf.SmoothStep(0,1,Mathf.InverseLerp(0.6f,8f,margin));
            float dist = HalfW;
            for (int band = 0; band < 4; band++)
            {
                float zig = Mathf.PingPong(center.z * 0.58f + band * 3.71f,5f) - 2.5f;
                float line = (band - 1.5f) * (6f + center.z * 0.51f) + zig + center.z * 0.09f;
                dist = Mathf.Min(dist,Mathf.Abs(center.x - line));
            }
            float bias = Mathf.Lerp(0.16f + rand * 0.23f,1,1 - Mathf.SmoothStep(0,1,Mathf.InverseLerp(1,4 + center.z * 0.055f,dist)));
            void Vertex(Vector3 pos,Vector3 normal,Vector4 tan,Vector2 tex,float top,float edge,float depth)
            {
                verts.Add(pos); normals.Add(normal); tangents.Add(tan); uv.Add(tex);
                centers.Add(new Vector2(center.x,center.z)); shapes.Add(new Vector4(rand,mobility,top,bias)); edges.Add(new Vector4(edge,depth,radius,thickness));
            }
            int fan = verts.Count;
            Vertex(center,Vector3.up,tangent,UV(center),1,0,0);
            foreach (Point v in cell) Vertex(Point3(v),Vector3.up,tangent,UV(Point3(v)),1,1,0);
            int cap = verts.Count;
            Vector4 reverse = new Vector4(tangent.x, tangent.y, tangent.z, -tangent.w);
            Vertex(bottom, Vector3.down, reverse, UV(bottom), 0, 0, 1);
            foreach (Point v in cell)
            {
                Vector3 p = Bottom(Point3(v));
                Vertex(p, Vector3.down, reverse, UV(p), 0, 1, 1);
            }
            for (int i = 0; i < cell.Count; i++)
            {
                int j = (i + 1) % cell.Count;
                tris.Add(fan); tris.Add(fan + 1 + i); tris.Add(fan + 1 + j);
                Vector3 a = Point3(cell[i]), b = Point3(cell[j]), dir = (b - a).normalized;
                tris.Add(cap); tris.Add(cap + 1 + j); tris.Add(cap + 1 + i);
                Vector3 lowA = Bottom(a), lowB = Bottom(b);
                Vector3 normal = Vector3.Cross(lowA - a, dir).normalized;
                Vector4 tan = new Vector4(dir.x,0,dir.z,-1);
                float u = (b - a).magnitude * wallScale;
                int k = verts.Count;
                Vertex(a,normal,tan,Vector2.zero,0,1,0);
                Vertex(b,normal,tan,new Vector2(u,0),0,1,0);
                Vertex(lowA,normal,tan,new Vector2(0,thickness * wallScale),0,1,1);
                Vertex(lowB,normal,tan,new Vector2(u,thickness * wallScale),0,1,1);
                tris.Add(k); tris.Add(k + 2); tris.Add(k + 1);
                tris.Add(k + 1); tris.Add(k + 2); tris.Add(k + 3);
            }
        }
        Mesh mesh = NewMesh("Impact Fractured Ground");
        mesh.SetVertices(verts); mesh.SetNormals(normals); mesh.SetTangents(tangents);
        mesh.SetUVs(0,uv); mesh.SetUVs(1,centers); mesh.SetUVs(2,shapes); mesh.SetUVs(3,edges);
        mesh.SetTriangles(tris,0,false);
        mesh.bounds = new Bounds(new Vector3(0, 16, (Far + Near) * 0.5f), new Vector3(HalfW * 2 + 40, 72, Far - Near + 40));
        return mesh;
    }
    //--------------------保持同一套网格，重排冲击波不重建地皮--------------------
    MeshRenderer Create(Transform parent,Mesh mesh,Material material,bool shadows)
    {
        var go = new GameObject(mesh.name) { hideFlags = HideFlags.HideAndDontSave, layer = plane.gameObject.layer };
        go.transform.SetParent(parent,false);
        go.transform.SetPositionAndRotation(origin,rotation);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.enabled = false;
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = shadows ? original.shadowCastingMode : ShadowCastingMode.Off;
        renderer.receiveShadows = original.receiveShadows;
        renderer.lightProbeUsage = original.lightProbeUsage;
        renderer.reflectionProbeUsage = original.reflectionProbeUsage;
        renderer.probeAnchor = original.probeAnchor != null ? original.probeAnchor : plane;
        renderer.renderingLayerMask = original.renderingLayerMask;
        return renderer;
    }
    GameObject root;
    bool stage3;
    float baseGlow;
    Vector4 baseControls;
    float slabLift = 1f;
    static readonly int ControlsId = Shader.PropertyToID("_GroundControls"), LimitId = Shader.PropertyToID("_SlabLimitScale");

    static readonly int FloatId = Shader.PropertyToID("_Stage3FloatParams"), ExtraId = Shader.PropertyToID("_Stage3FloatExtra");

    static readonly int ViewId = Shader.PropertyToID("_SlabView"), StyleId = Shader.PropertyToID("_SlabStyle"), FlatId = Shader.PropertyToID("_SlabFlat");

    void SetSlabLift(float lift)
    {
        if (lift == slabLift) return;
        slabLift = lift;
        Vector4 controls = baseControls;
        controls.z *= lift;
        controls.w *= lift;
        surface.SetVector(ControlsId, controls);
        surface.SetFloat(LimitId, lift);
    }

    //--------------------二镜坑沿末态--------------------
    readonly List<(Vector3 position, float size, float time, float seed, bool mid, Vector4 face)> ridgeHits = new List<(Vector3, float, float, float, bool, Vector4)>();
    readonly List<MeshRenderer> heldRidges = new List<MeshRenderer>();
    MaterialPropertyBlock ridgeBlock;
    Material heldMaterial;
    Texture heldNoise;
    Vector4 heldTiming, heldShape, heldStyle, heldBaseSlab;

    public void AddRidge(Vector3 position, float size, float time, float seed, bool mid, Vector4 face)
    {
        ridgeHits.Add((position, size, time, seed, mid, face));
    }

    void HideRidges()
    {
        if (!heldMaterial) return;
        foreach (var renderer in heldRidges) if (renderer) renderer.enabled = false;
        heldMaterial.SetVector("_SlabControls", heldBaseSlab);
        heldMaterial = null;
        heldNoise = null;
    }

    public void HoldRidges(float end, in BurstSequenceController.Stage2ImpactSettings cfg, bool peak, float lift, Mesh mesh, Material material, Texture noise)
    {
        if (!visible || !stage3 || !mesh || !material || lift <= 0f)
        {
            HideRidges();
            return;
        }
        var style = cfg.burstStyle;
        Vector4 timing = new Vector4(end, style.craterDuration, cfg.burstDuration, peak ? 1f : 0f);
        Vector4 shape = new Vector4(style.ridgeScale, style.craterRadius * style.ridgeRadius, style.ridgeTilt, style.ridgeGlow);
        Vector4 settings = new Vector4(style.ridgeHeight * lift, style.ridgeSpread, cfg.burstBrightness, cfg.burstDebris);
        if (heldMaterial == material && heldNoise == noise && heldTiming == timing && heldShape == shape && heldStyle == settings) return;
        heldMaterial = material;
        heldNoise = noise;
        heldTiming = timing;
        heldShape = shape;
        heldStyle = settings;
        heldBaseSlab = new Vector4(style.ridgeHeight, style.ridgeSpread, 0f, 0f);
        style.ridgeHeight *= lift;
        BurstSequenceController.ConfigureRidgeMaterial(material, style, noise);
        ridgeBlock ??= new MaterialPropertyBlock();
        int used = 0;
        foreach (var hit in ridgeHits)
        {
            float age = end - hit.time;
            if (age <= 0f || age >= style.craterDuration) continue;
            if (peak) age = Mathf.Min(age, style.craterDuration * 0.72f);
            if (used == heldRidges.Count) heldRidges.Add(BurstSequenceController.CreateRidges("Held Impact Ridges", root.transform, mesh, material));
            var renderer = heldRidges[used++];
            renderer.transform.position = hit.position;
            renderer.transform.localScale = Vector3.one * hit.size;
            BurstSequenceController.SetImpactProperties(ridgeBlock, age, Mathf.Max(cfg.burstDuration, 0.05f), hit.seed, cfg, hit.mid, hit.face);
            renderer.SetPropertyBlock(ridgeBlock);
            renderer.enabled = true;
        }
        for (int j = used; j < heldRidges.Count; j++) heldRidges[j].enabled = false;
    }


    public bool CanHold(Transform ground) => visible && count > 0 && slabs && original && plane == ground && planeMatrix == ground.localToWorldMatrix;

    public void HideStage3()
    {
        if (stage3) Hide();
    }

    public void HoldStage3(float end, float time, float riseEnd, Vector3 cameraPosition, BurstSequenceController.GiantMeteorTrack gm)
    {
        if (!original || !ring || !slabs || !bed || count == 0) return;
        if (burst) burst.SetVector(BoundsId, Vector4.zero);
        burst = null;
        stage3 = true;
        float progress = Mathf.InverseLerp(gm.stage3StartTime, riseEnd, time);
        Vector3 view = Local(cameraPosition);
        surface.SetVector(ViewId, new Vector4(view.x, view.y, view.z, Mathf.Max(0f, time - riseEnd)));
        surface.SetVector(StyleId, new Vector4(gm.stage3FloatHoverDrift, gm.stage3FloatFaceCamDeg * Mathf.Deg2Rad, gm.stage3FloatEmberKeep, gm.stage3FloatScaleVariation));
        surface.SetVector(FlatId, new Vector4(gm.stage3FloatFlatRatio, gm.stage3FloatFlatWidth, gm.stage3FloatFlatThickness, 0f));
        SetSlabLift(Mathf.SmoothStep(1f, gm.stage3SlabLift, progress / 0.12f)); // 从二镜原始错位倍率平滑接入。
        surface.SetVector(FloatId, new Vector4(progress, gm.stage3FloatEnabled ? gm.stage3FloatHeight : 0f, gm.stage3FloatVariation, gm.stage3FloatSmall));
        surface.SetVector(ExtraId, new Vector4(gm.stage3FloatDelay, gm.stage3FloatPower, gm.stage3FloatRotation * Mathf.Deg2Rad, gm.stage3FloatGuard));
        var shadows = gm.stage3DisableGroundShadows ? ShadowCastingMode.Off : original.shadowCastingMode;
        if (ring.shadowCastingMode != shadows) ring.shadowCastingMode = slabs.shadowCastingMode = shadows;
        lava.SetFloat(GlowId, baseGlow * gm.stage3LavaGlow);
        Evaluate(end, true, gm.stage3LavaFlow ? time : end);
    }

    public bool Prepare(Transform ground, Vector3 cameraEnd, Vector3 forward, Material burstMaterial, BurstSequenceController.ImpactBurstStyle style, Texture fire = null, Texture noise = null)
    {
        Hide();
        ridgeHits.Clear();
        count = 0;
        if (ground == null || style.groundCrackWidth <= 0 || style.craterDuration <= 0 || (burstMaterial && style.craterRadius <= 0)) return false;
        if (!ground.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled || !ground.gameObject.activeInHierarchy) return false;
        if (!ground.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh || !filter.sharedMesh.isReadable) return false;
        Material mat = renderer.sharedMaterial;
        if (!mat || mat.shader.name != "YZ/GroundPBR" || ground.up.y < 0.99999f || forward.sqrMagnitude < 0.9f) return false;
        cameraEnd.y = ground.position.y;
        Quaternion basis = Quaternion.LookRotation(forward,Vector3.up);
        if (!slabs || plane != ground || source != filter.sharedMesh || planeMatrix != ground.localToWorldMatrix || (origin - cameraEnd).sqrMagnitude > 1e-6f || rotation != basis)
        {
            Dispose();
            var shader = Resources.Load<Shader>("Stage2FracturedGround");
            var lavaShader = Resources.Load<Shader>("Stage2LavaBed");
            if (!shader || !lavaShader || !shader.isSupported || !lavaShader.isSupported) return false;
            plane = ground; source = filter.sharedMesh; original = renderer;
            planeMatrix = plane.localToWorldMatrix; origin = cameraEnd; rotation = basis;
            if (!MapPlane(out var outer)) return false;
            surface = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            lava = new Material(lavaShader) { hideFlags = HideFlags.HideAndDontSave };
            root = new GameObject("Burst Fractured Ground") { hideFlags = HideFlags.HideAndDontSave };
            if (root.scene != ground.gameObject.scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, ground.gameObject.scene);
            Transform parent = root.transform;
            ring = Create(parent,BuildRing(outer),mat,true);
            bed = Create(parent,BuildBed(),lava,false);
            slabs = Create(parent,BuildSlabs(),surface,true);
        }
        burst = burstMaterial;
        stage3 = !burstMaterial;
        ring.shadowCastingMode = slabs.shadowCastingMode = stage3 ? ShadowCastingMode.Off : original.shadowCastingMode;
        if (burst) burst.SetVector("_FgHoleOrigin",new Vector4(origin.x,origin.z,forward.x,forward.z));
        ring.sharedMaterial = mat;
        surface.CopyPropertiesFromMaterial(mat);
        surface.SetVector(FloatId, Vector4.zero);
        baseControls = new Vector4(style.groundCrackWidth, style.groundLavaGlow, style.ridgeHeight, style.ridgeTilt);
        slabLift = 1f;
        surface.SetVector(ControlsId, baseControls);
        surface.SetFloat(LimitId, 1f);
        surface.SetFloat("_FractureDuration",style.craterDuration);
        surface.SetFloat("_WaveSpeed",Speed);
        lava.SetTexture("_DomeFireTex",burst ? burst.GetTexture("_DomeFireTex") : fire ? fire : Texture2D.grayTexture);
        lava.SetTexture("_NoiseTex",burst ? burst.GetTexture("_NoiseTex") : noise ? noise : Texture2D.grayTexture);
        lava.SetVector(BoundsId,Hole);
        baseGlow = style.groundLavaGlow;
        lava.SetFloat(GlowId, baseGlow);
        return true;
    }
    public void AddWave(Vector3 hit,float time,float strength)
    {
        Vector3 p = Local(hit);
        float eta = time + Vector2.Distance(new Vector2(p.x,p.z),new Vector2(0,(Near + Far) * 0.5f)) / Speed;
        int i = count;
        while (i > 0 && eta < arrival[i - 1])
        {
            if (i < waves.Length) { arrival[i] = arrival[i - 1]; waves[i] = waves[i - 1]; }
            i--;
        }
        if (i == waves.Length) return;
        arrival[i] = eta;
        waves[i] = new Vector4(p.x,p.z,time,strength);
        count = Mathf.Min(count + 1,waves.Length);
    }
    public void Evaluate(float time, bool active, float? lavaTime = null)
    {
        if (!active || count == 0 || !original || !ring || !slabs || !bed || (!stage3 && !burst) || !plane.gameObject.activeInHierarchy)
        {
            Hide();
            return;
        }
        if (!visible)
        {
            if (!original.enabled) return;
            surface.SetVectorArray("_ShockWaves",waves);
            surface.SetInt("_ShockWaveCount",count);
            if (burst) burst.SetVector(BoundsId,Hole);
            ring.enabled = slabs.enabled = bed.enabled = true;
            original.enabled = false;
            visible = true;
        }
        float heat = 0;
        for (int i = 0; i < count; i++)
        {
            float elapsed = time - waves[i].z;
            if (elapsed >= 0) heat = Mathf.Max(heat,waves[i].w * Mathf.Exp(-elapsed / 1.7f));
        }
        surface.SetFloat(TimeId,time);
        lava.SetFloat(TimeId, lavaTime ?? time);
        lava.SetFloat(HeatId,heat);
    }
    public void Hide()
    {
        if (stage3)
        {
            HideRidges();
            if (surface)
            {
                SetSlabLift(1f);
                surface.SetVector(FloatId, Vector4.zero);
            }
            if (original && ring && slabs) ring.shadowCastingMode = slabs.shadowCastingMode = original.shadowCastingMode;
            stage3 = false;
            count = 0;
        }
        if (!visible) return;
        if (original) original.enabled = true;
        if (ring) ring.enabled = false;
        if (slabs) slabs.enabled = false;
        if (bed) bed.enabled = false;
        if (burst) burst.SetVector(BoundsId,Vector4.zero);
        visible = false;
    }
    static void Release(Object obj)
    {
        if (!obj) return;
        if (Application.isPlaying) Object.Destroy(obj);
        else Object.DestroyImmediate(obj);
    }
    static void ReleaseMesh(MeshRenderer renderer)
    {
        if (!renderer) return;
        Release(renderer.GetComponent<MeshFilter>().sharedMesh);
        Release(renderer.gameObject);
    }
    public void Dispose()
    {
        Hide();
        count = 0;
        ReleaseMesh(ring); ReleaseMesh(slabs); ReleaseMesh(bed);
        heldRidges.Clear();
        ridgeHits.Clear();
        Release(root);
        root = null;
        stage3 = false;
        Release(surface); Release(lava);
        ring = slabs = bed = original = null;
        surface = lava = burst = null;
        source = null;
        plane = null;
    }
}

