// Iridescent "oil-slick" orb: white-hot centre, thin-film rainbow rim and
// domain-warped swirling colour bands. URP, unlit, premultiplied alpha.
Shader "Seraph/PrismaticCore"
{
    Properties
    {
        [HDR] _CoreColor ("Core Color", Color) = (1, 1, 1, 1)
        _CoreIntensity ("Core Intensity", Float) = 4
        _CorePower ("Core Tightness", Float) = 2.5
        _RimIntensity ("Rim Intensity", Float) = 5
        _RimPower ("Rim Power", Float) = 1.8
        _FilmBands ("Iridescence Bands", Float) = 2.2
        _Pastel ("Pastel (blend to white)", Range(0, 1)) = 0.2
        _SwirlScale ("Swirl Scale", Float) = 2.5
        _SwirlSpeed ("Swirl Speed", Float) = 1.6
        _SwirlStrength ("Swirl Strength", Float) = 1.4
        _HueSpeed ("Hue Cycle Speed", Float) = 0.5
        _Alpha ("Alpha", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "PrismaticCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CoreColor;
                float _CoreIntensity, _CorePower, _RimIntensity, _RimPower, _FilmBands, _Pastel;
                float _SwirlScale, _SwirlSpeed, _SwirlStrength, _HueSpeed, _Alpha;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionOS = v.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 N = normalize(i.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(i.positionWS));
                float ndv = saturate(dot(N, V));
                float fres = pow(1.0 - ndv, _RimPower);

                // Domain-warped noise gives liquid, swirling colour bands.
                float t = _Time.y * _SwirlSpeed;
                float3 p = i.positionOS * _SwirlScale;
                float warp = PrismFbm(p * 0.8 + float3(0, -t, t * 0.5));
                float n = PrismFbm(p + float3(t * 0.3, t, 0) + warp * 2.0);

                // Thin-film style hue: depends on view angle + swirl + time.
                float film = fres * _FilmBands + n * _SwirlStrength + _Time.y * _HueSpeed;
                float3 rainbow = lerp(PrismRainbow(film), 1.0, _Pastel);

                float core = pow(ndv, _CorePower);
                float bands = saturate(fres * 1.2 + n * 0.35);
                float3 col = _CoreColor.rgb * _CoreIntensity * core
                           + rainbow * _RimIntensity * bands;

                float a = saturate(core + fres + 0.25) * _Alpha;
                return half4(col * _Alpha, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
