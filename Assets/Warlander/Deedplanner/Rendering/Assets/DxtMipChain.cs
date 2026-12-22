using System;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Warlander.Deedplanner.Rendering.Assets
{
    internal static class DxtMipChain
    {
        private const int HeaderSize = 128;
        private const int Dxt1 = 0x31545844;
        private const int Dxt5 = 0x35545844;
        // Fixed-point BC3 interpolation keeps pixels on the same side of the desktop sampler's cutoff.
        private static readonly int[] _eightAlphaWeights = { 289, 578, 892, 1156, 1470, 1759 };
        private static readonly int[] _sixAlphaWeights = { 385, 770, 1278, 1663 };

        public static Texture2D Create(byte[] data, int width, int height, bool readable,
            Func<bool> canDiscardReadableData, bool linearData, bool allowCompression)
        {
            if (data.Length < HeaderSize || width <= 0 || height <= 0)
                throw new InvalidDataException("Invalid DDS header.");
            int format = BitConverter.ToInt32(data, 84);
            if (format != Dxt1 && format != Dxt5)
                throw new InvalidDataException("Expected DXT1 or DXT5 data.");
            int blockSize = format == Dxt1 ? 8 : 16;
            if (data.Length - HeaderSize < checked((width + 3) / 4 * ((height + 3) / 4) * blockSize))
                throw new InvalidDataException("Truncated DDS texture.");

            int levels = BitConverter.ToInt32(data, 28);
            bool authoredMips = levels > 1 && levels <= 1 + Math.Log(Math.Max(width, height), 2);
            TextureFormat compressed = format == Dxt1 ? TextureFormat.DXT1 : TextureFormat.DXT5;
            bool native = authoredMips && allowCompression && SystemInfo.SupportsTextureFormat(compressed)
                && (format == Dxt1 || !linearData) && width >= 4 && height >= 4
                && Mathf.IsPowerOfTwo(width) && Mathf.IsPowerOfTwo(height);
            var texture = new Texture2D(width, height, native ? compressed : TextureFormat.RGBA32,
                authoredMips ? levels : Texture.GenerateAllMips, linearData);
            try
            {
                if (native) texture.LoadRawTextureData(FlipBlocks(data, width, height, levels, blockSize));
                else
                {
                    int offset = HeaderSize;
                    int count = authoredMips ? levels : 1;
                    for (int level = 0; level < count; level++)
                    {
                        int size = (width + 3) / 4 * ((height + 3) / 4) * blockSize;
                        if (data.Length - offset < size)
                            throw new InvalidDataException("Truncated DDS mip level.");
                        texture.SetPixels32(Decode(data, offset, width, height, blockSize, !linearData), level);
                        offset += size;
                        width = Math.Max(1, width / 2);
                        height = Math.Max(1, height / 2);
                    }
                }
                texture.Apply(!authoredMips, !readable && (canDiscardReadableData == null || canDiscardReadableData()));
                return texture;
            }
            catch
            {
                if (Application.isPlaying) Object.Destroy(texture);
                else Object.DestroyImmediate(texture);
                throw;
            }
        }

        private static byte[] FlipBlocks(byte[] data, int width, int height, int levels, int blockSize)
        {
            var flipped = new byte[data.Length - HeaderSize];
            int offset = 0;
            for (int level = 0; level < levels; level++)
            {
                int stride = Math.Max(1, width / 4) * blockSize;
                int rows = Math.Max(1, height / 4);
                if (flipped.Length - offset < rows * stride)
                    throw new InvalidDataException("Truncated DDS mip level.");

                // Reverse block rows and their selector bytes, keeping the original color endpoints.
                int lines = Math.Min(4, height);
                for (int row = 0; row < rows; row++)
                {
                    int source = HeaderSize + offset + (rows - row - 1) * stride;
                    int target = offset + row * stride;
                    Buffer.BlockCopy(data, source, flipped, target, stride);
                    for (int x = 0; x < stride; x += blockSize)
                    {
                        if (blockSize == 16)
                        {
                            // Four 12-bit alpha rows share six bytes in a DXT5 block.
                            long bits = AlphaBits(data, source + x);
                            long reversed = 0;
                            for (int y = 0; y < lines; y++)
                                reversed = (reversed << 12) | ((bits >> (12 * y)) & 4095);
                            for (int i = 0; i < 6; i++)
                                flipped[target + x + 2 + i] = (byte)(reversed >> (8 * i));
                        }
                        int colors = x + blockSize - 4;
                        for (int y = 0; y < lines; y++)
                            flipped[target + colors + y] = data[source + colors + lines - 1 - y];
                    }
                }
                offset += rows * stride;
                width = Math.Max(1, width / 2);
                height = Math.Max(1, height / 2);
            }
            return flipped;
        }

        private static long AlphaBits(byte[] data, int block) =>
            BitConverter.ToUInt32(data, block + 2) | ((long)BitConverter.ToUInt16(data, block + 6) << 32);

        private static void DecodeAlphaPalette(byte[] data, int block, byte[] alpha)
        {
            alpha[0] = data[block];
            alpha[1] = data[block + 1];
            int[] weights = alpha[0] > alpha[1] ? _eightAlphaWeights : _sixAlphaWeights;
            alpha[6] = 0;
            alpha[7] = 255;
            for (int i = 0; i < weights.Length; i++)
                alpha[i + 2] = (byte)(((2048 - weights[i]) * alpha[0] + weights[i] * alpha[1] + 1024) >> 11);
        }

        private static Color32[] Decode(byte[] data, int offset, int width, int height, int blockSize, bool keepAlpha)
        {
            var pixels = new Color32[checked(width * height)];
            var palette = new Color32[4];
            byte[] alpha = keepAlpha && blockSize == 16 ? new byte[8] : null;
            int position = offset + blockSize - 8;
            for (int top = 0; top < height; top += 4)
            {
                for (int left = 0; left < width; left += 4)
                {
                    ushort first = BitConverter.ToUInt16(data, position);
                    ushort second = BitConverter.ToUInt16(data, position + 2);
                    bool threeColors = blockSize == 8 && first <= second;
                    palette[0] = Expand(first);
                    palette[1] = Expand(second);
                    palette[2] = Interpolate(palette[0], palette[1], threeColors);
                    palette[3] = threeColors ? default : Interpolate(palette[1], palette[0], false);
                    long selectors = 0;
                    if (alpha != null)
                    {
                        DecodeAlphaPalette(data, position - 8, alpha);
                        selectors = AlphaBits(data, position - 8);
                    }
                    for (int y = 0; y < 4 && top + y < height; y++)
                    {
                        int indices = data[position + 4 + y];
                        int row = (height - 1 - top - y) * width + left;
                        for (int x = 0; x < 4 && left + x < width; x++)
                        {
                            pixels[row + x] = palette[(indices >> (2 * x)) & 3];
                            if (alpha != null) pixels[row + x].a = alpha[(selectors >> (y * 12 + x * 3)) & 7];
                        }
                    }
                    position += blockSize;
                }
            }
            return pixels;
        }

        private static Color32 Expand(ushort rgb565)
        {
            int r = rgb565 >> 11;
            int g = (rgb565 >> 5) & 63;
            int b = rgb565 & 31;
            return new Color32((byte)((r << 3) | (r >> 2)), (byte)((g << 2) | (g >> 4)),
                (byte)((b << 3) | (b >> 2)), 255);
        }

        private static Color32 Interpolate(Color32 first, Color32 second, bool midpoint)
        {
            // Match the desktop BC1 sampler's fixed-point palette, including six-bit green rounding.
            int green = midpoint ? (first.g + second.g + 1) / 2 : (703 * first.g + 321 * second.g + 512) / 1024;
            return new Color32(InterpolateFiveBit(first.r, second.r, midpoint), (byte)green,
                InterpolateFiveBit(first.b, second.b, midpoint), 255);
        }

        private static byte InterpolateFiveBit(byte first, byte second, bool midpoint)
        {
            int a = first >> 3;
            int b = second >> 3;
            return (byte)(midpoint ? (a + b) * 33 / 8 : (2 * a + b) * 22 / 8);
        }
    }
}
