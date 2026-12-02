// A shaft of sunlight in the kitchen's air (CookingScreen.BuildShaft, the user, 2026-11-30: "灶台哪里的阳光呢"): the
// sides of the beam from the window's opening down to the stove top, drawn as a faint warm glow added to what is
// behind, strongest by the window and fading toward its foot, soft at its edges. u runs across a side, v along the beam.
Shader "BianHe/LightShaft"
{
    Properties
    {
        _Color ("Color (alpha: strength)", Color) = (1, 0.86, 0.62, 0.1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Shaft"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            V vert(A v)
            {
                V o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half side = smoothstep(0.0, 0.3, i.uv.x) * smoothstep(1.0, 0.7, i.uv.x);
                half along = smoothstep(0.0, 0.06, i.uv.y) * (1 - i.uv.y * 0.85);
                half flicker = 0.92 + 0.08 * sin(_Time.y * 0.7 + i.uv.x * 3.0);   // (dust drifting in it)
                half a = _Color.a * side * along * flicker;
                return half4(_Color.rgb * a, 0);
            }
            ENDHLSL
        }
    }
}
