Shader "TerrariaMod/BiomeParallaxBlend"
{
    Properties
    {
        _MainTex ("Background", 2D) = "white" {}
        _NextTex ("Next Background", 2D) = "white" {}
        _CurrentLayout ("Background Layout", Vector) = (0, 0, 1, 1)
        _NextLayout ("Next Background Layout", Vector) = (0, 0, 1, 1)
        _Mix ("Transition", Range(0, 1)) = 0
        _Sampling ("Repeat Current / Next / Fill Behind", Vector) = (0, 0, 0, 0)
        _CurrentBase ("Background Base Color", Color) = (0, 0, 0, 0)
        _NextBase ("Next Background Base Color", Color) = (0, 0, 0, 0)
        _Presence ("Available Textures", Vector) = (1, 1, 0, 0)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _NextTex;
            float4 _CurrentLayout;
            float4 _NextLayout;
            half _Mix;
            half3 _Sampling;
            half4 _CurrentBase;
            half4 _NextBase;
            half2 _Presence;

            struct VertexInput
            {
                float4 position : POSITION;
                half4 color : COLOR;
            };

            struct FragmentInput
            {
                float4 position : SV_POSITION;
                float2 location : TEXCOORD0;
                half4 color : COLOR;
            };

            FragmentInput Vert(VertexInput v)
            {
                FragmentInput o;
                o.position = UnityObjectToClipPos(v.position);
                o.location = v.position.xy;
                o.color = v.color;
                return o;
            }

            half4 SampleLayer(sampler2D image, float2 uv, half4 baseColor, bool repeating)
            {
                float sampleY = repeating ? frac(uv.y) : saturate(uv.y);
                half4 c = tex2D(image, float2(frac(uv.x), sampleY));
                if (_Sampling.z > 0.5 && !repeating)
                    c.a *= saturate(uv.y * 12) * saturate((1 - uv.y) * 12);
                c.rgb *= c.a;
                if (_Sampling.z > 0.5)
                {
                    half baseAlpha = baseColor.a * (1 - c.a);
                    return c + half4(baseColor.rgb * baseAlpha, baseAlpha);
                }
                if (uv.y < 0)
                {
                    // Fade the bottom row into a level fill to avoid stretching individual columns.
                    half fill = saturate(-uv.y * 16);
                    return lerp(c * baseColor.a, half4(baseColor.rgb * baseColor.a, baseColor.a), fill);
                }
                c *= step(uv.y, 1);
                return c;
            }

            half4 Frag(FragmentInput i) : SV_Target
            {
                float2 currentUV = (i.location - _CurrentLayout.xy) * _CurrentLayout.zw;
                half4 c = SampleLayer(_MainTex, currentUV, _CurrentBase, _Sampling.x > 0.5) * _Presence.x;
                UNITY_BRANCH
                if (_Mix > 0)
                {
                    float2 nextUV = (i.location - _NextLayout.xy) * _NextLayout.zw;
                    c = lerp(c, SampleLayer(_NextTex, nextUV, _NextBase, _Sampling.y > 0.5) * _Presence.y, _Mix);
                }
                return c * half4(i.color.rgb * i.color.a, i.color.a);
            }
            ENDCG
        }
    }
}
