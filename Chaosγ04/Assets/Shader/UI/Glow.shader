Shader "Custom/UI/Glow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}

        [Header(Ripple)]
        [HDR] _GlowColor ("Glow Color (HDR)", Color) = (0.35, 1.8, 2.4, 1)
        _GlowIntensity ("Glow Intensity", Range(0, 8)) = 2.4
        _RippleSpeed ("Ripple Speed", Range(0, 4)) = 0.8
        _RippleWidth ("Ripple Width", Range(0.002, 0.08)) = 0.018
        _MinVisibility ("Minimum Visibility", Range(0, 1)) = 0.3

        [HideInInspector]
        _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector]
        _Stencil ("Stencil ID", Float) = 0
        [HideInInspector]
        _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector]
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector]
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector]
        _ColorMask ("Color Mask", Float) = 15

        [HideInInspector]
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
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
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Glow"

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;

            float4 _GlowColor;
            float _GlowIntensity;
            float _RippleSpeed;
            float _RippleWidth;
            float _MinVisibility;

            v2f vert(appdata_t input)
            {
                v2f output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.worldPosition = input.vertex;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.texcoord = TRANSFORM_TEX(input.texcoord, _MainTex);
                output.color = input.color;
                return output;
            }

            fixed4 frag(v2f input) : SV_Target
            {
                half4 texColor = tex2D(_MainTex, input.texcoord) + _TextureSampleAdd;
                half sourceAlpha = texColor.a * input.color.a;

                float time = _Time.y;

                float ripplePhase = frac(time * _RippleSpeed);
                float rippleFadeWidth = saturate(_RippleWidth / 0.08);

                // Use one shared phase for the whole sprite so the outline pulses synchronously.
                float rippleFadeIn = smoothstep(0.0, rippleFadeWidth, ripplePhase);
                float rippleFadeOut = 1.0 - smoothstep(
                    1.0 - rippleFadeWidth,
                    1.0,
                    ripplePhase
                );
                float ripplePulse = rippleFadeIn * rippleFadeOut;
                float rippleVisibility = lerp(_MinVisibility, 1.0, ripplePulse);

                half3 emission = _GlowColor.rgb * rippleVisibility * _GlowIntensity;
                half4 color = half4(emission, sourceAlpha * rippleVisibility);

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(input.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                return color;
            }
            ENDCG
        }
    }

    Fallback "UI/Default"
}
