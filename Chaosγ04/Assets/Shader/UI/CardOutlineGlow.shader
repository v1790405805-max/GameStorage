Shader "Custom/UI/CardOutlineGlow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}

        [Header(Playable Ripple)]
        [HDR] _GlowColor ("Glow Color (HDR)", Color) = (0.35, 1.8, 2.4, 1)
        _GlowIntensity ("Glow Intensity", Range(0, 8)) = 2.4
        _RippleSpeed ("Ripple Speed", Range(0, 4)) = 0.8
        _RippleWidth ("Ripple Width", Range(0.002, 0.08)) = 0.018

        [Header(Card Shape)]
        _TopRightCornerCut ("Top Right Corner Cut", Range(0, 0.2)) = 0.055
        _CornerCutAngle ("Corner Cut Angle (Degrees)", Range(1, 89)) = 45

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
            Name "CardOutlineGlow"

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

            static const float CARD_ASPECT = 0.6;
            static const float RIPPLE_TRAVEL_RANGE = 0.06;
            static const float CHAMFER_45_DIAGONAL = 1.41421356;

            float4 _GlowColor;
            float _GlowIntensity;
            float _RippleSpeed;
            float _RippleWidth;
            float _TopRightCornerCut;
            float _CornerCutAngle;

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

            float SegmentDistance(float2 samplePosition, float2 segmentStart, float2 segmentEnd)
            {
                float2 edge = segmentEnd - segmentStart;
                float2 positionOffset = samplePosition - segmentStart;
                float projection = saturate(dot(positionOffset, edge) / max(dot(edge, edge), 0.0001));
                return length(positionOffset - edge * projection);
            }

            float TopRightChamferDistance(
                float2 uv,
                float aspect,
                float cornerCut,
                float cornerCutAngle
            )
            {
                float2 halfSize = float2(aspect * 0.5, 0.5);
                float2 centeredPosition = (uv - 0.5) * float2(aspect, 1.0);
                float angleRadians = radians(clamp(cornerCutAngle, 1.0, 89.0));
                float cutLength = max(cornerCut, 0.0) * CHAMFER_45_DIAGONAL;
                float cutX = cutLength * cos(angleRadians);
                float cutY = cutLength * sin(angleRadians);

                float cutScale = min(
                    1.0,
                    min(
                        (halfSize.x * 0.98) / max(cutX, 0.0001),
                        (halfSize.y * 0.98) / max(cutY, 0.0001)
                    )
                );
                cutX = max(cutX * cutScale, 0.0001);
                cutY = max(cutY * cutScale, 0.0001);

                float2 bottomLeft = float2(-halfSize.x, -halfSize.y);
                float2 bottomRight = float2(halfSize.x, -halfSize.y);
                float2 rightUpper = float2(halfSize.x, halfSize.y - cutY);
                float2 topChamfer = float2(halfSize.x - cutX, halfSize.y);
                float2 topLeft = float2(-halfSize.x, halfSize.y);

                float distanceToBottom = SegmentDistance(centeredPosition, bottomLeft, bottomRight);
                float distanceToRight = SegmentDistance(centeredPosition, bottomRight, rightUpper);
                float distanceToChamfer = SegmentDistance(centeredPosition, rightUpper, topChamfer);
                float distanceToTop = SegmentDistance(centeredPosition, topChamfer, topLeft);
                float distanceToLeft = SegmentDistance(centeredPosition, topLeft, bottomLeft);
                float distanceToEdge = min(
                    min(distanceToBottom, distanceToRight),
                    min(min(distanceToChamfer, distanceToTop), distanceToLeft)
                );

                bool insideRectangle = centeredPosition.x >= -halfSize.x
                    && centeredPosition.x <= halfSize.x
                    && centeredPosition.y >= -halfSize.y
                    && centeredPosition.y <= halfSize.y;
                float chamferCoordinate =
                    (centeredPosition.x - topChamfer.x) / cutX
                    + (centeredPosition.y - rightUpper.y) / cutY;
                bool cutByChamfer = chamferCoordinate > 1.0;
                return insideRectangle && !cutByChamfer ? -distanceToEdge : distanceToEdge;
            }

            fixed4 frag(v2f input) : SV_Target
            {
                half4 texColor = tex2D(_MainTex, input.texcoord) + _TextureSampleAdd;
                half sourceAlpha = texColor.a * input.color.a;

                float signedDistance = TopRightChamferDistance(
                    input.texcoord,
                    CARD_ASPECT,
                    _TopRightCornerCut,
                    _CornerCutAngle
                );
                float time = _Time.y;

                // The ripple front travels from the inner side of the border toward the outside.
                float ripplePhase = frac(time * _RippleSpeed);
                float rippleEnd = RIPPLE_TRAVEL_RANGE * 0.22;
                float rippleFront = lerp(-RIPPLE_TRAVEL_RANGE, rippleEnd, ripplePhase);
                float rippleDistance = abs(signedDistance - rippleFront);
                float safeRippleWidth = max(_RippleWidth, 0.0001);
                float ripple = saturate(1.0 - rippleDistance / safeRippleWidth);
                ripple = ripple * ripple * (3.0 - 2.0 * ripple);

                float rippleFadeIn = smoothstep(0.0, 0.08, ripplePhase);
                float rippleFadeOut = 1.0 - smoothstep(0.72, 1.0, ripplePhase);
                float rippleVisibility = ripple * rippleFadeIn * rippleFadeOut;

                half3 emission = _GlowColor.rgb * rippleVisibility
                    * _GlowIntensity;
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
