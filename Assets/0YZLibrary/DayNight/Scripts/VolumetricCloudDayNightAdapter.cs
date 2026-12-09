using UnityEngine;
public class VolumetricCloudDayNightAdapter : MonoBehaviour
{
    private static VolumetricCloudDayNightAdapter current;
    public static VolumetricCloudDayNightAdapter Current
    {
        get
        {
            if(current == null || current.dayNightController == null || !current.dayNightController.isActiveAndEnabled) return null;
            return current.gameObject.scene == UnityEngine.SceneManagement.SceneManager.GetActiveScene() ? current : null;
        }
    }
    [Header("昼夜系统")]
    public DayNightController dayNightController;
    [Header("日出日落云光增强")]
    [Range(1f,3f)] public float horizonLightBoost=1.5f;//日出日落时云直射光增强倍率
    [Range(0.01f,0.3f)] public float horizonLightRange=0.15f;//增强影响的太阳高度范围
    [Header("太阳月亮平滑交接")]
    [InspectorName("月光开始淡出"),Range(0f,1f)] public float moonFadeStart=0.37f;
    [InspectorName("云光源切换点"),Range(0f,1f)] public float cloudLightSwitch=0.45f;
    [InspectorName("太阳完全出现"),Range(0f,1f)] public float sunFadeEnd=0.53f;
    [Header("当前光照权重")]
    [Range(0f,1f)] public float currentSunWeight,currentMoonWeight;
    
    [Header("云专用昼夜颜色")]
    [GradientUsage(true)] public Gradient sunLightColorGradient=new Gradient();
    [GradientUsage(true)] public Gradient moonLightColorGradient=new Gradient();
    [GradientUsage(true)] public Gradient ambientColorGradient=new Gradient();
    [Range(0f,2f)] public float ambientLightIntensity=1f;
    [Header("夜晚环境光增强")]
    [Range(1f,3f)] public float nightAmbientBoost=1.45f;
    [Range(0f,1f)] public float nightAmbientStart=0.32f;
    [Range(0f,1f)] public float nightAmbientEnd=0.50f;
    [Header("当前输出")]
    public Vector3 lightDirection=Vector3.down;
    public Color directLightColor=Color.white;
    public Color ambientColor=Color.gray;
    [Range(0f,1f)] public float solarTime;
    [Range(0f,1f)] public float lunarTime;
    public bool isNight;
    private void OnEnable()
    {
        current = this;
        UpdateAdapterState();
    }
    private void OnDisable()
    {
        if(current == this) current = null;
    }
    private void LateUpdate()
    {
        UpdateAdapterState();
    }
    private void UpdateAdapterState()
    {
        if(dayNightController==null||dayNightController.state==null)return;
        DayNightState state=dayNightController.state;
        solarTime=state.solarTime;
        lunarTime=state.lunarTime;
        isNight=state.isNight;

        float moonFade01=Mathf.InverseLerp(moonFadeStart,cloudLightSwitch,solarTime);
        float sunFade01=Mathf.InverseLerp(cloudLightSwitch,sunFadeEnd,solarTime);
        currentMoonWeight=1f-Mathf.SmoothStep(0f,1f,moonFade01);
        currentSunWeight=Mathf.SmoothStep(0f,1f,sunFade01);

        bool useSun=solarTime>=cloudLightSwitch;
        float activeLightWeight=useSun?currentSunWeight:currentMoonWeight;
        lightDirection=useSun?state.sunDirectionWS.normalized:state.moonDirectionWS.normalized;

        Color sunCloudColor=sunLightColorGradient.Evaluate(solarTime);
        Color moonCloudColor=moonLightColorGradient.Evaluate(lunarTime);
        Color cloudLightColor=useSun?sunCloudColor:moonCloudColor;

        float horizonDistance=Mathf.Abs(solarTime-0.5f);
        float horizonMask=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0f,horizonLightRange,horizonDistance));
        float horizonMultiplier=Mathf.Lerp(1f,horizonLightBoost,horizonMask);
        float lightAmplitude=Mathf.Sqrt(Mathf.Max(activeLightWeight,0f));//Shader会平方颜色，因此这里开平方保证最终能量按权重线性变化
        directLightColor=cloudLightColor*lightAmplitude*(useSun?horizonMultiplier:1f);
        directLightColor.a=1f;

        float nightFactor=GetNightFactor(solarTime);
        float ambientMultiplier=ambientLightIntensity*Mathf.Lerp(1f,nightAmbientBoost,nightFactor);
        ambientColor=ambientColorGradient.Evaluate(solarTime)*ambientMultiplier;
    }
    private float GetNightFactor(float currentSolarTime)
    {
        float t=Mathf.InverseLerp(nightAmbientStart,nightAmbientEnd,currentSolarTime);
        return 1f-Mathf.SmoothStep(0f,1f,t);
    }
}
