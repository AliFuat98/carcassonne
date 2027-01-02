Shader "Yol/Palette Sky"
{
    Properties
    {
        _Top ("Top", Color) = (.55,.67,.63,1)
        _Middle ("Middle", Color) = (.8,.8,.7,1)
        _Horizon ("Horizon", Color) = (.85,.75,.6,1)
        _Cloud ("Cloud", Color) = (.9,.87,.78,1)
        _CloudShade ("Cloud shade", Color) = (.8,.7,.6,1)
        _Sun ("Sun", Color) = (.95,.9,.8,1)
        _SunDir ("Sun direction", Vector) = (.3,.6,.5,0)
        _Coverage ("Cloud coverage", Range(0,1)) = .52
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Top, _Middle, _Horizon, _Cloud, _CloudShade, _Sun;
            float4 _SunDir;
            float _Coverage;
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            v2f vert (float4 v : POSITION) { v2f o; o.pos = UnityObjectToClipPos(v); o.dir = v.xyz; return o; }

            float hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1,0)), f.x), lerp(hash(i + float2(0,1)), hash(i + 1), f.x), f.y);
            }
            float fbm(float2 p) { float s = 0, a = .5; for (int i = 0; i < 4; i++) { s += a * noise(p); p = p * 2.07 + 17.3; a *= .5; } return s / .9375; }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = saturate(d.y);
                float3 c = lerp(_Horizon.rgb, _Middle.rgb, smoothstep(.03, .2, h));
                c = lerp(c, _Top.rgb, smoothstep(.10, .62, h));
                float s = dot(d, normalize(_SunDir.xyz));
                c = lerp(c, _Sun.rgb, saturate(pow(saturate(s), 24)) * .45);
                float2 uv = d.xz / (d.y + .22) * 1.15 + _Time.y * .004;
                float n = fbm(uv), n2 = fbm(uv + normalize(_SunDir.xz) * .10);
                float t = 1 - _Coverage;
                float m = smoothstep(t, t + .07, n) * smoothstep(.02, .20, d.y);
                float3 cloud = lerp(_Cloud.rgb, _CloudShade.rgb, saturate((n2 - t) * 3.2));
                c = lerp(c, cloud, m * .85);
                c = lerp(c, _Sun.rgb, smoothstep(.9986, .9990, s) * (1 - m * .8));
                return fixed4(c, 1);
            }
            ENDHLSL
        }
    }
}
