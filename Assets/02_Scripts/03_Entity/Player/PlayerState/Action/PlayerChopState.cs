using UnityEngine;

/// <summary>
/// 벌목 액션. 애니메이터 체인은 원본 Action_Chop_Begin(0.500s) → Loop(1.733s) → Stop(0.567s) = 2.800s를
/// ChopSpeed(2배속)으로 재생하여 1스윙 주기 1.400s, 실제 타격 시점은 액션 시작 0.6665s다.
/// </summary>
public class PlayerChopState : PlayerActionSubStateBase
{
    private const float ChopSpeed = 2f;
    private static readonly int s_beginStateHash = Animator.StringToHash("Action_Chop_Begin");

    public PlayerChopState(PlayerRootStateMachine machine) : base(machine) { }

    protected override int ActionTrigger => Machine.AnimData.AnimHashKey.Chop;
    protected override int LoopStateHash => s_beginStateHash;
    protected override bool UsesToolOnComplete => true;
    protected override bool ShouldLoop => true;

    protected override float SwingRiseDuration => 1.233f / ChopSpeed;    // Begin 0.500 + Loop 최고점 0.733 (원본)
    protected override float SwingStrikeDuration => 0.100f / ChopSpeed;  // Loop 0.733 → 0.833 (원본)
    protected override float SwingRecoverDuration => 1.467f / ChopSpeed; // 타격 1.333 → 액션 종료 2.800 (원본)
}
