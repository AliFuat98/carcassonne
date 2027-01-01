// Writing on boards. Like Unity's own text shader, but hidden by what stands in front of it.
Shader "Yol/Letters"
{
    Properties { _MainTex ("Letters", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Back ZWrite Off ZTest LEqual Offset -1, -1
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
            CBUFFER_END
            struct Input { float4 at : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Output { float4 at : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            Output vert (Input i)
            {
                Output o;
                o.at = TransformObjectToHClip(i.at.xyz);
                o.color = half4(SRGBToLinear(i.color.rgb), i.color.a);
                o.uv = i.uv;
                return o;
            }
            half4 frag (Output i) : SV_Target { return half4(i.color.rgb, i.color.a * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a); }
            ENDHLSL
        }
    }
}
