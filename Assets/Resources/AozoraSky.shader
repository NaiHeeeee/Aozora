// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

Shader "Hidden/Aozora/Sky"
{
    Properties
    {
        _Progress ("Cover", Range(0,1)) = 1
        _UnscaledTime ("Clock", Float) = 0
    }
    SubShader
    {
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment sky
            #pragma target 3.0
            #include "UnityCG.cginc"

            float _Progress, _UnscaledTime;

            float cloud(float2 uv, float height, float phase)
            {
                float x = frac(uv.x * 1.8 + phase);
                float y = uv.y - height;
                float a = length(float2(x - .48, y)) - .18;
                float b = length(float2(x - .28, y + .05)) - .16;
                float c = length(float2(x - .69, y + .06)) - .15;
                float d = length(float2(x - .90, y + .13)) - .17;
                return 1 - smoothstep(-.002, .002, min(y, min(min(a, b), min(c, d))));
            }

            float glint(float2 p, float width)
            {
                float2 d = abs(p) / width;
                float t = sqrt(d.x) + sqrt(d.y);
                return 1 - smoothstep(.85, 1.02, t);
            }

            half4 sky(v2f_img input) : SV_Target
            {
                float2 uv = input.uv;
                float time = _UnscaledTime;
                float drift = sin(time * .24) * .018;
                float2 skyPos = float2((uv.x - .5) * (_ScreenParams.x / _ScreenParams.y), uv.y);
                float3 blue = lerp(float3(.17, .50, .93), float3(.32, .83, 1), uv.x * .72 + (1 - uv.y) * .28);
                float3 rgb = lerp(float3(.87, .96, 1), blue, smoothstep(.08, 1.08, uv.y));
                float glow = saturate(1 - length(skyPos - float2(.47,.77)));
                rgb += float3(.39,.20,.04) * glow*glow;
                rgb = lerp(rgb, float3(.92,.98,1), .36 * cloud(uv, .15, .24 + drift));
                rgb = lerp(rgb, float3(.98,.997,1), .87 * cloud(uv, .055, .49 - drift));
                float stars = glint(skyPos - float2(.48,.78), .045 + .005*sin(1.8*time))
                            + glint(skyPos - float2(.42,.83), .015)
                            + glint(skyPos - float2(-.53,.68), .023 + .004*sin(2*time));
                rgb = lerp(rgb, float3(1,.96,.62), saturate(stars));
                float sweep = uv.x * .55 + (1 - uv.y) * .45;
                float alpha = smoothstep(sweep - .5, sweep + .5, _Progress * 2 - .5);
                return half4(GammaToLinearSpace(saturate(rgb)), alpha);
            }
            ENDCG
        }
    }
}
