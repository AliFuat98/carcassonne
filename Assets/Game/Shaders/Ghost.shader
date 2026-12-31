// See-through goods that show where they would stand. The first pass only fills the depth, so nothing inside shines through.
Shader "Yol/Ghost"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 1, 1, .5)
        _Edge ("Edge colour", Color) = (1, 1, 1, 1)
        [Enum(UnityEngine.Rendering.CompareFunction)] _FillTest ("Depth test while filling the depth", Float) = 4
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth test", Float) = 4
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color, _Edge;
            float _FillTest, _ZTest;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
        struct Varyings { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; float3 positionWS : TEXCOORD1; };
        Varyings Vertex(Attributes v)
        {
            Varyings o;
            o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.normalWS = TransformObjectToWorldNormal(v.normalOS);
            return o;
        }
        half4 Fragment(Varyings i) : SV_Target
        {
            half3 n = normalize(i.normalWS), view = GetWorldSpaceNormalizeViewDir(i.positionWS);
            half edge = pow(1 - saturate(abs(dot(n, view))), 2);
            half4 c = lerp(_Color, _Edge, edge * .7h);
            c.rgb *= lerp(.8h, 1.1h, saturate(n.y * .5h + .5h));
            return c;
        }
        ENDHLSL
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite On
            ZTest [_FillTest]
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off
            ZTest [_ZTest]
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            ENDHLSL
        }
    }
}
