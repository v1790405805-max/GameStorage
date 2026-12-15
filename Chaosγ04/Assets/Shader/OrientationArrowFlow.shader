Shader "UI/OrientationArrowFlow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _ArrowFlow ("Arrow phase, width, strength", Vector) = (0,0,0,0)
        [HideInInspector] _ArrowGlow ("Arrow glow", Color) = (1,1,1,1)
        [HideInInspector] _ArrowBoundsY ("Sprite Y offset and inverse height", Vector) = (0,1,0,0)
        [HideInInspector] _ArrowOutlineColor ("Outline color", Color) = (0,0,0,1)
        [HideInInspector] _ArrowOutlineWidth ("Outline width in pixels", Float) = 0

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255

        _ColorMask ("Color Mask", Float) = 15

        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off

        ZTest Always

        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 texcoord  : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float4 _MainTex_ST;
            float4 _ArrowFlow;
            float4 _ArrowBoundsY;
            half4 _ArrowGlow;
            half4 _ArrowOutlineColor;
            float _ArrowOutlineWidth;

            half SamplePair(float2 uv, float2 offset)
            {
                return max(tex2D(_MainTex, uv + offset).a, tex2D(_MainTex, uv - offset).a);
            }

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);

                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);

                OUT.color = v.color * _Color;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                // Keep the sprite silhouette without tinting the configured colors green.
                half4 color = IN.color;
                half fill = tex2D(_MainTex, IN.texcoord).a + _TextureSampleAdd.a;
                // Local +Y runs from base to tip on all four rotated sprites.
                if (_ArrowFlow.z > 0.0)
                {
                    float y = (IN.texcoord.y - _ArrowBoundsY.x) * _ArrowBoundsY.y;
                    float width = max(_ArrowFlow.y, 0.001);
                    float center = lerp(-width, 1.0 + width, _ArrowFlow.x);
                    half band = 1.0 - smoothstep(0.0, width, abs(y - center));
                    // Preserve the chosen hue at the crest instead of adding the base tint.
                    half strength = _ArrowFlow.z;
                    half3 crest = _ArrowGlow.rgb * max(1.0, strength);
                    color.rgb = lerp(color.rgb, crest, band * saturate(strength));
                }

                // Screen-space offsets keep the stroke stable as the camera zooms.
                if (_ArrowOutlineWidth > 0.0)
                {
                    float2 uv = IN.texcoord;
                    float2 dx = ddx(uv) * _ArrowOutlineWidth;
                    float2 dy = ddy(uv) * _ArrowOutlineWidth;
                    half outer = max(SamplePair(uv, dx), SamplePair(uv, dy));
                    outer = max(outer, SamplePair(uv, (dx + dy) * 0.707107));
                    outer = max(outer, SamplePair(uv, (dx - dy) * 0.707107));
                    half stroke = max(outer - fill, 0.0) * _ArrowOutlineColor.a;
                    color.rgb = lerp(color.rgb, _ArrowOutlineColor.rgb, stroke / max(fill + stroke, 0.0001));
                    fill += stroke;
                }
                color.a *= fill;

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip (color.a - 0.001);
                #endif

                return color;
            }
            ENDCG
        }
    }
}
