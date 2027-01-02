#ifndef YOL_STYLIZED_INCLUDED
#define YOL_STYLIZED_INCLUDED

// Shared by the passes of Yol/Stylized and Yol/Stylized Ground.
#include "StylizedInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#if defined(LOD_FADE_CROSSFADE)
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#endif


TEXTURE2D_ARRAY(_Mask);         // R metallic, G occlusion, B tone, A smoothness
SAMPLER(sampler_Mask);
TEXTURE2D_ARRAY(_NormalSheet);  // OpenGL, Y+
SAMPLER(sampler_NormalSheet);

#if defined(YOL_GROUND)
TEXTURE2D(_Map);
SAMPLER(sampler_Map);
#endif

// Palette fog that lies in the valley. Set by the scene, see Atmosphere.cs.
float4 _MistColor;
float4 _MistShape; // x height where it ends, y 1 / its thickness, z 1 / distance, w most

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float4 tangentOS  : TANGENT;
    half4 color       : COLOR;    // rgb: palette colour, sRGB. a: tile + 16 player colour + 32 glows
    float2 uv         : TEXCOORD0;
    float2 use        : TEXCOORD1; // x: worn edge, y: dirt, both from ArtSource/lib.py
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 uv         : TEXCOORD0; // z: tile
    float3 positionWS : TEXCOORD1;
    half4 normalWS    : TEXCOORD2; // w: glow
    half4 tangentWS   : TEXCOORD3;
    // centroid: with MSAA the pixel's middle can lie outside a sliver, far enough to turn a colour or the mist into neon
    centroid half4 color   : TEXCOORD4; // a: fog
    centroid half4 ambient : TEXCOORD5; // a: mist
    centroid half2 use     : TEXCOORD6;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

half3 ToLinear(half3 c) { return c * (c * (c * 0.305306011h + 0.682171111h) + 0.012522878h); }

/// Everything that changes slowly over a surface is worked out here, once per vertex.
Varyings StylizedVertex(Attributes v)
{
    Varyings o = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_TRANSFER_INSTANCE_ID(v, o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

    o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    half3 normal = TransformObjectToWorldNormal(v.normalOS);
    o.tangentWS = half4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * GetOddNegativeScale());

    float code = round(v.color.a * 255);
    half glow = step(32, code);
    code -= 32 * glow;
    half accent = step(16, code);
    #if defined(YOL_GROUND)
        // The ground has only points and normals: its map and its detail are laid on from above.
        o.tangentWS = half4(normalize(half3(1, 0, 0) - normal * normal.x), -1);
        o.uv = float3((o.positionWS.xz - _Place.xy) * _Place.z, saturate(1.15 - distance(o.positionWS, _WorldSpaceCameraPos) * 0.014)); // z: detail fades with distance
        o.color.rgb = 1;
        glow = 0;
    #else
        o.uv = float3(v.uv, code - 16 * accent);
        // A player's part stores only light and shade, around 0.5.
        o.color.rgb = lerp(ToLinear(v.color.rgb), _Accent.rgb * v.color.rgb * 2, accent);
    #endif
    o.normalWS = half4(normal, glow);
    o.ambient.rgb = SampleSH(normal);
    o.use = v.use;

    // Around the eyes, not along the view: nothing may come out of the fog by turning the head. Thin nearby, then quickly thick.
    float away = distance(o.positionWS, _WorldSpaceCameraPos);
    float clear = saturate(away * unity_FogParams.z + unity_FogParams.w);
    clear *= 2 - clear;
    o.color.a = clear * clear;
    o.ambient.a = saturate((_MistShape.x - o.positionWS.y) * _MistShape.y) * saturate(away * _MistShape.z) * _MistShape.w;
    return o;
}

struct Surface { half3 color; half3 normal; half metallic, occlusion, smoothness; };

Surface Sheet(Varyings i, float3 uv, half3 color, half strength)
{
    Surface s;
    half4 mask = SAMPLE_TEXTURE2D_ARRAY(_Mask, sampler_Mask, uv.xy, uv.z);
    half3 n = UnpackNormal(SAMPLE_TEXTURE2D_ARRAY(_NormalSheet, sampler_NormalSheet, uv.xy, uv.z));
    n.xy *= _NormalScale * strength;
    half3 bitangent = cross(i.normalWS.xyz, i.tangentWS.xyz) * i.tangentWS.w;
    s.normal = normalize(n.x * i.tangentWS.xyz + n.y * bitangent + n.z * i.normalWS.xyz);
    s.color = color * (1 + (mask.b - 0.5h) * _ToneScale * strength);
    s.metallic = mask.r;
    s.occlusion = lerp(1, mask.g, strength);
    s.smoothness = mask.a;
    #if !defined(YOL_GROUND)
        // The painted tone decides where an edge has been rubbed bare and where dirt has stayed, so both follow the surface.
        half uneven = saturate(0.5h + (mask.b - 0.5h) * 5);
        half worn = saturate((i.use.x + uneven - 1.25h) * 4) * 0.6h;
        s.color = lerp(s.color, s.color * 1.4h + 0.035h, worn);
        s.smoothness = lerp(s.smoothness, 0.34h, worn);
        half dirt = min(i.use.y * (1.35h - uneven), 0.85h);
        s.color = lerp(s.color, _Dirt.rgb * (0.7h + 0.6h * uneven), dirt * 0.75h);
        s.smoothness *= 1 - 0.75h * dirt;
        s.metallic *= 1 - dirt;
    #endif
    return s;
}

half3 Shade(Varyings i, Surface s)
{
    #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
        float4 shadowCoord = ComputeScreenPos(TransformWorldToHClip(i.positionWS));
    #else
        float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
    #endif
    Light sun = GetMainLight(shadowCoord);
    // GetMainLight leaves out the fade at the end of the shadow distance.
    half shadow = lerp(sun.shadowAttenuation, 1, GetMainLightShadowFade(i.positionWS));

    half3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
    half lit = saturate(dot(s.normal, sun.direction) * 0.92h + 0.08h) * shadow;
    half3 ambient = i.ambient.rgb * s.occlusion * lerp(_ShadowTint.rgb, 1, lit);
    half3 color = s.color * (1 - 0.6h * s.metallic) * (ambient + sun.color * lit);

    // One soft highlight: wide on matte things, small and bright on smooth ones.
    half3 h = SafeNormalize(sun.direction + view);
    half gloss = s.smoothness * s.smoothness;
    half power = exp2(1 + 9 * s.smoothness);
    half3 tint = lerp(half3(0.05h, 0.05h, 0.05h), s.color, s.metallic);
    color += tint * sun.color * (pow(saturate(dot(s.normal, h)), power) * (power * 0.12h + 0.25h) * gloss * lit * s.occlusion * _Specular);

    // Sky in the shiny parts and a light edge, both without a texture.
    half edge = 1 - saturate(dot(s.normal, view));
    half edge2 = edge * edge;
    half up = s.normal.y * 0.5h + 0.5h;
    color += ambient * (edge2 * edge2 * up * _Rim.rgb + (tint * up + edge2 * edge2 * 0.35h) * gloss);
    color += s.color * _Glow.rgb * i.normalWS.w;

    color = lerp(max(color, 0), _MistColor.rgb, saturate(i.ambient.a));
    return lerp(unity_FogColor.rgb, color, saturate(i.color.a));
}

half4 StylizedFragment(Varyings i) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    #if defined(LOD_FADE_CROSSFADE)
        LODFadeCrossFade(i.positionCS);
    #endif
    float3 uv = i.uv;
    half3 color = i.color.rgb;
    half strength = 1;
    #if defined(YOL_GROUND)
        half4 map = SAMPLE_TEXTURE2D(_Map, sampler_Map, uv.xy);
        color = map.rgb;
        strength = i.uv.z;
        // Grass and bare earth use different tiles of the same sheet.
        uv = float3(i.positionWS.xz * _Detail.x, lerp(_Detail.z, _Detail.w, step(0.5h, map.a)));
    #endif
    return half4(Shade(i, Sheet(i, uv, color, strength)), 1);
}

#endif
