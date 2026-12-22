using System;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using Warlander.Deedplanner.Domain;
using Warlander.Deedplanner.Domain.Entities.Decorations;

namespace Warlander.Deedplanner.Editing.Tests
{
    public class DecorationSelectionTests
    {
        private DecorationData _iron;
        private DecorationData _silver;
        private DecorationEntry _entry;

        [SetUp]
        public void SetUp()
        {
            _iron = Lamp("Iron lamp", "iron", "Iron");
            _silver = Lamp("Silver lamp", "silver", "Silver");
            new DecorationGroup(_iron, "Lamp", "Metal", new[]
            {
                new DecorationVariant(_iron, "Iron", null, null, true),
                new DecorationVariant(_silver, "Silver", null, null, true),
                new DecorationVariant(_silver, "Gold", "gold", null, false)
            });
            _entry = DecorationEntry.For(_iron).First();
        }

        [Test]
        public void MainCategoryCollapsesDuplicatesAndKeepsBothMaterialShortcuts()
        {
            DecorationEntry[] entries = DecorationEntry.For(_iron).Concat(DecorationEntry.For(_silver)).ToArray();
            Assert.That(entries.Select(e => e.Name), Is.EqualTo(new[] { "Lamp", "Iron lamp", "Silver lamp" }));
            Assert.That(entries[0].Matches("SILVER LAMP"), Is.True);
            Assert.That(entries[0].Matches("Gold lamp"), Is.True);
            Assert.That(entries[0].Matches("Bronze lamp"), Is.False);
            Assert.That(entries[1].Matches("Silver lamp"), Is.False);
            Assert.That(entries[0].GetShortcut("lamp"), Is.Null);
            Assert.That(entries[2].GetShortcut("").Data, Is.SameAs(_silver));
        }

        [Test]
        public void SwitchingModelsAndReturningKeepsTheLastDyeAndUsesTheTargetSaveId()
        {
            var selection = new DecorationSelection();
            selection.Select(_entry, "silver lamp");
            Assert.That(selection.Data, Is.SameAs(_silver));
            Assert.That(selection.Finish, Is.EqualTo(default(PlacementFinish)));
            var red = new Color32(255, 0, 0, 255);
            selection.Change(new PlacementFinish("Gold", red, null));
            Assert.That(selection.Finish, Is.EqualTo(new PlacementFinish("gold", red, null)));
            PlacementFinish captured = selection.Finish;

            DecorationData other = Lamp("Small lamp", "other", "Brass");
            selection.Select(DecorationEntry.For(other).First(), "");
            Assert.That(selection.Finish, Is.EqualTo(default(PlacementFinish)));
            selection.Select(_entry, "lamp");
            Assert.That(selection.Data, Is.SameAs(_silver));
            Assert.That(selection.Settings.Material, Is.EqualTo("Gold"));
            Assert.That(selection.Finish, Is.EqualTo(captured));

            selection.Select(DecorationEntry.For(_iron).Last(), "");
            Assert.That(selection.Data, Is.SameAs(_iron));
            Assert.That(selection.Finish, Is.EqualTo(new PlacementFinish(null, red, null)));
            Assert.That(captured.Material, Is.EqualTo("gold"));
            selection.Reset();
            Assert.That(selection.Finish, Is.EqualTo(default(PlacementFinish)));
            Assert.That(selection.Data, Is.SameAs(_iron));
        }

        [Test]
        public void NewMapClearsRememberedFinishesButKeepsTheSelectedMaterialShortcut()
        {
            var selection = new DecorationSelection();
            selection.Select(DecorationEntry.For(_silver).Last(), "");
            selection.Change(new PlacementFinish("Gold", Color.red, null));
            selection.Reset();
            Assert.That(selection.Data, Is.SameAs(_silver));
            Assert.That(selection.Settings.Material, Is.EqualTo("Silver"));
            Assert.That(selection.Finish, Is.EqualTo(default(PlacementFinish)));

            selection.Select(_entry, "lamp");
            selection.Reset();
            Assert.That(selection.Data, Is.SameAs(_iron));
        }

        [Test]
        public void HoverNamesTheSelectedMaterialAndLightInsteadOfTheSharedModel()
        {
            var text = new StringBuilder();
            _silver.AppendDescription(text, new PlacementFinish("gold", new Color32(0, 145, 216, 255), null));
            Assert.That(text.ToString(), Is.EqualTo("Lamp (Gold)" + Environment.NewLine + "Light #0091D8"));
            _silver.AppendDescription(text.Clear(), default);
            Assert.That(text.ToString(), Is.EqualTo("Lamp (Silver)"));
        }

        [Test]
        public void InvalidGroupCannotHideTheOriginalRows()
        {
            DecorationData item = Lamp("Lamp", "one", "Iron");
            DecorationData other = Lamp("Lamp", "two", "Gold");
            var first = new DecorationVariant(item, "Iron", null, null, true);
            void Link(DecorationVariant variant) =>
                new DecorationGroup(item, "Lamps", "Metal", new[] { first, variant });
            Assert.Throws<FormatException>(() => Link(new DecorationVariant(item, "Steel", null, null, true)));
            Assert.Throws<FormatException>(() => Link(new DecorationVariant(other, "Silver", null, null, false)));
            Assert.Throws<FormatException>(() => Link(new DecorationVariant(_iron, "Iron lamp", null, null, true)));
            Assert.Throws<FormatException>(() => Link(new DecorationVariant(other, "Silver", "absent", null, true)));
            Assert.That(item.Group, Is.Null);
            Assert.That(other.Group, Is.Null);
        }

        private static DecorationData Lamp(string name, string id, string category)
        {
            var finish = new FinishOptions(new DyeChannel("Light", 100), choices: new[]
            {
                new FinishChoice(null, "Original"), new FinishChoice("gold", "Gold")
            });
            return new DecorationData(null, name, id,
                new[] { new[] { "Lights" }, new[] { "Materials", category } }, "normal",
                false, false, false, false, false, null, finish: finish);
        }
    }
}
