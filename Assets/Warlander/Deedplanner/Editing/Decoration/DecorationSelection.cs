using System.Collections.Generic;
using Warlander.Deedplanner.Domain;
using Warlander.Deedplanner.Domain.Entities.Decorations;

namespace Warlander.Deedplanner.Editing
{
    public sealed class DecorationSelection
    {
        private readonly Dictionary<DecorationData, PlacementFinish> _remembered =
            new Dictionary<DecorationData, PlacementFinish>();
        private DecorationData _item;
        private string _shortcut;

        public string Name => _item.DisplayName;
        public FinishOptions Options => _item.Group?.Options ?? _item.Finish;
        public PlacementFinish Settings { get; private set; }
        public DecorationData Data { get; private set; }
        public PlacementFinish Finish { get; private set; }

        public void Select(DecorationEntry entry, string query)
        {
            _item = entry.Data.Group?.Base ?? entry.Data;
            _remembered.TryGetValue(_item, out PlacementFinish settings);
            _shortcut = entry.GetShortcut(query)?.Name;
            if (_shortcut != null)
                settings = new PlacementFinish(_shortcut, settings.Primary, settings.Secondary);
            Change(settings);
        }

        public void Change(PlacementFinish settings)
        {
            DecorationVariant variant = _item.Group?.Select(settings.Material);
            if (variant != null)
                settings = new PlacementFinish(variant.Name, settings.Primary, settings.Secondary);
            Settings = settings;
            _remembered[_item] = settings;
            Data = variant?.Data ?? _item;
            Finish = variant?.ForPlacement(settings) ?? settings;
        }

        public void Reset()
        {
            _remembered.Clear();
            if (_item != null) Change(new PlacementFinish(_shortcut, null, null));
        }
    }
}
