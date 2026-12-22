using System;
using System.Globalization;
using System.Xml;
using UnityEngine;

namespace Warlander.Deedplanner.Domain.Entities.Decorations
{
    public class Decoration : FreeformLevelEntity
    {
        private Vector2 position;
        private GameObject model;
        private Renderer[] _renderers;

        public DecorationData Data { get; private set; }
        public PlacementFinish Finish { get; private set; }
        internal Light DyeLight { get; private set; }
        public override Materials Materials => null;
        public float Rotation { get; private set; }

        public Bounds WorldBounds
        {
            get
            {
                if (!model) return new Bounds(transform.position, Vector3.zero);

                _renderers ??= model.GetComponentsInChildren<Renderer>(true);
                Bounds bounds = default;
                bool hasBounds = false;
                foreach (Renderer renderer in _renderers)
                {
                    if (!renderer || !renderer.enabled || renderer.forceRenderingOff ||
                        !renderer.gameObject.activeInHierarchy) continue;

                    if (hasBounds) bounds.Encapsulate(renderer.bounds);
                    else bounds = renderer.bounds;
                    hasBounds = true;
                }
                return hasBounds ? bounds : new Bounds(transform.position, Vector3.zero);
            }
        }
        
        public override Vector2 Position => position;
        public override bool AlignToSlope => !Data.Floating && !Data.CenterOnly && !Data.CornerOnly && !Data.Tree && !Data.Bush;

        public void Initialize(Tile newTile, DecorationData data, Vector2 newPosition, float newRotation,
            PlacementFinish finish = default)
        {
            Tile = newTile;
            
            gameObject.layer = LayerMasks.DecorationLayer;

            Data = data;
            Finish = finish;
            position = newPosition;
            Rotation = newRotation;
            
            Data.Model.CreateOrGetModel(OnModelCreated);
        }

        private void OnModelCreated(GameObject newModel)
        {
            if (!this)
            {
                if (Application.isPlaying) Destroy(newModel);
                else DestroyImmediate(newModel);
                return;
            }

            if (model)
            {
                Destroy(model);
            }
            
            model = newModel;
            model.transform.SetParent(transform, false);
            model.transform.rotation = Quaternion.Euler(0, Rotation * Mathf.Rad2Deg, 0);

            _renderers = null;

            DyeLight = Data.Finish.Apply(model, Finish);
            OnModelLoadedCallback(model);
        }

        public override void Serialize(XmlDocument document, XmlElement localRoot)
        {
            localRoot.SetAttribute("id", Data.ShortName);
            localRoot.SetAttribute("rotation", Convert.ToString(Rotation, CultureInfo.InvariantCulture));
            PlacementFinishXml.Write(localRoot, Finish);
        }
    }
}
