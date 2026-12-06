#ifndef TERRARIA_LIQUID_ATLAS_INCLUDED
#define TERRARIA_LIQUID_ATLAS_INCLUDED

float4 _TerrariaLiquidFrames;

float2 AnimateLiquidAtlasUV(float2 uv, float texelWidth)
{
    // Negative V selects the slow clock. The last 80 rows are reserved for the static surface.
    float frame = uv.y < 0.0 ? _TerrariaLiquidFrames.y : _TerrariaLiquidFrames.x;
    uv.y = abs(uv.y);
    if (uv.y > 80.0 / 1360.0)
        uv.y -= frame * (80.0 / 1360.0);
    // Clamp individual samples so a crop overlapping the strip's edge keeps its original origin.
    uv.x = clamp(uv.x, 0.5 * texelWidth, 47.5 * texelWidth);
    return uv;
}

#endif
