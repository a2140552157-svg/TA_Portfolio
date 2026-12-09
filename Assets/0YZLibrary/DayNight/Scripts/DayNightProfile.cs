using System;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

public enum DayNightSkyMode//昼夜模式
{
    Advanced,
    Simple
}
public enum DayNightLightingMode//灯光模式。
{
    Single,//一个平行灯
    Dual//两个 Directional Light。
}
[Serializable]
public class DayNightTimeSettings
{
    [Tooltip("进入运行模式时使用的初始时间")]//Tooltip 不参与程序逻辑。只是鼠标放在 Inspector 参数上时显示说明。
    [Range(0f,24f)] public float initialTimeOfDay=8f;
    [Tooltip("是否自动推进时间")]
    public bool simulateTime=true;
    [Tooltip("现实中经过多少分钟，游戏内完成一个昼夜")]
    [Min(0.01f)] public float cycleLengthInMinutes=10f;
    [Tooltip("白天长度倍率，数值越大，白天越长")]
    [Range(0.1f,10f)] public float dayLengthModifier=1f;
    [Tooltip("夜晚长度倍率，数值越大，夜晚越长")]
    [Range(0.1f,10f)] public float nightLengthModifier=1f;
    [Tooltip("初始天数")]
    [Min(1)] public int startDay=1;
    [Tooltip("每个月包含多少天")]
    [Min(1)] public int daysInMonth=30;
    [Tooltip("每年包含多少个月")]
    [Min(1)] public int monthsInYear=12;
}
[Serializable]
public class DayNightOrbitSettings//太阳和月亮怎么转。
{
    [Tooltip("太阳轨道的时间偏移")]
    public float customSunOffset=-8f;
    [Tooltip("太阳轨道的水平旋转角度")]
    [Range(0f,360f)] public float customSunRotation=88f;
    [Tooltip("solarTime低于或等于这个值时进入夜晚")]
    [Range(0.2f,0.7f)] public float dayNightSwitch=0.45f;
}
[Serializable]
public class DayNightSkySettings//这个类就是专门保存“天空背景怎么画”的参数。
{
    public DayNightSkyMode skyMode=DayNightSkyMode.Advanced;
    [Header("朝向太阳的六层天空颜色")]
    public Gradient frontColorGradient0=new Gradient();
    public Gradient frontColorGradient1=new Gradient();
    public Gradient frontColorGradient2=new Gradient();
    public Gradient frontColorGradient3=new Gradient();
    public Gradient frontColorGradient4=new Gradient();
    public Gradient frontColorGradient5=new Gradient();
    [Header("背向太阳的六层天空颜色")]
    public Gradient backColorGradient0=new Gradient();
    public Gradient backColorGradient1=new Gradient();
    public Gradient backColorGradient2=new Gradient();
    public Gradient backColorGradient3=new Gradient();
    public Gradient backColorGradient4=new Gradient();
    public Gradient backColorGradient5=new Gradient();
    [Header("六层天空的高度分布")]
    [Range(-0.1f,1f)] public float distribution0=0.015f;
    [Range(-0.1f,1f)] public float distribution1=0.129f;
    [Range(-0.1f,1f)] public float distribution2=0.358f;
    [Range(-0.1f,1f)] public float distribution3=0.779f;
    [Header("天空整体参数")]
    public AnimationCurve intensityCurve = AnimationCurve.Linear(0f,1f,1f,1f);//天空整体亮度随 solarTime 的变化曲线。
    public AnimationCurve mieScatteringIntensityCurve=AnimationCurve.Linear(0f,0f,1f,1f);
    [Min(0f)] public float intensity=1f;
    [Range(0f,2f)] public float mieScatteringMultiplier=1f;
    [ColorUsage(false,true)] public Color skyColorTint=Color.white;
    [Range(0f,2f)] public float skyColorExponent=1.2f;
}
[Serializable]
public class DayNightCelestialSettings
{
    [Header("太阳")]
    public Texture2D sunTexture;
    [GradientUsage(true)] public Gradient sunDiscColorGradient=new Gradient();//太阳圆盘本体颜色//GradientUsage支持 HDR
    [GradientUsage(true)] public Gradient sunScatteringColorGradient=new Gradient();//太阳周围Mie散射颜色
    public AnimationCurve sunDiscIntensityCurve=AnimationCurve.Linear(0f,1f,1f,1f);
    [Min(0.01f)] public float sunScale=7f;
    
    [Header("月亮")]
    public bool enableMoon=true;
    public Texture2D moonTexture;
    [GradientUsage(true)] public Gradient moonColorGradient=new Gradient();
    // 默认保持1时与迁移包一致，后续可以自行制作月亮亮度变化
    public AnimationCurve moonIntensityCurve=AnimationCurve.Linear(0f,1f,1f,1f);
    [Min(0.01f)] public float moonScale=7f;
    [Range(-2f,2f)] public float moonPhase=0f;
    [Header("月光晕")]
    public bool enableMoonGlow=false;
    public Texture2D moonGlowTexture;
    [GradientUsage(true)] public Gradient moonGlowColorGradient=new Gradient();
    public AnimationCurve moonGlowIntensityCurve=AnimationCurve.Linear(0f,0f,1f,1f);
}
[Serializable]
public class DayNightStarSettings
{
    public bool enableStars=true;
    public Cubemap starsTexture;
    
    //Unity 里“一个数随着另一个数变化”的可视化曲线。
    // public AnimationCurve starIntensityCurve=AnimationCurve.Linear(0f,1f,1f,0f);
    public AnimationCurve starIntensityCurve=
        new AnimationCurve(new Keyframe(0f,2f,0.085266516f,0.085266516f),
            new Keyframe(0.24226823f,1.6664829f,-2.991319f,-2.991319f),
            new Keyframe(0.5965074f,0.008752085f,-0.09524627f,-0.09524627f),
            new Keyframe(1f,0f,-0.021690818f,-0.021690818f));
    
    public bool enableGalaxy=true;
    public Cubemap galaxyTexture;
    
    // public AnimationCurve galaxyIntensityCurve=AnimationCurve.Linear(0f,1f,1f,0f);
    public AnimationCurve galaxyIntensityCurve=
        new AnimationCurve(new Keyframe(-0.030366909f,0.5f,-0.0010944334f,-0.0010944334f),
            new Keyframe(0.2869789f,0.4267584f,-0.78694266f,-0.78694266f),
            new Keyframe(0.5994185f,0.0009220154f,-0.032852825f,-0.032852825f),
            new Keyframe(1f,0f,-0.0023016925f,-0.0023016925f));
    
    public bool enableTwinkling=true;
    public Cubemap starsTwinklingTexture;
    [Range(0f,1f)] public float starsTwinklingSpeed=0.25f;
    public bool enableDithering=true;
}
[Serializable]
public class DayNightLightingSettings
{
    public DayNightLightingMode lightingMode=DayNightLightingMode.Single;
    public bool setDirectLighting=true;
    [Min(1)] public int updateIntervalFrames=1;
    public AnimationCurve sunIntensityCurve=
        new AnimationCurve(
            new Keyframe(0f,0f),
            new Keyframe(0.42f,0f),
            new Keyframe(0.45f,0.01f),
            new Keyframe(0.5f,0.15f),
            new Keyframe(0.6f,0.65f),
            new Keyframe(1f,1f));
    public AnimationCurve moonIntensityCurve=
        new AnimationCurve(
            new Keyframe(0f,0f),
            new Keyframe(0.4f,0f),
            new Keyframe(0.5f,0.03f),
            new Keyframe(0.6f,0.15f),
            new Keyframe(0.75f,0.35f),
            new Keyframe(1f,0.5f));
    [GradientUsage(true)] public Gradient sunColorGradient=new Gradient();
    [GradientUsage(true)] public Gradient moonColorGradient=new Gradient();
    [Range(0f,2f)] public float directLightIntensityModifier=1f;
    [Range(0f,1f)] public float shadowIntensity=1f;
}
[Serializable]
public class DayNightAmbientSettings
{
    public bool setAmbientLighting=true;
    public AmbientMode ambientMode=AmbientMode.Skybox;
    [GradientUsage(true)] public Gradient ambientSkyColorGradient=new Gradient();
    [GradientUsage(true)] public Gradient ambientEquatorColorGradient=new Gradient();
    [GradientUsage(true)] public Gradient ambientGroundColorGradient=new Gradient();
    public AnimationCurve ambientIntensityCurve=AnimationCurve.Constant(0f,1f,0.8050667f);
    [Range(0f,2f)] public float ambientIntensityModifier=1f;
    public bool ambientUpdateEveryFrame=false;
    [Min(0.01f)] public float ambientUpdateInterval=0.1f;
}
[Serializable]
public class DayNightUpdateSettings
{
    [Tooltip("关闭时，天空保持迁移包的每帧更新方式")]
    public bool enableSkyIntervalUpdate = false;
    [Min(1)] public int skyUpdateIntervalFrames=1;
}
[CreateAssetMenu(fileName="DayNightProfile",menuName="Day Night System/Day Night Profile")]
//继承ScriptableObject可以被Unity序列化并保存为.asset的纯数据对象 //序列化 = 把运行中的数据变成可以保存和恢复的形式
public class DayNightProfile : ScriptableObject// 昼夜参数配置资源。
{
    [Header("时间系统")]
    public DayNightTimeSettings time=new DayNightTimeSettings();
    [Header("太阳与月亮轨道")]
    public DayNightOrbitSettings orbit=new DayNightOrbitSettings();
    [Header("天空")]
    public DayNightSkySettings sky=new DayNightSkySettings();
    [Header("太阳与月亮")]
    public DayNightCelestialSettings celestial=new DayNightCelestialSettings();
    [Header("星空与银河")]
    public DayNightStarSettings stars=new DayNightStarSettings();
    [Header("直射光")]
    public DayNightLightingSettings lighting=new DayNightLightingSettings();
    [Header("环境光")]
    public DayNightAmbientSettings ambient=new DayNightAmbientSettings();
    [Header("更新频率")]
    public DayNightUpdateSettings update=new DayNightUpdateSettings();
}