using System;
using System.Collections.Generic;
using Godot;
using LetTheDeadManTalk.Core;
using LetTheDeadManTalk.Inventory;
using LetTheDeadManTalk.Passives;
using LetTheDeadManTalk.UI;

namespace LetTheDeadManTalk.Hideout;

public partial class HideoutController : Node3D
{
    private enum HideoutFlowState
    {
        WelcomeMenu,
        TransitionToHideout,
        Active,
        ExpeditionTable,
        ReturningToCampfire
    }

    private const ulong HideoutEnvSeed = 42077;
    private const string ArenaScenePath = "res://scenes/MainArena.tscn";

    // Set to true when returning to Hideout from a map run to skip the Welcome Menu.
    public static bool SkipWelcomeMenuOnNextLoad { get; set; }

    // Preserves the hero's last standing location in Hideout across map runs.
    public static Vector3? SavedHeroPosition { get; set; }
    public static Vector3? SavedHeroFaceTarget { get; set; }
    public static float? SavedHeroYaw { get; set; }

    [Export]
    public NodePath NavigationRegionPath { get; set; } = new("../NavigationRegion3D");

    [Export]
    public NodePath HeroPath { get; set; } = new("../HideoutHero");

    [Export]
    public NodePath CameraRigPath { get; set; } = new("../IsoCameraRig");

    [Export]
    public NodePath FoliageScatterPath { get; set; } = new("../FoliageScatter");

    [Export]
    public NodePath LightingControllerPath { get; set; } = new("../LightingController");

    [Export]
    public NodePath WelcomeUiPath { get; set; } = new("../HideoutWelcomeUi");

    [Export]
    public NodePath HideoutHudPath { get; set; } = new("../HideoutHud");

    [Export]
    public NodePath ExpeditionUiPath { get; set; } = new("../ExpeditionBoardUi");

    [Export]
    public NodePath InventoryUiPath { get; set; } = new("../InventoryWindowUi");

    [Export]
    public NodePath ForgeUiPath { get; set; } = new("../ForgeWindowUi");

    [Export]
    public NodePath PassiveTreeUiPath { get; set; } = new("../PassiveTreeWindowUi");

    private HideoutHero _hero = null!;
    private IsoCameraRig _cameraRig = null!;
    private HideoutWelcomeUi _welcomeUi = null!;
    private HideoutHud _hideoutHud = null!;
    private ExpeditionBoardUi _expeditionUi = null!;
    private InventoryWindowUi? _inventoryUi;
    private ForgeWindowUi? _forgeUi;
    private PassiveTreeWindowUi? _passiveTreeUi;

    private readonly List<HideoutStation> _stations = new();
    private ExpeditionHexBoard? _hexBoard;
    private HideoutFlowState _flowState = HideoutFlowState.WelcomeMenu;
    private HideoutStation? _hoveredWorldStation;
    private HideoutStation? _hoveredUiStation;
    private HideoutStation? _selectedStation;
    private bool _hoveredDifficultyHex;
    private bool _hoveredLevelHex;
    private bool _hoveredRegionHex;
    private bool _hoveredStartHex;
    private ExpeditionArrowHex? _hoveredArrowHex;
    private bool _isLaunchingExpedition;

    private bool _heroStandUpFinished;

    public override void _Ready()
    {
        GD.Seed(HideoutEnvSeed);

        ArenaNavigationBaker? navBaker = GetNodeOrNull<ArenaNavigationBaker>(NavigationRegionPath);
        _hero = GetNode<HideoutHero>(HeroPath);
        _cameraRig = GetNode<IsoCameraRig>(CameraRigPath);
        _welcomeUi = GetNode<HideoutWelcomeUi>(WelcomeUiPath);
        _hideoutHud = GetNode<HideoutHud>(HideoutHudPath);
        _expeditionUi = GetNode<ExpeditionBoardUi>(ExpeditionUiPath);
        InventoryWindowUi? sceneInventory = GetNodeOrNull<InventoryWindowUi>(InventoryUiPath);
        if (sceneInventory != null) sceneInventory.QueueFree();
        PassiveTreeWindowUi? scenePassive = GetNodeOrNull<PassiveTreeWindowUi>(PassiveTreeUiPath);
        if (scenePassive != null) scenePassive.QueueFree();

        _inventoryUi = PersistentUiRegistry.GetInventory(GetTree());
        _passiveTreeUi = PersistentUiRegistry.GetPassiveTree(GetTree());
        PersistentUiRegistry.GetProgressionBanner(GetTree());
        _forgeUi = GetNodeOrNull<ForgeWindowUi>(ForgeUiPath);

        if (navBaker == null)
        {
            GD.PushError("HideoutController: NavigationRegion3D not found.");
            return;
        }

        LightingController? lighting = GetNodeOrNull<LightingController>(LightingControllerPath);
        if (lighting != null)
        {
            // Hideout is always a fixed moonlit night around the campfire.
            lighting.PresetOverride = "night";
            lighting.ApplyRandomPreset(_hero);
        }

        BiomeDefinition forestBiome = BiomeDataLoader.Get().FindById("forest") ?? new BiomeDefinition();
        IReadOnlyList<HideoutStationSpec> specs = HideoutLayout.CreateStationSpecs();
        List<RiverCrossing> rivers = HideoutLayout.CreateBackgroundRivers(forestBiome.River);

        var visualsRoot = new Node3D { Name = "HideoutVisuals" };
        AddChild(visualsRoot);

        var envBuilder = new HideoutEnvironmentBuilder(forestBiome);
        envBuilder.Build(navBaker, visualsRoot, specs, rivers);

        HideoutCampfire campfire = HideoutCampfire.Create(navBaker, HideoutLayout.CampfirePosition);
        visualsRoot.AddChild(campfire);

        _stations.Clear();
        _stations.AddRange(HideoutStationBuilder.BuildStationsAndCampProps(navBaker, visualsRoot, envBuilder.ObstacleZones, out _hexBoard));

        var stationPads = new List<(Vector3 Position, float ClearRadius)>(specs.Count);
        for (int i = 0; i < specs.Count; i++)
        {
            stationPads.Add((specs[i].Position, specs[i].PadRadius + 0.35f));
        }

        FoliageScatter? foliage = GetNodeOrNull<FoliageScatter>(FoliageScatterPath);
        foliage?.ScatterForHideout(
            HideoutLayout.CampfirePosition,
            HideoutLayout.HubClearRadius,
            stationPads,
            envBuilder.ObstacleZones,
            forestBiome.Foliage,
            rivers);

        navBaker.BakeNow();
        // Restore non-deterministic global RNG after deterministic Hideout environment generation.
        GD.Randomize();

        _cameraRig.SetOccluderMaterials(envBuilder.OccluderMaterials);

        bool skipWelcome = SkipWelcomeMenuOnNextLoad;
        SkipWelcomeMenuOnNextLoad = false;

        WireEvents();

        if (skipWelcome)
        {
            _flowState = HideoutFlowState.Active;
            if (SavedHeroPosition.HasValue)
            {
                if (SavedHeroFaceTarget.HasValue)
                {
                    _hero.PlaceStanding(SavedHeroPosition.Value, SavedHeroFaceTarget.Value);
                }
                else if (SavedHeroYaw.HasValue)
                {
                    _hero.PlaceStanding(SavedHeroPosition.Value, SavedHeroYaw.Value);
                }
                else
                {
                    _hero.PlaceStanding(SavedHeroPosition.Value, HideoutLayout.CampfirePosition);
                }
            }
            else
            {
                _hero.PlaceStanding(HideoutLayout.HeroSitPosition, HideoutLayout.CampfirePosition);
            }
            _cameraRig.GlobalPosition = _hero.GlobalPosition;
            _cameraRig.ResetPhysicsInterpolation();
            _welcomeUi.HideImmediate();
            SetStationsInteractive(true);
            _hideoutHud.ShowImmediate();
        }
        else
        {
            _flowState = HideoutFlowState.WelcomeMenu;
            _hero.PlaceSeatedAtCampfire(HideoutLayout.HeroSitPosition, HideoutLayout.CampfirePosition);
            _cameraRig.GlobalPosition = _hero.GlobalPosition;
            _cameraRig.ResetPhysicsInterpolation();
            _cameraRig.SetCinematicView(
                HideoutLayout.WelcomeCameraPosition,
                HideoutLayout.WelcomeCameraLookTarget,
                HideoutLayout.WelcomeCameraFov);
            _hideoutHud.SetHideoutVisible(false);
        }
    }

    private void WireEvents()
    {
        _hero.StoodUp += OnHeroStoodUp;
        _hero.Seated += OnHeroSeated;

        _welcomeUi.PlayPressed += OnPlayPressed;

        _hideoutHud.Initialize(_stations, _cameraRig.Camera);
        _hideoutHud.StationBadgeClicked += OnStationClicked;
        _hideoutHud.StationBadgeHovered += OnUiStationHovered;
        _hideoutHud.ReturnToCampfireRequested += OnReturnToCampfireRequested;
        _hideoutHud.InventoryRequested += ToggleInventoryWindow;
        _hideoutHud.PassiveTreeRequested += TogglePassiveTreeWindow;

        _expeditionUi.BackRequested += ExitExpeditionTable;
        if (_hexBoard != null)
        {
            _hexBoard.BiomeChanged += _ => SyncStartHexAvailability();
        }
    }

    private bool HasModalWindowOpen => (_inventoryUi?.IsOpen ?? false) || (_forgeUi?.IsOpen ?? false) || (_passiveTreeUi?.IsOpen ?? false);

    private void CloseModalWindows()
    {
        _inventoryUi?.Close();
        _forgeUi?.Close();
        _passiveTreeUi?.Close();
    }

    private void ToggleInventoryWindow()
    {
        if (_flowState != HideoutFlowState.Active) return;
        _forgeUi?.Close();
        _passiveTreeUi?.Close();
        _hideoutHud.CloseStationPanel();
        _inventoryUi?.Toggle();
    }

    private void TogglePassiveTreeWindow()
    {
        if (_flowState != HideoutFlowState.Active) return;
        if (!PassiveTreeService.IsTreeUnlocked(PlayerProfileService.Profile)) return;
        _forgeUi?.Close();
        _inventoryUi?.Close();
        _hideoutHud.CloseStationPanel();
        _passiveTreeUi?.Toggle();
    }

    private void OnPlayPressed()
    {
        if (_flowState != HideoutFlowState.WelcomeMenu)
        {
            return;
        }

        _flowState = HideoutFlowState.TransitionToHideout;
        _heroStandUpFinished = false;
        _welcomeUi.FadeOut();
        _hero.StandUp();
        _cameraRig.TransitionToDefaultIsometric(1.45f);
    }

    private void OnHeroStoodUp()
    {
        _heroStandUpFinished = true;
        TryFinishTransitionToHideout();
    }

    private void OnReturnToCampfireRequested()
    {
        if (_flowState != HideoutFlowState.Active)
        {
            return;
        }

        _flowState = HideoutFlowState.ReturningToCampfire;
        _selectedStation = null;
        _hoveredWorldStation = null;
        _hoveredUiStation = null;
        Input.SetDefaultCursorShape(Input.CursorShape.Arrow);

        SetStationsInteractive(false);
        CloseModalWindows();
        _hideoutHud.CloseStationPanel();
        _hideoutHud.SetHideoutVisible(false);
        _hero.ReturnToCampfireAndSit(HideoutLayout.HeroSitPosition, HideoutLayout.CampfirePosition);
    }

    private void OnHeroSeated()
    {
        if (_flowState != HideoutFlowState.ReturningToCampfire)
        {
            return;
        }

        _cameraRig.TransitionToCinematicView(
            HideoutLayout.WelcomeCameraPosition,
            HideoutLayout.WelcomeCameraLookTarget,
            HideoutLayout.WelcomeCameraFov,
            duration: 1.15f);
        _flowState = HideoutFlowState.WelcomeMenu;
        _welcomeUi.FadeIn();
    }

    private void OnStationClicked(HideoutStation station)
    {
        if (_flowState != HideoutFlowState.Active)
        {
            return;
        }

        _selectedStation = station;
        _hero.RunToStation(station);

        if (station.Spec.Type == HideoutStationType.Expedition)
        {
            CloseModalWindows();
            EnterExpeditionTable();
            return;
        }

        if (station.Spec.Type == HideoutStationType.Forge && _forgeUi != null)
        {
            _inventoryUi?.Close();
            _passiveTreeUi?.Close();
            _hideoutHud.CloseStationPanel();
            _forgeUi.Open();
            RefreshStationHighlights();
            return;
        }

        _hideoutHud.ShowStationPanel(station);
        RefreshStationHighlights();
    }

    private void EnterExpeditionTable()
    {
        _flowState = HideoutFlowState.ExpeditionTable;
        _hoveredWorldStation = null;
        _hoveredUiStation = null;
        Input.SetDefaultCursorShape(Input.CursorShape.Arrow);

        SetStationsInteractive(false);
        _hideoutHud.CloseStationPanel();
        _hideoutHud.SetHideoutVisible(false);

        _cameraRig.TransitionToCinematicView(
            HideoutLayout.ExpeditionCameraPosition,
            HideoutLayout.ExpeditionCameraLookTarget,
            HideoutLayout.ExpeditionCameraFov,
            duration: 0.90f,
            swayAmplitude: 0.0f);

        _hexBoard?.LevelHex?.ConfigureForBiome(
            _hexBoard.SelectedBiomeMinLevel,
            _hexBoard.SelectedBiomeMaxLevel,
            resetToHighestUnlocked: true);
        SyncStartHexAvailability();
        RefreshExpeditionHighlights();
        _expeditionUi.SetBoardVisible(true);
    }

    private void ExitExpeditionTable()
    {
        if (_flowState != HideoutFlowState.ExpeditionTable)
        {
            return;
        }

        _flowState = HideoutFlowState.Active;
        _selectedStation = null;
        _hoveredDifficultyHex = false;
        _hoveredLevelHex = false;
        _hoveredRegionHex = false;
        _hoveredStartHex = false;
        _hoveredArrowHex = null;
        RefreshExpeditionHighlights();
        Input.SetDefaultCursorShape(Input.CursorShape.Arrow);

        _expeditionUi.SetBoardVisible(false);
        _cameraRig.TransitionToDefaultIsometric(duration: 0.90f);
        SetStationsInteractive(true);
        _hideoutHud.SetHideoutVisible(true);
    }

    private void OnUiStationHovered(HideoutStation? station)
    {
        _hoveredUiStation = station;
        RefreshStationHighlights();
    }

    private void OnStartExpeditionRequested()
    {
        if (_isLaunchingExpedition || (_hexBoard?.LevelHex != null && !_hexBoard.LevelHex.IsUnlocked))
        {
            return;
        }

        _isLaunchingExpedition = true;
        int level = _hexBoard?.LevelHex?.CurrentLevel ?? 1;
        ExpeditionDifficultyTier? tier = _hexBoard?.DifficultyHex?.CurrentTier;
        var launchData = new ExpeditionLaunchData(
            MapLevel: level,
            DifficultyName: tier?.DisplayName ?? "EASY",
            Difficulty: tier?.Difficulty ?? 1.0f,
            RewardMultiplier: tier?.RewardMultiplier ?? 1.0f,
            BiomeId: _hexBoard?.SelectedBiomeId ?? string.Empty);

        if (_selectedStation != null && _hero.State == HideoutHero.HeroState.RunningToTarget)
        {
            SavedHeroPosition = _selectedStation.Spec.StandPoint;
            SavedHeroFaceTarget = _selectedStation.Spec.Position;
            SavedHeroYaw = null;
        }
        else
        {
            SavedHeroPosition = _hero.GlobalPosition;
            SavedHeroFaceTarget = _selectedStation?.Spec.Position;
            SavedHeroYaw = _hero.Rotation.Y;
        }

        CloseModalWindows();
        ExpeditionLaunchConfig.SetPending(launchData);
        Input.SetDefaultCursorShape(Input.CursorShape.Arrow);

        SceneTransitionFader.TransitionToScene(
            GetTree(),
            ArenaScenePath,
            delayBeforeFade: 0.0f,
            fadeOutDuration: 0.50f,
            holdBlackDuration: 0.08f,
            fadeInDuration: 0.80f,
            overlayLayer: SceneTransitionFader.FullScreenLayer);
    }

    public override void _Process(double delta)
    {
        if (_flowState == HideoutFlowState.TransitionToHideout)
        {
            TryFinishTransitionToHideout();
            return;
        }

        if (_flowState == HideoutFlowState.ExpeditionTable)
        {
            UpdateHexHover();
            return;
        }

        if (_flowState != HideoutFlowState.Active)
        {
            return;
        }

        UpdateWorldHover();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_flowState == HideoutFlowState.ExpeditionTable)
        {
            HandleExpeditionInput(@event);
            return;
        }

        if (_flowState != HideoutFlowState.Active)
        {
            return;
        }

        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.Keycode == Key.I)
            {
                ToggleInventoryWindow();
                return;
            }

            if (key.Keycode == Key.P)
            {
                TogglePassiveTreeWindow();
                return;
            }

            if (key.Keycode == Key.Escape && HasModalWindowOpen)
            {
                CloseModalWindows();
                return;
            }
        }

        if (HasModalWindowOpen)
        {
            return;
        }

        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && mb.Pressed)
        {
            HideoutStation? hitStation = RaycastStation(mb.Position);
            if (hitStation != null)
            {
                OnStationClicked(hitStation);
                return;
            }

            if (_selectedStation != null)
            {
                _selectedStation = null;
                _hideoutHud.CloseStationPanel();
                RefreshStationHighlights();
            }
        }
    }

    private bool IsExpeditionInputLocked => _cameraRig.IsTransitioning || _expeditionUi.IsTransitioning;

    private void HandleExpeditionInput(InputEvent @event)
    {
        if (IsExpeditionInputLocked)
        {
            return;
        }

        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            ExitExpeditionTable();
            return;
        }

        if (@event is not InputEventMouseButton mb || !mb.Pressed)
        {
            return;
        }

        bool isLeft = mb.ButtonIndex == MouseButton.Left;
        bool isRight = mb.ButtonIndex == MouseButton.Right;
        if (!isLeft && !isRight)
        {
            return;
        }

        Area3D? hitArea = RaycastExpeditionArea(mb.Position);
        if (hitArea == null)
        {
            return;
        }

        if (hitArea.HasMeta("difficulty_hex") && hitArea.GetMeta("difficulty_hex").AsGodotObject() is ExpeditionDifficultyHex diffHex)
        {
            diffHex.Cycle(isLeft ? 1 : -1);
            return;
        }

        if (hitArea.HasMeta("level_hex") && hitArea.GetMeta("level_hex").AsGodotObject() is ExpeditionLevelHex levelHex)
        {
            levelHex.AdjustLevel(isLeft ? 1 : -1);
            SyncStartHexAvailability();
            return;
        }

        if (hitArea.HasMeta(ExpeditionRegionHex.MetaKey)
            && hitArea.GetMeta(ExpeditionRegionHex.MetaKey).AsGodotObject() is ExpeditionRegionHex regionHex)
        {
            regionHex.OnClicked();
            return;
        }

        if (isLeft && hitArea.HasMeta(ExpeditionArrowHex.MetaKey)
            && hitArea.GetMeta(ExpeditionArrowHex.MetaKey).AsGodotObject() is ExpeditionArrowHex arrowHex)
        {
            _hexBoard?.CycleBiome(arrowHex.Direction);
            SyncStartHexAvailability();
            return;
        }

        if (isLeft && hitArea.HasMeta("start_hex"))
        {
            OnStartExpeditionRequested();
        }
    }

    private void UpdateHexHover()
    {
        if (IsExpeditionInputLocked)
        {
            if (_hoveredDifficultyHex || _hoveredLevelHex || _hoveredRegionHex || _hoveredStartHex || _hoveredArrowHex != null)
            {
                _hoveredDifficultyHex = false;
                _hoveredLevelHex = false;
                _hoveredRegionHex = false;
                _hoveredStartHex = false;
                _hoveredArrowHex = null;
                RefreshExpeditionHighlights();
                Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
            }
            return;
        }

        Area3D? hitArea = RaycastExpeditionArea(GetViewport().GetMousePosition());
        bool hitDiff = hitArea != null && hitArea.HasMeta("difficulty_hex");
        bool hitLevel = hitArea != null && hitArea.HasMeta("level_hex");
        bool hitRegion = hitArea != null && hitArea.HasMeta(ExpeditionRegionHex.MetaKey);
        bool hitStart = hitArea != null && hitArea.HasMeta("start_hex");
        ExpeditionArrowHex? hitArrow = hitArea != null && hitArea.HasMeta(ExpeditionArrowHex.MetaKey)
            ? hitArea.GetMeta(ExpeditionArrowHex.MetaKey).AsGodotObject() as ExpeditionArrowHex
            : null;

        if (hitDiff == _hoveredDifficultyHex && hitLevel == _hoveredLevelHex
            && hitRegion == _hoveredRegionHex && hitStart == _hoveredStartHex && hitArrow == _hoveredArrowHex)
        {
            return;
        }

        _hoveredDifficultyHex = hitDiff;
        _hoveredLevelHex = hitLevel;
        _hoveredRegionHex = hitRegion;
        _hoveredStartHex = hitStart;
        _hoveredArrowHex = hitArrow;
        RefreshExpeditionHighlights();

        bool startClickable = hitStart && (_hexBoard?.LevelHex?.IsUnlocked ?? true);
        bool showPointer = hitDiff || hitLevel || hitRegion || startClickable || hitArrow != null;
        Input.SetDefaultCursorShape(showPointer ? Input.CursorShape.PointingHand : Input.CursorShape.Arrow);
    }

    private void SyncStartHexAvailability()
    {
        bool unlocked = _hexBoard?.LevelHex?.IsUnlocked ?? true;
        _hexBoard?.StartHexGroup?.SetEnabled(unlocked);
    }

    private void RefreshExpeditionHighlights()
    {
        if (_hexBoard == null)
        {
            return;
        }

        _hexBoard.DifficultyHex?.SetHovered(_hoveredDifficultyHex);
        _hexBoard.LevelHex?.SetHovered(_hoveredLevelHex);
        _hexBoard.RegionHex?.SetHovered(_hoveredRegionHex);
        _hexBoard.StartHexGroup?.SetHovered(_hoveredStartHex);
        _hexBoard.PrevArrowHex?.SetHovered(_hoveredArrowHex == _hexBoard.PrevArrowHex);
        _hexBoard.NextArrowHex?.SetHovered(_hoveredArrowHex == _hexBoard.NextArrowHex);
    }

    private Area3D? RaycastExpeditionArea(Vector2 screenPos)
    {
        Camera3D? cam = _cameraRig.Camera;
        if (cam == null)
        {
            return null;
        }

        Vector3 from = cam.ProjectRayOrigin(screenPos);
        Vector3 to = from + cam.ProjectRayNormal(screenPos) * 40.0f;
        var query = PhysicsRayQueryParameters3D.Create(from, to, ExpeditionHexBoard.ControlCollisionLayer);
        query.CollideWithAreas = true;
        query.CollideWithBodies = false;

        Godot.Collections.Dictionary hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0 || !hit.TryGetValue("collider", out Variant colliderVar))
        {
            return null;
        }

        return colliderVar.AsGodotObject() as Area3D;
    }

    private void TryFinishTransitionToHideout()
    {
        if (!_heroStandUpFinished || _cameraRig.IsTransitioning)
        {
            return;
        }

        _flowState = HideoutFlowState.Active;
        SetStationsInteractive(true);
        _hideoutHud.SetHideoutVisible(true);
    }

    private void SetStationsInteractive(bool visible)
    {
        for (int i = 0; i < _stations.Count; i++)
        {
            _stations[i].SetInteractiveVisible(visible);
            if (!visible)
            {
                _stations[i].SetHovered(false);
                _stations[i].SetActive(false);
            }
        }
    }

    private void UpdateWorldHover()
    {
        if (HasModalWindowOpen)
        {
            if (_hoveredWorldStation != null)
            {
                _hoveredWorldStation = null;
                RefreshStationHighlights();
            }
            return;
        }

        Vector2 mousePos = GetViewport().GetMousePosition();
        HideoutStation? hit = _hoveredUiStation == null ? RaycastStation(mousePos) : null;
        if (hit != _hoveredWorldStation)
        {
            _hoveredWorldStation = hit;
            RefreshStationHighlights();
        }
    }

    private void RefreshStationHighlights()
    {
        HideoutStation? activeHover = _hoveredUiStation ?? _hoveredWorldStation;
        for (int i = 0; i < _stations.Count; i++)
        {
            HideoutStation st = _stations[i];
            st.SetHovered(st == activeHover);
            st.SetActive(st == _selectedStation);
        }

        _hideoutHud.SetHighlightedStation(activeHover, _selectedStation);
        Input.SetDefaultCursorShape(activeHover != null ? Input.CursorShape.PointingHand : Input.CursorShape.Arrow);
    }

    private HideoutStation? RaycastStation(Vector2 screenPos)
    {
        Camera3D? cam = _cameraRig.Camera;
        if (cam == null)
        {
            return null;
        }

        Vector3 from = cam.ProjectRayOrigin(screenPos);
        Vector3 to = from + cam.ProjectRayNormal(screenPos) * 140.0f;
        var query = PhysicsRayQueryParameters3D.Create(from, to, HideoutStation.ClickCollisionLayer);
        query.CollideWithAreas = true;
        query.CollideWithBodies = false;

        Godot.Collections.Dictionary hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0 || !hit.TryGetValue("collider", out Variant colliderVar))
        {
            return null;
        }

        if (colliderVar.AsGodotObject() is Area3D area && area.HasMeta("station"))
        {
            return area.GetMeta("station").AsGodotObject() as HideoutStation;
        }

        return null;
    }
}
