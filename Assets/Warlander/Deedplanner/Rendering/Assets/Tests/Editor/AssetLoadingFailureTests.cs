using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using Warlander.Deedplanner.Logging;
using Object = UnityEngine.Object;

namespace Warlander.Deedplanner.Rendering.Assets.Tests
{
    public class AssetLoadingFailureTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public async Task ModelLoader_HidesPartialMeshesAndReleasesFailedLoads(bool fail)
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".wom").Replace('\\', '/');
            var parts = new DelayedModelParts(fail);
            var loader = new WurmModelLoader(parts, parts, new RecordingLogger());
            GameObject model = null;
            try
            {
                string[] names = { "Post_LOD0Mesh", "Lode7Mesh", "PostLod1Mesh", "PostLOD12Mesh",
                    "Lod2MeshTrim", "PartBoundingBox", "PartPickingBox" };
                using (var writer = new BinaryWriter(File.Create(path)))
                {
                    writer.Write(names.Length);
                    foreach (string name in names)
                    {
                        writer.Write(name);
                        writer.Write(1);
                    }
                }

                try
                {
                    model = await loader.LoadModelAsync(path);
                    Assert.That(fail, Is.False);
                    Assert.That(model.activeSelf, Is.True);
                    Assert.That(model.GetComponentsInChildren<MeshFilter>().Select(filter => filter.name),
                        Is.EqualTo(new[] { "Post_LOD0Mesh", "Lode7Mesh", "Lod2MeshTrim" }));
                    Assert.That(parts.Meshes.Count(mesh => mesh), Is.EqualTo(3));
                }
                catch (InvalidOperationException error) when (fail)
                {
                    Assert.That(error.Message, Is.EqualTo("second material failed"));
                    Assert.That(parts.Root == null, Is.True);
                    Assert.That(parts.Meshes.All(mesh => !mesh), Is.True);
                }
                Assert.That(parts.FirstMeshWasVisible, Is.False);
            }
            finally
            {
                if (model) Object.DestroyImmediate(model);
                if (parts.Root) Object.DestroyImmediate(parts.Root);
                foreach (Mesh mesh in parts.Meshes)
                    if (mesh) Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(parts.Material);
                File.Delete(path);
            }
        }

        [Test]
        public async Task MaterialCache_DistinguishesGlossinessForPendingAndCompletedLoads()
        {
            var loader = new DelayedMaterialLoader();
            var cache = new MaterialCache(loader);
            var matte = new MaterialMetadata { MaterialName = "panel", TextureLocation = "panel.dds", Glossiness = 0.1f };
            MaterialMetadata shiny = matte;
            shiny.Glossiness = 0.8f;
            try
            {
                Task<Material> first = cache.GetOrCreateMaterialAsync(matte);
                Task<Material> second = cache.GetOrCreateMaterialAsync(shiny);
                Task<Material> repeated = cache.GetOrCreateMaterialAsync(matte);
                await Task.WhenAll(first, second, repeated);
                Assert.That(await second, Is.Not.SameAs(await first));
                Assert.That(await repeated, Is.SameAs(await first));
                Assert.That(await cache.GetOrCreateMaterialAsync(shiny), Is.SameAs(await second));
                Assert.That(await cache.GetOrCreateMaterialAsync(matte), Is.SameAs(await first));
                Assert.That(loader.Materials, Has.Count.EqualTo(2));
            }
            finally
            {
                foreach (Material material in loader.Materials) Object.DestroyImmediate(material);
            }
        }

        [Test]
        public async Task ModelHandle_RetriesAfterLoadFailure()
        {
            var logger = new RecordingLogger();
            var facade = new WurmAssetFacade(new StubLoggerSource(logger));
            var loader = new RetryModelLoader();
            typeof(WurmAssetFacade).GetField("_modelLoader", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(facade, loader);

            ModelHandle handle = facade.GetModel("Models/test.wom", 0);
            bool queuedCallbackCalled = false;
            GameObject instance = null;

            try
            {
                handle.CreateOrGetModel(_ => { });
                handle.CreateOrGetModel(_ => queuedCallbackCalled = true);
                loader.FailFirstLoad();
                await logger.ErrorLogged.Task;

                var completed = new TaskCompletionSource<GameObject>();
                handle.CreateOrGetModel(completed.SetResult);
                instance = await completed.Task;

                Assert.That(loader.Attempts, Is.EqualTo(2));
                Assert.That(queuedCallbackCalled, Is.False);
                Assert.That(instance, Is.Not.Null);
            }
            finally
            {
                if (instance)
                {
                    Object.DestroyImmediate(instance);
                }

                FieldInfo rootField = typeof(WurmAssetFacade).GetField("_modelsRoot", BindingFlags.Instance | BindingFlags.NonPublic);
                var root = rootField?.GetValue(facade) as GameObject;
                if (root)
                {
                    Object.DestroyImmediate(root);
                }
            }
        }

        [Test]
        public async Task MaterialCache_RetriesAfterLoadFailure()
        {
            var loader = new RetryMaterialLoader();
            var cache = new MaterialCache(loader);
            var metadata = new MaterialMetadata
            {
                MaterialName = "test",
                TextureLocation = "test.png"
            };
            Material material = null;

            try
            {
                Assert.ThrowsAsync<InvalidOperationException>(async () => await cache.GetOrCreateMaterialAsync(metadata));
                material = await cache.GetOrCreateMaterialAsync(metadata);

                Assert.That(loader.Attempts, Is.EqualTo(2));
                Assert.That(material, Is.Not.Null);
            }
            finally
            {
                if (material)
                {
                    Object.DestroyImmediate(material);
                }
            }
        }

        private sealed class DelayedModelParts : IWurmMeshLoader, IWurmMaterialLoader
        {
            private readonly bool _fail;
            private int _requests;
            public List<Mesh> Meshes { get; } = new List<Mesh>();
            public Material Material { get; } = new Material(Shader.Find("Standard"));
            public GameObject Root { get; private set; }
            public bool? FirstMeshWasVisible { get; private set; }

            public DelayedModelParts(bool fail)
            {
                _fail = fail;
            }

            public Mesh LoadMesh(BinaryReader source, Vector3 scale)
            {
                var mesh = new Mesh { name = source.ReadString() };
                Meshes.Add(mesh);
                return mesh;
            }

            public async Task<Material> LoadMaterialAsync(BinaryReader source, string modelFolder)
            {
                if (++_requests == 2)
                {
                    await Task.Yield();
                    MeshFilter first = Resources.FindObjectsOfTypeAll<MeshFilter>().Single(filter => filter.sharedMesh == Meshes[0]);
                    Root = first.transform.root.gameObject;
                    FirstMeshWasVisible = first.gameObject.activeInHierarchy;
                    if (_fail) throw new InvalidOperationException("second material failed");
                }
                return Material;
            }

            public MaterialMetadata LoadMaterialMetadata(BinaryReader source, string modelFolder) => default;
        }

        private sealed class DelayedMaterialLoader : IMaterialLoader
        {
            public List<Material> Materials { get; } = new List<Material>();

            public async Task<Material> CreateMaterialAsync(MaterialMetadata materialMetadata)
            {
                await Task.Yield();
                var material = new Material(Shader.Find("Standard"));
                Materials.Add(material);
                return material;
            }
        }

        private class RetryModelLoader : IWurmModelLoader
        {
            private readonly TaskCompletionSource<GameObject> _firstLoad = new TaskCompletionSource<GameObject>();

            public int Attempts { get; private set; }

            public Task<GameObject> LoadModelAsync(string path)
            {
                return LoadModelAsync(path, Vector3.one);
            }

            public Task<GameObject> LoadModelAsync(string path, Vector3 scale)
            {
                Attempts++;
                if (Attempts == 1)
                {
                    return _firstLoad.Task;
                }

                return Task.FromResult(new GameObject("Master model"));
            }

            public void FailFirstLoad()
            {
                _firstLoad.SetException(new InvalidOperationException("load failed"));
            }
        }

        private class RetryMaterialLoader : IMaterialLoader
        {
            public int Attempts { get; private set; }

            public Task<Material> CreateMaterialAsync(MaterialMetadata materialMetadata)
            {
                Attempts++;
                if (Attempts == 1)
                {
                    return Task.FromException<Material>(new InvalidOperationException("load failed"));
                }

                return Task.FromResult(new Material(Shader.Find("Standard")));
            }
        }

        private class StubLoggerSource : ILoggerSource
        {
            private readonly ICategoryLogger _logger;

            public StubLoggerSource(ICategoryLogger logger)
            {
                _logger = logger;
            }

            public ICategoryLogger Create(LogCategory category)
            {
                return _logger;
            }
        }

        private class RecordingLogger : ICategoryLogger
        {
            public TaskCompletionSource<bool> ErrorLogged { get; } = new TaskCompletionSource<bool>();

            public void Message(string message) { }
            public void Warning(string message) { }
            public void Error(string message) { ErrorLogged.TrySetResult(true); }
            public void Exception(Exception exception) { }
            public void Write(LogType type, string message) { }
        }
    }
}
