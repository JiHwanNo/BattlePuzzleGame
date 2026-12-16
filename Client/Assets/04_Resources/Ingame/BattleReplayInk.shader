Shader "Puzzle/Battle Replay Ink"
{
    Properties
    {
        [PerRendererData] _MainTex ("재생 화면", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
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

            struct Vertex
            {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };
            struct Pixel
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 canvasPosition : TEXCOORD1;
                fixed alpha : COLOR;
            };
            sampler2D _MainTex;
            float4 _ClipRect;

            Pixel vert(Vertex input)
            {
                Pixel output;
                output.position = UnityObjectToClipPos(input.position);
                output.uv = input.uv;
                output.canvasPosition = input.position.xy;
                output.alpha = input.color.a;
                return output;
            }

            fixed4 frag(Pixel input) : SV_Target
            {
                half3 rgb = tex2D(_MainTex, input.uv).rgb;
                // 카메라에 합성된 블록 색을 그대로 표시하고 UI의 마스크만 투명도에 반영한다.
                fixed alpha = input.alpha;
                #ifdef UNITY_UI_CLIP_RECT
                    alpha *= UnityGet2DClipping(input.canvasPosition, _ClipRect);
                #endif
                return fixed4(rgb, alpha);
            }
            ENDCG
        }
    }
}
