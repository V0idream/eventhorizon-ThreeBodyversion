Shader "ReUI/Hangar/Hull"
{
    Properties
    {
        _Wheels ("Aft and forward cos/sin", Vector) = (1,0,1,0)
        _Aster ("View reflection / bounce / orbital fill / transport", Vector) = (1,1,1,0)
        _Transfer ("Sun projection / lensed disk / depth packing / twin ring", Vector) = (1,1,0,1)
        _Yard ("Milled surfaces", 2D) = "gray" {}
        _Solar ("Local sun depth", 2D) = "black" {}
        _Deep ("Sky atlas", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGINCLUDE
        #include "UnityCG.cginc"
        static const float3 keyOS=float3(-.85187280,.50696445,.13152841);
        float4 _Wheels;
        // Casing, spine, outriders all use identity. The shadow caster and
        // beauty pass share this exact deformation; no detached fake lamps.
        float2 SpinAngle(float2 marker)
        {
            return float2(1.-marker.x-marker.y,0.)+marker.x*_Wheels.xy+marker.y*_Wheels.zw;
        }
        float2 SpinXY(float2 p,float2 cs)
        {
            return float2(p.x*cs.x-p.y*cs.y,p.y*cs.x+p.x*cs.y);
        }
        ENDCG
        Pass
        {
            Cull Back ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma target 3.0
            #pragma multi_compile_local __ ORBIT_LEAN
            #pragma vertex vert
            #pragma fragment frag
            sampler2D _Yard, _Solar, _Deep;
            float4 _Aster, _Transfer;
            struct input {
                float4 vertex:POSITION;
                float3 normal:NORMAL;
                float2 wheel:TEXCOORD3;
                float4 GI:TEXCOORD1;
                float4 sky:TEXCOORD2;
                float4 color:COLOR;
            };
            struct io {
                float4 pos:SV_POSITION;
                float4 local:TEXCOORD0;
                float3 n:TEXCOORD1;
                float3 eye:TEXCOORD2;
                float4 gi:TEXCOORD3;
                float4 sky:TEXCOORD4;
                float2 lane:TEXCOORD5;
                float2 spin:TEXCOORD6;
                float4 c:COLOR;
            };
            io vert(input v)
            {
                io o;
                o.spin=SpinAngle(v.wheel);
                v.vertex.xy=SpinXY(v.vertex.xy,o.spin);
                v.normal.xy=SpinXY(v.normal.xy,o.spin);
                o.pos=UnityObjectToClipPos(v.vertex);
                o.n=v.normal;
                o.local=float4(v.vertex.xyz, step(1.05,length(mul((float3x3)unity_ObjectToWorld,float3(1,0,0)))));
                o.eye=_WorldSpaceCameraPos-mul(unity_ObjectToWorld,v.vertex).xyz;
                o.gi=v.GI;
                o.sky=v.sky;
                o.c=v.color;
                o.lane=ComputeScreenPos(o.pos).xw;
                return o;
            }
            static const float3 sun=normalize(float3(-.48,.64,.60));
            static const float3 directColor=float3(1.09,.948,.802);
            static const float3 blueLight=float3(.39,.63,1.);
            float4 _Solar_TexelSize;
            float sunPCF(float2 uv,float z)
            {
                float2 v=tex2Dlod(_Solar,float4(uv,0,0)).rg;
                float depth=lerp(v.r,(v.r+v.g*256.)*(1./257.),_Transfer.z);
                return smoothstep(-.00030,.00030,z-depth);
            }
            float solarVisibility(float3 p, float3 n, float fallback, float hero)
            {
                #ifdef ORBIT_LEAN
                    return fallback;
                #else
                    UNITY_BRANCH if (hero<.5) return fallback;
                    float ndl=saturate(dot(n,keyOS));
                    float3 sx=normalize(float3(0.,0.,1.)-keyOS*keyOS.z);
                    float3 sy=cross(keyOS,sx);
                    float3 q=p+n*(.0031+.0132*(1.-ndl));
                    float2 uv=.5+float2(dot(q,sx)/13.5,dot(q,sy)/5.0625);
                    float depth=.5+dot(q,keyOS)*.125+.00040+.00046*(1.-ndl);
                    // Sub-texel reconstruction: compare before interpolation.
                    // It locks the projected shadows to the deck as the eye moves.
                    float2 depthStep=abs(_Solar_TexelSize.xy);
                    float2 base=floor(uv/depthStep-.5);
                    float2 f=saturate(uv/depthStep-.5-base);
                    float2 a=(base+.5)*depthStep;
                    float v0=lerp(sunPCF(a,depth),sunPCF(a+float2(depthStep.x,0),depth),f.x);
                    float v1=lerp(sunPCF(a+float2(0,depthStep.y),depth),sunPCF(a+depthStep,depth),f.x);
                    return lerp(1.,lerp(v0,v1,f.y),_Transfer.x);
                #endif
            }
            // Convolve the distant disk and lensed rim with the metal lobe.
            // Same inertial axes as the sky; no camera-relative environment,
            // extra color target, or per-pixel integration on the ship.
            float3 worldRadiance(float3 dir,float rough)
            {
                float reach=dot(dir,float3(-.0728009,-.2795087,.9573790));
                float x=dot(dir,float3(.9971213,0.,.0758211));
                float y=dot(dir,float3(-.0211927,.9601432,.2787041));
                float2 hp=float2(.97437*x+.22495*y,.97437*y-.22495*x);
                float rad=length(hp);
                float q=rough*rough;
                float width=.013+.155*q;
                float disk=exp2(-abs(hp.y+.012)/width-5.34*abs(hp.x));
                float ring=exp2(-abs(rad-.108)/(.018+.164*q));
                float facing=smoothstep(.58,.92,reach);
                float doppler=saturate(.58-hp.x*1.85);
                float3 hue=lerp(float3(1.,.31,.093),float3(1.,.75,.45),doppler);
                float3 color=float3(.007,.012,.021);
                #ifndef ORBIT_LEAN
                    float3 tilted=float3(.94*dir.x+.342*dir.y,-.342*dir.x+.94*dir.y,dir.z);
                    float2 sky=float2(frac(atan2(tilted.x,tilted.z+1.e-7)*.159155+.52),.5-asin(clamp(tilted.y,-.9999,.9999))*.31831);
                    float3 skyLit=tex2Dlod(_Deep,float4(.014+.972*sky.x,sky.y,0,1.+6.5*rough)).rgb;
                    color+=skyLit*skyLit*1.53;
                #endif
                float glint=(.94*disk+.79*ring)*(.71+.53*doppler)/(1.+7.8*q);
                float eclipse=1.-smoothstep(.021,.091,rad+.05*q);
                return color*(1.-.88*eclipse*facing)+hue*glint*facing*_Transfer.y;
            }
            // Project the specular cone onto both real spin-deck bands. These
            // finite annuli use the same local centres and radii as Crown().
            // The filtered proxy omits tiny modules (avoids noisy temporal alias).
            float3 ringReflection(float3 outside, float3 p, float3 r, float q, float hero)
            {
                #ifdef ORBIT_LEAN
                    return outside;
                #else
                    UNITY_BRANCH if (hero<.5) return outside;
                    float inv=sign(r.z)/max(.027,abs(r.z));
                    float2 t=(float2(-.44,1.02)-p.z)*inv;
                    float2 x=p.x+t*r.x;
                    float2 y=p.y+t*r.y;
                    float2 factor=rsqrt(max(.0001,x*x+y*y));
                    float2 dist=abs((x*x+y*y)*factor-float2(1.844,1.944));
                    float2 cone=.028+(q*.41)*max(t,0.);
                    float2 shell=.19+float2(.23,.20)*sqrt(saturate(1.-r.z*r.z));
                    float2 cover=(1.-smoothstep(max(0.,shell-cone),shell+cone,dist))*
                                  (shell/(shell+cone))*smoothstep(.14,.36,t);
                    float2 blocker=saturate(cover)*saturate(abs(r.z)*6.)*_Transfer.w;
                    // Polar incidence on the upper rim; cool metal and deck lights
                    // on the underside. Attenuate the rear band behind the nearer.
                    float2 gain=saturate((keyOS.x*x+keyOS.y*y)*factor);
                    float2 reflected=blocker*float2(1.-step(0.,-r.z)*blocker.y,1.-step(0.,r.z)*blocker.x);
                    float mask=saturate(reflected.x+reflected.y);
                    float3 ring=float3(.023,.052,.086)*mask+
                               float3(.224,.222,.205)*dot(reflected,gain);
                    float2 sector=float2(dot(float2(x.x,y.x),_Wheels.xy),dot(float2(x.y,y.y),_Wheels.zw))*factor;
                    ring+=float3(.017,.030,.048)*dot(reflected,smoothstep(.84,.993,sector));
                    return outside*(1.-mask)+ring;
                #endif
            }
            float3 outputCurve(float3 radiance)
            {
                // Fixed exposure, no histogram, changing frame time, or bloom pass.
                float3 x=max(0.,radiance)*1.16;
                float3 s=(x*(2.19*x+.116))/(x*(2.13*x+.723)+.181);
                s=saturate(s*.96);
                #if defined(UNITY_COLORSPACE_GAMMA)
                    s=sqrt(s);
                #endif
                return s;
            }
            float4 frag(io i):SV_Target
            {
                float3 n=normalize(i.n);
                float3 p=i.local.xyz;
                float3 v=normalize(i.eye);
                float3 pos=_WorldSpaceCameraPos-i.eye;
                float3 nearN=normalize(UnityObjectToWorldNormal(n));
                float3 albedo=i.c.rgb;
                float rough=saturate(.173+.538*i.c.a);
                float occ=lerp(.77,i.gi.w,_Aster.w);
                float visibility=solarVisibility(p,n,lerp(1.,i.sky.w,_Aster.w),i.local.w);
                float3 bump=n;
                float plate=1.;
                #ifndef ORBIT_LEAN
                    // One object-space sample. Branchless dominant-axis projection
                    // avoids screen-space pattern swimming. The normal map and its
                    // roughness share a footprint and the same authored mip chain.
                    // Mill and paint the unwrapped drum, not the moving sunlight.
                    float2 cs=i.spin*float2(1,-1);
                    float3 chartN=float3(SpinXY(n.xy,cs),n.z);
                    float3 chartP=float3(SpinXY(p.xy,cs),p.z);
                    float3 a=abs(chartN);
                    float face=step(max(a.x,a.y),a.z);
                    float top=(1.-face)*step(a.x,a.y);
                    float3 axisU=lerp(float3(0,0,1),float3(1,0,0),face);
                    float3 axisV=lerp(float3(0,1,0),float3(1,0,0),top);
                    float2 uv=float2(dot(axisU,chartP),dot(axisV,chartP))*float2(.429,.615)+float2(.711,.437);
                    float4 surf=tex2D(_Yard,uv);
                    float2 slope=surf.rg-.502;
                    float3 change=axisU*slope.x+axisV*slope.y;
                    change.xy=SpinXY(change.xy,i.spin);
                    bump=normalize(n+(change-n*dot(change,n))*.84);
                    plate=clamp(surf.b*1.425,.25,1.34);
                    rough+=.46*(surf.a-.5);
                    albedo*=plate;
                #endif
                float3 N=normalize(UnityObjectToWorldNormal(bump));
                float ndv=saturate(dot(N,v)),ndl=saturate(dot(N,sun));
                float3 R=reflect(-v,N);
                float3 H=normalize(sun+v+float3(.00001,.00001,.00001));
                float ndh=saturate(dot(N,H)),vdh=saturate(dot(v,H));
                float variance=dot(ddx(N),ddx(N))+dot(ddy(N),ddy(N));
                rough=clamp(rough+.18*saturate(variance),.185,.86);
                float3 pigment=albedo*albedo;
                float amber=saturate(3.4*(i.c.r-i.c.b));
                float plex=1.-smoothstep(.164,.26,i.c.a);
                float metal=lerp(.55,.22,smoothstep(.62,.81,i.c.r))+.4*amber;
                float3 F0=lerp(float3(.056,.069,.08),pigment*.83+.024,saturate(metal));
                F0=lerp(F0,float3(.114,.231,.306),plex);
                float3 F=F0+(1.-F0)*pow(1.-ndv,5.);
                float3 Fsun=F0+(1.-F0)*pow(1.-vdh,5.);
                // Microfacet distribution and correlated masking/shadowing.
                float q=rough*rough;
                float a2=q*q+.00043;
                float denom=ndh*ndh*(a2-1.)+1.;
                float D=a2/max(.000015,denom*denom);
                float e=.5*(q+.033);
                float G=.25/max(.036,(ndv*(1.-e)+e)*(ndl*(1.-e)+e));
                float3 key=directColor*visibility*ndl;
                float3 diffuse=max(0.,pigment*(1.-.41*metal));
                float3 env=lerp(float3(.011,.023,.044),i.sky.xyz,_Aster.w)*float3(1.43,1.39,1.36)*_Aster.z;
                env*=float3(1.16,.95,.84);
                env+=float3(.041,.021,.009)*saturate(dot(N,float3(-.0728009,-.2795087,.9573790)))*_Aster.z;
                float3 bounce=i.gi.rgb*(1.63*_Aster.y*_Aster.w);
                float3 floorLight=float3(.0041,.0073,.0121)*(.22+.78*occ);
                float3 shade=env+bounce+floorLight;
                float3 irradiance=key*1.07+shade;
                float3 outside=worldRadiance(R,rough);
                float3 rOS=normalize(mul((float3x3)unity_WorldToObject,R));
                float3 spec=ringReflection(outside,p,rOS,q,i.local.w)*F*(.24+.76*occ)*(1.-.39*q);
                // The sun is a finite source: a soft shoulder on the narrowest
                // lobe suppresses white subpixel spikes as the hull rotates.
                spec+=key*Fsun*((D*G)/(1.+.044*D*G));
                float3 returnLight=(.50+.50*occ)*F*(shade*.86);
                float3 radiance=diffuse*irradiance+returnLight+spec*_Aster.x;
                // The cool ports and distant reflected glints preserve the
                // outline in eclipsed shots. Confine the wash to the nozzle skirt.
                float edge=pow(1.-saturate(dot(nearN,v)),3.);
                radiance+=blueLight*(.0064+.099*edge)*(.2+.8*occ)*_Aster.x;
                float tail=1.-smoothstep(-5.39,-4.08,p.z);
                radiance+=blueLight*tail*(.024+.064*edge)*i.local.w*(.28+.72*occ);
                float3 tone=outputCurve(radiance);
                float3 lamps=i.c.rgb*float3(1.035,.99,.98);
                tone=lerp(lamps,tone,smoothstep(0.,.046,i.c.a));
                // Keep the near hero crisp. Only distant escorts lose contrast, not
                // the sky, the disk, the main hull, or the emissive plume pass.
                float mist=smoothstep(10.,34.,length(i.eye))*(1.-i.local.w);
                tone=lerp(tone,float3(.70,.84,1.)*dot(tone,float3(.24,.67,.09)),mist*.23);
                float menu=1.-.82*smoothstep(.56,.77,i.lane.x/i.lane.y);
                return float4(lerp(tone,float3(.083,.124,.172),mist*.47)*menu,1.);
            }
            ENDCG
        }
        // Draw the animated deck and spine into a local parallel-sun map.
        // Pack low byte first just like the original Aster linear transfer.
        Pass
        {
            Name "WHEEL_SUN"
            Cull Off ZTest LEqual ZWrite On Blend Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex sunVert
            #pragma fragment sunFrag
            struct spinIn { float4 vertex:POSITION; float2 wheel:TEXCOORD3; };
            struct spinOut { float4 clip:SV_POSITION; float z:TEXCOORD0; };
            spinOut sunVert(spinIn v)
            {
                spinOut o;
                float3 p=v.vertex.xyz;
                p.xy=SpinXY(p.xy,SpinAngle(v.wheel));
                float3 sx=normalize(float3(0.,0.,1.)-keyOS*keyOS.z);
                float3 sy=cross(keyOS,sx);
                float2 ndc=2.*float2(dot(p,sx)/13.5,dot(p,sy)/5.0625);
                #if UNITY_UV_STARTS_AT_TOP
                    ndc.y=-ndc.y;
                #endif
                o.z=.5+dot(p,keyOS)*.125;
                #if defined(UNITY_REVERSED_Z)
                    float clipDepth=o.z;
                #else
                    float clipDepth=lerp(UNITY_NEAR_CLIP_VALUE,1.,1.-o.z);
                #endif
                o.clip=float4(ndc,clipDepth,1.);
                return o;
            }
            float4 sunFrag(spinOut v):SV_Target
            {
                float code=floor(saturate(v.z)*65535.+.5);
                float hi=floor(code*(1./256.));
                return float4(code-hi*256.,hi,0.,255.)*(1./255.);
            }
            ENDCG
        }
    }
}
