using System.Collections.Generic;
using UnityEngine;

namespace Warlander.Deedplanner.Ui.Finishes
{
    public sealed class RecentDyes
    {
        public const int Capacity = 8;
        private readonly List<Color32> _colors = new List<Color32>(Capacity);

        public Color32? Get(int index) => index >= 0 && index < _colors.Count ? _colors[index] : null;

        public void Remember(Color32 color)
        {
            _colors.Remove(color);
            if (_colors.Count == Capacity) _colors.RemoveAt(Capacity - 1);
            _colors.Insert(0, color);
        }
    }
}
