using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways]
public class GlobalFogVoid : MonoBehaviour
{
   [SerializeField, Range(0, 1), InspectorName("圆角")]
   private float roundness = 0.5f;//Roundness = 0：方形 Void。Roundness = 1：球形 Void。
   [SerializeField,Range(0,1),InspectorName("边缘柔化")]
   private float falloff = 0.5f;//Falloff 越大，边缘过渡越宽。
   
   public float Roundness => roundness;
   public float Falloff => falloff;

   private void OnEnable()
   {
      GlobalFogVoidManager.Register(this);
   }

   private void OnDisable()
   {
      GlobalFogVoidManager.Unregister(this);
   }

   private void OnValidate()
   {
      roundness = Mathf.Clamp01(roundness);
      falloff = Mathf.Clamp01(falloff);
      GlobalFogVoidManager.NotifyDataChanged();
   }

   private void OnDrawGizmosSelected()
   {
      Gizmos.color = new Color(1f, 0.75f, 0f, 0.8f);
      Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.identity, transform.lossyScale);
      Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
   }
   
}
