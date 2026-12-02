using UnityEngine;

/// <summary>
/// 채굴 액션. 애니메이터 체인은 원본 Action_Mine_Begin(0.500s) → Loop(1.667s) → Stop(0.567s) = 2.734s를
/// MineSpeed(2배속)으로 재생하여 1스윙 주기 1.367s, 실제 타격 시점은 액션 시작 0.6665s다.
/// </summary>
public class PlayerMineState : PlayerActionSubStateBase
{
    private const float MineSpeed = 2f;
    private static readonly int s_beginStateHash = Animator.StringToHash("Action_Mine_Begin");

    public PlayerMineState(PlayerRootStateMachine machine) : base(machine) { }

    protected override int ActionTrigger => Machine.AnimData.AnimHashKey.Mine;
    protected override int LoopStateHash => s_beginStateHash;
    protected override bool UsesToolOnComplete => true;
    protected override bool ShouldLoop => true;

    protected override float SwingRiseDuration => 1.233f / MineSpeed;    // Begin 0.500 + Loop 최고점 0.733 (원본)
    protected override float SwingStrikeDuration => 0.100f / MineSpeed;  // Loop 0.733 → 0.833 (원본)
    protected override float SwingRecoverDuration => 1.401f / MineSpeed; // 타격 1.333 → 액션 종료 2.734 (원본)
}
