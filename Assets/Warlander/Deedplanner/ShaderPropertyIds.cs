using UnityEngine;

namespace Warlander.Deedplanner
{
    public static class ShaderPropertyIds
    {
        public static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        public static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        public static readonly int AlphaCutoff = Shader.PropertyToID("_SurfaceCutoff");
        public static readonly int FinishMask = Shader.PropertyToID("_FinishMask");
        public static readonly int FinishWeights = Shader.PropertyToID("_FinishWeights");
        public static readonly int FinishEmission = Shader.PropertyToID("_FinishEmission");
        public static readonly int PrimaryDye = Shader.PropertyToID("_PrimaryDye");
        public static readonly int SecondaryDye = Shader.PropertyToID("_SecondaryDye");
        public static readonly int MaterialTint = Shader.PropertyToID("_MaterialTint");
        public static readonly int OcclusionMap = Shader.PropertyToID("_OcclusionMap");
        public static readonly int OcclusionStrength = Shader.PropertyToID("_OcclusionStrength");
        public static readonly int HeightScale = Shader.PropertyToID("_HeightScale");
        public static readonly int BridgesPavementParallax = Shader.PropertyToID("_BridgesPavementParallax");
        public static readonly int CavesPavementParallax = Shader.PropertyToID("_CavesPavementParallax");
        public static readonly int SpecularRange = Shader.PropertyToID("_SpecularRange");
        public static readonly int NormalMap = Shader.PropertyToID("_NormalMap");
        public static readonly int NormalStrength = Shader.PropertyToID("_NormalStrength");
        public static readonly int Color = Shader.PropertyToID("_Color");  // for SimpleLineShader (Built-in Cg shader)
        public static readonly int Glossiness = Shader.PropertyToID("_Glossiness");
        public static readonly int CaveOverview = Shader.PropertyToID("_CaveOverview");
    public static readonly int ShearX = Shader.PropertyToID("_ShearX");
    public static readonly int ShearY = Shader.PropertyToID("_ShearY");
    public static readonly int ShearZ = Shader.PropertyToID("_ShearZ");
    }
}
