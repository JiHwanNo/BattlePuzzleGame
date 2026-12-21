Shader "Puzzle/BoardFinish"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Mode ("Finish", Float) = 0
        _Low ("Shadow", Color) = (0.08,0.1,0.25,1)
        _High ("Light", Color) = (0.65,0.7,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Point { float4 position : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Pixel { float4 position : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            sampler2D _MainTex;
            half4 _Low, _High;
            half _Mode;
            Pixel vert(Point input)
            {
                Pixel output;
                output.position = UnityObjectToClipPos(input.position);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }
            half4 frag(Pixel input) : SV_Target
            {
                half4 ink = tex2D(_MainTex, input.uv);
                half2 p = input.uv - 0.5h;
                if (_Mode < 0.5h)
                {
                    // 정사각형과 육각형 모두 원래의 음영과 알파 윤곽을 보존한다.
                    half luma = dot(ink.rgb, half3(.23h, .68h, .09h));
                    ink.rgb = lerp(_Low.rgb, _High.rgb, saturate(luma * 1.45h));
                }
                else if (_Mode < 1.5h)
                {
                    half light = smoothstep(.24h, .42h, length(p));
                    ink.rgb = saturate(ink.rgb * 1.12h + half3(.095h,.08h,.13h) + light * .42h);
                }
                else
                {
                    half edge = abs(p.x + p.y * .56h);
                    half facet = step(.15h, edge) - step(.24h, edge);
                    half ridge = step(.27h, abs(p.x) + abs(p.y) * .78h);
                    ink.rgb = saturate(ink.rgb * half3(.84h,.95h,1.13h) + facet * .15h + ridge * .19h);
                }
                return ink * input.color;
            }
            ENDCG
        }
    }
}
