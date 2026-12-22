using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Warlander.Deedplanner.Rendering.Assets.Tests
{
    public class SurfaceFinishTests
    {
        private readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object created in _created)
                if (created) Object.DestroyImmediate(created);
            _created.Clear();
        }

        [TestCase("Warlander/ModelShader")]
        [TestCase("DeedPlanner/Ghost")]
        public void ModelAndPreviewHaveTheSameDisabledFinishByDefault(string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            Assert.That(shader, Is.Not.Null);
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False);
            Material material = Track(new Material(shader));
            Assert.That(material.HasProperty(ShaderPropertyIds.FinishMask), Is.True);
            Assert.That(material.HasProperty(ShaderPropertyIds.FinishWeights), Is.True);
            Assert.That(material.GetVector(ShaderPropertyIds.FinishWeights), Is.EqualTo(Vector4.zero));
            Assert.That(material.HasProperty(ShaderPropertyIds.PrimaryDye), Is.True);
            Assert.That(material.HasProperty(ShaderPropertyIds.SecondaryDye), Is.True);
            Assert.That(material.HasProperty(ShaderPropertyIds.MaterialTint), Is.True);
            Assert.That(material.GetFloat(ShaderPropertyIds.AlphaCutoff), Is.EqualTo(0.5f));
            Assert.That(material.GetFloat(ShaderPropertyIds.FinishEmission), Is.Zero);
        }

        [Test]
        public void CompressedMaskPreservesEndpointsAndFlipsEachMipIncludingPartialBlocks()
        {
            if (!SystemInfo.SupportsTextureFormat(TextureFormat.DXT1)) Assert.Ignore("Native DXT1 unavailable.");
            Texture2D texture = LoadMask(CreateMask(false, 4));
            Assert.That(texture.format, Is.EqualTo(TextureFormat.DXT1));
            Assert.That(texture.isDataSRGB, Is.False);
            Assert.That(texture.mipmapCount, Is.EqualTo(4));
            byte[] blocks = texture.GetRawTextureData();
            Assert.That(blocks.Length, Is.EqualTo(56));
            CollectionAssert.AreEqual(new byte[] { 0, 248, 0, 0, 255, 170, 85, 0 }, new ArraySegment<byte>(blocks, 0, 8));
            CollectionAssert.AreEqual(new byte[] { 224, 7, 31, 0, 255, 170, 85, 0 }, new ArraySegment<byte>(blocks, 24, 8));
            CollectionAssert.AreEqual(new byte[] { 255, 170, 85, 0 }, new ArraySegment<byte>(blocks, 36, 4));
            CollectionAssert.AreEqual(new byte[] { 85, 0, 170, 255 }, new ArraySegment<byte>(blocks, 44, 4));
            CollectionAssert.AreEqual(new byte[] { 0, 85, 170, 255 }, new ArraySegment<byte>(blocks, 52, 4));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CutoutKeepsAuthoredColorAndAlphaRowsDownToOnePixel(bool compressed)
        {
            if (compressed && !SystemInfo.SupportsTextureFormat(TextureFormat.DXT5)) Assert.Ignore("Native DXT5 unavailable.");
            byte[] data = CreateMask(true, 4);
            for (int i = 0; i < 7; i++)
            {
                int block = 128 + i * 16;
                data[block] = (byte)(224 + i);
                data[block + 1] = (byte)(14 + i);
                // Each DXT5 row has a different selector, including the two partial mip levels.
                long selectors = 0;
                for (int pixel = 0; pixel < 16; pixel++)
                    selectors |= (long)(pixel / 4) << (3 * pixel);
                for (int j = 0; j < 6; j++) data[block + 2 + j] = (byte)(selectors >> (8 * j));
            }

            var codec = typeof(DDSTextureLoader).Assembly.GetType("Warlander.Deedplanner.Rendering.Assets.DxtMipChain");
            var texture = Track((Texture2D)codec.GetMethod("Create").Invoke(null, new object[]
                { data, 8, 8, true, null, false, compressed }));
            Assert.That(texture.format, Is.EqualTo(compressed ? TextureFormat.DXT5 : TextureFormat.RGBA32));
            Assert.That(texture.isDataSRGB, Is.True);
            Assert.That(texture.mipmapCount, Is.EqualTo(4));
            Color32[] pixels = texture.GetPixels32();
            Assert.That(pixels[7 * 8].a, Is.EqualTo(224));
            Assert.That(pixels[6 * 8].a, Is.EqualTo(14));
            Assert.That(pixels[5 * 8].a, Is.EqualTo(194).Within(1));
            Assert.That(pixels[0].a, Is.EqualTo(166).Within(1));
            Assert.That(texture.GetPixels32(1)[12].a, Is.EqualTo(228));
            Assert.That(texture.GetPixels32(2)[0].a, Is.EqualTo(19));
            Assert.That(texture.GetPixels32(3)[0].a, Is.EqualTo(230));
        }

        [Test]
        public void FallbackMatchesDesktopAlphaForBothDxt5Palettes()
        {
            byte[] data = CreateMask(true, 1);
            for (int i = 0; i < 2; i++)
            {
                int block = 128 + i * 16;
                data[block + i] = 255;
                long selectors = 0;
                for (int pixel = 0; pixel < 8; pixel++)
                    selectors |= (long)pixel << (3 * pixel);
                for (int j = 0; j < 3; j++) data[block + 2 + j] = (byte)(selectors >> (8 * j));
            }

            var loader = new DDSTextureLoader(null, preserveMipMaps: true);
            MethodInfo load = typeof(DDSTextureLoader).GetMethod("LoadTextureDxt", BindingFlags.NonPublic | BindingFlags.Instance);
            var texture = Track((Texture2D)load.Invoke(loader, new object[] { data, true, false, false, null }));
            Color32[] pixels = texture.GetPixels32();
            byte[] expected = { 255, 0, 219, 183, 0, 255, 48, 96, 144, 111, 72, 36, 159, 207, 0, 255 };
            for (int i = 0; i < expected.Length; i++)
                Assert.That(pixels[(7 - i / 8) * 8 + i % 8].a, Is.EqualTo(expected[i]));
        }

        [Test]
        public async Task AnisotropyOnlyChangesTheSelectedColorTexture()
        {
            var color = Track(new Texture2D(4, 4));
            var normal = Track(new Texture2D(4, 4, TextureFormat.RGBA32, false, true));
            int original = normal.anisoLevel;
            var factory = new TextureReferenceFactory(new Loader(Task.FromResult(normal)), null, new Loader(Task.FromResult(color)));
            var document = new XmlDocument();
            document.LoadXml("<tex location='leaves.dds' normal='leaves_n.dds' alphaCutoff='0.9' anisotropy='4'/>");
            factory.LoadTextureDefinitions(document);
            TextureReference reference = factory.GetTextureReference("leaves.dds");
            Assert.That(await reference.LoadForRenderingAsync(), Is.SameAs(color));
            Assert.That(await reference.LoadOrGetNormalAsync(), Is.SameAs(normal));
            Assert.That(color.anisoLevel, Is.EqualTo(4));
            Assert.That(normal.anisoLevel, Is.EqualTo(original));
        }

        [TestCase("-1")]
        [TestCase("17")]
        [TestCase("3.5")]
        public void InvalidAnisotropyIsRejected(string value)
        {
            var document = new XmlDocument();
            document.LoadXml($"<override mesh='bush' texture='leaves.dds' anisotropy='{value}'/>");
            var factory = new TextureReferenceFactory(null, null);
            Assert.Throws<FormatException>(() => factory.LoadTextureDefinitions(document));
        }

        [Test]
        public async Task CutoutDefinitionAppliesToTextureAndOverrideWithoutAffectingPlainSurfaces()
        {
            Texture2D texture = Track(new Texture2D(4, 4));
            var ordinary = new Loader(Task.FromResult(texture));
            var mips = new Loader(Task.FromResult(texture));
            var factory = new TextureReferenceFactory(ordinary, null, mips);
            var document = new XmlDocument();
            document.LoadXml("<model><tex location='leaves.dds' alphaCutoff='0.9'/>"
                + "<override mesh='bush' texture='flowers.dds' alphaCutoff='0.7'/></model>");
            factory.LoadTextureDefinitions(document);
            var material = Track(new Material(Shader.Find("Warlander/ModelShader")));
            await ModelMaterialTextures.ApplyAsync(material, factory.GetTextureReference("leaves.dds"));
            Assert.That(material.GetFloat(ShaderPropertyIds.AlphaCutoff), Is.EqualTo(0.9f));
            await ModelMaterialTextures.ApplyAsync(material, factory.GetTextureReference("flowers.dds"));
            Assert.That(material.GetFloat(ShaderPropertyIds.AlphaCutoff), Is.EqualTo(0.7f));
            Assert.That(mips.Count, Is.EqualTo(2));
            Assert.That(mips.LinearData, Is.False);
            await ModelMaterialTextures.ApplyAsync(material, factory.GetTextureReference("trunk.dds"));
            Assert.That(material.GetFloat(ShaderPropertyIds.AlphaCutoff), Is.EqualTo(0.5f));
            Assert.That(ordinary.Count, Is.EqualTo(1));
        }

        [TestCase("-0.01")]
        [TestCase("1.01")]
        [TestCase("NaN")]
        public void CutoutRejectsInvalidCoverage(string value)
        {
            var document = new XmlDocument();
            document.LoadXml($"<tex location='leaves.dds' alphaCutoff='{value}'/>");
            var factory = new TextureReferenceFactory(null, null);
            Assert.Throws<FormatException>(() => factory.LoadTextureDefinitions(document));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MaskFallbackDecodesRgbAndOrientationWithoutRecompression(bool dxt5)
        {
            Texture2D texture = LoadMask(CreateMask(dxt5, 1));
            Assert.That(texture.format, Is.EqualTo(TextureFormat.RGBA32));
            Assert.That(texture.isDataSRGB, Is.False);
            Color32[] pixels = texture.GetPixels32();
            Assert.That(pixels[7 * 8], Is.EqualTo((Color32)Color.red));
            Assert.That(pixels[7 * 8 + 4], Is.EqualTo((Color32)Color.green));
            Assert.That(pixels[6 * 8], Is.EqualTo((Color32)Color.blue));
            Assert.That(pixels[2 * 8], Is.EqualTo((Color32)Color.black));
            Assert.That(pixels[5 * 8], Is.EqualTo(new Color32(170, 0, 85, 255)));
            Assert.That(pixels[5 * 8 + 4], Is.EqualTo(new Color32(0, 175, 85, 255)));
            Assert.That(pixels[4 * 8 + 4], Is.EqualTo(new Color32(0, 80, 170, 255)));
        }

        [TestCase(3)]
        [TestCase(4)]
        public void MaskFallbackKeepsAuthoredMipLevelsInsteadOfAveragingThem(int levels)
        {
            Texture2D texture = LoadMask(CreateMask(true, levels));
            Assert.That(texture.format, Is.EqualTo(TextureFormat.RGBA32));
            Assert.That(texture.mipmapCount, Is.EqualTo(levels));
            Assert.That(texture.GetPixels32(1)[12], Is.EqualTo((Color32)Color.red));
            Assert.That(texture.GetPixels32(2)[2], Is.EqualTo((Color32)Color.green));
            Assert.That(texture.GetPixels32(2)[0], Is.EqualTo((Color32)Color.black));
            if (levels == 4) Assert.That(texture.GetPixels32(3)[0], Is.EqualTo((Color32)Color.red));
        }

        [TestCase(true, 0, 0, 0, 0.3f, 0.3f, 0.3f)]
        [TestCase(true, 255, 255, 255, 0.7f, 0.7f, 0.7f)]
        [TestCase(true, 128, 128, 128, 0.500784f, 0.500784f, 0.500784f)]
        [TestCase(true, 128, 128, 129, 0.721961f, 0.721961f, 0.725882f)]
        [TestCase(true, 255, 0, 0, 1.22f, 0.22f, 0.22f)]
        [TestCase(false, 0, 0, 0, 0.03f, 0.03f, 0.03f)]
        [TestCase(false, 255, 255, 255, 0.699394f, 0.699394f, 0.699394f)]
        [TestCase(false, 128, 128, 128, 0.218954f, 0.218954f, 0.218954f)]
        [TestCase(false, 128, 128, 129, 0.488349f, 0.488349f, 0.494203f)]
        [TestCase(false, 255, 0, 0, 1.548787f, 0.035754f, 0.035754f)]
        public async Task LinearFactorsDistinguishExactGreysFromOtherColors(bool wall, int r, int g, int b,
            float red, float green, float blue)
        {
            Renderer renderer = CreateRenderer();
            var surface = new SurfaceFinish(solid: Vector3.right);
            await surface.ApplyAsync(renderer, new Color32((byte)r, (byte)g, (byte)b, 255), null, null, wall);
            MaterialPropertyBlock block = Read(renderer);
            Assert.That(block.GetVector(ShaderPropertyIds.FinishWeights), Is.EqualTo(new Vector4(1, 0, 0, 0)));
            Vector4 primary = block.GetVector(ShaderPropertyIds.PrimaryDye);
            Assert.That(primary.x, Is.EqualTo(red).Within(0.00001f));
            Assert.That(primary.y, Is.EqualTo(green).Within(0.00001f));
            Assert.That(primary.z, Is.EqualTo(blue).Within(0.00001f));
            Assert.That((Vector3)block.GetVector(ShaderPropertyIds.SecondaryDye), Is.EqualTo(Vector3.one));
        }

        [Test]
        public async Task SharedMaskLoadsAsDataAndKeepsEachFinishIndependentOfShearAndFade()
        {
            var pending = new TaskCompletionSource<Texture2D>();
            var loader = new Loader(pending.Task);
            var factory = new TextureReferenceFactory(loader, null);
            TextureReference mask = factory.GetMaskReference("finish.dds");
            Assert.That(factory.GetMaskReference(Application.streamingAssetsPath + "/finish.dds"), Is.SameAs(mask));
            Assert.That(factory.GetTextureReference("finish.dds"), Is.Not.SameAs(mask));
            var surface = new SurfaceFinish(mask);
            Renderer a = CreateRenderer(), b = CreateRenderer();
            Material shared = Track(new Material(Shader.Find("Warlander/ModelShader")));
            a.sharedMaterial = b.sharedMaterial = shared;
            Vector3 tint = new Vector3(1.25f, 1, 0.5f);
            Task first = surface.ApplyAsync(a, null, Color.black, tint, false);
            Task second = surface.ApplyAsync(b, Color.white, Color.red, tint, false);
            Assert.That(loader.Count, Is.EqualTo(1));
            Assert.That(loader.LinearData, Is.True);
            Assert.That(loader.NormalMap, Is.False);
            var duringLoad = new MaterialPropertyBlock();
            var slope = new Vector4(-0.2f, 0.1f, 0, 0);
            duringLoad.SetVector(ShaderPropertyIds.ShearY, slope);
            duringLoad.SetColor(ShaderPropertyIds.BaseColor, Color.gray);
            a.SetPropertyBlock(duringLoad);
            Texture2D texture = Track(new Texture2D(2, 2));
            pending.SetResult(texture);
            await Task.WhenAll(first, second);

            var firstBlock = Read(a);
            var secondBlock = Read(b);
            Assert.That(firstBlock.GetVector(ShaderPropertyIds.ShearY), Is.EqualTo(slope));
            Assert.That(firstBlock.GetColor(ShaderPropertyIds.BaseColor), Is.EqualTo(Color.gray));
            Assert.That(firstBlock.GetTexture(ShaderPropertyIds.FinishMask), Is.SameAs(texture));
            Assert.That(secondBlock.GetTexture(ShaderPropertyIds.FinishMask), Is.SameAs(texture));
            Assert.That(firstBlock.GetVector(ShaderPropertyIds.FinishWeights).w, Is.EqualTo(1f));
            Assert.That(firstBlock.GetVector(ShaderPropertyIds.MaterialTint).x, Is.EqualTo(1.633812f).Within(0.00001f));
            Assert.That(firstBlock.GetVector(ShaderPropertyIds.SecondaryDye).x, Is.EqualTo(0.03f));
            Assert.That((Vector3)secondBlock.GetVector(ShaderPropertyIds.MaterialTint), Is.EqualTo(Vector3.one));
            Assert.That(secondBlock.GetVector(ShaderPropertyIds.SecondaryDye).x, Is.GreaterThan(1));
            Assert.That(a.sharedMaterial, Is.SameAs(shared));
            Assert.That(b.sharedMaterial, Is.SameAs(shared));
            Assert.That(shared.GetVector(ShaderPropertyIds.FinishWeights), Is.EqualTo(Vector4.zero));
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task AlternateBaseTracksActiveChannelsAndReturnsToOriginal(bool paintedOnSecondary)
        {
            Renderer renderer = CreateRenderer();
            var original = Track(new Material(Shader.Find("Warlander/ModelShader")));
            renderer.sharedMaterial = original;
            Texture2D albedo = Track(new Texture2D(2, 2)), paint = Track(new Texture2D(2, 2)), wood = Track(new Texture2D(2, 2));
            original.SetTexture(ShaderPropertyIds.BaseMap, albedo);
            var paintedTexture = new TextureReference(new Loader(Task.FromResult(paint)), "paint.dds", alphaCutoff: 0.7f);
            var materialTexture = new TextureReference(new Loader(Task.FromResult(wood)), "wood.dds");
            var surface = new SurfaceFinish(null, Vector3.one, paintedTexture, materialTexture, paintedOnSecondary);
            await surface.ApplyAsync(renderer, null, null, null, false);
            Assert.That(renderer.HasPropertyBlock(), Is.False);
            await surface.ApplyAsync(renderer, Color.red, null, Vector3.one, false);
            Assert.That(Read(renderer).GetTexture(ShaderPropertyIds.BaseMap), Is.SameAs(paint));
            Assert.That(Read(renderer).GetFloat(ShaderPropertyIds.AlphaCutoff), Is.EqualTo(0.7f));
            await surface.ApplyAsync(renderer, null, Color.red, Vector3.one, false);
            Assert.That(Read(renderer).GetTexture(ShaderPropertyIds.BaseMap), Is.SameAs(paintedOnSecondary ? paint : wood));
            await surface.ApplyAsync(renderer, null, null, null, false);
            Assert.That(Read(renderer).GetVector(ShaderPropertyIds.FinishWeights), Is.EqualTo(Vector4.zero));
            Assert.That(Read(renderer).GetTexture(ShaderPropertyIds.BaseMap), Is.SameAs(albedo));
            Assert.That(Read(renderer).GetFloat(ShaderPropertyIds.AlphaCutoff), Is.EqualTo(0.5f));
        }

        [Test]
        public async Task MissingAlternateTexturePreservesTheModelAndCanRetry()
        {
            Renderer renderer = CreateRenderer();
            var loader = new Loader(Task.FromResult(Texture2D.whiteTexture));
            var surface = new SurfaceFinish(solid: Vector3.right,
                paintedTexture: new TextureReference(loader, "absent.dds"));
            string originalName = Texture2D.whiteTexture.name;
            await surface.ApplyAsync(renderer, Color.red, null, null, false);
            await surface.ApplyAsync(renderer, Color.red, null, null, false);
            Assert.That(loader.Count, Is.EqualTo(2));
            Assert.That(Texture2D.whiteTexture.name, Is.EqualTo(originalName));
            Assert.That(renderer.HasPropertyBlock(), Is.False);
        }

        [Test]
        public async Task GlassOnlyEmitsWhenLitAndRestoresUnderlyingMetalFinish()
        {
            Renderer renderer = CreateRenderer();
            var original = Track(new Material(Shader.Find("Warlander/ModelShader")));
            renderer.sharedMaterial = original;
            Texture2D albedo = Track(new Texture2D(2, 2)), glass = Track(new Texture2D(2, 2));
            original.SetTexture(ShaderPropertyIds.BaseMap, albedo);
            var surface = new SurfaceFinish(solid: Vector3.up,
                litTexture: new TextureReference(new Loader(Task.FromResult(glass)), "lit.dds"), litEmission: 0.6f);
            await surface.ApplyAsync(renderer, null, null, null, false, lit: true);
            Assert.That(Read(renderer).GetTexture(ShaderPropertyIds.BaseMap), Is.SameAs(glass));
            Assert.That(Read(renderer).GetFloat(ShaderPropertyIds.FinishEmission), Is.EqualTo(0.6f));
            await surface.ApplyAsync(renderer, null, null, Vector3.one, false, emission: 0.2f);
            Assert.That(Read(renderer).GetTexture(ShaderPropertyIds.BaseMap), Is.SameAs(albedo));
            Assert.That(Read(renderer).GetFloat(ShaderPropertyIds.FinishEmission), Is.EqualTo(0.2f));
            await surface.ApplyAsync(renderer, null, null, null, false);
            Assert.That(Read(renderer).GetFloat(ShaderPropertyIds.FinishEmission), Is.Zero);
        }

        [Test]
        public async Task DelayedMaskCannotOverwriteALaterPreviewOrAccessDestroyedRenderers()
        {
            Renderer a = CreateRenderer(), b = CreateRenderer();
            var pending = new TaskCompletionSource<Texture2D>();
            var slow = new SurfaceFinish(new TextureReference(new Loader(pending.Task), "delayed.dds", linearData: true));
            Task stale = slow.ApplyAsync(a, Color.white, null, null, false);
            Task deleted = slow.ApplyAsync(b, Color.white, null, null, false);
            Object.DestroyImmediate(b.gameObject);
            await new SurfaceFinish(solid: Vector3.right).ApplyAsync(a, Color.black, null, null, false);
            pending.SetResult(Track(new Texture2D(2, 2)));
            await Task.WhenAll(stale, deleted);
            Assert.That(Read(a).GetVector(ShaderPropertyIds.PrimaryDye).x, Is.EqualTo(0.03f));
            Assert.That(Read(a).HasTexture(ShaderPropertyIds.FinishMask), Is.False);
        }

        private Renderer CreateRenderer() => Track(new GameObject()).AddComponent<MeshRenderer>();

        private Texture2D LoadMask(byte[] bytes)
        {
            MethodInfo load = typeof(DDSTextureLoader).GetMethod("LoadTextureDxt", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(load, Is.Not.Null);
            return Track((Texture2D)load.Invoke(new DDSTextureLoader(null, preserveMipMaps: true),
                new object[] { bytes, true, false, true, null }));
        }

        private static byte[] CreateMask(bool dxt5, int levels)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(0x20534444);
            writer.Write(124);
            stream.Position = 12;
            writer.Write(8);
            writer.Write(8);
            writer.Write(dxt5 ? 64 : 32);
            stream.Position = 28;
            writer.Write(levels);
            stream.Position = 84;
            writer.Write(dxt5 ? 0x35545844 : 0x31545844);
            stream.Position = 128;
            for (int i = 0; i < 4 + levels - 1; i++)
            {
                if (dxt5) writer.Write(0L);
                writer.Write((ushort)(i % 2 == 0 ? 0xf800 : 0x07e0));
                writer.Write((ushort)(i < 2 ? 0x001f : 0));
                writer.Write(0xffaa5500u);
            }
            return stream.ToArray();
        }

        private static MaterialPropertyBlock Read(Renderer renderer)
        {
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            return block;
        }

        private T Track<T>(T value) where T : Object
        {
            _created.Add(value);
            return value;
        }

        private sealed class Loader : ITextureLoader
        {
            private readonly Task<Texture2D> _texture;
            public int Count { get; private set; }
            public bool LinearData { get; private set; }
            public bool NormalMap { get; private set; }

            public Loader(Task<Texture2D> texture) => _texture = texture;

            public Task<Texture2D> LoadTextureAsync(string location, bool readable, bool normalMap = false,
                bool linearData = false, Func<bool> canDiscardReadableData = null)
            {
                Count++;
                LinearData = linearData;
                NormalMap = normalMap;
                return _texture;
            }
        }
    }
}
