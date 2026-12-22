using System;
using System.Collections.Generic;
using Warlander.Deedplanner.Domain.Entities.Decorations;
using Warlander.Deedplanner.Ui.Widgets;

namespace Warlander.Deedplanner.Editing
{
    public sealed class DecorationEntry : ISearchableTreeEntry
    {
        private readonly bool _shortcut;

        public DecorationData Data { get; }
        public string[] Category { get; }
        public string Name => _shortcut ? Data.Name : Data.DisplayName;

        private DecorationEntry(DecorationData data, string[] category, bool shortcut)
        {
            Data = data;
            Category = category;
            _shortcut = shortcut;
        }

        public static IEnumerable<DecorationEntry> For(DecorationData data)
        {
            foreach (string[] category in data.Categories)
            {
                bool shared = data.Group != null && data.Group.SharesCategory(category);
                if (shared && data.Group.Base != data) continue;
                yield return new DecorationEntry(data, category, !shared && data.Group != null);
            }
        }

        public bool Matches(string query) => Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
            || Data.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
            || (!_shortcut && Data.Group?.FindByName(query) != null);

        public DecorationVariant GetShortcut(string query)
        {
            if (Data.Group == null) return null;
            return _shortcut ? Data.Group.GetOriginal(Data) : Data.Group.FindByName(query);
        }

        public override string ToString() => Name;
    }
}
