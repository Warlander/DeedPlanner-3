using System;
using System.Text;
using UnityEngine;

namespace Warlander.Deedplanner.Domain
{
    public readonly struct PlacementFinish : IEquatable<PlacementFinish>
    {
        public string Material { get; }
        public Color32? Primary { get; }
        public Color32? Secondary { get; }

        public PlacementFinish(string material, Color32? primary, Color32? secondary)
        {
            Material = string.IsNullOrEmpty(material) ? null : material;
            Primary = primary;
            Secondary = secondary;
        }

        internal void AppendDyes(StringBuilder text, FinishOptions options)
        {
            if (Primary.HasValue && options.Primary != null)
                text.AppendLine().Append(options.Primary.Name).Append(" #").Append(ColorUtility.ToHtmlStringRGB(Primary.Value));
            if (Secondary.HasValue && options.Secondary != null)
                text.AppendLine().Append(options.Secondary.Name).Append(" #").Append(ColorUtility.ToHtmlStringRGB(Secondary.Value));
        }

        public bool Equals(PlacementFinish other) => Material == other.Material &&
            Nullable.Equals(Primary, other.Primary) && Nullable.Equals(Secondary, other.Secondary);

        public override bool Equals(object obj) => obj is PlacementFinish other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Material, Primary, Secondary);
        public static bool operator ==(PlacementFinish left, PlacementFinish right) => left.Equals(right);
        public static bool operator !=(PlacementFinish left, PlacementFinish right) => !left.Equals(right);
    }
}
