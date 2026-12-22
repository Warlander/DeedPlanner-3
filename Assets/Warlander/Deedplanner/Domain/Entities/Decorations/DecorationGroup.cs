using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Warlander.Deedplanner.Domain.Entities.Decorations
{
    public sealed class DecorationVariant
    {
        public DecorationData Data { get; }
        public string Name { get; }
        public string Material { get; }
        public Color32? Swatch { get; }
        public bool Original { get; }

        public DecorationVariant(DecorationData data, string name, string material, Color32? swatch, bool original)
        {
            Data = data;
            Name = name;
            Material = material;
            Swatch = swatch;
            Original = original;
        }

        public PlacementFinish ForPlacement(PlacementFinish selection) =>
            new PlacementFinish(Material, selection.Primary, selection.Secondary);
    }

    public sealed class DecorationGroup
    {
        private readonly Dictionary<string, DecorationVariant> _variants = new Dictionary<string, DecorationVariant>();
        private readonly Dictionary<DecorationData, DecorationVariant> _originals =
            new Dictionary<DecorationData, DecorationVariant>();

        public DecorationData Base { get; }
        public string Name { get; }
        public FinishOptions Options { get; }

        public DecorationGroup(DecorationData baseData, string name, string label,
            IReadOnlyList<DecorationVariant> variants)
        {
            Base = baseData;
            Name = name;
            var choices = new List<FinishChoice>(variants.Count);
            var targets = new HashSet<DecorationData>();
            foreach (DecorationVariant variant in variants)
            {
                DecorationData data = variant.Data;
                if (data.Group != null || data.Type != Base.Type || data.FixedRotation != Base.FixedRotation ||
                    data.Finish.EmitsLight != Base.Finish.EmitsLight ||
                    !Matches(data.Finish.Primary, Base.Finish.Primary) ||
                    !Matches(data.Finish.Secondary, Base.Finish.Secondary))
                    throw new FormatException("Incompatible or already grouped variant " + data.ShortName);
                if (variant.Material != null && data.Finish.FindChoice(variant.Material) == null)
                    throw new FormatException("Unsupported material on " + data.ShortName);
                if (!_variants.TryAdd(variant.Name, variant))
                    throw new FormatException("Duplicate choice " + variant.Name);
                if (variant.Original && !_originals.TryAdd(data, variant))
                    throw new FormatException("Multiple defaults for " + data.ShortName);
                targets.Add(data);
                choices.Add(new FinishChoice(variant.Name, variant.Name, variant.Swatch));
            }
            if (!targets.Contains(Base) || targets.Count != _originals.Count)
                throw new FormatException("Every model in a variant group must have one default, including its base.");

            Options = new FinishOptions(Base.Finish.Primary, Base.Finish.Secondary, Base.Finish.Reason, label, choices);
            foreach (DecorationData target in targets) target.Group = this;
        }

        public DecorationVariant GetOriginal(DecorationData data) => _originals[data];

        internal string GetMaterialName(DecorationData data, string material)
        {
            if (material == null) return GetOriginal(data).Name;
            foreach (DecorationVariant variant in _variants.Values)
                if (variant.Data == data && variant.Material == material) return variant.Name;
            return null;
        }

        public bool SharesCategory(string[] category) =>
            _originals.Keys.All(data => data.Categories.Any(path => category.SequenceEqual(path)));

        public DecorationVariant Select(string name) =>
            name != null && _variants.TryGetValue(name, out DecorationVariant variant) ? variant : _originals[Base];

        public DecorationVariant FindByName(string text)
        {
            if (string.IsNullOrEmpty(text) || Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                return null;

            foreach (DecorationVariant original in _originals.Values)
            {
                if (original.Data.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                    return original;
            }

            foreach (DecorationVariant variant in _variants.Values)
            {
                if ((variant.Name + " " + Name).IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)
                    return variant;
            }
            return null;
        }

        private static bool Matches(DyeChannel a, DyeChannel b) => a?.Name == b?.Name && a?.Grams == b?.Grams;
    }
}
