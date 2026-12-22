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

    static List<List<Point>> Partition(int detail, Rect bounds, float baseScale = 1f)
    {
        uint state = 91371;
        double Jitter()
        {
            state = unchecked(1664525u * state + 1013904223u);
            return 0.1 + (state >> 8) * (0.8 / 16777216.0);
        }
        int[] counts = { 14,14,16,16,17,18,18,19,20,20,20 };
        var seeds = new List<Point>(192);
        baseScale = Mathf.Clamp(baseScale, 0.15f, 1f);
        bool originalLayout = baseScale >= 0.999f;
        double linear = Math.Sqrt(baseScale); // 面积密度分摊到行、列两个方向。
        int rowCount = originalLayout ? counts.Length : Math.Max(3, (int)Math.Round(counts.Length * linear));
        for (int row = 0; row < rowCount; row++)
        {
            double rowFrac = (row + 0.5) / rowCount;
            double z = Near + (Far - Near) * Math.Pow(rowFrac, 1.5);
            int rowCols = counts[row];
            if (!originalLayout)
            {
                double src = rowFrac * (counts.Length - 1);
                int lo = (int)Math.Floor(src);
                double cols = counts[lo] + (counts[lo + 1] - counts[lo]) * (src - lo);
                rowCols = Math.Max(4, (int)Math.Round(cols * linear));
            }
            double width = Math.Min(HalfW,Math.Max(18,z * 1.45) + 12);
            int side = width > 80 ? 0 : width > 63 ? 1 : 2;
            side = Math.Min(side, (rowCols - 2) / 2);
            if (side == 0) width = HalfW;
            int inner = rowCols - 2 * side;
            for (int i = -side; i < inner + side; i++)
            {
                double u = i + Jitter();
                double x = i < 0 ? -width + u * (HalfW - width) / side : i >= inner ? width + (u - inner) * (HalfW - width) / side : width * (2 * u / inner - 1);
                seeds.Add(new Point(x,Near + (Far - Near) * Math.Pow((row + Jitter()) / rowCount, 1.5)));
            }
        }
        double Random01() => (Jitter() - 0.1) * 1.25;
        // 在视锥中央追加疏密不均的种子，部分成对分布。
        for (int n = 0; n < detail; n++)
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
        double probability = 0.4 * Math.Min(1.0, detail / 210.0);
        return ClipCells(bounds, seeds, seeds.Count, Random01, s => s.z <= 48 && Math.Abs(s.x) < 16 + s.z * 1.25 ? probability : 0,
            baseScale >= 0.999f && (detail == 0 || detail == 210), true, out _);
    }

    //--------------------第四镜统一碎地--------------------
    static List<List<Point>> PartitionUnifiedStage4(Rect bounds, float camZ, float nearBaseDensity, float farBaseDensity,
        int nearDetail, int farDetail, Vector2 depthRange, out int interiorCellCount)
    {
        double far = Math.Min(7.5, bounds.height * 0.12), near = Math.Min(6.0, bounds.height * 0.08), side = Math.Min(7.5, bounds.width * 0.08);
        double xLo = bounds.xMin + side, xHi = bounds.xMax - side, zLo = bounds.yMin + near, zHi = bounds.yMax - far;
        double start = depthRange.x, end = Math.Max(start + 10, depthRange.y);
        double DepthT(double z)
        {
            double u = Math.Clamp((Math.Max(0, z - camZ) - start) / (end - start), 0, 1);
            return u * u * (3 - 2 * u);
        }
        double CellSize(double z)
        {
            double density = nearBaseDensity + (farBaseDensity - nearBaseDensity) * DepthT(z);
            double size = 12.5 / Math.Sqrt(Math.Max(0.12, density));
            return z < camZ - 2 ? Math.Max(size, 16) : size;
        }
        uint state = 91371;
        double Random01()
        {
            state = unchecked(1664525u * state + 1013904223u);
            return (state >> 8) / 16777216.0;
        }
        var seeds = new List<Point>(512 + nearDetail + farDetail);
        var rows = new List<double>();
        double total = 0;
        while (total < zHi - zLo)
        {
            total += CellSize(zLo + total);
            rows.Add(total);
        }
        double z0 = zLo;
        foreach (double step in rows)
        {
            double z1 = zLo + step * (zHi - zLo) / total, mid = (z0 + z1) * 0.5;
            int cols = Math.Clamp((int)Math.Round((xHi - xLo) / CellSize(mid)), 6, 48);
            double focus = 0.14 * (1 - DepthT(mid));
            for (int i = 0; i < cols; i++)
            {
                double u = 2 * (i + 0.1 + Random01() * 0.8) / cols - 1;
                seeds.Add(new Point(xHi * u * (1 - focus * (1 - Math.Abs(u))), z0 + (z1 - z0) * (0.1 + Random01() * 0.8)));
            }
            z0 = z1;
        }

        double Span(double z) => Math.Min(xHi - 2, 14 + Math.Max(0, z - camZ) * 1.55);
        double front = Math.Min(zHi - 1, Math.Max(zLo + 0.5, camZ + 2.5));
        void AddDetail(int count, double from, double length, bool close)
        {
            for (int i = 0; i < count; i++)
            {
                double z = from + length * Math.Pow(Random01(), close ? 1.85 : 1);
                double x = (2 * Random01() - 1) * Span(z);
                if (i % 4 == 3)
                {
                    Point parent = seeds[seeds.Count - 1];
                    x = parent.x + (Random01() < 0.5 ? -1 : 1) * (close ? 0.8 + Random01() * 2 : 1.2 + Random01() * 2.4);
                    z = parent.z + (Random01() - 0.5) * (close ? 3.6 : 5);
                }
                seeds.Add(new Point(Math.Clamp(x, xLo + 0.5, xHi - 0.5), Math.Clamp(z, from, zHi - 0.5)));
            }
        }
        state = 41713;
        AddDetail(nearDetail, front, Math.Min(zHi - front, Math.Max(25, end * 0.72)), true);
        double farStart = Math.Min(zHi - 4, Math.Max(front, camZ + start + (end - start) * 0.3));
        state = 92137;
        AddDetail(farDetail, farStart, zHi - farStart, false);
        int interior = seeds.Count;

        // 外框与内部一起裁剪，边缘固定块不参与劈裂。
        state = 71309;
        void Border(double edge, double inset, double spacing)
        {
            int n = (int)Math.Ceiling(bounds.width / spacing);
            for (int i = 0; i < n; i++)
                seeds.Add(new Point(bounds.xMin + bounds.width * (i + 0.5) / n, edge + inset * (0.22 + 0.16 * Random01())));
        }
        Border(bounds.yMax, -far, Math.Clamp(far * 0.9, 2, 8.5));
        Border(bounds.yMin, near, Math.Clamp(near * 0.9, 3, 10));
        double low = bounds.yMin + near * 0.5, high = bounds.yMax - far * 0.5;
        int intervals = (int)Math.Ceiling((high - low) / Math.Clamp(side * 0.9, 3, 9.5));
        for (int i = 0; i <= intervals; i++)
        {
            double z = low + (high - low) * i / intervals;
            seeds.Add(new Point(bounds.xMin + side * 0.3, z));
            seeds.Add(new Point(bounds.xMax - side * 0.3, z));
        }
        double p0 = 0.45 * Math.Min(1, nearDetail / 220.0), p1 = 0.30 * Math.Min(1, farDetail / 180.0);
        double Chance(Point s) => s.z >= camZ && Math.Abs(s.x) <= Span(s.z) ? p0 + (p1 - p0) * DepthT(s.z) : 0;
        return ClipCells(bounds, seeds, interior, Random01, Chance, false, false, out interiorCellCount);
    }

    static List<List<Point>> ClipCells(Rect bounds, List<Point> seeds, int interior, Func<double> Random01,
        Func<Point, double> chance, bool legacyOrder, bool main, out int interiorCellCount)
    {
        interiorCellCount = 0;
        // 邻桶从近到远裁剪。距离超过当前最远顶点半径两倍的种子，其平分线不可能切入。
        const double bucketSize = 16.0;
        int nx = (int)Math.Ceiling(bounds.width / bucketSize), nz = (int)Math.Ceiling(bounds.height / bucketSize);
        int Column(Point p) => Math.Min(nx - 1, (int)((p.x - bounds.xMin) / bucketSize));
        int Row(Point p) => Math.Min(nz - 1, (int)((p.z - bounds.yMin) / bucketSize));
        var buckets = new List<int>[nx * nz];
        for (int i = 0; i < seeds.Count; i++)
        {
            int index = Row(seeds[i]) * nx + Column(seeds[i]);
            (buckets[index] ??= new List<int>()).Add(i);
        }
        double minArea = main ? 0.32 : 0.45;
        var cells = new List<List<Point>>(seeds.Count);
        var a = new List<Point>(16);
        var b = new List<Point>(16);
        for (int i = 0; i < seeds.Count; i++)
        {
            Point s = seeds[i];
            a.Clear();
            a.Add(new Point(bounds.xMin,bounds.yMin)); a.Add(new Point(bounds.xMin,bounds.yMax));
            a.Add(new Point(bounds.xMax,bounds.yMax)); a.Add(new Point(bounds.xMax,bounds.yMin));
            int cx = Column(s), cz = Row(s);
            double maxR2 = double.MaxValue;
            void Cut(int index)
            {
                Point t = seeds[index];
                double dx = t.x - s.x, dz = t.z - s.z;
                if ((dx == 0 && dz == 0) || dx * dx + dz * dz >= 4 * maxR2 + 1e-9) return;
                double mid = ((s.x + t.x) * dx + (s.z + t.z) * dz) * 0.5;
                Clip(a, b, dx, dz, mid);
                var tmp = a; a = b; b = tmp;
                maxR2 = 0;
                foreach (Point v in a)
                {
                    double rx = v.x - s.x, rz = v.z - s.z;
                    maxR2 = Math.Max(maxR2, rx * rx + rz * rz);
                }
            }

            // 两个旧版档位按原顺序裁剪，保留顶点起点和浮空随机值，仍按半径剪枝。
            if (legacyOrder)
            {
                for (int index = 0; index < seeds.Count; index++) Cut(index);
            }
            else
            {
                for (int ring = 0; ring < Math.Max(nx, nz); ring++)
                {
                    double nearest = (ring - 1) * bucketSize;
                    if (ring > 1 && nearest * nearest >= 4 * maxR2 + 1e-9) break;
                    for (int z = Math.Max(0, cz - ring); z <= Math.Min(nz - 1, cz + ring); z++)
                    for (int x = Math.Max(0, cx - ring); x <= Math.Min(nx - 1, cx + ring); x++)
                    {
                        if (Math.Max(Math.Abs(z - cz), Math.Abs(x - cx)) != ring) continue;
                        var bucket = buckets[z * nx + x];
                        if (bucket == null) continue;
                        foreach (int index in bucket) Cut(index);
                    }
                }
            }
            double probability = i < interior ? chance(s) : 0;
            bool split = probability > 0 && Area(a) > (main ? 6 : 7.5) && Random01() < probability;
            Split(a, split ? (Random01() < 0.32 ? 2 : 1) : 0);
            if (i + 1 == interior) interiorCellCount = cells.Count;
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
                if (Area(left) > minArea && Area(right) > minArea)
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
    MeshRenderer stage4Ring, stage4Slabs, stage4Bed;
    Vector3[] planeCorners;
    Vector4 extension;
    bool resetStage4Core;
    static readonly int Stage4DepthProfileId = Shader.PropertyToID("_Stage4DepthProfile");
    static readonly int Stage4FloatDepthId = Shader.PropertyToID("_Stage4FloatDepth");
    static readonly int Stage4ShatterId = Shader.PropertyToID("_Stage4Shatter");
    static readonly int Stage4ShatterExtraId = Shader.PropertyToID("_Stage4ShatterExtra");
    static readonly int Stage4ShatterInteractId = Shader.PropertyToID("_Stage4ShatterInteract");
    static readonly int Stage4RockLookId = Shader.PropertyToID("_Stage4RockLook");
    static readonly int Stage4ResetCoreId = Shader.PropertyToID("_Stage4ResetCore");
    static readonly int Stage4BedParamsId = Shader.PropertyToID("_Stage4BedParams");
    static readonly int Stage3CoreBoundsId = Shader.PropertyToID("_Stage3CoreBounds");
    static readonly int ExtensionId = Shader.PropertyToID("_Stage4HoleBounds");
    static readonly int Stage4TimingId = Shader.PropertyToID("_Stage4Timing");
    static readonly int Stage4CrackCurveId = Shader.PropertyToID("_Stage4CrackCurve");
    static readonly int Stage4FloatDelayId = Shader.PropertyToID("_Stage4FloatDelay");
    static readonly int Stage4FloatSideId = Shader.PropertyToID("_Stage4FloatSide");
    static readonly int GroundParamsId = Shader.PropertyToID("_Stage4GroundParams");
    static readonly int CameraGuardId = Shader.PropertyToID("_Stage4CameraGuard");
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
            Vector3 p = plane.InverseTransformPoint(origin + rotation * Corner(n, Hole));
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
    static Vector3 Corner(int n, Vector4 hole, float pad = 0f) => new Vector3(n < 2 ? -hole.x - pad : hole.x + pad, 0, n == 0 || n == 3 ? hole.y - pad : hole.z + pad);
    static Mesh NewMesh(string name) => new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
    Mesh BuildRing(Vector3[] outer, Vector4 hole)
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
            verts[n] = outer[n]; verts[n + 4] = Corner(n, hole);
            tris.Add(n); tris.Add(j); tris.Add(n + 4);
            tris.Add(n + 4); tris.Add(j); tris.Add(j + 4);
        }
        for (int n = 0; n < 8; n++) { uv[n] = UV(verts[n]); normals[n] = Vector3.up; tangents[n] = tangent; }
        mesh.vertices = verts; mesh.uv = uv; mesh.normals = normals; mesh.tangents = tangents; mesh.triangles = tris.ToArray();
        return mesh;
    }
    static Mesh BuildBed(Vector4 hole, float depth = 1.05f)
    {
        var mesh = NewMesh("Impact Lava Bed");
        var points = new Vector3[4];
        for (int i = 0; i < 4; i++) points[i] = Corner(i, hole, 4) - Vector3.up * depth;
        mesh.vertices = points;
        mesh.triangles = new[] { 0,1,2,0,2,3 };
        return mesh;
    }
    //--------------------合并闭合地表与硬边断崖--------------------
    bool detailed = true;
    int detailCount = 90;
    float baseScale = 1f;
    Stage4MeshKey extensionKey;
    float stage4RootDepth;
    public int Stage4FarSlabCount { get; private set; }
    public int MainSlabCount { get; private set; }
    public int Stage4SlabCount { get; private set; }
    public int Stage4ParentSlabCount { get; private set; }

    public void SetDetail(bool enabled, int count = 90, float mainBaseScale = 1f)
    {
        count = Mathf.Clamp(count, 0, 360);
        mainBaseScale = Mathf.Clamp(mainBaseScale, 0.15f, 1f);
        if (detailed == enabled && detailCount == count && baseScale == mainBaseScale) return;
        baseScale = mainBaseScale;
        detailCount = count;
        detailed = enabled;
        if (!slabs) return;
        var filter = slabs.GetComponent<MeshFilter>();
        Mesh previous = filter.sharedMesh;
        filter.sharedMesh = BuildSlabs();
        Release(previous);
    }

    Mesh BuildSlabs() => BuildSlabs(Partition(detailed ? detailCount : 0, Rect.MinMaxRect(-HalfW, Near, HalfW, Far), baseScale: baseScale), Hole, false);

    struct Stage4MeshKey : IEquatable<Stage4MeshKey>
    {
        public Vector4 hole;
        public float camZ, nearBase, farBase;
        public int nearDetail, farDetail;
        public Vector2 depthRange;
        public bool shatterEnabled;
        public int nearPieces, farPieces;
        public float shatterRatio, thicknessRandom;
        public Vector2 thicknessRange;
        public float rootJag, bedDepth;

        public bool Equals(Stage4MeshKey other) => hole.Equals(other.hole) && camZ == other.camZ && nearBase == other.nearBase &&
            farBase == other.farBase && nearDetail == other.nearDetail && farDetail == other.farDetail && depthRange.Equals(other.depthRange) &&
            shatterEnabled == other.shatterEnabled && nearPieces == other.nearPieces && farPieces == other.farPieces &&
            shatterRatio == other.shatterRatio && thicknessRange.Equals(other.thicknessRange) && thicknessRandom == other.thicknessRandom &&
            rootJag == other.rootJag && bedDepth == other.bedDepth;
    }

    struct SlabMeta
    {
        public Vector2 parentCenter;
        public float parentRand, parentRadius, parentThickness, parentInset, parentBias;
        public bool[] internalEdges;
    }

    static Point Centroid(List<Point> poly)
    {
        Point a = poly[poly.Count - 1];
        double area = 0, x = 0, z = 0;
        foreach (Point b in poly)
        {
            double w = a.z * b.x - a.x * b.z;
            x += (a.x + b.x) * w;
            z += (a.z + b.z) * w;
            area += w;
            a = b;
        }
        return new Point(x / (3 * area), z / (3 * area));
    }

    static double EdgeDistanceSq(Point p, Point a, Point b, out double u)
    {
        double dx = b.x - a.x, dz = b.z - a.z;
        u = Math.Clamp(((p.x - a.x) * dx + (p.z - a.z) * dz) / Math.Max(1e-16, dx * dx + dz * dz), 0, 1);
        double x = p.x - a.x - u * dx, z = p.z - a.z - u * dz;
        return x * x + z * z;
    }

    static bool[] InternalEdges(List<Point> poly, List<Point> parent)
    {
        var flags = new bool[poly.Count];
        for (int i = 0; i < poly.Count; i++)
        {
            Point a = poly[i], b = poly[(i + 1) % poly.Count];
            Point mid = new Point((a.x + b.x) * 0.5, (a.z + b.z) * 0.5);
            flags[i] = true;
            for (int j = 0; j < parent.Count; j++)
            {
                if (EdgeDistanceSq(mid, parent[j], parent[(j + 1) % parent.Count], out _) >= 0.015 * 0.015) continue;
                flags[i] = false;
                break;
            }
        }
        return flags;
    }

    static List<List<Point>> SplitParent(List<Point> parent, int target, System.Random rng)
    {
        var parts = new List<List<Point>>(target) { parent };
        while (parts.Count < target)
        {
            int index = 0;
            for (int i = 1; i < parts.Count; i++)
                if (Area(parts[i]) > Area(parts[index])) index = i;
            var poly = parts[index];
            Point c = Centroid(poly);
            var left = new List<Point>(poly.Count + 1);
            var right = new List<Point>(poly.Count + 1);
            for (int attempt = 0; attempt < 8; attempt++)
            {
                double angle = rng.NextDouble() * Math.PI, dx = Math.Cos(angle), dz = Math.Sin(angle);
                double mid = c.x * dx + c.z * dz;
                if (attempt < 5 && rng.NextDouble() < 0.55)
                {
                    double lo = double.MaxValue, hi = double.MinValue;
                    foreach (Point p in poly)
                    {
                        double d = p.x * dx + p.z * dz;
                        lo = Math.Min(lo, d);
                        hi = Math.Max(hi, d);
                    }
                    mid = lo + (hi - lo) * (rng.NextDouble() < 0.5 ? 0.24 + rng.NextDouble() * 0.16 : 0.60 + rng.NextDouble() * 0.16);
                }
                else if (attempt < 5) mid += (rng.NextDouble() - 0.5) * Math.Sqrt(Area(poly)) * 0.24;
                Clip(poly, left, dx, dz, mid);
                Clip(poly, right, -dx, -dz, -mid);
                if (left.Count >= 3 && right.Count >= 3 && Area(left) > 0.65 && Area(right) > 0.65) break;
                if (attempt == 7) return parts;
            }
            // 新切点落在邻块共边上时也插入邻块，避免浮空旋转后出现 T 形接缝。
            foreach (Point p in left)
            {
                if (poly.Contains(p)) continue;
                for (int j = 0; j < parts.Count; j++)
                {
                    if (j == index) continue;
                    var other = parts[j];
                    for (int k = 0; k < other.Count; k++)
                    {
                        if (EdgeDistanceSq(p, other[k], other[(k + 1) % other.Count], out double u) > 1e-16 || u <= 1e-7 || u >= 1 - 1e-7) continue;
                        other.Insert(k + 1, p);
                        break;
                    }
                }
            }
            parts[index] = left;
            parts.Add(right);
        }
        return parts;
    }

    static float SlabBias(Vector3 center, float rand)
    {
        float dist = HalfW;
        for (int band = 0; band < 4; band++)
        {
            float zig = Mathf.PingPong(center.z * 0.58f + band * 3.71f,5f) - 2.5f;
            float line = (band - 1.5f) * (6f + center.z * 0.51f) + zig + center.z * 0.09f;
            dist = Mathf.Min(dist,Mathf.Abs(center.x - line));
        }
        return Mathf.Lerp(0.16f + rand * 0.23f,1,1 - Mathf.SmoothStep(0,1,Mathf.InverseLerp(1,4 + center.z * 0.055f,dist)));
    }

    static float Stage4Thickness(Vector3 center, float radius, float rand, Stage4MeshKey key, out float inset)
    {
        float tMin = key.thicknessRange.x, tMax = key.thicknessRange.y;
        float tHash = Mathf.Repeat(Mathf.Sin(center.x * 12.9898f + center.z * 78.233f) * 43758.5453f, 1f);
        float shaped = tHash * tHash * (3f - 2f * tHash);
        float sizeBias = Mathf.InverseLerp(0.9f, 7f, radius);
        float tFactor = Mathf.Lerp(sizeBias, shaped, key.thicknessRandom);
        inset = Mathf.Lerp(0.08f, 0.23f, tFactor) * (0.78f + 0.44f * Mathf.Repeat(rand * 7.37f, 1f));
        return Mathf.Min(tMax, Mathf.Max(Mathf.Lerp(tMin, tMax, tFactor), radius * 0.18f));
    }

    Mesh BuildStage4UnifiedSlabs(Stage4MeshKey key)
    {
        Vector4 hole = key.hole;
        stage4RootDepth = key.bedDepth;
        var parents = PartitionUnifiedStage4(Rect.MinMaxRect(-hole.x, hole.y, hole.x, hole.z), key.camZ, key.nearBase, key.farBase,
            key.nearDetail, key.farDetail, key.depthRange, out int interior);
        Stage4ParentSlabCount = Stage4SlabCount = interior;
        Stage4FarSlabCount = 0;
        if (!key.shatterEnabled) return BuildSlabs(parents, hole, true, key);

        var cells = new List<List<Point>>(parents.Count * 3);
        var metadata = new List<SlabMeta>(cells.Capacity);
        for (int i = 0; i < interior; i++)
        {
            var parent = parents[i];
            Point c = Centroid(parent);
            Vector3 center = new Vector3((float)c.x, 0, (float)c.z);
            float rand = Mathf.Repeat(center.x * 13.37f + center.z * 7.81f, 1f);
            float depth = Mathf.InverseLerp(key.depthRange.x, key.depthRange.y, Mathf.Max(0, center.z - key.camZ));
            int target = Mathf.RoundToInt(Mathf.SmoothStep(key.nearPieces, key.farPieces, depth));
            if (target <= 1 || rand >= key.shatterRatio || Area(parent) <= 5.0)
            {
                cells.Add(parent);
                metadata.Add(default);
                continue;
            }
            float radius = 0;
            foreach (Point p in parent) radius = Mathf.Max(radius, (new Vector3((float)p.x, 0, (float)p.z) - center).magnitude);
            var meta = new SlabMeta { parentCenter = new Vector2(center.x, center.z), parentRand = rand, parentRadius = radius, parentBias = SlabBias(center, rand) };
            meta.parentThickness = Stage4Thickness(center, radius, rand, key, out meta.parentInset);
            var parts = SplitParent(parent, target, new System.Random(71309 + i));
            foreach (var part in parts)
            {
                meta.internalEdges = InternalEdges(part, parent);
                cells.Add(part);
                metadata.Add(meta);
            }
        }
        Stage4SlabCount = cells.Count;
        for (int i = interior; i < parents.Count; i++) cells.Add(parents[i]);
        return BuildSlabs(cells, hole, true, key, metadata);
    }

    Mesh BuildSlabs(List<List<Point>> cells, Vector4 hole, bool peripheral, Stage4MeshKey key = default, List<SlabMeta> metadata = null)
    {
        int capacity = cells.Count * 44;
        var verts = new List<Vector3>(capacity);
        var normals = new List<Vector3>(capacity);
        var tangents = new List<Vector4>(capacity);
        var uv = new List<Vector2>(capacity);
        var centers = new List<Vector2>(capacity);
        var shapes = new List<Vector4>(capacity);
        var edges = new List<Vector4>(capacity);
        var parents = peripheral ? new List<Vector4>(capacity) : null;
        var parentBases = peripheral ? new List<Vector4>(capacity) : null;
        var tris = new List<int>(capacity * 2);
        Vector3 Point3(Point v) => new Vector3((float)v.x,0,(float)v.z);
        for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
        {
            var cell = cells[cellIndex];
            Vector3 center = Vector3.zero;
            float margin = hole.x, area = 0;
            Vector3 start = Point3(cell[0]);
            for (int i = 0; i < cell.Count; i++)
            {
                Vector3 a = Point3(cell[i]), b = Point3(cell[(i + 1) % cell.Count]);
                float weight = Vector3.Cross(a - start,b - start).y;
                center += (start + a + b) * weight;
                area += weight;
                margin = Mathf.Min(margin,Mathf.Min(hole.x - Mathf.Abs(a.x),Mathf.Min(a.z - hole.y,hole.z - a.z)));
            }
            center /= 3 * area;
            float radius = 0;
            foreach (Point v in cell) radius = Mathf.Max(radius,(Point3(v) - center).magnitude);
            float rand = Mathf.Repeat(center.x * 13.37f + center.z * 7.81f,1);
            float thickness = Mathf.Lerp(0.28f, 1.05f, Mathf.InverseLerp(0.65f, 3.7f, radius)) + rand * 0.1f;
            float inset = 0.12f + 0.1f * Mathf.Repeat(rand * 7.37f, 1f);
            if (peripheral) thickness = Stage4Thickness(center, radius, rand, key, out inset);
            bool jagged = peripheral && key.rootJag > 0.001f;
            float keel = jagged ? 1f + key.rootJag * (0.28f + 0.45f * Mathf.Repeat(rand * 17.13f, 1f)) : 1f;
            Vector3 bottom = center - Vector3.up * (thickness * keel);
            if (jagged) stage4RootDepth = Mathf.Max(stage4RootDepth, -bottom.y + 0.01f); // 实际龙骨可能超过预留的 45% 起伏
            Vector3 Bottom(Vector3 p)
            {
                if (!jagged) return bottom + (p - center) * (1f - inset);
                float vh1 = Mathf.Repeat(Mathf.Sin(p.x * 19.31f + p.z * 31.17f + rand * 11.7f) * 43758.5453f, 1f);
                float vh2 = Mathf.Repeat(Mathf.Sin(p.x * 41.13f - p.z * 17.91f + rand * 23.3f) * 19381.231f, 1f);
                float localDepth = thickness * (1f + (vh1 - 0.45f) * 0.60f * key.rootJag);
                float localInset = inset * (0.72f + 0.60f * vh2);
                Vector3 bp = center + (p - center) * (1f - localInset);
                bp.y = -localDepth;
                return bp;
            }
            float mobility = Mathf.SmoothStep(0,1,Mathf.InverseLerp(0.6f,8f,margin));
            if (peripheral) mobility = cellIndex >= Stage4SlabCount ? -1f : 0f; // 同一趟裁剪中仅外框固定
            float bias = SlabBias(center, rand);
            SlabMeta meta = metadata != null && cellIndex < metadata.Count ? metadata[cellIndex] : default;
            void Vertex(Vector3 pos,Vector3 normal,Vector4 tan,Vector2 tex,float top,float edge,float depth,Vector3 sourcePoint = default)
            {
                verts.Add(pos); normals.Add(normal); tangents.Add(tan); uv.Add(tex);
                centers.Add(new Vector2(center.x,center.z)); shapes.Add(new Vector4(rand,mobility,top,bias)); edges.Add(new Vector4(edge,depth,radius,thickness));
                if (!peripheral) return;
                parents.Add(new Vector4(meta.parentCenter.x, meta.parentCenter.y, meta.parentRand, meta.parentRadius));
                Vector2 baseXZ = Vector2.Lerp(new Vector2(sourcePoint.x, sourcePoint.z), meta.parentCenter, meta.parentInset);
                parentBases.Add(new Vector4(baseXZ.x, baseXZ.y, meta.parentThickness, meta.parentBias));
            }
            int fan = verts.Count;
            if (!peripheral)
            {
                Vertex(center,Vector3.up,tangent,UV(center),1,0,0);
                foreach (Point v in cell) Vertex(Point3(v),Vector3.up,tangent,UV(Point3(v)),1,1,0);
            }
            int cap = verts.Count;
            Vector4 reverse = new Vector4(tangent.x, tangent.y, tangent.z, -tangent.w);
            Vertex(bottom, Vector3.down, reverse, UV(bottom), 0, 0, 1, center);
            foreach (Point v in cell)
            {
                Vector3 p = Bottom(Point3(v));
                Vertex(p, Vector3.down, reverse, UV(p), 0, 1, 1, Point3(v));
            }
            for (int i = 0; i < cell.Count; i++)
            {
                int j = (i + 1) % cell.Count;
                Vector3 a = Point3(cell[i]), b = Point3(cell[j]), dir = (b - a).normalized;
                float rimFlag = meta.internalEdges != null && meta.internalEdges[i] ? -1f : 1f;
                if (peripheral)
                {
                    int topIndex = verts.Count;
                    Vertex(center,Vector3.up,tangent,UV(center),1,0,0);
                    Vertex(a,Vector3.up,tangent,UV(a),1,rimFlag,0);
                    Vertex(b,Vector3.up,tangent,UV(b),1,rimFlag,0);
                    tris.Add(topIndex); tris.Add(topIndex + 1); tris.Add(topIndex + 2);
                }
                else
                {
                    tris.Add(fan); tris.Add(fan + 1 + i); tris.Add(fan + 1 + j);
                }
                tris.Add(cap); tris.Add(cap + 1 + j); tris.Add(cap + 1 + i);
                Vector3 lowA = Bottom(a), lowB = Bottom(b);
                Vector3 normal = jagged
                    ? (Vector3.Cross(lowA - a, b - a) + Vector3.Cross(lowA - b, lowB - b)).normalized
                    : Vector3.Cross(lowA - a, dir).normalized;
                Vector4 tan = new Vector4(dir.x,0,dir.z,-1);
                float u = (b - a).magnitude * wallScale;
                int k = verts.Count;
                Vertex(a,normal,tan,Vector2.zero,0,rimFlag,0);
                Vertex(b,normal,tan,new Vector2(u,0),0,rimFlag,0);
                Vertex(lowA,normal,tan,new Vector2(0,-lowA.y * wallScale),0,rimFlag,1,a);
                Vertex(lowB,normal,tan,new Vector2(u,-lowB.y * wallScale),0,rimFlag,1,b);
                tris.Add(k); tris.Add(k + 2); tris.Add(k + 1);
                tris.Add(k + 1); tris.Add(k + 2); tris.Add(k + 3);
            }
        }
        if (!peripheral) MainSlabCount = cells.Count;
        Mesh mesh = NewMesh("Impact Fractured Ground");
        if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(verts); mesh.SetNormals(normals); mesh.SetTangents(tangents);
        mesh.SetUVs(0,uv); mesh.SetUVs(1,centers); mesh.SetUVs(2,shapes); mesh.SetUVs(3,edges);
        if (peripheral) { mesh.SetUVs(4, parents); mesh.SetUVs(5, parentBases); }
        mesh.SetTriangles(tris,0,false);
        mesh.bounds = peripheral
            ? new Bounds(new Vector3(0, 160, (hole.z + hole.y) * 0.5f), new Vector3(hole.x * 2 + 160, 480, hole.z - hole.y + 160))
            : new Bounds(new Vector3(0, 16, (hole.z + hole.y) * 0.5f), new Vector3(hole.x * 2 + 40, 72, hole.z - hole.y + 40));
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
        if (!visible || !stage3 || resetStage4Core || !mesh || !material || lift <= 0f)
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

    //--------------------第四镜统一地面缓存与切换--------------------
    void ReleaseExtension()
    {
        ReleaseMesh(stage4Ring);
        ReleaseMesh(stage4Slabs);
        ReleaseMesh(stage4Bed);
        stage4Ring = stage4Slabs = stage4Bed = null;
        extension = Vector4.zero;
        Stage4ParentSlabCount = Stage4SlabCount = Stage4FarSlabCount = 0;
        extensionKey = default;
    }

    bool EnsureExtension(BurstSequenceController.GiantMeteorTrack gm, Vector3 start)
    {
        Vector3 end = start + gm.stage3PullbackCameraOffset;
        float Extend(float configured, float required) => Mathf.Max(Mathf.Max(10f, configured), Mathf.Ceil(required / 10f) * 10f);
        Vector4 hole = new Vector4(HalfW + Extend(gm.stage4GroundSideExtend, Mathf.Abs(end.x) + 14f - HalfW),
            Near - Extend(gm.stage4GroundBackExtend, Near - end.z + 14f), Far + Extend(gm.stage4GroundFarExtend, end.z + 14f - Far), 10f);
        float dMin = Mathf.Max(0f, gm.stage4DepthTransitionRange.x);
        float tMin = Mathf.Clamp(gm.stage4ThicknessRange.x, 0.25f, 8.2f);
        bool shatter = gm.stage4ShatterEnabled;
        var key = new Stage4MeshKey
        {
            hole = hole, camZ = Mathf.Round(end.z / 4f) * 4f,
            nearBase = Mathf.Clamp(gm.stage4NearBaseDensity, 0.2f, 2f), farBase = Mathf.Clamp(gm.stage4FarBaseDensity, 0.15f, 1.5f),
            nearDetail = shatter ? 0 : Mathf.Clamp(gm.stage4NearDetailCount, 0, 500), farDetail = shatter ? 0 : Mathf.Clamp(gm.stage4FarDetailCount, 0, 300),
            shatterEnabled = shatter, shatterRatio = shatter ? Mathf.Clamp01(gm.stage4ShatterRatio) : 0f,
            nearPieces = shatter ? Mathf.Clamp(gm.stage4ShatterNearPieces, 1, 6) : 1, farPieces = shatter ? Mathf.Clamp(gm.stage4ShatterFarPieces, 1, 4) : 1,
            thicknessRange = new Vector2(tMin, Mathf.Clamp(gm.stage4ThicknessRange.y, tMin + 0.1f, 8.5f)), thicknessRandom = Mathf.Clamp01(gm.stage4ThicknessRandom),
            rootJag = Mathf.Clamp01(gm.stage4RockRootJag),
            depthRange = new Vector2(dMin, Mathf.Max(dMin + 10f, gm.stage4DepthTransitionRange.y))
        };
        key.bedDepth = Mathf.Max(Mathf.Clamp(gm.stage4BedDepth, 1.5f, 10f), key.thicknessRange.y * (1f + key.rootJag * 0.45f));
        if (hole.Equals(extension))
        {
            if (!stage4Ring || !stage4Slabs || !stage4Bed) return false;
            if (!key.Equals(extensionKey))
            {
                var filter = stage4Slabs.GetComponent<MeshFilter>();
                Mesh previous = filter.sharedMesh;
                float previousDepth = stage4RootDepth;
                filter.sharedMesh = BuildStage4UnifiedSlabs(key);
                if (stage4RootDepth != previousDepth)
                {
                    var bedFilter = stage4Bed.GetComponent<MeshFilter>();
                    Mesh previousBed = bedFilter.sharedMesh;
                    bedFilter.sharedMesh = BuildBed(hole, stage4RootDepth);
                    Release(previousBed);
                }
                extensionKey = key;
                Release(previous);
            }
            return true;
        }
        ReleaseExtension();
        extension = hole;
        extensionKey = key;
        Bounds bounds = source.bounds;
        for (int n = 0; n < 4; n++)
        {
            Vector3 p = plane.InverseTransformPoint(origin + rotation * Corner(n, hole));
            if (Mathf.Min(p.x - bounds.min.x, bounds.max.x - p.x) * plane.lossyScale.x < 10f ||
                Mathf.Min(p.z - bounds.min.z, bounds.max.z - p.z) * plane.lossyScale.z < 10f) return false;
        }
        stage4Ring = Create(root.transform, BuildRing(planeCorners, hole), ring.sharedMaterial, true);
        stage4Slabs = Create(root.transform, BuildStage4UnifiedSlabs(key), surface, true);
        stage4Bed = Create(root.transform, BuildBed(hole, stage4RootDepth), lava, false);
        return true;
    }

    void SetExtensionVisible(bool enabled)
    {
        if (stage4Ring) stage4Ring.enabled = enabled;
        if (stage4Slabs) stage4Slabs.enabled = enabled;
        if (stage4Bed) stage4Bed.enabled = enabled;
        if (visible && ring && slabs && bed) ring.enabled = slabs.enabled = bed.enabled = !enabled;
    }

    public void HoldStage3(float end, float time, float riseEnd, Vector3 cameraPosition, BurstSequenceController.GiantMeteorTrack gm, float pb, Vector3 pullbackPosition)
    {
        if (!original || !ring || !slabs || !bed || count == 0) return;
        if (burst) burst.SetVector(BoundsId, Vector4.zero);
        burst = null;
        stage3 = true;
        gm.EnsureStage4Ground();
        float progress = Mathf.InverseLerp(gm.stage3StartTime, riseEnd, time);
        Vector3 view = Local(cameraPosition);
        bool ready = gm.stage3PullbackEnabled && gm.stage4GroundEnabled && EnsureExtension(gm, view);
        bool stage4Active = ready && pb > 0.0001f;
        float k = stage4Active ? 1f : 0f;
        float cut = gm.stage3PullbackStartTime;
        float crackStart = Mathf.Max(cut, gm.stage4GroundCrackStartTime);
        float crackEnd = Mathf.Max(crackStart + 0.05f, gm.stage4GroundCrackEndTime);
        float floatStart = Mathf.Max(cut, gm.stage4GroundFloatStartTime);
        float floatEnd = Mathf.Max(floatStart + 0.05f, gm.stage4GroundFloatEndTime);
        float crackLinear = k > 0f ? Mathf.InverseLerp(crackStart, crackEnd, time) : 0f;
        float floatLinear = k > 0f ? Mathf.InverseLerp(floatStart, floatEnd, time) : 0f;
        float stage4Hover = k > 0f ? Mathf.Max(0f, time - floatEnd) : 0f;
        float crackPower = Mathf.Max(0.3f, gm.stage4GroundCrackPower);
        float crackEased = Mathf.Pow(crackLinear, crackPower);
        surface.SetVector(Stage4TimingId, new Vector4(crackLinear, floatLinear, 0f, stage4Hover));
        surface.SetVector(Stage4CrackCurveId, new Vector4(gm.stage4GroundStartCrack, crackPower, gm.stage4GroundCrackSpreadDelay, Mathf.Max(0.3f, gm.stage4GroundFloatPower)));
        surface.SetVector(Stage4FloatDelayId, new Vector4(gm.stage4GroundFloatDelay, 0f, 0f, 0f));
        surface.SetVector(Stage4FloatSideId, new Vector4(
            Mathf.Clamp(gm.stage4GroundSideFirstDelay, 0f, 0.75f),
            Mathf.Clamp(gm.stage4GroundCenterWidth, 0.2f, 1.8f),
            Mathf.Clamp(gm.stage4GroundCenterHeightScale, 0f, 1.5f),
            Mathf.Clamp(gm.stage4GroundSideHeightBoost, 0.5f, 2.5f)));
        Vector3 guard = Local(pullbackPosition);
        surface.SetVector(ExtensionId, extension);
        Vector2 range = extensionKey.depthRange;
        surface.SetVector(Stage4DepthProfileId, stage4Active ? new Vector4(range.x, range.y, gm.stage4NearCrackScale, gm.stage4FarCrackScale) : Vector4.zero);
        surface.SetVector(Stage4FloatDepthId, stage4Active ? new Vector4(gm.stage4NearFloatScale, gm.stage4FarFloatScale, gm.stage4FloatDepthDelay, 0f) : Vector4.zero);
        if (stage4Active)
        {
            float sStart = Mathf.Max(cut, gm.stage4ShatterStartTime);
            float sEnd = Mathf.Max(sStart + 0.05f, gm.stage4ShatterEndTime);
            float shatterLinear = gm.stage4ShatterEnabled ? Mathf.InverseLerp(sStart, sEnd, time) : 0f;
            surface.SetVector(Stage4ShatterId, new Vector4(shatterLinear, Mathf.Max(0.3f, gm.stage4ShatterPower), Mathf.Clamp(gm.stage4ShatterDelay, 0f, 0.8f), gm.stage4ShatterEnabled ? 1f : 0f));
            surface.SetVector(Stage4ShatterExtraId, new Vector4(gm.stage4ShatterGap, gm.stage4ShatterBurstSpread, gm.stage4ShatterGlowBoost, gm.stage4ShatterTumbleDeg * Mathf.Deg2Rad));
            surface.SetVector(Stage4ShatterInteractId, new Vector4(Mathf.Clamp(gm.stage4ShatterCascade, 0f, 0.65f), gm.stage4ShatterPryDeg * Mathf.Deg2Rad, gm.stage4ShatterHeave, Mathf.Clamp(gm.stage4ShatterMidAirRatio, 0f, 0.85f)));
            surface.SetVector(Stage4RockLookId, new Vector4(gm.stage4RockBrightness, gm.stage4WallDarkness, gm.stage4SlabEmberScale, gm.stage4MassInertia));
        }
        else ClearShatter();
        surface.SetVector(GroundParamsId, stage4Active ? new Vector4(1f, gm.stage4GroundMinCrack, gm.stage4GroundFloatHeightMul, gm.stage4GroundChunkScaleMul) : Vector4.zero);
        surface.SetVector(CameraGuardId, new Vector4(guard.x, guard.y, guard.z, gm.stage4GroundFloatGuard));
        lava.SetVector(BoundsId, k > 0f ? extension : Hole);
        float extLavaHeat = Mathf.Lerp(gm.stage4GroundStartLavaHeat, gm.stage4GroundMinLavaHeat, crackEased) * k;
        resetStage4Core = stage4Active;
        surface.SetFloat(Stage4ResetCoreId, k);
        lava.SetVector(Stage4BedParamsId, stage4Active ? new Vector4(1f, extLavaHeat, 1f, 0f) : Vector4.zero);
        lava.SetVector(Stage3CoreBoundsId, Hole);
        surface.SetVector(ViewId, new Vector4(view.x, view.y, view.z, Mathf.Max(0f, time - riseEnd)));
        // 第四镜独立沿用 Overview Scene Normal 原有浮石造型、起飞高度与熔岩亮度基准。
        surface.SetVector(StyleId, stage4Active ? new Vector4(0.12f, 28.2f * Mathf.Deg2Rad, 0.258f, 1f) :
            new Vector4(gm.stage3FloatHoverDrift, gm.stage3FloatFaceCamDeg * Mathf.Deg2Rad, gm.stage3FloatEmberKeep, gm.stage3FloatScaleVariation));
        surface.SetVector(FlatId, stage4Active ? new Vector4(0.18f, 1.08f, Mathf.Clamp(gm.stage4FloatThicknessScale, 0.3f, 2f), 0f) :
            new Vector4(gm.stage3FloatFlatRatio, gm.stage3FloatFlatWidth, gm.stage3FloatFlatThickness, 0f));
        float slabLiftMul = Mathf.Lerp(gm.stage4GroundStartSlabLift, gm.stage4GroundSlabLiftMul, crackEased);
        SetSlabLift(stage4Active ? slabLiftMul : Mathf.SmoothStep(1f, gm.stage3SlabLift, progress / 0.12f));
        surface.SetVector(FloatId, stage4Active ? new Vector4(floatLinear, 6.54f, 1f, 2.496f) :
            new Vector4(progress, gm.stage3FloatEnabled ? gm.stage3FloatHeight : 0f, gm.stage3FloatVariation, gm.stage3FloatSmall));
        surface.SetVector(ExtraId, stage4Active ? new Vector4(0f, 1f, 45f * Mathf.Deg2Rad, gm.stage4GroundFloatGuard) :
            new Vector4(gm.stage3FloatDelay, gm.stage3FloatPower, gm.stage3FloatRotation * Mathf.Deg2Rad, gm.stage3FloatGuard));
        var shadows = gm.stage3DisableGroundShadows ? ShadowCastingMode.Off : original.shadowCastingMode;
        if (ring.shadowCastingMode != shadows) ring.shadowCastingMode = slabs.shadowCastingMode = shadows;
        lava.SetFloat(GlowId, baseGlow * (stage4Active ? 3f * gm.stage4BedBrightness * Mathf.Lerp(1f, gm.stage4GroundLavaGlowMul, crackEased) : gm.stage3LavaGlow));
        if (ready)
        {
            stage4Ring.shadowCastingMode = stage4Slabs.shadowCastingMode = ShadowCastingMode.Off;
            if (stage4Ring.sharedMaterial != ring.sharedMaterial) stage4Ring.sharedMaterial = ring.sharedMaterial;
        }
        Evaluate(end, true, stage4Active || gm.stage3LavaFlow ? time : end);
        SetExtensionVisible(visible && stage4Active);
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
            planeCorners = outer;
            surface = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            lava = new Material(lavaShader) { hideFlags = HideFlags.HideAndDontSave };
            root = new GameObject("Burst Fractured Ground") { hideFlags = HideFlags.HideAndDontSave };
            if (root.scene != ground.gameObject.scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, ground.gameObject.scene);
            Transform parent = root.transform;
            ring = Create(parent,BuildRing(outer, Hole),mat,true);
            bed = Create(parent,BuildBed(Hole),lava,false);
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
        lava.SetFloat(HeatId, heat);
    }
    void ClearShatter()
    {
        surface.SetVector(Stage4ShatterId, Vector4.zero);
        surface.SetVector(Stage4ShatterExtraId, Vector4.zero);
        surface.SetVector(Stage4ShatterInteractId, Vector4.zero);
        surface.SetVector(Stage4RockLookId, new Vector4(1f, 0.44f, 1f, 0f));
    }

    public void Hide()
    {
        if (stage3)
        {
            SetExtensionVisible(false);
            resetStage4Core = false;
            if (lava)
            {
                lava.SetVector(BoundsId, Hole);
                lava.SetVector(Stage4BedParamsId, Vector4.zero);
            }
            if (surface)
            {
                surface.SetVector(GroundParamsId, Vector4.zero);
                surface.SetVector(Stage4DepthProfileId, Vector4.zero);
                surface.SetVector(Stage4FloatDepthId, Vector4.zero);
                ClearShatter();
                surface.SetVector(Stage4TimingId, Vector4.zero);
                surface.SetFloat(Stage4ResetCoreId, 0f);
            }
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
        ReleaseExtension();
        MainSlabCount = 0;
        planeCorners = null;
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

