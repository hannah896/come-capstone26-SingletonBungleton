using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class RoomWorldOptionTests
{
    private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags StaticFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private static Type FindType(string fullName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type type = assembly.GetType(fullName);
            if (type != null) return type;
        }
        Assert.Fail($"타입을 찾지 못했습니다: {fullName}");
        return null;
    }

    [Test]
    public void ResolveBranch_Random_IsDeterministicAndNeverReturnsRandom()
    {
        Type configType = FindType("NetworkWorldConfig");
        Type branchType = FindType("WorldBranchSetting");
        MethodInfo resolve = configType.GetMethod("ResolveBranch", StaticFlags);
        Assert.That(resolve, Is.Not.Null);

        object randomEnum = Enum.Parse(branchType, "Random");
        object defaultEnum = Enum.Parse(branchType, "Default");

        int[] seeds = { -123456, 0, 42, 987654321 };
        foreach (int seed in seeds)
        {
            object first = resolve.Invoke(null, new[] { randomEnum, seed });
            object second = resolve.Invoke(null, new[] { randomEnum, seed });
            Assert.That(first, Is.EqualTo(second));
            Assert.That(first, Is.Not.EqualTo(randomEnum));
        }

        object explicitResult = resolve.Invoke(null, new[] { defaultEnum, 42 });
        Assert.That(explicitResult, Is.EqualTo(defaultEnum));
    }

    [Test]
    public void FormatWorldOptions_ReturnsExpectedKoreanLabels()
    {
        Type configType = FindType("NetworkWorldConfig");
        Type branchType = FindType("WorldBranchSetting");
        Type loopType = FindType("WorldLoopSetting");
        MethodInfo format = configType.GetMethod("FormatWorldOptions", StaticFlags);
        Assert.That(format, Is.Not.Null);

        object most = Enum.Parse(branchType, "Most");
        object always = Enum.Parse(loopType, "Always");
        string formatted = (string)format.Invoke(null, new[] { most, always });

        Assert.That(formatted, Is.EqualTo("브랜치: 많음 · 루프: 항상"));
    }

    [Test]
    public void WorldSettings_RandomBranch_UsesSeedDeterministically()
    {
        Type settingsType = FindType("WorldSettings");
        Type branchType = FindType("WorldBranchSetting");
        object randomEnum = Enum.Parse(branchType, "Random");

        ScriptableObject first = ScriptableObject.CreateInstance(settingsType);
        ScriptableObject second = ScriptableObject.CreateInstance(settingsType);
        try
        {
            FieldInfo seedField = settingsType.GetField("WorldSeed", InstanceFlags);
            PropertyInfo branchProp = settingsType.GetProperty("WorldBranch", InstanceFlags);
            Assert.That(seedField, Is.Not.Null);
            Assert.That(branchProp, Is.Not.Null);

            seedField.SetValue(first, 77777);
            seedField.SetValue(second, 77777);
            branchProp.SetValue(first, randomEnum);
            branchProp.SetValue(second, randomEnum);

            object resolvedFirst = branchProp.GetValue(first);
            object resolvedSecond = branchProp.GetValue(second);
            Assert.That(resolvedFirst, Is.EqualTo(resolvedSecond));
            Assert.That(resolvedFirst, Is.Not.EqualTo(randomEnum));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(first);
            UnityEngine.Object.DestroyImmediate(second);
        }
    }

    [Test]
    public void RoomInfo_Constructors_StoreWorldOptionsCorrectly()
    {
        Type roomInfoType = FindType("RoomInfo");
        Type branchType = FindType("WorldBranchSetting");
        Type loopType = FindType("WorldLoopSetting");

        object withoutOptions = Activator.CreateInstance(roomInfoType, "RoomA", 1, 4);
        Assert.That(roomInfoType.GetField("HasWorldOptions").GetValue(withoutOptions), Is.False);

        object least = Enum.Parse(branchType, "Least");
        object never = Enum.Parse(loopType, "Never");
        object withOptions = Activator.CreateInstance(roomInfoType, "RoomB", 2, 4, true, least, never);
        Assert.That(roomInfoType.GetField("HasWorldOptions").GetValue(withOptions), Is.True);
        Assert.That(roomInfoType.GetField("Branch").GetValue(withOptions), Is.EqualTo(least));
        Assert.That(roomInfoType.GetField("Loop").GetValue(withOptions), Is.EqualTo(never));
    }

    [Test]
    public void LobbyPrefabs_HaveWiredWorldOptionReferences()
    {
        GameObject makeRoomPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/03_Prefabs/UI/Lobby/UI_Popup_MakeRoom.prefab");
        Assert.That(makeRoomPrefab, Is.Not.Null);
        Component makeRoom = makeRoomPrefab.GetComponent(FindType("UI_Popup_MakeRoom"));
        Assert.That(makeRoom, Is.Not.Null);

        string[] makeRoomFields =
        {
            "BranchPrevButton", "BranchNextButton", "BranchValueText",
            "LoopPrevButton", "LoopNextButton", "LoopValueText"
        };
        foreach (string fieldName in makeRoomFields)
        {
            FieldInfo field = makeRoom.GetType().GetField(fieldName, InstanceFlags);
            Assert.That(field, Is.Not.Null, fieldName);
            Assert.That(field.GetValue(makeRoom), Is.Not.Null, fieldName);
        }

        GameObject enterRoomPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/03_Prefabs/UI/Lobby/UI_Popup_EnterRoom.prefab");
        Assert.That(enterRoomPrefab, Is.Not.Null);
        Component templateRoomButton = enterRoomPrefab.GetComponentInChildren(FindType("UI_Button_Room"), true);
        Assert.That(templateRoomButton, Is.Not.Null);

        FieldInfo worldOptionField = templateRoomButton.GetType().GetField("WorldOptionText", InstanceFlags);
        Assert.That(worldOptionField, Is.Not.Null);
        Assert.That(worldOptionField.GetValue(templateRoomButton), Is.Not.Null);

        GameObject buttonRoomPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/03_Prefabs/UI/Lobby/UI_Button_Room.prefab");
        Assert.That(buttonRoomPrefab, Is.Not.Null);
        Component standaloneRoomButton = buttonRoomPrefab.GetComponent(FindType("UI_Button_Room"));
        Assert.That(standaloneRoomButton, Is.Not.Null);
        Assert.That(worldOptionField.GetValue(standaloneRoomButton), Is.Not.Null);
    }

    [Test]
    public void UI_Button_Room_SetInfo_UpdatesAndTogglesWorldOptionText()
    {
        GameObject enterRoomPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/03_Prefabs/UI/Lobby/UI_Popup_EnterRoom.prefab");
        Component template = enterRoomPrefab.GetComponentInChildren(FindType("UI_Button_Room"), true);
        GameObject instance = UnityEngine.Object.Instantiate(template.gameObject);
        try
        {
            Component roomButton = instance.GetComponent(FindType("UI_Button_Room"));
            Type roomInfoType = FindType("RoomInfo");
            Type branchType = FindType("WorldBranchSetting");
            Type loopType = FindType("WorldLoopSetting");

            MethodInfo setInfoRoom = roomButton.GetType().GetMethod("SetInfo", new[] { roomInfoType });
            Assert.That(setInfoRoom, Is.Not.Null);

            object withOptions = Activator.CreateInstance(
                roomInfoType,
                "TestRoom",
                2,
                4,
                true,
                Enum.Parse(branchType, "Most"),
                Enum.Parse(loopType, "Always"));
            setInfoRoom.Invoke(roomButton, new[] { withOptions });

            Component optionText = (Component)roomButton.GetType().GetField("WorldOptionText", InstanceFlags).GetValue(roomButton);
            PropertyInfo textProp = optionText.GetType().GetProperty("text", InstanceFlags);
            Assert.That(optionText.gameObject.activeSelf, Is.True);
            Assert.That(textProp.GetValue(optionText), Is.EqualTo("브랜치: 많음 · 루프: 항상"));

            object withoutOptions = Activator.CreateInstance(roomInfoType, "LegacyRoom", 1, 4);
            setInfoRoom.Invoke(roomButton, new[] { withoutOptions });
            Assert.That(optionText.gameObject.activeSelf, Is.False);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(instance);
        }
    }
}
