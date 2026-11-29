using System;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;

/// <summary>
/// 방 만들기 팝업. 방 이름, 최대 인원, 월드 옵션(브랜치/루프)을 입력받고, UI_Popup_SelectPlayer에서 이름/성별을 확정하면
/// 호스트로 방을 생성하고 게임씬으로 전환한다.
/// 호스트가 월드 시드/옵션을 확정해 세션에 공유하므로, 참가자들이 동일 월드를 생성한다.
/// 버튼 처리는 UI_HUD_LobbyScene과 동일하게 SetDownUpButton + OnButtonUp 방식을 사용.
/// </summary>
public class UI_Popup_MakeRoom : UI_Popup
{
    #region Fields
    [Header("방 이름")]
    [SerializeField] private TMP_InputField RoomNameInput;

    [Header("최대 인원 버튼 (인덱스 순서 = 1~4명)")]
    [SerializeField] private UI_Button[] MaxPlayerButtons;

    [Header("월드 옵션 - 브랜치")]
    [SerializeField] private UI_Button BranchPrevButton;
    [SerializeField] private UI_Button BranchNextButton;
    [SerializeField] private UI_Text BranchValueText;

    [Header("월드 옵션 - 루프")]
    [SerializeField] private UI_Button LoopPrevButton;
    [SerializeField] private UI_Button LoopNextButton;
    [SerializeField] private UI_Text LoopValueText;

    [Header("하단 버튼")]
    [SerializeField] private UI_Button MakeRoomButton;
    [SerializeField] private UI_Button CloseButton;

    // 선택 표시용 색 (선택 버튼만 이미지 알파를 켜고, 미선택 버튼은 알파 0으로 꺼둠)
    private static readonly Color SelectedColor = Color.white;
    private static readonly Color UnselectedColor = new(1f, 1f, 1f, 0f);

    private static readonly WorldBranchSetting[] BranchOptions =
    {
        WorldBranchSetting.Never,
        WorldBranchSetting.Least,
        WorldBranchSetting.Default,
        WorldBranchSetting.Most,
        WorldBranchSetting.Random
    };

    private static readonly WorldLoopSetting[] LoopOptions =
    {
        WorldLoopSetting.Never,
        WorldLoopSetting.Default,
        WorldLoopSetting.Always
    };

    // 선택된 최대 인원 (기본 4명)
    private int _maxPlayers = 4;
    private int _branchIndex = GetDefaultIndex(BranchOptions, WorldBranchSetting.Default);
    private int _loopIndex = GetDefaultIndex(LoopOptions, WorldLoopSetting.Default);
    private bool _continueMode;
    private bool _creating;

    public WorldBranchSetting SelectedBranch => BranchOptions[Mathf.Clamp(_branchIndex, 0, BranchOptions.Length - 1)];
    public WorldLoopSetting SelectedLoop => LoopOptions[Mathf.Clamp(_loopIndex, 0, LoopOptions.Length - 1)];

    public void SetContinueMode()
    {
        _continueMode = true;
        if (RoomNameInput != null && !string.IsNullOrWhiteSpace(Main.Save.PendingLoad?.worldName))
            RoomNameInput.text = Main.Save.PendingLoad.worldName;

        WorldSaveData saved = Main.Save.PendingLoad?.world;
        if (saved != null)
        {
            _branchIndex = GetDefaultIndex(BranchOptions, saved.branch);
            _loopIndex = GetDefaultIndex(LoopOptions, saved.loop);
        }

        RefreshWorldOptions();
    }
    #endregion

    protected override void Start()
    {
        base.Start();

        // 최대 인원 버튼: 인덱스 i → 인원 (i + 1)명
        for (int i = 0; i < MaxPlayerButtons.Length; i++)
        {
            UI_Button button = MaxPlayerButtons[i];
            if (button == null) continue;

            int count = i + 1; // 클로저 캡처 방지용 지역 변수
            button.SetDownUpButton();
            button.OnButtonUp += () => OnSelectMaxPlayers(count);
        }

        BindStepButton(BranchPrevButton, OnClickBranchPrev);
        BindStepButton(BranchNextButton, OnClickBranchNext);
        BindStepButton(LoopPrevButton, OnClickLoopPrev);
        BindStepButton(LoopNextButton, OnClickLoopNext);

        if (MakeRoomButton != null)
        {
            MakeRoomButton.SetDownUpButton();
            MakeRoomButton.OnButtonUp += OnMakeRoom;
        }

        if (CloseButton != null)
        {
            CloseButton.SetDownUpButton();
            CloseButton.OnButtonUp += OnClose;
        }

        RefreshMaxPlayerButtons();
        RefreshWorldOptions();
    }

    private static void BindStepButton(UI_Button button, Action handler)
    {
        if (button == null) return;
        button.SetDownUpButton();
        button.OnButtonUp += handler;
    }

    private void OnClickBranchPrev() => StepBranch(-1);
    private void OnClickBranchNext() => StepBranch(1);
    private void OnClickLoopPrev() => StepLoop(-1);
    private void OnClickLoopNext() => StepLoop(1);

    private void StepBranch(int delta)
    {
        if (_continueMode || _creating) return;
        _branchIndex = WrapIndex(_branchIndex + delta, BranchOptions.Length);
        RefreshWorldOptions();
    }

    private void StepLoop(int delta)
    {
        if (_continueMode || _creating) return;
        _loopIndex = WrapIndex(_loopIndex + delta, LoopOptions.Length);
        RefreshWorldOptions();
    }

    private void RefreshWorldOptions()
    {
        if (BranchValueText != null)
            BranchValueText.Text = NetworkWorldConfig.GetBranchLabel(SelectedBranch);
        if (LoopValueText != null)
            LoopValueText.Text = NetworkWorldConfig.GetLoopLabel(SelectedLoop);

        bool editable = !_continueMode;
        if (BranchPrevButton != null) BranchPrevButton.gameObject.SetActive(editable);
        if (BranchNextButton != null) BranchNextButton.gameObject.SetActive(editable);
        if (LoopPrevButton != null) LoopPrevButton.gameObject.SetActive(editable);
        if (LoopNextButton != null) LoopNextButton.gameObject.SetActive(editable);
    }

    private static int GetDefaultIndex<T>(T[] options, T target)
    {
        int index = Array.IndexOf(options, target);
        return index >= 0 ? index : 0;
    }

    private static int WrapIndex(int index, int length)
    {
        if (length <= 0) return 0;
        int wrapped = index % length;
        return wrapped < 0 ? wrapped + length : wrapped;
    }

    // 최대 인원 선택
    private void OnSelectMaxPlayers(int count)
    {
        _maxPlayers = count;
        RefreshMaxPlayerButtons();
    }

    // 선택된 인원 버튼만 밝게 표시
    private void RefreshMaxPlayerButtons()
    {
        for (int i = 0; i < MaxPlayerButtons.Length; i++)
        {
            if (MaxPlayerButtons[i] == null) continue;
            MaxPlayerButtons[i].SetColor(i + 1 == _maxPlayers ? SelectedColor : UnselectedColor);
        }
    }

    // 방 생성 버튼 → 플레이어 설정 팝업. 거기서 확정해야 실제로 방을 만든다.
    private void OnMakeRoom()
    {
        if (_creating) return;
        if (_continueMode) MakeRoomAsync().Forget();
        else ShowSelectPlayerAsync().Forget();
    }

    private async UniTaskVoid ShowSelectPlayerAsync()
    {
        UI_Popup_SelectPlayer popup = await Extensions.ShowPopup<UI_Popup_SelectPlayer>(clickGuard: true, clickClose: true);
        if (popup == null) return;

        popup.SetOnConfirm(() =>
        {
            // 확정 전에 이 팝업이 닫혔다면 방을 만들지 않는다
            if (this == null) return;
            MakeRoomAsync().Forget();
        });
    }

    // 방 생성 (호스트) → 시드/옵션 세션 공유 → 게임씬 진입

    private async UniTaskVoid MakeRoomAsync()
    {
        if (_creating) return;
        _creating = true;
        try
        {
        string roomName = RoomNameInput != null && !string.IsNullOrWhiteSpace(RoomNameInput.text)
            ? RoomNameInput.text
            : "TestRoom";

        // 호스트가 월드 시드/옵션을 확정 (Random 브랜치는 세션 공유 전에 실제 값으로 고정)
        int seed = UnityEngine.Random.Range(int.MinValue, int.MaxValue);
        WorldBranchSetting branch = NetworkWorldConfig.ResolveBranch(SelectedBranch, seed);
        WorldLoopSetting loop = SelectedLoop;
        WorldSize size = WorldSize.Large;
        if (_continueMode)
        {
            WorldSaveData saved = Main.Save.PendingLoad?.world;
            if (saved == null) { SaveManager.ShowError("이어할 저장 데이터가 없습니다."); return; }
            seed = saved.seed;
            branch = NetworkWorldConfig.ResolveBranch(saved.branch, saved.seed);
            loop = saved.loop;
            size = saved.size;
        }
        else
        {
            Main.Save.BeginNewGame();
            Main.Save.SetWorldName(roomName);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        Debug.Log($"[UI_Popup_MakeRoom] 방 생성: {roomName} (최대 {_maxPlayers}명, seed {seed}, branch {branch}, loop {loop})");
#endif

        // 방 생성 + 옵션을 세션 속성으로 공유
        var props = NetworkWorldConfig.ToProperties(branch, loop, seed, size);
        bool ok = await Main.Network.HostRoomAsync(roomName, _maxPlayers, props);
        if (!ok)
        {
            SaveManager.ShowError("방을 만들지 못했습니다. 다시 시도해주세요.");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.LogWarning($"[UI_Popup_MakeRoom] 방 생성 실패: {roomName}");
#endif
            return;
        }

        // 호스트도 로컬에 동일 옵션 반영 후 게임씬 진입 (이 세션의 기준 시드)
        WorldGenRequest.Set(branch, loop, seed, size, fromHost: true);

        Close();
        Extensions.ChangeScene("GameScene");
        }
        catch (System.Exception e) { SaveManager.ShowError("방 생성 실패: " + e.Message); }
        finally { _creating = false; }
    }

    private void OnClose()
    {
        if (_creating) return;
        if (_continueMode) Main.Save.EndSession();
        Close();
    }
}
