using System.Text;
using Warlander.Deedplanner.Rendering.Assets;

namespace Warlander.Deedplanner.Domain.Entities.Decorations
{
    public class DecorationData
    {
        public ModelHandle Model { get; }
        public string Name { get; }
        public string DisplayName => Group?.Name ?? Finish.DisplayName ?? Name;
        public string ShortName { get; }
        public string[][] Categories { get; }
        public string Type { get; }
        public FinishOptions Finish { get; }
        public DecorationRecipes Recipes { get; }
        public DecorationGroup Group { get; internal set; }

        public bool CenterOnly { get; }
        public bool CornerOnly { get; }
        public float? FixedRotation { get; }
        public bool Floating { get; }
        public bool Tree { get; }
        public bool Bush { get; }

        public Materials Materials { get; }

        public DecorationData(ModelHandle model, string name, string shortName, string[][] categories, string type,
            bool centerOnly, bool cornerOnly, bool floating, bool tree, bool bush, Materials materials,
            float? fixedRotation = null, FinishOptions finish = null, DecorationRecipes recipes = null)
        {
            Model = model;
            Name = name;
            ShortName = shortName;
            Categories = categories;
            Type = type;
            Finish = finish ?? FinishOptions.Fixed;
            Recipes = recipes;
            CenterOnly = centerOnly;
            CornerOnly = cornerOnly;
            FixedRotation = fixedRotation;
            Floating = floating;
            Tree = tree;
            Bush = bush;

            Materials = recipes?.Get(null) ?? materials ?? new Materials();
        }

        public void AppendDescription(StringBuilder text, PlacementFinish finish)
        {
            string material = Group?.GetMaterialName(this, finish.Material);
            if (material == null && finish.Material != null) material = Finish.FindChoice(finish.Material)?.Name;
            if (material == null) text.Append(Name);
            else text.Append(DisplayName).Append(" (").Append(material).Append(')');
            finish.AppendDyes(text, Finish);
        }

        public override string ToString()
        {
            return Name;
        }
    }
}
