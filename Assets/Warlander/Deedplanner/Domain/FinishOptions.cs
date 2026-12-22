using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Warlander.Deedplanner.Rendering.Assets;

namespace Warlander.Deedplanner.Domain
{
    public sealed class DyeChannel
    {
        public string Name { get; }
        public int Grams { get; }

        public static string FormatAmount(long grams) => grams < 1000 ? grams + " g"
            : (grams / 1000m).ToString("0.###", CultureInfo.InvariantCulture) + " kg";

        public DyeChannel(string name, int grams)
        {
            Name = name;
            Grams = grams;
        }
    }

    public sealed class FinishChoice
    {
        public string Id { get; }
        public string Name { get; }
        public Color32? Swatch { get; }
        public Vector3? Tint { get; }

        public FinishChoice(string id, string name, Color32? swatch = null, Vector3? tint = null)
        {
            Id = id;
            Name = name;
            Swatch = swatch;
            Tint = tint;
        }
    }

    public sealed class FinishOptions
    {
        public static FinishOptions Fixed { get; } = new FinishOptions();

        private readonly IReadOnlyList<FinishChoice> _choices;
        private readonly FinishSurface[] _surfaces;
        private readonly FinishLight _light;
        private readonly bool _wall;

        public string MaterialLabel { get; }
        public string DisplayName { get; }
        public DyeChannel Primary { get; }
        public DyeChannel Secondary { get; }
        public string Reason { get; }
        internal bool EmitsLight => _light != null;
        internal float LightIntensity => _light?.Intensity ?? 0;

        public FinishOptions(DyeChannel primary = null, DyeChannel secondary = null,
            string reason = null, string materialLabel = null,
            IReadOnlyList<FinishChoice> choices = null)
        {
            Primary = primary;
            Secondary = secondary;
            Reason = reason;
            MaterialLabel = materialLabel;
            _choices = choices ?? Array.Empty<FinishChoice>();
            _surfaces = Array.Empty<FinishSurface>();
        }

        internal FinishOptions(DyeChannel primary, DyeChannel secondary, string reason,
            string materialLabel, IReadOnlyList<FinishChoice> choices,
            FinishSurface[] surfaces, FinishLight light, bool wall, string displayName)
            : this(primary, secondary, reason, materialLabel, choices)
        {
            _surfaces = surfaces;
            _light = light;
            _wall = wall;
            DisplayName = displayName;
        }

        public IReadOnlyList<FinishChoice> GetChoices() => _choices;

        public FinishChoice FindChoice(string id)
        {
            for (int i = 0; i < _choices.Count; i++)
            {
                if (_choices[i].Id == id) return _choices[i];
            }
            return null;
        }

        public Light Apply(GameObject model, PlacementFinish finish, bool bottom = false)
        {
            if (finish == default) return null;

            Light light = null;
            Color32? primary = Primary == null ? null : finish.Primary;
            Color32? secondary = Secondary == null ? null : finish.Secondary;
            Vector3? tint = finish.Material == null ? null : FindChoice(finish.Material)?.Tint;
            if (_light != null && primary.HasValue)
            {
                light = _light.Attach(model, primary.Value);
                primary = null;
            }

            if (_surfaces.Length == 0 || (!light && !primary.HasValue && !secondary.HasValue && !tint.HasValue)) return light;
            foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                string mesh = renderer.name;
                foreach (FinishSurface surface in _surfaces)
                {
                    if (!surface.Matches(mesh, bottom)) continue;
                    surface.Finish.Apply(renderer, primary, secondary, tint, _wall,
                        light != null, surface.Emission(finish.Material));
                    break;
                }
            }
            return light;
        }
    }

    internal sealed class FinishSurface
    {
        private readonly string _mesh;
        private readonly bool? _bottom;
        private readonly Dictionary<string, float> _emission;
        public SurfaceFinish Finish { get; }
        public int Specificity => (_mesh != null ? 2 : 0) + (_bottom.HasValue ? 1 : 0);

        public FinishSurface(string mesh, bool? bottom, SurfaceFinish finish, Dictionary<string, float> emission = null)
        {
            _mesh = mesh;
            _bottom = bottom;
            Finish = finish;
            _emission = emission;
        }

        public float Emission(string material) =>
            material != null && _emission != null && _emission.TryGetValue(material, out float value) ? value : 0;

        public bool Matches(string mesh, bool bottom) => (_mesh == null || _mesh == mesh)
            && (!_bottom.HasValue || _bottom.Value == bottom);
    }
}
