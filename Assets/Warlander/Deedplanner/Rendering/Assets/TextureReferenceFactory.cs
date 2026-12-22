using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Xml;
using UnityEngine;
using Warlander.Deedplanner.Logging;

namespace Warlander.Deedplanner.Rendering.Assets
{
    public class TextureReferenceFactory : ITextureReferenceFactory
    {
        private readonly ITextureLoader _textureLoader;
        private readonly ITextureLoader _mipLoader;
        private readonly Dictionary<string, float> _alphaCutoffs = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _anisotropy = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, float> _heightScales = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _occlusionLocations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, TextureReference> _occlusionReferences = new Dictionary<string, TextureReference>();
        private readonly Dictionary<string, TextureReference> _maskReferences = new Dictionary<string, TextureReference>();
        private readonly Dictionary<string, Vector2> _specularRanges = new Dictionary<string, Vector2>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _normalLocations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, TextureReference> _normalReferences = new Dictionary<string, TextureReference>();
        private readonly Dictionary<string, TextureReference> _references = new Dictionary<string, TextureReference>();
        private readonly ICategoryLogger _logger;

        public TextureReferenceFactory(ITextureLoader textureLoader, ICategoryLogger logger, ITextureLoader mipLoader = null)
        {
            _textureLoader = textureLoader;
            _mipLoader = mipLoader ?? textureLoader;
            _logger = logger;
        }

        public void LoadTextureDefinitions(XmlDocument document)
        {
            const string modelOptions = "[@normal or @occlusion or @heightScale or @alphaCutoff or @anisotropy]";
            foreach (XmlElement element in document.SelectNodes("//tex" + modelOptions + " | //override" + modelOptions
                + " | //rock[@normal or @occlusion or @heightScale] | //roof[@normal or @occlusion or @heightScale]"))
            {
                string location = element.Name == "tex" ? element.GetAttribute("location")
                    : element.Name == "override" ? element.GetAttribute("texture") : element.GetAttribute("tex");
                if (element.HasAttribute("normal")) _normalLocations[location] = element.GetAttribute("normal");
                if (element.HasAttribute("occlusion")) _occlusionLocations[location] = element.GetAttribute("occlusion");
                if (element.HasAttribute("anisotropy"))
                {
                    int level = int.Parse(element.GetAttribute("anisotropy"), CultureInfo.InvariantCulture);
                    if (level < 0 || level > 16)
                        throw new FormatException("anisotropy must be between 0 and 16.");
                    _anisotropy[location] = level;
                }
                if (element.HasAttribute("alphaCutoff"))
                {
                    float cutoff = float.Parse(element.GetAttribute("alphaCutoff"), CultureInfo.InvariantCulture);
                    if (!(cutoff >= 0 && cutoff <= 1))
                        throw new FormatException("alphaCutoff must be between 0 and 1.");
                    _alphaCutoffs[location] = cutoff;
                }
                if (element.HasAttribute("heightScale"))
                {
                    float heightScale = float.Parse(element.GetAttribute("heightScale"), CultureInfo.InvariantCulture);
                    if (float.IsNaN(heightScale) || float.IsInfinity(heightScale) || heightScale < 0
                        || (heightScale > 0 && (!_occlusionLocations.TryGetValue(location, out string heightLocation) || string.IsNullOrEmpty(heightLocation))))
                        throw new FormatException("heightScale requires a non-negative finite value and an occlusion texture containing red-channel height.");
                    _heightScales[location] = heightScale;
                }
                Vector2 previousRange = _specularRanges.TryGetValue(location, out Vector2 existingRange) ? existingRange : new Vector2(0, 1);
                float min = element.HasAttribute("specularMin") ? float.Parse(element.GetAttribute("specularMin"), CultureInfo.InvariantCulture) : previousRange.x;
                float max = element.HasAttribute("specularMax") ? float.Parse(element.GetAttribute("specularMax"), CultureInfo.InvariantCulture) : previousRange.y;
                _specularRanges[location] = new Vector2(min, max);
            }
        }

        public TextureReference GetTextureReference(string location)
        {
            location = location.Replace(Application.streamingAssetsPath + "/", "");

            if (string.IsNullOrEmpty(Path.GetExtension(location)))
            {
                _logger.Message("Attempting to load invalid texture from " + location);
                return null;
            }
            
            if (_references.ContainsKey(location))
            {
                return _references[location];
            }

            TextureReference normalReference = null;
            _normalLocations.TryGetValue(location, out string normalLocation);
            if (normalLocation != null && !_normalReferences.TryGetValue(normalLocation, out normalReference))
            {
                normalReference = new TextureReference(_textureLoader, normalLocation, normalMap: true);
                _normalReferences.Add(normalLocation, normalReference);
            }
            TextureReference occlusionReference = null;
            if (_occlusionLocations.TryGetValue(location, out string occlusionLocation)
                && !_occlusionReferences.TryGetValue(occlusionLocation, out occlusionReference))
            {
                occlusionReference = new TextureReference(_textureLoader, occlusionLocation, linearData: true);
                _occlusionReferences.Add(occlusionLocation, occlusionReference);
            }
            Vector2? specularRange = _specularRanges.TryGetValue(location, out Vector2 range) ? range : (Vector2?)null;
            float heightScale = _heightScales.TryGetValue(location, out float scale) ? scale : 0;
            bool cutout = _alphaCutoffs.TryGetValue(location, out float cutoff);
            int? anisotropy = _anisotropy.TryGetValue(location, out int level) ? level : (int?)null;
            TextureReference reference = new TextureReference(cutout ? _mipLoader : _textureLoader, location,
                normalReference: normalReference, specularRange: specularRange, occlusionReference: occlusionReference,
                heightScale: heightScale, alphaCutoff: cutout ? cutoff : 0.5f, anisotropy: anisotropy);
            _references[location] = reference;
            return reference;
        }

        public TextureReference GetTextureReference(XmlElement element)
        {
            string location = element.GetAttribute("location");
            return GetTextureReference(location);
        }

        public TextureReference GetMaskReference(string location)
        {
            if (string.IsNullOrEmpty(location)) return null;
            location = location.Replace(Application.streamingAssetsPath + "/", "");
            if (!_maskReferences.TryGetValue(location, out TextureReference reference))
            {
                reference = new TextureReference(_mipLoader, location, linearData: true);
                _maskReferences.Add(location, reference);
            }
            return reference;
        }
    }
}
