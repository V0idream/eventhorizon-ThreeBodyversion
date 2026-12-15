Shader "ReUI/BoundaryIntro"
{
    Properties
    {
        [PerRendererData] _MainTex ("Original studio card", 2D) = "white" {}
        _LogoTex ("Original studio mark", 2D) = "white" {}
        _Phase ("Ident seconds", Float) = 0
        _Aspect ("Display aspect", Float) = 1.77778
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct io { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            sampler2D _MainTex, _LogoTex;
            float _Phase, _Aspect;
            io vert(appdata_base a)
            {
                io o; o.pos = UnityObjectToClipPos(a.vertex); o.uv = a.texcoord.xy; return o;
            }
            float hash21(float2 p)
            {
                float3 q = frac(float3(p.xyx) * float3(.1031, .1030, .0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }
            float dust(float2 p, float t)
            {
                float2 tile = p * 23.0 + float2(-.5*t,.3*t);
                float h = hash21(floor(tile));
                float2 local = frac(tile) - .21 - .58 * frac(float2(h*71.1,h*43.7));
                float width = 43.0 - 33.0*h;
                return saturate(1.0 - length(local) * width) * h*h*h *
                       (.56 + .44*sin(h*83.0 + t*3.1));
            }
            float3 arc(float2 v, float radius, float angle, float phase, float scale, float3 color)
            {
                float2 n = float2(cos(angle),sin(angle));
                float2 x = float2(dot(v,n), dot(v,float2(-n.y,n.x)) / scale);
                float len = length(x);
                float d = abs(len - radius);
                float2 head = float2(cos(phase),sin(phase)) * radius;
                float2 tangent = float2(-head.y,head.x);
                float proximity = length(x-head);
                float stroke = (1.0 - smoothstep(.0003,.00135+d*.03,d));
                float trail = saturate(dot(head,x)/max(.0001,radius*radius)*.5+.5);
                trail *= trail;
                float falloff = .1 + trail*(1.0 - smoothstep(-.006,.0005,dot(tangent,x))*.69);
                return color * ((stroke + .13*exp2(-380.0*d))*falloff + 1.55*exp2(-130.0*proximity));
            }
            fixed4 frag(io i) : SV_Target
            {
                float t = _Phase;
                float2 p = (i.uv-.5) * float2(_Aspect,1) / max(.1,min(1.0,_Aspect/1.2));
                float open = smoothstep(.37,1.18,t);
                float depart = smoothstep(2.04,2.78,t);
                float2 center = float2(-.238*open,0);
                float2 v = p-center;
                float radius = length(v);
                float3 ice = float3(.28,.82,1.0);
                float3 warm = float3(1,.68,.31);
                float3 bg = float3(.006,.016,.037) + float3(.018,.062,.113) * exp2(-5.5*radius);
                bg += dust(p*1.14,t)*ice*.8 + dust(p*1.87+2.3,-t*.71)*.22;
                float expand = (1.0-smoothstep(0,.77,t))*.070 + depart*depart*.82;
                float3 orbital = arc(v,.207+expand,-.41,-2.20-4.6*t,1.0,ice);
                orbital += arc(v,.236+expand,.68,.4+3.5*t,.64,warm*.64);
                orbital += arc(v,.212+expand,-.45,1.25+2.8*t,.52,ice*.61);
                float2 logoUV = v / (.352+.037*depart) + .5;
                float mark = 1.0-tex2D(_LogoTex,saturate(logoUV)).r;
                mark *= step(max(abs(logoUV.x-.5),abs(logoUV.y-.5)),.499);
                mark = smoothstep(.045,.96,mark);
                // Lift the existing lettering from the actual 1920x1080 card.
                // Its 16:9 coordinates stay fixed even on an ultrawide monitor.
                float2 cardUV = (p - float2(.02*(1.0-open),0)) / float2(1.7777778,1.0) + .5;
                float word = 1.0-tex2D(_MainTex,saturate(cardUV)).r;
                word *= step(.491,cardUV.x)*step(cardUV.x,.76)*step(abs(cardUV.y-.5),.085);
                float beam = (t-.11)*.72-.26;
                float trace = beam - p.x + p.y*.35;
                float sweep = exp2(-50.0*abs(trace));
                mark *= smoothstep(-.1,.12,trace)*smoothstep(.05,.58,t);
                word *= smoothstep(.72,1.31,t)*smoothstep(-.12,.12,trace);
                float3 ink = lerp(float3(.68,.84,.97),float3(1,1,.99),saturate(.68+p.y*2.9));
                float3 c = bg + orbital*(.62+.38*smoothstep(.2,.93,t))*(1.0-.69*mark);
                c = lerp(c,ink,mark);
                c = lerp(c,float3(.93,.97,1),word);
                c += ice * (sweep*.33 + .031*exp2(-6.0*abs(trace))) * exp2(-15.0*abs(p.y));
                c += warm * (.75*sweep*(mark+word));
                c += ice * .20*exp2(-37.0*abs(radius-.17-expand))*saturate(depart*3.0);
                return fixed4(saturate(c*smoothstep(0,.15,t)),1.0-depart);
            }
            ENDCG
        }
    }
}
