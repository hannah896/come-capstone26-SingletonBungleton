using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using UnityEngine.U2D;

/// <summary>
/// <see cref="WorldMap"/>의 전체 지도를 HUD와 확대 화면에서 공유하는 View다.
/// 표시 크기를 바꿔도 같은 지도, 탐색 상태와 플레이어 마커를 유지한다.
/// </summary>
public class UI_Panel_WorldMap : UI_Panel
{
    [Header("UI References")]
    [SerializeField] private UI_Image _mapImage;
    [SerializeField] private RectTransform _playerMarker;
    [Tooltip("로컬 인디케이터의 Marker 이미지만 연결한다. 원격 플레이어에게는 시야선을 복제하지 않는다.")]
    [SerializeField] private RectTransform _remoteMarkerTemplate;

    [Header("Marker Settings")]
    [Tooltip("Main Camera의 수평 시야 방향에 맞춰 로컬 플레이어 마커와 시야선을 함께 회전한다.")]
    [FormerlySerializedAs("_rotateSightArea")]
    [SerializeField] private bool _rotatePlayerMarker = true;
    [SerializeField] private bool _hideMarkerOutsideWorld = true;
    [SerializeField, Min(1f)] private float _compactMarkerSize = 30f;
    [SerializeField, Min(1f)] private float _expandedMarkerSize = 60f;

    [Header("Death Marker")]
    [Tooltip("로컬 플레이어 사망 위치에 표시할 아이콘 스프라이트다.")]
    [SerializeField] private Sprite _deathMarkerIcon;
    [SerializeField] private Color _deathMarkerColor = new Color32(235, 64, 56, 255);
    [SerializeField, Min(1f)] private float _compactDeathMarkerSize = 20f;
    [SerializeField, Min(1f)] private float _expandedDeathMarkerSize = 52f;

    [Header("Resource Node Icons")]
    [SerializeField] private Sprite _branchIcon;
    [SerializeField] private Sprite _bushIcon;
    [SerializeField] private Sprite _firIcon;
    [SerializeField] private Sprite _grassIcon;
    [SerializeField] private Sprite _rockIcon;
    [SerializeField] private Sprite _ironIcon;
    [SerializeField] private Sprite _goldIcon;
    [SerializeField] private Sprite _iceIcon;
    [SerializeField, Min(1f)] private float _compactResourceIconSize = 40f;
    [SerializeField, Min(1f)] private float _expandedResourceIconSize = 60f;
    [SerializeField, Min(0)] private int _maxPooledResourceGraphics = 32;

    [Header("Structure Icons")]
    [SerializeField] private Sprite _bonfireIcon;
    [SerializeField] private Sprite _chestIcon;
    [SerializeField] private Sprite _cookingPotIcon;
    [SerializeField] private Sprite _lunarForgeIcon;
    [SerializeField] private Sprite _moonGateIcon;
    [SerializeField] private Sprite _refrigeratorIcon;
    [SerializeField] private Sprite _workbenchIcon;
    [SerializeField] private Sprite _startSofaIcon;
    [SerializeField] private Color _startSofaColor = new Color32(255, 224, 128, 255);
    [SerializeField] private Sprite _treantMinionSpawnerIcon;
    [SerializeField] private Sprite _treantTreeSpawnerIcon;
    [SerializeField] private Sprite _monsterSpawnerIcon;
    [SerializeField] private Color _monsterSpawnerColor = Color.white;
    [SerializeField, Min(1f)] private float _compactStructureIconSize = 22f;
    [SerializeField, Min(1f)] private float _expandedStructureIconSize = 56f;
    [SerializeField, Min(1f)] private float _compactLandmarkIconSize = 16f;
    [SerializeField, Min(1f)] private float _expandedLandmarkIconSize = 38f;
    [SerializeField, Min(1f)] private float _compactSpawnerIconSize = 22f;
    [SerializeField, Min(1f)] private float _expandedSpawnerIconSize = 56f;

    [Header("Icon Outline")]
    [SerializeField] private bool _enableIconOutline = true;
    [SerializeField] private Color _iconOutlineColor = new Color32(18, 14, 14, 235);
    [SerializeField, Min(0f)] private float _compactIconOutlineWidth = 1f;
    [SerializeField, Min(0f)] private float _expandedIconOutlineWidth = 1.8f;

    [Header("Viewport Settings")]
    [Tooltip("인게임 진입 및 더블클릭 시 플레이어 주변을 보여 주는 기본 확대 배율이다.")]
    [SerializeField, Min(1f)] private float _zoom = 6f;
    [SerializeField, Min(1f)] private float _maxZoom = 16f;
    [Tooltip("휠 한 칸마다 변경할 배율의 비율. 0.2이면 20%씩 확대한다.")]
    [SerializeField, Min(0.01f)] private float _zoomStep = 0.2f;

    private UI_MapViewport _navigation;
    private UI_TeleportMarkerGraphic _teleportMarkers;
    private RectTransform _deathMarker;
    private Image _deathMarkerImage;
    private Image _fogOverlayImage;
    private WorldMap _worldMap;
    private WorldMapData _mapData;
    private Transform _target;
    private Player _targetPlayer;
    private bool _subscribedDeathMarker;
    private float _nextTargetSearchTime;
    private float _nextRemoteSearchTime;
    private bool _isExpanded;
    private int _lastFogExplorationVersion = -1;
    private int _lastFogVisionVersion = -1;
    private readonly List<Vector3> _fogPartyPositions = new(8);
    private readonly Dictionary<Transform, RectTransform> _remoteMarkers = new();
    private readonly HashSet<Transform> _remoteTargets = new();
    private readonly List<Transform> _removedTargets = new();
    private readonly Dictionary<DisposeData, ResourceMarkerData> _resourceMarkers = new();
    private readonly HashSet<DisposeData> _visibleResources = new();
    private readonly List<DisposeData> _removedResources = new();
    private readonly SortedDictionary<int, ResourceColumn> _resourceColumns = new();
    private readonly HashSet<int> _dirtyResourceColumns = new();
    private readonly Stack<UI_ResourceMarkerGraphic> _resourceGraphicPool = new();
    private readonly Dictionary<ChunkData, ResourceChunkCache> _resourceChunkCache = new();
    private readonly List<ResourceMarkerData> _visibleResourceData = new();
    private RectTransform _resourceMarkerLayer;
    private readonly HashSet<ChunkData> _watchedResourceChunks = new();
    private readonly HashSet<ChunkData> _dirtyResourceChunks = new();
    private bool _resourceViewDirty;
    private bool _hasResourceCoverage;
    private Rect _resourceCoverage;
    private float _resourceCoverageZoom;
    private Vector2 _resourceViewportSize;
    private bool _resourceGraphicOrderDirty;
    private bool _resourceAtlasDirty;
    private RectTransform _structureMarkerLayer;
    private readonly List<UI_StructureMarkerGraphic> _activeStructureGraphics = new();
    private readonly Stack<UI_StructureMarkerGraphic> _structureGraphicPool = new();
    private readonly List<StructureMarkerEntry> _structureMarkerBuffer = new();
    private readonly List<UI_StructureMarkerGraphic.Icon> _structureBatchBuffer = new();
    private readonly List<SpawnerMarkerEntry> _monsterSpawnerEntries = new();
    private readonly HashSet<ChunkData> _spawnerWatchedChunks = new();
    private readonly HashSet<Transform> _seenPlacedStructureTransforms = new();
    private readonly List<TrackedStructurePosition> _trackedPlacedStructures = new();
    private bool _structuresDirty;
    private bool _hasLastStartSofaPosition;
    private Vector3 _lastStartSofaPosition;
    private static readonly IComparer<ResourceMarkerData> ResourceOrder =
        Comparer<ResourceMarkerData>.Create((left, right) => CompareResourcePositions(left.Dispose, right.Dispose));
    private static readonly IComparer<StructureMarkerEntry> StructureOrder =
        Comparer<StructureMarkerEntry>.Create(CompareStructureEntries);

    private struct StructureMarkerEntry
    {
        public int LayerBucket;
        public Texture Texture;
        public float SortX;
        public float SortZ;
        public UI_StructureMarkerGraphic.Icon Icon;
    }

    private struct SpawnerMarkerEntry
    {
        public DisposeData Dispose;
        public ChunkData Chunk;
        public Vector3 Position;
        public Vector2 Normalized;
    }

    private struct TrackedStructurePosition
    {
        public Transform Transform;
        public Vector3 Position;
    }

    // 고정 배치는 캐시하고, 파괴/재생성과 스폰 배제는 청크의 변경 알림으로만 반영한다.
    private sealed class ResourceMarkerData
    {
        public DisposeData Dispose;
        public Vector3 Position;
        public Vector2 Normalized;
        public Sprite Icon;
        public int Column;
    }

    private sealed class ResourceChunkCache
    {
        public List<DisposeData> Source;
        public int Count;
        public readonly List<ResourceMarkerData> Entries = new();
    }

    // X 구간 내부는 모든 Z 청크를 함께 정렬하여 기존 아이콘 겹침 순서를 그대로 유지한다.
    private sealed class ResourceColumn
    {
        public readonly List<ResourceMarkerData> Entries = new();
        public readonly List<UI_ResourceMarkerGraphic.Icon> Icons = new();
        public readonly List<UI_ResourceMarkerGraphic> Graphics = new();
    }

    public Transform Target => _target;

    public override bool Initialize()
    {
        if (!base.Initialize()) return false;

        // 지도 변경에 따른 배치 재계산을 시계 등 다른 HUD 요소와 분리한다.
        ConfigureMapCanvas();
        if (!TryGetComponent<GraphicRaycaster>(out _)) gameObject.AddComponent<GraphicRaycaster>();

        if (_playerMarker != null) _playerMarker.localRotation = Quaternion.identity;
        if (_remoteMarkerTemplate == null && _playerMarker != null)
            _remoteMarkerTemplate = _playerMarker.Find("Marker") as RectTransform;

        // 배경 이미지와 지도 이미지를 혼동하지 않도록, 전체 지도용 UI_Image는 프리팹에서 명시적으로 연결한다.
        _navigation = UI_MapViewport.Create(_mapImage, null, _playerMarker,
            _zoom, _maxZoom, _zoomStep, fillViewport: false, followTarget: true);
        if (_navigation != null) _mapImage = _navigation.MapImage;
        CreateResourceMarkerLayer();
        CreateFogOverlayLayer();
        if (_navigation != null)
        {
            var markerObject = new GameObject("TeleportMarkers", typeof(RectTransform), typeof(Canvas), typeof(UI_TeleportMarkerGraphic));
            markerObject.layer = gameObject.layer;
            var rect = (RectTransform)markerObject.transform;
            rect.SetParent(_navigation.Viewport, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            if (_playerMarker != null) rect.SetSiblingIndex(_playerMarker.GetSiblingIndex());
            _teleportMarkers = markerObject.GetComponent<UI_TeleportMarkerGraphic>();
            CreateStructureMarkerLayer();
            CreateDeathMarker();
        }
        if (_playerMarker != null && !_playerMarker.TryGetComponent<Canvas>(out _))
            _playerMarker.gameObject.AddComponent<Canvas>();
        if (_navigation != null) _navigation.OnViewChanged += HandleMapViewChanged;
        SpriteAtlasManager.atlasRegistered += HandleResourceAtlasRegistered;
        SetExpanded(false);
        return true;
    }

    /// <summary>표시 모드에 맞는 마커 크기를 적용하고, 전체 지도를 여닫을 때 플레이어 중심으로 맞춘다.</summary>
    public void SetExpanded(bool expanded)
    {
        bool modeChanged = _isExpanded != expanded;
        _isExpanded = expanded;
        _teleportMarkers?.Configure(_mapData, _navigation, expanded);
        float markerSize = expanded ? _expandedMarkerSize : _compactMarkerSize;
        if (_playerMarker != null)
        {
            _playerMarker.localScale = Vector3.one;
            _playerMarker.sizeDelta = Vector2.one * markerSize;
        }
        foreach (RectTransform marker in _remoteMarkers.Values)
            if (marker != null) marker.sizeDelta = Vector2.one * markerSize;
        if (_deathMarker != null)
            _deathMarker.sizeDelta = Vector2.one * (expanded ? _expandedDeathMarkerSize : _compactDeathMarkerSize);
        float resourceSize = expanded ? _expandedResourceIconSize : _compactResourceIconSize;
        float outlineWidth = CurrentIconOutlineWidth;
        foreach (ResourceColumn column in _resourceColumns.Values)
            foreach (UI_ResourceMarkerGraphic graphic in column.Graphics)
            {
                graphic.SetIconSize(resourceSize);
                graphic.SetOutline(_enableIconOutline, outlineWidth, _iconOutlineColor);
            }
        if (_navigation != null)
        {
            _navigation.ZoomAroundTarget = !expanded;
            _navigation.CancelDrag();
            if (!expanded || modeChanged)
            {
                UpdatePlayerMarker();
                _navigation.ResetView();
            }
            else
            {
                _navigation.Refresh();
            }
        }
        UpdateDeathMarker();
        RefreshResourceMarkers();
        _structuresDirty = true;
        RefreshStructureMarkers();
    }

    private void OnEnable()
    {
        Initialize();
        PlacedStructure.OnRegistryChanged -= HandleStructuresChanged;
        PlacedStructure.OnRegistryChanged += HandleStructuresChanged;
        TryBind();
        TryFindLocalPlayer();
        BindTargetPlayer(_target);
        UpdateDeathMarker();
        _structuresDirty = true;
        _nextRemoteSearchTime = 0f;
        // Cinemachine이 카메라 회전을 마친 뒤, UI를 그리기 직전에 방향을 반영한다.
        Canvas.willRenderCanvases += HandleWillRenderCanvases;
    }

    private void OnDisable()
    {
        PlacedStructure.OnRegistryChanged -= HandleStructuresChanged;
        Canvas.willRenderCanvases -= HandleWillRenderCanvases;
        UnbindTargetPlayer();
        Unbind();
    }

    private void OnDestroy()
    {
        PlacedStructure.OnRegistryChanged -= HandleStructuresChanged;
        if (_navigation != null) _navigation.OnViewChanged -= HandleMapViewChanged;
        SpriteAtlasManager.atlasRegistered -= HandleResourceAtlasRegistered;
        UnbindTargetPlayer();
        ClearResourceChunkCache();
        ClearMonsterSpawnerCache();
    }

    private void HandleWillRenderCanvases()
    {
        UpdatePlayerMarkerRotation();
        // 레이아웃이 LateUpdate 뒤에 바뀐 경우에도 렌더 전에 한 번만 반영한다.
        FlushResourceChanges();
        FlushStructureChanges();
    }

    private void OnTransformParentChanged()
    {
        if (IsInitialized) ConfigureMapCanvas();
    }

    private void ConfigureMapCanvas()
    {
        if (!TryGetComponent(out Canvas mapCanvas)) mapCanvas = gameObject.AddComponent<Canvas>();
        Canvas parentCanvas = transform.parent != null ? transform.parent.GetComponentInParent<Canvas>() : null;
        // 중첩 Canvas의 Raycaster도 HUD와 같은 UI 카메라를 사용해야 한다.
        if (parentCanvas != null) mapCanvas.worldCamera = parentCanvas.rootCanvas.worldCamera;
    }

    private void LateUpdate()
    {
        if (_worldMap == null) TryBind();

        if (_target == null && Time.unscaledTime >= _nextTargetSearchTime)
        {
            _nextTargetSearchTime = Time.unscaledTime + 1f;
            TryFindLocalPlayer();
        }

        UpdatePlayerMarker();
        // 참가자 검색만 간격을 두고 수행하고, 이미 찾은 캐릭터의 위치는 매 프레임 갱신한다.
        if (Time.unscaledTime >= _nextRemoteSearchTime)
        {
            _nextRemoteSearchTime = Time.unscaledTime + 0.5f;
            RefreshRemotePlayers();
        }
        UpdateRemotePlayerMarkers();
        UpdateFogOfWarState();
        FlushResourceChanges();
        CheckMovedPlacedStructures();
        FlushStructureChanges();
    }

    /// <summary>외부에서 추적 대상을 명시적으로 지정할 때 사용한다.</summary>
    public void SetTarget(Transform target)
    {
        bool targetChanged = _target != target;
        _target = target;
        BindTargetPlayer(target);
        RefreshVisibility();
        UpdatePlayerMarker();
        if (targetChanged) _navigation?.ResetView();
        UpdateDeathMarker();
    }

    /// <summary>현재 플레이어 위치를 중앙에 놓고 기본 확대 배율과 위치 추적을 복구한다.</summary>
    public void ResetToDefault()
    {
        UpdatePlayerMarker();
        _navigation?.ResetView();
    }

    public void Bind(WorldMap worldMap)
    {
        if (_worldMap == worldMap)
        {
            RefreshFromModel();
            return;
        }

        Unbind();
        if (worldMap == null) return;

        _worldMap = worldMap;
        _worldMap.OnDataChanged += HandleDataChanged;
        _worldMap.OnDataCleared += HandleDataCleared;
        RefreshFromModel();
    }

    public void Unbind()
    {
        if (_worldMap != null)
        {
            _worldMap.OnDataChanged -= HandleDataChanged;
            _worldMap.OnDataCleared -= HandleDataCleared;
            _worldMap = null;
        }

        ClearView();
    }

    private void TryBind()
    {
        if (WorldMap.Instance != null) Bind(WorldMap.Instance);
    }

    private void RefreshFromModel()
    {
        if (_worldMap?.CurrentData != null) HandleDataChanged(_worldMap.CurrentData);
        else ClearView();
    }

    private void HandleDataChanged(WorldMapData data)
    {
        bool mapChanged = !ReferenceEquals(_mapData, data);
        _mapData = data;
        if (mapChanged)
        {
            _lastFogExplorationVersion = -1;
            _lastFogVisionVersion = -1;
        }
        _teleportMarkers?.Configure(_mapData, _navigation, _isExpanded);
        if (_mapImage != null) _mapImage.Sprite = _mapData?.Sprite;
        if (_fogOverlayImage != null) _fogOverlayImage.sprite = _mapData?.FogSprite;
        RefreshVisibility();
        UpdatePlayerMarker();
        UpdateDeathMarker();
        UpdateFogOfWarState();
        if (mapChanged) _navigation?.ResetView();
        if (mapChanged) _nextRemoteSearchTime = 0f;
        if (mapChanged)
        {
            ClearResourceMarkers();
            ClearResourceChunkCache();
            RebuildMonsterSpawnerCache();
        }
        RefreshResourceMarkers();
        _structuresDirty = true;
        RefreshStructureMarkers();
    }

    private void HandleDataCleared()
    {
        ClearView();
    }

    private void ClearView()
    {
        ClearRemoteMarkers();
        ClearResourceMarkers();
        ClearResourceChunkCache();
        ClearStructureMarkers();
        ClearMonsterSpawnerCache();
        _mapData = null;
        _lastFogExplorationVersion = -1;
        _lastFogVisionVersion = -1;
        _teleportMarkers?.Configure(null, _navigation, _isExpanded);
        if (_deathMarker != null && _deathMarker.gameObject.activeSelf)
            _deathMarker.gameObject.SetActive(false);
        if (_mapImage != null) _mapImage.Sprite = null;
        if (_fogOverlayImage != null) _fogOverlayImage.sprite = null;
        _navigation?.ResetView();
        RefreshVisibility();
    }

    private void RefreshVisibility()
    {
        if (_mapImage != null) _mapImage.Image.enabled = _mapData?.Sprite != null;
        if (_fogOverlayImage != null)
            _fogOverlayImage.enabled = _mapData != null && _mapData.HasFogOfWar && _mapData.FogSprite != null;
        if (_playerMarker != null) _playerMarker.gameObject.SetActive(_mapData != null && _target != null);
    }

    private void TryFindLocalPlayer()
    {
        foreach (Player player in Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
        {
            if (player != null && player.IsLocalPlayer)
            {
                SetTarget(player.transform);
                return;
            }
        }
    }

    private void UpdatePlayerMarker()
    {
        if (_navigation != null)
        {
            _navigation.FocusPosition = _mapData != null && _target != null
                ? _mapData.NormalizeWorldPosition(_target.position)
                : new Vector2(0.5f, 0.5f);
            _navigation.Refresh();
        }
        if (_mapData == null || _target == null || _playerMarker == null) return;

        Vector3 position = _target.position;
        bool outsideWorld = position.x < 0f || position.z < 0f
            || position.x > _mapData.TerrainSize.x || position.z > _mapData.TerrainSize.y;
        if (_hideMarkerOutsideWorld && outsideWorld)
        {
            if (_playerMarker.gameObject.activeSelf) _playerMarker.gameObject.SetActive(false);
            return;
        }

        if (!_playerMarker.gameObject.activeSelf) _playerMarker.gameObject.SetActive(true);

        Vector2 normalized = _mapData.NormalizeWorldPosition(position);
        _navigation?.SetMarkerPosition(normalized);
        UpdateFogOfWarState();
    }

    private void RefreshRemotePlayers()
    {
        if (_mapData?.Sprite == null || _navigation == null || _remoteMarkerTemplate == null) return;

        _remoteTargets.Clear();
        foreach (Player player in Object.FindObjectsByType<Player>(FindObjectsSortMode.None))
        {
            if (!player.isActiveAndEnabled || player.IsLocalPlayer || player.transform == _target) continue;
            _remoteTargets.Add(player.transform);
            AddRemoteMarker(player.transform);
        }

        _removedTargets.Clear();
        foreach (Transform target in _remoteMarkers.Keys)
            if (!_remoteTargets.Contains(target)) _removedTargets.Add(target);
        foreach (Transform target in _removedTargets) RemoveRemoteMarker(target);
    }

    private void AddRemoteMarker(Transform target)
    {
        if (target == null || target == _target || _remoteMarkers.ContainsKey(target)
            || _navigation == null || _playerMarker == null || _remoteMarkerTemplate == null) return;

        var marker = new GameObject("RemotePlayerMarker", typeof(RectTransform), typeof(Canvas)).GetComponent<RectTransform>();
        marker.gameObject.layer = _playerMarker.gameObject.layer;
        marker.SetParent(_navigation.Viewport, false);
        marker.anchorMin = marker.anchorMax = Vector2.one * 0.5f;
        marker.sizeDelta = _playerMarker.sizeDelta;
        // 별도의 루트 아래 이미지 부분만 재사용하여 SightArea와 로컬 시야 회전을 제외한다.
        Instantiate(_remoteMarkerTemplate, marker, false).gameObject.SetActive(true);
        foreach (Graphic graphic in marker.GetComponentsInChildren<Graphic>(true))
            graphic.raycastTarget = false;
        marker.SetSiblingIndex(_deathMarker != null ? _deathMarker.GetSiblingIndex() : _playerMarker.GetSiblingIndex());
        _remoteMarkers.Add(target, marker);
    }

    private void UpdateRemotePlayerMarkers()
    {
        if (_mapData?.Sprite == null || _navigation == null) return;

        _removedTargets.Clear();
        foreach (var pair in _remoteMarkers)
        {
            Transform target = pair.Key;
            RectTransform marker = pair.Value;
            if (target == null || !target.gameObject.activeInHierarchy || target == _target || marker == null)
            {
                _removedTargets.Add(target);
                continue;
            }

            Vector3 position = target.position;
            bool outsideWorld = position.x < 0f || position.z < 0f
                || position.x > _mapData.TerrainSize.x || position.z > _mapData.TerrainSize.y;
            bool visible = !_hideMarkerOutsideWorld || !outsideWorld;
            if (marker.gameObject.activeSelf != visible) marker.gameObject.SetActive(visible);
            if (visible)
                marker.anchoredPosition = _navigation.NormalizedToViewportPosition(
                    _mapData.NormalizeWorldPosition(position));
        }
        foreach (Transform target in _removedTargets) RemoveRemoteMarker(target);
    }

    private void RemoveRemoteMarker(Transform target)
    {
        if (!_remoteMarkers.Remove(target, out RectTransform marker) || marker == null) return;
        marker.gameObject.SetActive(false);
        if (Application.isPlaying) Destroy(marker.gameObject);
        else DestroyImmediate(marker.gameObject);
    }

    private void ClearRemoteMarkers()
    {
        _removedTargets.Clear();
        _removedTargets.AddRange(_remoteMarkers.Keys);
        foreach (Transform target in _removedTargets) RemoveRemoteMarker(target);
        _removedTargets.Clear();
        _remoteTargets.Clear();
        _nextRemoteSearchTime = 0f;
    }

    private void CreateDeathMarker()
    {
        if (_navigation == null || _deathMarker != null) return;

        var markerObject = new GameObject("DeathMarker", typeof(RectTransform), typeof(Canvas), typeof(Image), typeof(Outline));
        markerObject.layer = _playerMarker != null ? _playerMarker.gameObject.layer : gameObject.layer;
        _deathMarker = (RectTransform)markerObject.transform;
        _deathMarker.SetParent(_navigation.Viewport, false);
        _deathMarker.anchorMin = _deathMarker.anchorMax = Vector2.one * 0.5f;
        _deathMarker.pivot = Vector2.one * 0.5f;
        _deathMarker.localScale = Vector3.one;
        _deathMarker.localRotation = Quaternion.identity;
        _deathMarker.sizeDelta = Vector2.one * (_isExpanded ? _expandedDeathMarkerSize : _compactDeathMarkerSize);

        _deathMarkerImage = markerObject.GetComponent<Image>();
        _deathMarkerImage.sprite = _deathMarkerIcon;
        _deathMarkerImage.color = _deathMarkerColor;
        _deathMarkerImage.preserveAspect = true;
        _deathMarkerImage.raycastTarget = false;
        _deathMarkerImage.maskable = true;

        Outline outline = markerObject.GetComponent<Outline>();
        outline.effectColor = new Color32(20, 14, 14, 230);
        outline.effectDistance = new Vector2(1f, -1f);
        outline.useGraphicAlpha = true;

        if (_playerMarker != null) _deathMarker.SetSiblingIndex(_playerMarker.GetSiblingIndex());
        _deathMarker.gameObject.SetActive(false);
    }

    private void BindTargetPlayer(Transform target)
    {
        Player nextPlayer = target != null ? target.GetComponent<Player>() : null;
        if (_targetPlayer == nextPlayer)
        {
            if (isActiveAndEnabled && _targetPlayer != null && !_subscribedDeathMarker)
            {
                _targetPlayer.OnDeathMarkerChanged += HandleDeathMarkerChanged;
                _subscribedDeathMarker = true;
            }
            return;
        }

        UnbindTargetPlayer();
        _targetPlayer = nextPlayer;
        if (isActiveAndEnabled && _targetPlayer != null)
        {
            _targetPlayer.OnDeathMarkerChanged += HandleDeathMarkerChanged;
            _subscribedDeathMarker = true;
        }
    }

    private void UnbindTargetPlayer()
    {
        if (_targetPlayer != null && _subscribedDeathMarker)
            _targetPlayer.OnDeathMarkerChanged -= HandleDeathMarkerChanged;
        _subscribedDeathMarker = false;
        _targetPlayer = null;
    }

    private void HandleDeathMarkerChanged()
    {
        UpdateDeathMarker();
    }

    private void UpdateDeathMarker()
    {
        if (_deathMarker == null) return;

        bool hasMarker = _mapData?.Sprite != null && _navigation != null
            && _targetPlayer != null && _targetPlayer.HasDeathMarker;
        if (!hasMarker)
        {
            if (_deathMarker.gameObject.activeSelf) _deathMarker.gameObject.SetActive(false);
            return;
        }

        Vector3 position = _targetPlayer.DeathMarkerPosition;
        bool outsideWorld = position.x < 0f || position.z < 0f
            || position.x > _mapData.TerrainSize.x || position.z > _mapData.TerrainSize.y;
        bool visible = !_hideMarkerOutsideWorld || !outsideWorld;
        if (_deathMarker.gameObject.activeSelf != visible)
            _deathMarker.gameObject.SetActive(visible);
        if (!visible) return;

        if (_deathMarkerImage != null)
        {
            if (_deathMarkerImage.sprite != _deathMarkerIcon)
                _deathMarkerImage.sprite = _deathMarkerIcon;
            _deathMarkerImage.color = _deathMarkerColor;
        }

        _deathMarker.anchoredPosition = _navigation.NormalizedToViewportPosition(
            _mapData.NormalizeWorldPosition(position));
    }

    private void HandleMapViewChanged()
    {
        _teleportMarkers?.RefreshPositions();
        RefreshStructureGraphicPositions();
        UpdateDeathMarker();
        if (_mapData?.LogicData == null || _navigation == null) return;
        Rect visible = _navigation.VisibleNormalizedRect;
        if (!_hasResourceCoverage || _resourceCoverageZoom != _navigation.Zoom
            || _resourceViewportSize != _navigation.Viewport.rect.size
            || visible.xMin < _resourceCoverage.xMin || visible.xMax > _resourceCoverage.xMax
            || visible.yMin < _resourceCoverage.yMin || visible.yMax > _resourceCoverage.yMax)
            _resourceViewDirty = true;
    }

    private void HandleResourceStateChanged(ChunkData chunk)
    {
        // 화면 밖 청크의 변경은 나중에 진입할 때 읽는다. 같은 청크의 연속 변경은 한 번으로 합친다.
        if (_watchedResourceChunks.Contains(chunk)) _dirtyResourceChunks.Add(chunk);
    }

    private void HandleResourceAtlasRegistered(SpriteAtlas atlas)
    {
        if ((_branchIcon != null && atlas.CanBindTo(_branchIcon))
            || (_bushIcon != null && atlas.CanBindTo(_bushIcon))
            || (_firIcon != null && atlas.CanBindTo(_firIcon))
            || (_grassIcon != null && atlas.CanBindTo(_grassIcon))
            || (_rockIcon != null && atlas.CanBindTo(_rockIcon))
            || (_ironIcon != null && atlas.CanBindTo(_ironIcon))
            || (_goldIcon != null && atlas.CanBindTo(_goldIcon))
            || (_iceIcon != null && atlas.CanBindTo(_iceIcon)))
            _resourceAtlasDirty = true;

        if (IsStructureIconInAtlas(atlas))
            _structuresDirty = true;
    }

    private void FlushResourceChanges()
    {
        if (_resourceAtlasDirty)
        {
            foreach (int column in _resourceColumns.Keys) _dirtyResourceColumns.Add(column);
            _resourceAtlasDirty = false;
        }
        if (_resourceViewDirty)
        {
            RefreshResourceMarkers();
            return;
        }
        if (_mapData?.LogicData == null || (_dirtyResourceChunks.Count == 0 && _dirtyResourceColumns.Count == 0)) return;
        WorldObjectSpawner spawner = GetResourceSpawner();
        foreach (ChunkData chunk in _dirtyResourceChunks)
        {
            foreach (ResourceMarkerData entry in GetResourceEntries(chunk))
            {
                if (ShouldShowResource(entry, chunk, spawner))
                {
                    if (!_resourceMarkers.ContainsKey(entry.Dispose)) AddResourceMarker(entry);
                }
                else RemoveResourceMarker(entry.Dispose);
            }
        }
        _dirtyResourceChunks.Clear();
        RebuildResourceGraphics();
    }

    private WorldObjectSpawner GetResourceSpawner()
    {
        WorldGenManager world = WorldGenManager.Instance;
        return world != null && world.CurrentLogicData == _mapData.LogicData
            ? world.ChunkDirector?.ObjectSpawner : null;
    }

    private void UpdateFogOfWarState()
    {
        if (_mapData == null || !_mapData.HasFogOfWar) return;

        _fogPartyPositions.Clear();
        if (_target != null && _target.gameObject.activeInHierarchy)
            _fogPartyPositions.Add(_target.position);
        foreach (Transform remote in _remoteMarkers.Keys)
        {
            if (remote != null && remote.gameObject.activeInHierarchy)
                _fogPartyPositions.Add(remote.position);
        }
        if (_fogPartyPositions.Count > 0)
        {
            float sightRadius = _worldMap != null ? _worldMap.SightRadius : _mapData.SightRadius;
            _mapData.UpdatePartyVision(_fogPartyPositions, sightRadius, out _);
        }

        bool explorationChanged = _mapData.FogExplorationVersion != _lastFogExplorationVersion;
        bool visionChanged = _mapData.FogVisionVersion != _lastFogVisionVersion;
        if (!explorationChanged && !visionChanged) return;

        _lastFogExplorationVersion = _mapData.FogExplorationVersion;
        _lastFogVisionVersion = _mapData.FogVisionVersion;
        if (explorationChanged)
        {
            foreach (ChunkData chunk in _watchedResourceChunks)
                _dirtyResourceChunks.Add(chunk);
        }
        _structuresDirty = true;
        _teleportMarkers?.RefreshPositions();
    }

    private bool ShouldShowResource(ResourceMarkerData entry, ChunkData chunk, WorldObjectSpawner spawner)
    {
        return entry.Normalized.x >= _resourceCoverage.xMin && entry.Normalized.x <= _resourceCoverage.xMax
            && entry.Normalized.y >= _resourceCoverage.yMin && entry.Normalized.y <= _resourceCoverage.yMax
            && (_mapData == null || _mapData.IsNormalizedPositionExplored(entry.Normalized))
            && !chunk.IsObjectDestroyed(entry.Dispose.instanceId)
            && spawner?.IsSpawnExcluded(entry.Dispose.instanceId) != true
            && !WorldSpawnArea.Contains(_mapData.LogicData, entry.Position)
            && !WorldTeleportPlacement.Contains(_mapData.LogicData, entry.Position);
    }

    private void ClearResourceChunkCache()
    {
        foreach (ChunkData chunk in _resourceChunkCache.Keys)
            chunk.OnResourceStateChanged -= HandleResourceStateChanged;
        _resourceChunkCache.Clear();
        _watchedResourceChunks.Clear();
        _dirtyResourceChunks.Clear();
    }

    private void RefreshResourceMarkers()
    {
        if (_mapData?.Sprite == null || _mapData.LogicData == null || _navigation == null
            || _resourceMarkerLayer == null) return;

        _navigation.Refresh();
        Rect visible = _navigation.VisibleNormalizedRect;
        // 각 변에 10% 여유를 두어 작은 이동에는 목록을 탐색하지 않고 부모 이동/마스킹만 수행한다.
        _resourceCoverage = UnityEngine.Rect.MinMaxRect(
            Mathf.Max(0f, visible.xMin - visible.width * 0.1f),
            Mathf.Max(0f, visible.yMin - visible.height * 0.1f),
            Mathf.Min(1f, visible.xMax + visible.width * 0.1f),
            Mathf.Min(1f, visible.yMax + visible.height * 0.1f));
        _resourceCoverageZoom = _navigation.Zoom;
        _resourceViewportSize = _navigation.Viewport.rect.size;
        _hasResourceCoverage = true;
        _resourceViewDirty = false;
        _dirtyResourceChunks.Clear();
        _watchedResourceChunks.Clear();
        float minX = _resourceCoverage.xMin * _mapData.TerrainSize.x;
        float maxX = _resourceCoverage.xMax * _mapData.TerrainSize.x;
        float minZ = _resourceCoverage.yMin * _mapData.TerrainSize.y;
        float maxZ = _resourceCoverage.yMax * _mapData.TerrainSize.y;
        int chunkSize = _mapData.LogicData.ChunkSize;
        if (chunkSize <= 0) return;
        // 청크 경계의 localOffset과 경계 위 자원을 포함하도록 인접 청크까지 조회한다.
        int minChunkX = Mathf.Max(0, Mathf.FloorToInt(minX / chunkSize) - 1);
        int maxChunkX = Mathf.Min(_mapData.TerrainSize.x / chunkSize, Mathf.FloorToInt(maxX / chunkSize) + 1);
        int minChunkZ = Mathf.Max(0, Mathf.FloorToInt(minZ / chunkSize) - 1);
        int maxChunkZ = Mathf.Min(_mapData.TerrainSize.y / chunkSize, Mathf.FloorToInt(maxZ / chunkSize) + 1);
        WorldObjectSpawner spawner = GetResourceSpawner();
        _visibleResources.Clear();
        _visibleResourceData.Clear();
        // 전체 청크 목록을 복사/순회하지 않고 표시 영역의 좌표만 읽는다.
        for (int z = minChunkZ; z <= maxChunkZ; z++)
        for (int x = minChunkX; x <= maxChunkX; x++)
        {
            if (!_mapData.LogicData.TryGetChunk(new Vector2Int(x, z), out ChunkData chunk)
                || chunk?.DisposeDatas == null) continue;
            _watchedResourceChunks.Add(chunk);
            foreach (ResourceMarkerData entry in GetResourceEntries(chunk))
            {
                DisposeData dispose = entry.Dispose;
                if (!ShouldShowResource(entry, chunk, spawner)) continue;
                _visibleResources.Add(dispose);
                _visibleResourceData.Add(entry);
            }
        }

        _removedResources.Clear();
        foreach (DisposeData dispose in _resourceMarkers.Keys)
            if (!_visibleResources.Contains(dispose)) _removedResources.Add(dispose);
        foreach (DisposeData dispose in _removedResources) RemoveResourceMarker(dispose);
        _removedResources.Clear();
        // 이탈한 마커를 먼저 반납하여 같은 갱신에서 새로 진입한 자원에 재사용한다.
        foreach (ResourceMarkerData entry in _visibleResourceData)
            if (!_resourceMarkers.ContainsKey(entry.Dispose)) AddResourceMarker(entry);
        RebuildResourceGraphics();
    }

    private List<ResourceMarkerData> GetResourceEntries(ChunkData chunk)
    {
        if (!_resourceChunkCache.TryGetValue(chunk, out ResourceChunkCache cache))
        {
            cache = new ResourceChunkCache();
            _resourceChunkCache.Add(chunk, cache);
            chunk.OnResourceStateChanged += HandleResourceStateChanged;
        }
        if (ReferenceEquals(cache.Source, chunk.DisposeDatas) && cache.Count == chunk.DisposeDatas.Count)
            return cache.Entries;

        cache.Source = chunk.DisposeDatas;
        cache.Count = cache.Source.Count;
        cache.Entries.Clear();
        foreach (DisposeData dispose in cache.Source)
        {
            if (dispose == null) continue;
            Sprite icon = GetResourceIcon(dispose.prefabName);
            if (icon == null) continue;
            Vector3 position = new Vector3(dispose.tilePosition.x + dispose.localOffset.x,
                0f, dispose.tilePosition.y + dispose.localOffset.y);
            if (position.x < 0f || position.z < 0f || position.x > _mapData.TerrainSize.x
                || position.z > _mapData.TerrainSize.y) continue;
            cache.Entries.Add(new ResourceMarkerData
            {
                Dispose = dispose, Position = position, Icon = icon,
                Normalized = _mapData.NormalizeWorldPosition(position),
                Column = Mathf.FloorToInt(position.x / Mathf.Max(1, _mapData.LogicData.ChunkSize))
            });
        }
        return cache.Entries;
    }

    private static int CompareResourcePositions(DisposeData left, DisposeData right)
    {
        int x = (left.tilePosition.x + left.localOffset.x)
            .CompareTo(right.tilePosition.x + right.localOffset.x);
        if (x != 0) return x;

        int z = (left.tilePosition.y + left.localOffset.y)
            .CompareTo(right.tilePosition.y + right.localOffset.y);
        if (z != 0) return z;

        int id = left.instanceId.CompareTo(right.instanceId);
        return id != 0 ? id : string.CompareOrdinal(left.prefabName, right.prefabName);
    }

    private Sprite GetResourceIcon(string prefabName) => prefabName switch
    {
        "ResourceNode_Branch" => _branchIcon,
        "ResourceNode_Bush" => _bushIcon,
        "ResourceNode_Fir" => _firIcon,
        "ResourceNode_Grass" => _grassIcon,
        "ResourceNode_Rock" => _rockIcon,
        "ResourceNode_Iron" => _ironIcon,
        "ResourceNode_Gold" => _goldIcon,
        "ResourceNode_Ice" => _iceIcon,
        _ => null
    };

    private void CreateFogOverlayLayer()
    {
        if (_mapImage == null || _fogOverlayImage != null) return;
        var fogObject = new GameObject("FogOverlay", typeof(RectTransform), typeof(Canvas), typeof(Image));
        fogObject.layer = _mapImage.gameObject.layer;
        var rect = (RectTransform)fogObject.transform;
        rect.SetParent(_mapImage.Rect, false);
        rect.SetAsLastSibling();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.sizeDelta = Vector2.zero;
        rect.anchoredPosition = Vector2.zero;
        _fogOverlayImage = fogObject.GetComponent<Image>();
        _fogOverlayImage.raycastTarget = false;
        _fogOverlayImage.maskable = true;
        _fogOverlayImage.color = Color.white;
        _fogOverlayImage.enabled = false;
    }

    private void CreateResourceMarkerLayer()
    {
        if (_mapImage == null || _resourceMarkerLayer != null) return;
        _resourceMarkerLayer = new GameObject("ResourceMarkers", typeof(RectTransform)).GetComponent<RectTransform>();
        _resourceMarkerLayer.gameObject.layer = _mapImage.gameObject.layer;
        // 지도와 함께 이동하되 scale은 1로 유지하여 줌에도 아이콘의 픽셀 크기를 고정한다.
        _resourceMarkerLayer.SetParent(_mapImage.Rect, false);
        _resourceMarkerLayer.anchorMin = Vector2.zero;
        _resourceMarkerLayer.anchorMax = Vector2.one;
        _resourceMarkerLayer.sizeDelta = Vector2.zero;
        _resourceMarkerLayer.anchoredPosition = Vector2.zero;
        // 자원 메시의 배치 계산을 매 프레임 움직이는 플레이어/시야각과 분리한다.
        _resourceMarkerLayer.gameObject.AddComponent<Canvas>();
    }

    private void AddResourceMarker(ResourceMarkerData entry)
    {
        _resourceMarkers.Add(entry.Dispose, entry);
        if (!_resourceColumns.TryGetValue(entry.Column, out ResourceColumn column))
        {
            column = new ResourceColumn();
            _resourceColumns.Add(entry.Column, column);
            _resourceGraphicOrderDirty = true;
        }
        column.Entries.Add(entry);
        _dirtyResourceColumns.Add(entry.Column);
    }

    private void RemoveResourceMarker(DisposeData dispose)
    {
        if (!_resourceMarkers.Remove(dispose, out ResourceMarkerData entry)) return;
        _resourceColumns[entry.Column].Entries.Remove(entry);
        _dirtyResourceColumns.Add(entry.Column);
    }

    private UI_ResourceMarkerGraphic RentResourceGraphic()
    {
        UI_ResourceMarkerGraphic graphic = _resourceGraphicPool.Count > 0 ? _resourceGraphicPool.Pop() :
            new GameObject("ResourceMarkerBatch", typeof(RectTransform), typeof(UI_ResourceMarkerGraphic))
                .GetComponent<UI_ResourceMarkerGraphic>();
        graphic.gameObject.layer = _resourceMarkerLayer.gameObject.layer;
        RectTransform rect = graphic.rectTransform;
        if (rect.parent != _resourceMarkerLayer) rect.SetParent(_resourceMarkerLayer, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = Vector2.one * 0.5f;
        rect.anchoredPosition = Vector2.zero;
        graphic.gameObject.SetActive(true);
        return graphic;
    }

    private void ReturnResourceGraphic(UI_ResourceMarkerGraphic graphic)
    {
        graphic.gameObject.SetActive(false);
        graphic.ClearIcons();
        graphic.transform.SetAsLastSibling();
        if (_resourceGraphicPool.Count < _maxPooledResourceGraphics) _resourceGraphicPool.Push(graphic);
        else if (Application.isPlaying) Destroy(graphic.gameObject);
        else DestroyImmediate(graphic.gameObject);
    }

    private void RebuildResourceGraphics()
    {
        foreach (int key in _dirtyResourceColumns)
        {
            ResourceColumn column = _resourceColumns[key];
            column.Entries.Sort(ResourceOrder);
            column.Icons.Clear();
            foreach (ResourceMarkerData entry in column.Entries)
                if (entry.Icon != null && entry.Icon.texture != null)
                    column.Icons.Add(new UI_ResourceMarkerGraphic.Icon(entry.Icon, entry.Normalized));

            int used = 0;
            for (int start = 0; start < column.Icons.Count;)
            {
                Texture texture = column.Icons[start].Sprite.texture;
                int end = start + 1;
                // Atlas 준비 전에도 서로 다른 텍스처를 한 메시로 잘못 그리지 않는다.
                while (end < column.Icons.Count && end - start < UI_ResourceMarkerGraphic.MaxIcons
                    && column.Icons[end].Sprite.texture == texture) end++;
                if (used == column.Graphics.Count)
                {
                    column.Graphics.Add(RentResourceGraphic());
                    _resourceGraphicOrderDirty = true;
                }
                UI_ResourceMarkerGraphic graphic = column.Graphics[used++];
                graphic.SetIcons(column.Icons, start, end - start, texture,
                    _isExpanded ? _expandedResourceIconSize : _compactResourceIconSize);
                graphic.SetOutline(_enableIconOutline, CurrentIconOutlineWidth, _iconOutlineColor);
                start = end;
            }
            for (int i = column.Graphics.Count - 1; i >= used; i--)
            {
                ReturnResourceGraphic(column.Graphics[i]);
                column.Graphics.RemoveAt(i);
                _resourceGraphicOrderDirty = true;
            }
            if (column.Entries.Count == 0) _resourceColumns.Remove(key);
        }
        _dirtyResourceColumns.Clear();
        if (!_resourceGraphicOrderDirty) return;
        int sibling = 0;
        foreach (ResourceColumn column in _resourceColumns.Values)
            foreach (UI_ResourceMarkerGraphic graphic in column.Graphics)
                if (graphic.transform.GetSiblingIndex() != sibling++) graphic.transform.SetSiblingIndex(sibling - 1);
        _resourceGraphicOrderDirty = false;
    }

    private void ClearResourceMarkers()
    {
        foreach (ResourceColumn column in _resourceColumns.Values)
            foreach (UI_ResourceMarkerGraphic graphic in column.Graphics) ReturnResourceGraphic(graphic);
        _resourceColumns.Clear();
        _dirtyResourceColumns.Clear();
        _resourceGraphicOrderDirty = false;
        _resourceAtlasDirty = false;
        _resourceMarkers.Clear();
        _removedResources.Clear();
        _visibleResources.Clear();
        _visibleResourceData.Clear();
        _hasResourceCoverage = false;
        _resourceViewDirty = false;
        _watchedResourceChunks.Clear();
        _dirtyResourceChunks.Clear();
    }

    private float CurrentIconOutlineWidth => _isExpanded ? _expandedIconOutlineWidth : _compactIconOutlineWidth;

    private void CreateStructureMarkerLayer()
    {
        if (_navigation == null || _structureMarkerLayer != null) return;

        var layerObject = new GameObject("StructureMarkers", typeof(RectTransform), typeof(Canvas));
        layerObject.layer = _playerMarker != null ? _playerMarker.gameObject.layer : gameObject.layer;
        _structureMarkerLayer = (RectTransform)layerObject.transform;
        _structureMarkerLayer.SetParent(_navigation.Viewport, false);
        _structureMarkerLayer.anchorMin = Vector2.zero;
        _structureMarkerLayer.anchorMax = Vector2.one;
        _structureMarkerLayer.offsetMin = _structureMarkerLayer.offsetMax = Vector2.zero;
        _structureMarkerLayer.pivot = Vector2.one * 0.5f;
        if (_playerMarker != null)
            _structureMarkerLayer.SetSiblingIndex(_playerMarker.GetSiblingIndex());
    }

    private void HandleStructuresChanged() => _structuresDirty = true;

    private void HandleSpawnerStateChanged(ChunkData chunk) => _structuresDirty = true;

    private bool IsStructureIconInAtlas(SpriteAtlas atlas)
    {
        if (atlas == null) return false;
        return (_bonfireIcon != null && atlas.CanBindTo(_bonfireIcon))
            || (_chestIcon != null && atlas.CanBindTo(_chestIcon))
            || (_cookingPotIcon != null && atlas.CanBindTo(_cookingPotIcon))
            || (_lunarForgeIcon != null && atlas.CanBindTo(_lunarForgeIcon))
            || (_moonGateIcon != null && atlas.CanBindTo(_moonGateIcon))
            || (_refrigeratorIcon != null && atlas.CanBindTo(_refrigeratorIcon))
            || (_workbenchIcon != null && atlas.CanBindTo(_workbenchIcon))
            || (_startSofaIcon != null && atlas.CanBindTo(_startSofaIcon))
            || (_treantMinionSpawnerIcon != null && atlas.CanBindTo(_treantMinionSpawnerIcon))
            || (_treantTreeSpawnerIcon != null && atlas.CanBindTo(_treantTreeSpawnerIcon))
            || (_monsterSpawnerIcon != null && atlas.CanBindTo(_monsterSpawnerIcon));
    }

    private void ClearMonsterSpawnerCache()
    {
        foreach (ChunkData chunk in _spawnerWatchedChunks)
            chunk.OnResourceStateChanged -= HandleSpawnerStateChanged;
        _spawnerWatchedChunks.Clear();
        _monsterSpawnerEntries.Clear();
    }

    private void RebuildMonsterSpawnerCache()
    {
        ClearMonsterSpawnerCache();
        if (_mapData?.LogicData == null) return;

        foreach (ChunkData chunk in _mapData.LogicData.GetAllChunks())
        {
            if (chunk?.DisposeDatas == null) continue;

            bool chunkHasSpawner = false;
            for (int i = 0; i < chunk.DisposeDatas.Count; i++)
            {
                DisposeData dispose = chunk.DisposeDatas[i];
                if (dispose == null || !IsMonsterSpawnerPrefab(dispose.prefabName)) continue;

                Vector3 position = new Vector3(
                    dispose.tilePosition.x + dispose.localOffset.x,
                    0f,
                    dispose.tilePosition.y + dispose.localOffset.y);
                if (position.x < 0f || position.z < 0f
                    || position.x > _mapData.TerrainSize.x || position.z > _mapData.TerrainSize.y)
                    continue;

                _monsterSpawnerEntries.Add(new SpawnerMarkerEntry
                {
                    Dispose = dispose,
                    Chunk = chunk,
                    Position = position,
                    Normalized = _mapData.NormalizeWorldPosition(position)
                });
                chunkHasSpawner = true;
            }

            if (chunkHasSpawner && _spawnerWatchedChunks.Add(chunk))
                chunk.OnResourceStateChanged += HandleSpawnerStateChanged;
        }
    }

    private static bool IsMonsterSpawnerPrefab(string prefabName) =>
        !string.IsNullOrEmpty(prefabName)
        && prefabName.EndsWith("Spawner", System.StringComparison.OrdinalIgnoreCase);

    private Sprite GetMonsterSpawnerIcon(string prefabName)
    {
        if (!string.IsNullOrEmpty(prefabName))
        {
            // 프리팹 이름 접두사가 "Treeant"이므로 Minion 판별을 먼저 수행한다.
            if (prefabName.IndexOf("Minion", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (_treantMinionSpawnerIcon != null) return _treantMinionSpawnerIcon;
            }
            else if (prefabName.IndexOf("TreeAutmn", System.StringComparison.OrdinalIgnoreCase) >= 0
                || prefabName.IndexOf("TreeAutumn", System.StringComparison.OrdinalIgnoreCase) >= 0
                || prefabName.IndexOf("TreeEvergreen", System.StringComparison.OrdinalIgnoreCase) >= 0
                || prefabName.IndexOf("TreeSpawner", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (_treantTreeSpawnerIcon != null) return _treantTreeSpawnerIcon;
            }
        }

        if (_monsterSpawnerIcon != null) return _monsterSpawnerIcon;
        return _treantMinionSpawnerIcon != null ? _treantMinionSpawnerIcon : _treantTreeSpawnerIcon;
    }

    private void CheckMovedPlacedStructures()
    {
        if (_structuresDirty || _mapData?.Sprite == null) return;

        for (int i = 0; i < _trackedPlacedStructures.Count; i++)
        {
            TrackedStructurePosition tracked = _trackedPlacedStructures[i];
            if (tracked.Transform == null || !tracked.Transform.gameObject.activeInHierarchy
                || (tracked.Transform.position - tracked.Position).sqrMagnitude > 0.0001f)
            {
                _structuresDirty = true;
                return;
            }
        }

        if (TryGetStartSofaPosition(out Vector3 sofaPosition))
        {
            if (!_hasLastStartSofaPosition || (sofaPosition - _lastStartSofaPosition).sqrMagnitude > 0.0001f)
                _structuresDirty = true;
        }
        else if (_hasLastStartSofaPosition)
        {
            _structuresDirty = true;
        }
    }

    private void FlushStructureChanges()
    {
        if (!_structuresDirty) return;
        RefreshStructureMarkers();
    }

    private void RefreshStructureGraphicPositions()
    {
        for (int i = 0; i < _activeStructureGraphics.Count; i++)
            _activeStructureGraphics[i]?.RefreshPositions();
    }

    private void RefreshStructureMarkers()
    {
        if (_structureMarkerLayer == null) return;
        _structuresDirty = false;

        if (_mapData?.Sprite == null || _navigation == null)
        {
            ReleaseActiveStructureGraphics();
            _trackedPlacedStructures.Clear();
            _hasLastStartSofaPosition = false;
            return;
        }

        _structureMarkerBuffer.Clear();
        _seenPlacedStructureTransforms.Clear();
        _trackedPlacedStructures.Clear();

        float landmarkSize = _isExpanded ? _expandedLandmarkIconSize : _compactLandmarkIconSize;
        float spawnerSize = _isExpanded ? _expandedSpawnerIconSize : _compactSpawnerIconSize;
        float structureSize = _isExpanded ? _expandedStructureIconSize : _compactStructureIconSize;

        // 0: 몬스터 스포너(집/둥지) — 탐사 완료 영역만 표시하고 파괴/배제 시 숨긴다.
        if (_monsterSpawnerEntries.Count > 0)
        {
            WorldObjectSpawner spawner = _mapData.LogicData != null ? GetResourceSpawner() : null;
            for (int i = 0; i < _monsterSpawnerEntries.Count; i++)
            {
                SpawnerMarkerEntry entry = _monsterSpawnerEntries[i];
                if (!_mapData.IsNormalizedPositionExplored(entry.Normalized)) continue;
                if (entry.Chunk.IsObjectDestroyed(entry.Dispose.instanceId)) continue;
                if (spawner != null && spawner.IsSpawnExcluded(entry.Dispose.instanceId)) continue;
                if (_mapData.LogicData != null
                    && (WorldSpawnArea.Contains(_mapData.LogicData, entry.Position)
                        || WorldTeleportPlacement.Contains(_mapData.LogicData, entry.Position)))
                    continue;

                Sprite spawnerIcon = GetMonsterSpawnerIcon(entry.Dispose.prefabName);
                if (spawnerIcon == null || spawnerIcon.texture == null) continue;

                Color32 tint = ApplyBrightness(_monsterSpawnerColor, _mapData.GetMarkerBrightness(entry.Normalized));
                _structureMarkerBuffer.Add(new StructureMarkerEntry
                {
                    LayerBucket = 0,
                    Texture = spawnerIcon.texture,
                    SortX = entry.Position.x,
                    SortZ = entry.Position.z,
                    Icon = new UI_StructureMarkerGraphic.Icon(spawnerIcon, entry.Normalized, spawnerSize, tint)
                });
            }
        }

        // 1: 시작 제단(StartSofa)
        if (TryGetStartSofaPosition(out Vector3 sofaPosition))
        {
            _lastStartSofaPosition = sofaPosition;
            _hasLastStartSofaPosition = true;

            if (_startSofaIcon != null && _startSofaIcon.texture != null
                && (!_hideMarkerOutsideWorld || !IsOutsideWorld(sofaPosition)))
            {
                Vector2 normalized = _mapData.NormalizeWorldPosition(sofaPosition);
                if (_mapData.IsNormalizedPositionExplored(normalized))
                {
                    float brightness = Mathf.Max(0.75f, _mapData.GetMarkerBrightness(normalized));
                    Color32 tint = ApplyBrightness(_startSofaColor, brightness);
                    _structureMarkerBuffer.Add(new StructureMarkerEntry
                    {
                        LayerBucket = 1,
                        Texture = _startSofaIcon.texture,
                        SortX = sofaPosition.x,
                        SortZ = sofaPosition.z,
                        Icon = new UI_StructureMarkerGraphic.Icon(_startSofaIcon, normalized, landmarkSize, tint)
                    });
                }
            }
        }
        else
        {
            _hasLastStartSofaPosition = false;
        }

        // 2: 플레이어 설치 구조물(싱글·멀티 공통) — 고스트 미리보기는 PlacedStructure/PersistentStructure에 등록되지 않는다.
        IReadOnlyList<PlacedStructure> placedList = PlacedStructure.All;
        for (int i = 0; i < placedList.Count; i++)
        {
            PlacedStructure placed = placedList[i];
            if (placed == null || !placed.gameObject.activeInHierarchy) continue;

            Transform tr = placed.transform;
            if (!_seenPlacedStructureTransforms.Add(tr)) continue;
            AddPlacedStructureMarker(tr, placed.ItemKey, structureSize);
        }

        foreach (PersistentStructure persistent in PersistentStructure.All)
        {
            if (persistent == null || !persistent.gameObject.activeInHierarchy) continue;

            Transform tr = persistent.transform;
            if (!_seenPlacedStructureTransforms.Add(tr)) continue;
            AddPlacedStructureMarker(
                tr,
                persistent.SourceItem != null ? persistent.SourceItem.name : null,
                structureSize,
                persistent.SourceItem);
        }

        ReleaseActiveStructureGraphics();
        if (_structureMarkerBuffer.Count == 0) return;

        _structureMarkerBuffer.Sort(StructureOrder);
        float outlineWidth = CurrentIconOutlineWidth;
        int count = _structureMarkerBuffer.Count;
        for (int start = 0; start < count;)
        {
            int bucket = _structureMarkerBuffer[start].LayerBucket;
            Texture texture = _structureMarkerBuffer[start].Texture;
            int end = start + 1;
            while (end < count
                && end - start < UI_StructureMarkerGraphic.MaxIcons
                && _structureMarkerBuffer[end].LayerBucket == bucket
                && _structureMarkerBuffer[end].Texture == texture)
            {
                end++;
            }

            _structureBatchBuffer.Clear();
            for (int i = start; i < end; i++)
                _structureBatchBuffer.Add(_structureMarkerBuffer[i].Icon);

            UI_StructureMarkerGraphic graphic = RentStructureGraphic();
            graphic.SetIcons(
                _navigation,
                texture,
                _structureBatchBuffer,
                _enableIconOutline,
                outlineWidth,
                _iconOutlineColor);
            start = end;
        }
    }

    private bool TryGetStartSofaPosition(out Vector3 position)
    {
        WorldGenManager world = WorldGenManager.Instance;
        if (world != null && world.SpawnSofa != null && world.SpawnSofa.gameObject.activeInHierarchy
            && (_mapData.LogicData == null || world.CurrentLogicData == _mapData.LogicData))
        {
            position = world.SpawnSofa.transform.position;
            return true;
        }

        if (_mapData.LogicData != null && _mapData.LogicData.SpawnTile.x >= 0 && _mapData.LogicData.SpawnTile.y >= 0)
        {
            position = new Vector3(_mapData.LogicData.SpawnTile.x, 0f, _mapData.LogicData.SpawnTile.y);
            return true;
        }

        position = Vector3.zero;
        return false;
    }

    private void AddPlacedStructureMarker(
        Transform structureTransform,
        string itemKey,
        float structureSize,
        ItemDataSO sourceItem = null)
    {
        Vector3 position = structureTransform.position;
        _trackedPlacedStructures.Add(new TrackedStructurePosition
        {
            Transform = structureTransform,
            Position = position
        });

        if (_hideMarkerOutsideWorld && IsOutsideWorld(position)) return;

        Sprite icon = ResolvePlacedStructureIcon(structureTransform, itemKey, sourceItem);
        if (icon == null || icon.texture == null) return;

        Vector2 normalized = _mapData.NormalizeWorldPosition(position);
        float brightness = Mathf.Max(0.75f, _mapData.GetMarkerBrightness(normalized));
        Color32 tint = ApplyBrightness(Color.white, brightness);
        _structureMarkerBuffer.Add(new StructureMarkerEntry
        {
            LayerBucket = 2,
            Texture = icon.texture,
            SortX = position.x,
            SortZ = position.z,
            Icon = new UI_StructureMarkerGraphic.Icon(icon, normalized, structureSize, tint)
        });
    }

    private Sprite ResolvePlacedStructureIcon(Transform structureTransform, string itemKey, ItemDataSO sourceItem)
    {
        Sprite icon = GetStructureIconByKey(itemKey);
        if (icon != null) return icon;

        if (structureTransform.GetComponentInChildren<Bonfire>(true) != null) return _bonfireIcon;
        if (structureTransform.GetComponentInChildren<Refrigerator>(true) != null) return _refrigeratorIcon;
        if (structureTransform.GetComponentInChildren<CookingPot>(true) != null) return _cookingPotIcon;
        if (structureTransform.GetComponentInChildren<Chest>(true) != null) return _chestIcon;
        if (structureTransform.GetComponentInChildren<LunarForge>(true) != null) return _lunarForgeIcon;
        if (structureTransform.GetComponentInChildren<Workbench>(true) != null) return _workbenchIcon;
        if (structureTransform.GetComponentInChildren<MoonGate>(true) != null) return _moonGateIcon;

        if (sourceItem != null && sourceItem.icon != null) return sourceItem.icon;

        PersistentStructure persistent = structureTransform.GetComponentInParent<PersistentStructure>();
        return persistent?.SourceItem != null ? persistent.SourceItem.icon : null;
    }

    private Sprite GetStructureIconByKey(string itemKey)
    {
        if (string.IsNullOrEmpty(itemKey)) return null;
        return itemKey switch
        {
            "Tool_Bonfire" => _bonfireIcon,
            "Tool_Chest" => _chestIcon,
            "Tool_CookingPot" => _cookingPotIcon,
            "Tool_LunarForge" => _lunarForgeIcon,
            "Tool_MoonGate" => _moonGateIcon,
            "Tool_Refrigerator" => _refrigeratorIcon,
            "Tool_Workbench" => _workbenchIcon,
            _ => null
        };
    }

    private UI_StructureMarkerGraphic RentStructureGraphic()
    {
        UI_StructureMarkerGraphic graphic = _structureGraphicPool.Count > 0
            ? _structureGraphicPool.Pop()
            : new GameObject("StructureMarkerBatch", typeof(RectTransform), typeof(UI_StructureMarkerGraphic))
                .GetComponent<UI_StructureMarkerGraphic>();

        graphic.gameObject.layer = _structureMarkerLayer.gameObject.layer;
        RectTransform rect = graphic.rectTransform;
        if (rect.parent != _structureMarkerLayer) rect.SetParent(_structureMarkerLayer, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.pivot = Vector2.one * 0.5f;
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
        graphic.gameObject.SetActive(true);
        rect.SetAsLastSibling();
        _activeStructureGraphics.Add(graphic);
        return graphic;
    }

    private void ReturnStructureGraphic(UI_StructureMarkerGraphic graphic)
    {
        if (graphic == null) return;
        graphic.gameObject.SetActive(false);
        graphic.ClearIcons();
        graphic.transform.SetAsLastSibling();
        int poolCap = Mathf.Max(8, _maxPooledResourceGraphics);
        if (_structureGraphicPool.Count < poolCap) _structureGraphicPool.Push(graphic);
        else if (Application.isPlaying) Destroy(graphic.gameObject);
        else DestroyImmediate(graphic.gameObject);
    }

    private void ReleaseActiveStructureGraphics()
    {
        for (int i = 0; i < _activeStructureGraphics.Count; i++)
            ReturnStructureGraphic(_activeStructureGraphics[i]);
        _activeStructureGraphics.Clear();
    }

    private void ClearStructureMarkers()
    {
        ReleaseActiveStructureGraphics();
        _structureMarkerBuffer.Clear();
        _structureBatchBuffer.Clear();
        _seenPlacedStructureTransforms.Clear();
        _trackedPlacedStructures.Clear();
        _structuresDirty = false;
        _hasLastStartSofaPosition = false;
    }

    private bool IsOutsideWorld(Vector3 position) =>
        _mapData == null || position.x < 0f || position.z < 0f
        || position.x > _mapData.TerrainSize.x || position.z > _mapData.TerrainSize.y;

    private static int CompareStructureEntries(StructureMarkerEntry left, StructureMarkerEntry right)
    {
        int layerCompare = left.LayerBucket.CompareTo(right.LayerBucket);
        if (layerCompare != 0) return layerCompare;

        int leftTex = left.Texture != null ? left.Texture.GetInstanceID() : 0;
        int rightTex = right.Texture != null ? right.Texture.GetInstanceID() : 0;
        int texCompare = leftTex.CompareTo(rightTex);
        if (texCompare != 0) return texCompare;

        int xCompare = left.SortX.CompareTo(right.SortX);
        if (xCompare != 0) return xCompare;

        return left.SortZ.CompareTo(right.SortZ);
    }

    private static Color32 ApplyBrightness(Color32 color, float brightness)
    {
        if (brightness >= 0.999f) return color;
        return new Color32(
            (byte)Mathf.Clamp(Mathf.RoundToInt(color.r * brightness), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(color.g * brightness), 0, 255),
            (byte)Mathf.Clamp(Mathf.RoundToInt(color.b * brightness), 0, 255),
            color.a);
    }

    private void UpdatePlayerMarkerRotation()
    {
        if (!_rotatePlayerMarker || !isActiveAndEnabled || _target == null
            || _playerMarker == null || !_playerMarker.gameObject.activeInHierarchy) return;

        Camera viewCamera = Camera.main;
        Vector3 forward = viewCamera != null ? viewCamera.transform.forward : _target.forward;
        // 지도 위쪽은 월드 +Z다. 상하 시선은 제외하고 수직을 바라볼 때는 마지막 방향을 유지한다.
        Vector2 heading = new Vector2(forward.x, forward.z);
        if (heading.sqrMagnitude < 0.000001f) return;

        float yaw = Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg;
        _playerMarker.localRotation = Quaternion.Euler(0f, 0f, -yaw);
    }
}
