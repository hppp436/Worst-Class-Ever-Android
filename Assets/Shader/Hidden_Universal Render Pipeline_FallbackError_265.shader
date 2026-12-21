Shader "Hidden/PortUnused/9d4c37fb01120664dbe8d8ff0e5551dc" {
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
