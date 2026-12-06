#ifndef TERRARIA_LIQUID_WAVE_INCLUDED
#define TERRARIA_LIQUID_WAVE_INCLUDED

TEXTURE2D(_TerrariaWaveField);
SAMPLER(sampler_TerrariaWaveField);
float4 _TerrariaWaveField_TexelSize;
TEXTURE2D(_TerrariaWaveMask);
SAMPLER(sampler_TerrariaWaveMask);
float4 _TerrariaWaveBounds;
float _TerrariaWaveActive;

float2 SampleLiquidWaveGradient(float2 positionWS)
{
    if (_TerrariaWaveActive < 0.5)
        return 0.0;

    float2 uv = (positionWS - _TerrariaWaveBounds.xy) * _TerrariaWaveBounds.zw;
    float2 texel = _TerrariaWaveField_TexelSize.xy;
    if (any(uv <= texel) || any(uv >= 1.0 - texel))
        return 0.0;

    float3 mask = SAMPLE_TEXTURE2D(_TerrariaWaveMask, sampler_TerrariaWaveMask, uv).rgb;
    if (mask.r < 0.5)
        return 0.0;

    float hL = SAMPLE_TEXTURE2D(_TerrariaWaveField, sampler_TerrariaWaveField, uv - float2(texel.x, 0.0)).r;
    float hR = SAMPLE_TEXTURE2D(_TerrariaWaveField, sampler_TerrariaWaveField, uv + float2(texel.x, 0.0)).r;
    float hD = SAMPLE_TEXTURE2D(_TerrariaWaveField, sampler_TerrariaWaveField, uv - float2(0.0, texel.y)).r;
    float hU = SAMPLE_TEXTURE2D(_TerrariaWaveField, sampler_TerrariaWaveField, uv + float2(0.0, texel.y)).r;
    float response = lerp(1.0, 0.55, mask.g) * (1.0 + 0.25 * mask.b);
    return float2(hR - hL, hU - hD) * response;
}

#endif
