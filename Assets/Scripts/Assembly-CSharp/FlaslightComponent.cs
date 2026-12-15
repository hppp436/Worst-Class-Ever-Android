using System.Collections.Generic;
using UnityEngine;

public class FlaslightComponent : UnitComponent
{
	public const int UnitID = 4012;

	public const int Teacher2UnitID = 4016;

	private static readonly Dictionary<Transform, FlaslightComponent> lightOwners = new Dictionary<Transform, FlaslightComponent>();

	private RoleData _roleData;

	private Transform _light;

	private FlashlightBeamPose _beamPose;

	private ulong _boundTeacherUID;

	private bool _mounted;

	internal ulong IssuedTeacherUID { get; private set; }

	private bool OwnsLight
	{
		get
		{
			if ((object)_light != null && lightOwners.TryGetValue(_light, out var value))
			{
				return value == this;
			}
			return false;
		}
	}

	public bool IsHeldBy(Unit teacher)
	{
		if (!base.IsActive || base.owner.backNextFrame || teacher == null || _light == null || !OwnsLight)
		{
			return false;
		}
		MountingPointDataNet mountingPointNet = _roleData.NetData.MountingPointNet;
		if (_boundTeacherUID == teacher.UID && mountingPointNet.HaveValue && mountingPointNet.MountingUID == teacher.UID)
		{
			return mountingPointNet.MountingPoint == EUnitPartType.HandPosition_L;
		}
		return false;
	}

	public override void Init(Unit owner)
	{
		base.Init(owner);
		_roleData = owner.GetData<RoleData>();
		IssuedTeacherUID = _roleData.NetData.MountingPointNet.MountingUID;
	}

	public override void OnActive()
	{
		base.OnActive();
		if (base.owner.isLocal)
		{
			MsgCenter.Register<eCmdType, eClickType, float>(100, GetCmdInput);
		}
	}

	public override void OnPassive()
	{
		base.OnPassive();
		MsgCenter.UnRegister(100, this);
		ReleaseLight();
		MsgCenter.Broadcast(MsgID.OnTeacherFlashlightChanged);
	}

	public override void OnBindObj(ObjectModel obj)
	{
		base.OnBindObj(obj);
		ReleaseLight();
		TryMount();
	}

	public override void OnLateUpdate(float iDt)
	{
		base.OnLateUpdate(iDt);
		if (base.IsActive && !_mounted && base.owner.model != null)
		{
			TryMount();
		}
	}

	private void TryMount()
	{
		MountingPointDataNet mountingPointNet = _roleData.NetData.MountingPointNet;
		Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(mountingPointNet.MountingUID);
		if (!mountingPointNet.HaveValue || unitByUID?.GetPartRoot(EUnitPartType.HandPosition_L) == null)
		{
			return;
		}
		Transform partRoot = base.owner.GetPartRoot(EUnitPartType.ItemHandPos);
		if (partRoot != null)
		{
			mountingPointNet.UseLocalPose = true;
			mountingPointNet.LocalPosition = partRoot.localPosition;
			mountingPointNet.LocalRotation = partRoot.localEulerAngles;
			mountingPointNet.LocalScale = base.owner.transform.localScale;
		}
		base.owner.SetMountingPoint(mountingPointNet, sendMsg: false);
		_mounted = true;
		_light = unitByUID.GetPartRoot(EUnitPartType.Light_Head);
		if (!(_light == null) && (!lightOwners.TryGetValue(_light, out var value) || value._boundTeacherUID != unitByUID.UID || value.owner.UID <= base.owner.UID))
		{
			lightOwners[_light] = this;
			_boundTeacherUID = unitByUID.UID;
			_beamPose = _light.GetComponentInChildren<FlashlightBeamPose>(includeInactive: true);
			if (_beamPose != null)
			{
				CharacterObject characterObject = unitByUID.model as CharacterObject;
				Transform remoteViewOrigin = ((characterObject != null && characterObject.TargetObj != null) ? characterObject.TargetObj.transform : null);
				_beamPose.Bind(unitByUID.GetPartRoot(EUnitPartType.HeadPosition) ?? unitByUID.transform, base.owner.GetPartRoot(EUnitPartType.Part1), unitByUID.transform, base.owner.transform, unitByUID.isLocalPlayer ? unitByUID.GetComponent<CameraComponent>() : null, remoteViewOrigin);
			}
			_light.SafeSetActive(_roleData.NetData.FlashlightOn);
			RefreshTeacherAnimation(_roleData.NetData.FlashlightOn);
			MsgCenter.Broadcast(MsgID.OnTeacherFlashlightChanged);
		}
	}

	private void GetCmdInput(eCmdType cmdType, eClickType clickType, float holdTime)
	{
		if (cmdType != eCmdType.ToggleFlashlight || clickType != eClickType.Down)
		{
			return;
		}
		Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
		ClassroomManager instance = MonoSingletonT<ClassroomManager>.Instance;
		if (localPlayer != null && localPlayer.IsTeacher && IsHeldBy(localPlayer) && instance.SupportsTeacherFlashlight && (instance.curState == EClassroomState.Prepare || instance.curState == EClassroomState.Classing || instance.curState == EClassroomState.ClassFinish))
		{
			FlashlightStateRequest_C2S flashlightStateRequest_C2S = new FlashlightStateRequest_C2S
			{
				unitUID = base.owner.UID,
				teacherUID = localPlayer.UID,
				active = !_roleData.NetData.FlashlightOn
			};
			if (NetRuntime.IsServer)
			{
				MonoSingletonT<RoomManager>.Instance.GetUnitMessageHandler().OnFlashlightStateRequest(null, flashlightStateRequest_C2S);
				return;
			}
			ApplyLightState(flashlightStateRequest_C2S.active);
			MonoSingletonT<RoomManager>.Instance.SendToServer(flashlightStateRequest_C2S);
		}
	}

	public void ApplyLightState(bool active)
	{
		bool flag = _roleData.NetData.FlashlightOn != active;
		_roleData.NetData.FlashlightOn = active;
		if (!(_light == null) && OwnsLight)
		{
			_light.SafeSetActive(active);
			RefreshTeacherAnimation(active);
			if (flag)
			{
				AudioEvents eventName = (active ? AudioEvents.sfx_flashlightOn_sfx : AudioEvents.sfx_flashlightOff_sfx);
				MonoSingletonT<AudioManager>.Instance.PlayOneShot(eventName, _light.position);
			}
		}
	}

	private void RefreshTeacherAnimation(bool active)
	{
		MonoSingletonT<UnitManager>.Instance.GetUnitByUID(_boundTeacherUID)?.GetComponent<AnimationComponent>()?.PlayAnim(Animator.StringToHash("Light"), ESyncAnimType.Bool, 0, 0f, active);
	}

	public override void OnDisBindObj(ObjectModel obj)
	{
		base.OnDisBindObj(obj);
		ReleaseLight();
		MsgCenter.Broadcast(MsgID.OnTeacherFlashlightChanged);
	}

	private void ReleaseLight()
	{
		if (OwnsLight)
		{
			lightOwners.Remove(_light);
			_light.SafeSetActive(active: false);
			if (_beamPose != null)
			{
				_beamPose.ClearBinding();
			}
			RefreshTeacherAnimation(active: false);
		}
		_beamPose = null;
		_light = null;
		_boundTeacherUID = 0uL;
		_mounted = false;
	}

	public override void OnRecycle()
	{
		base.OnRecycle();
		MsgCenter.UnRegister(100, this);
		ReleaseLight();
		_roleData = null;
		IssuedTeacherUID = 0uL;
		base.IsActive = false;
		base.owner = null;
	}
}
