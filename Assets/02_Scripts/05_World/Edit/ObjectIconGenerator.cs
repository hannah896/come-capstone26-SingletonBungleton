#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public class ObjectIconGenerator : EditorWindow
{
    private const string ResourceNodePrefabFolder = "Assets/03_Prefabs/Objects/ResourceNode";
    private const string SaveFolder = "Assets/Sprites/Icons/ResourceNode";
    private const string SpawnerPrefabFolder = "Assets/03_Prefabs/Objects/Spawner";
    private const string SpawnerSaveFolder = "Assets/Sprites/Icons/Spawner";

    private const string MinionSpawnerPrefabPath =
        "Assets/03_Prefabs/Objects/Spawner/TreeantMinionEvergreenSpawner.prefab";
    private const string TreeSpawnerPrefabPath =
        "Assets/03_Prefabs/Objects/Spawner/TreeantTreeAutmnSpawner.prefab";
    private const string MinionSpawnerIconOutputName = "TreeantMinionSpawner_icon";
    private const string TreeSpawnerIconOutputName = "TreeantTreeSpawner_icon";
    private const string WorldMapPanelPrefabPath =
        "Assets/03_Prefabs/UI/World/UI_Panel_WorldMap.prefab";

    private int iconSize = 256;
    private Color backgroundColor = new Color(0f, 0f, 0f, 0f);
    private Vector3 cameraOffset = new Vector3(0f, 0.5f, -2f);
    private Vector3 lightDirection = new Vector3(40f, -35f, 0f);
    private Vector3 fillLightDirection = new Vector3(25f, 145f, 0f);
    private float framingPadding = 1.1f;

    [MenuItem("Tools/오브젝트 아이콘 생성기")]
    public static void Open()
    {
        GetWindow<ObjectIconGenerator>("오브젝트 아이콘 생성기");
    }

    private void OnGUI()
    {
        GUILayout.Label("3D 오브젝트 아이콘 생성기", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Creates icons from selected prefabs in an isolated preview scene. LOD prefabs are rendered with LOD0 only.",
            MessageType.Info);

        iconSize = Mathf.Max(1, EditorGUILayout.IntField("Icon Size (px)", iconSize));
        backgroundColor = EditorGUILayout.ColorField("Background", backgroundColor);
        cameraOffset = EditorGUILayout.Vector3Field("Camera Offset", cameraOffset);
        framingPadding = Mathf.Max(0.1f, EditorGUILayout.FloatField("Framing Padding", framingPadding));

        EditorGUILayout.Space();

        if (GUILayout.Button("Generate Selected Prefabs", GUILayout.Height(30f)))
            GenerateSelectedPrefabs();

        if (GUILayout.Button("Generate All ResourceNode Prefabs", GUILayout.Height(30f)))
            GenerateAllResourceNodePrefabs();

        if (GUILayout.Button("Generate Spawner Icons (Minion / Tree)", GUILayout.Height(30f)))
            GenerateSpawnerIcons();
    }

    private void GenerateSelectedPrefabs()
    {
        int generatedCount = 0;

        foreach (Object selectedObject in Selection.objects)
        {
            if (!(selectedObject is GameObject prefab)) continue;

            if (GenerateIcon(prefab) != null)
                generatedCount++;
        }

        AssetDatabase.Refresh();
        Debug.Log($"[Object Icon Generator] Generated {generatedCount} icon(s).");
    }

    private void GenerateAllResourceNodePrefabs()
    {
        string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { ResourceNodePrefabFolder });
        int generatedCount = 0;

        foreach (string prefabGuid in prefabGuids)
        {
            string prefabPath = AssetDatabase.GUIDToAssetPath(prefabGuid);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            if (prefab != null && GenerateIcon(prefab) != null)
                generatedCount++;
        }

        AssetDatabase.Refresh();
        Debug.Log($"[Object Icon Generator] Generated {generatedCount} ResourceNode icon(s).");
    }

    private (Sprite minionSprite, Sprite treeSprite) GenerateSpawnerIcons()
    {
        GameObject minionPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MinionSpawnerPrefabPath);
        GameObject treePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TreeSpawnerPrefabPath);

        if (minionPrefab == null)
            Debug.LogError($"[Object Icon Generator] Missing Minion spawner prefab: {MinionSpawnerPrefabPath}");
        if (treePrefab == null)
            Debug.LogError($"[Object Icon Generator] Missing Tree spawner prefab: {TreeSpawnerPrefabPath}");

        Sprite minionSprite = minionPrefab != null
            ? GenerateIcon(minionPrefab, SpawnerSaveFolder, MinionSpawnerIconOutputName)
            : null;
        Sprite treeSprite = treePrefab != null
            ? GenerateIcon(treePrefab, SpawnerSaveFolder, TreeSpawnerIconOutputName)
            : null;

        AssetDatabase.Refresh();
        Debug.Log($"[Object Icon Generator] Generated Spawner icons (Minion={minionSprite != null}, Tree={treeSprite != null}).");
        return (minionSprite, treeSprite);
    }

    /// <summary>배치모드에서 Minion/Tree 스포너 2종 아이콘을 캡처하고 월드맵 프리팹에 연결한다.</summary>
    public static void CaptureSpawnerIconsBatch()
    {
        ObjectIconGenerator generator = CreateInstance<ObjectIconGenerator>();
        try
        {
            var (minionSprite, treeSprite) = generator.GenerateSpawnerIcons();
            if (minionSprite == null || treeSprite == null)
            {
                throw new System.InvalidOperationException(
                    $"Failed to generate spawner icons (minion={minionSprite != null}, tree={treeSprite != null}).");
            }

            BindSpawnerIconsToWorldMapPrefab(minionSprite, treeSprite);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Object Icon Generator] Batch spawner icon capture and prefab binding completed.");
        }
        finally
        {
            DestroyImmediate(generator);
        }
    }

    private static void BindSpawnerIconsToWorldMapPrefab(Sprite minionSprite, Sprite treeSprite)
    {
        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(WorldMapPanelPrefabPath);
        try
        {
            UI_Panel_WorldMap worldMap = prefabRoot.GetComponent<UI_Panel_WorldMap>();
            if (worldMap == null)
                throw new System.InvalidOperationException($"UI_Panel_WorldMap component missing on {WorldMapPanelPrefabPath}");

            var serializedObject = new SerializedObject(worldMap);
            serializedObject.FindProperty("_treantMinionSpawnerIcon").objectReferenceValue = minionSprite;
            serializedObject.FindProperty("_treantTreeSpawnerIcon").objectReferenceValue = treeSprite;
            serializedObject.FindProperty("_monsterSpawnerIcon").objectReferenceValue = minionSprite;
            serializedObject.FindProperty("_monsterSpawnerColor").colorValue = Color.white;
            serializedObject.FindProperty("_enableIconOutline").boolValue = true;
            serializedObject.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, WorldMapPanelPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }

    private Sprite GenerateIcon(GameObject prefab)
    {
        return GenerateIcon(prefab, SaveFolder, $"{prefab.name}_icon");
    }

    private Sprite GenerateIcon(GameObject prefab, string saveFolder, string outputName)
    {
        Directory.CreateDirectory(saveFolder);

        Scene previewScene = EditorSceneManager.NewPreviewScene();
        GameObject instance = null;
        GameObject cameraObject = null;
        GameObject mainLightObject = null;
        GameObject fillLightObject = null;
        RenderTexture renderTexture = null;
        Texture2D texture = null;
        RenderTexture previousRenderTexture = RenderTexture.active;

        try
        {
            instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.hideFlags = HideFlags.HideAndDontSave;
            SceneManager.MoveGameObjectToScene(instance, previewScene);
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            EnableHighestDetailLodOnly(instance);
            PrepareSkinnedMeshesForOffscreenBounds(instance);

            if (!TryGetVisibleBounds(instance, out Bounds bounds))
            {
                Debug.LogWarning($"[Object Icon Generator] No visible renderer found: {prefab.name}");
                return null;
            }

            renderTexture = new RenderTexture(iconSize, iconSize, 24, RenderTextureFormat.ARGB32)
            {
                antiAliasing = 4
            };

            cameraObject = new GameObject("_ObjectIconCamera")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            SceneManager.MoveGameObjectToScene(cameraObject, previewScene);

            Camera iconCamera = cameraObject.AddComponent<Camera>();
            iconCamera.cameraType = CameraType.Game;
            iconCamera.scene = previewScene;
            iconCamera.backgroundColor = backgroundColor;
            iconCamera.clearFlags = CameraClearFlags.SolidColor;
            iconCamera.orthographic = true;
            iconCamera.allowHDR = false;
            iconCamera.allowMSAA = true;
            iconCamera.targetTexture = renderTexture;

            Vector3 viewDirection = cameraOffset.sqrMagnitude > 0.0001f
                ? cameraOffset.normalized
                : Vector3.back;
            Quaternion cameraRotation = Quaternion.LookRotation(-viewDirection, Vector3.up);
            TryGetProjectedFraming(
                instance,
                bounds,
                cameraRotation,
                out Vector3 framedCenter,
                out float halfWidth,
                out float halfHeight,
                out float halfDepth);

            iconCamera.orthographicSize = Mathf.Max(0.01f, Mathf.Max(halfWidth, halfHeight) * framingPadding);
            float distance = Mathf.Max(halfDepth * 2f, bounds.extents.magnitude * 2f + 1f);
            iconCamera.transform.SetPositionAndRotation(framedCenter + viewDirection * distance, cameraRotation);
            iconCamera.nearClipPlane = 0.01f;
            iconCamera.farClipPlane = Mathf.Max(distance + halfDepth * 4f, 100f);

            mainLightObject = new GameObject("_ObjectIconMainLight")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            SceneManager.MoveGameObjectToScene(mainLightObject, previewScene);
            Light mainLight = mainLightObject.AddComponent<Light>();
            mainLight.type = LightType.Directional;
            mainLight.color = Color.white;
            mainLight.shadows = LightShadows.None;
            mainLight.transform.eulerAngles = lightDirection;
            mainLight.intensity = 1.35f;

            fillLightObject = new GameObject("_ObjectIconFillLight")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            SceneManager.MoveGameObjectToScene(fillLightObject, previewScene);
            Light fillLight = fillLightObject.AddComponent<Light>();
            fillLight.type = LightType.Directional;
            fillLight.color = new Color(0.85f, 0.9f, 1f, 1f);
            fillLight.shadows = LightShadows.None;
            fillLight.transform.eulerAngles = fillLightDirection;
            fillLight.intensity = 0.55f;

            iconCamera.Render();

            RenderTexture.active = renderTexture;
            texture = new Texture2D(iconSize, iconSize, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0f, 0f, iconSize, iconSize), 0, 0);
            texture.Apply();

            LogTextureDiagnostics(outputName, texture);

            string iconPath = $"{saveFolder}/{outputName}.png";
            File.WriteAllBytes(iconPath, texture.EncodeToPNG());

            AssetDatabase.ImportAsset(iconPath, ImportAssetOptions.ForceUpdate);
            ConfigureAsSprite(iconPath);
            return AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
        }
        finally
        {
            RenderTexture.active = previousRenderTexture;

            if (texture != null) DestroyImmediate(texture);
            if (renderTexture != null) DestroyImmediate(renderTexture);
            if (fillLightObject != null) DestroyImmediate(fillLightObject);
            if (mainLightObject != null) DestroyImmediate(mainLightObject);
            if (cameraObject != null) DestroyImmediate(cameraObject);
            if (instance != null) DestroyImmediate(instance);

            EditorSceneManager.ClosePreviewScene(previewScene);
        }
    }

    private static void PrepareSkinnedMeshesForOffscreenBounds(GameObject instance)
    {
        foreach (SkinnedMeshRenderer skinned in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (skinned != null)
                skinned.updateWhenOffscreen = true;
        }
    }

    private static void TryGetProjectedFraming(
        GameObject instance,
        Bounds fallbackBounds,
        Quaternion cameraRotation,
        out Vector3 center,
        out float halfWidth,
        out float halfHeight,
        out float halfDepth)
    {
        Quaternion inverseRotation = Quaternion.Inverse(cameraRotation);
        Vector3 minLocal = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 maxLocal = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
        bool hasVertices = false;

        foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;

            if (renderer is SkinnedMeshRenderer skinned)
            {
                if (TryEncapsulateSkinnedVertices(skinned, inverseRotation, ref minLocal, ref maxLocal))
                {
                    hasVertices = true;
                    continue;
                }
            }
            else if (renderer is MeshRenderer)
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null &&
                    TryEncapsulateMeshVertices(filter.sharedMesh, renderer.transform, inverseRotation, ref minLocal, ref maxLocal))
                {
                    hasVertices = true;
                    continue;
                }
            }

            EncapsulateBoundsCorners(renderer.bounds, inverseRotation, ref minLocal, ref maxLocal);
            hasVertices = true;
        }

        if (!hasVertices)
        {
            center = fallbackBounds.center;
            ComputeProjectedExtents(fallbackBounds, cameraRotation, out halfWidth, out halfHeight, out halfDepth);
            return;
        }

        Vector3 localCenter = (minLocal + maxLocal) * 0.5f;
        Vector3 localExtents = (maxLocal - minLocal) * 0.5f;
        center = cameraRotation * localCenter;
        halfWidth = localExtents.x;
        halfHeight = localExtents.y;
        halfDepth = localExtents.z;
    }

    private static bool TryEncapsulateSkinnedVertices(
        SkinnedMeshRenderer skinned,
        Quaternion inverseCameraRotation,
        ref Vector3 minLocal,
        ref Vector3 maxLocal)
    {
        if (skinned.sharedMesh == null) return false;

        Mesh bakedMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            skinned.BakeMesh(bakedMesh, true);
            return TryEncapsulateMeshVertices(bakedMesh, skinned.transform, inverseCameraRotation, ref minLocal, ref maxLocal);
        }
        catch
        {
            return false;
        }
        finally
        {
            DestroyImmediate(bakedMesh);
        }
    }

    private static bool TryEncapsulateMeshVertices(
        Mesh mesh,
        Transform transform,
        Quaternion inverseCameraRotation,
        ref Vector3 minLocal,
        ref Vector3 maxLocal)
    {
        try
        {
            Vector3[] vertices = mesh.vertices;
            if (vertices == null || vertices.Length == 0) return false;

            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 worldPos = transform.TransformPoint(vertices[i]);
                Vector3 camPos = inverseCameraRotation * worldPos;
                minLocal = Vector3.Min(minLocal, camPos);
                maxLocal = Vector3.Max(maxLocal, camPos);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void EncapsulateBoundsCorners(
        Bounds bounds,
        Quaternion inverseCameraRotation,
        ref Vector3 minLocal,
        ref Vector3 maxLocal)
    {
        Vector3 c = bounds.center;
        Vector3 e = bounds.extents;
        for (int ix = -1; ix <= 1; ix += 2)
        for (int iy = -1; iy <= 1; iy += 2)
        for (int iz = -1; iz <= 1; iz += 2)
        {
            Vector3 corner = new Vector3(c.x + ix * e.x, c.y + iy * e.y, c.z + iz * e.z);
            Vector3 camPos = inverseCameraRotation * corner;
            minLocal = Vector3.Min(minLocal, camPos);
            maxLocal = Vector3.Max(maxLocal, camPos);
        }
    }

    private static void ComputeProjectedExtents(
        Bounds bounds,
        Quaternion cameraRotation,
        out float halfWidth,
        out float halfHeight,
        out float halfDepth)
    {
        Vector3 right = cameraRotation * Vector3.right;
        Vector3 up = cameraRotation * Vector3.up;
        Vector3 forward = cameraRotation * Vector3.forward;
        Vector3 extents = bounds.extents;

        halfWidth =
            Mathf.Abs(right.x) * extents.x +
            Mathf.Abs(right.y) * extents.y +
            Mathf.Abs(right.z) * extents.z;
        halfHeight =
            Mathf.Abs(up.x) * extents.x +
            Mathf.Abs(up.y) * extents.y +
            Mathf.Abs(up.z) * extents.z;
        halfDepth =
            Mathf.Abs(forward.x) * extents.x +
            Mathf.Abs(forward.y) * extents.y +
            Mathf.Abs(forward.z) * extents.z;
    }

    private static void LogTextureDiagnostics(string outputName, Texture2D texture)
    {
        Color32[] pixels = texture.GetPixels32();
        int width = texture.width;
        int height = texture.height;
        int opaqueCount = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            if (pixels[i].a > 10)
                opaqueCount++;
        }

        byte cornerBL = pixels[0].a;
        byte cornerBR = pixels[width - 1].a;
        byte cornerTL = pixels[(height - 1) * width].a;
        byte cornerTR = pixels[height * width - 1].a;
        float coverage = pixels.Length > 0 ? (float)opaqueCount / pixels.Length * 100f : 0f;

        Debug.Log(
            $"[Object Icon Generator] {outputName}: {width}x{height}, coverage={coverage:F1}%, " +
            $"cornerAlphas=({cornerBL},{cornerBR},{cornerTL},{cornerTR})");
    }

    private static void EnableHighestDetailLodOnly(GameObject instance)
    {
        foreach (LODGroup lodGroup in instance.GetComponentsInChildren<LODGroup>(true))
        {
            LOD[] lods = lodGroup.GetLODs();
            if (lods.Length == 0) continue;

            var lodRenderers = new HashSet<Renderer>();
            foreach (LOD lod in lods)
            {
                foreach (Renderer renderer in lod.renderers)
                {
                    if (renderer != null)
                        lodRenderers.Add(renderer);
                }
            }

            foreach (Renderer renderer in lodRenderers)
                renderer.enabled = false;

            foreach (Renderer renderer in lods[0].renderers)
            {
                if (renderer != null)
                    renderer.enabled = true;
            }

            lodGroup.enabled = false;
        }
    }

    private static bool TryGetVisibleBounds(GameObject instance, out Bounds bounds)
    {
        bool hasVisibleRenderer = false;
        bounds = new Bounds(instance.transform.position, Vector3.one);

        foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;

            if (renderer is SkinnedMeshRenderer skinned && TryGetSkinnedBakedBounds(skinned, out Bounds bakedBounds))
            {
                Encapsulate(ref bounds, ref hasVisibleRenderer, bakedBounds);
                continue;
            }

            Encapsulate(ref bounds, ref hasVisibleRenderer, renderer.bounds);
        }

        return hasVisibleRenderer;
    }

    private static bool TryGetSkinnedBakedBounds(SkinnedMeshRenderer skinned, out Bounds bakedBounds)
    {
        bakedBounds = default;
        if (skinned.sharedMesh == null) return false;

        Mesh bakedMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            skinned.BakeMesh(bakedMesh, true);
            Vector3[] vertices = bakedMesh.vertices;
            if (vertices == null || vertices.Length == 0)
                return false;

            Transform tr = skinned.transform;
            Vector3 first = tr.TransformPoint(vertices[0]);
            bakedBounds = new Bounds(first, Vector3.zero);
            for (int i = 1; i < vertices.Length; i++)
                bakedBounds.Encapsulate(tr.TransformPoint(vertices[i]));

            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            DestroyImmediate(bakedMesh);
        }
    }

    private static void Encapsulate(ref Bounds bounds, ref bool hasBounds, Bounds addition)
    {
        if (!hasBounds)
        {
            bounds = addition;
            hasBounds = true;
        }
        else
        {
            bounds.Encapsulate(addition);
        }
    }

    private static void ConfigureAsSprite(string iconPath)
    {
        var importer = AssetImporter.GetAtPath(iconPath) as TextureImporter;
        if (importer == null) return;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.SaveAndReimport();
    }
}
#endif
