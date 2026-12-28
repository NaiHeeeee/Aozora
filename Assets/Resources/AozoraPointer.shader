// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

Shader "Hidden/Aozora/Pointer"
{
    Properties
    {
        _Scale ("Scale", Float) = 1
        _Halo ("Halo", Float) = 1
        _Age ("Progress", Float) = 0
        _Arcs ("Directions", Vector) = (1,0,-1,0)
    }
    SubShader
    {
        Tags { "Queue" = "Overlay" "RenderType" = "Transparent" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            float _Scale;
            float _Halo, _Age;
            float4 _Arcs;

            struct AppData
            {
                float4 pos : POSITION;
                float4 tint : COLOR;
                float3 shape : TEXCOORD0;
                float3 span : TEXCOORD1;
                float2 radii : TEXCOORD2;
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float4 tint : COLOR;
                float4 shape : TEXCOORD0;
                float4 stroke : TEXCOORD1;
            };

            Varyings vert(AppData input)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(input.pos);
                o.shape = float4(input.shape, input.span.x);
                o.stroke = float4(input.span.yz, input.radii);
                o.tint = input.tint;
                #ifndef UNITY_COLORSPACE_GAMMA
                    o.tint.rgb = GammaToLinearSpace(o.tint.rgb);
                #endif
                return o;
            }

            // A segment contributes the integral of a smooth kernel between its
            // endpoints. Adjacent pieces of a straight line sum to a continuous glow.
            half4 ribbon(float4 shape, float4 stroke)
            {
                float along = shape.x;
                float offset = abs(shape.y);
                float span = shape.w;
                float u = saturate(along / span);
                float t = lerp(stroke.x, stroke.y, u);
                float radius = lerp(stroke.z, stroke.w, u);

                float shift = .042 * saturate((radius - .8) / 1.18);
                float green = pow(saturate((.625 + shift - t) / .43), 1.7);
                float blue = pow(saturate((.806 + shift - t) / .435), 3.2) * saturate((.686 - t) / .06);
                float3 tint = GammaToLinearSpace(float3(0, green, blue));

                bool head = stroke.x == 0;
                float edge = length(float2(offset, head ? min(along, 0) : 0)) - radius;
                float coverage = saturate(.5 - edge / max(1, fwidth(edge)));
                coverage += .13 * coverage * (1 - coverage);
                float start = head ? 1 : smoothstep(-1, 1, along);
                float core = GammaToLinearSpace(coverage.xxx).r * (start - smoothstep(-1, 1, along - span));

                float3 width = float3(4, 12, 48);
                float3 weight = smoothstep(-width, width, along) - smoothstep(-width, width, along - span);
                float d = max(0, offset - 3.5);
                float light = .17 * pow(saturate(1.75 - offset * .5), 1.55) * weight.x;
                light += .04 * exp2(-d / 3.8) * weight.y + .012 * exp2(-d / 14.5) * weight.z;
                float intensity = .47 + 3.62 * smoothstep(.89, 2.29, radius);
                float bloom = light * intensity * smoothstep(.3, 1, tint.b) * (1 - smoothstep(64, 88, offset));
                return half4(tint * saturate(radius * 2) * (core + _Halo * bloom), 0);
            }

            half4 spark(float2 p, float size, float4 tint)
            {
                float edge = max(-p.y, .8660254 * abs(p.x) + .5 * p.y) - size;
                float alpha = saturate(.5 - edge / max(1, fwidth(edge)));
                float d = max(0, length(p) - size);
                float light = .24 * exp2(-d / (3.5 * sqrt(_Scale))) * saturate(size / 3);
                return half4(tint.rgb * tint.a * (alpha + _Halo * light), 0);
            }

            half4 pulse(float2 p, float radius, float4 tint)
            {
                float r = length(p);
                float edge = r - radius;
                float alpha = tint.a * saturate(.5 - edge / max(1, fwidth(edge)));
                float3 disk = saturate(tint.rgb * float3(2, 1.97, 2));
                float d = max(0, edge);
                float falloff = .26 * exp2(-d / 3.9) + .068 * sqrt(_Scale) * exp2(-d / 16);
                falloff += .67 * smoothstep(0, 18, -edge);
                float3 halo = tint.a * disk * float3(1.115, 1, 1) * falloff;

                float2 dir = p / max(r, .001);
                float remaining = saturate((1 - _Age) / .8);
                float reach = smoothstep(0, .2, _Age) * remaining * remaining;
                float cut = cos(1.95 * reach);
                float2 alignment = float2(dot(dir, _Arcs.xy), dot(dir, _Arcs.zw));
                float2 taper = saturate((alignment - cut) / max(.001, 1 - cut));
                float orbit = 49.8 - 28.8 * pow(saturate(1 - _Age), 3.4);
                float2 radial = abs(r - (orbit + float2(-.7, .9)) * _Scale);
                float2 lines = saturate(.5 + (.95 + _Age) * _Scale * sqrt(taper) - radial);
                float2 masks = smoothstep(0, .4, taper) * saturate(reach * 5);
                float rim = max(lines.x * masks.x, lines.y * masks.y);
                float3 color = lerp(float3(.075, 1, 1), float3(0, .56, 1), _Age);
                halo += .08 * color * dot(masks, exp2(-radial / 2.8));
                float3 rgb = lerp(disk * alpha, color, rim) + _Halo * halo;
                return half4(rgb, lerp(alpha, 1, rim));
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 s = input.shape.xyz;
                if (s.z > 0) return pulse(s.xy, s.z, input.tint);
                if (s.z < 0) return spark(s.xy, -s.z, input.tint);
                return ribbon(input.shape, input.stroke);
            }
            ENDCG
        }
    }
}
