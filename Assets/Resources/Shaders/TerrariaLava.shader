Shader "Custom/TerrariaLava"
{
    Properties
    {
        [PerRendererData] _MainTex ("Lava Texture", 2D) = "white" {}
        [HideInInspector] _IsWaterfall ("Waterfall", Float) = 0
        [HideInInspector] _IsTerrainLiquid ("Terrain Liquid", Float) = 0
        [HideInInspector] _UseLavaAtlas ("Indexed Lava Atlas", Float) = 0
        [HideInInspector] _LavaPalette ("Lava Palette", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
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
            TEXTURE2D(_LavaPalette);
            SAMPLER(sampler_LavaPalette);
            TEXTURE2D(_CameraSortingLayerTexture);
            SAMPLER(sampler_CameraSortingLayerTexture);
            float _TerrariaLavaOpacity;

            CBUFFER_START(UnityPerMaterial)
                float _IsWaterfall;
                float _IsTerrainLiquid;
                float _UseLavaAtlas;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 worldPos : TEXCOORD1;
                half4 light : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionHCS = TransformWorldToHClip(world);
                output.worldPos = world.xy;
                output.uv = input.uv;
                output.light = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                if (_UseLavaAtlas > 0.5)
                    uv = AnimateLiquidAtlasUV(uv, _MainTex_TexelSize.x);
                else if (_IsWaterfall < 0.5 && _IsTerrainLiquid < 0.5 && uv.y >= 0.625)
                {
                    // Cycle the existing crest rows at pixel resolution while preserving the mesh waterline.
                    float frame = fmod(floor(_Time.y * 6.0), 16.0);
                    float crest = sin(input.worldPos.x * 1.18 + frame * 0.3926991);
                    uv.y = clamp(uv.y + crest * 0.04, 0.625, 0.995);
                }

                float4 lava = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                if (_UseLavaAtlas > 0.5)
                {
                    float index = floor(lava.a * 255.0 + 0.5);
                    lava = SAMPLE_TEXTURE2D(_LavaPalette, sampler_LavaPalette, float2((index + 0.5) / 256.0, 0.5));
                }
                float drift = sin(dot(input.worldPos, float2(0.36, 0.24)) + _Time.y * 1.20);
                float flicker = sin(_Time.y * 2.30) * 0.025;
                half glow = 1.0h + 0.09h * drift + flicker;
                half3 color = saturate(lava.rgb * input.light.rgb * glow);
                half alpha = lava.a * input.light.a * _TerrariaLavaOpacity;
                if (_UseLavaAtlas > 0.5 && alpha > 0.005h && alpha < 1.0h)
                {
                    float2 grad = SampleLiquidWaveGradient(input.worldPos);
                    if (any(grad != 0.0))
                    {
                        float2 screenUV = input.positionHCS.xy / _ScaledScreenParams.xy;
                        float2 refractionUV = clamp(screenUV + grad * 0.0085, 0.001, 0.999);
                        half3 scene = SAMPLE_TEXTURE2D(_CameraSortingLayerTexture, sampler_CameraSortingLayerTexture, refractionUV).rgb;
                        return half4(lerp(scene, color, alpha), 1.0h);
                    }
                }
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
