Shader "Hidden/PortUnused/9f28a09f0aa073748a14e2385daa1556" {
	Properties {
	}
	SubShader{
		Tags { "RenderType" = "Opaque" }
		LOD 200
		Pass
		{
			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			float4x4 unity_ObjectToWorld;
			float4x4 unity_MatrixVP;
			struct Vertex_Stage_Input { float4 pos : POSITION; };
			struct Vertex_Stage_Output { float4 pos : SV_POSITION; };
			Vertex_Stage_Output vert(Vertex_Stage_Input input)
			{
				Vertex_Stage_Output output;
				output.pos = mul(unity_MatrixVP, mul(unity_ObjectToWorld, input.pos));
				return output;
			}
			float4 frag(Vertex_Stage_Output input) : SV_TARGET
			{
				return float4(1.0, 1.0, 1.0, 1.0);
			}
			ENDHLSL
		}
	}
	Fallback Off
}
