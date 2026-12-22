using Warlander.Deedplanner.Rendering;
using Warlander.Deedplanner.Editing;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using Warlander.Deedplanner.Domain;
using Warlander.Deedplanner.Bridges;
using Warlander.Deedplanner.Docks;
using Warlander.Deedplanner.Platform.Debugging;
using Warlander.Deedplanner.Rendering.Projectors;
using Warlander.Deedplanner.Screenshots;
using Warlander.Deedplanner.Rendering.Water;
using Warlander.Deedplanner.Rendering.Assets;
using Warlander.Deedplanner.Ui;
using Warlander.Deedplanner.Ui.Home;
using Warlander.Deedplanner.Ui.Finishes;
using Warlander.Deedplanner.Ui.Widgets;
using Warlander.Deedplanner.Bridges.Widgets;
using Warlander.Deedplanner.Cameras;
using Warlander.Deedplanner.Persistence.Compression;
using Warlander.Deedplanner.Rendering.Outline;
using Warlander.Deedplanner.Persistence;
using Warlander.Deedplanner.Settings;
using Warlander.Deedplanner.Domain.Entities.Grounds;
using Warlander.Deedplanner.Caves;

namespace Warlander.Deedplanner.Composition
{
    public class MainSceneLifetimeScope : DPSceneLifetimeScope
    {
        [SerializeField] private CameraCoordinator _cameraCoordinator;
        [SerializeField] private BridgeTabSwapper _bridgeTabSwapper;

        protected override void Configure(IContainerBuilder builder)
        {
            // TODO: Refactor this. Injecting dependencies into GO's isn't recommended, injection patterns around GO's should be done VContainer way instead of Zenject way - inject GO's into C# classes only, never other way around.
            builder.RegisterBuildCallback(container =>
            {
                foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                {
                    foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        container.Inject(mb);
                    }
                }
            });
            
            base.Configure(builder);

            builder.RegisterComponentInHierarchy<EditorAreaLayouterView>().As<IEditorAreaLayouterView>();
            builder.RegisterEntryPoint<EditorAreaLayouterPresenter>();

            builder.RegisterComponentInHierarchy<TabTransitionView>().As<ITabTransitionView>();
            builder.RegisterEntryPoint<TabTransitionPresenter>();

            builder.RegisterComponentInHierarchy<TabSelectionView>().As<ITabSelectionView>();
            builder.RegisterEntryPoint<TabSelectionPresenter>();

            builder.RegisterComponentInHierarchy<BridgeCreationView>().As<IBridgeCreationView>();
            builder.RegisterEntryPoint<BridgeCreationPresenter>();

            builder.RegisterComponentInHierarchy<BridgeEditingView>().As<IBridgeEditingView>();
            builder.RegisterEntryPoint<BridgeEditingPresenter>();

            builder.RegisterComponentInHierarchy<BridgeSegmentContainer>().As<IBridgeSegmentBarView>();
            builder.RegisterEntryPoint<BridgeSegmentBarPresenter>();

            builder.RegisterComponentInHierarchy<GroundUpdaterView>().As<IGroundUpdaterView>();
            builder.RegisterComponentInHierarchy<CaveUpdaterView>().As<ICaveUpdaterView>();
            builder.RegisterComponentInHierarchy<RoofUpdaterView>().As<IRoofUpdaterView>();
            builder.RegisterComponentInHierarchy<FloorUpdaterView>().As<IFloorUpdaterView>();
            builder.RegisterComponentInHierarchy<WallUpdaterView>().As<IWallUpdaterView>();
            builder.RegisterComponentInHierarchy<MenuUpdaterView>().As<IMenuUpdaterView>();
            builder.RegisterComponentInHierarchy<HomeScreenView>().As<IHomeScreenView>();
            builder.Register<HomeScreenCardCatalog>(Lifetime.Singleton);
            builder.RegisterEntryPoint<HomeScreenPresenter>().AsSelf();
            builder.Register<IHomeScreenPresenter>(container => container.Resolve<HomeScreenPresenter>(), Lifetime.Singleton);
            builder.RegisterComponentInHierarchy<DecorationUpdaterView>().As<IDecorationUpdaterView>();
            builder.RegisterComponentInHierarchy<ToolsUpdaterView>().As<IToolsUpdaterView>();
            builder.RegisterComponentInHierarchy<HeightUpdaterView>().As<IHeightUpdaterView>();
            builder.RegisterComponentInHierarchy<MirrorUpdaterView>().As<IMirrorUpdaterView>();

            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                foreach (WindowOpenerButtonView view in root.GetComponentsInChildren<WindowOpenerButtonView>(true))
                    builder.RegisterInstance(view).As<IWindowOpenerButtonView>();
                foreach (MonoBehaviour view in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (view is IEntryTooltipView tooltipView)
                    {
                        builder.RegisterEntryPoint<EntryTooltipPresenter>(Lifetime.Scoped).WithParameter<IEntryTooltipView>(tooltipView);
                    }
                }
            }
            builder.RegisterEntryPoint<WindowOpenerPresenter>();

            builder.Register<LayoutContext>(Lifetime.Singleton);
            builder.Register<UiLog>(Lifetime.Singleton);
            builder.Register<InterfaceVisibility>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<PreviewAtlasCatalog>(Lifetime.Singleton).AsSelf().AsImplementedInterfaces();
            builder.RegisterEntryPoint<TabContext>().AsSelf();
            builder.RegisterEntryPoint<GroundLevelLock>().AsSelf();
            builder.RegisterInstance(_cameraCoordinator);
            builder.Register<OutlineCoordinator>(Lifetime.Singleton).As<IOutlineCoordinator>();
            builder.RegisterEntryPoint<OutlineFeatureBridge>();
            builder.RegisterEntryPoint<PostProcessingQualityApplier>();

            builder.Register<FppCameraController>(Lifetime.Transient).As<ICameraController>();
            builder.Register<IsoCameraController>(Lifetime.Transient).As<ICameraController>();
            builder.Register<TopCameraController>(Lifetime.Transient).As<ICameraController>();

            builder.RegisterEntryPoint<WaterFacade>();

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            builder.RegisterEntryPoint<FileDragManager>();
#endif

            if (Debug.isDebugBuild)
            {
                builder.RegisterEntryPoint<DebugApplier>();
                builder.RegisterInstance(DebugProperties.Current);
            }

            builder.Register<MapRenderSettings>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();

            builder.Register<GroundTextureArray>(Lifetime.Singleton);
            builder.Register<CaveTextureArray>(Lifetime.Singleton);
            builder.Register<CaveRenderOptions>(Lifetime.Singleton).AsSelf().As<ICaveRenderOptions>();
            builder.Register<MapHandler>(Lifetime.Singleton);
            builder.RegisterEntryPoint<SymmetrySession>().AsSelf();
            builder.Register<MapEditFacade>(Lifetime.Singleton).As<IMapEditFacade>();
            builder.RegisterEntryPoint<SymmetryShortcuts>();
            builder.RegisterEntryPoint<UndoRedoInputHandler>();
            builder.RegisterEntryPoint<QuickSaveInputHandler>();
            builder.Register<ScreenshotRenderer>(Lifetime.Singleton).As<IScreenshotRenderer>();
            builder.Register<CurrentViewScreenshotCapture>(Lifetime.Singleton);
            builder.Register<BackbufferScreenshotCapture>(Lifetime.Singleton);
            builder.Register<DeedThumbnailCapture>(Lifetime.Singleton);
            builder.Register<IByteCompressor, GzipByteCompressor>(Lifetime.Singleton);
            builder.Register<ISaveNameSanitizer, SaveNameSanitizer>(Lifetime.Singleton);
            builder.Register<PastebinSaveBackend>(Lifetime.Singleton).As<ISaveBackend>();
#if !DISABLESTEAMWORKS
            builder.Register<SteamCloudSaveBackend>(Lifetime.Singleton).As<ISaveBackend>();
#endif
#if UNITY_WEBGL && !UNITY_EDITOR
            builder.Register<WebFileSaveBackend>(Lifetime.Singleton).As<ISaveBackend>();
            builder.Register<LocalStorageSaveBackend>(Lifetime.Singleton).As<ISaveBackend>();
#else
            builder.Register<IMapSavePicker, MapSavePicker>(Lifetime.Singleton);
            builder.Register<FileSaveBackend>(Lifetime.Singleton).As<ISaveBackend>();
#endif
            builder.Register<SaveCoordinator>(Lifetime.Singleton);
            builder.Register<ISaveCoordinator>(container => container.Resolve<SaveCoordinator>(), Lifetime.Singleton);
            builder.RegisterEntryPoint<AutoSaveScheduler>().AsSelf();
            builder.Register<IAutoSaveScheduler>(container => container.Resolve<AutoSaveScheduler>(), Lifetime.Singleton);
            builder.Register<ScreenshotSaver>(Lifetime.Singleton);
            builder.Register<ScreenshotFacade>(Lifetime.Singleton).As<IScreenshotFacade>();
            builder.RegisterEntryPoint<ScreenshotInputListener>();
            builder.RegisterEntryPoint<UpdaterCoordinator>();
            builder.Register<MapProjectorFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<RecentMapsStore>(Lifetime.Singleton);
            builder.RegisterEntryPoint<StartupMapSelection>();

            builder.Register<OverlayMeshLoader>(Lifetime.Singleton);
            builder.Register<HeightmapHandleMeshLoader>(Lifetime.Singleton);

            builder.Register<CaveDataResolver>(Lifetime.Singleton).As<ICaveDataResolver>();
            builder.Register<CaveHitResolver>(Lifetime.Singleton).As<ICaveHitResolver>();
            builder.Register<IGroundDataResolver>(container => new GroundDataResolver(
                container.Resolve<IDataCatalog>(), container.Resolve<MapHandler>().Logger), Lifetime.Singleton);
            builder.Register<TileFactory>(Lifetime.Singleton);
            builder.Register<BridgeFactory>(Lifetime.Singleton);
            builder.Register<DockFactory>(Lifetime.Singleton);

            builder.Register<BorderUpdater>(Lifetime.Singleton).As<IUpdater>();
            builder.Register<LabelUpdater>(Lifetime.Singleton).As<IUpdater>();
            builder.Register<MirrorUpdater>(Lifetime.Singleton).As<IUpdater>().AsSelf();
            builder.Register<BridgesUpdater>(Lifetime.Singleton).As<IUpdater>().AsSelf();
            builder.Register<GroundUpdater>(Lifetime.Singleton).As<IUpdater>();
            builder.Register<CaveUpdater>(Lifetime.Singleton).As<IUpdater>();
            builder.Register<RoofUpdater>(Lifetime.Singleton).As<IUpdater>();
            builder.Register<FloorUpdater>(Lifetime.Singleton).As<IUpdater>();
            builder.Register<RecentDyes>(Lifetime.Singleton);
            builder.Register<PlacementPreview>(Lifetime.Singleton);
            builder.Register<WallUpdater>(Lifetime.Singleton).As<IUpdater>();
            builder.Register<MenuUpdater>(Lifetime.Singleton).As<IUpdater>();
            builder.Register<DecorationUpdater>(Lifetime.Singleton).As<IUpdater>();
            builder.Register<ToolsUpdater>(Lifetime.Singleton).As<IUpdater>();
            builder.Register<HeightUpdater>(Lifetime.Singleton).As<IUpdater>();

            builder.RegisterInstance(_bridgeTabSwapper);
        }
    }
}
