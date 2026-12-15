Shader "ThreeBody/Foil/Union"
{
    Properties
    {
        _MainTex ("Projected relief",2D)="black"{}
        _FAppearance ("Texel / fusion / intensity",Vector)=(.01,.01,0,1)
    }
    SubShader
    {
        Tags {"Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent"}
        Cull Off ZWrite Off Lighting Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex SheetVertex
            #pragma fragment SheetPixel
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _FAppearance;
            struct Result { float4 pos:SV_POSITION;float2 uv:TEXCOORD0; };
            Result SheetVertex(appdata_base v)
            {
                Result o;
                o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord;
                return o;
            }
            half4 SheetPixel(Result i):SV_Target
            {
                half4 p=tex2D(_MainTex,i.uv);
                float2 s=min(_FAppearance.xy*3.3,max(.90*_FAppearance.xy,fwidth(i.uv)*.85));
                float2 ex=float2(s.x,0),ey=float2(0,s.y);
                float4 samples=float4(tex2D(_MainTex,i.uv+ex).a,tex2D(_MainTex,i.uv-ex).a,
                    tex2D(_MainTex,i.uv+ey).a,tex2D(_MainTex,i.uv-ey).a)*3;
                float high=max(max(samples.x,samples.y),max(samples.z,samples.w));
                float low=min(min(samples.x,samples.y),min(samples.z,samples.w));
                half cover=saturate(p.a*3);
                half inner=saturate(cover-low);
                half outer=saturate(high)*(1-cover);
                half edge=saturate(inner+outer);
                half3 fringe=lerp(half3(.36,.58,.88),half3(.73,.93,.98),saturate(.53+(samples.z-samples.w)*.56));
                half3 color=lerp(p.rgb,fringe,edge*_FAppearance.w*.9);
                half crossing=saturate(high-max(low,1))*smoothstep(.95,1.62,high);
                // There is no surviving second shell at interior boundaries.
                color=lerp(color,half3(.95,.79,.56),crossing*_FAppearance.z*.66);
                return half4(color,saturate(cover*.958+outer*.54));
            }
            ENDCG
        }
    }
}
