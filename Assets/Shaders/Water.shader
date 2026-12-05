Shader "NinjaWorld/Water"
{
    Properties
    {
        _ShallowColor ("Shallow", Color) = (0.08, 0.28, 0.3, 0.8)
        _DeepColor ("Deep", Color) = (0.02, 0.12, 0.18, 0.95)
        _WaveScale ("Wave Scale", Float) = 0.35
        _WaveSpeed ("Wave Speed", Float) = 0.6
        _Gloss ("Gloss", Float) = 400
        _LakeBedMap ("Baked bed depth and foam breakup", 2D) = "white" {}
        _DepthBounds ("Terrain origin and size", Vector) = (-250,-250,500,500)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_LakeBedMap); SAMPLER(sampler_LakeBedMap);
            CBUFFER_START(UnityPerMaterial)
            half4 _ShallowColor, _DeepColor;
            float4 _DepthBounds;
            float _WaveScale, _WaveSpeed, _Gloss;
            CBUFFER_END
            struct A { float4 pos : POSITION; };
            struct V { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; float fog : TEXCOORD1; };
            V vert(A i)
            {
                V o; float3 w = TransformObjectToWorld(i.pos.xyz);
                float t = _Time.y * _WaveSpeed;
                w.y += (sin(w.x * 0.35 + t) + cos(w.z * 0.27 + t * 1.3)) * 0.04;
                o.wpos = w; o.pos = TransformWorldToHClip(w); o.fog = ComputeFogFactor(o.pos.z); return o;
            }
            float2 grad(float2 p, float t)
            {
                float2 g = 0;
                g += float2(cos(p.x * 1.1 + t), 0) * 0.5;
                g += float2(0, cos(p.y * 1.3 - t * 1.2)) * 0.5;
                g += float2(cos((p.x + p.y) * 2.3 + t * 1.7), cos((p.x + p.y) * 2.3 + t * 1.7)) * 0.25;
                g += float2(cos((p.x - p.y) * 4.1 - t * 2.1), -cos((p.x - p.y) * 4.1 - t * 2.1)) * 0.12;
                g += float2(cos(p.x * 7.7 + p.y * 3.1 + t * 2.9), cos(p.y * 8.3 - p.x * 2.7 + t * 3.1)) * 0.06;
                return g;
            }
            half4 frag(V i) : SV_Target
            {
                float t = _Time.y * _WaveSpeed;
                float2 uv = (i.wpos.xz - _DepthBounds.xy) / _DepthBounds.zw;
                half2 bed = SAMPLE_TEXTURE2D(_LakeBedMap, sampler_LakeBedMap, uv).rg;
                half depth = bed.r * 8.0 - 2.0;
                clip(depth + 0.045);
                half deep = smoothstep(0.12, 2.5, depth);
                float2 g = grad(i.wpos.xz * 0.6, t) * _WaveScale;
                float3 n = normalize(float3(-g.x, 1, -g.y));
                float3 v = normalize(GetCameraPositionWS() - i.wpos);
                Light L = GetMainLight();
                float fres = pow(1 - saturate(dot(n, v)), 4);
                float3 r = reflect(-v, n);
                half3 refl = GlossyEnvironmentReflection(r, 0.05, 1);
                half3 col = lerp(_ShallowColor.rgb, _DeepColor.rgb, deep);
                col = col * (L.color * saturate(L.direction.y) * 0.6 + SampleSH(n) * 0.6);
                col = lerp(col, refl * 0.85, saturate(0.10 + fres * 0.73));
                float3 h = normalize(L.direction + v);
                col += L.color * pow(saturate(dot(n, h)), _Gloss) * 1.4;
                half foamBand = smoothstep(0.015, 0.12, depth) * (1 - smoothstep(0.12, 0.50, depth));
                half wash = sin(dot(i.wpos.xz, float2(1.2, 1.6)) + t * 3.0) * 0.14;
                half foam = foamBand * smoothstep(0.47, 0.73, bed.g + wash) * 0.62;
                col = lerp(col, half3(0.74, 0.81, 0.77), foam);
                col = MixFog(col, i.fog);
                half opacity = lerp(0.24, _DeepColor.a, deep);
                return half4(col, saturate(opacity + 0.52 * fres + foam * 0.46));
            }
            ENDHLSL
        }
    }
}
