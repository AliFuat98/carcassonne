// Yol/Stylized for the terrain: the colour comes from a painted map instead of the vertices. Three texture samples.
Shader "Yol/Stylized Ground"
{
    Properties
    {
        [NoScaleOffset] _Map ("Colour, bare earth in alpha", 2D) = "white" {}
        [NoScaleOffset] _Mask ("Surfaces: metallic, occlusion, tone, smoothness", 2DArray) = "" {}
        [NoScaleOffset] _NormalSheet ("Surfaces: normal (OpenGL)", 2DArray) = "" {}
        _Accent ("Player colour", Color) = (1, 1, 1, 1)
        [HDR] _Glow ("Glow", Color) = (0, 0, 0, 1)
        _ShadowTint ("Shadow tint", Color) = (1, 1, 1, 1)
        _Rim ("Light edge", Color) = (0, 0, 0, 1)
        [HideInInspector] _Dirt ("Dust and mud", Color) = (.3, .27, .22, 1)
        _NormalScale ("Relief", Range(0, 2)) = 1
        _ToneScale ("Painted tone", Range(0, 2)) = 1
        _Specular ("Highlights", Range(0, 2)) = 1
        _Detail ("Detail: tiles in a metre x, grass tile z, earth tile w", Vector) = (.3125, 0, 15, 11)
        [HideInInspector] _Place ("Where the map lies", Vector) = (0, 0, 1, 0)
        [HideInInspector] _Cutoff ("Cutoff", Float) = .5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #define YOL_GROUND 1
            #pragma vertex StylizedVertex
            #pragma fragment StylizedFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Stylized.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "StylizedInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "StylizedInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "StylizedInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            ENDHLSL
        }
    }
}
