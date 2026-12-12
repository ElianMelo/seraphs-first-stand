// Additive procedural particle/trail shader for the prismatic projectile.
// No textures: the shape is computed from UVs.
//   Shape 0 = soft glow, 1 = four-point sparkle, 2 = ring, 3 = streak (trails/ribbons)
// Streaks get a white-hot centre line with rainbow dispersion toward the edges.
Shader "Seraph/PrismaticParticle"
{
    Properties
    {
        [Enum(Glow,0,Sparkle,1,Ring,2,Streak,3)] _Shape ("Shape", Float) = 0
        [HDR] _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Float) = 2
        _Softness ("Softness", Float) = 2
        _RingRadius ("Ring Radius", Range(0, 1)) = 0.7
        _RingWidth ("Ring Width", Range(0.01, 0.5)) = 0.08
        _RainbowAmount ("Rainbow Amount", Range(0, 1)) = 0
        _RainbowTiling ("Rainbow Tiling", Float) = 1.5
        _HueSpeed ("Hue Scroll Speed", Float) = 1
        _WhiteCore ("White Core", Range(0, 1)) = 0.6
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "PrismaticCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Shape, _Intensity, _Softness, _RingRadius, _RingWidth;
                float _RainbowAmount, _RainbowTiling, _HueSpeed, _WhiteCore;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 c = i.uv * 2.0 - 1.0;
                float r = length(c);
                float mask;
                float centre; // 1 at the hottest part of the shape
                float angleHue = 0.0;

                if (_Shape < 0.5)
                {
                    mask = pow(saturate(1.0 - r), _Softness);
                    centre = pow(saturate(1.0 - r), _Softness * 3.0);
                }
                else if (_Shape < 1.5)
                {
                    float2 a = abs(c);
                    float rays = saturate(0.035 / (a.x + 0.015)) * saturate(1.0 - a.y)
                               + saturate(0.035 / (a.y + 0.015)) * saturate(1.0 - a.x);
                    float glow = pow(saturate(1.0 - r), 3.0);
                    mask = saturate(rays * rays + glow) * saturate(1.0 - r);
                    centre = pow(saturate(1.0 - r * 2.0), 2.0);
                }
                else if (_Shape < 2.5)
                {
                    float d = (r - _RingRadius) / _RingWidth;
                    mask = exp(-d * d) + 0.15 * pow(saturate(1.0 - r), 2.0);
                    centre = exp(-d * d * 4.0);
                    angleHue = atan2(c.y, c.x) / 6.2831853; // rainbow around the ring
                }
                else
                {
                    float across = saturate(1.0 - abs(i.uv.y * 2.0 - 1.0));
                    float along = saturate(1.0 - i.uv.x);
                    mask = pow(across, _Softness) * along;
                    centre = pow(across, 6.0);
                }

                float hue = i.uv.x * _RainbowTiling - _Time.y * _HueSpeed + r * 0.5 + angleHue;
                float3 rainbow = PrismRainbow(hue);
                float3 col = lerp(i.color.rgb, rainbow * max(i.color.rgb, 0.35), _RainbowAmount);
                col = lerp(col, 1.0, saturate(centre * _WhiteCore));

                col *= _Tint.rgb * _Intensity * mask * i.color.a;
                return half4(col, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
