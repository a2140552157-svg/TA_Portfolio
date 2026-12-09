using System.Collections.Generic;
using UnityEngine;
//收集场景里的 Fog Void → 找离相机最近的 8 个 → 把这 8 个 Void 的位置和大小传给 Shader。
[ExecuteAlways]
public class GlobalFogVoidManager : MonoBehaviour
{
    private static readonly List<GlobalFogVoid> registeredVoids = new List<GlobalFogVoid>();
    private static readonly int FogVoidCountId = Shader.PropertyToID("_FogVoidCount");
    private static readonly int FogVoidPositionsId = Shader.PropertyToID("_FogVoidPositions");
    private static readonly int FogVoidSizesId = Shader.PropertyToID("_FogVoidSizes");

    private readonly List<GlobalFogVoid> sortedVoids = new List<GlobalFogVoid>();
    private readonly Vector4[] voidPositions = new Vector4[8];
    private readonly Vector4[] voidSizes = new Vector4[8];

    [SerializeField,InspectorName("距离排序中心")]
    private Transform trackingCenter;

    [SerializeField,Min(0.1f),InspectorName("重新排序间隔")]
    private float sortInterval = 3f;

    private float nextSortTime;
    private bool dataDirty = true;
    private int selectedVoidCount;

    public static GlobalFogVoidManager Instance { get; private set; }

    public static void Register(GlobalFogVoid fogVoid)
    {
        if(fogVoid == null || registeredVoids.Contains(fogVoid)) return;
        registeredVoids.Add(fogVoid);
        NotifyDataChanged();
    }

    public static void Unregister(GlobalFogVoid fogVoid)
    {
        registeredVoids.Remove(fogVoid);
        NotifyDataChanged();
    }

    public static void NotifyDataChanged()
    {
        if(Instance != null) Instance.dataDirty = true;
    }

    private void OnEnable()
    {
        Instance = this;
        if(trackingCenter == null && Camera.main != null) trackingCenter = Camera.main.transform;
        dataDirty = true;
    }

    private void OnDisable()
    {
        if(Instance == this) Instance = null;
    }

    private void LateUpdate()
    {
        if(trackingCenter == null && Camera.main != null) trackingCenter = Camera.main.transform;

        if(!Application.isPlaying || Time.unscaledTime >= nextSortTime)
        {
            SortVoids();
            nextSortTime = Time.unscaledTime + sortInterval;
        }

        if(dataDirty) UpdateVoidData();
    }

    private void SortVoids()
    {
        Vector3 center = trackingCenter != null ? trackingCenter.position : transform.position;

        sortedVoids.Clear();

        for(int index = 0;index < registeredVoids.Count;index++)
        {
            GlobalFogVoid fogVoid = registeredVoids[index];
            if(fogVoid != null && fogVoid.isActiveAndEnabled) sortedVoids.Add(fogVoid);
        }

        sortedVoids.Sort((a,b) =>
        {
            float distanceA = (a.transform.position - center).sqrMagnitude;
            float distanceB = (b.transform.position - center).sqrMagnitude;
            int result = distanceA.CompareTo(distanceB);
            return result != 0 ? result : a.GetInstanceID().CompareTo(b.GetInstanceID());
        });

        dataDirty = true;
    }

    private void UpdateVoidData()
    {
        selectedVoidCount = Mathf.Min(8,sortedVoids.Count);

        for(int index = 0;index < selectedVoidCount;index++)
        {
            GlobalFogVoid fogVoid = sortedVoids[index];
            Vector3 halfSize = fogVoid.transform.lossyScale * 0.5f;
            float falloff = 10f * Mathf.Pow(1f - fogVoid.Falloff,2f);

            voidPositions[index] = new Vector4(
                fogVoid.transform.position.x,
                fogVoid.transform.position.y,
                fogVoid.transform.position.z,
                falloff
            );

            voidSizes[index] = new Vector4(
                1f / (0.0001f + halfSize.x * halfSize.x),
                1f / (0.0001f + halfSize.y * halfSize.y),
                1f / (0.0001f + halfSize.z * halfSize.z),
                fogVoid.Roundness
            );
        }

        dataDirty = false;
    }

    public bool ApplyToMaterial(Material material)
    {
        if(material == null || selectedVoidCount == 0) return false;

        material.SetInt(FogVoidCountId,selectedVoidCount);//_FogVoidSizes.w：Box 与 Sphere 的混合值。
        material.SetVectorArray(FogVoidPositionsId,voidPositions);//_FogVoidPositions.xyz：Void 世界坐标。w：边缘柔化。
        material.SetVectorArray(FogVoidSizesId,voidSizes);//_FogVoidSizes.xyz：半尺寸平方的倒数。
        return true;
    }

    public bool ApplyToPropertyBlock(MaterialPropertyBlock propertyBlock,int countId,int positionsId,int sizesId)
    {
        if(propertyBlock == null) return false;
        propertyBlock.SetInt(countId,selectedVoidCount);
        if(selectedVoidCount == 0) return false;
        propertyBlock.SetVectorArray(positionsId,voidPositions);
        propertyBlock.SetVectorArray(sizesId,voidSizes);
        return true;
    }
}
