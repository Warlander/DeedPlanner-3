using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Warlander.Deedplanner.Domain;

namespace Warlander.Deedplanner.Ui.Finishes.Tests
{
    public class FinishPanelTests
    {
        private static readonly Color32 Red = new Color32(255, 0, 0, 255);
        private static readonly Color32 Blue = new Color32(0, 0, 255, 255);
        private static readonly FinishOptions Dual = new FinishOptions(new DyeChannel("Frame", 400),
            new DyeChannel("Seat", 64), materialLabel: "Wood",
            choices: new[] { new FinishChoice(null, "Original"), new FinishChoice("oak", "Oak") });

        private RecentDyes _recents;
        private View _view;
        private FinishPanel _panel;
        private PlacementFinish _last;
        private int _changes;

        [SetUp]
        public void SetUp()
        {
            _recents = new RecentDyes();
            _view = new View();
            _panel = new FinishPanel(_view, _recents);
            _changes = 0;
            _last = default;
            _panel.Changed += finish =>
            {
                _last = finish;
                _changes++;
                _panel.Show("Chair", Dual, finish);
            };
            _panel.Show("Chair", Dual, default);
        }

        [TearDown]
        public void TearDown() => _panel.Dispose();

        [Test]
        public void SwitchingPartsAndMaterial_PreservesBothSwatches()
        {
            _view.PressChannel(false);
            _view.Type(DyeField.Hex, " #ff0000 ");
            Assert.That(_view.Open, Is.True);

            _view.PressChannel(true);
            Assert.That(_view.Title, Is.EqualTo("Seat (64 g)"));
            _view.Type(DyeField.Hex, "0000ff");
            _view.ChooseMaterial(1);
            Assert.That(_view.Open, Is.False);
            Assert.That(_last, Is.EqualTo(new PlacementFinish("oak", Red, Blue)));

            _view.PressChannel(false);
            _view.Clear();
            Assert.That(_view.Open, Is.False);
            Assert.That(_last, Is.EqualTo(new PlacementFinish("oak", null, Blue)));
            _view.ChooseMaterial(0);
            Assert.That(_last, Is.EqualTo(new PlacementFinish(null, null, Blue)));
        }

        [Test]
        public void AchromaticColors_KeepExactByteValuesAndDifferFromUndyed()
        {
            _view.PressChannel(true);
            _view.Type(DyeField.Hex, "FFFFFF");
            Assert.That(_last.Secondary, Is.EqualTo(new Color32(255, 255, 255, 255)));
            _view.Type(DyeField.Hex, "000000");
            Assert.That(_last.Secondary, Is.EqualTo(new Color32(0, 0, 0, 255)));
            _view.Type(DyeField.Red, "128");
            _view.Type(DyeField.Green, "128");
            _view.Type(DyeField.Blue, "128");
            Assert.That(_last.Secondary, Is.EqualTo(new Color32(128, 128, 128, 255)));
            _view.Type(DyeField.Blue, "129");
            Assert.That(_last.Secondary, Is.EqualTo(new Color32(128, 128, 129, 255)));
            _view.Clear();
            Assert.That(_last, Is.EqualTo(default(PlacementFinish)));
        }

        [TestCase(DyeField.Red, "-1", 0)]
        [TestCase(DyeField.Green, "256", 255)]
        [TestCase(DyeField.Blue, "99999999999999999999999999999999", 255)]
        [TestCase(DyeField.Red, "2.5", 3)]
        [TestCase(DyeField.Green, " 72.4 ", 72)]
        public void NumericInput_ClampsOnlyTheEditedComponent(DyeField field, string input, byte expected)
        {
            _view.PressChannel(true);
            _view.Type(DyeField.Hex, "102030");
            _view.Type(field, input);
            Color32 color = new Color32(16, 32, 48, 255);
            color[(int)field] = expected;
            Assert.That(_view.Displayed, Is.EqualTo(color));
            Assert.That(_last, Is.EqualTo(new PlacementFinish(null, null, color)));
            Assert.That(_view.Open, Is.True);
            Assert.That(_changes, Is.EqualTo(2));
        }

        [TestCase(DyeField.Hex, "#fff")]
        [TestCase(DyeField.Hex, "00ff00ff")]
        [TestCase(DyeField.Hex, "#0XZ032")]
        [TestCase(DyeField.Blue, "NaN")]
        [TestCase(DyeField.Green, "-")]
        [TestCase(DyeField.Red, "invalid")]
        [TestCase(DyeField.Red, "")]
        public void InvalidInput_RestoresLastValidValueWithoutUpdatingPlacement(DyeField field, string input)
        {
            _view.PressChannel(false);
            _view.Type(DyeField.Hex, "ff0000");
            _view.Type(field, input);
            Assert.That(_changes, Is.EqualTo(1));
            Assert.That(_view.Displayed, Is.EqualTo(Red));
            Assert.That(_view.Open, Is.True);
        }

        [Test]
        public void ClampingToCurrentValue_LeavesPlacementAndRecentsAlone()
        {
            _view.PressChannel(false);
            _view.Type(DyeField.Red, "-");
            Assert.That(_view.Displayed, Is.Null);
            Assert.That(_changes, Is.Zero);
            _view.Type(DyeField.Hex, "ff0000");
            _view.Type(DyeField.Red, "500");
            _view.Type(DyeField.Blue, "-10");
            Assert.That(_changes, Is.EqualTo(1));
            Assert.That(_view.Displayed, Is.EqualTo(Red));
            _view.Done();
            Assert.That(_recents.Get(0), Is.EqualTo(Red));
            Assert.That(_recents.Get(1), Is.Null);
        }

        [Test]
        public void DraggingThroughBlack_KeepsHueAndRemembersOnlyFinalChoice()
        {
            _view.PressChannel(false);
            _view.PickHue(2f / 3);
            Assert.That(_last.Primary, Is.EqualTo(Blue));
            _view.PickSaturationValue(0, 0);
            _view.PickHue(0);
            _view.PickSaturationValue(1, 1);
            _view.Done();
            Assert.That(_last.Primary, Is.EqualTo(Red));
            Assert.That(_recents.Get(0), Is.EqualTo(Red));
            Assert.That(_recents.Get(1), Is.Null);

            var wall = new View();
            using var wallPanel = new FinishPanel(wall, _recents);
            wallPanel.Show("Wall", new FinishOptions(new DyeChannel("Dye", 1000)), default);
            wall.PressChannel(false);
            wall.Reuse(0);
            Assert.That(wall.Displayed, Is.EqualTo(Red));
            wall.PressChannel(false);
            Assert.That(wall.Open, Is.False);
        }

        [Test]
        public void FixedAndSecondaryOnlyChoices_CannotEditUnavailableParts()
        {
            _panel.Show("Fixed", FinishOptions.Fixed, default);
            _view.PressChannel(false);
            _view.ChooseMaterial(1);
            Assert.That(_view.Open, Is.False);
            Assert.That(_changes, Is.Zero);
            _panel.Show("Seat", new FinishOptions(secondary: new DyeChannel("Seat", 64)), default);
            _view.PressChannel(false);
            Assert.That(_view.Open, Is.False);
            _view.PressChannel(true);
            Assert.That(_view.Open, Is.True);
            _panel.Show("Fixed", FinishOptions.Fixed, default);
            Assert.That(_view.Open, Is.False);
        }

        [Test]
        public void RecentChoices_AreUniqueBoundedAndMostRecentFirst()
        {
            for (byte i = 1; i <= RecentDyes.Capacity + 1; i++)
                _recents.Remember(new Color32(i, 0, 0, 255));
            var previous = new Color32(2, 0, 0, 255);
            _recents.Remember(previous);
            Assert.That(_recents.Get(0), Is.EqualTo(previous));
            Assert.That(_recents.Get(1).Value.r, Is.EqualTo(RecentDyes.Capacity + 1));
            Assert.That(_recents.Get(RecentDyes.Capacity - 1).Value.r, Is.EqualTo(3));
            Assert.That(_recents.Get(RecentDyes.Capacity), Is.Null);
        }

        private sealed class View : IFinishPanelView
        {
            public event Action<int> MaterialChosen;
            public event Action<bool> ChannelPressed;
            public event Action<Vector2> SaturationValuePicked;
            public event Action<float> HuePicked;
            public event Action<DyeField, string> FieldEdited;
            public event Action<int> RecentPressed;
            public event Action UndyedPressed;
            public event Action ClosePressed;

            public bool Open { get; private set; }
            public string Title { get; private set; }
            public Color32? Displayed { get; private set; }

            public void ChooseMaterial(int index) => MaterialChosen(index);
            public void PressChannel(bool secondary) => ChannelPressed(secondary);
            public void PickSaturationValue(float s, float v) => SaturationValuePicked(new Vector2(s, v));
            public void PickHue(float hue) => HuePicked(hue);
            public void Type(DyeField field, string text) => FieldEdited(field, text);
            public void Reuse(int index) => RecentPressed(index);
            public void Clear() => UndyedPressed();
            public void Done() => ClosePressed();

            public void SetItem(string name, string primary, string secondary, string reason) { }
            public void SetMaterials(string label, IReadOnlyList<FinishChoice> choices, int selected) { }
            public void SetSwatches(Color32? primary, Color32? secondary) { }
            public void SetRecent(int index, Color32? color) { }
            public void ClosePicker() => Open = false;

            public void OpenPicker(bool secondary, string title)
            {
                Open = true;
                Title = title;
            }

            public void SetPickerColor(Color32? color, Vector3 hsv) => Displayed = color;
        }
    }
}
