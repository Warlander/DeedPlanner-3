using System.Text;
using System.Xml;
using UnityEngine;
using Warlander.Deedplanner.Rendering.Assets;
using Warlander.Deedplanner.Caves;
using Warlander.Deedplanner.Docks;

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

        private GameObject _model;
        private MeshCollider meshCollider;
        private Mesh boundsMesh;

        public void Initialize(Tile tile, WallData data, bool reversed, int slopeDifference,
            WallSupportSide supportSide = WallSupportSide.Ground, PlacementFinish finish = default)
        {
            Tile = tile;
            gameObject.layer = LayerMasks.WallLayer;

            if (!GetComponent<MeshCollider>())
            {
                meshCollider = gameObject.AddComponent<MeshCollider>();
            }

            Data = data;
            Finish = finish;
            Reversed = reversed;
            SupportSide = supportSide;
            boundsMesh = CreateBoundsMesh(slopeDifference);
            meshCollider.sharedMesh = boundsMesh;
        }

        public int GetAbsoluteBaseHeight(int level, bool horizontal)
        {
            int height = GetBaseHeight(level, horizontal);
            return level < 0 ? CaveLevel.GetAbsoluteHeight(height, level) : height + level * 30;
        }

        public void RefreshHeight(int level, bool horizontal)
        {
            int height = GetBaseHeight(level, horizontal);
            float worldHeight = GetAbsoluteBaseHeight(level, horizontal) * 0.1f;
            transform.localPosition = new Vector3(Tile.X * 4, worldHeight, Tile.Y * 4);
            Tile end = Tile.Map.GetRelativeTile(Tile, horizontal ? 1 : 0, horizontal ? 0 : 1);
            int endHeight = level < 0 ? end.CaveHeight : end.SurfaceHeight;
            int slope = GetSupportingDock(level, horizontal) != null ? 0 : height - endHeight;
            UpdateModel(slope, level == 0 || level == -1);
        }

        private int GetBaseHeight(int level, bool horizontal)
        {
            Dock dock = GetSupportingDock(level, horizontal);
            if (dock != null)
            {
                int offset = level < 0 ? CaveLevel.GetHeightOffset(dock.AnchorLevel) : dock.AnchorLevel * 30;
                return dock.Height - offset;
            }
            return level < 0 ? Tile.CaveHeight : Tile.SurfaceHeight;
        }

        private Dock GetSupportingDock(int level, bool horizontal)
        {
            if (SupportSide == WallSupportSide.Ground)
            {
                return null;
            }
            Tile supportTile = SupportSide == WallSupportSide.Tile
                ? Tile
                : Tile.Map.GetRelativeTile(Tile, horizontal ? 0 : -1, horizontal ? -1 : 0);
            return supportTile?.GetDock(level < 0 ? DockRealm.Cave : DockRealm.Surface);
        }

        public void UpdateModel(int slopeDifference, bool firstFloor)
        {
            if (SlopeDifference == slopeDifference)
            {
                return;
            }

            SlopeDifference = slopeDifference;

            if (firstFloor)
            {
                Data.BottomModel.CreateOrGetModel(slopeDifference, model => OnModelLoaded(Data.BottomModel, model, firstFloor));
            }
            else
            {
                Data.NormalModel.CreateOrGetModel(slopeDifference, model => OnModelLoaded(Data.NormalModel, model, firstFloor));
            }
        }

        private void OnModelLoaded(ModelHandle originalModel, GameObject newModel, bool firstFloor)
        {
            if (_model)
            {
                Destroy(_model);
            }

            _model = newModel;
            _model.transform.SetParent(transform, false);
            if (Reversed)
            {
                _model.transform.localRotation = Quaternion.Euler(0, 180, 0);
            }
            else
            {
                _model.transform.localPosition = new Vector3(-4f, _model.transform.localPosition.y, 0);
            }
            
            Bounds bounds = GetTotalModelBounds(originalModel.OriginalModel);
            const float wallDepthComfortableMargin = 0.75f;
            float comfortableWallDepth = Mathf.Max(bounds.size.z, wallDepthComfortableMargin);
            bounds.size = new Vector3(-bounds.size.x, bounds.size.y, comfortableWallDepth);

            Vector3[] vectors = CreateBoundsVerticesArray(bounds, SlopeDifference);

            boundsMesh.vertices = vectors;
            // turning collider off and on to force it to update
            meshCollider.enabled = false;
            // ReSharper disable once Unity.InefficientPropertyAccess
            meshCollider.enabled = true;
            
            Data.Finish.Apply(_model, Finish, firstFloor);
            OnModelLoadedCallback(_model);
        }

        private static Mesh CreateBoundsMesh(int slopeDifference)
        {
            // temporary bounds for new wall before it is initialized with final model
            Bounds bounds = new Bounds(new Vector3(-2, 1.5f, 0), new Vector3(4, 3, 0.75f));

            Mesh mesh = new Mesh();

            Vector3[] vectors = CreateBoundsVerticesArray(bounds, slopeDifference);
            int[] triangles = new int[36];

            // bottom
            triangles[0] = 0;
            triangles[1] = 1;
            triangles[2] = 2;
            triangles[3] = 2;
            triangles[4] = 3;
            triangles[5] = 0;

            // top
            triangles[6] = 4;
            triangles[7] = 5;
            triangles[8] = 6;
            triangles[9] = 6;
            triangles[10] = 7;
            triangles[11] = 4;

            // left
            triangles[12] = 0;
            triangles[13] = 1;
            triangles[14] = 4;
            triangles[15] = 1;
            triangles[16] = 5;
            triangles[17] = 4;

            // right
            triangles[18] = 2;
            triangles[19] = 3;
            triangles[20] = 6;
            triangles[21] = 3;
            triangles[22] = 7;
            triangles[23] = 6;

            //up
            triangles[24] = 4;
            triangles[25] = 3;
            triangles[26] = 0;
            triangles[27] = 4;
            triangles[28] = 7;
            triangles[29] = 3;

            //down
            triangles[30] = 1;
            triangles[31] = 2;
            triangles[32] = 5;
            triangles[33] = 2;
            triangles[34] = 6;
            triangles[35] = 5;

            mesh.vertices = vectors;
            mesh.triangles = triangles;

            return mesh;
        }

        private static Vector3[] CreateBoundsVerticesArray(Bounds bounds, int slopeDifference)
        {
            Vector3[] vectors = new Vector3[8];
            const float padding = 1.01f;
            vectors[0] = (bounds.center - new Vector3(bounds.extents.x + 4f, bounds.extents.y, -bounds.extents.z) * padding);
            vectors[1] = (bounds.center - new Vector3(bounds.extents.x + 4f, bounds.extents.y, bounds.extents.z) * padding);
            vectors[2] = (bounds.center - new Vector3(-bounds.extents.x + 4f, bounds.extents.y + slopeDifference * 0.1f, bounds.extents.z) * padding);
            vectors[3] = (bounds.center - new Vector3(-bounds.extents.x + 4f, bounds.extents.y + slopeDifference * 0.1f, -bounds.extents.z) * padding);
            vectors[4] = (bounds.center - new Vector3(bounds.extents.x + 4f, -bounds.extents.y, -bounds.extents.z) * padding);
            vectors[5] = (bounds.center - new Vector3(bounds.extents.x + 4f, -bounds.extents.y, bounds.extents.z) * padding);
            vectors[6] = (bounds.center - new Vector3(-bounds.extents.x + 4f, -bounds.extents.y + slopeDifference * 0.1f, bounds.extents.z) * padding);
            vectors[7] = (bounds.center - new Vector3(-bounds.extents.x + 4f, -bounds.extents.y + slopeDifference * 0.1f, -bounds.extents.z) * padding);

            return vectors;
        }

        private Bounds GetTotalModelBounds(GameObject model)
        {
            Bounds bounds = new Bounds();
            MeshFilter[] filters = model.GetComponentsInChildren<MeshFilter>();
            foreach (MeshFilter filter in filters)
            {
                Mesh mesh = filter.sharedMesh;
                bounds.Encapsulate(mesh.bounds);
            }
            return bounds;
        }

        private void OnDestroy()
        {
            if (boundsMesh)
            {
                Destroy(boundsMesh);
            }
        }

        public override void Serialize(XmlDocument document, XmlElement localRoot)
        {
            localRoot.SetAttribute("id", Data.ShortName);
            if (SupportSide != WallSupportSide.Ground)
            {
                localRoot.SetAttribute("supportSide", SupportSide.ToString());
            }
            if (Data.HouseWall) {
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
