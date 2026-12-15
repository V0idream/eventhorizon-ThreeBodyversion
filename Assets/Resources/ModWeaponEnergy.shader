Shader "ThreeBody/ModWeaponEnergy"
{
    Properties { _Color("Color",Color)=(.3,.8,1,1) _Kind("Kind",Float)=0 _Phase("Phase",Float)=0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off Lighting Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            float4 _Color;float _Kind,_Phase;
            v2f vert(appdata_base v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord.xy*2-1;return o;}
            fixed4 frag(v2f i):SV_Target
            {
                float2 p=i.uv;float r=length(p),a=atan2(p.y,p.x);
                float halo=exp2(-r*r*9)*(1-smoothstep(.65,1,r));
                float core=exp2(-r*r*110);
                float rays=exp2(-abs(p.y)*65)*exp2(-abs(p.x)*4);
                float3 color=_Color.rgb;float opacity;
                if(_Kind>1.5 && _Kind<3.5)
                {
                    float ellipse=length(float2(p.x,p.y*2.6));
                    float disk=exp2(-abs(ellipse-.48)*24);
                    float orbit=exp2(-abs(r-.34)*60);
                    float flow=.68+.32*sin(a*7-r*28+_Phase*3);
                    color=lerp(color,float3(1,.64,.24),_Kind<2.5?disk:0);
                    opacity=max(halo*.27,disk*flow*.85+orbit*.75);
                    if(r<.27){color=float3(.002,.003,.009);opacity=1-smoothstep(.22,.27,r);}
                }
                else if(_Kind>.5 && _Kind<1.5)
                {
                    float diamond=abs(p.x)+abs(p.y);
                    float seam=exp2(-abs(diamond-.57)*65);
                    color=lerp(color,1,seam*.7);
                    opacity=halo*.22+seam*.95+exp2(-abs(p.x+p.y)*60)*halo*.45;
                }
                else
                {
                    if(_Kind>3.5 && _Kind<4.5)
                    {
                        core=exp2(-p.y*p.y*180-p.x*p.x*25);
                        rays=exp2(-abs(p.y)*45)*exp2(-abs(p.x)*2.5);
                    }
                    else if(_Kind>4.5 && _Kind<5.5)
                    {
                        float arrow=exp2(-abs(abs(p.y)-(.5-p.x)*.5)*65)*(1-smoothstep(.25,.85,r));
                        rays=arrow;halo*=.45;
                    }
                    else if(_Kind>5.5 && _Kind<6.5)
                    {
                        rays+=exp2(-abs(p.x)*80)*exp2(-abs(p.y)*3);
                        halo*=.55;
                    }
                    else if(_Kind>6.5 && _Kind<7.5)
                    {
                        rays=exp2(-abs(r-.35)*70)+exp2(-abs(r-.68)*65)*.45;
                        core*=.5;
                    }
                    else if(_Kind>7.5)
                    {
                        float wave=length(float2(p.x,p.y*1.5));
                        rays=exp2(-abs(wave-.45)*50)+exp2(-abs(wave-.72)*65)*.5;
                    }
                    color=lerp(color,1,saturate(core+rays*.6));
                    opacity=saturate(halo*.38+core+rays*.7);
                }
                return float4(color,saturate(opacity)*_Color.a);
            }
            ENDCG
        }
    }
}
