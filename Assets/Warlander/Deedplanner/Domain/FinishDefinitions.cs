using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using UnityEngine;
using Warlander.Deedplanner.Domain.Entities.Decorations;
using Warlander.Deedplanner.Logging;
using Warlander.Deedplanner.Rendering.Assets;

namespace Warlander.Deedplanner.Domain
{
    public sealed class FinishDefinitions
    {
        private readonly Dictionary<string, Palette> _palettes = new Dictionary<string, Palette>();
        private readonly Dictionary<string, XmlElement> _groups = new Dictionary<string, XmlElement>();
        private readonly IWurmAssetFacade _assets;
        private readonly ICategoryLogger _logger;

        public FinishDefinitions(IWurmAssetFacade assets, ICategoryLogger logger)
        {
            _assets = assets;
            _logger = logger;
        }

        public void ReadPalettes(XmlDocument document)
        {
            foreach (XmlElement element in document.SelectNodes("/entities/palettes/palette"))
            {
                try
                {
                    ReadPalette(element);
                }
                catch (FormatException error) when (_logger != null)
                {
                    _logger.Warning($"Ignoring palette '{element.GetAttribute("id")}': {error.Message}");
                }
            }
        }

        private void ReadPalette(XmlElement element)
        {
            string id = Required(element, "id");
            var choices = new List<FinishChoice> { new FinishChoice(null, "Original") };
            var ids = new HashSet<string>();
            foreach (XmlElement choice in element.SelectNodes("choice"))
            {
                string key = Required(choice, "id");
                if (!ids.Add(key)) throw new FormatException("Duplicate material " + key + " in " + id);
                Vector3 tint = new Vector3(Number(choice, "r"), Number(choice, "g"), Number(choice, "b"));
                if (tint.x < 0 || tint.y < 0 || tint.z < 0)
                    throw new FormatException("Material multipliers must be non-negative.");
                choices.Add(new FinishChoice(key, Required(choice, "name"), Swatch(choice), tint));
            }
            if (ids.Count == 0) throw new FormatException("Empty palette " + id);
            if (!_palettes.TryAdd(id, new Palette(Required(element, "label"), choices)))
                throw new FormatException("Duplicate palette " + id);
        }

        public FinishOptions Read(XmlElement entity)
        {
            try
            {
                FinishOptions options = ReadOptions(entity);
                if (entity["variants"] != null)
                {
                    if (entity.Name != "object" || entity.SelectNodes("variants").Count != 1 ||
                        !_groups.TryAdd(Required(entity, "shortname"), entity["variants"]))
                        throw new FormatException("Only one variant group per object is allowed.");
                }
                return options;
            }
            catch (FormatException error) when (_logger != null)
            {
                _logger.Warning($"Ignoring finish for '{entity.GetAttribute("shortname")}': {error.Message}");
                return FinishOptions.Fixed;
            }
        }

        private FinishOptions ReadOptions(XmlElement entity)
        {
            XmlElement element = entity["finish"];
            if (element == null) return FinishOptions.Fixed;
            if (entity.SelectNodes("finish").Count != 1)
                throw new FormatException("Only one finish per definition is allowed.");

            bool wall = entity.Name == "wall";
            DyeChannel primary = Channel(element, "primary");
            DyeChannel secondary = Channel(element, "secondary");
            Palette palette = null;
            if (element.HasAttribute("palette"))
            {
                string id = Required(element, "palette");
                if (!_palettes.TryGetValue(id, out palette)) throw new FormatException("Unknown palette " + id);
                if (element.HasAttribute("exclude")) palette = palette.Excluding(Required(element, "exclude"));
            }
            else if (element.HasAttribute("exclude"))
            {
                throw new FormatException("A material exclusion needs a palette.");
            }

            FinishLight light = null;
            if (element["light"] != null)
            {
                XmlElement source = element["light"];
                if (primary == null || secondary != null || element.SelectNodes("light").Count != 1)
                    throw new FormatException("A light needs one primary dye channel.");
                light = new FinishLight(new Vector3(Number(source, "x"), Number(source, "y"), Number(source, "z")),
                    Number(source, "range"), Number(source, "intensity"));
            }
            if (wall && (palette != null || secondary != null || light != null))
                throw new FormatException("A wall supports only primary surface dye.");

            var surfaces = new List<FinishSurface>();
            var targets = new HashSet<string>();
            foreach (XmlElement surface in element.SelectNodes("surface"))
            {
                string mesh = Required(surface, "mesh");
                string model = Optional(surface, "model");
                if (model != null && (!wall || model != "bottom" && model != "normal"))
                    throw new FormatException("A model selector must be bottom or normal on a wall.");
                if (!targets.Add(model + "/" + mesh))
                    throw new FormatException("Duplicate surface for " + mesh);
                bool? bottom = model == null ? null : model == "bottom";
                surfaces.Add(Surface(surface, mesh == "*" ? null : mesh, bottom, palette, light != null));
            }
            if (element.HasAttribute("mask") || element.HasAttribute("solid") || element.HasAttribute("litTexture")
                || element.HasAttribute("litEmission") || element["emission"] != null)
            {
                if (targets.Contains("/*")) throw new FormatException("Duplicate default surface.");
                surfaces.Add(Surface(element, null, null, palette, light != null));
            }

            if (surfaces.Count == 0 && (palette != null || secondary != null || primary != null && light == null))
                throw new FormatException("Specify a mask or solid region for a surface finish.");
            surfaces.Sort((left, right) => right.Specificity.CompareTo(left.Specificity));
            return new FinishOptions(primary, secondary, Optional(element, "reason"),
                palette?.Label, palette?.Choices, surfaces.ToArray(), light, wall, Optional(element, "displayName"));
        }

        public void LinkVariants(IDataCatalog catalog)
        {
            foreach (KeyValuePair<string, XmlElement> group in _groups)
            {
                try
                {
                    LinkGroup(group.Key, group.Value, catalog);
                }
                catch (FormatException error) when (_logger != null)
                {
                    _logger.Warning($"Ignoring variants for '{group.Key}': {error.Message}");
                }
            }
            _groups.Clear();
        }

        private void LinkGroup(string owner, XmlElement group, IDataCatalog catalog)
        {
            DecorationData data = catalog.GetDecoration(owner);
            if (data == null) throw new FormatException("Unknown variant group owner " + owner);
            var variants = new List<DecorationVariant>();
            foreach (XmlElement entry in group.SelectNodes("variant"))
            {
                string target = Required(entry, "object");
                if (target != owner && _groups.ContainsKey(target))
                    throw new FormatException("A variant cannot reference another group: " + target);
                DecorationData member = catalog.GetDecoration(target);
                if (member == null) throw new FormatException("Missing variant " + target + " for " + owner);
                string material = Optional(entry, "material");
                Color32? swatch = Swatch(entry) ?? member.Finish.FindChoice(material)?.Swatch;
                variants.Add(new DecorationVariant(member, Required(entry, "name"), material, swatch,
                    !entry.HasAttribute("default") || Flag(entry, "default")));
            }
            new DecorationGroup(data, Required(group, "name"), Required(group, "label"), variants);
        }

        private FinishSurface Surface(XmlElement element, string mesh, bool? bottom, Palette palette, bool hasLight)
        {
            string mask = Optional(element, "mask");
            string solid = Optional(element, "solid");
            bool glass = element.HasAttribute("litTexture");
            if (glass && !hasLight || element.HasAttribute("litEmission") && !glass)
                throw new FormatException("Lit glass needs a light and a lit texture.");
            if ((!glass && mask == null && solid == null) || (mask != null && solid != null))
                throw new FormatException("Specify exactly one mask or solid region.");
            float gain = element.HasAttribute("litEmission") ? Number(element, "litEmission") : 0;
            if (gain < 0) throw new FormatException("Emission must be non-negative.");
            Dictionary<string, float> emission = null;
            foreach (XmlElement entry in element.SelectNodes("emission"))
            {
                string material = Required(entry, "material");
                float strength = Number(entry, "gain");
                emission ??= new Dictionary<string, float>();
                if (palette == null || !palette.Contains(material) || strength <= 0 ||
                    !emission.TryAdd(material, strength))
                    throw new FormatException("Invalid material emission for " + material);
            }
            Vector3 weights = Vector3.zero;
            if (solid != null)
            {
                foreach (string part in solid.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    switch (part)
                    {
                        case "primary": weights.x = 1; break;
                        case "material": weights.y = 1; break;
                        case "secondary": weights.z = 1; break;
                        default: throw new FormatException("Unknown solid region " + part);
                    }
                }
            }

            XmlElement definition = element.Name == "surface" ? (XmlElement)element.ParentNode : element;
            if (weights.x > 0 && (hasLight || !definition.HasAttribute("primary")) ||
                weights.y > 0 && palette == null || weights.z > 0 && !definition.HasAttribute("secondary"))
                throw new FormatException("Solid regions need corresponding surface channels.");
            if (mask != null && palette == null && !definition.HasAttribute("secondary") &&
                (hasLight || !definition.HasAttribute("primary")))
                throw new FormatException("A mask needs a surface channel.");

            var finish = new SurfaceFinish(mask == null ? null : _assets.GetMaskReference(mask), weights,
                Texture(element, "paintedTexture"), Texture(element, "materialTexture"),
                Flag(element, "paintedOnSecondary"), _logger, Texture(element, "litTexture"), gain);
            return new FinishSurface(mesh, bottom, finish, emission);
        }

        private TextureReference Texture(XmlElement element, string name) =>
            element.HasAttribute(name) ? _assets.GetTextureReference(Required(element, name)) : null;

        private static DyeChannel Channel(XmlElement element, string name)
        {
            string grams = name + "Grams";
            if (!element.HasAttribute(name) && !element.HasAttribute(grams)) return null;
            int amount = 0;
            if (element.HasAttribute(grams) && (!int.TryParse(Required(element, grams),
                NumberStyles.None, CultureInfo.InvariantCulture, out amount) || amount <= 0))
                throw new FormatException("Dye quantities must be positive whole grams.");
            return new DyeChannel(Required(element, name), amount);
        }

        private static Color32? Swatch(XmlElement element)
        {
            if (!element.HasAttribute("swatch")) return null;
            string hex = Required(element, "swatch");
            if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int color))
                throw new FormatException("Use six RGB hex digits for a swatch.");
            return new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, 255);
        }

        private static bool Flag(XmlElement element, string key) =>
            element.HasAttribute(key) && XmlConvert.ToBoolean(Required(element, key));

        private static float Number(XmlElement element, string key)
        {
            if (!float.TryParse(Required(element, key), NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
                || float.IsNaN(value) || float.IsInfinity(value)) throw new FormatException("Invalid " + key);
            return value;
        }

        private static string Required(XmlElement element, string key) =>
            Optional(element, key) ?? throw new FormatException("Missing " + key + " on " + element.Name);

        private static string Optional(XmlElement element, string key)
        {
            string value = element.GetAttribute(key).Trim();
            return value.Length > 0 ? value : null;
        }

        private sealed class Palette
        {
            public string Label { get; }
            public IReadOnlyList<FinishChoice> Choices { get; }

            public Palette(string label, IReadOnlyList<FinishChoice> choices)
            {
                Label = label;
                Choices = choices;
            }

            public bool Contains(string key)
            {
                foreach (FinishChoice choice in Choices)
                    if (choice.Id == key) return true;
                return false;
            }

            public Palette Excluding(string keys)
            {
                var excluded = new HashSet<string>(keys.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                var choices = new List<FinishChoice>();
                foreach (FinishChoice choice in Choices)
                {
                    if (!excluded.Remove(choice.Id)) choices.Add(choice);
                }
                if (excluded.Count != 0 || choices.Count < 2)
                    throw new FormatException("Check palette exclusions for " + Label);
                return new Palette(Label, choices);
            }
        }
    }
}
