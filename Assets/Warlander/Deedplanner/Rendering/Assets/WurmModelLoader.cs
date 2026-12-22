using Warlander.Deedplanner.Platform.Web;
using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using Warlander.Deedplanner.Logging;
using Object = UnityEngine.Object;

namespace Warlander.Deedplanner.Rendering.Assets
{
    public class WurmModelLoader : IWurmModelLoader
    {
        private static readonly Regex _lowerDetailMesh = new Regex(@"lod0*[1-9][0-9]*(?:mesh)?\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private readonly IWurmMeshLoader _meshLoader;
        private readonly IWurmMaterialLoader _materialLoader;
        private readonly ICategoryLogger _logger;

        public WurmModelLoader(IWurmMeshLoader meshLoader, IWurmMaterialLoader materialLoader, ICategoryLogger logger)
        {
            _meshLoader = meshLoader;
            _materialLoader = materialLoader;
            _logger = logger;
        }

        public async Task<GameObject> LoadModelAsync(string path)
        {
            return await LoadModelAsync(path, Vector3.one);
        }

        public async Task<GameObject> LoadModelAsync(string path, Vector3 scale)
        {
            _logger.Message("Loading model at " + path);

            var data = await WebUtils.ReadUrlToByteArrayAsync(path);
            if (data == null)
            {
                _logger.Error("Unable to download model: " + path);
                return null;
            }

            using BinaryReader source = new BinaryReader(new MemoryStream(data));
            string fileFolder = path.Substring(0, path.LastIndexOf("/", StringComparison.Ordinal));

            int meshCount = source.ReadInt32();
            GameObject model = new GameObject(Path.GetFileNameWithoutExtension(path));
            model.SetActive(false);
            try
            {
                for (int i = 0; i < meshCount; i++)
                {
                    await LoadMeshObjectAsync(source, fileFolder, scale, model.transform);
                }

                model.SetActive(true);
                return model;
            }
            catch
            {
                if (model)
                {
                    foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
                        Release(filter.sharedMesh);
                    Release(model);
                }
                throw;
            }
        }

        private async Task LoadMeshObjectAsync(BinaryReader source, string fileFolder, Vector3 scale, Transform parent)
        {
            Mesh loadedMesh = _meshLoader.LoadMesh(source, scale);
            string meshName = loadedMesh.name;
            bool discardMesh = meshName.Contains("boundingbox", StringComparison.OrdinalIgnoreCase)
                               || meshName.Contains("pickingbox", StringComparison.OrdinalIgnoreCase)
                               || _lowerDetailMesh.IsMatch(meshName);
            MeshRenderer renderer = null;
            if (discardMesh)
            {
                _logger.Message("Discarding mesh " + meshName);
                Release(loadedMesh);
            }
            else
            {
                _logger.Message("Loading mesh " + meshName);
                GameObject meshObject = new GameObject(meshName);
                meshObject.transform.SetParent(parent, false);
                meshObject.AddComponent<MeshFilter>().sharedMesh = loadedMesh;
                renderer = meshObject.AddComponent<MeshRenderer>();
            }

            int materialsCount = source.ReadInt32();
            if (materialsCount < 1)
            {
                throw new InvalidDataException("Mesh has no materials: " + meshName);
            }

            if (!discardMesh)
            {
                renderer.sharedMaterial = await _materialLoader.LoadMaterialAsync(source, fileFolder);
            }

            // WOM does not group triangles by material. Consume unused records to reach the next mesh.
            for (int i = discardMesh ? 0 : 1; i < materialsCount; i++)
            {
                _materialLoader.LoadMaterialMetadata(source, fileFolder);
            }
        }

        private static void Release(Object instance)
        {
            if (Application.isPlaying) Object.Destroy(instance);
            else Object.DestroyImmediate(instance);
        }
    }
}
