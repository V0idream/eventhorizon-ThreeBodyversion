Shader "ReUI/Hangar/Waterdrop"
{
    SubShader
    {
        Pass
        {
            Cull Back ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"
            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; };
            struct Interp { float4 pos:SV_POSITION; float3 n:TEXCOORD0; float3 view:TEXCOORD1; };
            Interp Vert(Input v)
            {
                Interp o; o.pos=UnityObjectToClipPos(v.vertex);
                o.n=UnityObjectToWorldNormal(v.normal);
                o.view=_WorldSpaceCameraPos-mul(unity_ObjectToWorld,v.vertex).xyz;
                return o;
            }
            fixed4 Frag(Interp i):SV_Target
            {
                float3 n=normalize(i.n), view=normalize(i.view);
                float3 r=reflect(-view,n);
                float3 sun=normalize(float3(-.28,.65,.706));
                float polar=smoothstep(.025,.59,r.y);
                float spec=pow(saturate(dot(r,sun)),88.0);
                float rim=pow(1.0-saturate(dot(n,view)),4.5);
                // Broad cool key, narrow lunar horizon and warm stellar glint.
                // Bands are in world reflection space, not painted on the mesh.
                // Reflect the fixed planet and distant starlight, not a scrolling overlay.
                float cusp=r.y+.28+sin(r.x*4.4)*.063;
                float band=exp2(-19.0*abs(cusp));
                float edge=exp2(-53.0*abs(cusp+.035));
                float reflector=smoothstep(.16,.31,r.x)*(1.0-smoothstep(.36,.84,r.x))
                    * exp2(-4.9*abs(r.y-.32+r.x*.17));
                float3 col=lerp(float3(.011,.014,.021),float3(.56,.64,.72),polar)
                    +band*float3(.22,.32,.47)+edge*float3(.41,.49,.57)
                    +reflector*float3(.13,.135,.115)
                    +spec*float3(.68,.51,.37)+rim*float3(.075,.105,.135);
                col = 1.26*col/(.40+col);
                return fixed4(col,1);
            }
            ENDCG
        }
    }
}
