Shader "ReUI/LiquidGlass"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        // Named capture is shared by every glass surface in this frame.
        GrabPass { "_ReUILiquidBackground" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct appdata { float4 vertex:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; float4 shape:TEXCOORD1; };
            struct v2f { float4 vertex:SV_POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; float4 grab:TEXCOORD1; float2 local:TEXCOORD2; float3 shape:TEXCOORD3; };
            sampler2D _ReUILiquidBackground;
            float4 _ReUILiquidBackground_TexelSize;
            float4 _ClipRect;
            v2f vert(appdata v)
            {
                v2f o;o.vertex=UnityObjectToClipPos(v.vertex);o.grab=ComputeGrabScreenPos(o.vertex);
                o.uv=v.uv;o.local=v.vertex.xy;o.color=v.color;o.shape=v.shape.xyz;return o;
            }
            half4 frag(v2f i):SV_Target
            {
                float2 uv=i.grab.xy/i.grab.w;
                // Physical panel dimensions keep the bevel equally thick on wide and tall controls.
                float2 size=max(i.shape.xy,1);float radius=max(i.shape.z,1);
                float2 p=(i.uv-.5)*size;
                float2 q=abs(p)-(size*.5-radius);
                float inside=max(0,radius-length(max(q,0))-min(max(q.x,q.y),0));
                float2 outward=max(q,0)*sign(p);
                if(dot(outward,outward)<.001)outward=q.x>q.y?float2(sign(p.x),0):float2(0,sign(p.y));
                outward=normalize(outward);
                half rim=exp2(-inside*.7);
                half bevel=exp2(-inside*.16);
                float2 pixel=abs(_ReUILiquidBackground_TexelSize.xy);
                uv-=outward*pixel*bevel*5.5;
                float2 blur=pixel*(2.4+bevel*2);
                half3 background=tex2D(_ReUILiquidBackground,uv).rgb*.28;
                background+=tex2D(_ReUILiquidBackground,uv+blur*float2(1,.4)).rgb*.15;
                background+=tex2D(_ReUILiquidBackground,uv+blur*float2(-1,-.4)).rgb*.15;
                background+=tex2D(_ReUILiquidBackground,uv+blur*float2(.4,-1)).rgb*.15;
                background+=tex2D(_ReUILiquidBackground,uv+blur*float2(-.4,1)).rgb*.15;
                half3 splitA=tex2D(_ReUILiquidBackground,uv+outward*pixel*1.3).rgb;
                half3 splitB=tex2D(_ReUILiquidBackground,uv-outward*pixel*1.3).rgb;
                background+=half3(splitA.r,(splitA.g+splitB.g)*.5,splitB.b)*.12;
                half light=saturate(dot(outward,normalize(float2(-.6,1))));
                half reflection=pow(saturate(1-abs(i.uv.y-(.83-i.uv.x*.19))*3),8)*.045;
                half sheen=bevel*light*.08+rim*light*.18+reflection;
                half coverage=saturate((i.color.a-.80)*5);
                half3 surface=lerp(background,i.color.rgb,lerp(.40,.94,coverage))+sheen;
                surface*=1-bevel*(1-light)*.16;
                half4 result=half4(surface,i.color.a);
                #ifdef UNITY_UI_CLIP_RECT
                result.a*=UnityGet2DClipping(i.local,_ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(result.a-.001);
                #endif
                return result;
            }
            ENDCG
        }
    }
    Fallback "UI/Default"
}
