Shader "Enviro3/Standard/WeatherTexture"  
{
	Properties 
	{
		_Coverage ("Coverage", Range(0,1)) = 0.5
		_Tiling ("Tiling", Range(1,100)) = 10
	}
	SubShader 
	{  
		Tags { "RenderType"="Opaque" "WeatherMapWind"="SampleUV" }
		LOD 200
		Pass { 
			CGPROGRAM 
			#pragma vertex vert
			#pragma fragment frag
			#include "UnityCG.cginc"
			#include "../Includes/NoiseInclude.cginc"
 
			#pragma target 3.0
			#pragma exclude_renderers gles 

			sampler2D _MainTex;

		    struct VertexInput 
		    {
  				half4 vertex : POSITION;
 				float2 uv : TEXCOORD0;	
        	};

            struct VertexOutput 
			{
           		float4 position : SV_POSITION;
 				float2 uv : TEXCOORD0;
            }; 

 			float4x4 world_view_proj;
 
 			float _CoverageLayer1;  
 			float _CloudsTypeLayer1;
 			float _WorleyFreq1Layer1; 
 			float _WorleyFreq2Layer1; 
 			float _DilateCoverageLayer1; 
 			float _DilateTypeLayer1;
 			float _CloudsTypeModifierLayer1; 
 			float4 _LocationOffset;
 			float3 _WindDirectionLayer1;
			          
            VertexOutput vert (appdata_img v) 
			{
 			 	VertexOutput o;
 				o.position = UnityObjectToClipPos(v.vertex);				
 				o.uv = v.texcoord + _WindDirectionLayer1.xy + _LocationOffset.xy; // 线性平移迁至顶点，消除片元双次重复加
 				return o; 
            }       
		
 			float4 frag(VertexOutput input) : SV_Target
 			{  
				float2 uv = input.uv - floor(input.uv); // 提前归一化一次，供两层 Worley 复用
		 
				int freq1 = _WorleyFreq1Layer1;
				int freq2 = _WorleyFreq2Layer1;

				//Worley Noise
				float worley1Layer1 = WorleyFBM2D(uv, freq1, 1.4);
				float worley2Layer1 = WorleyFBM2D(uv, freq2, 2.2);
 
				float dilateCoverageLayer1 = lerp(worley1Layer1,worley2Layer1,_DilateCoverageLayer1); 

				//Coverage Layer
				float coverageLayer1 = saturate(dilateCoverageLayer1 + ((1-dilateCoverageLayer1) * _CoverageLayer1));			
				// 解除旧版上限锁死 0.585 的限制：让大多数区域维持低空积云，强对流核拉高到 0.9~1.0 拔起高耸积雨云塔
				float rawType = lerp(worley1Layer1,worley2Layer1,_DilateTypeLayer1);
				float towerType = saturate(smoothstep(0.18,0.88,rawType));
				float typeLayer1 = saturate(pow(towerType,1.35) * _CloudsTypeModifierLayer1);
				

				float topClouds = saturate(pow((worley2Layer1) * worley1Layer1,1.5) + pow(worley1Layer1,_CoverageLayer1 * 2)); 


				// A 通道存不受 _CoverageLayer1 影响的纯 Worley 宏形态噪声，供超级风暴采样，彻底解耦普通云覆盖率
				return float4(coverageLayer1,typeLayer1,topClouds,saturate(dilateCoverageLayer1));
			}
		ENDCG
		}
	}
	FallBack "Diffuse"
}
