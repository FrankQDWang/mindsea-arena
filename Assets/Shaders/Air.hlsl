// The sky photograph and the haze made from it, shared by everything that has to agree about the air.
// The picture is turned so that its sun always stands where the scene's sun light comes from.
#ifndef MINDSEA_AIR
#define MINDSEA_AIR

TEXTURE2D(_Sky); SAMPLER(sampler_Sky);

static const float SunU = 0.5977;       // where the sun is in the photograph

float2 SkyUv(float3 dir, float3 sun)
{
    float turn = atan2(dir.x, dir.z) - atan2(sun.x, sun.z);
    return float2(frac(turn / TWO_PI + SunU), asin(clamp(dir.y, -1, 1)) / PI + 0.5);
}

// Darker, greyer and warmer than the photograph: late light through old dust.
half3 Grade(half3 c)
{
    c = min(c, 40);
    half grey = dot(c, half3(0.30, 0.59, 0.11));
    c = lerp(grey.xxx, c, 0.62) * half3(1.0, 0.985, 0.94);
    half bright = max(grey, 1e-3);
    c *= 0.27 * pow(bright / 1.3, 0.6);
    return c / (1 + 0.85 * max(c.r, max(c.g, c.b)));        // the sun's surroundings stay below white, so marks and writing can be read there
}

half3 SkyColor(float3 dir, float3 sun, float lod)
{
    return Grade(SAMPLE_TEXTURE2D_LOD(_Sky, sampler_Sky, SkyUv(dir, sun), lod).rgb);
}

// What far things fade into: the sky behind them, without its clouds.
half3 HazeColor(float3 dir, float3 sun)
{
    dir = normalize(float3(dir.x, clamp(dir.y, 0.02, 0.35), dir.z));
    half3 c = SkyColor(dir, sun, 7);
    half toward = saturate(dot(dir, sun));
    return c * (0.70 + 0.12 * toward * toward * toward);
}

#endif
