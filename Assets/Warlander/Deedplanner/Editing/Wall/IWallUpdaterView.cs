using System;
using Warlander.Deedplanner.Domain.Entities.Walls;
using Warlander.Deedplanner.Ui.Finishes;
using UnityEngine;

namespace Warlander.Deedplanner.Editing
{
    public interface IWallUpdaterView
    {
        IFinishPanelView FinishPanel { get; }
        event Action<WallData> WallSelected;
        event Action<bool> ReverseChanged;
        event Action<bool> AutomaticReverseChanged;

        void AddWallEntry(WallData data, string[] category, Sprite sprite);
        void SetReverseToggles(bool reverse, bool automaticReverse);
        void PushSelection();
    }
}
