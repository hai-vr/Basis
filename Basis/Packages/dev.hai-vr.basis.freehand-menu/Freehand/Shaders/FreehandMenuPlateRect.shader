// The plate of the knocked-out bookmark (the bookmark of the page the player is on, in the bookmarks bar): a rounded rectangle of the label's colour, drawn wherever the knocked-out label did
// not write the stencil (FreehandMenuKnock*.shader, bit 128), so the label is punched out of it. Like FreehandMenuRect*.shader it is a text of 24 dots that the shader turns into a strip of
// 24 cells, so the rectangle is bent onto the sphere the menu lies on exactly like the label (a single quad would only have its four corners on the sphere).
//  - Size: the object's scale is (width, height, sphere radius) in metres. The origin is the centre of the rectangle, -z points at the player.
//  - Colour: the vertex colour (the text's colour) holds the plate's colour in rgb and the corner radius, as a fraction of the height, in alpha.
Shader "HaiVr/FreehandMenuPlateRect" {

Properties {
	_MainTex ("Font Atlas", 2D) = "white" {}
	[HideInInspector] _Fade ("Fade of the menu (set by the menu)", Range(0,1)) = 1
}

SubShader {

	Tags
	{
		"Queue"="Overlay+1"
		"IgnoreProjector"="True"
		"RenderType"="Transparent"
	}

	Stencil { Ref 128 ReadMask 128 WriteMask 128 Comp NotEqual Pass Keep }

	Cull Off
	ZWrite Off
	Lighting Off
	Fog { Mode Off }
	ZTest Always
	Blend One OneMinusSrcAlpha

	Pass {
		CGPROGRAM
		#pragma target 3.5
		#pragma vertex VertShader
		#pragma fragment PixShader
		#include "UnityCG.cginc"

		#define CELLS 24.0

		float _Fade;

		struct vertex_t
		{
			UNITY_VERTEX_INPUT_INSTANCE_ID
			float4	position		: POSITION;
			fixed4	color			: COLOR;
		};

		struct pixel_t
		{
			UNITY_VERTEX_INPUT_INSTANCE_ID
			UNITY_VERTEX_OUTPUT_STEREO
			float4	position		: SV_POSITION;
			float2	local			: TEXCOORD0;		// metres from the centre of the rectangle, flat
			float4	par				: TEXCOORD1;		// width, height, corner radius (metres), 1
			fixed3	col				: TEXCOORD2;		// the colour of the plate
		};

		pixel_t VertShader(vertex_t input, uint vid : SV_VertexID)
		{
			pixel_t output;
			UNITY_INITIALIZE_OUTPUT(pixel_t, output);
			UNITY_SETUP_INSTANCE_ID(input);
			UNITY_TRANSFER_INSTANCE_ID(input, output);
			UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

			float W = length(float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20));
			float H = length(float3(unity_ObjectToWorld._m01, unity_ObjectToWorld._m11, unity_ObjectToWorld._m21));
			float R = length(float3(unity_ObjectToWorld._m02, unity_ObjectToWorld._m12, unity_ObjectToWorld._m22));

			// quad number = cell of the strip; corner of the quad (TMP: 0 bottom-left, 1 top-left, 2 top-right, 3 bottom-right)
			uint cell = vid >> 2;
			uint cn = vid & 3u;
			float cu = (cn == 2u || cn == 3u) ? 1 : 0;
			float cv = (cn == 1u || cn == 2u) ? 1 : 0;
			float2 lp = float2(((float)cell + cu) / CELLS - 0.5, cv - 0.5) * float2(W, H);

			// wrapped onto the sphere, keeping the arc length (as in the text shader): the radius is the z scale
			float d = length(lp);
			float th = min(d / max(R, 0.0001), 1.2);
			float k = th > 0.0001 ? sin(th) / th : 1;
			float2 bent = lp * k;
			float4 vert = float4(bent.x / max(W, 0.00001), bent.y / max(H, 0.00001), -(1 - cos(th)), 1);

			output.position = UnityObjectToClipPos(vert);
			output.local = lp;
			output.par = float4(W, H, input.color.a * H, 1);
			output.col = input.color.rgb;
			return output;
		}

		fixed4 PixShader(pixel_t input) : SV_Target
		{
			UNITY_SETUP_INSTANCE_ID(input);
			float2 half2 = input.par.xy * 0.5;
			float r = min(input.par.z, min(half2.x, half2.y));
			float2 q = abs(input.local) - (half2 - r);
			float d = length(max(q, 0)) + min(max(q.x, q.y), 0) - r;
			float cov = saturate(0.5 - d / max(fwidth(d), 0.000001));
			if (cov <= 0.01) discard;   // outside the corner: it must not write the stencil, or the rectangle next to it would have a notch
			return fixed4(input.col * cov, cov) * _Fade;   // premultiplied; opaque unless the menu is fading
		}
		ENDCG
	}
}

Fallback Off
}
