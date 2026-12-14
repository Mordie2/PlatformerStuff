Shader "TreeClimb/Tree Scenery"
{

Properties
{
    [HideInInspector] _BarkDst ("Destination Blend", Float) = 0
    [HideInInspector] _BarkZWrite ("Depth Write", Float) = 1
    [HideInInspector] _NextBark ("Adjacent Bark", 2D) = "gray" {}
    [HideInInspector] _BaseBark ("Base Bark", 2D) = "gray" {}
    [HideInInspector] _BarkBlendParams ("Bark Blend Params", Vector) = (0.65, 0.65, 1, 0)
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
            // =========================================================================
            // TreeClimb Scenery Shader
            // Four local variants selected per material by ClimbEnvironment:
            //   (default)         : Single-texture procedural trunk bark strip
            //   CLIMB_BARK_BLEND  : Banded bark texture variation + optional Continuous Grain
            //   CLIMB_BARK_DETAIL : Transparent bark surface overlays (knots, moss, lichen)
            //   CLIMB_FOREST      : Fullscreen sky, atmosphere (SkyAtmosphere.cginc), & 3 parallax forest layers
            //
            // Quality tiers (_SceneryQuality):
            //   0 (Low)          : Skips forest UV wave distortion, atmospheric haze, and pollen motes.
            //   1..2 (Med/High)  : Full atmospheric effects (bark variation & details enabled by C#).
            // =========================================================================

            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local __ CLIMB_FOREST CLIMB_BARK_BLEND CLIMB_BARK_DETAIL
            #pragma target 3.0 CLIMB_FOREST
            #include "UnityCG.cginc"

            struct Input
            {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
                #ifdef CLIMB_BARK_BLEND
                // Per-vertex height-region modulation: rgb = region tint, a = region grain multiplier.
                float4 colour : COLOR;
                #endif
            };

            struct Varying
            {
                float4 position : SV_POSITION;
                // CLIMB_FOREST: viewport UV [0..1]. Bark strips: x = across trunk [0..1], y = worldY / repeatHeight.
                float2 uv : TEXCOORD0;
                // World-space XY of vertex before _PreviewHeightOffset.
                float2 world : TEXCOORD1;
                #ifdef CLIMB_BARK_BLEND
                float4 region : TEXCOORD2;
                // Unclamped linear transition progress across the band's blend region: (y - bandStartY) / blendLength.
                float blend : TEXCOORD3;
                #endif
            };

            // --- Bark Variation Uniforms (populated via MaterialPropertyBlock per band) ---
            // _BarkUV0 / _BarkUV1: x = horizontalShift, y = 1/verticalRepeat, z = grainMultiplier, w = bandMidpointV
            // _BarkFade          : x = bandStartWorldY, y = 1/blendLength
            // _BarkBlendParams   : x = transitionSoftness, y = organicBoundaryStrength, z = noiseScale, w = continuousBaseGrainStrength
            sampler2D _NextBark, _BaseBark;
            float4 _BarkUV0, _BarkUV1, _BarkFade, _BarkBlendParams;
            half4 _BarkTint0, _BarkTint1;

            // --- Shared Bark & Forest Uniforms ---
            sampler2D _MainTex, _Far, _Middle, _Near;
            float _BarkMode, _FarMode, _MiddleMode, _NearMode;
            float _BarkShadeStrength, _ForestTintStrength, _PreviewHeightOffset, _SceneryQuality;
            float4 _LowerLayerOpacity, _CanopyLayerOpacity;
            float _CanopyPaletteEnabled;
            half4 _CanopyFarColor, _CanopyMiddleColor, _CanopyNearColor;
            float _SunStrength, _TopShade, _SkyGradientStrength, _UVBend;
            float4 _NearFade;
            half4 _BarkTint;
            float _EyeY, _HalfView, _Detail, _Density, _Seed;
            float4 _Parallax, _Repeats, _Canopy;
            half4 _LowSky, _HighSky, _Sun, _FarColor, _MidColor, _NearColor, _BarkDark, _BarkLight;

            #ifdef CLIMB_FOREST
            #include "SkyAtmosphere.cginc"
            #endif

            // --- Vertex Shader ---

            Varying vert(Input v)
            {
                Varying o;
                o.position = UnityObjectToClipPos(v.position);
                o.world = mul(unity_ObjectToWorld, v.position).xy;
                #ifdef CLIMB_FOREST
                // Fullscreen quad vertices span [-1..1]; remap to viewport UV [0..1].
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

            // --- Forest Parallax Helpers ---

            // Computes world-anchored parallax UV for a forest backdrop layer with optional sinusoidal wave sway.
            float2 layerUV(float2 world, float parallax, float repeatY, float phase)
            {
                float repeat = max(2.0, repeatY);
                float y = (world.y - _EyeY + _EyeY * parallax) / repeat;
                float distortion = _SceneryQuality >= 0.5
                    ? _UVBend * sin(y * 2.7 + phase)
                    : 0.0;
                float x = world.x / (repeat * .75) + phase + distortion;
                return float2(x, y + phase);
            }

            half3 BlendForestLayer(half3 background, half4 artwork, half3 tint, float mode, float opacity)
            {
                // Full-colour RGBA artwork.
                if (mode > 0.5)
                {
                    half3 artworkColor = lerp(artwork.rgb, artwork.rgb * tint, _ForestTintStrength);
                    return lerp(background, artworkColor, saturate(artwork.a * opacity));
                }

                // Original grayscale mask.
                return lerp(background, tint, artwork.r * opacity);
            }

            // --- Fragment Shader ---

            half4 frag(Varying i) : SV_Target
            {
                #if defined(CLIMB_BARK_DETAIL)
                    // Premultiplied-alpha detail overlay (knots, moss, lichen) drawn on top of trunk strips.

                    half4 art = tex2D(_MainTex, i.uv);
                    half alpha = art.a * _BarkTint0.a;

                    half3 detail =
                        _BarkMode > .5
                            ? art.rgb
                            : lerp(_BarkDark.rgb, _BarkLight.rgb, art.r);

                    return half4(detail * _BarkTint0.rgb * alpha, alpha);

                #elif defined(CLIMB_BARK_BLEND)
                    // Coordinate setup and cylindrical edge darkening

                    float u = i.uv.x;
                    float edge = saturate(min(u, 1.0 - u) * 7.0);
                    float bend = 0.026 * sin(i.uv.y * 3.0 + _Seed);
                    float seedFrac = frac(_Seed);


                    // Linear and quintic blend progress across the band transition

                    float linearBlend = saturate(i.blend);
                    float smoothBlend =
                        linearBlend * linearBlend * linearBlend *
                        (linearBlend * (linearBlend * 6.0 - 15.0) + 10.0);


                    // Keep vertical grooves aligned for modest horizontal jitter, releasing gracefully
                    // if an offset jump would cause noticeable diagonal shear over a short blend.

                    float horizontalDelta = _BarkUV1.x - _BarkUV0.x;
                    float grooveFlowAmount = saturate(1.0 - max(0.0, abs(horizontalDelta) * _BarkFade.y - 0.012) / 0.018);

                    float uA = u + bend + _BarkUV0.x + horizontalDelta * smoothBlend * grooveFlowAmount;
                    float uB = u + bend + _BarkUV1.x - horizontalDelta * (1.0 - smoothBlend) * grooveFlowAmount;

                    // Height-anchored vertical UV keeps neighbouring tiles phase-aligned at all altitudes.
                    float vA = (i.uv.y - _BarkUV0.w) * _BarkUV0.y + frac(_BarkUV0.w) + seedFrac;
                    float vB = (i.uv.y - _BarkUV1.w) * _BarkUV1.y + frac(_BarkUV1.w) + seedFrac;


                    // Sample adjacent band textures

                    half3 texA = tex2D(_MainTex, float2(uA, vA)).rgb;
                    half3 texB = tex2D(_NextBark, float2(uB, vB)).rgb;


                    // World-space vertically elongated organic mask + grain-aligned bias.
                    // Strictly reaches 0 at i.blend <= 0 and 1 at i.blend >= 1 for seam-free boundaries.

                    float softness = clamp(_BarkBlendParams.x, 0.15, 1.0);
                    float organic = saturate(_BarkBlendParams.y);
                    float noiseY = i.uv.y * max(0.1, _BarkBlendParams.z);

                    float wave =
                        0.55 * sin(u * 12.5663706 + noiseY * 0.9 + _Seed * 1.7) +
                        0.30 * sin(u * 31.4159265 - noiseY * 1.4 + _Seed * 3.1) +
                        0.15 * cos(u * 56.5486678 + noiseY * 2.3 + _Seed * 0.6);

                    float grainA = _BarkMode > 0.5 ? dot(texA, half3(0.299, 0.587, 0.114)) : texA.r;
                    float grainB = _BarkMode > 0.5 ? dot(texB, half3(0.299, 0.587, 0.114)) : texB.r;

                    float grainBias = clamp((grainB - grainA) * 1.6, -1.0, 1.0);
                    float organicMask = clamp(wave * 0.65 + grainBias * 0.35, -1.0, 1.0);

                    float localSpan = max(0.15, (1.0 - 0.70 * organic) * softness);
                    float localStart = (1.0 - localSpan) * (0.5 - 0.5 * organicMask * organic);
                    float localProgress = saturate((linearBlend - localStart) / localSpan);

                    float blendWeight =
                        localProgress * localProgress * localProgress *
                        (localProgress * (localProgress * 6.0 - 15.0) + 10.0);


                    // Colour mapping, Continuous Grain anchoring, and final output

                    half baseWeight = saturate(_BarkBlendParams.w);

                    if (_BarkMode > 0.5)
                    {
                        half shade = lerp(1.0, 0.65 + 0.35 * edge, _BarkShadeStrength);
                        half3 colA = texA * _BarkTint.rgb * shade;
                        half3 colB = texB * _BarkTint.rgb * shade;

                        half3 blended = lerp(colA * _BarkTint0.rgb, colB * _BarkTint1.rgb, blendWeight);

                        UNITY_BRANCH if (baseWeight > 0.001)
                        {
                            half3 baseCol =
                                tex2D(_BaseBark, float2(u + bend, i.uv.y + seedFrac)).rgb *
                                _BarkTint.rgb *
                                shade;

                            half3 tintMix = lerp(_BarkTint0.rgb, _BarkTint1.rgb, blendWeight);
                            blended = lerp(blended, baseCol * tintMix, baseWeight);
                        }

                        return half4(blended * i.region.rgb, 1.0);
                    }
                    else
                    {
                        float baseLight = 0.28 + 0.36 * edge + 0.17 * sin(u * 4.0);
                        float gain = _Detail * 0.82 * i.region.a;

                        UNITY_BRANCH if (baseWeight > 0.001)
                        {
                            half baseGrain = tex2D(_BaseBark, float2(u + bend, i.uv.y + seedFrac)).r;

                            float variationDeviation = lerp(
                                (texA.r - 0.47) * _BarkUV0.z,
                                (texB.r - 0.47) * _BarkUV1.z,
                                blendWeight
                            );

                            float baseDeviation = baseGrain - 0.47;

                            // Slight contrast boost compensates for variance averaging when mixing two grain signals.
                            float contrastBoost = 1.0 + 0.55 * baseWeight * (1.0 - baseWeight);
                            float combinedDeviation = lerp(variationDeviation, baseDeviation, baseWeight) * contrastBoost;

                            half3 shaded = lerp(_BarkDark.rgb, _BarkLight.rgb, saturate(baseLight + combinedDeviation * gain));
                            half3 tintMix = lerp(_BarkTint0.rgb, _BarkTint1.rgb, blendWeight);

                            return half4(shaded * tintMix * i.region.rgb, 1.0);
                        }

                        half3 bandA = lerp(_BarkDark.rgb, _BarkLight.rgb, saturate(baseLight + (texA.r - 0.47) * gain * _BarkUV0.z));
                        half3 bandB = lerp(_BarkDark.rgb, _BarkLight.rgb, saturate(baseLight + (texB.r - 0.47) * gain * _BarkUV1.z));

                        return half4(lerp(bandA * _BarkTint0.rgb, bandB * _BarkTint1.rgb, blendWeight) * i.region.rgb, 1.0);
                    }

                #elif !defined(CLIMB_FOREST)
                    // Default single-texture trunk bark strip (Low quality or bark variation disabled)

                    float u = i.uv.x;
                    float edge = saturate(min(u, 1 - u) * 7);

                    float2 barkUV = float2(
                        u + .026 * sin(i.uv.y * 3 + _Seed),
                        i.uv.y + frac(_Seed)
                    );

                    half4 bark = tex2D(_MainTex, barkUV);


                    // Full-colour artist-created artwork

                    if (_BarkMode > 0.5)
                    {
                        float shade = lerp(1.0, 0.65 + 0.35 * edge, _BarkShadeStrength);
                        half3 color = bark.rgb * _BarkTint.rgb;

                        return half4(color * shade, 1);
                    }


                    // Original grayscale colour mapping

                    float grain = bark.r;
                    float light = .28 + .36 * edge + .17 * sin(u * 4) + (grain - .47) * _Detail * .82;

                    return half4(lerp(_BarkDark.rgb, _BarkLight.rgb, saturate(light)), 1);

                #else
                    // World coordinates and environmental height progression

                    float2 world = i.world;
                    world.y += _PreviewHeightOffset;

                    float canopy = smoothstep(_Canopy.x, max(_Canopy.x + 0.01, _Canopy.y), world.y);
                    float rise = saturate(.5 + (world.y - _EyeY) / (2 * max(1, _HalfView)));
                    float beam = .5 + .5 * sin(world.x * .65 + (world.y - _EyeY) * .24 + _EyeY * .025 + _Seed);


                    // Sky palette and directional sunlight glow

                    half3 sky = lerp(_LowSky.rgb, _HighSky.rgb, canopy);
                    sky = lerp(sky * (1.0 - _SkyGradientStrength), sky, rise);

                    float sunAmount = saturate((.05 + .19 * rise) * (.45 + .55 * beam * beam) * _SunStrength);
                    sky = lerp(sky, _Sun.rgb, sunAmount);


                    // Atmospheric sky backdrop (clouds, glow/shafts, distant canopy crown)

                    float2 local = float2(world.x, world.y - _EyeY);
                    float forestVisibility;
                    sky = SkyBackdrop(sky, local, i.uv, rise, forestVisibility);


                    // Forest layer opacity and optional canopy palette shift

                    float3 opacity = saturate(lerp(_LowerLayerOpacity.xyz, _CanopyLayerOpacity.xyz, canopy));
                    opacity *= forestVisibility;

                    float paletteBlend = canopy * _CanopyPaletteEnabled;
                    half3 farTint = lerp(_FarColor.rgb, _CanopyFarColor.rgb, paletteBlend);
                    half3 middleTint = lerp(_MidColor.rgb, _CanopyMiddleColor.rgb, paletteBlend);
                    half3 nearTint = lerp(_NearColor.rgb, _CanopyNearColor.rgb, paletteBlend);


                    // Above the forest the active profile has zero canopy opacity.
                    // A uniform branch skips all three forest texture reads there.

                    bool drawForest = _EyeY - _HalfView - .03 < _Canopy.y || any(_CanopyLayerOpacity.xyz > 0);

                    UNITY_BRANCH if (drawForest && opacity.x > 0.001)
                    {
                        half4 farLayer = tex2D(_Far, layerUV(world, _Parallax.x, _Repeats.x, _Seed));
                        sky = BlendForestLayer(sky, farLayer, farTint, _FarMode, opacity.x);
                    }

                    UNITY_BRANCH if (_AirWeights.x > 0 && _SceneryQuality >= 0.5)
                    {
                        sky = Haze(sky, local);
                    }

                    UNITY_BRANCH if (drawForest)
                    {
                        if (opacity.y * _Density > 0.001)
                        {
                            half4 midLayer = tex2D(_Middle, layerUV(world, _Parallax.y, _Repeats.y, _Seed * .73 + .19));
                            sky = BlendForestLayer(sky, midLayer, middleTint, _MiddleMode, opacity.y * _Density);
                        }

                        // Fade near leaves out along the central climbing corridor (_NearFade.x..y).
                        float margin = smoothstep(_NearFade.x, max(_NearFade.x + .01, _NearFade.y), abs(world.x));
                        float nearAlpha = opacity.z * margin * _Density;

                        if (nearAlpha > 0.001)
                        {
                            half4 nearLayer = tex2D(_Near, layerUV(world, _Parallax.z, _Repeats.z, _Seed * .27 + .38));
                            sky = BlendForestLayer(sky, nearLayer, nearTint, _NearMode, nearAlpha);
                        }
                    }


                    // Floating motes and upper-screen shading

                    UNITY_BRANCH if (_AirWeights.w > 0 && _SceneryQuality >= 0.5)
                    {
                        sky = Motes(sky, local);
                    }

                    sky *= 1.0 - _TopShade * (1.0 - _SkyWeights.x) * smoothstep(.86, 1.0, rise);

                    return half4(sky, 1);
                #endif
            }
            ENDCG
        }
    }

    CustomEditor "TreeSceneryShaderGUI"

}
