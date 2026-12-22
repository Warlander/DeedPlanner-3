using System;
using System.Collections.Generic;
using System.Xml;

namespace Warlander.Deedplanner.Domain.Entities.Decorations
{
    public sealed class DecorationRecipes
    {
        private readonly Dictionary<string, Materials> _recipes = new Dictionary<string, Materials>();
        private string _original;
        public bool Craftable { get; private set; } = true;

        private DecorationRecipes() { }

        public static DecorationRecipes Read(XmlElement item, FinishOptions finish)
        {
            XmlNodeList nodes = item.SelectNodes("materials[@for]");
            if (nodes.Count == 0) return null;
            var recipes = new DecorationRecipes();
            foreach (XmlElement node in nodes)
            {
                string key = node.GetAttribute("for");
                if (key != "*" && (key.Length == 0 || finish.FindChoice(key) == null))
                    throw new FormatException("Unknown recipe material " + key + " on " + item.GetAttribute("shortname"));
                if (node.HasAttribute("craftable") && !XmlConvert.ToBoolean(node.GetAttribute("craftable")))
                {
                    if (nodes.Count != 1 || key != "*" || !string.IsNullOrWhiteSpace(node.InnerText))
                        throw new FormatException("An uncraftable object cannot have ingredients.");
                    recipes.Craftable = false;
                    return recipes;
                }
                if (!recipes._recipes.TryAdd(key, new Materials(node, recipe: true)))
                    throw new FormatException("Duplicate recipe for " + key);
                if (key == "*" || node.HasAttribute("original") && XmlConvert.ToBoolean(node.GetAttribute("original")))
                {
                    if (recipes._original != null) throw new FormatException("Multiple original recipes.");
                    recipes._original = key;
                }
            }
            return recipes;
        }

        public Materials Get(string material)
        {
            string key = material ?? _original;
            if (key != null && _recipes.TryGetValue(key, out Materials recipe)) return recipe;
            return _recipes.GetValueOrDefault("*");
        }
    }
}
