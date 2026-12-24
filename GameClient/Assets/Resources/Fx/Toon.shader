// Çizgi film gölgelendiricisi: kademeli ışık, renkli gölge, kenar parlaması ve kalın koyu dış çizgi.
// Dış çizgi, mesh'in tanjantında duran yumuşatılmış normal boyunca şişirilen arka yüzlerdir (ToonMesh.Smooth yazar; iskeletle birlikte döner).
Shader "GameStudio/Toon"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Color", Color) = (1,1,1,1)
        [HDR] _EmissionColor ("Emission", Color) = (0,0,0,1)
        _Smoothness ("Gloss", Range(0,1)) = 0.12
        _InkWidth ("Outline width (world)", Float) = 0.012
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _EmissionColor;
            half _Smoothness;
            float _InkWidth;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Toon"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            struct A { float4 v : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; half3 n : TEXCOORD2; half fog : TEXCOORD3; };

            V vert (A i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                o.ws = TransformObjectToWorld(i.v.xyz);
                o.positionCS = TransformWorldToHClip(o.ws);
                o.n = TransformObjectToWorldNormal(i.n);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half Band (half x) { return smoothstep(0.02h, 0.07h, x) * 0.72h + smoothstep(0.55h, 0.6h, x) * 0.28h; }

            half4 frag (V i) : SV_Target
            {
                half3 n = normalize(i.n);
                half3 view = half3(GetWorldSpaceNormalizeViewDir(i.ws));
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                half3 c = tex.rgb;
                half grey = dot(c, half3(0.3h, 0.59h, 0.11h));
                c = max(0.0h, lerp(grey.xxx, c, 1.18h)); // canlı renk
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.ws));
                half lit = Band(dot(n, sun.direction)) * smoothstep(0.35h, 0.65h, sun.shadowAttenuation) * sun.distanceAttenuation;
                half3 light = SampleSH(n) * half3(0.95h, 0.92h, 1.08h) + sun.color * lit;
                half3 gloss = sun.color * lit;
                #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.ws;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint count = GetAdditionalLightsCount();
                #if USE_CLUSTER_LIGHT_LOOP
                for (uint d = 0; d < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); d++)
                {
                    Light l = GetAdditionalLight(d, i.ws);
                    light += l.color * Band(dot(n, l.direction));
                }
                #endif
                LIGHT_LOOP_BEGIN(count)
                    Light l = GetAdditionalLight(lightIndex, i.ws);
                    light += l.color * l.distanceAttenuation * Band(dot(n, l.direction));
                LIGHT_LOOP_END
                #endif
                half3 o = c * light;
                half spec = pow(saturate(dot(n, normalize(sun.direction + view))), 48.0h);
                o += gloss * smoothstep(0.45h, 0.55h, spec) * _Smoothness * 0.55h;           // tek parça sert parlama
                half rim = smoothstep(0.62h, 0.72h, 1.0h - saturate(dot(n, view)));
                o += c * light * rim * 0.4h;                                                 // aydınlık kenar
                o += _EmissionColor.rgb;
                return half4(MixFog(o, i.fog), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Ink"
            Tags { "LightMode"="Ink"  }
            Cull Front
            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            struct A { float4 v : POSITION; float3 n : NORMAL; float4 t : TANGENT; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; half fog : TEXCOORD0; };
            V vert (A i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                float3 dir = dot(i.t.xyz, i.t.xyz) > 0.01 ? i.t.xyz : i.n;
                float3 ws = TransformObjectToWorld(i.v.xyz);
                float3 n = SafeNormalize(TransformObjectToWorldNormal(dir));
                o.positionCS = TransformWorldToHClip(ws);
                float2 c = mul((float3x3)UNITY_MATRIX_VP, n).xy;
                c *= rcp(max(1e-5, length(c * _ScreenParams.xy)));                            // ekranda 1 piksel
                float px = abs(UNITY_MATRIX_P._m11) * _ScreenParams.y * 0.5 * _InkWidth / o.positionCS.w; // dünya kalınlığı kaç piksel
                o.positionCS.xy += c * 2.0 * clamp(px, 0.9, 5.0) * o.positionCS.w;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag (V i) : SV_Target { return half4(MixFog(half3(0.045h, 0.02h, 0.075h), i.fog), 1.0h); }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct A { float4 v : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert (A i) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 p = TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(i.v.xyz), TransformObjectToWorldNormal(i.n), _LightDirection));
                return ApplyShadowClamping(p);
            }
            half4 frag () : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct A { float4 v : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert (A i) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(i); return TransformObjectToHClip(i.v.xyz); }
            half4 frag () : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct A { float4 v : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; half3 n : TEXCOORD0; };
            V vert (A i) { V o; UNITY_SETUP_INSTANCE_ID(i); o.positionCS = TransformObjectToHClip(i.v.xyz); o.n = TransformObjectToWorldNormal(i.n); return o; }
            half4 frag (V i) : SV_Target { return half4(NormalizeNormalPerPixel(i.n), 0.0h); }
            ENDHLSL
        }
    }
}
