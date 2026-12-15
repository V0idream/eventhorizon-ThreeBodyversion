Shader "ThreeBody/ModWeaponGlow"
{
    Properties { _MainTex("Texture",2D)="white"{} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off Lighting Off Blend SrcAlpha One
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct input { float4 vertex:POSITION;float4 color:COLOR;float2 uv:TEXCOORD0; };
            struct v2f { float4 pos:SV_POSITION;float4 color:COLOR;float2 uv:TEXCOORD0; };
            v2f vert(input v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.color=v.color;o.uv=v.uv;return o;}
            fixed4 frag(v2f i):SV_Target
            {
                float cross=abs(i.uv.y*2-1);
                float softness=exp2(-cross*cross*5)*(1-smoothstep(.6,1,cross));
                return float4(i.color.rgb,i.color.a*softness);
            }
            ENDCG
        }
    }
}
