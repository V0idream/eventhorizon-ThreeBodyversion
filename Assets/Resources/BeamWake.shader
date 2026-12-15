Shader "ThreeBody/Combat/BeamWake"
{
    Properties { _BeamPath ("Length / travel / comfort", Vector)=(1,0,1,0) }
    SubShader
    {
        Tags {"Queue"="Transparent" "RenderType"="Transparent"}
        Cull Off ZWrite Off Lighting Off Blend SrcAlpha One
        Pass
        {
            CGPROGRAM
            #pragma vertex WakeVertex
            #pragma fragment WakeFragment
            #include "UnityCG.cginc"
            float4 _BeamPath;
            struct Ray { float4 pos:SV_POSITION; half4 tint:COLOR; float2 uv:TEXCOORD0; };
            Ray WakeVertex(appdata_full v)
            {
                Ray r;
                r.pos=UnityObjectToClipPos(v.vertex);r.uv=v.texcoord.xy;r.tint=v.color;
                return r;
            }
            half4 WakeFragment(Ray i):SV_Target
            {
                float side=i.uv.y*2-1;
                float wing=abs(side);
                float waist=saturate(1-wing*wing);
                float path=i.uv.x;
                float envelope=smoothstep(0,.11,path)*(1-smoothstep(.87,1,path));
                float drift=frac(path*_BeamPath.x-_BeamPath.y);
                float crest=smoothstep(.04,.68,drift)*(1-smoothstep(.68,.82,drift));
                float glint=saturate(1-abs(drift-.72)*18);
                float skin=exp2(-67*(wing-.354)*(wing-.354));
                float shell=(.29+.39*skin)*waist*waist;
                float streak=exp2(-73*(side-.34)*(side-.34));
                float back=exp2(-37*(side+.37)*(side+.37));
                float energy=_BeamPath.z*envelope*(crest*.68+glint*.4);
                float key=shell*(.73+.17*envelope)+energy*(streak+.36*back);
                half3 c=lerp(i.tint.rgb,half3(.90,.98,1),saturate(streak*(.18+energy*.53)));
                return half4(c,key*i.tint.a*waist*(.3+.7*envelope));
            }
            ENDCG
        }
    }
}
