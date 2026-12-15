using System;
using Mirror;
using UnityEngine;
using cfg;

public class BubbleGumComponent : UnitComponent, IStudentItemComponent, IUnitComponent, IComponent, IRecycle, IDisposable, IMouthItemUseSettings
{
	public int bigCount;

	public Transform modelTrans;

	public Transform bubbleTrans;

	public float targetScale = 1f;

	public float curScale;

	private bool isInMouth;

	private bool hasBurst;

	public bool KeepProgressOnStop => false;

	public float GetUseDuration(EStudentItemUseType useType)
	{
		return GetBlowDuration(useType);
	}

	public static float GetBlowDuration(EStudentItemUseType useType)
	{
		Item orDefault = Tables.TbItem.GetOrDefault(6014);
		if (orDefault == null)
		{
			return 0f;
		}
		if (useType == EStudentItemUseType.Type1)
		{
			if (!orDefault.UseType1)
			{
				return 0f;
			}
			return orDefault.UseType1Duration;
		}
		if (!orDefault.UseType2)
		{
			return 0f;
		}
		return orDefault.UseType2Duration;
	}

	public static float GetBlowScale(float count)
	{
		return 0.6f + count * 0.4f;
	}

	public static float UpdateBlowScale(float current, float target, float dt)
	{
		return Mathf.MoveTowards(current, target, dt * ConfigManager.PlayerEffectSetting.bubbleGrowSpeed);
	}

	public override void Init(Unit unit)
	{
		base.Init(unit);
		bigCount = 1;
		targetScale = 1f;
		curScale = 1f;
		isInMouth = false;
		hasBurst = false;
	}

	public override void OnBindObj(ObjectModel obj)
	{
		base.OnBindObj(obj);
		modelTrans = obj.GetPart(EUnitPartType.Part1);
		bubbleTrans = obj.GetPart(EUnitPartType.Part2);
		curScale = targetScale;
		ApplyAppearance();
		if (isInMouth && !hasBurst && bigCount > 1)
		{
			base.owner.GetComponent<AnimationComponent>()?.PlayAnim("Eating", ESyncAnimType.Bool, "true");
		}
	}

	public override void OnDisBindObj(ObjectModel obj)
	{
		base.OnDisBindObj(obj);
		modelTrans = null;
		bubbleTrans = null;
	}

	private void ApplyAppearance()
	{
		modelTrans.SafeSetActive(!isInMouth);
		if (!(bubbleTrans == null))
		{
			bubbleTrans.localScale = Vector3.one * (isInMouth ? curScale : ConfigManager.PlayerEffectSetting.bubbleBaseScale);
			bubbleTrans.SafeSetActive(isInMouth && !hasBurst && !IsMouthOccupiedByBalloon());
		}
	}

	private bool IsMouthOccupiedByBalloon()
	{
		MountingPointDataNet mountingPointNet = base.owner.GetData<RoleData>().NetData.MountingPointNet;
		Unit obj = (mountingPointNet.HaveValue ? MonoSingletonT<UnitManager>.Instance.GetUnitByUID(mountingPointNet.MountingUID) : null);
		if (obj == null)
		{
			return false;
		}
		return obj.GetComponent<MouthItemUseComponent>()?.BalloonAvailable == true;
	}

	public void OnItemUseSuccess(Unit user, EStudentItemUseType useType)
	{
		if (!hasBurst)
		{
			DebugUtil.LogI("吹大一圈");
			BubbleGumScaleRequest_C2S bubbleGumScaleRequest_C2S = new BubbleGumScaleRequest_C2S
			{
				unitUID = base.owner.UID,
				curScale = bigCount + 1
			};
			if (MonoSingletonT<NetManager>.Instance.IsHost())
			{
				NetworkConnectionToClient connectByPlayerUID = MonoSingletonT<RoomManager>.Instance.GetConnectByPlayerUID(MonoSingletonT<UnitManager>.Instance.localPlayerUID);
				MonoSingletonT<RoomManager>.Instance.GetUnitMessageHandler().OnBubbleGumScaleRequest(connectByPlayerUID, bubbleGumScaleRequest_C2S);
			}
			else
			{
				MonoSingletonT<RoomManager>.Instance.SendToServer(bubbleGumScaleRequest_C2S);
			}
			ResponseScaleChanged(bubbleGumScaleRequest_C2S.curScale);
			if (user.isLocalPlayer)
			{
				MonoSingletonT<AudioManager>.Instance.PlayOneShot(AudioEvents.sfx_bubbleBlow_sfx);
			}
			if (bigCount >= ConfigManager.PlayerEffectSetting.bubbleMaxBlowCount)
			{
				user.GetComponent<MouthItemUseComponent>()?.FinishBlowing();
			}
		}
	}

	public void OnItemUsing(Unit user, EStudentItemUseType useType)
	{
	}

	public void ResetScore()
	{
		bigCount = 1;
	}

	public void OnItemStopUse(Unit user, EStudentItemUseType useType)
	{
		Burst(user);
	}

	public void Burst(Unit user, bool force = false)
	{
		if (user == null || !user.isLocalPlayer || hasBurst)
		{
			return;
		}
		user.GetComponent<AnimationComponent>()?.PlayAnimSync("Eating", ESyncAnimType.Bool, "false");
		if (bigCount != 1 || force)
		{
			int num = bigCount;
			bigCount = 1;
			hasBurst = true;
			bubbleTrans.SafeSetActive(active: false);
			Item orDefault = Tables.TbItem.GetOrDefault(base.owner.ID);
			if (num > 1 && orDefault != null && orDefault.Effect.Count >= 2)
			{
				float count = orDefault.Effect[0] + orDefault.Effect[1] * (float)num;
				MonoSingletonT<ClassroomManager>.Instance.AddTrickCount(user.UID, count);
			}
			base.owner.GetComponent<AnimationComponent>()?.PlayAnimSync("Eating", ESyncAnimType.Bool, "false");
			PlaySoundRequest request = new PlaySoundRequest
			{
				AudioName = AudioEvents.sfx_bubbleExplode_sfx,
				PlaySoundType = EPlaySoundType.OneShoot,
				Position = base.owner.Position,
				UserUID = base.owner.UID,
				IsTrickVoice = true
			};
			MonoSingletonT<AudioManager>.Instance.PlayOneShot(AudioEvents.sfx_bubbleExplode_sfx, base.owner.Position, request);
			base.owner.GetComponent<StudentItemComponent>()?.ReduceItemDurability();
		}
	}

	public void OnItemStartUse(Unit user, EStudentItemUseType useType)
	{
		if (hasBurst)
		{
			hasBurst = false;
			curScale = (targetScale = 1f);
			ApplyAppearance();
		}
	}

	public void OnItemBeHeld(Unit user)
	{
	}

	public void OnStopHeld(Unit user)
	{
	}

	public void ResponseScaleChanged(int count)
	{
		if (!hasBurst)
		{
			bigCount = count;
			targetScale = GetBlowScale(count);
			OnResponseInMouse();
			base.owner.GetComponent<AnimationComponent>()?.PlayAnim("Eating", ESyncAnimType.Bool, "true");
		}
	}

	public void OnInMouse()
	{
		BubbleInMouseRequest_C2S bubbleInMouseRequest_C2S = new BubbleInMouseRequest_C2S
		{
			unitUID = base.owner.UID
		};
		if (MonoSingletonT<NetManager>.Instance.IsHost())
		{
			NetworkConnectionToClient connectByPlayerUID = MonoSingletonT<RoomManager>.Instance.GetConnectByPlayerUID(MonoSingletonT<UnitManager>.Instance.localPlayerUID);
			MonoSingletonT<RoomManager>.Instance.GetUnitMessageHandler().OnBubbleInMouseRequest(connectByPlayerUID, bubbleInMouseRequest_C2S);
		}
		else
		{
			MonoSingletonT<RoomManager>.Instance.SendToServer(bubbleInMouseRequest_C2S);
		}
		OnResponseInMouse();
	}

	public void OnResponseInMouse()
	{
		if (!isInMouth && !hasBurst)
		{
			isInMouth = true;
			ApplyAppearance();
		}
	}

	public override void OnUpdate(float iDt)
	{
		base.OnUpdate(iDt);
		if (!(bubbleTrans == null) && isInMouth && !hasBurst)
		{
			bubbleTrans.SafeSetActive(!IsMouthOccupiedByBalloon());
			if (!Mathf.Approximately(curScale, targetScale))
			{
				curScale = UpdateBlowScale(curScale, targetScale, iDt);
				bubbleTrans.localScale = Vector3.one * curScale;
			}
		}
	}
}
