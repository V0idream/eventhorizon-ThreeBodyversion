Shader "ShipCells"
{
Properties {
	_MainTex ("Texture", 2D) = "white" {}
}

SubShader {
	Tags
	{ 
		"Queue"="Transparent" 
		"IgnoreProjector"="True" 
		"RenderType"="Transparent" 
		"PreviewType"="Plane"
		"CanUseSpriteAtlas"="True"
	}
	
	Lighting Off
	ZWrite Off
	Blend SrcAlpha OneMinusSrcAlpha
	
	Pass {  
		CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag			
			#include "UnityCG.cginc"

			struct appdata_t {
				float4 vertex : POSITION;
				float2 texcoord : TEXCOORD0;
				float4 layout : TEXCOORD1;
				float4 color    : COLOR0;
			};

			struct v2f {
				float4 vertex  : SV_POSITION;
				half2 texcoord : TEXCOORD0;
				float4 layout : TEXCOORD1;
				fixed4 color : COLOR0;
			};

			sampler2D _MainTex;
			sampler2D _Detail;
			fixed4 _Color;
			
			v2f vert (appdata_t v)
			{
				v2f o;
				o.vertex = UnityObjectToClipPos(v.vertex);
				o.texcoord = v.texcoord;
				o.color = v.color;
				o.layout = v.layout;
				return o;
			}
			
			fixed4 frag (v2f i) : SV_Target
			{
				// TEXCOORD1 is set only on the editor hull. Selection/locked overlays retain legacy art.
				if (i.layout.z > 3.5)
				{
					float2 p = abs(frac(i.layout.xy) - .5);
					// Use the unwrapped cell coordinates for stable sub-pixel lines.
                    float lineAA = clamp(max(fwidth(i.layout.x),fwidth(i.layout.y)), .009, .36);
                    float border = max(.030, .57 * lineAA);
                    float frame = smoothstep(.5-border-.45*lineAA, .5-border+.45*lineAA, max(p.x,p.y));
					float marks = 0;
					// Weapon = cross at top; special tech = diamond; engine = parallel strokes.
					float2 g = abs(frac(i.layout.xy) - float2(.5,.18));
					float stroke = .040 + lineAA * .10;
					if(i.layout.z > 4.5 && i.layout.z < 5.5)
						marks = max((1-smoothstep(stroke,stroke+.025,g.x))*step(g.y,.115),
						            (1-smoothstep(stroke,stroke+.025,g.y))*step(g.x,.115));
					else if(i.layout.z > 5.5 && i.layout.z < 6.5)
						marks = (1-smoothstep(stroke,stroke+.025,abs(g.x+g.y-.102)));
					else if(i.layout.z > 6.5)
						marks = (1-smoothstep(stroke,stroke+.025,abs(g.x-.066)))*step(g.y,.094);
					// At far zoom the type marks fade out instead of turning into moire.
					marks *= 1 - smoothstep(.095,.24,lineAA);
					// Keep the hull visible while preserving the actual slot class at
                    // phone scale. Mixed slots retain both individually tinted triangles.
                    half special = (i.layout.z > 5.5 && i.layout.z < 6.5) ? 1.0 : 0.0;
                    half opacity = lerp(.335, .465, special) + frame*.275 + marks*.32;
                    half3 ink = lerp(i.color.rgb, half3(.95,.99,1), .125*frame + .38*marks);
                    // Spare the purple hull's midtones. Only the body class (4)
                    // gets lighter glass. At the rim preserve the original ink
                    // and opacity; selected, locked and specialist cells bypass it.
                    if (i.layout.z < 4.5)
                    {
                        half inner = step(i.color.b,i.color.g);
                        half center = 1.0h - frame;
                        half3 glass = lerp(half3(.08,.45,1),half3(.10,1,.24),inner);
                        ink = lerp(ink,glass,center);
                        opacity -= center * lerp(.152,.175,inner);
                    }
                    return fixed4(ink, saturate(opacity));
				}
				fixed4 c = tex2D(_MainTex, i.texcoord) * i.color;
				return c;
			}
		ENDCG
	}
}

}
