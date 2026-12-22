using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Warlander.Deedplanner.Rendering.Assets
{
    public class MaterialCache : IMaterialCache
    {
        private readonly Dictionary<MaterialKey, Material> _cachedMaterials = new Dictionary<MaterialKey, Material>();
        private readonly Dictionary<MaterialKey, Task<Material>> _pendingMaterials = new Dictionary<MaterialKey, Task<Material>>();
        private readonly IMaterialLoader _materialLoader;

        public MaterialCache(IMaterialLoader materialLoader)
        {
            _materialLoader = materialLoader;
        }

        public async Task<Material> GetOrCreateMaterialAsync(MaterialMetadata materialMetadata)
        {
            MaterialKey materialKey = new MaterialKey(materialMetadata);

            if (_cachedMaterials.TryGetValue(materialKey, out Material cachedMaterial))
            {
                return cachedMaterial;
            }

            if (_pendingMaterials.TryGetValue(materialKey, out Task<Material> pendingTask))
            {
                return await pendingTask;
            }

            Task<Material> materialTask = _materialLoader.CreateMaterialAsync(materialMetadata);
            _pendingMaterials[materialKey] = materialTask;

            try
            {
                Material material = await materialTask;
                _cachedMaterials[materialKey] = material;
                return material;
            }
            finally
            {
                _pendingMaterials.Remove(materialKey);
            }
        }

        private readonly struct MaterialKey
        {
            public string Name { get; }
            public string TextureLocation { get; }
            public float Glossiness { get; }

            public MaterialKey(MaterialMetadata metadata)
            {
                Name = metadata.MaterialName;
                TextureLocation = metadata.TextureLocation;
                Glossiness = metadata.Glossiness;
            }
        }
    }
}
