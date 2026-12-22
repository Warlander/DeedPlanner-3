using System.Text;
using System.Xml;
using UnityEngine;
using Warlander.Deedplanner.Rendering.Assets;

namespace Warlander.Deedplanner.Domain.Entities.Walls
{
    public enum WallSupportSide
    {
        Ground, Tile, OppositeTile
    }

    public class Wall : LevelEntity
    {
        public WallData Data { get; private set; }
        public PlacementFinish Finish { get; private set; }
        public bool Reversed { get; private set; }
        public WallSupportSide SupportSide { get; private set; }
        public override Materials Materials => Data.Materials;
        
        public int SlopeDifference { get; private set; } = int.MinValue;

        private const float MinimumSelectionDepth = 0.75f;
        private const float ShearPerSlope = 0.1f / 4f;
        private static readonly Bounds _loadingBounds =
            new Bounds(new Vector3(-2, 1.5f, 0), new Vector3(4, 3, MinimumSelectionDepth));
        private static readonly int[] _faces =
        {
            0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6,
            0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5,
            0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7
        };

        private GameObject _model;
        private int _modelRequest;
        private bool _firstFloor;
        private MeshCollider _meshCollider;
        private Mesh boundsMesh;

        public void Initialize(Tile tile, WallData data, bool reversed, int slopeDifference,
            WallSupportSide supportSide = WallSupportSide.Ground, PlacementFinish finish = default)
        {
            Tile = tile;
            gameObject.layer = LayerMasks.WallLayer;

            if (!TryGetComponent(out _meshCollider))
            {
                _meshCollider = gameObject.AddComponent<MeshCollider>();
            }

            Data = data;
            Finish = finish;
            Reversed = reversed;
            SupportSide = supportSide;
            SetSelectionBounds(_loadingBounds, slopeDifference);
        }

        public int GetAbsoluteBaseHeight(int level, bool horizontal)
        {
            return new WallSpan(Tile, level, horizontal, SupportSide).AbsoluteHeight;
        }

        public void RefreshHeight(int level, bool horizontal)
        {
            var span = new WallSpan(Tile, level, horizontal, SupportSide, Data);
            transform.localPosition = span.Position;
            UpdateModel(span.Slope, span.Bottom);
        }

        public void UpdateModel(int slopeDifference, bool firstFloor)
        {
            if (SlopeDifference == slopeDifference && _firstFloor == firstFloor)
            {
                return;
            }

            if (!_model && SlopeDifference != int.MinValue && SlopeDifference != slopeDifference)
                SetSelectionBounds(_loadingBounds, slopeDifference);
            SlopeDifference = slopeDifference;
            _firstFloor = firstFloor;
            int request = ++_modelRequest;
            ModelHandle source = firstFloor ? Data.BottomModel : Data.NormalModel;
            source.CreateOrGetModel(WallSpan.ModelSlope(slopeDifference, Reversed),
                model => OnModelLoaded(model, request));
        }

        private void OnModelLoaded(GameObject newModel, int request)
        {
            if (!this || request != _modelRequest)
            {
                Release(newModel);
                return;
            }

            if (_model)
            {
                Release(_model);
            }

            _model = newModel;
            _model.transform.SetParent(transform, false);
            _model.transform.localPosition = WallSpan.ModelOffset(SlopeDifference, Reversed);
            if (Reversed)
            {
                _model.transform.localRotation = Quaternion.Euler(0, 180, 0);
            }
            
            SetSelectionBounds(GetModelBounds(), SlopeDifference);
            Data.Finish.Apply(_model, Finish, _firstFloor);
            OnModelLoadedCallback(_model);
        }

        private Bounds GetModelBounds()
        {
            float modelShear = WallSpan.ModelSlope(SlopeDifference, Reversed) * ShearPerSlope;
            float wallShear = SlopeDifference * ShearPerSlope;
            Matrix4x4 toWall = transform.worldToLocalMatrix;
            Bounds bounds = default;
            bool found = false;
            foreach (MeshFilter filter in _model.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (!mesh || mesh.vertexCount == 0) continue;

                // Apply the shader's local shear, then measure in the wall's unsheared frame.
                Matrix4x4 toLocal = toWall * filter.transform.localToWorldMatrix;
                Bounds part = mesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 point = Corner(part, i);
                    point.y += point.x * modelShear;
                    point = toLocal.MultiplyPoint3x4(point);
                    point.y -= point.x * wallShear;
                    if (found) bounds.Encapsulate(point);
                    else bounds = new Bounds(point, Vector3.zero);
                    found = true;
                }
            }

            Vector3 size = bounds.size;
            if (size.x <= 0 || size.y <= 0 || !float.IsFinite(size.sqrMagnitude) || !float.IsFinite(bounds.center.sqrMagnitude))
                return _loadingBounds;

            size.z = Mathf.Max(size.z, MinimumSelectionDepth);
            bounds.size = size * 1.01f;
            return bounds;
        }

        private void SetSelectionBounds(Bounds bounds, int slope)
        {
            var vertices = new Vector3[8];
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = Corner(bounds, i);
                vertices[i].y += vertices[i].x * slope * ShearPerSlope;
            }

            if (!boundsMesh)
                boundsMesh = new Mesh { vertices = vertices, triangles = _faces };
            else
                boundsMesh.vertices = vertices;
            boundsMesh.RecalculateBounds();
            _meshCollider.sharedMesh = boundsMesh;
        }

        private static Vector3 Corner(Bounds bounds, int index)
        {
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            return new Vector3((index & 1) == 0 ? min.x : max.x, (index & 2) == 0 ? min.y : max.y,
                (index & 4) == 0 ? min.z : max.z);
        }

        private static void Release(Object instance)
        {
            if (Application.isPlaying) Destroy(instance);
            else DestroyImmediate(instance);
        }

        private void OnDestroy()
        {
            if (boundsMesh)
            {
                Release(boundsMesh);
            }
        }

        public override void Serialize(XmlDocument document, XmlElement localRoot)
        {
            localRoot.SetAttribute("id", Data.ShortName);
            if (SupportSide != WallSupportSide.Ground)
            {
                localRoot.SetAttribute("supportSide", SupportSide.ToString());
            }
            if (Data.HouseWall || Reversed)
            {
                localRoot.SetAttribute("reversed", Reversed.ToString().ToLower());
            }
            PlacementFinishXml.Write(localRoot, Finish);
        }

        public override string ToString()
        {
            StringBuilder build = new StringBuilder();

            build.Append("X: ").Append(Tile.X).Append(" Y: ").Append(Tile.Y).AppendLine();
            build.Append(Data.Name);
            Finish.AppendDyes(build, Data.Finish);
            build.AppendLine().Append("Base: ").Append(SupportSide == WallSupportSide.Ground ? "Ground" : "Support deck");
            if (Debug.isDebugBuild)
            {
                build.AppendLine();
                build.Append("Reversed = ").Append(Reversed).AppendLine();
                build.Append("Slope = ").Append(SlopeDifference);
            }

            return build.ToString();
        }
    }
}
