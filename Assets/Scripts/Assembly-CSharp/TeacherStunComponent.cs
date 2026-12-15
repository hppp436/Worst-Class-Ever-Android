using UnityEngine;

public sealed class TeacherStunComponent : UnitComponent
{
	private float remaining;

	private bool slipping;

	private ulong pendingReleaseUID;

	private float releaseRetryDelay;

	private bool projectileStun;

	private EClassroomState projectileStunStartState;

	private const string ProjectileTip = "ProjectileStun";

	public bool IsStunned => remaining > 0f;

	public float RemainingStunTime => Mathf.Max(0f, remaining);

	public override void OnActive()
	{
		remaining = 0f;
		pendingReleaseUID = 0uL;
		slipping = false;
		projectileStun = false;
		base.owner.GetComponent<CameraComponent>()?.ClearStunHitEffect();
	}

	public void GetStun()
	{
		if (!projectileStun)
		{
			base.owner.GetComponent<CameraComponent>()?.CancelBananaSlipCamera();
			slipping = false;
			ApplyStun();
			ApplyStunVisuals();
		}
	}

	public void GetSlip()
	{
		if (!projectileStun)
		{
			slipping = true;
			ApplyStun();
			ApplyStunVisuals();
		}
	}

	public bool TryGetProjectileStun(float duration)
	{
		if (IsStunned || duration <= 0f || float.IsNaN(duration) || float.IsInfinity(duration))
		{
			return false;
		}
		projectileStun = true;
		projectileStunStartState = MonoSingletonT<ClassroomManager>.Instance.curState;
		slipping = false;
		base.owner.GetComponent<CameraComponent>()?.CancelBananaSlipCamera();
		ApplyStun(duration);
		ApplyStunVisuals();
		RefreshProjectileTip();
		return true;
	}

	private void RefreshProjectileTip()
	{
		if (projectileStun && base.owner.isLocalPlayer)
		{
			MonoSingletonT<GameNotifyManager>.Instance.ShowPersistentTip("ProjectileStun", string.Format(SingletonT<LocalizationMgr>.Instance.GetText("Taser_Stunned"), Mathf.CeilToInt(remaining)));
		}
	}

	public override void OnBindObj(ObjectModel obj)
	{
		base.OnBindObj(obj);
		if (IsStunned)
		{
			ApplyStunVisuals();
		}
	}

	private void ApplyStunVisuals()
	{
		AnimationComponent component = base.owner.GetComponent<AnimationComponent>();
		component?.PlayAnim("IsMoving", ESyncAnimType.Bool, "false");
		component?.PlayAnim("Stun", ESyncAnimType.Bool, "true");
		component?.PlayAnim("StunHit");
		component?.ResetTeacherAnim();
		EffectComponent component2 = base.owner.GetComponent<EffectComponent>();
		if (base.owner.isLocalPlayer)
		{
			component2?.AddEffect(100004, 1f, Vector3.up, base.owner.transform, remaining);
			return;
		}
		Transform partRoot = base.owner.GetPartRoot(EUnitPartType.HeadEffect);
		if (partRoot != null)
		{
			component2?.AddEffect(100004, 1f, Vector3.zero, partRoot, remaining);
		}
	}

	private void ApplyStun(float duration = -1f)
	{
		remaining = Mathf.Max(0.1f, (duration > 0f) ? duration : ConfigManager.TeacherSetting.teacherStunDuration);
		base.owner.GetComponent<InputComponent>()?.ForceStopMove();
		base.owner.GetComponent<ForceComponent>()?.SetVelocity(Vector3.zero, includeY: false);
		if (base.owner.isLocalPlayer && base.owner.CurState() == 1)
		{
			base.owner.ChangeState(EUnitFsmStateType.PlayerIdle);
		}
		if (MonoSingletonT<NetManager>.Instance.IsHost())
		{
			pendingReleaseUID = base.owner.GetComponent<CatchComponent>()?.catchedUnitUID ?? 0;
			if (pendingReleaseUID != 0L)
			{
				ReleaseStunnedCatch();
			}
		}
		if (base.owner.isLocalPlayer)
		{
			MsgCenter.Broadcast(MsgID.OnHoldStateChanged, argument0: false, 0f);
			base.owner.GetComponent<CameraComponent>()?.ShowStunHitEffect();
		}
	}

	private void ReleaseStunnedCatch()
	{
		CatchComponent component = base.owner.GetComponent<CatchComponent>();
		if (component?.catchedUnitUID == pendingReleaseUID && MonoSingletonT<NetManager>.Instance.IsHost())
		{
			MonoSingletonT<RoomManager>.Instance.GetSkillMessageHandler().OnStudentReleaseMessageRequest(null, new StudentReleaseMessageRequest_C2S
			{
				teacherUID = base.owner.UID,
				studentUID = pendingReleaseUID
			}, notifyIfBlocked: false);
		}
		if (component?.catchedUnitUID != pendingReleaseUID)
		{
			pendingReleaseUID = 0uL;
		}
		releaseRetryDelay = 0.25f;
	}

	public override void OnUpdate(float dt)
	{
		if (pendingReleaseUID != 0L)
		{
			releaseRetryDelay -= dt;
			if (releaseRetryDelay <= 0f)
			{
				ReleaseStunnedCatch();
			}
		}
		if (!IsStunned)
		{
			return;
		}
		if ((projectileStun && MonoSingletonT<ClassroomManager>.Instance.curState != projectileStunStartState) || (!projectileStun && !slipping && !ConfigManager.PlayerSetting.balloon.testAllowFreeUse && MonoSingletonT<ClassroomManager>.Instance.curState != EClassroomState.Classing))
		{
			ClearStun(interrupted: true);
			return;
		}
		remaining = Mathf.Max(0f, remaining - dt);
		base.owner.GetComponent<InputComponent>()?.ForceStopMove();
		RefreshProjectileTip();
		if (!IsStunned)
		{
			ClearStun();
		}
	}

	private void ClearStun(bool interrupted = false)
	{
		remaining = 0f;
		if (interrupted)
		{
			pendingReleaseUID = 0uL;
		}
		projectileStun = false;
		if (base.owner.isLocalPlayer)
		{
			MonoSingletonT<GameNotifyManager>.Instance.HidePersistentTip("ProjectileStun");
		}
		base.owner.GetComponent<CameraComponent>()?.CancelBananaSlipCamera();
		AnimationComponent component = base.owner.GetComponent<AnimationComponent>();
		component?.PlayAnim("Stun", ESyncAnimType.Bool, "false");
		if (interrupted)
		{
			component?.PlayAnim("StunInterrupt");
		}
		base.owner.GetComponent<EffectComponent>()?.RemoveEffect(100004);
		slipping = false;
		base.owner.GetComponent<CameraComponent>()?.ClearStunHitEffect();
	}

	public override void OnResetData()
	{
		ClearStun(interrupted: true);
	}

	public override void OnPassive()
	{
		ClearStun(interrupted: true);
	}
}
