Shader "Custom/TerrariaWaterDistort"
{
    Properties
    {
        [PerRendererData] _MainTex ("Liquid Texture", 2D) = "white" {}
        _DistortStrength ("Refraction Strength", Range(0.0, 0.05)) = 0.0085
        _CausticStrength ("Caustic Highlight", Range(0.0, 1.5)) = 0.055
        [HideInInspector] _UseLiquidAtlas ("Indexed Liquid Atlas", Float) = 0
        [HideInInspector] _LiquidPaletteRow ("Liquid Palette Row", Float) = -1
        [HideInInspector] _LiquidPalettes ("Liquid Palettes", 2D) = "white" {}
        [HideInInspector] _UseRefraction ("Use Refraction", Float) = 1
        [HideInInspector] _UseShimmerVertexColors ("Shimmer Vertex Colors", Float) = 0
    }
    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "TerrariaWaterRefract"
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "TerrariaLiquidAtlas.hlsl"
            #include "TerrariaLiquidWave.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _MainTex_TexelSize;
            TEXTURE2D(_LiquidPalettes);
            SAMPLER(sampler_LiquidPalettes);
            float _TerrariaWaterPaletteRow;

            TEXTURE2D(_CameraSortingLayerTexture);
            SAMPLER(sampler_CameraSortingLayerTexture);

            CBUFFER_START(UnityPerMaterial)
                float _DistortStrength;
                float _CausticStrength;
                float _UseLiquidAtlas;
                float _LiquidPaletteRow;
                float _UseRefraction;
                float _UseShimmerVertexColors;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 shimmerSparkles : TEXCOORD1;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 worldPos : TEXCOORD1;
                float2 sparkleUV : TEXCOORD2;
                half3 sparkleColor : TEXCOORD3;
                half4 color : COLOR;
            };

            float ShimmerPhase(float2 tile, float ticks)
            {
                return (tile.x + tile.y / 6.0) / 10.0 - ticks / 360.0;
            }

            float3 ShimmerSparkleColor(float2 corner, float ticks, float opacity, bool interior)
            {
                // DrawShimmer uses zero alpha with a premultiplied blend for these glints.
                float strength = 0.5;
                if (interior)
                {
                    // Slow moving bands reveal the interior glints; the second phase varies them per tile corner.
                    float band = saturate((sin(ShimmerPhase(corner, ticks) * TWO_PI) + 0.5) / 1.5);
                    float spatialAngle = dot(corner, float2(36469.0, 18012.0)) / 10.0;
                    // Reduce before adding time. Metal's sine loses the glints at large world coordinates.
                    // Correct for the difference between the float divisor and the actual period.
                    float angle = fmod(spatialAngle, TWO_PI) + trunc(spatialAngle / TWO_PI) * 1.7484556e-7;
                    float variation = sin(angle + ticks / 180.0);
                    strength = saturate(0.7 * band * variation);
                }
                float hue = (corner.x + corner.y / 6.0 + ticks / 30.0) / 6.0;
                float3 rgb = saturate(abs(frac(hue + float3(0.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0) - 1.0);
                return floor(round(rgb * 255.0) * (strength * opacity)) / 255.0;
            }

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(posWS);
                OUT.uv = IN.uv;
                OUT.worldPos = posWS.xy;
                OUT.color = IN.color;
                OUT.sparkleUV = 0.0;
                OUT.sparkleColor = 0.0h;
                if (_UseShimmerVertexColors > 0.5)
                {
                    // The native clock advances one tick per frame at 60 Hz. Tile Y points down.
                    float ticks = floor(_Time.y * 60.0);
                    float phase = ShimmerPhase(float2(posWS.x, -posWS.y), ticks);
                    float brightness = 0.4 * sin(phase * TWO_PI) + 0.1;
                    OUT.color.rgb = (float3(165, 130, 238) + float3(40, 75, 17) * brightness) / 255.0;

                    if (IN.shimmerSparkles.z != 0.0)
                    {
                        bool interior = IN.shimmerSparkles.z < 0.0;
                        float2 tile = floor(IN.shimmerSparkles.xy);
                        float2 center = tile + 0.5;
                        float sparklePhase = ShimmerPhase(center, ticks);
                        if (interior)
                            sparklePhase += center.x + center.y;
                        float frame = trunc(sparklePhase);
                        frame -= floor(frame / 16.0) * 16.0;
                        float texel = _MainTex_TexelSize.x;
                        OUT.sparkleUV.x = IN.uv.x + 48.0 * texel;
                        OUT.sparkleUV.y = abs(IN.uv.y) - (abs(IN.shimmerSparkles.z) - 1.0) - frame * 80.0 * _MainTex_TexelSize.y;

                        // Use the tile's four original corner colors even when the surface is split into wave strips.
                        float2 uv = frac(IN.shimmerSparkles.xy) * 2.0;
                        float diagonal = uv.x + uv.y - 1.0;
                        float bottomRight = max(diagonal, 0.0);
                        float cornerOffset = step(0.0, diagonal);
                        float opacity = IN.shimmerSparkles.w;
                        OUT.sparkleColor =
                            ShimmerSparkleColor(tile + float2(1.0, 0.0), ticks, opacity, interior) * (uv.x - bottomRight) +
                            ShimmerSparkleColor(tile + float2(0.0, 1.0), ticks, opacity, interior) * (uv.y - bottomRight) +
                            ShimmerSparkleColor(tile + cornerOffset, ticks, opacity, interior) * abs(diagonal);
                    }
                }
                return OUT;
            }

            float4 SampleLiquidPalette(float2 uv)
            {
                float index = floor(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).a * 255.0 + 0.5);
                float row = _LiquidPaletteRow < 0.0 ? _TerrariaWaterPaletteRow : _LiquidPaletteRow;
                return SAMPLE_TEXTURE2D(_LiquidPalettes, sampler_LiquidPalettes, float2((index + 0.5) / 256.0, 1.0 - (row + 0.5) / 16.0));
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                float4 texCol = _UseLiquidAtlas > 0.5
                    ? SampleLiquidPalette(AnimateLiquidAtlasUV(IN.uv, _MainTex_TexelSize.x))
                    : SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                half3 sparkle = 0.0h;
                if (_UseShimmerVertexColors > 0.5 && IN.sparkleUV.x > 0.0)
                {
                    float2 uv = IN.sparkleUV;
                    uv.x = clamp(uv.x, 48.5 * _MainTex_TexelSize.x, 95.5 * _MainTex_TexelSize.x);
                    float4 glint = SampleLiquidPalette(uv);
                    sparkle = glint.rgb * glint.a * IN.sparkleColor;
                }
                half4 waterCol = texCol * IN.color;
                if (waterCol.a <= 0.005h && max(sparkle.r, max(sparkle.g, sparkle.b)) <= 0.0h)
                    return half4(0, 0, 0, 0);
                if (_UseRefraction < 0.5)
                    return waterCol;

                float2 grad = SampleLiquidWaveGradient(IN.worldPos);

                // Subtle ambient underwater current (vanilla WaterShaderData relies on gentle refraction, not bright halos).
                float tNow = _Time.y;
                float a1 = sin(IN.worldPos.x * 0.90 + IN.worldPos.y * 0.50 + tNow * 1.25);
                float a2 = cos(IN.worldPos.x * 0.65 - IN.worldPos.y * 1.05 - tNow * 0.95);
                float2 ambientGrad = float2(a1, a2) * 0.06;
                float2 totalGrad = grad + ambientGrad;

                // Match CopyCameraSortingLayerPass render-target UV orientation across Metal/D3D/GL (no extra Y flip).
                float2 screenUV = IN.positionHCS.xy / _ScaledScreenParams.xy;
                float2 refractUV = clamp(screenUV + totalGrad * _DistortStrength, float2(0.001, 0.001), float2(0.999, 0.999));
                half3 underScene = SAMPLE_TEXTURE2D(_CameraSortingLayerTexture, sampler_CameraSortingLayerTexture, refractUV).rgb;

                // Blend translucent liquid body over refracted underwater scene.
                half3 rgb = lerp(underScene, waterCol.rgb, waterCol.a);

                // Minimal optical crest sheen & trough shading (no glowing neon aura around entities).
                float slopeLight = dot(totalGrad, float2(0.55, 0.835));
                half lightLum = max(max(IN.color.r, IN.color.g), IN.color.b);
                half crest = saturate(slopeLight * 1.25) * _CausticStrength * (0.20h + 0.80h * lightLum);
                half trough = saturate(-slopeLight * 1.10) * 0.055h;
                half3 causticTint = lerp(waterCol.rgb, half3(0.90h, 0.98h, 1.0h), 0.55h);

                rgb = rgb * (1.0h - trough) + causticTint * crest;

                return half4(rgb + sparkle, 1.0h);
            }
            ENDHLSL
        }
    }
}
