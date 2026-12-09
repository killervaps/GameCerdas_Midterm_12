// Cincin aura boss di lantai (dipasang BossAura pada quad mendatar). Semua bentuk dihitung prosedural per piksel,
// jadi terus bergerak tanpa tekstur:
//   Cincin inti   garis terang tipis dengan pendar lebar. Jari-jarinya bergelombang pelan oleh noise, tidak bulat kaku.
//   Lidah api     energi yang mengalir keluar dari cincin (noise yang bergulir ke arah luar), plus aliran lebih lemah
//                 ke arah dalam.
//   Gelombang     riak yang melebar dari tengah secara berkala, seperti detak.
//   Lantai        pendar redup di dalam cincin.
// Blend additive dengan warna HDR, jadi terlihat bercahaya walau Bloom lemah. _Rainbow = 1 (SIGMA) membuat warna
// berputar mengelilingi cincin. Waktu (_AuraTime) dikirim BossAura supaya Enrage bisa mempercepat tanpa lompatan.
// Disimpan di folder Resources supaya ikut build (dicari lewat Shader.Find).
Shader "MathGate/BossAuraRing"
{
    Properties
    {
        _Color ("Color", Color) = (0.78, 0.49, 1, 1)
        _Intensity ("Intensity", Float) = 2.5
        _Alpha ("Alpha", Range(0, 1)) = 1
        _Radius ("Ring Radius (bagian quad)", Range(0.2, 0.9)) = 0.6
        _Rainbow ("Rainbow (SIGMA)", Range(0, 1)) = 0
        _Energy ("Energy (fase)", Range(0, 2)) = 1
        _AuraTime ("Aura Time", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "BossAuraRing"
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
                float _Radius;
                float _Rainbow;
                float _Energy;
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

                float n000 = Hash31(i);
                float n100 = Hash31(i + float3(1, 0, 0));
                float n010 = Hash31(i + float3(0, 1, 0));
                float n110 = Hash31(i + float3(1, 1, 0));
                float n001 = Hash31(i + float3(0, 0, 1));
                float n101 = Hash31(i + float3(1, 0, 1));
                float n011 = Hash31(i + float3(0, 1, 1));
                float n111 = Hash31(i + float3(1, 1, 1));

                float x00 = lerp(n000, n100, f.x);
                float x10 = lerp(n010, n110, f.x);
                float x01 = lerp(n001, n101, f.x);
                float x11 = lerp(n011, n111, f.x);
                return lerp(lerp(x00, x10, f.y), lerp(x01, x11, f.y), f.z);
            }

            // Tiga oktaf, dinormalkan ke 0-1.
            float Fbm(float3 p)
            {
                float value = 0.0;
                float amplitude = 0.5;

                for (int k = 0; k < 3; k++)
                {
                    value += amplitude * ValueNoise(p);
                    p = p * 2.03 + 17.1;
                    amplitude *= 0.5;
                }

                return value / 0.875;
            }

            float Band(float x, float width)
            {
                float d = x / width;
                return exp(-d * d);
            }

            float3 Hue(float h)
            {
                float3 rgb = saturate(abs(frac(h + float3(0.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0) - 1.0);
                return lerp(float3(1, 1, 1), rgb, 0.75);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                float r = length(p);

                if (r >= 1.0)
                    return 0;

                // Arah di lingkaran sebagai (cos, sin): noise mengikuti keliling tanpa sambungan di sudut 0/360.
                float2 dir = p / max(r, 0.0001);
                float angle = atan2(p.y, p.x);
                float t = _AuraTime;
                float energy = _Energy;

                // Jari-jari cincin bergelombang pelan.
                float wobble = Fbm(float3(dir * 1.7, t * 0.35)) - 0.5;
                float ringRadius = _Radius + wobble * 0.08;
                float d = r - ringRadius;

                float core = Band(d, 0.014);
                float halo = Band(d, 0.075) * 0.55 + Band(d, 0.2) * 0.18;

                // Lidah api keluar: noise bergulir ke luar (r - t), makin jauh dari cincin makin tipis.
                float outwardFade = 1.0 - saturate(d / (0.32 + 0.08 * energy));
                float flameNoise = Fbm(float3(dir * 3.2, r * 5.5 - t * 1.5));
                float flames = smoothstep(0.42, 0.85, flameNoise) * outwardFade * step(0.0, d) * (0.75 + 0.35 * energy);

                // Aliran ke dalam, lebih lemah.
                float inwardFade = saturate(1.0 + d / 0.22);
                float innerNoise = Fbm(float3(dir * 2.3 + 7.3, r * 4.0 + t * 0.9));
                float inner = smoothstep(0.5, 0.9, innerNoise) * inwardFade * step(d, 0.0) * 0.45;

                // Riak dari tengah setiap ~2,4 detik.
                float wave = frac(t * 0.42);
                float waveRadius = lerp(0.12, 0.95, wave);
                float ripple = Band(r - waveRadius, 0.025) * (1.0 - wave) * 0.5;

                float floorGlow = (1.0 - smoothstep(0.0, ringRadius, r)) * 0.12;

                float3 baseColor = _Color.rgb;
                float3 rainbow = Hue(angle / 6.2831853 + t * 0.12);
                float3 color = lerp(baseColor, rainbow, _Rainbow);
                // Inti cincin sedikit lebih putih supaya terlihat panas.
                float3 coreColor = lerp(color, float3(1, 1, 1), 0.45);

                float glow = halo + flames + inner + ripple + floorGlow;
                float3 result = (color * glow + coreColor * core * 1.4) * _Intensity * energy;
                result *= _Alpha * (1.0 - smoothstep(0.9, 1.0, r));
                return half4(result, 1.0);
            }
            ENDHLSL
        }
    }
}
