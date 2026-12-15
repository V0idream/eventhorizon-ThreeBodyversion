// Keep this resource's path/GUID for existing project importers. It no longer
// grabs, samples, or pixelates the framebuffer. Draw only into the local union.
Shader "ThreeBody/Foil/Deposit"
{
    Properties {
        _MainTex ("Ship artwork",2D)="white"{}
        _FAlpha ("Split opacity",2D)="white"{}
        _FTint ("Tint",Color)=(1,1,1,1)
        _FHSV ("Hue",Vector)=(0,0,0,0)
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always Lighting Off
        Pass
        {
            // RGB is a max-envelope, never additive light. Alpha records
            // occupancy (one third each) for the one transient welded seam.
            Blend One One, One One
            BlendOp Max, Add
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex DepositVertex
            #pragma fragment DepositPixel
            #include "UnityCG.cginc"
            sampler2D _MainTex,_FAlpha;
            float4 _FBounds,_FRect,_FRegion,_FInv,_FFold,_FInfo,_FHSV;
            half4 _FTint;
            struct SheetInput { float4 pos:SV_POSITION;float2 offset:TEXCOORD0; };

            SheetInput DepositVertex(appdata_base vertex)
            {
                SheetInput o;
                o.offset=vertex.vertex.xy*_FBounds.xy;
                float2 p=(o.offset+_FBounds.zw)*_FRect.xy-1;
                #if UNITY_UV_STARTS_AT_TOP
                p.y=-p.y;
                #endif
                o.pos=float4(p,0.5,1);
                return o;
            }

            half3 Recolour(half3 c)
            {
                if (dot(abs(_FHSV.xyz),float3(1,1,1))<.0001) return c;
                const half4 k=half4(0,-1.0/3.0,2.0/3.0,-1);
                half4 a=lerp(half4(c.bg,k.wz),half4(c.gb,k.xy),step(c.b,c.g));
                half4 b=lerp(half4(a.xyw,c.r),half4(c.r,a.yzx),step(a.x,c.r));
                half d=b.x-min(b.w,b.y);
                half3 hsv=half3(abs(b.z+(b.w-b.y)/(6*d+.0001)),d/(b.x+.0001),b.x)+_FHSV.xyz;
                half3 rgb=abs(frac(hsv.xxx+half3(0,2.0/3.0,1.0/3.0))*6-3);
                return saturate(hsv.z)*lerp(half3(1,1,1),saturate(rgb-1),saturate(hsv.y));
            }

            half Grey(float2 uv)
            {
                half4 z=tex2D(_MainTex,uv);
                return dot(z.rgb,half3(.25,.59,.16));
            }

            half4 DepositPixel(SheetInput i):SV_Target
            {
                float2 q=i.offset;
                float t=_FFold.w;
                float2 n=_FFold.xy;
                float across=dot(q,n)*_FFold.z;
                float tangent=dot(q,float2(-n.y,n.x))*_FFold.z;
                float d=across-lerp(-1.36,1.73,t);
                float ripple=sin(tangent*4.6+t*5.2)*.017*_FInfo.z;
                d+=ripple;
                float feather=clamp(fwidth(across),.003,.08);
                // Inverse mapping: only points already behind the advancing
                // crease open to 130% width and 78% depth, along world axes.
                // No rotation or scale is applied to the real ship.
                float collapsed=1-smoothstep(-.49,.17,d);
                float band=1-smoothstep(.012,.061+feather,abs(d));
                float fine=1-smoothstep(.002,.008+feather,abs(d));
                float flange=1-smoothstep(.001,.012+feather*.7,abs(d+.053));
                float2 xy=lerp(q,(q-_FRect.zw)*float2(.769230769,1.282051282),collapsed);
                xy+=n*(.016*band*(_FInfo.z/_FFold.z));
                float2 shape=.5+.5*float2(dot(xy,_FInv.xy),dot(xy,_FInv.zw));
                float2 uv=lerp(_FRegion.xy,_FRegion.zw,shape);
                float2 border=_FInfo.xy*.5;
                float2 lo=_FRegion.xy+border,hi=_FRegion.zw-border;
                uv=clamp(uv,lo,hi);
                half4 source=tex2D(_MainTex,uv);
                if (_FHSV.w>.5) source.a=tex2D(_FAlpha,uv).r;
                float box=max(abs(shape.x-.5),abs(shape.y-.5));
                float coverage=saturate((.5-box)/max(fwidth(box),.00001)+.5);
                coverage*=source.a*_FInfo.w;
                // The settled sheet is diffuse ink traced from actual panel
                // discontinuities, not a second silhouette or a specular skin.
                float2 texel=min(_FInfo.xy*2.5,max(_FInfo.xy*.82,fwidth(uv)*.64));
                float2 ex=float2(texel.x,0),ey=float2(0,texel.y);
                half r=Grey(min(uv+ex,hi)),l=Grey(max(uv-ex,lo));
                half u=Grey(min(uv+ey,hi)),b=Grey(max(uv-ey,lo));
                half value=dot(source.rgb,half3(.25,.59,.16));
                half diff=(l+r+u+b)*.25;
                half lines=saturate((abs(value-diff)*2.9+abs(r-l)*.79+abs(u-b)*.79-.03)*1.88);
                half ink=.065+saturate(value*1.06)*.22 + lines*.58;
                half3 paper=lerp(half3(.034,.069,.134),half3(.59,.78,.92),ink);
                half window=saturate((value-.72)*3.3)*lines;
                paper=lerp(paper,half3(.79,.77,.60),window*.68);
                half3 live=Recolour(source.rgb)*_FTint.rgb;
                half3 paint=lerp(live,paper,1-smoothstep(-.2,.025,d));
                half edge=.46+.54*_FInfo.z;
                paint=lerp(paint,half3(.034,.085,.18),edge*.62*(1-smoothstep(.016,.145,abs(d-.078))));
                paint=lerp(paint,half3(.17,.72,.92),band*edge*.78);
                paint=lerp(paint,half3(.99,.95,.85),fine*edge*.97);
                paint=lerp(paint,half3(.72,.63,.96),flange*edge*.77);
                return half4(saturate(paint)*smoothstep(.018,.35,coverage),coverage*(1.0/3.0));
            }
            ENDCG
        }
    }
}
