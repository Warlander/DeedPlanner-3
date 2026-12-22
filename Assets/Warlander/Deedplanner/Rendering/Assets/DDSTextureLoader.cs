using Warlander.Deedplanner.Platform.Web;
using System;
using System.Threading.Tasks;
using UnityEngine;
using Warlander.Deedplanner.Logging;
using Object = UnityEngine.Object;

namespace Warlander.Deedplanner.Rendering.Assets
{
    public class DDSTextureLoader : ITextureLoader
    {
        private readonly ICategoryLogger _logger;
        private readonly bool _preserveMipMaps;

        public DDSTextureLoader(ICategoryLogger logger, bool preserveMipMaps = false)
        {
            _logger = logger;
            _preserveMipMaps = preserveMipMaps;
        }

        public async Task<Texture2D> LoadTextureAsync(string location, bool readable, bool normalMap = false, bool linearData = false,
            Func<bool> canDiscardReadableData = null)
        {
            var data = await WebUtils.ReadUrlToByteArrayAsync(location);
            if (data == null)
            {
                _logger.Warning("Unable to load DDS texture: " + location + ". Returning placeholder instead.");
                return normalMap || linearData ? null : Texture2D.whiteTexture;
            }

            string name = location.Substring(location.LastIndexOf("/", StringComparison.Ordinal) + 1);

            Texture2D texture = LoadTextureDxt(data, readable, normalMap, linearData, canDiscardReadableData);
            texture.name = name;

            return texture;
        }

        private Texture2D LoadTextureDxt(byte[] ddsBytes, bool readable, bool normalMap, bool linearData = false,
            Func<bool> canDiscardReadableData = null)
        {
            byte ddsSizeCheck = ddsBytes[4];
            if (ddsSizeCheck != 124)
                throw new Exception("Invalid DDS DXTn texture. Unable to read");  //this header byte should be 124 for DDS image files

            int height = ReadShort(ddsBytes, 12);
            int width = ReadShort(ddsBytes, 16);
            if (_preserveMipMaps && !normalMap)
                return DxtMipChain.Create(ddsBytes, width, height, readable, canDiscardReadableData, linearData,
                    linearData || Application.platform != RuntimePlatform.WebGLPlayer);

            int totalSize = width * height;
            int pitch = ReadInt(ddsBytes, 20);

            const int ddsHeaderSize = 128;
            
            byte[] dxtBytes = new byte[ddsBytes.Length - ddsHeaderSize];
            Buffer.BlockCopy(ddsBytes, ddsHeaderSize, dxtBytes, 0, ddsBytes.Length - ddsHeaderSize);

            TextureFormat textureFormat;
            if (pitch == totalSize)
            {
                textureFormat = TextureFormat.DXT5;
            }
            else
            {
                textureFormat = TextureFormat.DXT1;
            }

            Texture2D dxtTexture = new Texture2D(width, height, textureFormat, false, normalMap || linearData);
            dxtTexture.LoadRawTextureData(dxtBytes);

            Texture2D finalTexture = new Texture2D(dxtTexture.width, dxtTexture.height, TextureFormat.RGBA32, true, normalMap || linearData);
            Color32[] pixelBuffer = dxtTexture.GetPixels32();
            if (Application.isPlaying)
            {
                Object.Destroy(dxtTexture);
            }
            else
            {
                Object.DestroyImmediate(dxtTexture);
            }

            int yScanSize = finalTexture.height / 2;
            int xScanSize = finalTexture.width;
            for (int y = 0; y < yScanSize; y++)
            {
                for (int x = 0; x < xScanSize; x++)
                {
                    int originalIndex = y * finalTexture.width + x;
                    int flippedIndex = (finalTexture.height - y - 1) * finalTexture.width + x;
                    Color32 temp = pixelBuffer[flippedIndex];
                    pixelBuffer[flippedIndex] = pixelBuffer[originalIndex];
                    pixelBuffer[originalIndex] = temp;
                }
            }
            if (normalMap)
            {
                // Match the V-flipped UVs and regenerated tangent basis.
                for (int i = 0; i < pixelBuffer.Length; i++)
                {
                    pixelBuffer[i].g = (byte)(255 - pixelBuffer[i].g);
                }
            }
            finalTexture.SetPixels32(pixelBuffer);
            finalTexture.Apply();
            // WebGL DXT re-encode loses the alpha channel (foliage cutout breaks) - skip it
            if (Application.platform != RuntimePlatform.WebGLPlayer)
            {
                finalTexture.Compress(true);
            }

            try
            {
                if (!readable && (canDiscardReadableData == null || canDiscardReadableData())) finalTexture.Apply(false, true);
                return finalTexture;
            }
            catch
            {
                if (Application.isPlaying) Object.Destroy(finalTexture);
                else Object.DestroyImmediate(finalTexture);
                throw;
            }
        }
        
        private short ReadShort(byte[] data, int index)
        {
            return (short) (data[index + 1] * 256 + data[index]);
        }

        private int ReadInt(byte[] data, int index)
        {
            return data[index + 3] * 256 * 256 * 256 + data[index + 2] * 256 * 256 + data[index + 1] * 256 + data[index];
        }
    }
}
