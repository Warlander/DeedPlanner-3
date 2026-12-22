using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;
using UnityEngine;
using Warlander.Deedplanner.Domain.Entities.Decorations;
using Warlander.Deedplanner.Domain.Entities.Walls;

namespace Warlander.Deedplanner.Domain
{
    public sealed class Materials
    {
        private readonly Dictionary<string, decimal> _entries = new Dictionary<string, decimal>();
        private SortedDictionary<string, decimal> _objects;
        private int _missingRecipes;
        private int _uncraftable;
        private SortedDictionary<int, long> _dyeGrams;

        public Materials() { }

        public Materials(XmlNode node) : this(node, false) { }

        internal Materials(XmlNode node, bool recipe)
        {
            foreach (string material in node.InnerText.Split(','))
            {
                string[] parts = material.Split('=');
                string name = parts[0].Trim();
                if (parts.Length != 2 || name.Length == 0 || !decimal.TryParse(parts[1].Trim(),
                    NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture,
                    out decimal count) || recipe && (count <= 0 || _entries.ContainsKey(name)))
                    throw new System.FormatException("Invalid material quantity or duplicate ingredient: " + material);
                _entries[name] = count;
            }
        }

        public void Add(Materials materials)
        {
            if (materials == null)
            {
                return;
            }

            foreach (KeyValuePair<string, decimal> entry in materials._entries)
                AddUnits(_entries, entry.Key, entry.Value);
            if (materials._objects != null)
            {
                _objects ??= new SortedDictionary<string, decimal>(System.StringComparer.Ordinal);
                foreach (KeyValuePair<string, decimal> entry in materials._objects)
                    AddUnits(_objects, entry.Key, entry.Value);
            }
            _missingRecipes += materials._missingRecipes;
            _uncraftable += materials._uncraftable;
            if (materials._dyeGrams == null) return;
            foreach (KeyValuePair<int, long> dye in materials._dyeGrams)
            {
                AddDye(dye.Key, dye.Value);
            }
        }

        internal void AddPiece(LevelEntity entity)
        {
            Add(entity.Materials);
            if (entity is Wall wall) AddDyes(wall.Data.Finish, wall.Finish);
            if (entity is Decoration decoration) AddObject(decoration.Data, decoration.Finish);
        }

        public void AddObject(DecorationData data, PlacementFinish finish)
        {
            AddDyes(data.Finish, finish);
            if (data.Group == null && data.Finish.GetChoices().Count == 0) return;
            if (data.Recipes?.Craftable == false)
            {
                _uncraftable++;
                return;
            }
            Materials recipe = data.Recipes?.Get(finish.Material);
            if (recipe == null)
            {
                _missingRecipes++;
                return;
            }
            _objects ??= new SortedDictionary<string, decimal>(System.StringComparer.Ordinal);
            foreach (KeyValuePair<string, decimal> entry in recipe._entries)
                AddUnits(_objects, entry.Key, entry.Value);
        }

        public void AddDyes(FinishOptions options, PlacementFinish finish)
        {
            if (finish.Primary.HasValue && options.Primary != null)
                AddDye(Rgb(finish.Primary.Value), options.Primary.Grams);
            if (finish.Secondary.HasValue && options.Secondary != null)
                AddDye(Rgb(finish.Secondary.Value), options.Secondary.Grams);
        }

        private static int Rgb(Color32 color) => (color.r << 16) | (color.g << 8) | color.b;

        private void AddDye(int rgb, long grams)
        {
            if (grams <= 0) return;
            _dyeGrams ??= new SortedDictionary<int, long>();
            _dyeGrams.TryGetValue(rgb, out long previous);
            _dyeGrams[rgb] = previous + grams;
        }

        public void Add(string name, int count) => AddUnits(_entries, name, count);

        private static void AddUnits(IDictionary<string, decimal> entries, string name, decimal count)
        {
            entries.TryGetValue(name, out decimal existing);
            entries[name] = existing + count;
        }

        public override string ToString()
        {
            StringBuilder builder = new StringBuilder();
            bool hasObjects = _objects != null || _missingRecipes > 0 || _uncraftable > 0;
            bool hasSections = hasObjects || _dyeGrams != null;
            if (_entries.Count > 0 || !hasSections)
            {
                builder.AppendLine(hasSections ? "Construction materials" : "Materials needed:");
                if (!hasSections) builder.AppendLine();
                foreach (KeyValuePair<string, decimal> entry in _entries)
                    builder.Append(entry.Key).Append(" = ").AppendLine(entry.Value.ToString(CultureInfo.InvariantCulture));
                if (_entries.Count == 0) builder.AppendLine("None");
            }

            if (hasObjects)
            {
                if (builder.Length > 0) builder.AppendLine();
                builder.AppendLine("Object materials");
                builder.AppendLine("Only objects with material choices are included. Wood totals combine all species.");
                if (_objects != null)
                {
                    foreach (KeyValuePair<string, decimal> entry in _objects)
                        builder.Append(entry.Key).Append(" = ").AppendLine(entry.Value.ToString("G29", CultureInfo.InvariantCulture));
                }
                if (_missingRecipes > 0) builder.Append("Objects without a verified recipe = ").AppendLine(_missingRecipes.ToString());
                if (_uncraftable > 0) builder.Append("Non-craftable objects = ").AppendLine(_uncraftable.ToString());
            }

            if (_dyeGrams != null)
            {
                if (builder.Length > 0) builder.AppendLine();
                builder.AppendLine("Dye by color");
                foreach (KeyValuePair<int, long> dye in _dyeGrams)
                {
                    builder.Append('#').Append(dye.Key.ToString("X6")).Append(" = ")
                        .AppendLine(DyeChannel.FormatAmount(dye.Value));
                }
            }

            return builder.ToString();
        }
    }
}
