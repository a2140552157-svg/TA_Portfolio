using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
public class DayNightController : MonoBehaviour
{
    [Header("配置")]
    public DayNightProfile profile;
    [Header("天体节点")]
    public Transform sun;
    public Transform moon;
    public Transform stars;
    [Header("天空材质")]
    public Material skyMaterial;
    [Header("完整直射光")]
    public Light directionalLight;//Single共用灯；Dual模式下作为太阳灯
    public Light additionalDirectionalLight;//Dual模式下的月亮灯
    [Header("当前运行状态")]
    public DayNightState state = new DayNightState();
    [Header("运行控制")]
    [SerializeField] private bool isPaused; //时间现在有没有暂停
    [Header("时间事件")] //Inspector里的分类标题
    public UnityEvent<int> onHourChanged=new UnityEvent<int>(); //小时发生变化时通知其他系统
    public UnityEvent<int> onDayChanged=new UnityEvent<int>(); //天数发生变化时通知其他系统
    public bool IsPaused=>isPaused; //允许其他脚本查看是否暂停，但不能直接修改
    private int skyUpdateFrameCounter;//声明更新计数器
    private int lightingUpdateFrameCounter;
    private float nextAmbientUpdateTime;
    private float starsTwinklingAngle;
    private Material runtimeSkyMaterial,previousSkyMaterial;
    private void OnEnable()
    {
        if(skyMaterial != null)
        {
            previousSkyMaterial = RenderSettings.skybox;
            runtimeSkyMaterial = new Material(skyMaterial); // 播放时只更新材质实例。
        }
        InitializeTime();
    }
    private void OnDisable()
    {
        if(runtimeSkyMaterial == null) return;
        if(RenderSettings.skybox == runtimeSkyMaterial) RenderSettings.skybox = previousSkyMaterial;
        Destroy(runtimeSkyMaterial);
        runtimeSkyMaterial = null;
    }
    
    private void Update()
    {
        if(profile==null)
            return;//没有配置文件时停止整个昼夜系统
        if(profile.time.simulateTime&&!isPaused)
            AdvanceTime(Time.deltaTime);//未暂停时根据昼夜倍率推进时间
        UpdateCelestialOrbit();//根据当前时间计算太阳月亮旋转、solarTime、lunarTime和isNight //Celestial：天体
        UpdateDirectionalLight(false);//根据最终得到的isNight选择太阳方向或月亮方向
        UpdateSkyMaterial(false);
        UpdateAmbientLighting(false);
    }
    public void InitializeTime()
    {
        if(profile==null)
        {
            Debug.LogError("DayNightController没有设置DayNightProfile！",this);//this表示这个错误来自当前这个脚本
            return;
        }
        if(state==null)
            state=new DayNightState();//如果state为空,那么就创建一个新的state
        state.currentDay=Mathf.Max(1,profile.time.startDay);//初始化天数 ,天数永远不会低于第一天
        state.timeOfDay = WrapTime(profile.time.initialTimeOfDay);//初始化时间 WrapTime:如果时间超过0到24的范围,则进入0到24的循环
        UpdateClockValues(false);//更新时分秒 // 把13.5 >> 13:30:00,传入false是希望初始化的时候不要触发“小时变化事件”。
        UpdateCelestialOrbit();
        UpdateDirectionalLight(true);
        UpdateSkyMaterial(true);
        UpdateAmbientLighting(true);
    }
    public void AdvanceTime(float deltaTime)
    {
        if(profile==null)return;
        //一天真实持续多久,比如游戏内完整 24 小时，现实中走 20 分钟,max是为了防止除以0
        float cycleLength = Mathf.Max(0.01f,profile.time.cycleLengthInMinutes);
        //判断当前使用白天还是夜晚倍率
        float timeModifier = state.isNight ? profile.time.nightLengthModifier : profile.time.dayLengthModifier;
        timeModifier=Mathf.Max(0.01f,timeModifier);
        //算“每现实秒推进多少游戏小时”,timeModifier决定了游戏里的时间走的快慢
        float gameHoursPerSecond=24f / (cycleLength * 60f * timeModifier);
        float nextTime = state.timeOfDay + gameHoursPerSecond * deltaTime;//算下一帧的时间是多少
        int passedDays=Mathf.FloorToInt(nextTime/24f);//判断跨了几天
        if(passedDays>0)//更新当前天数
        {
            state.currentDay+=passedDays;
            onDayChanged.Invoke(state.currentDay);//广播:现在进入第几天
        }
        state.timeOfDay=WrapTime(nextTime);//时间重新限制到 0~24
        UpdateClockValues(true);//更新当前时分秒,这里传true,代表如果小时发生变化，要发送小时变化事件。
    }
    
    public void SetTime(float newTimeOfDay)
    {
        state.timeOfDay=WrapTime(newTimeOfDay);
        UpdateClockValues(true);
        UpdateCelestialOrbit();
        UpdateDirectionalLight(true);
        UpdateSkyMaterial(true);
        UpdateAmbientLighting(true);
    }
    
    public void PauseTime()
    {
        isPaused=true;
    }
    
    public void ResumeTime()
    {
        isPaused=false;
    }
    
    public void SetPaused(bool paused)//自己决定暂停还是继续
    {
        isPaused=paused;
    }
    
    private void UpdateClockValues(bool sendHourEvent)
    {
        int previousHour = state.hour;
        state.time01=state.timeOfDay/24f;//今天已经走了百分之多少。
        int totalSeconds=Mathf.FloorToInt(state.timeOfDay*3600f);//把小时转换成总秒数,比如13小时 * 3600秒代表今天已经走过了多少秒
        totalSeconds=Mathf.Clamp(totalSeconds,0,86399);//限制一天的总秒数
        state.hour=totalSeconds/3600;//算出当前的小时
        state.minute=totalSeconds%3600/60;//算分钟,直接代入一个秒数进行计算进行理解即可
        state.second=totalSeconds%60;//算秒
        if(sendHourEvent&&state.hour!=previousHour)
            onHourChanged.Invoke(state.hour);//判断小时有没有变化
    }
    
    //根据当前 timeOfDay，计算太阳和月亮应该转到哪个角度，然后更新太阳、月亮、星空的旋转，同时算出太阳/月亮的世界空间方向。
    public void UpdateCelestialOrbit()
    {
        if(profile==null)return;
        if(sun==null||moon==null||stars==null)
            return;
        //customSunOffset就是让太阳轨道整体向前或者向后偏移。
        float sunRotationX=(state.timeOfDay + profile.orbit.customSunOffset)*15f;//把 0~24 小时映射到 0~360°。//360 / 24 = 15°
        state.sunAngle=Mathf.Repeat(sunRotationX,360f);//把太阳角度限制到 0~360
        state.moonAngle=Mathf.Repeat(state.sunAngle-180f,360f);//月亮永远和太阳相差半圈,所以减去180度
        
        state.solarTime=CalculateCelestialTime(state.sunAngle);
        state.lunarTime=CalculateCelestialTime(state.moonAngle);
        state.isNight=state.solarTime <=profile.orbit.dayNightSwitch;// 当前是不是夜晚。用太阳状态值和一个阈值比较，决定当前算白天还是夜晚。
        
        float rotationY=profile.orbit.customSunRotation;//获取轨道 Y 轴旋转 //customSunRotation:整个轨道朝哪个方向,比如太阳从海面方向升起
        sun.eulerAngles=new Vector3(state.sunAngle,rotationY,0f);
        moon.eulerAngles=new Vector3(state.moonAngle,rotationY,0f);
        stars.localRotation=sun.localRotation;//星空节点的局部旋转，直接复制太阳节点的局部旋转。
        state.sunDirectionWS=(-sun.forward).normalized;//获取一个从场景指向太阳的单位世界空间方向。
        state.moonDirectionWS=(-moon.forward).normalized;//从场景指向月亮的世界空间单位方向。
    }
    //根据现在是白天还是晚上，把太阳/月亮的方向、颜色、亮度交给 Directional Light
    private float CalculateCelestialTime(float angle)//把天体角度 0~360° 转换成一个 0~1 的“天体时间值”。
    {
        angle=Mathf.Repeat(angle,360f);
        
        if(angle<90f)//把这一段的 0~90° 归一化成 0~1。然后在0.5到1之间取值
            return Mathf.Lerp(0.5f,1f,angle/90f);
        if(angle<180f)     //当前角度在第二个 90° 区间里走了百分之多少。
            return Mathf.Lerp(1f,0.5f,(angle-90f)/90f);//这里角度已经不是90度.但我们还是想得到0到1,只需要减掉90度,再归一化即可
        if(angle<270f)
            return Mathf.Lerp(0.5f,0f,(angle-180f)/90f);//第三段：180° ~ 270°,跟上方同一个套路
        
        return Mathf.Lerp(0f,0.5f,(angle-270f)/90f);
    }
    private float WrapTime(float value)
    {
        return Mathf.Repeat(value,24f);//把任何数字循环到 0~24
    }
    private void UpdateDirectionalLight(bool forceUpdate)
    {
        //没有配置文件。用户关闭了直射光控制。根本没绑定 Directional Light。
        if(profile==null||!profile.lighting.setDirectLighting||directionalLight==null)return;
        // 非强制刷新时，按照Profile设置的帧数间隔更新灯光
        if(!forceUpdate)//不是强制更新的时候，就数帧。数够了再更新灯光。
        {
            lightingUpdateFrameCounter++;//帧更新计数器
            int updateInterval=Mathf.Max(1,profile.lighting.updateIntervalFrames);//帧更新次数,默认值是1
            if(lightingUpdateFrameCounter<updateInterval)return;//如果帧更新计数器的值小于帧更新次数,返回
        }
        //如果强制刷新
        lightingUpdateFrameCounter=0;
        float intensityModifier=profile.lighting.directLightIntensityModifier;//整个 Directional Light 的总亮度倍率。
        float shadowStrength=profile.lighting.shadowIntensity;//阴影强度,默认是1
        if(profile.lighting.lightingMode==DayNightLightingMode.Single)//如果灯光模式为单灯
        {
            directionalLight.enabled=true;//主灯开启。
            if(additionalDirectionalLight!=null)//如果第二盏灯不为空
                additionalDirectionalLight.enabled=false;//就关闭第二盏灯
            // Single模式直接按昼夜状态切换，不进行太阳和月亮混光
            if(state.isNight)
            {
                if(moon==null)return;
                directionalLight.transform.rotation=moon.rotation;//把 Directional Light 转到和 Moon 一样的方向。
                directionalLight.color=profile.lighting.moonColorGradient.Evaluate(state.lunarTime);//月亮颜色
                directionalLight.intensity=profile.lighting.moonIntensityCurve.Evaluate(state.lunarTime)*intensityModifier;//月亮亮度
            }
            else
            {
                if(sun==null)return;
                directionalLight.transform.rotation=sun.rotation;
                directionalLight.color=profile.lighting.sunColorGradient.Evaluate(state.solarTime);
                directionalLight.intensity=profile.lighting.sunIntensityCurve.Evaluate(state.solarTime)*intensityModifier;
            }
            directionalLight.shadowStrength=shadowStrength;//最后再给阴影
            return;
        }
        //dual模式
        if(sun==null||moon==null||additionalDirectionalLight==null)return;
        //两盏灯都打开
        directionalLight.enabled=true;
        additionalDirectionalLight.enabled=true;
        // Dual模式下，主灯始终跟随太阳
        directionalLight.transform.rotation=sun.rotation;
        directionalLight.color=profile.lighting.sunColorGradient.Evaluate(state.solarTime);
        directionalLight.intensity=profile.lighting.sunIntensityCurve.Evaluate(state.solarTime)*intensityModifier;
        directionalLight.shadowStrength=shadowStrength;
        // 第二盏灯始终跟随月亮
        additionalDirectionalLight.transform.rotation=moon.rotation;
        additionalDirectionalLight.color=profile.lighting.moonColorGradient.Evaluate(state.lunarTime);
        additionalDirectionalLight.intensity=profile.lighting.moonIntensityCurve.Evaluate(state.lunarTime)*intensityModifier;
        additionalDirectionalLight.shadowStrength=shadowStrength;
    }
    private void UpdateAmbientLighting(bool forceUpdate)
    {
        if(profile==null||!profile.ambient.setAmbientLighting)return;
        float solarTime=state.solarTime;//根据当前度数算出0到1的值,0.5是水平面
        float intensity=profile.ambient.ambientIntensityCurve.Evaluate(solarTime)*profile.ambient.ambientIntensityModifier;//根据solortime算出曲线强度,并乘上自定义强度
        // 环境光模式和强度每帧都可以安全更新
        RenderSettings.ambientMode=profile.ambient.ambientMode;
        RenderSettings.ambientIntensity=intensity;
        if(!forceUpdate&&!profile.ambient.ambientUpdateEveryFrame)//如果这次不是强制更新，而且也没有开启“每帧更新环境光颜色”。 那就进入“间隔更新”模式。
        {
            float updateInterval=Mathf.Max(0.01f,profile.ambient.ambientUpdateInterval);//拿更新时间间隔
            bool reachedNextTime=nextAmbientUpdateTime<state.timeOfDay;//当前时间是不是已经超过了“下一次该更新的时间”
            bool crossedMidnight = nextAmbientUpdateTime > state.timeOfDay + updateInterval + 0.01f;//专门处理 跨午夜 的
            if(!reachedNextTime&&!crossedMidnight)return;
        }
        UpdateAmbientByMode(intensity);//按当前 Ambient Mode 更新环境光颜色
        nextAmbientUpdateTime = state.timeOfDay + Mathf.Max(0.01f,profile.ambient.ambientUpdateInterval);//这次更新完成后，算出下一次什么时候更新。
    }
    private void UpdateAmbientByMode(float intensity)
    {
        float solarTime=state.solarTime;
        switch(profile.ambient.ambientMode)
        {
            case AmbientMode.Flat:
                // Flat只使用天空颜色作为整个场景的单一环境光
                RenderSettings.ambientSkyColor=profile.ambient.ambientSkyColorGradient.Evaluate(solarTime)*intensity;
                break;
            case AmbientMode.Trilight:
                // 上方、水平面和下方分别使用三条颜色渐变
                RenderSettings.ambientSkyColor=profile.ambient.ambientSkyColorGradient.Evaluate(solarTime)*intensity;
                RenderSettings.ambientEquatorColor=profile.ambient.ambientEquatorColorGradient.Evaluate(solarTime)*intensity;
                RenderSettings.ambientGroundColor=profile.ambient.ambientGroundColorGradient.Evaluate(solarTime)*intensity;
                break;
            case AmbientMode.Skybox:
                // 重新从当前天空盒生成环境光和反射环境
                DynamicGI.UpdateEnvironment();
                break;
        }
    }
    
    //拿当前的 solarTime，去 Profile 里采样这一时刻应该有的天空参数，然后把结果传给 Sky Shader。
    private void UpdateSkyMaterial(bool forceUpdate)//forceUpdate 决定这次是否必须更新 //true：立即更新，不考虑间隔帧。//false：服从 skyUpdateIntervalFrames。
    {
        Material material = runtimeSkyMaterial != null ? runtimeSkyMaterial : skyMaterial;
        if(profile == null || material == null) return;
        
        // 闪烁噪声独立旋转，并且不受游戏时钟暂停影响
        if(profile.stars.enableTwinkling)
            starsTwinklingAngle = Mathf.Repeat(starsTwinklingAngle+profile.stars.starsTwinklingSpeed*Time.deltaTime,360f);
        
        if(!forceUpdate && profile.update.enableSkyIntervalUpdate)//隔帧更新
        {
            skyUpdateFrameCounter++;
            int updateInterval=Mathf.Max(1,profile.update.skyUpdateIntervalFrames);//保证间隔至少为1，防止出现0帧间隔。
            if(skyUpdateFrameCounter<updateInterval)return;
            skyUpdateFrameCounter=0;
        }
        else if(!profile.update.enableSkyIntervalUpdate)//如果没开启间隔更新,就清空计数器
        {
            skyUpdateFrameCounter=0;//如果压根没开“隔帧更新”，那计数器就没用了，直接清零。
        }
        if(RenderSettings.skybox != material) RenderSettings.skybox = material;
        float solarTime=state.solarTime;//“根据太阳现在有多高，取这一刻对应的值。”

        // 12条天空渐变全部使用solarTime采样
        material.SetColor("_FrontColor0",profile.sky.frontColorGradient0.Evaluate(solarTime));
        material.SetColor("_FrontColor1",profile.sky.frontColorGradient1.Evaluate(solarTime));
        material.SetColor("_FrontColor2",profile.sky.frontColorGradient2.Evaluate(solarTime));
        material.SetColor("_FrontColor3",profile.sky.frontColorGradient3.Evaluate(solarTime));
        material.SetColor("_FrontColor4",profile.sky.frontColorGradient4.Evaluate(solarTime));
        material.SetColor("_FrontColor5",profile.sky.frontColorGradient5.Evaluate(solarTime));
        material.SetColor("_BackColor0",profile.sky.backColorGradient0.Evaluate(solarTime));
        material.SetColor("_BackColor1",profile.sky.backColorGradient1.Evaluate(solarTime));
        material.SetColor("_BackColor2",profile.sky.backColorGradient2.Evaluate(solarTime));
        material.SetColor("_BackColor3",profile.sky.backColorGradient3.Evaluate(solarTime));
        material.SetColor("_BackColor4",profile.sky.backColorGradient4.Evaluate(solarTime));
        material.SetColor("_BackColor5",profile.sky.backColorGradient5.Evaluate(solarTime));
        
        // 六层天空的高度位置
        material.SetFloat("_frontBackDistribution0",profile.sky.distribution0);
        material.SetFloat("_frontBackDistribution1",profile.sky.distribution1);
        material.SetFloat("_frontBackDistribution2",profile.sky.distribution2);
        material.SetFloat("_frontBackDistribution3",profile.sky.distribution3);

        // 天空整体参数
        material.SetFloat("_Intensity",profile.sky.intensity * profile.sky.intensityCurve.Evaluate(solarTime));
        material.SetColor("_SkyColorTint",profile.sky.skyColorTint);
        material.SetFloat("_SkyColorExponent",profile.sky.skyColorExponent);//控制天空颜色的非线性变化。
        
        // Mie强度、太阳颜色和太阳世界方向
        material.SetFloat("_MieScatteringIntensity",profile.sky.mieScatteringIntensityCurve.Evaluate(solarTime)*profile.sky.mieScatteringMultiplier);
        material.SetColor("_SunScatteringColor",profile.celestial.sunScatteringColorGradient.Evaluate(solarTime));
        material.SetColor("_SunDiscColor",profile.celestial.sunDiscColorGradient.Evaluate(solarTime));
        material.SetVector("_SunDir",new Vector4(state.sunDirectionWS.x,state.sunDirectionWS.y,state.sunDirectionWS.z,0f));
        // 太阳贴图、尺寸和强度
        if(profile.celestial.sunTexture!=null)
            material.SetTexture("_SunTex",profile.celestial.sunTexture);
        
        material.SetFloat("_SunScale",profile.celestial.sunScale);
        material.SetFloat("_SunIntensity",profile.celestial.sunDiscIntensityCurve.Evaluate(solarTime));
        
        // 月亮贴图、方向、尺寸、颜色、强度和月相
        float lunarTime=state.lunarTime;
        material.SetFloat("_EnableMoon",profile.celestial.enableMoon?1f:0f);
        if(profile.celestial.moonTexture!=null)material.SetTexture("_MoonTex",profile.celestial.moonTexture);
        material.SetFloat("_MoonScale",profile.celestial.moonScale);
        material.SetColor("_MoonColor",profile.celestial.moonColorGradient.Evaluate(lunarTime));
        material.SetFloat("_MoonIntensity",profile.celestial.moonIntensityCurve.Evaluate(lunarTime));
        material.SetFloat("_MoonPhase",profile.celestial.moonPhase);
        material.SetVector("_MoonDir",new Vector4(state.moonDirectionWS.x,state.moonDirectionWS.y,state.moonDirectionWS.z,0f));

        // 月光晕
        material.SetFloat("_EnableMoonGlow",profile.celestial.enableMoonGlow?1f:0f);
        if(profile.celestial.moonGlowTexture!=null)material.SetTexture("_MoonGlowTex",profile.celestial.moonGlowTexture);
        material.SetColor("_MoonGlowColor",profile.celestial.moonGlowColorGradient.Evaluate(lunarTime));
        material.SetFloat("_MoonGlowIntensity",profile.celestial.moonGlowIntensityCurve.Evaluate(lunarTime));
        
        // 星星和银河都使用solarTime控制昼夜显隐
        material.SetFloat("_EnableStars",profile.stars.enableStars?1f:0f);
        if(profile.stars.starsTexture!=null)material.SetTexture("_StarsTex",profile.stars.starsTexture);
        material.SetFloat("_StarIntensity",profile.stars.starIntensityCurve.Evaluate(solarTime));
        material.SetFloat("_EnableGalaxy",profile.stars.enableGalaxy?1f:0f);
        if(profile.stars.galaxyTexture!=null)material.SetTexture("_GalaxyTex",profile.stars.galaxyTexture);
        material.SetFloat("_GalaxyIntensity",profile.stars.galaxyIntensityCurve.Evaluate(solarTime));

        // Custom模式下Stars节点已经复制Sun旋转，这里把它转换成Cubemap采样矩阵
        material.SetMatrix("_StarsMatrix",stars!=null?stars.worldToLocalMatrix:Matrix4x4.identity);

        // 闪烁只有在开关开启并且存在噪声Cubemap时才生效
        bool canTwinkle=profile.stars.enableTwinkling&&profile.stars.starsTwinklingTexture!=null;
        material.SetFloat("_EnableTwinkling",canTwinkle?1f:0f);
        if(profile.stars.starsTwinklingTexture!=null)material.SetTexture("_StarsTwinklingTex",profile.stars.starsTwinklingTexture);
        Quaternion twinklingRotation=Quaternion.Euler(starsTwinklingAngle,starsTwinklingAngle,starsTwinklingAngle);
        Matrix4x4 twinklingMatrix=Matrix4x4.TRS(Vector3.zero,twinklingRotation,Vector3.one);
        material.SetMatrix("_StarsTwinklingMatrix",twinklingMatrix);
        material.SetFloat("_EnableDithering",profile.stars.enableDithering?1f:0f);
    }
}