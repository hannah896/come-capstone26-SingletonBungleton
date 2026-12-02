using Cysharp.Threading.Tasks;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
public class ObjectDisposer : IGraphPipelineStage
{
    private const float DIAGONAL_TILE_DISTANCE = 1.41421356f;

    private WorldSettings _worldSettings;
    private DisposeSettings _disposeSettings;
    private WorldDisposeData _disposeData;
    private WorldLogicData _logicData;
    private CancellationToken _ct;

    private System.Random _prng;
    private float _maxRisePerUnit;
    private int _placementSequence;
    private System.Diagnostics.Stopwatch _stopwatch = new System.Diagnostics.Stopwatch();

    public void Initialize(WorldSettings settings)
    {
        _worldSettings = settings;
        _disposeSettings = _worldSettings.DisposeSettings;
        _prng = new System.Random(_worldSettings.WorldSeed + (int)WorldSeedChannel.ObjectDisposer);
        float maxSlopeDegrees = Mathf.Clamp(_disposeSettings.maxObjectSlopeDegrees, 0f, 90f);
        _maxRisePerUnit = maxSlopeDegrees >= 90f
            ? float.PositiveInfinity
            : Mathf.Tan(maxSlopeDegrees * Mathf.Deg2Rad);

        _placementSequence = 0;
        // Sequence is reset for each world-generation request.
    }

    public async UniTask ExecuteAsync(WorldGenContext ctx, CancellationToken ct)
    {
        _disposeData = ctx.DisposeData;
        _logicData = ctx.LogicData;
        _ct = ct;
        List<Node> nodes = ctx.GraphData?.Nodes;

        _placementSequence = ctx.DisposeData.DisposeDatas.Count;

        if (nodes == null) return;

        _stopwatch.Restart();

        foreach (Node node in nodes)
        {
            _ct.ThrowIfCancellationRequested();

            await PlaceObjectForNodeAsync(node);

            if (_stopwatch.ElapsedMilliseconds > 10)
            {
                await UniTask.Yield(_ct);
                _stopwatch.Restart();
            }
        }
    }

    private async UniTask PlaceObjectForNodeAsync(Node node)
    {
        if (node == null || node.RegionData == null || node.OwnedTiles == null || node.OwnedTiles.Count == 0)
            return;

        DisposeRuleSet ruleSet = node.RegionData.RegionDisposeRule;
        if (ruleSet == null || ruleSet.ObjectRules == null || ruleSet.ObjectRules.Count == 0)
            return;

        foreach (DensityDisposeRule rule in ruleSet.ObjectRules)
        {
            _ct.ThrowIfCancellationRequested();

            if (rule == null) continue;

            string prefabKey = rule.prefabKey;
            float density = Mathf.Clamp01(rule.density);
            if (string.IsNullOrEmpty(prefabKey) || density <= 0f) continue;

            List<Vector2Int> poissonPoints = await PointSampler.GeneratePoissonPointsAsync(
                node.OwnedTiles,
                node.OwnedTiles.Count,
                _disposeSettings.minObjectDistance,
                _disposeSettings.maxSamplingAttempts,
                _prng,
                _ct);

            // 급경사 후보를 제외한 뒤 밀도를 계산해 평탄한 후보에만 배치한다.
            poissonPoints.RemoveAll(tile => !IsSlopeAllowed(tile));
            int targetCount = GetTargetCount(poissonPoints.Count, density);
            int placedCount = 0;
            while (placedCount < targetCount && poissonPoints.Count > 0)
            {
                _ct.ThrowIfCancellationRequested();

                Vector2Int tile = TakeRandomPosition(poissonPoints);
                if (!IsOccupied(tile))
                {
                    PlaceAndOccupy(prefabKey, tile);
                    placedCount++;
                }
            }
        }
    }

    private bool IsOccupied(Vector2Int pos)
    {
        if (_logicData == null || _logicData.OccupiedWorld == null) return false;
        if (pos.x < 0 || pos.x >= _logicData.TerrainSize.x || pos.y < 0 || pos.y >= _logicData.TerrainSize.y)
            return true;

        return _logicData.OccupiedWorld[pos.x, pos.y];
    }

    private bool IsSlopeAllowed(Vector2Int pos)
    {
        if (_logicData?.HeightWorld == null) return false;

        int width = _logicData.TerrainSize.x;
        int height = _logicData.TerrainSize.y;
        if (pos.x < 0 || pos.x >= width || pos.y < 0 || pos.y >= height) return false;

        float[,] heights = _logicData.HeightWorld;
        float centerHeight = heights[pos.x, pos.y];
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0) continue;

                int nx = pos.x + dx;
                int ny = pos.y + dy;
                if (nx < 0 || nx >= width || ny < 0 || ny >= height) continue;

                float distance = dx != 0 && dy != 0 ? DIAGONAL_TILE_DISTANCE : 1f;
                if (Mathf.Abs(heights[nx, ny] - centerHeight) > _maxRisePerUnit * distance)
                    return false;
            }
        }

        return true;
    }

    private void PlaceAndOccupy(string prefabKey, Vector2Int tile)
    {
        AddPlacement(prefabKey, tile);

        float radius = Mathf.Max(0f, _disposeSettings.minObjectDistance);
        MarkOccupied(tile, radius);
    }

    private void MarkOccupied(Vector2Int center, float radius)
    {
        if (_logicData == null || _logicData.OccupiedWorld == null) return;

        int radiusCeil = Mathf.CeilToInt(radius);
        float sqrRadius = radius * radius;

        int minX = Mathf.Max(0, center.x - radiusCeil);
        int maxX = Mathf.Min(_logicData.TerrainSize.x - 1, center.x + radiusCeil);
        int minY = Mathf.Max(0, center.y - radiusCeil);
        int maxY = Mathf.Min(_logicData.TerrainSize.y - 1, center.y + radiusCeil);

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                float dx = x - center.x;
                float dy = y - center.y;
                if ((dx * dx) + (dy * dy) <= sqrRadius)
                {
                    _logicData.OccupiedWorld[x, y] = true;
                }
            }
        }
    }

    private int GetTargetCount(int availableCount, float density)
    {
        return Mathf.Clamp(Mathf.RoundToInt(availableCount * density), 0, availableCount);
    }

    private Vector2Int TakeRandomPosition(List<Vector2Int> positions)
    {
        int index = _prng.Next(0, positions.Count);
        Vector2Int position = positions[index];
        positions[index] = positions[positions.Count - 1];
        positions.RemoveAt(positions.Count - 1);
        return position;
    }


    private void AddPlacement(string prefabKey, Vector2Int tile)
    {
        // 배치 아이디 생성
        int instanceId = CreatePlacementId(prefabKey, tile);

        DisposeData placement = new DisposeData
        {
            instanceId = instanceId,
            prefabName = prefabKey,
            tilePosition = tile,
            rotation = Quaternion.Euler(0f, (float)_prng.NextDouble() * 360f, 0f),
            scale = Vector3.one * (0.8f + (float)_prng.NextDouble() * 0.4f),
        };

        _disposeData.DisposeDatas.Add(placement);
        _disposeData.ObjectDisposes.Add(placement);
    }

    private int CreatePlacementId(string prefabKey, Vector2Int tile)
    {
        int prefabHash = ComputeStableStringHash(prefabKey);

        unchecked
        {
            int hash = 17;
            hash = (hash * 31) + _worldSettings.WorldSeed;
            hash = (hash * 31) + prefabHash;
            hash = (hash * 31) + tile.x;
            hash = (hash * 31) + tile.y;
            hash = (hash * 31) + _placementSequence++;
            if (hash == 0) hash = 1;
            return hash;
        }
    }

    private int ComputeStableStringHash(string value)
    {
        if (string.IsNullOrEmpty(value)) return 0;

        unchecked
        {
            int hash = 23;
            for (int i = 0; i < value.Length; i++)
            {
                hash = (hash * 31) + value[i];
            }
            return hash;
        }
    }
}
