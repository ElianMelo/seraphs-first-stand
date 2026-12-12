#ifndef PRISMATIC_COMMON_INCLUDED
#define PRISMATIC_COMMON_INCLUDED

// Smooth spectral rainbow (cosine palette), t wraps every 1.0.
float3 PrismRainbow(float t)
{
    return saturate(0.5 + 0.5 * cos(6.2831853 * (t + float3(0.0, 0.33, 0.67))));
}

float PrismHash(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float PrismNoise(float3 x)
{
    float3 i = floor(x);
    float3 f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(lerp(PrismHash(i + float3(0, 0, 0)), PrismHash(i + float3(1, 0, 0)), f.x),
                     lerp(PrismHash(i + float3(0, 1, 0)), PrismHash(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(PrismHash(i + float3(0, 0, 1)), PrismHash(i + float3(1, 0, 1)), f.x),
                     lerp(PrismHash(i + float3(0, 1, 1)), PrismHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

float PrismFbm(float3 p)
{
    float v = 0.0;
    float a = 0.5;
    [unroll] for (int k = 0; k < 3; k++)
    {
        v += a * PrismNoise(p);
        p = p * 2.03 + 11.7;
        a *= 0.5;
    }
    return v;
}

#endif
