// Things round the stage make way for the view: what stands between the camera and the pilot in front of it dissolves.
// The camera goes round pillars, but a pilot thrown back fast can still pull it through one. Its foot always stays,
// because pillars are part of the rules.
// _NEAR_EDGE is on only while the camera is near the edge, because cutting holes costs time on every pixel.
#ifndef MINDSEA_WAY
#define MINDSEA_WAY

void MakeWay(float3 world, float2 pixel)
{
#if defined(_NEAR_EDGE)
    float far = distance(world, GetCameraPositionWS());
    float stays = max(smoothstep(2.8, 4.4, far), 1 - smoothstep(0.35, 0.9, world.y));
    clip(stays - 0.02 - 0.96 * frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715)))));
#endif
}
#endif
