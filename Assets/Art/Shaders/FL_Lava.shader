// Floor Is Lava — flowing lava for the lava sea and lavafalls (own work).
// Unlit (lava is its own light source): two scrolling noise layers -> crust/glow ramp, gentle vertex waves,
// bright "hot" veins. Mobile-cheap: 2 texture samples, no lighting, no transparency.
Shader "FloorIsLava/Lava"
{
    Properties
    {
        _NoiseTex ("Noise (R big, G fine)", 2D) = "gray" {}
        _Crust ("Crust colour", Color) = (0.35, 0.05, 0.03, 1)
        _Hot ("Hot colour", Color) = (1.0, 0.35, 0.05, 1)
        _Core ("Core colour", Color) = (1.0, 0.85, 0.3, 1)
        _Tiling ("Tiling", Float) = 0.06
        _Flow ("Flow (xy layer 1, zw layer 2)", Vector) = (0.02, 0.01, -0.015, 0.025)
        _Brightness ("Brightness", Float) = 1.4
        _WaveHeight ("Wave height", Float) = 0.12
        _UseUV ("Use mesh UV (lavafalls)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "Lava"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _NoiseTex_ST; half4 _Crust, _Hot, _Core; float _Tiling; float4 _Flow; half _Brightness; float _WaveHeight; float _UseUV;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };

            Varyings vert (Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float t = _Time.y;
                ws.y += (sin(ws.x * 0.35 + t * 1.1) + sin(ws.z * 0.27 - t * 0.8)) * _WaveHeight * (1 - _UseUV);
                o.positionCS = TransformWorldToHClip(ws);
                o.uv = lerp(ws.xz * _Tiling, v.uv * float2(1, 3), _UseUV);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float t = _Time.y;
                float2 flow2 = _UseUV > 0.5 ? float2(0, 0.6) : _Flow.zw;   // lavafalls pour downward
                half a = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, i.uv + _Flow.xy * t).r;
                half b = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, i.uv * 2.3 + flow2 * t).g;
                half n = saturate(a * 0.65 + b * 0.55 - 0.1);
                // crust where noise is low, glowing where high, white-hot veins on the ridges
                half3 c = lerp(_Crust.rgb, _Hot.rgb, smoothstep(0.25, 0.6, n));
                c = lerp(c, _Core.rgb, smoothstep(0.62, 0.85, n));
                half pulse = 0.9 + 0.1 * sin(t * 2.0 + a * 6.0);
                c *= _Brightness * pulse;
                c = MixFog(c, i.fog);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
