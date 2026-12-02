// The ground round the shop (GroundShadow.cs, the user, 2026-11-30: "你给地面上加上一大块阴影，符合整个建筑物的的那种"):
// nothing of it is drawn but the shadows the shop casts on it. Where the sun is hidden it multiplies what is behind (the
// paper the hall camera clears to) by the same cool shade the watercolor floors take in a cast shadow, with the same
// clean edge; where the sun reaches it multiplies by one, leaving the paper as it is.
Shader "BianHe/GroundShadow"
{
    Properties
    {
        _ShadowColor ("Shadow (multiplies the paper)", Color) = (0.42, 0.40, 0.54, 1)
        _Strength ("Strength", Range(0, 1)) = 0.8
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-100" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "GroundShadow"
            Tags { "LightMode" = "UniversalForward" }
            Blend DstColor Zero
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _ShadowColor;
                half _Strength;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };
            V vert(A v)
            {
                V o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half cast = saturate((1 - light.shadowAttenuation) / max(GetMainLightShadowParams().x, 1e-3));
                cast = smoothstep(0.35, 0.6, cast);
                return half4(lerp(half3(1, 1, 1), _ShadowColor.rgb, cast * _Strength), 1);
            }
            ENDHLSL
        }
    }
}
