Shader "TreeClimb/Tree Scenery"
{

Properties
{
    [HideInInspector] _BarkDst ("Destination Blend", Float) = 0
    [HideInInspector] _BarkZWrite ("Depth Write", Float) = 1
    [HideInInspector] _NextBark ("Adjacent Bark", 2D) = "gray" {}
    [Header(Bark)]
    [NoScaleOffset] _MainTex ("Bark Texture", 2D) = "gray" {}
    [Enum(Grayscale,0,Full Color,1)]
    _BarkMode ("Texture Mode", Float) = 0

    _BarkDark ("Shadow Color", Color) = (0.18, 0.10, 0.05, 1)
    _BarkLight ("Highlight Color", Color) = (0.55, 0.35, 0.18, 1)
    _BarkTint ("Artwork Tint", Color) = (1, 1, 1, 1)
    _BarkShadeStrength ("Shading Strength", Range(0,1)) = 0.5
    _Detail ("Grain Detail", Range(0,2)) = 1

    [Header(Atmosphere)]
    _LowSky ("Lower Forest Sky", Color) = (0.25, 0.4, 0.32, 1)
    _HighSky ("Canopy Sky", Color) = (0.65, 0.8, 0.85, 1)
    _Sun ("Sunlight Color", Color) = (1, 0.9, 0.65, 1)

    [NoScaleOffset] _FarCloudTex ("Far Cloud", 2D) = "white" {}
    [NoScaleOffset] _NearCloudTex ("Near Cloud", 2D) = "white" {}
    [NoScaleOffset] _CrownTex ("Canopy Silhouette", 2D) = "black" {}

    [Header(Far Forest)]
    [NoScaleOffset] _Far ("Far Trees", 2D) = "black" {}
    [Enum(Grayscale,0,Full Color,1)]
    _FarMode ("Texture Mode", Float) = 0
    _FarColor ("Far Forest Color", Color) = (0.4, 0.55, 0.45, 1)

    [Header(Middle Forest)]
    [NoScaleOffset] _Middle ("Middle Trees", 2D) = "black" {}
    [Enum(Grayscale,0,Full Color,1)]
    _MiddleMode ("Texture Mode", Float) = 0
    _MidColor ("Middle Forest Color", Color) = (0.2, 0.4, 0.28, 1)

    [Header(Near Forest)]
    [NoScaleOffset] _Near ("Near Leaves", 2D) = "black" {}
    [Enum(Grayscale,0,Full Color,1)]
    _NearMode ("Texture Mode", Float) = 0
    _NearColor ("Near Forest Color", Color) = (0.12, 0.25, 0.16, 1)

    [Header(Environment)]
    _Density ("Vegetation Density", Range(0,1)) = 1
    _ForestTintStrength ("Artwork Tint Strength", Range(0,1)) = 0

    
    [Header(Canopy)]
    _LowerLayerOpacity ("Lower Layer Opacity", Vector) =
        (0.8, 0.86, 0.84, 0)

    _CanopyLayerOpacity ("Canopy Layer Opacity", Vector) =
        (0.33, 0.30, 0.34, 0)

    [Toggle]
    _CanopyPaletteEnabled ("Use Canopy Palette", Float) = 0

    _CanopyFarColor ("Canopy Far Color", Color) =
        (0.65, 0.76, 0.82, 1)

    _CanopyMiddleColor ("Canopy Middle Color", Color) =
        (0.42, 0.60, 0.66, 1)

    _CanopyNearColor ("Canopy Near Color", Color) =
        (0.30, 0.48, 0.49, 1)

    [Header(Atmospheric Effects)]
    _SunStrength ("Sunlight Intensity", Range(0,3)) = 1
    _TopShade ("Top Shading", Range(0,1)) = 0.65
    _SkyGradientStrength ("Sky Gradient", Range(0,1)) = 0.14
    _UVBend ("Forest Distortion", Range(0,0.5)) = 0.10
    _NearFade ("Near Layer Fade", Vector) = (2.4,5.2,0,0)
    
    [HideInInspector]
    _EyeY ("Camera Height", Float) = 0

    [HideInInspector]
    _HalfView ("Camera Half Height", Float) = 9.78

    [HideInInspector]
    _Seed ("Generation Seed", Float) = 0

    [HideInInspector]
    _Parallax ("Layer Parallax", Vector) =
        (0.12, 0.33, 0.58, 0)

    [HideInInspector]
    _Repeats ("Layer Repeat Height", Vector) =
        (27, 37, 22, 0)

    [HideInInspector]
    _Canopy ("Canopy Height Range", Vector) =
        (30, 190, 0, 0)

    [HideInInspector]
    _PreviewHeightOffset ("Preview Height Offset", Float) = 0

    [HideInInspector]
    _SceneryQuality ("Scenery Quality", Float) = 2


}

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite [_BarkZWrite]
        Blend One [_BarkDst]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local __ CLIMB_FOREST CLIMB_BARK_BLEND CLIMB_BARK_DETAIL
            #pragma target 3.0 CLIMB_FOREST
            #include "UnityCG.cginc"
            struct Input {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
                #ifdef CLIMB_BARK_BLEND
                float4 colour : COLOR;
                #endif
            };
            struct Varying {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 world : TEXCOORD1;
                #ifdef CLIMB_BARK_BLEND
                float4 region : TEXCOORD2;
                float blend : TEXCOORD3;
                #endif
            };
            sampler2D _NextBark;
            float4 _BarkUV0, _BarkUV1, _BarkFade;
            half4 _BarkTint0, _BarkTint1;
            sampler2D _MainTex, _Far, _Middle, _Near;
            float _BarkMode;
            float _FarMode;
            float _MiddleMode;
            float _NearMode;

            float _BarkShadeStrength;
            float _ForestTintStrength;
            float _PreviewHeightOffset;
            float _SceneryQuality;

            float4 _LowerLayerOpacity;
            float4 _CanopyLayerOpacity;

            float _CanopyPaletteEnabled;

            half4 _CanopyFarColor;
            half4 _CanopyMiddleColor;
            half4 _CanopyNearColor;

            float _SunStrength;
            float _TopShade;
            float _SkyGradientStrength;
            float _UVBend;

            float4 _NearFade;

            half4 _BarkTint;
            float _EyeY, _HalfView, _Detail, _Density, _Seed;
            float4 _Parallax, _Repeats, _Canopy;
            half4 _LowSky, _HighSky, _Sun, _FarColor, _MidColor, _NearColor, _BarkDark, _BarkLight;
            #ifdef CLIMB_FOREST
            #include "SkyAtmosphere.cginc"
            #endif
            Varying vert(Input v)
            {
                Varying o;
                o.position = UnityObjectToClipPos(v.position);
                o.world = mul(unity_ObjectToWorld,v.position).xy;
                #ifdef CLIMB_FOREST
                o.uv = v.position.xy * .5 + .5;
                #else
                o.uv = v.uv;
                #ifdef CLIMB_BARK_BLEND
                o.region = v.colour;
                o.blend = (v.position.y - _BarkFade.x) * _BarkFade.y;
                #endif
                #endif
                return o;
            }

            float2 layerUV(
                float2 world,
                float parallax,
                float repeatY,
                float phase
            )
            {
                float repeat = max(2.0, repeatY);

                float y = (
                    world.y - _EyeY
                    + _EyeY * parallax
                ) / repeat;

                float distortion = _SceneryQuality >= 0.5
                    ? _UVBend * sin(y * 2.7 + phase)
                    : 0.0;

                float x =
                    world.x / (repeat * .75)
                    + phase
                    + distortion;

                return float2(x, y + phase);
            }


            
            half3 BlendForestLayer(
                half3 background,
                half4 artwork,
                half3 tint,
                float mode,
                float opacity
            )
            {
                // Full-colour RGBA artwork.
                if (mode > 0.5)
                {
                    half3 artworkColor = lerp(
                        artwork.rgb,
                        artwork.rgb * tint,
                        _ForestTintStrength
                    );

                    return lerp(
                        background,
                        artworkColor,
                        saturate(artwork.a * opacity)
                    );
                }

                // Original grayscale mask.
                return lerp(
                    background,
                    tint,
                    artwork.r * opacity
                );
            }


            half4 frag(Varying i) : SV_Target
            {
                #if defined(CLIMB_BARK_DETAIL)
                    half4 art = tex2D(_MainTex, i.uv);
                    half alpha = art.a * _BarkTint0.a;
                    half3 detail = _BarkMode > .5 ? art.rgb : lerp(_BarkDark.rgb, _BarkLight.rgb, art.r);
                    return half4(detail * _BarkTint0.rgb * alpha, alpha);
                #elif defined(CLIMB_BARK_BLEND)
                    float u = i.uv.x;
                    float edge = saturate(min(u, 1-u) * 7);
                    float bend = .026 * sin(i.uv.y * 3 + _Seed);
                    float2 uvA = float2(u + bend + _BarkUV0.x, i.uv.y * _BarkUV0.y + frac(_Seed));
                    float2 uvB = float2(u + bend + _BarkUV1.x, i.uv.y * _BarkUV1.y + frac(_Seed));
                    half3 a = tex2D(_MainTex, uvA).rgb;
                    half3 b = tex2D(_NextBark, uvB).rgb;
                    if (_BarkMode > .5)
                    {
                        half shade = lerp(1, .65 + .35 * edge, _BarkShadeStrength);
                        a *= _BarkTint.rgb * shade;
                        b *= _BarkTint.rgb * shade;
                    }
                    else
                    {
                        float baseLight = .28 + .36 * edge + .17 * sin(u * 4);
                        float gain = _Detail * .82 * i.region.a;
                        a = lerp(_BarkDark.rgb, _BarkLight.rgb, saturate(baseLight + (a.r - .47) * gain * _BarkUV0.z));
                        b = lerp(_BarkDark.rgb, _BarkLight.rgb, saturate(baseLight + (b.r - .47) * gain * _BarkUV1.z));
                    }
                    float t = smoothstep(0, 1, i.blend);
                    return half4(lerp(a * _BarkTint0.rgb, b * _BarkTint1.rgb, t) * i.region.rgb, 1);
                #elif !defined(CLIMB_FOREST)

                    float u = i.uv.x;
                    float edge = saturate(min(u, 1-u) * 7);

                    float2 barkUV = float2(
                        u + .026 * sin(i.uv.y * 3 + _Seed),
                        i.uv.y + frac(_Seed)
                    );

                    half4 bark = tex2D(_MainTex, barkUV);

                    // Full-colour artist-created artwork.
                    if (_BarkMode > 0.5)
                    {
                        float shade = lerp(
                            1.0,
                            0.65 + 0.35 * edge,
                            _BarkShadeStrength
                        );

                        half3 color = bark.rgb * _BarkTint.rgb;

                        return half4(color * shade, 1);
                    }

                    // Original grayscale colour mapping.
                    float grain = bark.r;

                    float light = .28
                        + .36 * edge
                        + .17 * sin(u * 4)
                        + (grain - .47) * _Detail * .82;

                    return half4(
                        lerp(
                            _BarkDark.rgb,
                            _BarkLight.rgb,
                            saturate(light)
                        ),
                        1
                    );
                    #else

                        // Support the existing Inspector height preview.
                        float2 world = i.world;
                        world.y += _PreviewHeightOffset;

                        // Environmental progression
                        float canopy = smoothstep(
                            _Canopy.x,
                            max(_Canopy.x + 0.01, _Canopy.y),
                            world.y
                        );

                        float rise = saturate(
                            .5 + (world.y - _EyeY)
                            / (2 * max(1, _HalfView))
                        );

                        float beam = .5 + .5 * sin(
                            world.x * .65
                            + (world.y - _EyeY) * .24
                            + _EyeY * .025
                            + _Seed
                        );

                        // Sky palette
                        half3 sky = lerp(
                            _LowSky.rgb,
                            _HighSky.rgb,
                            canopy
                        );

                        sky = lerp(
                            sky * (1.0 - _SkyGradientStrength),
                            sky,
                            rise
                        );

                        // Atmospheric sunlight
                        float sunAmount = saturate(
                            (.05 + .19 * rise)
                            * (.45 + .55 * beam * beam)
                            * _SunStrength
                        );

                        sky = lerp(
                            sky,
                            _Sun.rgb,
                            sunAmount
                        );

                        float2 local = float2(world.x, world.y - _EyeY);
                        float forestVisibility;
                        sky = SkyBackdrop(sky, local, i.uv, rise, forestVisibility);

                        // Interpolate layer visibility by height.
                        float3 opacity = saturate(
                            lerp(
                                _LowerLayerOpacity.xyz,
                                _CanopyLayerOpacity.xyz,
                                canopy
                            )
                        );

                        opacity *= forestVisibility;

                        // Optional height-based forest palette.
                        float paletteBlend =
                            canopy * _CanopyPaletteEnabled;

                        half3 farTint = lerp(
                            _FarColor.rgb,
                            _CanopyFarColor.rgb,
                            paletteBlend
                        );

                        half3 middleTint = lerp(
                            _MidColor.rgb,
                            _CanopyMiddleColor.rgb,
                            paletteBlend
                        );

                        half3 nearTint = lerp(
                            _NearColor.rgb,
                            _CanopyNearColor.rgb,
                            paletteBlend
                        );

                        // Above the forest the active profile has zero canopy opacity.
                        // A uniform branch skips all three forest texture reads there.
                        bool drawForest = _EyeY - _HalfView - .03 < _Canopy.y
                            || any(_CanopyLayerOpacity.xyz > 0);
                        UNITY_BRANCH if (drawForest && opacity.x > 0.001)
                        {
                            half4 far = tex2D(_Far, layerUV(world, _Parallax.x, _Repeats.x, _Seed));
                            sky = BlendForestLayer(sky, far, farTint, _FarMode, opacity.x);
                        }

                        UNITY_BRANCH if (_AirWeights.x > 0 && _SceneryQuality >= 0.5) sky = Haze(sky, local);

                        UNITY_BRANCH if (drawForest)
                        {
                            if (opacity.y * _Density > 0.001)
                            {
                                half4 mid = tex2D(_Middle, layerUV(world, _Parallax.y, _Repeats.y, _Seed * .73 + .19));
                                sky = BlendForestLayer(sky, mid, middleTint, _MiddleMode, opacity.y * _Density);
                            }

                            float margin = smoothstep(_NearFade.x, max(_NearFade.x + .01, _NearFade.y), abs(world.x));
                            float nearAlpha = opacity.z * margin * _Density;
                            if (nearAlpha > 0.001)
                            {
                                half4 nearLayer = tex2D(_Near, layerUV(world, _Parallax.z, _Repeats.z, _Seed * .27 + .38));
                                sky = BlendForestLayer(sky, nearLayer, nearTint, _NearMode, nearAlpha);
                            }
                        }

                        UNITY_BRANCH if (_AirWeights.w > 0 && _SceneryQuality >= 0.5) sky = Motes(sky, local);

                        // Optional upper-screen darkening.
                        sky *= 1.0 - _TopShade * (1.0 - _SkyWeights.x)
                            * smoothstep(.86, 1.0, rise);

                        return half4(sky, 1);

                    #endif

            }
            ENDCG
        }
    }

    CustomEditor "TreeSceneryShaderGUI"

}
