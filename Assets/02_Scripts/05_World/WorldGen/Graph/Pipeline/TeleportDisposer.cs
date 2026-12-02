using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

/// <summary>기존 배치의 난수열/ID를 바꾸지 않고 마지막에 지형 텔레포트를 추가합니다.</summary>
public sealed class TeleportDisposer : IGraphPipelineStage
{
    private WorldSettings _settings;
    private WorldLogicData _logic;
    private WorldGraphData _graph;
    private System.Random _random;
    private readonly HashSet<int> _ids = new();
    private readonly Dictionary<Vector2Int, (Vector2Int tile, Vector2Int arrival)> _pads = new();
    private int[,] _branchDistance;
    private readonly Dictionary<int, int> _branchThresholds = new();
    private static readonly Vector2Int[] Directions = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

    public void Initialize(WorldSettings settings) => _settings = settings;

    public async UniTask ExecuteAsync(WorldGenContext ctx, CancellationToken ct)
    {
        _logic = ctx.LogicData;
        _graph = ctx.GraphData;
        _logic.Teleports.Clear();
        _pads.Clear();
        _branchThresholds.Clear();
        _branchDistance = new int[_logic.TerrainSize.x, _logic.TerrainSize.y];
        _ids.Clear();
        foreach (var dispose in ctx.DisposeData.DisposeDatas) _ids.Add(dispose.instanceId);
        foreach (var monster in ctx.DisposeData.InitialMonsterPlacements) _ids.Add(monster.id);
        _random = new System.Random(unchecked(_settings.WorldSeed + 811));
        _settings.TeleportSettings ??= new WorldTeleportSettings();

        // Highlands/Mesa 계열 노드는 그래프(NodeConnection)로 연결된 모든 인접 지역과 양방향 텔레포트로 연결합니다.
        var nodeIndices = new Dictionary<Node, int>(_graph.Nodes.Count);
        for (int i = 0; i < _graph.Nodes.Count; i++)
            if (_graph.Nodes[i] != null) nodeIndices[_graph.Nodes[i]] = i;

        var highlandEdges = new List<(int a, int b)>();
        var seenEdges = new HashSet<(int, int)>();
        foreach (var conn in _graph.NodeConnections)
        {
            if (conn == null || conn.ParentNode == null || conn.ChildNode == null) continue;
            if (!nodeIndices.TryGetValue(conn.ParentNode, out int pIdx) ||
                !nodeIndices.TryGetValue(conn.ChildNode, out int cIdx) || pIdx == cIdx) continue;
            if (conn.ParentNode.OwnedTiles == null || conn.ParentNode.OwnedTiles.Count == 0 ||
                conn.ChildNode.OwnedTiles == null || conn.ChildNode.OwnedTiles.Count == 0) continue;
            if (!IsHighlands(conn.ParentNode) && !IsHighlands(conn.ChildNode)) continue;
            int aIdx = Math.Min(pIdx, cIdx);
            int bIdx = Math.Max(pIdx, cIdx);
            if (seenEdges.Add((aIdx, bIdx))) highlandEdges.Add((aIdx, bIdx));
        }
        highlandEdges.Sort((x, y) => x.a != y.a ? x.a.CompareTo(y.a) : x.b.CompareTo(y.b));

        var highlandCache = new Dictionary<int, (HashSet<Vector2Int> top, HashSet<Vector2Int> component)>();
        var approachCache = new Dictionary<int, HashSet<Vector2Int>>();
        var placedHighlandNodes = new HashSet<int>();
        foreach (var (aIdx, bIdx) in highlandEdges)
        {
            ct.ThrowIfCancellationRequested();
            Node nodeA = _graph.Nodes[aIdx];
            Node nodeB = _graph.Nodes[bIdx];
            if (!TryFindHighlandsEdgeEndpointPad(aIdx, nodeB.Position, highlandCache, approachCache, out var padA, out var arrivalA) ||
                !TryFindHighlandsEdgeEndpointPad(bIdx, nodeA.Position, highlandCache, approachCache, out var padB, out var arrivalB))
            {
                throw new InvalidOperationException(
                    $"Highlands 연결({RegionLabel(nodeA, aIdx)} <-> {RegionLabel(nodeB, bIdx)})에 필수 텔레포트 발판을 확보하지 못했습니다.");
            }
            AddPair(aIdx, padA, arrivalA, bIdx, padB, arrivalB, true);
            if (IsHighlands(nodeA)) placedHighlandNodes.Add(aIdx);
            if (IsHighlands(nodeB)) placedHighlandNodes.Add(bIdx);
            await UniTask.Yield(ct);
        }

        for (int i = 0; i < _graph.Nodes.Count; i++)
        {
            Node node = _graph.Nodes[i];
            if (IsHighlands(node) && node.OwnedTiles != null && node.OwnedTiles.Count > 0 && !placedHighlandNodes.Contains(i))
            {
                throw new InvalidOperationException(
                    $"Highlands({RegionLabel(node, i)})에 연결된 그래프 간선이 없어 텔레포터를 배치하지 못했습니다.");
            }
        }

        var ends = _graph.Nodes.Where(n => n.Depth > 1 && !IsHighlands(n) &&
            !_graph.NodeConnections.Any(c => c.ParentNode == n && c.ChildNode.Depth != n.Depth))
            .Select(n => _graph.Nodes.IndexOf(n)).OrderBy(i => i).ToList();
        var shores = ends.ToDictionary(i => i, _ => new List<Vector2Int>());
        var entries = ends.ToDictionary(i => i, _ => new List<Vector2Int>());
        var parents = ends.ToDictionary(i => i, i => _graph.Nodes.IndexOf(_graph.GetParentNode(_graph.Nodes[i])));
        var touching = new HashSet<(int, int)>();
        for (int x = 0; x < _logic.TerrainSize.x; x++)
        {
            for (int y = 0; y < _logic.TerrainSize.y; y++)
            {
                int owner = _logic.GetRegionAt(x, y);
                if (owner < 0) continue;
                bool coastal = false;
                bool entry = false;
                foreach (Vector2Int direction in Directions)
                {
                    int neighbor = _logic.GetRegionAt(x + direction.x, y + direction.y);
                    if (neighbor == TerritoryBuilder.OCEAN_MARKER && Inside(x + direction.x, y + direction.y)) coastal = true;
                    if (neighbor >= 0 && neighbor != owner) touching.Add((Math.Min(owner, neighbor), Math.Max(owner, neighbor)));
                    if (neighbor >= 0 && parents.TryGetValue(owner, out int parent) && neighbor == parent) entry = true;
                }
                if (coastal && shores.TryGetValue(owner, out var shore)) shore.Add(new Vector2Int(x, y));
                if (entry) entries[owner].Add(new Vector2Int(x, y));
            }
            if (x % 32 == 0) await UniTask.Yield(ct);
        }
        foreach (int region in ends)
        {
            await MeasureBranchDepthAsync(region, parents[region], entries[region], ct);
            shores[region].RemoveAll(tile => !IsDeepInBranch(region, tile));
        }

        var candidates = new List<Link>();
        for (int i = 0; i < ends.Count; i++)
        {
            for (int j = i + 1; j < ends.Count; j++)
            {
                int a = ends[i], b = ends[j];
                if (touching.Contains((a, b)) || shores[a].Count == 0 || shores[b].Count == 0) continue;
                float maxDistance = Mathf.Max(1f, _settings.TeleportSettings.shortcutMaxDistance);
                Link link = new() { a = a, b = b, distance = maxDistance * maxDistance };
                // 충분히 진입한 해안 중 거리 범위와 바다 경로를 만족하는 최근접 쌍만 탐색합니다.
                var tree = CoastTree.Build(shores[b].ToArray(), 0);
                int work = 0;
                foreach (var coast in shores[a])
                {
                    tree.Find(coast, this, ref link);
                    if (++work % 128 == 0) await UniTask.Yield(ct);
                }
                if (link.found) candidates.Add(link);
            }
        }
        candidates.Sort((a, b) => a.distance != b.distance ? a.distance.CompareTo(b.distance) :
            a.a != b.a ? a.a.CompareTo(b.a) : a.b.CompareTo(b.b));
        var counts = ends.ToDictionary(i => i, _ => 0);
        foreach (Link link in candidates)
        {
            ct.ThrowIfCancellationRequested();
            if (counts[link.a] >= 2 || counts[link.b] >= 2) continue;
            // 앞선 연결과 겹칠 경우 같은 해안 근처에서 별도 발판을 확보합니다.
            if (!TryNearPad(link.a, link.coastA, out var a, out var aa) ||
                !TryNearPad(link.b, link.coastB, out var b, out var ba)) continue;
            if (!WithinShortcutRange((a - b).sqrMagnitude)) continue;
            AddPair(link.a, a, aa, link.b, b, ba, false);
            counts[link.a]++;
            counts[link.b]++;
        }

        WorldTeleportPlacement.Validate(_logic.Teleports, _logic);
        foreach (var entry in _logic.Teleports)
        {
            DisposeData dispose = entry.CreateDispose();
            ctx.DisposeData.DisposeDatas.Add(dispose);
            ctx.DisposeData.ObjectDisposes.Add(dispose);
        }
        Debug.Log($"[Teleport] Highlands {(_logic.Teleports.Count(p => p.highlands) / 2)}쌍, 숏컷 {_logic.Teleports.Count(p => !p.highlands) / 2}쌍 배치");
    }

    private static bool IsHighlands(Node n) =>
        n != null && (n.BiomeData != null && n.BiomeData.BiomeType == BiomeType.Highlands ||
                      n.RegionData != null && (n.RegionData.LandformType == LandformType.Highlands ||
                                               n.RegionData.BaseHeightLevel >= HeightLevel.Mesa));
    private bool Inside(int x, int y) => x >= 0 && y >= 0 && x < _logic.TerrainSize.x && y < _logic.TerrainSize.y;

    private static string RegionLabel(Node node, int index) =>
        node != null && node.RegionData != null ? node.RegionData.RegionName : index.ToString();

    private bool TryFindHighlandsEdgeEndpointPad(
        int regionIndex,
        Vector2 towardsPosition,
        Dictionary<int, (HashSet<Vector2Int> top, HashSet<Vector2Int> component)> highlandCache,
        Dictionary<int, HashSet<Vector2Int>> approachCache,
        out Vector2Int tile,
        out Vector2Int arrival)
    {
        Node node = _graph.Nodes[regionIndex];
        if (IsHighlands(node))
        {
            if (!highlandCache.TryGetValue(regionIndex, out var cached))
            {
                var top = BuildHighlandsPlateauWalkableSet(regionIndex, out var component);
                cached = (top, component);
                highlandCache[regionIndex] = cached;
            }

            if (TryFindPad(regionIndex, towardsPosition, cached.top, 4, 2, out tile, out arrival))
                return true;
            if (cached.component.Count > cached.top.Count)
                return TryFindPad(regionIndex, towardsPosition, cached.component, 2, 1, out tile, out arrival);
            return false;
        }

        if (!approachCache.TryGetValue(regionIndex, out var walkableSet))
        {
            var connectedNonHighlands = new HashSet<int>();
            foreach (var conn in _graph.NodeConnections)
            {
                if (conn == null) continue;
                Node neighbor = conn.ParentNode == node ? conn.ChildNode :
                    conn.ChildNode == node ? conn.ParentNode : null;
                if (neighbor == null || IsHighlands(neighbor)) continue;
                int neighborIdx = _graph.Nodes.IndexOf(neighbor);
                if (neighborIdx >= 0 && neighborIdx != regionIndex) connectedNonHighlands.Add(neighborIdx);
            }
            walkableSet = BuildApproachWalkableSet(regionIndex, connectedNonHighlands);
            approachCache[regionIndex] = walkableSet;
        }

        return TryFindPad(regionIndex, towardsPosition, walkableSet, 3, 2, out tile, out arrival);
    }

    private async UniTask MeasureBranchDepthAsync(int region, int parent, List<Vector2Int> entries, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // 실제 육상 연결부를 입구로 사용합니다. 떨어진 섬은 부모에 가장 가까운 소유 타일부터 측정합니다.
        if (entries.Count == 0)
        {
            Vector3 spawn = WorldSpawnArea.GetCenter(_logic);
            Vector2 origin = parent >= 0 ? _graph.Nodes[parent].Position : new Vector2(spawn.x, spawn.z);
            float best = float.PositiveInfinity;
            Vector2Int closest = default;
            foreach (var tile in _graph.Nodes[region].OwnedTiles)
            {
                if (_logic.GetRegionAt(tile.x, tile.y) != region) continue;
                float distance = ((Vector2)tile - origin).sqrMagnitude;
                if (distance >= best) continue;
                best = distance; closest = tile;
            }
            if (!float.IsPositiveInfinity(best)) entries.Add(closest);
        }
        var queue = new Queue<Vector2Int>();
        foreach (var tile in entries)
        {
            _branchDistance[tile.x, tile.y] = 1;
            queue.Enqueue(tile);
        }
        int maximum = 1, work = 0;
        while (queue.Count > 0)
        {
            Vector2Int tile = queue.Dequeue();
            int nextDistance = _branchDistance[tile.x, tile.y] + 1;
            foreach (var direction in Directions)
            {
                Vector2Int next = tile + direction;
                if (_logic.GetRegionAt(next.x, next.y) != region || _branchDistance[next.x, next.y] != 0) continue;
                _branchDistance[next.x, next.y] = nextDistance;
                maximum = Math.Max(maximum, nextDistance);
                queue.Enqueue(next);
            }
            if (++work % 4096 == 0) await UniTask.Yield(ct);
        }
        _branchThresholds[region] = 1 + Mathf.CeilToInt((maximum - 1) *
            Mathf.Clamp01(_settings.TeleportSettings.shortcutMinBranchProgress));
    }

    private bool IsDeepInBranch(int region, Vector2Int tile) =>
        Inside(tile.x, tile.y) && _branchDistance[tile.x, tile.y] >= _branchThresholds[region];

    private bool WithinShortcutRange(float squaredDistance)
    {
        float min = Mathf.Max(1f, _settings.TeleportSettings.shortcutMinSeaDistance);
        float max = Mathf.Max(1f, _settings.TeleportSettings.shortcutMaxDistance);
        return squaredDistance >= min * min && squaredDistance <= max * max;
    }

    private const float DiagonalStepLength = 1.41421356f;

    private float MaxSlopeRise() => Mathf.Tan(Mathf.Clamp(_settings.TeleportSettings.maxSlope, 0f, 89f) * Mathf.Deg2Rad);

    // 텔레포터 착지 허용 경사(normal.y >= 0.65 ≈ 49.5도)와 플레이어 등반 한계보다 여유 있게 45도로 상한을 둔다.
    private float WalkableStepRise() =>
        Mathf.Max(0.25f, Mathf.Tan(Mathf.Min(Mathf.Clamp(_settings.TeleportSettings.maxSlope, 0f, 89f), 45f) * Mathf.Deg2Rad));

    private bool IsStepWalkable(Vector2Int a, Vector2Int b, float maxCardinalRise)
    {
        float factor = (a.x != b.x && a.y != b.y) ? DiagonalStepLength : 1f;
        return Mathf.Abs(_logic.HeightWorld[a.x, a.y] - _logic.HeightWorld[b.x, b.y]) <= maxCardinalRise * factor;
    }

    private float LocalMaxSlope(int region, Vector2Int tile)
    {
        float center = _logic.HeightWorld[tile.x, tile.y];
        float maxSlope = 0f;
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                int nx = tile.x + dx;
                int ny = tile.y + dy;
                if (_logic.GetRegionAt(nx, ny) != region) continue;
                float dist = (dx != 0 && dy != 0) ? DiagonalStepLength : 1f;
                float slope = Mathf.Abs(_logic.HeightWorld[nx, ny] - center) / dist;
                if (slope > maxSlope) maxSlope = slope;
            }
        }
        return maxSlope;
    }

    private bool Flat(int region, Vector2Int tile, int radius)
    {
        if (!Inside(tile.x, tile.y)) return false;
        float height = _logic.HeightWorld[tile.x, tile.y];
        float rise = MaxSlopeRise();
        for (int x = -radius; x <= radius; x++)
        {
            for (int y = -radius; y <= radius; y++)
            {
                int tx = tile.x + x;
                int ty = tile.y + y;
                if (_logic.GetRegionAt(tx, ty) != region) return false;
                if (Mathf.Abs(_logic.HeightWorld[tx, ty] - height) >
                    Mathf.Max(0.25f, rise * new Vector2(x, y).magnitude)) return false;
            }
        }

        // 중심 대비 높이차만 보면 반경 내 인접 타일끼리의 급단차를 놓칠 수 있어 인접 경사를 함께 검사한다.
        float stepRise = Mathf.Max(0.25f, rise);
        float diagRise = stepRise * DiagonalStepLength;
        for (int x = -radius; x <= radius; x++)
        {
            for (int y = -radius; y <= radius; y++)
            {
                int tx = tile.x + x;
                int ty = tile.y + y;
                float h = _logic.HeightWorld[tx, ty];
                if (x < radius && Mathf.Abs(_logic.HeightWorld[tx + 1, ty] - h) > stepRise) return false;
                if (y < radius && Mathf.Abs(_logic.HeightWorld[tx, ty + 1] - h) > stepRise) return false;
                if (x < radius && y < radius && Mathf.Abs(_logic.HeightWorld[tx + 1, ty + 1] - h) > diagRise) return false;
                if (x < radius && y > -radius && Mathf.Abs(_logic.HeightWorld[tx + 1, ty - 1] - h) > diagRise) return false;
            }
        }
        return true;
    }

    private bool Pad(int region, Vector2Int tile, out Vector2Int arrival,
        int padRadius = 2, int arrivalRadius = 1, HashSet<Vector2Int> allowedTiles = null)
    {
        arrival = default;
        if (allowedTiles != null && !allowedTiles.Contains(tile)) return false;
        var position = new Vector3(tile.x, 0f, tile.y);
        if (WorldSpawnArea.Contains(_logic, position, 4f) || WorldTeleportPlacement.Contains(_logic, position, 4f) ||
            !Flat(region, tile, padRadius)) return false;

        float pathRise = Mathf.Max(0.25f, MaxSlopeRise());
        Vector2 regionCenter = _graph.Nodes[region].Position;
        bool found = false;
        float bestEdgeDist = float.NegativeInfinity;
        float bestLocalSlope = float.PositiveInfinity;
        float bestCenterDistSq = float.PositiveInfinity;

        for (int dirIndex = 0; dirIndex < Directions.Length; dirIndex++)
        {
            Vector2Int direction = Directions[dirIndex];
            Vector2Int candidate = tile + direction * 3;
            if (allowedTiles != null && !allowedTiles.Contains(candidate)) continue;
            if (!Flat(region, candidate, arrivalRadius) ||
                WorldTeleportPlacement.Contains(_logic, new Vector3(candidate.x, 0f, candidate.y), 2f)) continue;

            bool pathValid = true;
            for (int step = 0; step < 3; step++)
            {
                Vector2Int p0 = tile + direction * step;
                Vector2Int p1 = tile + direction * (step + 1);
                if (_logic.GetRegionAt(p1.x, p1.y) != region ||
                    (allowedTiles != null && !allowedTiles.Contains(p1)) ||
                    !IsStepWalkable(p0, p1, pathRise))
                {
                    pathValid = false;
                    break;
                }
            }
            if (!pathValid) continue;

            float edgeDist = _logic.RegionEdgeDataWorld != null
                ? _logic.RegionEdgeDataWorld[candidate.x, candidate.y].Distance
                : 0f;
            float localSlope = LocalMaxSlope(region, candidate);
            float centerDistSq = ((Vector2)candidate - regionCenter).sqrMagnitude;

            bool better = !found;
            if (!better)
            {
                if (edgeDist > bestEdgeDist + 0.01f) better = true;
                else if (Mathf.Abs(edgeDist - bestEdgeDist) <= 0.01f)
                {
                    if (localSlope < bestLocalSlope - 0.01f) better = true;
                    else if (Mathf.Abs(localSlope - bestLocalSlope) <= 0.01f && centerDistSq < bestCenterDistSq) better = true;
                }
            }

            if (better)
            {
                found = true;
                arrival = candidate;
                bestEdgeDist = edgeDist;
                bestLocalSlope = localSlope;
                bestCenterDistSq = centerDistSq;
            }
        }
        return found;
    }

    private HashSet<Vector2Int> BuildHighlandsPlateauWalkableSet(int highIndex, out HashSet<Vector2Int> plateauComponent)
    {
        var result = new HashSet<Vector2Int>();
        plateauComponent = new HashSet<Vector2Int>();
        Node node = _graph.Nodes[highIndex];
        if (node == null || node.OwnedTiles == null || node.OwnedTiles.Count == 0) return result;

        float minH = float.PositiveInfinity;
        float maxH = float.NegativeInfinity;
        foreach (Vector2Int t in node.OwnedTiles)
        {
            if (_logic.GetRegionAt(t.x, t.y) != highIndex) continue;
            float h = _logic.HeightWorld[t.x, t.y];
            if (h < minH) minH = h;
            if (h > maxH) maxH = h;
        }
        if (float.IsPositiveInfinity(minH)) return result;

        float amp = node.RegionData != null && node.RegionData.TerrainNoiseParameters != null
            ? node.RegionData.TerrainNoiseParameters.HeightVarianceBlocks
            : 0f;
        float topThreshold = (maxH - minH > 2f)
            ? Mathf.Max(maxH - Mathf.Max(6f, amp * 2.5f), minH + (maxH - minH) * 0.75f)
            : minH - 1f;

        List<Vector2Int> bestComponent = FindBestWalkableComponent(highIndex, node.OwnedTiles, WalkableStepRise(), topThreshold);
        if (bestComponent == null) return result;

        foreach (Vector2Int t in bestComponent)
        {
            plateauComponent.Add(t);
            if (_logic.HeightWorld[t.x, t.y] >= topThreshold) result.Add(t);
        }
        if (result.Count == 0)
            foreach (Vector2Int t in bestComponent) result.Add(t);
        return result;
    }

    private HashSet<Vector2Int> BuildApproachWalkableSet(int regionIndex, HashSet<int> connectedApproachIndices)
    {
        var result = new HashSet<Vector2Int>();
        Node node = _graph.Nodes[regionIndex];
        if (node == null || node.OwnedTiles == null || node.OwnedTiles.Count == 0) return result;

        float walkableRise = WalkableStepRise();
        var queue = new Queue<Vector2Int>();

        if (Inside(_logic.SpawnTile.x, _logic.SpawnTile.y) &&
            _logic.GetRegionAt(_logic.SpawnTile.x, _logic.SpawnTile.y) == regionIndex &&
            result.Add(_logic.SpawnTile))
        {
            queue.Enqueue(_logic.SpawnTile);
        }

        if (connectedApproachIndices != null && connectedApproachIndices.Count > 0)
        {
            foreach (Vector2Int t in node.OwnedTiles)
            {
                if (_logic.GetRegionAt(t.x, t.y) != regionIndex) continue;
                foreach (Vector2Int dir in Directions)
                {
                    Vector2Int n = t + dir;
                    int owner = _logic.GetRegionAt(n.x, n.y);
                    if (owner != regionIndex && connectedApproachIndices.Contains(owner) &&
                        IsStepWalkable(t, n, walkableRise))
                    {
                        if (result.Add(t)) queue.Enqueue(t);
                        break;
                    }
                }
            }
        }

        if (queue.Count > 0)
        {
            ExpandWalkableQueue(regionIndex, walkableRise, queue, result);
            return result;
        }

        // 육로가 맞닿지 않는 섬 구조 등에서는 가장 큰 보행 가능 연결 영역을 사용한다.
        List<Vector2Int> bestComponent = FindBestWalkableComponent(regionIndex, node.OwnedTiles, walkableRise, null);
        if (bestComponent != null)
            foreach (Vector2Int t in bestComponent) result.Add(t);
        return result;
    }

    private List<Vector2Int> FindBestWalkableComponent(int regionIndex, IReadOnlyList<Vector2Int> ownedTiles,
        float walkableRise, float? topThreshold)
    {
        int width = _logic.TerrainSize.x;
        var visited = new HashSet<Vector2Int>();
        var queue = new Queue<Vector2Int>();
        List<Vector2Int> bestComponent = null;
        int bestTopCount = -1;
        int bestMinLinear = int.MaxValue;

        foreach (Vector2Int seed in ownedTiles)
        {
            if (_logic.GetRegionAt(seed.x, seed.y) != regionIndex || !visited.Add(seed)) continue;

            var component = new List<Vector2Int>();
            queue.Enqueue(seed);
            while (queue.Count > 0)
            {
                Vector2Int curr = queue.Dequeue();
                component.Add(curr);
                foreach (Vector2Int dir in Directions)
                {
                    Vector2Int next = curr + dir;
                    if (_logic.GetRegionAt(next.x, next.y) != regionIndex ||
                        !IsStepWalkable(curr, next, walkableRise) ||
                        !visited.Add(next)) continue;
                    queue.Enqueue(next);
                }
            }

            int topCount = 0;
            int minLinear = int.MaxValue;
            foreach (Vector2Int t in component)
            {
                if (topThreshold.HasValue && _logic.HeightWorld[t.x, t.y] >= topThreshold.Value) topCount++;
                int linear = t.y * width + t.x;
                if (linear < minLinear) minLinear = linear;
            }

            if (bestComponent == null ||
                topCount > bestTopCount ||
                (topCount == bestTopCount && (component.Count > bestComponent.Count ||
                                              (component.Count == bestComponent.Count && minLinear < bestMinLinear))))
            {
                bestComponent = component;
                bestTopCount = topCount;
                bestMinLinear = minLinear;
            }
        }
        return bestComponent;
    }

    private void ExpandWalkableQueue(int regionIndex, float walkableRise, Queue<Vector2Int> queue, HashSet<Vector2Int> visited)
    {
        while (queue.Count > 0)
        {
            Vector2Int curr = queue.Dequeue();
            foreach (Vector2Int dir in Directions)
            {
                Vector2Int next = curr + dir;
                if (_logic.GetRegionAt(next.x, next.y) != regionIndex ||
                    !IsStepWalkable(curr, next, walkableRise) ||
                    !visited.Add(next)) continue;
                queue.Enqueue(next);
            }
        }
    }

    private bool TryFindPad(int region, Vector2 near, HashSet<Vector2Int> allowedTiles,
        int preferredPadRadius, int preferredArrivalRadius, out Vector2Int tile, out Vector2Int arrival)
    {
        if (TryFindPadWithRadius(region, near, allowedTiles, preferredPadRadius, preferredArrivalRadius, out tile, out arrival))
            return true;
        if (preferredPadRadius != 2 || preferredArrivalRadius != 1)
            return TryFindPadWithRadius(region, near, allowedTiles, 2, 1, out tile, out arrival);
        return false;
    }

    private bool TryFindPadWithRadius(int region, Vector2 near, HashSet<Vector2Int> allowedTiles,
        int padRadius, int arrivalRadius, out Vector2Int tile, out Vector2Int arrival)
    {
        tile = arrival = default;
        float best = float.PositiveInfinity;
        bool found = false;
        foreach (var candidate in _graph.Nodes[region].OwnedTiles)
        {
            if (_logic.GetRegionAt(candidate.x, candidate.y) != region) continue;
            float distance = ((Vector2)candidate - near).sqrMagnitude;
            if (distance > best) continue;
            if (found && Mathf.Approximately(distance, best) &&
                (candidate.x > tile.x || (candidate.x == tile.x && candidate.y >= tile.y))) continue;
            if (!Pad(region, candidate, out var landing, padRadius, arrivalRadius, allowedTiles)) continue;
            tile = candidate; arrival = landing; best = distance; found = true;
        }
        return found;
    }

    private bool TryNearPad(int region, Vector2Int coast, out Vector2Int tile, out Vector2Int arrival)
    {
        tile = arrival = default;
        float best = float.PositiveInfinity;
        bool found = false;
        for (int x = -12; x <= 12; x++)
            for (int y = -12; y <= 12; y++)
            {
                int distance = x * x + y * y;
                if (distance >= best) continue;
                var candidate = coast + new Vector2Int(x, y);
                if (!IsDeepInBranch(region, candidate) || !Pad(region, candidate, out var landing)) continue;
                tile = candidate; arrival = landing; best = distance; found = true;
            }
        return found;
    }

    private bool TryCachedPad(int region, Vector2Int coast, out Vector2Int tile)
    {
        if (!_pads.TryGetValue(coast, out var cached))
        {
            bool found = TryNearPad(region, coast, out var pad, out var arrival);
            cached = found ? (pad, arrival) : (new Vector2Int(-1, -1), default);
            _pads[coast] = cached;
        }
        tile = cached.tile;
        return tile.x >= 0;
    }

    private bool AcrossWater(int regionA, Vector2Int a, int regionB, Vector2Int b)
    {
        int steps = Mathf.CeilToInt(Vector2.Distance(a, b) * 2f);
        bool ocean = false, reachedB = false;
        for (int i = 0; i <= steps; i++)
        {
            Vector2 p = Vector2.Lerp(a, b, (float)i / Mathf.Max(1, steps));
            int region = _logic.GetRegionAt(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y));
            if (region == TerritoryBuilder.OCEAN_MARKER)
            {
                if (reachedB) return false;
                ocean = true;
            }
            else if (region == regionA) { if (ocean) return false; }
            else if (region == regionB) { if (!ocean) return false; reachedB = true; }
            else return false;
        }
        return ocean && reachedB;
    }

    private void AddPair(int a, Vector2Int tileA, Vector2Int arrivalA, int b, Vector2Int tileB, Vector2Int arrivalB, bool highlands)
    {
        var first = Entry(a, tileA, arrivalA, highlands);
        var second = Entry(b, tileB, arrivalB, highlands);
        first.targetId = second.id; second.targetId = first.id;
        _logic.Teleports.Add(first); _logic.Teleports.Add(second);
    }

    private WorldTeleportPlacement Entry(int region, Vector2Int tile, Vector2Int arrival, bool highlands)
    {
        int id;
        do { id = _random.Next(1, int.MaxValue); } while (!_ids.Add(id));
        var cost = highlands ? TeleportCost.None : (TeleportCost)_random.Next(1, 4);
        return new WorldTeleportPlacement { id = id, regionIndex = region, tile = tile, arrivalTile = arrival,
            highlands = highlands, cost = cost, amount = _settings.TeleportSettings.Amount(cost) };
    }

    private struct Link
    {
        public int a, b;
        public float distance;
        public Vector2Int coastA, coastB;
        public bool found;
    }

    private sealed class CoastTree
    {
        private Vector2Int _point;
        private int _axis;
        private CoastTree _left, _right;

        public static CoastTree Build(Vector2Int[] points, int depth)
        {
            if (points.Length == 0) return null;
            int axis = depth % 2;
            Array.Sort(points, (a, b) => axis == 0 ? (a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y)) :
                (a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x)));
            int mid = points.Length / 2;
            return new CoastTree { _point = points[mid], _axis = axis,
                _left = Build(points.Take(mid).ToArray(), depth + 1),
                _right = Build(points.Skip(mid + 1).ToArray(), depth + 1) };
        }

        public void Find(Vector2Int a, TeleportDisposer owner, ref Link best)
        {
            float distance = (_point - a).sqrMagnitude;
            if ((distance < best.distance || !best.found && distance == best.distance) &&
                owner.WithinShortcutRange(distance) && owner.AcrossWater(best.a, a, best.b, _point) &&
                owner.TryCachedPad(best.a, a, out var padA) && owner.TryCachedPad(best.b, _point, out var padB) &&
                owner.WithinShortcutRange((padA - padB).sqrMagnitude))
            {
                best.distance = distance; best.coastA = a; best.coastB = _point; best.found = true;
            }
            int delta = _axis == 0 ? a.x - _point.x : a.y - _point.y;
            CoastTree near = delta < 0 ? _left : _right, far = delta < 0 ? _right : _left;
            near?.Find(a, owner, ref best);
            if ((float)delta * delta <= best.distance) far?.Find(a, owner, ref best);
        }
    }
}
