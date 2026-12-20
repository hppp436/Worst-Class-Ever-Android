Shader "Hidden/Universal Render Pipeline/LensFlareDataDriven"
{
    SubShader
    {
        Tags{ "RenderPipeline" = "UniversalPipeline" }
        
        // Additive
        Pass
        {
            Name "LensFlareAdditive"
            Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
            LOD 100

            Blend One One
            ZWrite Off
            Cull Off
            ZTest Always

            HLSLPROGRAM

            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma exclude_renderers gles

            #pragma multi_compile_fragment _ FLARE_CIRCLE FLARE_POLYGON
            #pragma multi_compile_fragment _ FLARE_INVERSE_SDF

            #pragma multi_compile_vertex _ FLARE_OPENGL3_OR_OPENGLCORE

            #pragma multi_compile _ FLARE_HAS_OCCLUSION

            #include "Assets/ShaderPackages/Core/ShaderLibrary/Common.hlsl"

            #include "Assets/ShaderPackages/Universal/ShaderLibrary/Core.hlsl"
            #include "Assets/ShaderPackages/Universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Assets/ShaderPackages/Universal/ShaderLibrary/UnityInput.hlsl"
            #include "Assets/ShaderPackages/Universal/Shaders/PostProcessing/Common.hlsl"

            #include "Assets/ShaderPackages/Core/Runtime/PostProcessing/Shaders/LensFlareCommon.hlsl"

            ENDHLSL
        }
        // Screen
        Pass
        {
            Name "LensFlareScreen"
            Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
            LOD 100

            Blend One OneMinusSrcColor
            BlendOp Max
            ZWrite Off
            Cull Off
            ZTest Always

            HLSLPROGRAM

            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma exclude_renderers gles

            #pragma multi_compile_fragment _ FLARE_CIRCLE FLARE_POLYGON
            #pragma multi_compile_fragment _ FLARE_INVERSE_SDF

            #pragma multi_compile_vertex _ FLARE_OPENGL3_OR_OPENGLCORE

            #pragma multi_compile _ FLARE_HAS_OCCLUSION

            #include "Assets/ShaderPackages/Core/ShaderLibrary/Common.hlsl"

            #include "Assets/ShaderPackages/Universal/ShaderLibrary/Core.hlsl"
            #include "Assets/ShaderPackages/Universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Assets/ShaderPackages/Universal/ShaderLibrary/UnityInput.hlsl"
            #include "Assets/ShaderPackages/Universal/Shaders/PostProcessing/Common.hlsl"

            #include "Assets/ShaderPackages/Core/Runtime/PostProcessing/Shaders/LensFlareCommon.hlsl"

            ENDHLSL
        }
        // Premultiply
        Pass
        {
            Name "LensFlarePremultiply"
            Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
            LOD 100

            Blend One OneMinusSrcAlpha
            ColorMask RGB
            ZWrite Off
            Cull Off
            ZTest Always

            HLSLPROGRAM

            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma exclude_renderers gles

            #pragma multi_compile_fragment _ FLARE_CIRCLE FLARE_POLYGON
            #pragma multi_compile_fragment _ FLARE_INVERSE_SDF

            #pragma multi_compile_vertex _ FLARE_OPENGL3_OR_OPENGLCORE

            #pragma multi_compile _ FLARE_HAS_OCCLUSION

            #include "Assets/ShaderPackages/Core/ShaderLibrary/Common.hlsl"

            #include "Assets/ShaderPackages/Universal/ShaderLibrary/Core.hlsl"
            #include "Assets/ShaderPackages/Universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Assets/ShaderPackages/Universal/ShaderLibrary/UnityInput.hlsl"
            #include "Assets/ShaderPackages/Universal/Shaders/PostProcessing/Common.hlsl"

            #include "Assets/ShaderPackages/Core/Runtime/PostProcessing/Shaders/LensFlareCommon.hlsl"

            ENDHLSL
        }
        // Lerp
        Pass
        {
            Name "LensFlareLerp"
            Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
            LOD 100

            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            ZWrite Off
            Cull Off
            ZTest Always

            HLSLPROGRAM

            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma exclude_renderers gles

            #pragma multi_compile_fragment _ FLARE_CIRCLE FLARE_POLYGON
            #pragma multi_compile_fragment _ FLARE_INVERSE_SDF

            #pragma multi_compile_vertex _ FLARE_OPENGL3_OR_OPENGLCORE

            #pragma multi_compile _ FLARE_HAS_OCCLUSION

            #include "Assets/ShaderPackages/Core/ShaderLibrary/Common.hlsl"

            #include "Assets/ShaderPackages/Universal/ShaderLibrary/Core.hlsl"
            #include "Assets/ShaderPackages/Universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Assets/ShaderPackages/Universal/ShaderLibrary/UnityInput.hlsl"
            #include "Assets/ShaderPackages/Universal/Shaders/PostProcessing/Common.hlsl"

            #include "Assets/ShaderPackages/Core/Runtime/PostProcessing/Shaders/LensFlareCommon.hlsl"

            ENDHLSL
        }
        // OcclusionOnly
        Pass
        {
            Name "LensFlareOcclusion"

            Blend Off
            Cull Off
            ZWrite Off
            ZTest Always

            HLSLPROGRAM

            #pragma target 3.0
            #pragma vertex vertOcclusion
            #pragma fragment fragOcclusion
            #pragma exclude_renderers gles

            #include "Assets/ShaderPackages/Core/ShaderLibrary/Common.hlsl"
            #include "Assets/ShaderPackages/Universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            #define FLARE_COMPUTE_OCCLUSION
            #include "Assets/ShaderPackages/Core/Runtime/PostProcessing/Shaders/LensFlareCommon.hlsl"

            ENDHLSL
        }
    }
}
