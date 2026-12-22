using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Warlander.Deedplanner.Logging;

namespace Warlander.Deedplanner.Rendering.Assets
{
    public sealed class SurfaceFinish
    {
        private static readonly Dictionary<Renderer, int> _pending = new Dictionary<Renderer, int>();
        private static int _nextRequest;

        private readonly TextureReference _mask;
        private readonly Vector3 _solid;
        private readonly TextureReference _paintedTexture;
        private readonly TextureReference _materialTexture;
        private readonly TextureReference _litTexture;
        private readonly float _litEmission;
        private readonly bool _paintedOnSecondary;
        private readonly ICategoryLogger _logger;
        private MaterialPropertyBlock _block;
        private bool _reportedError;

        public SurfaceFinish(TextureReference mask = null, Vector3 solid = default,
            TextureReference paintedTexture = null, TextureReference materialTexture = null,
            bool paintedOnSecondary = false, ICategoryLogger logger = null, TextureReference litTexture = null,
            float litEmission = 0)
        {
            _mask = mask;
            _solid = solid;
            _paintedTexture = paintedTexture;
            _materialTexture = materialTexture;
            _litTexture = litTexture;
            _litEmission = litEmission;
            _paintedOnSecondary = paintedOnSecondary;
            _logger = logger;
        }

        public void Apply(Renderer renderer, Color32? primary, Color32? secondary, Vector3? tint, bool wall,
            bool lit = false, float emission = 0)
        {
            _ = ApplyAsync(renderer, primary, secondary, tint, wall, lit, emission);
        }

        public async Task ApplyAsync(Renderer renderer, Color32? primary, Color32? secondary, Vector3? tint, bool wall,
            bool lit = false, float emission = 0)
        {
            if (!renderer) return;
            bool illuminated = lit && _litTexture != null;
            bool active = illuminated || (_mask != null || _solid != Vector3.zero) &&
                (primary.HasValue || secondary.HasValue || tint.HasValue);
            if (!active && !renderer.HasPropertyBlock())
            {
                _pending.Remove(renderer);
                return;
            }

            // A preview can change again before its previous textures arrive.
            int request = ++_nextRequest;
            _pending[renderer] = request;
            try
            {
                bool painted = primary.HasValue || (_paintedOnSecondary && secondary.HasValue);
                TextureReference replacement = illuminated ? _litTexture :
                    painted ? _paintedTexture : tint.HasValue ? _materialTexture : null;
                Texture2D mask = null, albedo = null, normal = null, occlusion = null;
                if (active && _mask != null)
                {
                    mask = await _mask.LoadForRenderingAsync();
                    if (!mask) return;
                }
                if (replacement != null)
                {
                    albedo = await replacement.LoadForRenderingAsync();
                    if (!albedo || albedo == Texture2D.whiteTexture) return;
                    normal = await replacement.LoadOrGetNormalAsync();
                    occlusion = await replacement.LoadOrGetOcclusionAsync();
                }
                if (!renderer || !_pending.TryGetValue(renderer, out int current) || current != request) return;

                _block ??= new MaterialPropertyBlock();
                renderer.GetPropertyBlock(_block);
                bool previous = _block.HasVector(ShaderPropertyIds.FinishWeights);
                if (!active && !previous) return;

                if (mask) _block.SetTexture(ShaderPropertyIds.FinishMask, mask);
                Vector4 weights = mask ? new Vector4(0, 0, 0, 1) : (Vector4)_solid;
                _block.SetVector(ShaderPropertyIds.FinishWeights, active ? weights : Vector4.zero);
                _block.SetFloat(ShaderPropertyIds.FinishEmission, illuminated ? _litEmission : emission);
                _block.SetVector(ShaderPropertyIds.PrimaryDye, DyeFactor(primary, wall));
                _block.SetVector(ShaderPropertyIds.SecondaryDye, DyeFactor(secondary, wall));
                _block.SetVector(ShaderPropertyIds.MaterialTint,
                    tint.HasValue && !primary.HasValue ? Linear(tint.Value) : Vector3.one);
                if (albedo || previous)
                    SetTextures(renderer.sharedMaterial, replacement, albedo, normal, occlusion);
                renderer.SetPropertyBlock(_block);
            }
            catch (Exception exception)
            {
                if (_logger == null) throw;
                if (_reportedError) return;
                _reportedError = true;
                _logger.Warning("Unable to apply a surface finish: " + exception.Message);
            }
            finally
            {
                if (_pending.TryGetValue(renderer, out int current) && current == request) _pending.Remove(renderer);
            }
        }

        private void SetTextures(Material original, TextureReference replacement, Texture2D albedo,
            Texture2D normal, Texture2D occlusion)
        {
            if (albedo)
            {
                _block.SetTexture(ShaderPropertyIds.BaseMap, albedo);
                _block.SetFloat(ShaderPropertyIds.AlphaCutoff, replacement.AlphaCutoff);
            }
            else if (original && _block.HasTexture(ShaderPropertyIds.BaseMap))
            {
                _block.SetTexture(ShaderPropertyIds.BaseMap, original.GetTexture(ShaderPropertyIds.BaseMap) ?? Texture2D.whiteTexture);
                if (original.HasProperty(ShaderPropertyIds.AlphaCutoff))
                    _block.SetFloat(ShaderPropertyIds.AlphaCutoff, original.GetFloat(ShaderPropertyIds.AlphaCutoff));
            }

            if (normal)
            {
                _block.SetTexture(ShaderPropertyIds.NormalMap, normal);
                _block.SetFloat(ShaderPropertyIds.NormalStrength, 1);
                _block.SetVector(ShaderPropertyIds.SpecularRange, new Vector4(replacement.SpecularRange.x, replacement.SpecularRange.y, 0, 0));
            }
            else if (original && _block.HasTexture(ShaderPropertyIds.NormalMap) && original.HasProperty(ShaderPropertyIds.NormalMap))
            {
                _block.SetTexture(ShaderPropertyIds.NormalMap, original.GetTexture(ShaderPropertyIds.NormalMap) ?? Texture2D.normalTexture);
                _block.SetFloat(ShaderPropertyIds.NormalStrength, original.GetFloat(ShaderPropertyIds.NormalStrength));
                _block.SetVector(ShaderPropertyIds.SpecularRange, original.GetVector(ShaderPropertyIds.SpecularRange));
            }

            if (occlusion)
            {
                _block.SetTexture(ShaderPropertyIds.OcclusionMap, occlusion);
                _block.SetFloat(ShaderPropertyIds.OcclusionStrength, 0.35f);
                _block.SetFloat(ShaderPropertyIds.HeightScale, replacement.HeightScale);
            }
            else if (original && _block.HasTexture(ShaderPropertyIds.OcclusionMap) && original.HasProperty(ShaderPropertyIds.OcclusionMap))
            {
                _block.SetTexture(ShaderPropertyIds.OcclusionMap, original.GetTexture(ShaderPropertyIds.OcclusionMap) ?? Texture2D.whiteTexture);
                _block.SetFloat(ShaderPropertyIds.OcclusionStrength, original.GetFloat(ShaderPropertyIds.OcclusionStrength));
                _block.SetFloat(ShaderPropertyIds.HeightScale, original.GetFloat(ShaderPropertyIds.HeightScale));
            }
        }

        private static Vector3 DyeFactor(Color32? color, bool wall)
        {
            if (!color.HasValue) return Vector3.one;
            Color32 rgb = color.Value;
            Vector3 multiplier;
            if (rgb.r == rgb.g && rgb.g == rgb.b)
            {
                float channel = rgb.r / 255f;
                multiplier = Vector3.one * (wall ? Mathf.Lerp(0.30f, 0.70f, channel) : Mathf.Lerp(0.15f, 0.85f, channel));
            }
            else
            {
                multiplier = new Vector3(rgb.r, rgb.g, rgb.b) / 255f + Vector3.one * 0.22f;
            }
            return wall ? multiplier : Vector3.Max(Vector3.one * 0.03f, Linear(multiplier));
        }

        private static Vector3 Linear(Vector3 multiplier)
        {
            return new Vector3(Mathf.Pow(multiplier.x, 2.2f), Mathf.Pow(multiplier.y, 2.2f), Mathf.Pow(multiplier.z, 2.2f));
        }
    }
}
