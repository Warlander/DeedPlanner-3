Shader "DeedPlanner/Ghost"
{
    Properties
    {
        [MainTexture]
        _BaseMap   ("Texture",  2D)    = "white" {}
        [MainColor][HDR]
        _BaseColor ("Color",   Color) = (0, 1, 0, 0.3)
        [HideInInspector] _SurfaceCutoff ("Alpha cutoff", Range(0, 1)) = 0.5
        [HideInInspector] _ShearY ("Shear Y", Vector) = (0, 0, 0, 0)
        [HideInInspector][NoScaleOffset] _FinishMask ("Finish mask", 2D) = "black" {}
        [HideInInspector] _FinishWeights ("Finish weights", Vector) = (0, 0, 0, 0)
        [HideInInspector] _PrimaryDye ("Primary dye", Vector) = (1, 1, 1, 0)
        [HideInInspector] _SecondaryDye ("Secondary dye", Vector) = (1, 1, 1, 0)
        [HideInInspector] _MaterialTint ("Material tint", Vector) = (1, 1, 1, 0)
        [HideInInspector] _FinishEmission ("Finish emission", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType"     = "Transparent"
            // One step above water (also Transparent) so ghost previews and invalid
            // tints never lose the back-to-front sort against the water plane.
            "Queue"          = "Transparent+1"
        }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            Blend  SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull   Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex   vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "SurfaceFinish.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_FinishMask);
            SAMPLER(sampler_FinishMask);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                float  _SurfaceCutoff;
                float4 _ShearY;
                float4 _FinishWeights;
                float4 _PrimaryDye;
                float4 _SecondaryDye;
                float4 _MaterialTint;
                float _FinishEmission;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                IN.positionOS.y += dot(IN.positionOS.xz, _ShearY.xy);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv         = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 texSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                clip(texSample.a - _SurfaceCutoff);
                float3 albedo;
                SurfaceFinish_float(texSample.rgb, IN.uv, ddx(IN.uv), ddy(IN.uv),
                    UnityBuildTexture2DStructNoScaleNoTexelSize(_FinishMask), _FinishWeights,
                    _PrimaryDye.rgb, _SecondaryDye.rgb, _MaterialTint.rgb, albedo);

                half4 color;
                color.rgb = albedo * (1.0 + _FinishEmission) * _BaseColor.rgb;
                // Multiply texture alpha (silhouette cutout) with the ghost alpha.
                // If the texture has no alpha channel (DXT1), texSample.a == 1 and
                // the entire mesh renders at the ghost's configured opacity.
                color.a = texSample.a * _BaseColor.a;
                return color;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
