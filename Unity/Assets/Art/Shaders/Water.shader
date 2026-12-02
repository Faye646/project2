// Clear water (the market street's canal; the user, 2026-11-30: "水你能不能做到清澈透明的真实感？现在太像个实体了，要那种波光
// 粼粼的透明的水"). Drawn after the opaque world, from the camera's opaque copy and depth (the camera must ask for both:
// MarketStreet's does): the bed seen through the water, bent a little by its ripples, its light taken by the water with
// depth (red first, so the deep middle goes blue-green and the shallows by the walls stay clear), the bright net of
// caustics swimming over it; on the surface a faint sky sheen toward the horizon, glints that twinkle in drifting patches
// (波光粼粼), a soft white line where the water meets stone, the hull or the steps; all of it in the sun's shadow (under the
// bridge) quieter. Nothing is written to depth.
Shader "BianHe/Water"
{
    Properties
    {
        _Absorb ("Absorption per metre (r, g, b)", Vector) = (0.42, 0.12, 0.09, 0)
        _Scatter ("Scattered Colour (deep)", Color) = (0.22, 0.5, 0.55, 1)
        _SkyColor ("Sky Sheen", Color) = (0.86, 0.94, 0.98, 1)
        _Sheen ("Sky Sheen Strength", Range(0, 1)) = 0.16
        _Refraction ("Refraction (screen share)", Range(0, 0.03)) = 0.006
        _Caustics ("Caustics", Range(0, 2)) = 1.0
        _CausticScale ("Caustic Cells per Metre", Float) = 1.25
        _Shimmer ("Surface Shimmer", Range(0, 1)) = 0.18
        _Glints ("Glints", Range(0, 4)) = 2.2
        _GlintScale ("Glint Cells per Metre", Float) = 2.4
        _Foam ("Edge Foam", Range(0, 1)) = 0.55
        _FoamWidth ("Edge Foam Width (m)", Float) = 0.09
        _Speed ("Speed", Float) = 1.0
        [NoScaleOffset] _NoiseTex ("Paper Grain", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-50" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            Blend Off
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Absorb;
                half4 _Scatter;
                half4 _SkyColor;
                half _Sheen;
                float _Refraction;
                half _Caustics;
                float _CausticScale;
                half _Shimmer;
                half _Glints;
                float _GlintScale;
                half _Foam;
                float _FoamWidth;
                float _Speed;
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

            float2 Hash2(float2 p)
            {
                p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
                return frac(sin(p) * 43758.5453);
            }

            float Hash1(float2 p) { return frac(sin(dot(p, float2(41.3, 289.1))) * 43758.5453); }

            // the distance to the nearest edge between moving cells: 0 on the edges (a caustic's bright net)
            float CellEdge(float2 p, float t)
            {
                float2 g = floor(p), f = frac(p);
                float d1 = 8, d2 = 8;
                for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    float2 o = float2(i, j);
                    float2 h = Hash2(g + o);
                    float2 pt = o + 0.5 + 0.38 * sin(t * (0.6 + 0.5 * h) + 6.2831 * h);
                    float d = length(pt - f);
                    if (d < d1) { d2 = d1; d1 = d; }
                    else if (d < d2) d2 = d;
                }
                return d2 - d1;
            }

            float Caustic(float2 xz, float t)
            {
                float2 w = xz * _CausticScale;
                w += 0.45 * float2(sin(w.y * 0.9 + t * 0.7), cos(w.x * 0.8 - t * 0.6));   // (the net wavers: curved, not cells)
                w += 0.2 * float2(sin(w.y * 2.3 - t * 0.9), cos(w.x * 2.1 + t * 0.8));
                float a = CellEdge(w, t);
                float b = CellEdge(w * 1.37 + 3.1, t * 1.2);
                float net = (1 - smoothstep(0.0, 0.17, a)) * 0.7 + (1 - smoothstep(0.0, 0.14, b)) * 0.5;
                net += (1 - smoothstep(0.0, 0.45, min(a, b))) * 0.18;   // (a soft glow round the lines)
                return net;
            }

            // the ripples' slope at a point (for bending the view of the bed)
            float2 Ripple(float2 xz, float t)
            {
                float2 s = float2(0, 0);
                s += float2(cos(xz.x * 2.1 + xz.y * 0.7 + t * 1.3), sin(xz.y * 2.4 - xz.x * 0.5 + t * 1.1));
                s += 0.6 * float2(cos(xz.x * 4.3 - xz.y * 2.9 - t * 1.9), sin(xz.y * 3.7 + xz.x * 2.2 + t * 1.6));
                s += 0.35 * float2(cos(xz.x * 7.9 + xz.y * 5.1 + t * 2.7), sin(xz.y * 8.3 - xz.x * 4.4 - t * 2.4));
                return s / 1.95;
            }

            // twinkling glints: one point a cell, most cells dark, the lit ones flaring and fading; seen as short level
            // streaks (on the screen: wider than tall), in patches that drift
            float Glints(float2 xz, float t, float2 across, float2 along)
            {
                float2 p = xz * _GlintScale;
                float2 g = floor(p), f = frac(p);
                float sum = 0;
                for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    float2 o = float2(i, j);
                    float2 h = Hash2(g + o);
                    float k = Hash1(g + o + 17.0);
                    if (k < 0.38) continue;
                    float2 pt = o + 0.15 + 0.7 * h;
                    float2 d = (f - pt) / _GlintScale;                       // metres
                    float a = dot(d, across), b = dot(d, along);             // across the screen, up the screen (foreshortened)
                    float r = length(float2(a / 0.12, b / 0.032));           // (a streak ~25 cm long, flat on the water)
                    float tw = pow(saturate(sin(t * (1.4 + 2.4 * k) + 6.2831 * h.x)), 6);
                    sum += ((1 - smoothstep(0.2, 1.0, r)) + (1 - smoothstep(0.0, 2.6, r)) * 0.16) * tw;
                }
                float patch = smoothstep(0.35, 0.75, 0.5 + 0.5 * sin(xz.x * 0.45 + t * 0.21) * sin(xz.y * 0.37 - t * 0.17 + 1.3));
                return sum * (0.35 + 0.65 * patch);
            }

            float EyeDepth(float raw)
            {
                if (unity_OrthoParams.w > 0.5)
                {
                    #if UNITY_REVERSED_Z
                        raw = 1.0 - raw;
                    #endif
                    return lerp(_ProjectionParams.y, _ProjectionParams.z, raw);
                }
                return LinearEyeDepth(raw, _ZBufferParams);
            }

            half4 frag(V i) : SV_Target
            {
                float t = _Time.y * _Speed;
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float3 fwd = -UNITY_MATRIX_V[2].xyz;                                      // the camera's look, in the world
                bool ortho = unity_OrthoParams.w > 0.5;
                float3 dir = ortho ? fwd : normalize(i.positionWS - _WorldSpaceCameraPos);
                float surf = -TransformWorldToView(i.positionWS).z;

                // the bed straight through, and how deep the water stands over it
                float thick = max(0, EyeDepth(SampleSceneDepth(uv)) - surf);
                float along = thick / max(1e-3, dot(dir, fwd));
                float3 bed = i.positionWS + dir * along;
                float depthV = max(0, i.positionWS.y - bed.y);

                // the bed bent by the ripples (less where it is shallow); not where that would show something over the water
                float2 slope = Ripple(i.positionWS.xz, t);
                float2 uvR = uv + slope * _Refraction * saturate(depthV / 0.35);
                float thickR = EyeDepth(SampleSceneDepth(uvR)) - surf;
                if (thickR <= 0.01) { uvR = uv; thickR = thick; }
                float alongR = max(0, thickR) / max(1e-3, dot(dir, fwd));
                float3 bedR = i.positionWS + dir * alongR;
                float depthR = max(0, i.positionWS.y - bedR.y);
                float path = depthR + alongR;                                                // down to the bed and back up again, about

                // the light: the sun's on the surface, its shadow (the bridge's, the walls')
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half lit = lerp(0.35, 1.0, sun.shadowAttenuation);
                Light bedSun = GetMainLight(TransformWorldToShadowCoord(bedR));
                half bedLit = bedSun.shadowAttenuation;

                // the bed through the water: its light taken with the path (red first), the water's own colour filling in
                half3 col = SampleSceneColor(uvR).rgb;
                half3 caustic = Caustic(bedR.xz, t) * _Caustics * bedLit * exp(-depthR * 0.6) * half3(1.0, 0.98, 0.9);
                col += caustic * (0.4 + 0.6 * col);
                float3 keep = exp(-_Absorb.xyz * path * 0.5);
                col = col * keep + _Scatter.rgb * (1 - keep) * lerp(0.75, 1.0, lit);

                // the sky's sheen, more toward the horizon (as the view grazes the surface) and where ripples face away
                half graze = pow(1 - saturate(-dir.y), 2.0);
                half sheen = _Sheen * (0.55 + 0.45 * graze) * (0.8 + 0.4 * saturate(0.5 + 0.5 * slope.y));
                col = lerp(col, _SkyColor.rgb * lerp(0.8, 1.05, lit), sheen);

                // the surface's own shimmer: a looser, fainter net of light drifting over it
                half shimmer = Caustic(i.positionWS.xz * 0.55 + float2(t * 0.05, -t * 0.03), t * 0.8) * _Shimmer * lit;
                col = lerp(col, half3(0.97, 0.99, 1.0), saturate(shimmer));

                // glints, twinkling, in the sun only
                float3 right = UNITY_MATRIX_V[0].xyz;
                float2 across = normalize(right.xz);
                float2 up = float2(-across.y, across.x);
                half gl = Glints(i.positionWS.xz, t, across, up) * _Glints * sun.shadowAttenuation;
                col += gl * half3(1.0, 0.98, 0.92);

                // the white line where the water meets stone, the hull or the steps, wavering
                float edge = 1 - smoothstep(0.0, _FoamWidth * (0.85 + 0.3 * sin(i.positionWS.x * 7 + i.positionWS.z * 5 + t * 1.7)), depthV);
                col = lerp(col, half3(0.97, 0.98, 0.96), edge * _Foam * lerp(0.6, 1.0, lit));

                // paper grain, fixed to the screen, as the painted world has
                float2 grainUV = i.positionCS.xy / 256.0;
                half grain = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, grainUV).b;
                col *= 0.97 + 0.05 * grain;
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
