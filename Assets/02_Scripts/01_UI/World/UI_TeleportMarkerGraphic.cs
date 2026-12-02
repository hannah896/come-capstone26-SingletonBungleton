using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>언로드된 출입구도 표시하는 고정 화면 크기의 다이아몬드 마커입니다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class UI_TeleportMarkerGraphic : MaskableGraphic
{
    private static readonly Color32[] HighlandsPalette =
    {
        new Color32(255, 220, 30, 255),
        new Color32(255, 130, 35, 255),
        new Color32(255, 75, 120, 255),
        new Color32(170, 245, 55, 255),
        new Color32(255, 185, 125, 255),
        new Color32(255, 95, 55, 255),
    };

    private static readonly Color32[] ShortcutPalette =
    {
        new Color32(185, 70, 255, 255),
        new Color32(45, 215, 255, 255),
        new Color32(45, 235, 150, 255),
        new Color32(255, 105, 220, 255),
        new Color32(95, 135, 255, 255),
        new Color32(220, 240, 255, 255),
    };

    private WorldMapData _data;
    private UI_MapViewport _navigation;
    private float _size = 18f;
    private readonly Dictionary<(int, int), int> _highlandsPairIndices = new();
    private readonly Dictionary<(int, int), int> _shortcutPairIndices = new();

    public void Configure(WorldMapData data, UI_MapViewport navigation, bool expanded)
    {
        _data = data;
        _navigation = navigation;
        _size = expanded ? 28f : 18f;
        raycastTarget = false;
        SetVerticesDirty();
    }

    public void RefreshPositions() => SetVerticesDirty();

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (_data?.LogicData == null || _navigation == null) return;

        var teleports = _data.LogicData.Teleports;
        _highlandsPairIndices.Clear();
        _shortcutPairIndices.Clear();

        // 미탐색 지역을 건너뛰어도 이미 보이는 쌍의 색이 바뀌지 않도록 전체 목록 기준으로 쌍 번호를 먼저 배정합니다.
        for (int i = 0; i < teleports.Count; i++)
        {
            WorldTeleportPlacement entry = teleports[i];
            if (entry == null) continue;
            var key = PairKey(entry, i);
            var map = entry.highlands ? _highlandsPairIndices : _shortcutPairIndices;
            if (!map.ContainsKey(key)) map[key] = map.Count;
        }

        for (int i = 0; i < teleports.Count; i++)
        {
            WorldTeleportPlacement entry = teleports[i];
            if (entry == null) continue;
            Vector2 normalized = _data.NormalizeWorldPosition(entry.Position(_data.LogicData));
            if (!_data.IsNormalizedPositionExplored(normalized)) continue;
            float brightness = _data.GetMarkerBrightness(normalized);
            Vector2 center = _navigation.NormalizedToViewportPosition(normalized);
            var map = entry.highlands ? _highlandsPairIndices : _shortcutPairIndices;
            int pairIndex = map[PairKey(entry, i)];
            Color32 markerColor = GetPairColor(entry.highlands, pairIndex);
            Diamond(vh, center, _size * 0.5f, ApplyBrightness(new Color32(30, 20, 35, 255), brightness));
            Diamond(vh, center, _size * 0.38f, ApplyBrightness(markerColor, brightness));
        }
    }

    private static (int, int) PairKey(WorldTeleportPlacement entry, int fallbackIndex) =>
        (entry.id != 0 || entry.targetId != 0)
            ? (Math.Min(entry.id, entry.targetId), Math.Max(entry.id, entry.targetId))
            : (-1 - fallbackIndex, -1 - fallbackIndex);

    internal static Color32 GetPairColor(bool highlands, int pairIndex)
    {
        Color32[] palette = highlands ? HighlandsPalette : ShortcutPalette;
        if ((uint)pairIndex < (uint)palette.Length) return palette[pairIndex];
        float startHue = highlands ? 0.08f : 0.65f;
        float hue = Mathf.Repeat(startHue + pairIndex * 0.61803398875f, 1f);
        return Color.HSVToRGB(hue, 0.85f, 1f);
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

    private static void Diamond(VertexHelper vh, Vector2 center, float radius, Color32 tint)
    {
        int start = vh.currentVertCount;
        vh.AddVert(center + Vector2.up * radius, tint, Vector2.zero);
        vh.AddVert(center + Vector2.right * radius, tint, Vector2.zero);
        vh.AddVert(center + Vector2.down * radius, tint, Vector2.zero);
        vh.AddVert(center + Vector2.left * radius, tint, Vector2.zero);
        vh.AddTriangle(start, start + 1, start + 2);
        vh.AddTriangle(start, start + 2, start + 3);
    }
}
