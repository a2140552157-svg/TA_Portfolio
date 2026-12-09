using System;
using UnityEngine;
[Serializable]
public class DayNightState
{
    [Header("当前时间")]
    [Range(0f,24f)] public float timeOfDay;
    [Range(0f,1f)] public float time01;
    [Min(0)] public int hour;
    [Min(0)] public int minute;
    [Min(0)] public int second;
    [Min(1)] public int currentDay=1;
    [Header("天体角度")]
    [Range(0f,360f)] public float sunAngle;
    [Range(0f,360f)] public float moonAngle;
    [Header("天体世界方向")]
    public Vector3 sunDirectionWS=Vector3.up;//他们保存的是世界空间中的天体方向 //当前采样点指向太阳的方向
    public Vector3 moonDirectionWS=Vector3.down;//当前采样点指向月亮的方向
    [Header("天体高度时间")]
    [Range(0f,1f)] public float solarTime;
    [Range(0f,1f)] public float lunarTime;
    [Header("昼夜状态")]
    public bool isNight;
}