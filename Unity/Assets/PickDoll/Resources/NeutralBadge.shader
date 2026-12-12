Shader "PickDoll/UI/Neutral Badge"
{
    Properties
    {
        [PerRendererData] _MainTex ("Badge", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct Vertex { float4 position : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct Interpolator
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 localPosition : TEXCOORD1;
                fixed4 color : COLOR;
            };
            sampler2D _MainTex;
            float4 _ClipRect;

            Interpolator vert(Vertex input)
            {
                Interpolator output;
                output.position = UnityObjectToClipPos(input.position);
                output.uv = input.uv;
                output.localPosition = input.position.xy;
                output.color = input.color;
                return output;
            }

            fixed4 frag(Interpolator input) : SV_Target
            {
                fixed4 badge = tex2D(_MainTex, input.uv);
                fixed gray = dot(badge.rgb, fixed3(.2126, .7152, .0722));
                fixed4 result = fixed4(gray, gray, gray, badge.a) * input.color;
                #ifdef UNITY_UI_CLIP_RECT
                result.a *= UnityGet2DClipping(input.localPosition, _ClipRect);
                #endif
                return result;
            }
            ENDCG
        }
    }
}
