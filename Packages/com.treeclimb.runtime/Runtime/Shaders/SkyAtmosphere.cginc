#ifndef TREE_CLIMB_SKY_ATMOSPHERE
#define TREE_CLIMB_SKY_ATMOSPHERE

// =============================================================================
// Atmospheric Sky, Clouds, Distant Canopy Crown, Haze, and Floating Motes
// Included only by the CLIMB_FOREST variant of TreeScenery.shader.
//
// Coordinate spaces passed into functions below:
//   local  : (world.x, world.y - _EyeY), camera-relative world units
//   viewUV : [0..1] normalized viewport coordinates
//   rise   : [0..1] bottom-to-top vertical screen position
// =============================================================================

sampler2D _FarCloudTex, _NearCloudTex, _CrownTex;
float4 _SkyWeights; // x=gradient blend, y=deep sky blend, z=far cloud opacity, w=near cloud opacity
float4 _AirWeights; // x=haze opacity, y=distant crown opacity, z=sunlight glow/shafts, w=motes opacity
half4 _OpenHorizon, _OpenZenith, _HighHorizon, _HighZenith;
half4 _FarCloudTint, _NearCloudTint, _HazeTint, _GlowTint, _CrownTint, _MoteTint;
// CloudShape: x=width, y=aspect, z=density, w=artwork RGB tinting. CloudMotion: x=windX, y=parallaxY, zw=offset.
float4 _FarCloudShape, _NearCloudShape, _FarCloudMotion, _NearCloudMotion;
float4 _HazeShape, _HazeWind, _CrownShape, _CrownOffset, _Glow, _Shaft, _LightStrength, _Motes;

// Deterministic hash per grid cell returning [0..1]^3. Each cloud or mote stays inside its own cell.
float3 CellRandom(float2 cellId)
{
    float3 hash = frac(cellId.xyx * float3(.1031, .1030, .0973));
    hash += dot(hash, hash.yxz + 33.33);
    return frac((hash.xxy + hash.yzz) * hash.zyx);
}

// Renders one drifting parallax cloud layer tiled in jittered cells so sprites never clip across cell edges.
half3 Cloud(
    half3 sky,
    sampler2D artwork,
    float2 local,
    float salt,
    float4 shape,
    float4 motion,
    half3 tint,
    float opacity)
{
    float2 dimensions = float2(shape.x, shape.x / max(.05, shape.y));
    float2 cellSize = dimensions * float2(1.33, 2.45) / max(.05, shape.z);

    float2 driftOffset = float2(-_Time.y * motion.x, (_EyeY - _Canopy.x) * motion.y);
    float2 cellCoord = (local + driftOffset - motion.zw) / cellSize + float2(salt * .31, salt);

    float3 random = CellRandom(floor(cellCoord) + salt);
    float2 spriteSize = dimensions * lerp(.68, 1.18, random.z);
    float2 spriteCentre = spriteSize * .5 + random.xy * (cellSize - spriteSize);

    float2 uv = (frac(cellCoord) * cellSize - spriteCentre) / spriteSize + .5;

    if (random.x < .5)
    {
        uv.x = 1 - uv.x;
    }

    float2 insideCell = saturate(min(uv, 1 - uv) * 55);
    half4 cloud = tex2D(artwork, saturate(uv));
    half3 cloudColor = tint * lerp(half3(1, 1, 1), cloud.rgb, shape.w);

    return lerp(sky, cloudColor, opacity * cloud.a * insideCell.x * insideCell.y);
}

// Composites open-sky gradient, sun glow/shafts, far/near clouds, and distant canopy crown silhouette.
// Outputs forestVisibility [0..1] so upper forest trunks fade cleanly behind the textured canopy horizon.
half3 SkyBackdrop(half3 sky, float2 local, float2 viewUV, float rise, out float forestVisibility)
{
    forestVisibility = 1;


    // Open-sky and high-altitude sky gradient

    UNITY_BRANCH if (_SkyWeights.x > 0)
    {
        half3 horizon = lerp(_OpenHorizon.rgb, _HighHorizon.rgb, _SkyWeights.y);
        half3 zenith = lerp(_OpenZenith.rgb, _HighZenith.rgb, _SkyWeights.y);
        half3 targetSky = lerp(horizon, zenith, smoothstep(0, 1, rise));

        sky = lerp(sky, targetSky, _SkyWeights.x);
    }


    // Aspect-corrected sun glow and diagonal light shafts

    UNITY_BRANCH if (_AirWeights.z > 0)
    {
        float2 delta = viewUV - _Glow.xy;
        delta.x *= unity_OrthoParams.x / max(.001, unity_OrthoParams.y);

        float radius = max(.01, _Glow.z);
        float glow = 1 - smoothstep(radius * (1 - _Glow.w), radius, length(delta));

        float stripe = abs(frac(dot(delta, _Shaft.xy) * 4.7 + .05 * sin(_Time.y * .09)) - .5) * 2;
        float shaft = 1 - smoothstep(_Shaft.z * (1 - _Shaft.w), _Shaft.z, stripe);

        float lightWeight = saturate(
            _AirWeights.z *
            (glow * _LightStrength.x + shaft * _LightStrength.y * (.25 + .75 * rise))
        );

        sky = lerp(sky, _GlowTint.rgb, lightWeight);
    }


    // Parallax cloud layers (uniform-branched to skip texture reads when altitude opacity is zero)

    UNITY_BRANCH if (_SkyWeights.z > 0)
    {
        sky = Cloud(
            sky,
            _FarCloudTex,
            local,
            _Seed + 8.31,
            _FarCloudShape,
            _FarCloudMotion,
            _FarCloudTint.rgb,
            _SkyWeights.z
        );
    }

    UNITY_BRANCH if (_SkyWeights.w > 0)
    {
        sky = Cloud(
            sky,
            _NearCloudTex,
            local,
            _Seed + 54.76,
            _NearCloudShape,
            _NearCloudMotion,
            _NearCloudTint.rgb,
            _SkyWeights.w
        );
    }


    // Distant canopy crown silhouette (textured artwork or procedural ridge fallback)

    UNITY_BRANCH if (_AirWeights.y > 0)
    {
        float2 crownCoord = (local + float2(0, (_EyeY - _Canopy.x) * _CrownShape.y) - _CrownOffset.xy) / _CrownShape.x;
        float mask;
        half3 crownColor = _CrownTint.rgb;

        UNITY_BRANCH if (_CrownShape.z > .5)
        {
            float y = crownCoord.y * _CrownShape.w + .5;
            float2 uv = float2(crownCoord.x + .5, y);

            half4 crown = tex2D(_CrownTex, saturate(uv));
            float2 edge = smoothstep(0, .055, min(uv, 1 - uv));
            mask = crown.a * edge.x * edge.y;

            // Keep lower trunks in the mist and clear them above the horizon.
            forestVisibility -= _AirWeights.y * edge.x * smoothstep(.18, .57, y);
            crownColor = lerp(crown.rgb, crownColor, .30);
        }
        else
        {
            // Overlapping rounded crowns along an undulating distant ridge.
            float x = crownCoord.x + frac(_Seed);
            float ridge = .16 * sin(x * 3.1) + .075 * sin(x * 8.6);
            float crown = abs(frac(x * 2.9 + .09 * sin(x * 6)) * 2 - 1);
            float tuft = abs(frac(x * 8.3 + .14 * sin(x * 13)) * 2 - 1);

            ridge +=
                .095 * sqrt(saturate(1 - crown * crown)) +
                .026 * (1 - tuft * tuft) +
                .008 * sin(x * 62);

            mask = 1 - smoothstep(ridge - .006, ridge + .006, crownCoord.y);
        }

        sky = lerp(sky, crownColor, _AirWeights.y * mask);
    }

    return sky;
}

// Drifting sinusoidal mist bands layered between far and middle forest strips (skipped on Low quality).
half3 Haze(half3 sky, float2 local)
{
    float2 hazeCoord = (local + float2(0, (_EyeY - _Canopy.x) * .065) - _Time.y * _HazeWind.xy) / _HazeShape.z;
    float bands = .5 + .31 * sin(hazeCoord.y * 3.7 + .55 * sin(hazeCoord.x)) + .19 * sin(hazeCoord.x * 1.7 + hazeCoord.y * 2.2);
    float mist = smoothstep(1 - _HazeShape.x - _HazeShape.y, 1 - _HazeShape.x + _HazeShape.y, bands);
    return lerp(sky, _HazeTint.rgb, mist * _AirWeights.x);
}

// Cell-hashed floating pollen/dust motes with anti-aliased fwidth falloff (skipped on Low quality).
half3 Motes(half3 sky, float2 local)
{
    float2 moteCoord = (local + float2(0, (_EyeY - _Canopy.x) * .27) - _Time.y * _Motes.zw) / 2.6;
    float3 random = CellRandom(floor(moteCoord) + _Seed);
    float2 delta = (frac(moteCoord) - lerp(.17, .83, random.xy)) * 2.6;
    delta.y += .08 * sin(_Time.y * .7 + random.x * 6.28);
    delta.x += .4 * delta.y;
    delta.y *= .63;
    float radius = clamp(_Motes.x, .005, .16) * (.6 + .4 * random.y);
    float alpha = (1 - smoothstep(0, radius + fwidth(delta.x), length(delta))) * step(random.z, _Motes.y);
    return lerp(sky, _MoteTint.rgb, alpha * _AirWeights.w);
}
#endif

