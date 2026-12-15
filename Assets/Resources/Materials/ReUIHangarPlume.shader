Shader "ReUI/Hangar/Plume"
{
    Properties { _Pulse ("Engine intensity, closed phase and budget", Vector) = (.94,0,1,0) }
    SubShader
    {
        Tags { "RenderType"="Transparent" }
        Pass
        {
            Blend One One
            ColorMask RGB
            Cull Off ZWrite Off ZTest LEqual
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct input { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct io { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 screen:TEXCOORD1; float seed:TEXCOORD2; };
            float4 _Pulse;
            io vert(input v)
            {
                io o;
                float3 eye=UnityObjectToViewPos(v.vertex.xyz);
                float scale=length(mul((float3x3)unity_ObjectToWorld,float3(1,0,0)));
                eye.xy+=v.normal.xy*scale;
                o.pos=mul(UNITY_MATRIX_P,float4(eye,1));
                o.uv=v.uv; o.screen=ComputeScreenPos(o.pos);
                // Stable in ship space; crossing ribbons share a nozzle but
                // neighboring exhausts must not fire as one animated sprite.
                o.seed=dot(v.vertex.xy,float2(.307,.433))+
                       dot(mul(unity_ObjectToWorld,float4(0.,0.,0.,1.)).xyz,float3(.095,.062,.139));
                return o;
            }
            fixed4 frag(io i):SV_Target
            {
                float2 view=i.screen.xy/i.screen.w;
                float safe=smoothstep(.002,.048,view.x);
                float menu=1.-.78*smoothstep(.54,.77,view.x)*(1.-smoothstep(.13,.36,view.y));
                float2 pos=i.uv+float2(0.,2.);
                float dd=dot(pos,pos);
                // The lens resting on the nozzle itself never blinks.
                float3 glint=float3(.105,.418,.845)*(.59*exp2(-6.9*dd))+
                             float3(.91,.957,1.)*(.68*exp2(-20.2*dd));
                if (i.uv.y<0.) return fixed4(glint*_Pulse.x*_Pulse.z*menu*safe,0.);
                float t=saturate(i.uv.y), x=i.uv.x;
                float tail=smoothstep(.02,.45,t);
                float phase=_Pulse.y;
                // All periods fit the 48 s optical clock. Distortion grows
                // downstream only. No pulse in alpha, nozzle scale or position.
                float2 a=6.2831853*frac(float2(2.58*t-53.*phase+i.seed,4.08*t-79.*phase-i.seed));
                float2 wave=sin(a);
                float drift=(.061*wave.x+.029*wave.y)*tail;
                float shock=.5+.5*wave.y;
                float width=1.+(.19*wave.y+.07*wave.x)*tail;
                float d=(x-drift)/width;
                float plume=(1.-smoothstep(.29,.98,t))*(1.-smoothstep(.64,.98,abs(x)));
                float haze=exp2(-5.7*d*d)*plume*(.33+.14*wave.x);
                float filament=exp2(-21.*d*d)*(1.-smoothstep(.06,.83,t))*(.83+.24*tail*wave.y);
                float3 color=float3(.067,.405,.88)*haze+
                             float3(.42,.746,.938)*(.56*filament)+
                             float3(.89,.96,1.)*(.45*exp2(-36.*x*x-12.*t));
                if (_Pulse.w>.5)
                {
                    float2 braid=sin(6.2831853*frac(float2(3.7*t-73.*phase,4.68*t-86.*phase)+
                                 float2(.25,-.29)*wave.x+i.seed*float2(1.31,-1.22)));
                    float2 strand=x-float2(-.242,.242)*width-tail*(braid*.109+drift);
                    float2 laces=exp2(-133.*strand*strand);
                    float packet=pow(shock,3.)*exp2(-41.*d*d);
                    color+=float3(.072,.434,.818)*plume*dot(laces,.119+.095*braid)+
                           float3(.265,.495,.717)*(.41*packet*tail*plume);
                }
                return fixed4(color*_Pulse.x*_Pulse.z*menu*safe,0);
            }
            ENDCG
        }
    }
}
