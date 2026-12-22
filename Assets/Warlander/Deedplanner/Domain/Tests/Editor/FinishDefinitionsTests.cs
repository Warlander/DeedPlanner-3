using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using NUnit.Framework;
using UnityEngine;
using Warlander.Deedplanner.Domain.Entities.Decorations;
using Warlander.Deedplanner.Logging;
using Warlander.Deedplanner.Rendering.Assets;

namespace Warlander.Deedplanner.Domain.Tests
{
    public class FinishDefinitionsTests
    {
        private static XmlDocument Document(string source)
        {
            var document = new XmlDocument();
            document.LoadXml(source);
            return document;
        }

        [Test]
        public void CatalogUsesExistingMasksAndValidModelLinks()
        {
            var document = new XmlDocument();
            document.Load(Path.Combine(Application.streamingAssetsPath, "objects.xml"));
            var assets = new CheckedAssets();
            var definitions = new FinishDefinitions(assets, null);
            definitions.ReadPalettes(document);
            var catalog = new Database();
            foreach (XmlElement entry in document.SelectNodes("/entities/walls/wall | /entities/objects/object"))
            {
                foreach (XmlAttribute path in entry.SelectNodes("model/@location | icon/@location | model/tex/@location | " +
                             "model/override/@texture | model/*/@normal | model/*/@occlusion"))
                    assets.AssertPath(path.Value);
            }
            foreach (XmlElement wall in document.SelectNodes("/entities/walls/wall"))
            {
                FinishOptions finish = definitions.Read(wall);
                Assert.That(finish.Secondary, Is.Null);
                Assert.That(finish.GetChoices(), Is.Empty);
            }
            foreach (XmlElement item in document.SelectNodes("/entities/objects/object"))
            {
                string type = item.GetAttribute("type");
                FinishOptions options = definitions.Read(item);
                catalog.AddDecoration(new DecorationData(null, item.GetAttribute("name"),
                    item.GetAttribute("shortname"), Array.Empty<string[]>(), type, false, false, false,
                    false, false, null, finish: options, recipes: DecorationRecipes.Read(item, options)));
            }
            definitions.LinkVariants(catalog);
            foreach (DecorationData data in catalog.GetAllDecorations())
            {
                if (data.Group != null || data.Finish.GetChoices().Count > 0)
                {
                    Assert.That(data.Recipes, Is.Not.Null, data.ShortName);
                    if (data.Recipes.Craftable)
                    {
                        Assert.That(data.Recipes.Get(null), Is.Not.Null, data.ShortName);
                        if (data.Group == null)
                        {
                            foreach (FinishChoice choice in data.Finish.GetChoices())
                                Assert.That(data.Recipes.Get(choice.Id), Is.Not.Null, data.ShortName + " " + choice.Name);
                        }
                    }
                }
                if (data.Group == null) continue;
                Assert.That(data.Group.GetOriginal(data).Data, Is.SameAs(data));
                Assert.That(data.Recipes.Get(null), Is.SameAs(data.Recipes.Get(data.Group.GetOriginal(data).Material)),
                    data.ShortName);
                foreach (FinishChoice choice in data.Group.Options.GetChoices())
                {
                    DecorationVariant target = data.Group.Select(choice.Id);
                    Assert.That(target.Name, Is.EqualTo(choice.Name));
                    Assert.That(target.Data.Group, Is.SameAs(data.Group));
                    if (target.Data.Recipes.Craftable)
                        Assert.That(target.Data.Recipes.Get(target.Material), Is.Not.Null, choice.Name);
                    if (target.Material != null)
                        Assert.That(target.Data.Finish.FindChoice(target.Material), Is.Not.Null);
                }
            }
        }

        [Test]
        public void ObjectCostsFollowTheSelectedMetalAndPreserveFractionalUnitsUntilSummed()
        {
            var options = new FinishOptions(choices: new[] { new FinishChoice(null, "Original"),
                new FinishChoice("iron", "Iron"), new FinishChoice("gold", "Gold") });
            DecorationData Item(string xml) => new DecorationData(null, "Test", "test",
                Array.Empty<string[]>(), "normal", false, false, false, false, false, null,
                finish: options, recipes: DecorationRecipes.Read(Document("<object>" + xml + "</object>").DocumentElement, options));
            DecorationData item = Item("<materials for='iron' original='true'>Iron lumps = 2.5</materials>" +
                "<materials for='gold'>Gold lumps = 25</materials>");
            var tile = new Materials();
            tile.AddObject(item, default);
            tile.AddObject(item, new PlacementFinish("gold", null, null));
            tile.AddObject(Item("<materials>Old ingredient = 1</materials>"), default);
            tile.AddObject(Item("<materials for='*' craftable='false'/>"), default);
            Assert.That(tile.ToString(), Does.StartWith("Object materials").And.Not.Contain("None"));
            var report = new Materials();
            report.Add("Iron lumps", 2);
            report.Add(tile);
            report.Add(tile);
            string text = report.ToString();
            Assert.That(text, Does.StartWith("Construction materials"));
            Assert.That(text, Does.Contain("Iron lumps = 2"));
            Assert.That(text, Does.Contain("Object materials"));
            Assert.That(text, Does.Contain("Iron lumps = 5"));
            Assert.That(text, Does.Contain("Gold lumps = 50"));
            Assert.That(text, Does.Not.Contain("Old ingredient"));
            Assert.That(text, Does.Contain("Objects without a verified recipe = 2"));
            Assert.That(text, Does.Contain("Non-craftable objects = 2"));
        }

        [TestCase("Planks = -1")]
        [TestCase("Planks = 0")]
        [TestCase("Planks = 1, Planks = 2")]
        [TestCase("Planks = 2 = 4")]
        [TestCase("Planks")]
        [TestCase(" = 2")]
        [TestCase("")]
        public void InvalidRecipeIngredientsAreRejected(string ingredients)
        {
            XmlElement item = Document("<object><materials for='*'>" + ingredients + "</materials></object>").DocumentElement;
            Assert.Throws<FormatException>(() => DecorationRecipes.Read(item, FinishOptions.Fixed));
        }

        [Test]
        public void PaletteExclusionLeavesOriginalAndDoesNotMutateSharedChoices()
        {
            var xml = Document("<entities><palettes><palette id='oak' label='Wood'>" +
                "<choice id='pale' name='Pale' r='1.3' g='1.1' b='0.8' swatch='E0AB6C'/>" +
                "<choice id='dark' name='Dark' r='0.3' g='0.2' b='0.1'/></palette></palettes></entities>");
            var definitions = new FinishDefinitions(null, null);
            definitions.ReadPalettes(xml);
            FinishOptions filtered = definitions.Read(Document(
                "<object><finish palette='oak' exclude='dark' solid='material'/></object>").DocumentElement);
            FinishOptions all = definitions.Read(Document(
                "<object><finish palette='oak' solid='material'/></object>").DocumentElement);
            Assert.That(filtered.GetChoices().Select(c => c.Id), Is.EqualTo(new string[] { null, "pale" }));
            Assert.That(all.GetChoices().Count, Is.EqualTo(3));
            Assert.That(all.FindChoice("pale").Tint.Value.x, Is.EqualTo(1.3f));
            Assert.That(all.FindChoice("pale").Swatch.Value, Is.EqualTo(new Color32(224, 171, 108, 255)));
        }

        [TestCase("<object><finish palette='missing'/></object>")]
        [TestCase("<wall><finish primary='Dye' primaryGrams='0' solid='primary'/></wall>")]
        [TestCase("<wall><finish secondary='Seat' solid='secondary'/></wall>")]
        [TestCase("<object><finish primary='Dye'/></object>")]
        [TestCase("<object><finish primary='Dye' solid='all'/></object>")]
        [TestCase("<object><finish primary='Dye' solid='primary' mask='bad'/></object>")]
        [TestCase("<object><finish><surface mesh='A' solid='primary'/><surface mesh='A' solid='material'/></finish></object>")]
        [TestCase("<object><finish primary='Light'><light x='0' y='1' z='0' range='-1' intensity='1'/></finish></object>")]
        [TestCase("<object><finish primary='Light' litTexture='glass.dds'/></object>")]
        [TestCase("<object><finish primary='Light' litEmission='0.5'><light x='0' y='0' z='0' range='5' intensity='1'/></finish></object>")]
        [TestCase("<object><finish primary='Dye' solid='secondary'/></object>")]
        [TestCase("<object><finish primary='Dye' solid='material'/></object>")]
        [TestCase("<object><finish primary='Dye' solid='primary'><emission material='gold' gain='1'/></finish></object>")]
        public void InvalidBindingsAreRejected(string source)
        {
            var definitions = new FinishDefinitions(null, null);
            Assert.Throws<FormatException>(() => definitions.Read(Document(source).DocumentElement));
        }

        [Test]
        public void SpecificMeshTakesPrecedenceOverAnEarlierWildcard()
        {
            var definitions = new FinishDefinitions(null, null);
            FinishOptions options = definitions.Read(Document("<object><finish primary='Frame' secondary='Seat'>" +
                "<surface mesh='*' solid='primary'/><surface mesh='Fabric' solid='secondary'/></finish></object>").DocumentElement);
            var model = new GameObject("Fabric", typeof(MeshRenderer));
            try
            {
                options.Apply(model, new PlacementFinish(null, Color.red, Color.blue));
                var block = new MaterialPropertyBlock();
                model.GetComponent<Renderer>().GetPropertyBlock(block);
                Assert.That(block.GetVector(ShaderPropertyIds.FinishWeights), Is.EqualTo(new Vector4(0, 0, 1, 0)));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(model);
            }
        }

        [Test]
        public void InvalidCustomOptionsAndCyclesLeaveOriginalItemsAndOtherGroupsAvailable()
        {
            var warnings = new LoadWarnings();
            var definitions = new FinishDefinitions(null, warnings);
            definitions.ReadPalettes(Document("<entities><palettes><palette id='empty' label='Empty'/>" +
                "<palette id='wood' label='Wood'><choice id='oak' name='Oak' r='1' g='1' b='1'/></palette>" +
                "</palettes></entities>"));
            var catalog = new Database();
            DecorationData Add(string id, string body)
            {
                var item = Document($"<object shortname='{id}'>{body}</object>").DocumentElement;
                var data = new DecorationData(null, id, id, Array.Empty<string[]>(), "normal",
                    false, false, false, false, false, null, finish: definitions.Read(item));
                catalog.AddDecoration(data);
                return data;
            }
            string Group(string first, string second) =>
                $"<variants name='Test' label='Material'><variant name='A' object='{first}'/>" +
                $"<variant name='B' object='{second}'/></variants>";
            DecorationData bad = Add("bad", "<finish palette='empty' solid='material'/>");
            DecorationData good = Add("good", "<finish palette='wood' solid='material'/>");
            DecorationData a = Add("a", Group("a", "b"));
            DecorationData b = Add("b", Group("b", "a"));
            DecorationData c = Add("c", Group("c", "missing"));
            DecorationData d = Add("d", Group("d", "e"));
            DecorationData e = Add("e", "");
            definitions.LinkVariants(catalog);

            Assert.That(warnings.Count, Is.EqualTo(5));
            Assert.That(bad.Finish, Is.SameAs(FinishOptions.Fixed));
            Assert.That(good.Finish.FindChoice("oak"), Is.Not.Null);
            Assert.That(a.Group, Is.Null);
            Assert.That(b.Group, Is.Null);
            Assert.That(c.Group, Is.Null);
            Assert.That(d.Group.Select("B").Data, Is.SameAs(e));
        }

        [Test]
        public void LampChangesOnlyItsEmittedLight()
        {
            var definitions = new FinishDefinitions(null, null);
            FinishOptions options = definitions.Read(Document("<object><finish primary='Light'>" +
                "<light x='0' y='1.7' z='0.25' range='16' intensity='3'/></finish></object>").DocumentElement);
            var model = new GameObject("Lamp", typeof(MeshRenderer));
            try
            {
                Assert.That(options.Apply(model, default), Is.Null);
                Light light = options.Apply(model, new PlacementFinish(null, new Color32(240, 120, 0, 255), null));
                Assert.That((Color32)light.color, Is.EqualTo(new Color32(128, 64, 0, 255)));
                Assert.That(light.transform.localPosition, Is.EqualTo(new Vector3(0, 1.7f, 0.25f)));
                Assert.That(model.GetComponent<Renderer>().HasPropertyBlock(), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(model);
            }
        }

        [Test]
        public void MaterialReportMergesDyeByRgbAcrossPiecesWithoutChangingConstructionUnits()
        {
            var seat = new DyeChannel("Seat", 64);
            var chair = new FinishOptions(new DyeChannel("Frame", 216), seat);
            var wall = new FinishOptions(new DyeChannel("Dye", 1000));
            var red = new Color32(176, 64, 48, 255);
            var black = new Color32(0, 0, 0, 255);
            var area = new Materials();
            area.Add("Planks", 3);
            var tile = new Materials();
            for (int i = 0; i < 4; i++) tile.AddDyes(chair, new PlacementFinish("oak", null, red));
            area.Add(tile);
            for (int i = 0; i < 5; i++) area.AddDyes(wall, new PlacementFinish(null, black, null));
            area.AddDyes(wall, default);
            string report = area.ToString();
            Assert.That(report, Does.Contain("Planks = 3"));
            Assert.That(report, Does.Contain("#B04030 = 256 g"));
            Assert.That(report, Does.Contain("#000000 = 5 kg"));
            Assert.That(new Materials().ToString(), Does.Not.Contain("Dye by color"));
            var same = new Materials();
            same.AddDyes(chair, new PlacementFinish(null, black, black));
            Assert.That(same.ToString(), Does.StartWith("Dye by color").And.Not.Contain("None"));
            Assert.That(same.ToString(), Does.Contain("#000000 = 280 g"));
        }

        private sealed class LoadWarnings : ICategoryLogger
        {
            public int Count { get; private set; }
            public void Warning(string message) => Count++;
            public void Error(string message) => Assert.Fail(message);
            public void Message(string message) { }
            public void Exception(Exception exception) => Assert.Fail(exception.Message);
            public void Write(LogType type, string message) => Assert.Fail(message);
        }

        private sealed class CheckedAssets : IWurmAssetFacade
        {
            private readonly HashSet<string> _paths = new HashSet<string>(Directory
                .EnumerateFiles(Application.streamingAssetsPath, "*", SearchOption.AllDirectories)
                .Select(p => p.Replace('\\', '/').Substring(Application.streamingAssetsPath.Length + 1)),
                StringComparer.Ordinal);

            public void AssertPath(string location) => Assert.That(_paths.Contains(location), Is.True, location);

            public TextureReference GetTextureReference(string location)
            {
                AssertPath(location);
                return new TextureReference(null, location);
            }

            public TextureReference GetMaskReference(string location) => GetTextureReference(location);
            public TextureReference GetTextureReference(XmlElement element) => throw new NotSupportedException();
            public void LoadTextureDefinitions(XmlDocument document) => throw new NotSupportedException();
            public ModelHandle GetModel(XmlElement element, int layer) => throw new NotSupportedException();
            public ModelHandle GetModel(XmlElement element, Vector3 scale, int layer) => throw new NotSupportedException();
            public ModelHandle GetModel(string location, int layer) => throw new NotSupportedException();
            public ModelHandle GetModel(string location, Vector3 scale, int layer) => throw new NotSupportedException();
        }
    }
}
