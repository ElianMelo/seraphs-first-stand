// Procedural, GPU-instanced projectiles for ProjectileSwarm. One draw call renders every bolt:
// each instance reads its data from _Bolts and expands 6 vertices into a camera-facing quad
// stretched along its flight direction (glowing head + tapered tail).
//   kind 1 = prismatic player orb, 2 = angel shot, 3 = hit flash, 4 = XP mote.
// Blending is premultiplied alpha: kinds that return alpha 0 are purely additive glows, while
// angel shots return coverage in alpha so their dark red body darkens what is behind them.
Shader "Seraph/SwarmBolt"
{
    Properties
    {
        _OrbIntensity ("Orb Intensity", Float) = 3
        _OrbCore ("Orb White Core", Float) = 2
        _HueSpeed ("Hue Speed", Float) = 1.2
        _ShotColor ("Angel Shot Body (dark red)", Color) = (0.22, 0.01, 0.015, 1)
        [HDR] _ShotCore ("Angel Shot Ember Core", Color) = (1.1, 0.06, 0.03, 1)
        _ShotOpacity ("Angel Shot Opacity", Range(0, 1)) = 0.92
        [HDR] _XpColor ("XP Mote Color", Color) = (2.4, 1.55, 0.4, 1)
        _FlashIntensity ("Flash Intensity", Float) = 3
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
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "PrismaticCommon.hlsl"

            struct Bolt
            {
                float3 position;
                float size;
                float3 direction;
                float kind;
                float age;
                float seed;
                float tail;
                float life;
            };
            StructuredBuffer<Bolt> _Bolts;

            CBUFFER_START(UnityPerMaterial)
                float4 _ShotColor, _ShotCore, _XpColor;
                float _ShotOpacity;
                float _OrbIntensity, _OrbCore, _HueSpeed, _FlashIntensity;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 local : TEXCOORD0; // along, across, radius, tail length
                float4 info : TEXCOORD1;  // kind, age / life, seed, age
            };

            static const float2 kCorners[6] =
            {
                float2(0, 0), float2(1, 0), float2(1, 1),
                float2(0, 0), float2(1, 1), float2(0, 1)
            };

            Varyings vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
            {
                Bolt b = _Bolts[iid];
                float2 c = kCorners[vid];
                float3 camRight = UNITY_MATRIX_V[0].xyz;
                float3 camUp = UNITY_MATRIX_V[1].xyz;
                float3 V = normalize(GetCameraPositionWS() - b.position);
                float lifeT = saturate(b.age / max(b.life, 1e-3));

                float s = b.size;
                float tail = 0;
                float3 along, across;
                if (abs(b.kind - 3) < 0.5)
                {
                    // Flash: camera-facing square that swells as it fades.
                    s *= lerp(0.5, 1.4, lifeT);
                    along = camUp;
                    across = camRight;
                }
                else
                {
                    // Direction projected onto the screen plane; the tail foreshortens naturally
                    // when the bolt flies toward or away from the camera.
                    float3 d = b.direction - V * dot(b.direction, V);
                    float len = length(d);
                    along = len > 1e-3 ? d / len : camUp;
                    across = normalize(cross(V, along));
                    tail = b.tail * len;
                }

                float a = lerp(-(s + tail), s, c.y);
                float x = lerp(-s, s, c.x);
                float3 ws = b.position + along * a + across * x;

                Varyings o;
                o.positionCS = TransformWorldToHClip(ws);
                o.local = float4(a, x, s, tail);
                o.info = float4(b.kind, lifeT, b.seed, b.age);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float a = i.local.x, x = i.local.y, s = i.local.z, L = i.local.w;
                float kind = i.info.x, lifeT = i.info.y, seed = i.info.z, age = i.info.w;
                float r = length(float2(a, x)) / s;

                if (abs(kind - 3) < 0.5)
                {
                    float fade = (1 - lifeT) * (1 - lifeT);
                    float ring = exp(-pow((r - lerp(0.25, 0.85, lifeT)) * 9.0, 2.0));
                    float core = exp(-r * r * 10.0) * (1 - lifeT);
                    float3 rainbow = PrismRainbow(r * 1.4 + seed + _Time.y * 2.0);
                    float3 col = (rainbow * ring + core * 1.5) * _FlashIntensity * fade;
                    return half4(col, 0);
                }

                // Distance to the head→tail segment, with the tail tapering toward its end.
                float t = clamp(a, -L, 0);
                float along01 = L > 1e-4 ? -t / L : 0;
                float w = s * lerp(0.55, 0.06, along01);
                float d = length(float2(a - t, x));
                float tailGlow = L > 1e-4 ? exp(-(d * d) / (w * w) * 2.5) * (1 - along01) : 0;
                float halo = exp(-r * r * 4.0);
                float core = exp(-r * r * 20.0);
                float spawnFade = saturate(age * 25.0);
                float endFade = saturate((1 - lifeT) * 8.0);

                float3 col;
                if (kind < 1.5)
                {
                    float3 rainbow = lerp(PrismRainbow(seed + _Time.y * _HueSpeed + along01 * 1.6 + r * 0.8), 1.0, 0.1);
                    col = (rainbow * (halo * 0.8 + tailGlow) + core * _OrbCore) * _OrbIntensity;
                }
                else if (kind > 3.5)
                {
                    float twinkle = 0.75 + 0.25 * sin(age * 18.0 + seed * 40.0);
                    col = _XpColor.rgb * (halo * 0.9 + tailGlow * 0.7) * twinkle + core * float3(1.0, 0.95, 0.8) * 1.5;
                }
                else
                {
                    // Opaque-ish dark red body with a dim ember at the head: reads as a dark
                    // streak against the sky, unlike the bright white player orbs.
                    float body = saturate(halo * 1.4 + tailGlow);
                    float fade = spawnFade * endFade;
                    col = _ShotColor.rgb * body + _ShotCore.rgb * core;
                    return half4(col * fade, body * _ShotOpacity * fade);
                }
                return half4(col * spawnFade * endFade, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
