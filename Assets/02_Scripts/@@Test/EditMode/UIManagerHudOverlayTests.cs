using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class UIManagerHudOverlayTests
{
    private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private GameObject _root;
    private Canvas _hudCanvas;
    private FieldInfo _mainInstanceField;
    private object _previousMain;
    private object _uiManager;
    private object _hudLayer;

    [SetUp]
    public void SetUp()
    {
        _root = new GameObject("UIManagerHudOverlayTests", typeof(RectTransform), typeof(Canvas));
        _root.hideFlags = HideFlags.HideAndDontSave;
        _root.SetActive(false);
        _hudCanvas = _root.GetComponent<Canvas>();

        Type mainType = FindType("Main");
        _mainInstanceField = mainType.GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic);
        _previousMain = _mainInstanceField.GetValue(null);

        Component isolatedMain = _root.AddComponent(mainType);
        _mainInstanceField.SetValue(null, isolatedMain);

        _uiManager = Get(isolatedMain, "_ui");
        Type uiManagerType = _uiManager.GetType();
        Type hudLayerType = uiManagerType.GetNestedType("HudLayer", BindingFlags.NonPublic);
        Type popupLayerType = uiManagerType.GetNestedType("PopupLayer", BindingFlags.NonPublic);

        _hudLayer = Activator.CreateInstance(hudLayerType, new object[] { _hudCanvas });
        Set(_uiManager, "_huds", _hudLayer);
        Set(_uiManager, "_popups", Activator.CreateInstance(popupLayerType, new object[] { null }));
    }

    [TearDown]
    public void TearDown()
    {
        if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
        _mainInstanceField?.SetValue(null, _previousMain);
    }

    [Test]
    public void Clear_DestroysTrackedHudOverlaysAndMainHud()
    {
        Component mainHud = CreateHudChild("UI_Hud_Player", "UI_Hud");
        Component worldStateHud = CreateHudChild("UI_Hud_WorldState", "UI_Hud_WorldState");
        Component craftingUi = CreateHudChild("CraftingUI", "CraftingUI");

        Set(_hudLayer, "_current", mainHud);
        IList overlays = (IList)Get(_hudLayer, "_overlays");
        overlays.Add(worldStateHud);
        overlays.Add(craftingUi);

        Call(_uiManager, "Clear");

        Assert.That(mainHud == null, Is.True, "Clear 후 기본 HUD가 파괴되어야 한다.");
        Assert.That(worldStateHud == null, Is.True, "Clear 후 UI_Hud_WorldState 오버레이가 파괴되어야 한다.");
        Assert.That(craftingUi == null, Is.True, "Clear 후 CraftingUI 오버레이가 파괴되어야 한다.");
        Assert.That(Get(_hudLayer, "_current"), Is.Null);
        Assert.That(overlays.Count, Is.EqualTo(0));
    }

    [Test]
    public void CloseHud_Parameterless_PreservesTrackedOverlays()
    {
        Component mainHud = CreateHudChild("UI_Hud_Player", "UI_Hud");
        Component worldStateHud = CreateHudChild("UI_Hud_WorldState", "UI_Hud_WorldState");

        Set(_hudLayer, "_current", mainHud);
        IList overlays = (IList)Get(_hudLayer, "_overlays");
        overlays.Add(worldStateHud);

        Call(_uiManager, "CloseHud");

        Assert.That(mainHud == null, Is.True);
        Assert.That(worldStateHud != null, Is.True, "기본 HUD 교체/종료 시 오버레이 HUD는 유지되어야 한다.");
        Assert.That(overlays.Count, Is.EqualTo(1));
    }

    [Test]
    public void CloseHud_SpecificOverlayHud_DestroysOnlyTargetOverlay()
    {
        Component mainHud = CreateHudChild("UI_Hud_Player", "UI_Hud");
        Component worldStateHud = CreateHudChild("UI_Hud_WorldState", "UI_Hud_WorldState");
        Component craftingUi = CreateHudChild("CraftingUI", "CraftingUI");

        Set(_hudLayer, "_current", mainHud);
        IList overlays = (IList)Get(_hudLayer, "_overlays");
        overlays.Add(worldStateHud);
        overlays.Add(craftingUi);

        Call(worldStateHud, "Close");

        Assert.That(worldStateHud == null, Is.True, "오버레이 UI_Hud.Close()는 자기 자신만 닫아야 한다.");
        Assert.That(mainHud != null, Is.True, "오버레이 닫기가 기본 HUD를 닫아서는 안 된다.");
        Assert.That(craftingUi != null, Is.True);
        Assert.That(overlays.Count, Is.EqualTo(1));
    }

    [Test]
    public void CloseHudOverlays_IncrementsGenerationAndHandlesDestroyedEntries()
    {
        Component aliveOverlay = CreateHudChild("AliveOverlay", "UI_Hud_WorldState");
        Component destroyedOverlay = CreateHudChild("DestroyedOverlay", "CraftingUI");
        UnityEngine.Object.DestroyImmediate(destroyedOverlay.gameObject);

        IList overlays = (IList)Get(_hudLayer, "_overlays");
        overlays.Add(destroyedOverlay);
        overlays.Add(aliveOverlay);
        int beforeGeneration = (int)Get(_hudLayer, "_overlayGeneration");

        Call(_uiManager, "CloseHudOverlays");

        int afterGeneration = (int)Get(_hudLayer, "_overlayGeneration");
        Assert.That(afterGeneration, Is.EqualTo(beforeGeneration + 1));
        Assert.That(aliveOverlay == null, Is.True);
        Assert.That(overlays.Count, Is.EqualTo(0));
    }

    private Component CreateHudChild(string name, string componentTypeName)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(_hudCanvas.transform, false);
        return go.AddComponent(FindType(componentTypeName));
    }

    private static object Get(object target, string name)
        => target.GetType().GetField(name, InstanceFlags).GetValue(target);

    private static void Set(object target, string name, object value)
        => target.GetType().GetField(name, InstanceFlags).SetValue(target, value);

    private static object Call(object target, string name, params object[] args)
    {
        Type[] argTypes = Array.ConvertAll(args, a => a.GetType());
        MethodInfo method = target.GetType().GetMethod(name, InstanceFlags, null, argTypes, null)
            ?? target.GetType().GetMethod(name, InstanceFlags);
        return method.Invoke(target, args);
    }

    private static Type FindType(string name)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type type = assembly.GetType(name);
            if (type != null) return type;
        }

        throw new InvalidOperationException("Type not found: " + name);
    }
}
