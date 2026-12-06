Shader "Hidden/TerrariaWaterWaveSim"
{
    Properties
    {
        _MainTex ("Wave State (R=Curr, G=Prev)", 2D) = "black" {}
        _LiquidMask ("Liquid Mask (R=wet, G=viscosity, B=wave strength)", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Name "WaveStep"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _MainTex_TexelSize;

            TEXTURE2D(_LiquidMask);
            SAMPLER(sampler_LiquidMask);

            float2 _ScrollUV;
            float _ScrollOnly;
            float4 _WaveBounds; // xy = world origin, zw = world width, height
            float _WaveSpeed;
            float _WaveDamping;
            int _ImpulseCount;
            float4 _Impulses[16]; // xy = world pos, z = radius, w = strength

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            bool InWaveGrid(float2 uv)
            {
                return all(uv >= 0.0) && all(uv <= 1.0);
            }

            float SampleHeight(float2 uv, float2 medium, float centerH)
            {
                if (!InWaveGrid(uv))
                    return 0.0;
                float3 mask = SAMPLE_TEXTURE2D(_LiquidMask, sampler_LiquidMask, uv).rgb;
                // Boundaries use the current mask. Only wave history scrolls when the camera moves.
                if (mask.r < 0.5 || any(abs(mask.gb - medium) > 0.01))
                    return centerH * 0.45;
                float2 historyUV = uv + _ScrollUV;
                return InWaveGrid(historyUV) ? SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, historyUV).r : 0.0;
            }

            float4 Frag(Varyings IN) : SV_Target
            {
                float3 mask = SAMPLE_TEXTURE2D(_LiquidMask, sampler_LiquidMask, IN.uv).rgb;
                if (mask.r < 0.5)
                    return float4(0.0, 0.0, 0.0, 1.0);

                float2 prevUV = IN.uv + _ScrollUV;
                float2 state = float2(0.0, 0.0);
                if (InWaveGrid(prevUV))
                    state = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, prevUV).rg;

                if (_ScrollOnly > 0.5)
                    return float4(state, 0.0, 1.0);

                float hCurr = state.r;
                float hPrev = state.g;
                float2 texel = _MainTex_TexelSize.xy;

                float hL = SampleHeight(IN.uv + float2(-texel.x, 0.0), mask.gb, hCurr);
                float hR = SampleHeight(IN.uv + float2( texel.x, 0.0), mask.gb, hCurr);
                float hD = SampleHeight(IN.uv + float2(0.0, -texel.y), mask.gb, hCurr);
                float hU = SampleHeight(IN.uv + float2(0.0,  texel.y), mask.gb, hCurr);

                float avg = 0.25 * (hL + hR + hU + hD);
                float waveSpeed = _WaveSpeed * lerp(1.0, 0.34, mask.g);
                float damping = _WaveDamping * lerp(1.0, 0.90, mask.g);
                float impulseScale = lerp(1.0, 0.45, mask.g) * (1.0 + 0.20 * mask.b);
                float hNext = ((2.0 * hCurr - hPrev) + waveSpeed * (avg - hCurr)) * damping;

                // Stamp world-space disturbances (swimming, wading, splashes, waterfalls, rain, bobbers).
                float2 worldPos = _WaveBounds.xy + IN.uv * _WaveBounds.zw;
                for (int i = 0; i < 16; i++)
                {
                    if (i >= _ImpulseCount) break;
                    float4 imp = _Impulses[i];
                    float2 d = worldPos - imp.xy;
                    float r = max(imp.z, 0.2);
                    float distSq = dot(d, d);
                    float normDistSq = distSq / (r * r);
                    if (normDistSq < 4.5)
                    {
                        // Smooth radial wave kernel (center crest + gentle surrounding trough).
                        float g = exp(-normDistSq * 1.35);
                        float ring = (1.0 - 0.55 * normDistSq) * g;
                        hNext += imp.w * ring * impulseScale;
                    }
                }

                hNext = clamp(hNext, -1.6, 1.6);
                return float4(hNext, hCurr, 0.0, 1.0);
            }
            ENDHLSL
        }
    }
}
