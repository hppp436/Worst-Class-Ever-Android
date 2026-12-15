using UnityEngine;

public class StudentStunComponent : UnitComponent
{
	private float stunTime;

	private float recoveryTime;

	private bool projectileStun;

	private const string ProjectileTip = "ProjectileStun";

	public bool isStuned;

	public bool isRecovery;

	public float RemainingStunTime
	{
		get
		{
			if (!isStuned)
			{
				return 0f;
			}
			return Mathf.Max(0f, stunTime) + Mathf.Max(0f, recoveryTime);
		}
	}

	public bool TryGetProjectileStun(float duration)
	{
		if (isStuned || duration <= 0f || float.IsNaN(duration) || float.IsInfinity(duration))
		{
			return false;
		}
		BeCatchedComponent component = base.owner.GetComponent<BeCatchedComponent>();
		if (component != null && component.IsNpcShield)
		{
			if (component.IsNpcShieldStunned)
			{
				return false;
			}
			component.ApplyNpcShieldStun(duration);
			return true;
		}
		projectileStun = true;
		base.owner.GetComponent<CameraComponent>()?.CancelBananaSlipCamera();
		base.owner.GetComponent<MouthItemUseComponent>()?.InterruptBubbleGum();
		base.owner.GetComponent<MouthItemUseComponent>()?.InterruptBalloonByChalk();
		base.owner.GetComponent<ForceComponent>()?.SetVelocity(Vector3.zero, includeY: false);
		ApplyStun(duration, 0f);
		RefreshProjectileTip();
		return true;
	}

	private void RefreshProjectileTip()
	{
		if (projectileStun && base.owner.isLocalPlayer)
		{
			MonoSingletonT<GameNotifyManager>.Instance.ShowPersistentTip("ProjectileStun", string.Format(SingletonT<LocalizationMgr>.Instance.GetText("Taser_Stunned"), Mathf.CeilToInt(RemainingStunTime)));
		}
	}

	private void ClearProjectileStun()
	{
		projectileStun = false;
		if (base.owner.isLocalPlayer)
		{
			MonoSingletonT<GameNotifyManager>.Instance.HidePersistentTip("ProjectileStun");
		}
	}

	public void GetStun(EStunType stunType, float horizontalSlashStunReduction = 0f)
	{
		if (MonoSingletonT<NetManager>.Instance.IsHost())
		{
			StudentGetStunResponse_S2C studentGetStunResponse_S2C = new StudentGetStunResponse_S2C
			{
				unitUID = base.owner.UID,
				isStun = true,
				stunType = stunType,
				horizontalSlashStunReduction = horizontalSlashStunReduction
			};
			MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(studentGetStunResponse_S2C);
			MonoSingletonT<RoomManager>.Instance.GetUnitMessageHandler().OnStudentGetStunResponse(studentGetStunResponse_S2C);
		}
		else
		{
			DealStunEffect(stunType);
			StudentGetStunRequest_C2S message = new StudentGetStunRequest_C2S
			{
				unitUID = base.owner.UID,
				isStun = true,
				stunType = stunType
			};
			MonoSingletonT<RoomManager>.Instance.SendToServer(message);
		}
	}

	public void OnResponseStunState(bool isStun, EStunType stunType, float horizontalSlashStunReduction)
	{
		if (isStun)
		{
			DealStunEffect(stunType, horizontalSlashStunReduction);
		}
	}

	public void DealStunEffect(EStunType stunType, float horizontalSlashStunReduction = 0f)
	{
		if (!projectileStun)
		{
			bool flag = stunType == EStunType.Chalk || stunType == EStunType.Sword;
			if (flag)
			{
				base.owner.GetComponent<CameraComponent>()?.CancelBananaSlipCamera();
				base.owner.GetComponent<MouthItemUseComponent>()?.InterruptBubbleGum();
				base.owner.GetComponent<MouthItemUseComponent>()?.InterruptBalloonByChalk();
			}
			float num = (flag ? StudentNumBalanceConfig.GetTeacherAttackStunDuration() : ConfigManager.TeacherSetting.studentStunDuration);
			if (stunType == EStunType.Sword && horizontalSlashStunReduction > 0f)
			{
				num *= 1f - Mathf.Clamp01(horizontalSlashStunReduction);
			}
			BeCatchedComponent component = base.owner.GetComponent<BeCatchedComponent>();
			if (component != null && component.IsNpcShield)
			{
				component.ApplyNpcShieldStun(num);
				return;
			}
			float num2 = (flag ? Mathf.Clamp(ConfigManager.TeacherSetting.chalkStunRecoveryTime, 0f, Mathf.Max(0f, num - 0.1f)) : 0f);
			ApplyStun(num - num2, num2);
		}
	}

	private void ApplyStun(float duration, float recoveryDuration)
	{
		base.owner.GetComponent<StudentExpressionComponent>()?.InterruptForStateChange();
		stunTime = Mathf.Max(0.1f, duration);
		recoveryTime = Mathf.Max(0f, recoveryDuration);
		AnimationComponent component = base.owner.GetComponent<AnimationComponent>();
		component?.ResetAnim("StunInterrupt");
		component?.PlayAnim("IsMoving", ESyncAnimType.Bool, "false");
		component?.PlayAnim("Stun", ESyncAnimType.Bool, "true");
		component?.PlayAnim("StunHit");
		base.owner.GetComponent<InputComponent>()?.ForceStopMove();
		if (base.owner.isLocalPlayer && base.owner.CurState() == 1)
		{
			base.owner.ChangeState(EUnitFsmStateType.PlayerIdle);
		}
		DropNpcHeldItemOnStun();
		base.owner.GetComponent<StudentNPCComponent>()?.StopNPCAction(stopSitting: false);
		base.owner.GetComponent<CameraComponent>()?.ResetCameraRotation();
		if (base.owner.isLocalPlayer)
		{
			base.owner.GetComponent<EffectComponent>()?.AddEffect(100004, 1f, Vector3.up, base.owner.transform, stunTime + recoveryTime);
		}
		else
		{
			Transform partRoot = base.owner.GetPartRoot(EUnitPartType.HeadEffect);
			if (partRoot != null)
			{
				base.owner.GetComponent<EffectComponent>()?.AddEffect(100004, 1f, Vector3.zero, partRoot, stunTime + recoveryTime);
			}
		}
		isStuned = true;
		base.owner.GetComponent<MouthItemUseComponent>()?.OnOwnerStunned();
		base.owner.GetComponent<StudentCrawlComponent>()?.ApplyCrawling(crawling: false);
		isRecovery = false;
		if (base.owner.isLocalPlayer)
		{
			base.owner.GetComponent<CameraComponent>()?.ShowStunHitEffect();
			MsgCenter.Broadcast(MsgID.OnHoldStateChanged, argument0: false, 0f);
			base.owner.GetComponent<StudentItemUseComponent>()?.ForceDropItem();
			base.owner.GetComponent<MouthItemUseComponent>()?.ForceDropItem();
		}
		base.owner.GetComponent<AnimationComponent>()?.ResetToSitIdleAnim();
		EndPotionsOnStun();
		RefreshSelectedInterect();
	}

	internal void DropNpcHeldItemOnStun()
	{
		if (base.owner.UnitSubType == EUnitSubType.Student_NPC && NetRuntime.IsServer)
		{
			base.owner.GetComponent<StudentItemUseComponent>()?.ForceDropItem();
		}
	}

	internal void EndPotionsOnStun()
	{
		base.owner.GetComponent<PlayerInvisibilityComponent>()?.EndPotion();
		base.owner.GetComponent<PlayerShrinkComponent>()?.EndPotion();
	}

	public void OnStunRecovery()
	{
		base.owner.GetComponent<AnimationComponent>()?.PlayAnim("Stun", ESyncAnimType.Bool, "false");
		isRecovery = true;
		if (recoveryTime <= 0f)
		{
			OnStunFinished();
		}
	}

	public void OnStunFinished()
	{
		ClearProjectileStun();
		base.owner.GetComponent<CameraComponent>()?.CancelBananaSlipCamera();
		base.owner.GetComponent<CameraComponent>()?.ClearStunHitEffect();
		base.owner.GetComponent<EffectComponent>()?.RemoveEffect(100004);
		isStuned = false;
		isRecovery = false;
		base.owner.GetComponent<StudentNPCComponent>()?.StartNPCAction();
		RefreshSelectedInterect();
	}

	private void RefreshSelectedInterect()
	{
		Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
		if (base.owner != null && base.owner.isActived && localPlayer != null && localPlayer.GetComponent<TargetComponent>()?.curSelectTarget == base.owner)
		{
			(SingletonT<UIManager>.Instance.GetOpenUI(EUIWindowType.Interection) as UIInterectionView)?.RefreshInterect(base.owner);
		}
	}

	public void InterruptStun()
	{
		ClearProjectileStun();
		base.owner.GetComponent<CameraComponent>()?.CancelBananaSlipCamera();
		isStuned = false;
		isRecovery = false;
		stunTime = 0f;
		recoveryTime = 0f;
		AnimationComponent component = base.owner.GetComponent<AnimationComponent>();
		component?.ResetAnim("StunHit");
		component?.PlayAnim("Stun", ESyncAnimType.Bool, "false");
		component?.PlayAnim("StunInterrupt");
		base.owner.GetComponent<EffectComponent>()?.RemoveEffect(100004);
		base.owner.GetComponent<CameraComponent>()?.ClearStunHitEffect();
	}

	public override void OnUpdate(float iDt)
	{
		base.OnUpdate(iDt);
		if (!isStuned)
		{
			return;
		}
		if (stunTime > 0f)
		{
			stunTime -= iDt;
			if (stunTime <= 0f)
			{
				OnStunRecovery();
			}
		}
		else if (recoveryTime > 0f && isRecovery)
		{
			recoveryTime -= iDt;
			if (recoveryTime <= 0f)
			{
				OnStunFinished();
			}
		}
		RefreshProjectileTip();
	}

	public override void OnResetData()
	{
		base.OnResetData();
		OnPassive();
	}

	public override void OnPassive()
	{
		base.OnPassive();
		InterruptStun();
	}
}
