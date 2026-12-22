using System;
using UnityEngine;

namespace Warlander.Deedplanner.Domain
{
    internal sealed class FinishLight
    {
        private readonly Vector3 _offset;
        private readonly float _range;
        public float Intensity { get; }

        public FinishLight(Vector3 offset, float range, float intensity)
        {
            if (range <= 0 || intensity <= 0)
                throw new FormatException("Light range and intensity must be positive.");
            _offset = offset;
            _range = range;
            Intensity = intensity;
        }

        public Light Attach(GameObject model, Color32 dye)
        {
            int peak = Math.Max(dye.r, Math.Max(dye.g, dye.b));
            if (peak == 0) return null;

            var source = new GameObject("Dyed light", typeof(Light));
            source.transform.SetParent(model.transform, false);
            source.transform.localPosition = _offset;
            Light light = source.GetComponent<Light>();
            light.type = LightType.Point;
            light.shadows = LightShadows.None;
            light.range = _range;
            light.intensity = Intensity;
            light.color = new Color32((byte)(dye.r * 128 / peak), (byte)(dye.g * 128 / peak),
                (byte)(dye.b * 128 / peak), 255);
            return light;
        }
    }
}
