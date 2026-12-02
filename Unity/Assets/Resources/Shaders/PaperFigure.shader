// The paper figures' pieces (PaperPuppet: the sprites, the bent skirt): drawn as the default sprite shader draws them
// (the picture times the renderer's colour, alpha premultiplied, both sides), and casting the sun's shadow of their
// cut-out shape like everything else in the scene (the user, 2026-11-30: "人物也要有影子"): the shadow pass keeps only
// what is opaque enough of each picture. They take no shadow themselves (paper figures, painted as they are).
Shader "BianHe/PaperFigure"
{
    Properties
    {
        [PerRendererData] _MainTex ("Picture", 2D) = "white" {}
        _Cutoff ("Shadow Cutoff", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane"
               "CanUseSpriteAtlas" = "True" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
        CBUFFER_START(UnityPerMaterial)
            half _Cutoff;
        CBUFFER_END
        struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
        struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
        ENDHLSL

        Pass
        {
            Name "Figure"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            V vert(A v)
            {
                V o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * i.color;
                c.rgb *= c.a;
                return c;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection;
            float3 _LightPosition;
            float4 _ShadowBias;   // (x: depth bias, set by URP for the light)
            V vert(A v)
            {
                V o;
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 toLight = normalize(_LightPosition - posWS);
                #else
                    float3 toLight = _LightDirection;
                #endif
                // a card has no normals of its own: only the depth bias, along the light
                posWS += toLight * _ShadowBias.x;
                float4 cs = TransformWorldToHClip(posWS);
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = cs;
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a * i.color.a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }
    }
}
