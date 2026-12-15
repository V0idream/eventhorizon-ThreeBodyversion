Shader "ReUI/Hangar/Sky"
{
    Properties
    {
        _CinemaSky ("Procedural orbital starfield", 2D) = "black" {}
        _Meridian ("Orbit transfer", 2D) = "black" {}
        _Threads ("Accretion filaments", 2D) = "gray" {}
        _Pulse ("Intensity / phase / quality / detail", Vector) = (1,0,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Cull Off ZTest Always ZWrite Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _CinemaSky, _Meridian, _Threads;
            float4 _Pulse;
            struct io { float4 pos:SV_POSITION; float3 ray:TEXCOORD0; float2 q:TEXCOORD1; };
            io vert(appdata_base v)
            {
                io o; o.pos=UnityObjectToClipPos(v.vertex);
                o.ray=mul(unity_ObjectToWorld,v.vertex).xyz-_WorldSpaceCameraPos;
                o.q=v.vertex.xy; return o;
            }
            static const float OrbitalPi=3.141592654;
            float sat(float a){return clamp(a,0.,1.);}
            // Tiny stars in the original atlas disappear under block compression
            // and mip limits. Rebuild only their high-frequency layer in world
            // directions; the original sky plate remains in inertial coordinates.
            float3 orbitalStars(float2 uv, float3 ray)
            {
                float2 grid=uv*float2(144.,72.);
                float2 id=floor(grid);
                float3 h=frac(id.xyx*float3(.1031,.1030,.0973)+.137);
                h+=dot(h,h.yzx+33.33);
                h=frac((h.xxy+h.yzz)*h.zyx);
                // Area compensation for a longitude/latitude atlas. Per-cell,
                // never per-frame: no swimming, noise animation or pole streaks.
                float lat=(id.y+.5)/36.-1.;
                float area=(1.-lat*lat)*(1.-.215*lat*lat);
                float strength=sat(h.z/max(area,.001));
                strength*=strength; strength*=strength;
                float2 delta=frac(grid)-(.16+.68*h.xy);
                float guard=1.-smoothstep(.118,.158,max(abs(delta.x),abs(delta.y)));
                delta.x*=area;
                // Derive the footprint from the ray, not frac(uv): the wrap
                // cannot create a sudden blur at the longitude seam.
                float3 dx=ddx(ray),dy=ddy(ray);
                float footprint=525.25*max(dot(dx,dx),dot(dy,dy));
                float variance=.000063+.000159*strength+.18*footprint;
                float d2=dot(delta,delta)/variance;
                float glow=exp2(-.72135*d2)+.045*exp2(-.112*d2);
                float energy=(.115+.82*strength)*step(h.z,area)*smoothstep(.16,.38,area);
                float3 tint=lerp(float3(.78,.90,1.),float3(1.,.88,.74),step(.834,h.x));
                return tint*(glow*energy*guard);
            }
            // Fixed sidereal direction shared with the hull environment.
            // The hot side tilts 13 degrees; the disk plane is seen nearly
            // edge-on. No screen-space pins, quads, or depth-writing geometry.
            static const float3 axis=float3(-.0728009,-.2795087,.9573790);
            static const float3 east=float3(.9971213,0.,.0758211);
            static const float3 north=float3(-.0211927,.9601432,.2787041);
            static const float critical=.081;
            static const float slope=.111;
            static const float tau=6.283185307;

            float3 RadialLight(float3 energy)
            {
                return 1.-exp2(-energy);
            }

            // Table coordinates are physical source radius and azimuth, not
            // image radius. Multiple images of the same arc share its pattern.
            float3 sheet(float inv,float phi,float x,float mip,float lens,float clock)
            {
                float R=1./max(.085,inv);
                float lr=log2(R);
                float uvY=lr*.413;
                float shear=phi+.17*lr;
                float fast=1.-smoothstep(.36,1.40,lr);
                float slow=smoothstep(1.24,2.36,lr);
                float4 pattern=tex2Dlod(_Threads,float4(shear-clock*2.,uvY,0,mip));
                float material=pattern.r-.5;
                float warp=uvY+.007*material;
                float4 stream=tex2Dlod(_Threads,float4(shear+.023*material-clock*2.,warp,0,mip));
                float4 alternate=tex2Dlod(_Threads,float4(shear-.042*lr-clock*4.,warp+.031,0,mip));
                float4 flow=lerp(stream,alternate,fast);
                if(_Pulse.w>.5)
                {
                    float4 mist=tex2Dlod(_Threads,float4(shear+.029*lr-clock,warp+.015,0,mip));
                    flow=lerp(flow,mist,slow);
                }
                float strands=(flow.g-.5)*.98+(flow.b-.5)*.97+(flow.a-.5)*1.02;
                if(_Pulse.w>.5)
                {
                    float2 uv=float2(phi+lr*.32-5.*clock,warp*1.98+.016*flow.g);
                    float4 strands2=tex2Dlod(_Threads,float4(uv,0,mip+.25));
                    strands+=(strands2.b-.5)*.60+(strands2.a-.5)*.55;
                }
                float filament=exp2(1.11*strands+.41*material);
                float p=lr+.02*(flow.r-.5);
                float inner=smoothstep(.062,.309,p);
                float edge=1.-smoothstep(1.78,2.94,p);
                float flare=1.+.68*exp2(-259.*(p-.48)*(p-.48));
                float velocity=saturate(.48-.49*x*inv);
                float blue=velocity*velocity;
                float brilliance=(.64+1.45*blue)*inner*edge*flare*exp2(-1.63*(lr-.44));
                float heat=sat(.78-.43*(p-.41)+.34*(velocity-.5)+.081*strands);
                float3 gold=lerp(float3(.87,.28,.095),float3(1.,.67,.34),heat);
                gold=lerp(gold,float3(1.,.94,.81),pow(max(.001,heat),3.8));
                float bias=lerp(1.,.69,lens);
                return gold*(brilliance*filament*bias*1.84);
            }

            fixed4 frag(io i):SV_Target
            {
                float3 ray=normalize(i.ray);
                float reach=dot(axis,ray);
                float2 hor=float2(dot(ray,east),dot(ray,north));
                float2 p=float2(.97437*hor.x+.22495*hor.y,.97437*hor.y-.22495*hor.x);
                p/=critical*max(.23,reach);
                float b=length(p);
                float gate=step(.71,reach);
                float2 radial=p/max(b,.0001);
                float footprint=max(.001,(length(ddx(ray))+length(ddy(ray)))*(.5/critical));
                float3 outRay=ray;
                float u=clamp((1.+sign(b-1.)*sqrt(abs(b-1.)))*.25,0.,1.);
                float lookup=(.5+383.*u)/384.;
                if(gate>0.&&b>1.&&b<8.5&&_Pulse.w>.5)
                {
                    float4 guide=tex2Dlod(_Meridian,float4(lookup,97.5/98.,0,0));
                    float2 turn=(guide.rb+guide.ga/255.)*2.-1.;
                    float3 direction=normalize(axis-reach*ray+float3(0.,.0000001,0.));
                    float3 deflect=ray*turn.x+direction*turn.y;
                    outRay=normalize(lerp(ray,deflect,1.-smoothstep(4.1,8.5,b)));
                }

                float3 tilted=float3(.94*outRay.x+.342*outRay.y,-.342*outRay.x+.94*outRay.y,outRay.z);
                float bx=atan2(tilted.x,tilted.z+.0000001)/(2.*OrbitalPi)+.52;
                float by=.50-asin(clamp(tilted.y,-1.,1.))/OrbitalPi;
                float2 uv=float2(frac(bx),clamp(by,.02,.98));
                float seam=abs(uv.x-.5)*2.;
                float3 sky=tex2D(_CinemaSky,float2(.014+.972*uv.x,uv.y)).rgb;
                sky=lerp(sky,tex2D(_CinemaSky,float2(.986-.972*uv.x,uv.y)).rgb,smoothstep(.94,1.,seam)*.5);
                float3 key=normalize(float3(-.48,.64,.60)), low=normalize(float3(.57,.22,-.79));
                float sun=max(0.,dot(outRay,key)), cold=max(0.,dot(outRay,low));
                float3 col=float3(.009,.014,.027)+sky*float3(1.05,.98,1.08);
                float3 pin=orbitalStars(uv,outRay);
                col+=pin*(1.-gate*(1.-smoothstep(1.5,4.4,b))*.92);
                col+=float3(.26,.13,.075)*(pow(sun,16.)*.35+pow(sun,650.)*.61+pow(sun,45000.)*2.4);
                col+=float3(.14,.25,.42)*pow(cold,24.)*.14;
                float2 q=i.q;
                col*=lerp(1.04,.56,smoothstep(-.15,1.0,q.x));
                float3 field=0.;
                if(gate>0.&&b<8.6)
                {
                    // Thin disk intersection in the plane through observer,
                    // impact vector and centre. The rear image is inverted.
                    float crossing=atan2(slope,-radial.y)/OrbitalPi;
                    float4 radii=tex2Dlod(_Meridian,float4(lookup,(.5+96.*crossing)/98.,0,0));
                    float2 inv=(radii.rb+radii.ga/255.)*1.25;
                    float phi=.1591549431*atan2(p.y,p.x*slope+.0000001);
                    float mip=max(0.,log2(footprint*104.));
                    float plane=1.-smoothstep(.029,.19,abs(radial.y));
                    float3 front=0.,back=0.;
                    if (inv.x>.116&&inv.x<1.01)
                        front=sheet(inv.x,phi,p.x,mip+.3+plane*1.14,0.,_Pulse.y);
                    if (inv.y>.116&&inv.y<1.01)
                        back=sheet(inv.y,phi+.5,p.x,mip+1.48,1.,_Pulse.y);
                    float occlusion=smoothstep(.135,.30,inv.x)*(1.-smoothstep(.86,.995,inv.x));
                    back*=1.-occlusion;
                    float d=abs(b-1.);
                    float aa=.004+.56*footprint;
                    float beam=exp2(-1.23*d*d/(aa*aa))*(.012/aa);
                    float w=sat(.54-.38*radial.x);
                    float halo=.44*exp2(-d*27.)+.18*exp2(-d*5.9);
                    float3 rim=float3(1.,.77,.44)*(beam*1.16+halo)*(.42+1.02*w);
                    float shell=smoothstep(.992,1.067,b);
                    float haze=exp2(-abs(p.y)*.92-.47*abs(p.x))*shell;
                    haze*=1.-smoothstep(5.2,8.5,b);
                    field=RadialLight(front+back+rim+float3(.255,.109,.046)*haze);
                    col*=smoothstep(1.,1.32,b);
                }
                float title=(1.-smoothstep(-.45,-.20,q.x))*smoothstep(.34,.73,q.y);
                float dim=(1.-.84*smoothstep(.18,.88,-q.y))*(1.-.78*title)*(1.-.55*smoothstep(.61,.92,q.y));
                col=col*(1.-.82*field)+field*dim;
                float mask=1.-.14*smoothstep(.42,1.51,length(q*float2(.80,1.)));
                return fixed4(pow(max(col*mask,float3(0.,0.,0.)),float3(.94,.94,.94)),1.);
            }
            ENDCG
        }
    }
}
