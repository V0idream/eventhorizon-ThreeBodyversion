Shader "ReUI/Hangar/Planet"
{
    Properties
    {
        _Clouds ("Weather map", 2D) = "white" {}
        _Noise ("Surface variation", 2D) = "gray" {}
        _Drift ("High altitude wind", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Cull Back ZTest LEqual ZWrite On
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _Clouds, _Noise;
            float _Drift;
            struct io { float4 pos:SV_POSITION; float3 n:TEXCOORD0; float3 toEye:TEXCOORD1; float3 globe:TEXCOORD2; };
            io vert(appdata_base v)
            {
                io o; o.pos=UnityObjectToClipPos(v.vertex);
                o.n=UnityObjectToWorldNormal(v.normal);
                o.toEye=_WorldSpaceCameraPos-mul(unity_ObjectToWorld,v.vertex).xyz;
                o.globe=v.normal; return o;
            }
            fixed4 frag(io i):SV_Target
            {
                float3 n=normalize(i.n), v=normalize(i.toEye);
                float3 sun=normalize(float3(.24,.34,.95));
                float ndv=saturate(dot(n,v));
                float light=smoothstep(-.20,.66,dot(n,sun));
                float shimmer=pow(saturate(dot(reflect(-v,n),sun)),24.0);
                // Project from the permanently hidden side. A normal, unlike
                // longitude UVs, is unique at the visible pole and has no seam.
                float3 globe=normalize(i.globe);
                float2 uv=globe.xz*(2.63/max(.2,1.0+globe.y))+float2(.64,.34);
                float broad=tex2D(_Clouds,uv*.5+float2(.37,.12)).r;
                float grit=tex2D(_Noise,uv*1.8).r;
                float2 wind=uv*2+float2(_Drift+.064*(broad-.50),.07*broad+.012*grit);
                float cloud=tex2D(_Clouds,wind).r;
                float falloff=tex2D(_Clouds,wind*2.5+.22).r;
                float high=tex2D(_Clouds,wind*6.0+float2(.16,_Drift)).r;
                float bands=smoothstep(.47,.93,.48*cloud+.31*falloff+.21*high);
                float land=smoothstep(.51,.57,.36*broad+.5*falloff+.14*grit);
                float3 rock=lerp(float3(.023,.075,.136),float3(.14,.21,.246),land);
                float3 ground=rock*(.33+.72*light);
                ground+=float3(.51,.37,.25)*shimmer*(1-land*.68)*(.75+.25*grit);
                ground+=float3(.37,.43,.48)*bands*(.24+.76*light);
                ground+=float3(1,.43,.12)*smoothstep(.91,.99,grit)*land*(1-light)*.39;
                float air=pow(1.0-ndv,4.0);
                float dawn=exp2(-4.0*abs(v.x+.37));
                ground+=float3(.118,.31,.52)*air*(.51+.49*light);
                ground+=float3(.38,.61,.84)*pow(air,3.8);
                ground+=float3(.58,.38,.22)*dawn*air;
                return fixed4(ground,1);
            }
            ENDCG
        }
    }
}
