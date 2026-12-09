// Aura api yang menyelubungi tubuh boss, gaya aura energi anime: selubung berbentuk tetes terbalik (lebar di badan,
// meruncing jadi lidah api di atas kepala) yang tepinya terus menjilat ke atas.
// Dipasang BossAura pada quad tegak yang selalu menghadap kamera. Semua bentuk prosedural per piksel:
//   Selubung   lebarnya mengikuti tinggi (sempit di kaki, lebar di badan, runcing di atas), tepinya digerus noise
//              yang bergulir ke atas sehingga menjadi lidah api yang berkedip.
//   Tepi       paling terang tepat di batas selubung (inti keputihan), memudar ke dalam dan berpendar ke luar.
//   Guratan    garis-garis energi tipis yang melesat ke atas di dalam selubung.
// _Hollow = 1 (lapis depan) mengosongkan bagian tengah, jadi lapis depan hanya menambah tepi api di depan tubuh
// tanpa menutupi model. Lapis belakang (_Hollow = 0) ditaruh di belakang tubuh dan tertutup model oleh depth test.
// Blend additive HDR. _Rainbow = 1 (SIGMA) membuat warna bergeser pelangi dari bawah ke atas.
// Disimpan di folder Resources supaya ikut build (dicari lewat Shader.Find).
Shader "MathGate/BossAuraFlame"
{
    Properties
    {
        _Color ("Color", Color) = (0.78, 0.49, 1, 1)
        _Intensity ("Intensity", Float) = 2.2
        _Alpha ("Alpha", Range(0, 1)) = 1
        _Rainbow ("Rainbow (SIGMA)", Range(0, 1)) = 0
        _Energy ("Energy (fase)", Range(0, 2)) = 1
        _Hollow ("Hollow (lapis depan)", Range(0, 1)) = 0
        _Seed ("Seed", Float) = 0
        _AuraTime ("Aura Time", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+12" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "BossAuraFlame"
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity;
                float _Alpha;
                float _Rainbow;
                float _Energy;
                float _Hollow;
                float _Seed;
                float _AuraTime;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float ValueNoise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float x00 = lerp(Hash31(i), Hash31(i + float3(1, 0, 0)), f.x);
                float x10 = lerp(Hash31(i + float3(0, 1, 0)), Hash31(i + float3(1, 1, 0)), f.x);
                float x01 = lerp(Hash31(i + float3(0, 0, 1)), Hash31(i + float3(1, 0, 1)), f.x);
                float x11 = lerp(Hash31(i + float3(0, 1, 1)), Hash31(i + float3(1, 1, 1)), f.x);
                return lerp(lerp(x00, x10, f.y), lerp(x01, x11, f.y), f.z);
            }

            float Fbm(float3 p)
            {
                float value = 0.0;
                float amplitude = 0.5;

                for (int k = 0; k < 4; k++)
                {
                    value += amplitude * ValueNoise(p);
                    p = p * 2.03 + 17.1;
                    amplitude *= 0.5;
                }

                return value / 0.9375;
            }

            float3 Hue(float h)
            {
                float3 rgb = saturate(abs(frac(h + float3(0.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0) - 1.0);
                return lerp(float3(1, 1, 1), rgb, 0.8);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float t = _AuraTime;
                float x = (input.uv.x - 0.5) * 2.0;
                float y = input.uv.y;
                float energy = _Energy;

                // Noise dibuat "naik": koordinat y dikurangi waktu. Skala x lebih rapat supaya lidah api ramping.
                float3 seed = float3(_Seed, _Seed * 0.37, 0.0);
                float flow = Fbm(float3(x * 2.6, y * 2.2 - t * 2.1, t * 0.25) + seed);
                float tongues = Fbm(float3(x * 4.5, y * 1.3 - t * 2.8, t * 0.4) + seed + 11.0);

                // Lebar selubung per ketinggian: sempit di kaki, lebar di badan, meruncing ke atas.
                float bulge = sin(saturate(y / 0.92) * 3.14159);
                float width = (0.4 + 0.5 * pow(bulge, 0.75)) * (1.0 - 0.85 * smoothstep(0.5, 1.0, y));
                // Tepi digerus noise, makin ke atas makin liar. Lidah api mendorong tepi ke atas.
                float ragged = (flow - 0.5) * (0.25 + 0.45 * y) * (0.8 + 0.3 * energy);
                float tongueLift = smoothstep(0.55, 0.95, tongues) * 0.35 * smoothstep(0.35, 0.9, y);
                float edge = width + ragged + tongueLift * (1.0 - abs(x)) - abs(x);

                // edge > 0 di dalam selubung, < 0 di luar.
                float inside = step(0.0, edge);
                float rim = exp(-max(edge, 0.0) / 0.07) * inside;
                float outerGlow = exp(min(edge, 0.0) / 0.05) * (1.0 - inside);
                float fill = inside * 0.2 * (0.6 + 0.4 * flow);

                // Guratan energi tipis yang melesat ke atas di dalam selubung.
                float streakNoise = ValueNoise(float3(x * 14.0 + _Seed, y * 1.6 - t * 3.6, t * 0.5));
                float streaks = smoothstep(0.78, 0.95, streakNoise) * inside * 0.5 * smoothstep(0.0, 0.25, edge);

                // Lapis depan: tengah dikosongkan, hanya tepi yang tersisa.
                float depth = saturate(edge / max(width, 0.05));
                float hollowMask = lerp(1.0, 1.0 - smoothstep(0.04, 0.3, depth), _Hollow);

                // Pangkal di kaki memudar supaya tidak ada garis lurus, ujung atas dan samping memudar ke tepi quad.
                float window = smoothstep(0.0, 0.08, y) * (1.0 - smoothstep(0.9, 1.0, y)) * (1.0 - smoothstep(0.85, 1.0, abs(x)));
                float flicker = 0.88 + 0.12 * ValueNoise(float3(t * 9.0, _Seed, 3.0));

                float3 baseColor = lerp(_Color.rgb, Hue(y * 0.6 - t * 0.25), _Rainbow);
                float3 hotColor = lerp(baseColor, float3(1, 1, 1), 0.55);

                float3 result = hotColor * rim * 1.3 + baseColor * (outerGlow * 0.55 + fill + streaks);
                result *= hollowMask * window * flicker * _Intensity * energy * _Alpha;
                return half4(result, 1.0);
            }
            ENDHLSL
        }
    }
}
