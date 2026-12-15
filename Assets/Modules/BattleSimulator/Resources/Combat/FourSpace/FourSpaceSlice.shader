Shader "ThreeBody/Combat/FourSpaceSlice"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Color ("Sprite tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("ETC1 alpha", Float) = 0
        _HSVAAdjust ("Native hue/saturation adjustment", Vector) = (0,0,0,0)
        _SliceBounds ("Local origin / reciprocal extent", Vector) = (0,0,1,1)
        _SlicePlanes ("Sweep / envelope", Vector) = (.19,.47,0,0)
        _SliceHit ("Local contact accent", Vector) = (0,0,0,0)
        _SliceTransit ("Local transit direction, offset, scale", Vector) = (0,0,0,0)
        _SliceEdge ("Motion comfort", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent"
               "PreviewType"="Plane" "CanUseSpriteAtlas"="True" "DisableBatching"="True" }
        Cull Off
        Lighting Off
        ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma target 2.5
            #pragma vertex SliceVertex
            #pragma fragment SliceFragment
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"

            float4 _SliceBounds, _SlicePlanes, _SliceHit, _SliceTransit, _HSVAAdjust;
            float4 _MainTex_TexelSize;
            half _SliceEdge;

            struct SlicedSprite
            {
                float4 vertex : SV_POSITION;
                float2 texcoord : TEXCOORD0;
                float2 local : TEXCOORD1;
                fixed4 color : COLOR;
            };

            SlicedSprite SliceVertex (appdata_t vertex)
            {
                SlicedSprite o;
                o.local = (vertex.vertex.xy - _SliceBounds.xy) * _SliceBounds.zw;
                v2f native = SpriteVert(vertex);
                o.vertex = native.vertex;
                o.texcoord = native.texcoord;
                o.color = native.color;
                return o;
            }

            half3 Retint(half3 c)
            {
                // Preserve the game's native additive HSV convention when a
                // custom player hue/saturation actually exists.
                if (dot(abs(_HSVAAdjust.xyz), float3(1,1,1)) < .0001) return c;
                const half4 k=half4(0,-1.0/3.0,2.0/3.0,-1);
                half4 a=lerp(half4(c.bg,k.wz),half4(c.gb,k.xy),step(c.b,c.g));
                half4 b=lerp(half4(a.xyw,c.r),half4(c.r,a.yzx),step(a.x,c.r));
                half d=b.x-min(b.w,b.y);
                half3 hsv=half3(abs(b.z+(b.w-b.y)/(6*d+.0001)), d/(b.x+.0001), b.x)+_HSVAAdjust.xyz;
                half3 rgb=abs(frac(hsv.xxx+half3(0,2.0/3.0,1.0/3.0))*6-3);
                return saturate(hsv.z)*lerp(half3(1,1,1),saturate(rgb-1),saturate(hsv.y));
            }

            fixed4 SliceFragment (SlicedSprite i) : SV_Target
            {
                fixed4 raw=SampleSpriteTexture(i.texcoord);
                float2 p=i.local;
                // A folded crest with unequal top/bottom inclinations, not a
                // translating silhouette. Both sides advance in one direction.
                float terrace=step(.28,p.y)-step(p.y,-.19);
                float x=p.x+.17*p.y-.070*abs(p.y)+terrace*.029;
                float d=x-_SlicePlanes.x*(1+.065*p.y);
                float width=clamp(fwidth(x),.001,.043);
                half feather=1-smoothstep(.029,.106+width,abs(d+.012));
                half crest=1-smoothstep(.004,.018+width*.67,abs(d));
                half facet=1-smoothstep(.003,.012+width*.6,abs(d+.041));
                half flow=_SlicePlanes.y;
                // Offset only the interior colour, never alpha. Keep the second
                // lookup within 1.25 screen pixels AND 2 source texels. Original
                // UVs, silhouettes, external alpha and tint remain authoritative.
                float2 g=float2(ddx(p.x),ddy(p.x));
                g*=rsqrt(max(dot(g,g),.0000001));
                float2 grad=ddx(i.texcoord)*g.x+ddy(i.texcoord)*g.y;
                float2 texel=max(abs(_MainTex_TexelSize.xy),float2(.000001,.000001));
                float2 inTexels=grad/texel;
                float offset=min(1.25,2*rsqrt(max(dot(inTexels,inTexels),.00001)));
                float signSide=abs(terrace)>.5 ? -1 : 1;
                fixed4 shifted=SampleSpriteTexture(i.texcoord+grad*(offset*signSide*_SliceEdge));
                half interior=smoothstep(.95,1,min(raw.a,shifted.a))*(1-saturate(fwidth(raw.a)*3));
                half refraction=feather*interior*flow*_SliceEdge*.68;
                half3 hsv=Retint(lerp(raw.rgb,shifted.rgb,refraction));
                half3 cyan=half3(.38,.92,1);
                half3 iris=half3(.76,.56,1);
                half3 light=lerp(cyan,iris,saturate(.53-p.y*.62+terrace*.27));
                half glow=(.22*feather+.55*crest+.24*facet)*flow*(1+_SliceHit.x);
                half3 prism=lerp(light,half3(.94,1,1),crest*.68);
                half3 lit=lerp(hsv,prism,saturate(glow));
                lit=saturate(lit+flow*feather*light*.135);
                // Two short caustics follow the entry and exit, not a full
                // outline pulse. No displacement of the silhouette. Derivatives
                // and all samples are above this per-renderer uniform branch.
                if (_SliceHit.w>0 && _SliceHit.w<1)
                {
                    float t=_SliceHit.w;
                    float2 dir=_SliceTransit.xy;
                    float along=dot(p,dir);
                    float lateral=dot(p,float2(-dir.y,dir.x))-_SliceTransit.z;
                    float l=abs(lateral);
                    float aa=min(width*.6,.021);
                    float gate=1-smoothstep(.076,.176+aa,l);
                    float bend=(.101-2.7*l*l)*_SliceTransit.w;
                    float di=abs(along-_SliceHit.y-bend);
                    float dx=abs(_SliceHit.z-along-bend);
                    float open=smoothstep(0,.19,t)*(1-smoothstep(.24,.72,t));
                    float close=smoothstep(.23,.56,t)*(1-smoothstep(.63,1,t));
                    float first=gate*open*(.40*(1-smoothstep(.018,.123+aa,di))+
                                             .60*(1-smoothstep(.006,.025+aa,di)));
                    float last=gate*close*(.40*(1-smoothstep(.018,.123+aa,dx))+
                                             .60*(1-smoothstep(.006,.025+aa,dx)));
                    float tip=lerp(_SliceHit.y,_SliceHit.z,saturate((t-.04)*1.29));
                    float delta=abs(along-tip);
                    float thread=(1-smoothstep(.005,.038+aa,l))*(1-smoothstep(.06,.43,delta))*
                                 smoothstep(0,.15,t)*(1-smoothstep(.70,1,t));
                    half energy=saturate((first+last)*.77+thread*.55)*_SliceTransit.w;
                    half3 glint=lerp(half3(.34,.98,1),half3(.85,.68,1),
                                     saturate((along-_SliceHit.y)/max(.03,_SliceHit.z-_SliceHit.y)));
                    half3 glass=Retint(shifted.rgb);
                    lit=lerp(lit,glass,energy*interior*.57);
                    lit=saturate(lerp(lit,glint,energy*.68)+energy*glint*.42);
                }
                half4 c=half4(lit,raw.a)*i.color;
                c.rgb*=c.a;
                return c;
            }
            ENDCG
        }
    }
    Fallback "Sprites/Default"
}
