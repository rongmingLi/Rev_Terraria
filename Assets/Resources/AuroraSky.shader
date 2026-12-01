Shader "TerrariaMod/AuroraSky"
{
    Properties
    {
        _MainTex ("Aurora Shape", 2D) = "white" {}
        _NoiseTex ("Aurora Noise", 2D) = "gray" {}
        _Params ("Time / Scroll / Intensity / Phase", Vector) = (0, 0, 1, 0)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha One

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _NoiseTex;
            float4 _Params;

            struct VertexInput
            {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct FragmentInput
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            FragmentInput Vert(VertexInput v)
            {
                FragmentInput o;
                o.position = UnityObjectToClipPos(v.position);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            half4 Frag(FragmentInput i) : SV_Target
            {
                float t = _Params.x;
                float scroll = _Params.y;
                float intensity = _Params.z;
                float phase = _Params.w;

                float x = i.uv.x;
                // Sinuous ribbon curve across the sky (defined bottom edge, wispy upward rays)
                float baseCurve = 0.24
                    + sin(x * 6.28318 + t * 0.35 + phase) * 0.14
                    + sin(x * 13.5 - t * 0.22 + phase * 1.9) * 0.06;
                float localY = (i.uv.y - baseCurve) / 0.62;
                if (localY <= 0.0 || localY >= 1.0) return half4(0, 0, 0, 0);

                // Vertical curtain rays: tight horizontal frequency, stretched vertically
                float rayX = frac(x * 4.5 + scroll + sin(x * 8.0 + t * 0.4) * 0.08 + t * 0.015);
                half noiseRay = tex2D(_NoiseTex, float2(rayX, frac(localY * 0.18 - t * 0.02))).r;
                half shapeRay = tex2D(_MainTex, float2(frac(x * 3.0 + scroll * 0.8 - t * 0.01), localY)).r;
                half streak = pow(saturate(noiseRay * 0.65 + shapeRay * 0.65), 1.85);

                // Crisp glowing lower rim fading gracefully upward into thin veil
                half bottomRim = smoothstep(0.0, 0.12, localY);
                half topFade = pow(1.0 - localY, 1.9);
                half hFade = smoothstep(0.0, 0.16, frac(x)) * smoothstep(1.0, 0.84, frac(x));

                // Vibrant northern lights palette: emerald-green rim -> cyan -> violet tips
                half3 cRim = half3(0.08, 1.00, 0.58);
                half3 cMid = half3(0.10, 0.82, 0.96);
                half3 cTop = half3(0.58, 0.22, 0.98);
                half3 col = lerp(cRim, cMid, smoothstep(0.08, 0.45, localY));
                col = lerp(col, cTop, smoothstep(0.38, 0.90, localY));

                half alpha = saturate(streak * bottomRim * topFade * hFade * intensity * 1.45) * i.color.a;
                return half4(col * i.color.rgb, alpha);
            }
            ENDCG
        }
    }
}
