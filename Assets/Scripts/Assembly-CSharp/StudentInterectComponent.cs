using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Mirror;
using UnityEngine;

public class StudentInterectComponent : UnitComponent, IInterectComponent, IUnitComponent, IComponent, IRecycle, IDisposable
{
	private const float PliersRescueDurationMultiplier = 0.7f;

	public Vector3 tempV31;

	public Vector3 tempV32;

	private bool _isReleasing;

	private float _releaseTime;

	private float _recentRescuePenalty;

	private eCmdType _rescueCommand;

	private ulong _rescuePliersUID;

	private ulong _rescuePillarUID;

	private uint _rescueBindingVersion;

	internal bool IsReleasing => _isReleasing;

	public override void OnBindObj(ObjectModel obj)
	{
		base.OnBindObj(obj);
	}

	public void GetInterectShow(ref List<InterectData> interectDatas)
	{
		interectDatas.Clear();
		if (BeCatchedComponent.CanTeacherTakeNpcShield(MonoSingletonT<UnitManager>.Instance.localPlayer, base.owner))
		{
			interectDatas.Add(new InterectData(eCmdType.Interect1, SingletonT<LocalizationMgr>.Instance.GetText("Unit_Interact_TakeStunnedShieldStudent")));
		}
		else if (BeCatchedComponent.CanGrabNpcShield(MonoSingletonT<UnitManager>.Instance.localPlayer, base.owner))
		{
			if (PliersComponent.FindHeld(MonoSingletonT<UnitManager>.Instance.localPlayer) != null)
			{
				interectDatas.Add(new InterectData(eCmdType.Interect1, SingletonT<LocalizationMgr>.Instance.GetText("Unit_Interact_PliersGrab"))
				{
					displayCommand = eCmdType.UseItem
				});
			}
			else
			{
				interectDatas.Add(new InterectData(eCmdType.Interect1, SingletonT<LocalizationMgr>.Instance.GetText("Unit_Interact_GrabStudentShieldTest")));
			}
		}
		else if (base.owner.CurState() == 103)
		{
			if (!MonoSingletonT<UnitManager>.Instance.localPlayer.IsStun && MonoSingletonT<UnitManager>.Instance.localPlayer.CurState() != 103)
			{
				interectDatas.Add(new InterectData(eCmdType.Interect1, SingletonT<LocalizationMgr>.Instance.GetText("Unit_Interact_Release")));
			}
		}
		else if (base.owner.CurState() != 102 && MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing && base.owner.IsStun)
		{
			interectDatas.Add(new InterectData(eCmdType.Interect1, SingletonT<LocalizationMgr>.Instance.GetText("Unit_Interact_Catch")));
		}
	}

	public void Interect(eCmdType cmdType, eClickType eClickType, float holdTime)
	{
		Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
		if (BeCatchedComponent.CanTeacherTakeNpcShield(localPlayer, base.owner))
		{
			if (cmdType == eCmdType.Interect1 && eClickType == eClickType.Down)
			{
				DealArrestEffect();
			}
		}
		else if (BeCatchedComponent.CanGrabNpcShield(localPlayer, base.owner))
		{
			if (!localPlayer.IsSitting && cmdType == eCmdType.Interect1 && eClickType == eClickType.Down)
			{
				localPlayer.GetComponent<BeCatchedComponent>().RequestNpcShield(base.owner, release: false);
			}
		}
		else if (base.owner.CurState() == 103)
		{
			if (cmdType == eCmdType.Interect1 && eClickType == eClickType.Down)
			{
				if (MonoSingletonT<UnitManager>.Instance.localPlayer.IsStun || MonoSingletonT<UnitManager>.Instance.localPlayer.CurState() == 103)
				{
					StopRescue();
					return;
				}
				if (!TryStartPliersRescue(localPlayer, cmdType) && _rescuePliersUID == 0L)
				{
					StartRescue(localPlayer, cmdType);
				}
			}
			if (_isReleasing && cmdType == _rescueCommand && eClickType == eClickType.Release)
			{
				StopRescue();
			}
		}
		else if (base.owner.CurState() != 102 && MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing && base.owner.IsStun && cmdType == eCmdType.Interect1 && eClickType == eClickType.Down)
		{
			DealArrestEffect();
		}
	}

	public void DealArrestEffect()
	{
		if (MonoSingletonT<UnitManager>.Instance.localPlayer.CurrentCatchUnit != null || !MonoSingletonT<UnitManager>.Instance.localPlayer.IsTeacher)
		{
			return;
		}
		tempV31 = MonoSingletonT<UnitManager>.Instance.localPlayer.Position;
		tempV32 = base.owner.Position;
		tempV31.y = 0f;
		tempV32.y = 0f;
		if (Vector3.Distance(tempV32, tempV31) > ConfigManager.TeacherSetting.arrestDistance)
		{
			return;
		}
		SkillComponent component = MonoSingletonT<UnitManager>.Instance.localPlayer.GetComponent<SkillComponent>();
		if (component == null || !component.CheckCatchEnergy())
		{
			return;
		}
		BeCatchedComponent component2 = base.owner.GetComponent<BeCatchedComponent>();
		if (component2 != null && component2.IsNpcShield)
		{
			Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
			if (BeCatchedComponent.CanTeacherTakeNpcShield(localPlayer, base.owner))
			{
				NpcShieldRequest_C2S npcShieldRequest_C2S = new NpcShieldRequest_C2S
				{
					carrierUID = localPlayer.UID,
					npcUID = base.owner.UID,
					takeByTeacher = true
				};
				if (MonoSingletonT<NetManager>.Instance.IsHost())
				{
					MonoSingletonT<RoomManager>.Instance.GetSkillMessageHandler().OnNpcShieldRequest(null, npcShieldRequest_C2S);
				}
				else
				{
					MonoSingletonT<RoomManager>.Instance.SendToServer(npcShieldRequest_C2S);
				}
			}
		}
		else
		{
			UseSkillMessageRequest_C2S useSkillMessageRequest_C2S = new UseSkillMessageRequest_C2S
			{
				skillID = 3,
				targetUID = base.owner.UID,
				userUID = MonoSingletonT<UnitManager>.Instance.localPlayerUID
			};
			if (MonoSingletonT<NetManager>.Instance.IsHost())
			{
				NetworkConnectionToClient connectByPlayerUID = MonoSingletonT<RoomManager>.Instance.GetConnectByPlayerUID(MonoSingletonT<UnitManager>.Instance.localPlayerUID);
				MonoSingletonT<RoomManager>.Instance.GetSkillMessageHandler().OnUseSkillMessageRequest(connectByPlayerUID, useSkillMessageRequest_C2S);
			}
			else
			{
				MonoSingletonT<RoomManager>.Instance.SendToServer(useSkillMessageRequest_C2S);
			}
		}
	}

	public void OnSelect(Unit from, RaycastHit hit)
	{
		if (!SingletonT<UIManager>.Instance.IsUIOpen(EUIWindowType.Interection))
		{
			SingletonT<UIManager>.Instance.ShowUI(EUIWindowType.Interection, new UIInterectData
			{
				Target = base.owner
			}).Forget();
			MsgCenter.Broadcast(310, argument0: true);
		}
	}

	internal bool TryStartPliersRescue(Unit rescuer, eCmdType command)
	{
		if (base.owner.CurState() != 103)
		{
			return false;
		}
		PliersComponent pliersComponent = rescuer.GetComponent<BeCatchedComponent>()?.FindPliersForRescue();
		if (pliersComponent == null)
		{
			return false;
		}
		MountingPointDataNet mountingPointNet = base.owner.GetData<RoleData>().NetData.MountingPointNet;
		PunishPillarComponent punishPillarComponent = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(mountingPointNet.MountingUID)?.GetComponent<PunishPillarComponent>();
		if (punishPillarComponent == null || !punishPillarComponent.TryGetRescuePoint(base.owner, base.owner.Position, out var _))
		{
			return false;
		}
		if (!_isReleasing)
		{
			_rescuePliersUID = pliersComponent.owner.UID;
			_rescuePillarUID = punishPillarComponent.owner.UID;
			_rescueBindingVersion = punishPillarComponent.BindingVersion;
			StartRescue(rescuer, command);
		}
		return true;
	}

	private void StartRescue(Unit rescuer, eCmdType command)
	{
		_releaseTime = 0f;
		_isReleasing = true;
		PlayerInvisibilityComponent component = rescuer.GetComponent<PlayerInvisibilityComponent>();
		if (component != null)
		{
			component.LocalRescue = this;
		}
		_rescueCommand = command;
		_recentRescuePenalty = PunishPillarComponent.GetRecentRescuePenalty(rescuer);
	}

	private void StopRescue()
	{
		_releaseTime = 0f;
		_isReleasing = false;
		_rescuePliersUID = 0uL;
		_rescuePillarUID = 0uL;
		_rescueBindingVersion = 0u;
		MsgCenter.Broadcast(MsgID.OnHoldStateChanged, argument0: false, 0f);
	}

	public override void OnPassive()
	{
		if (_isReleasing)
		{
			StopRescue();
		}
	}

	public override void OnResetData()
	{
		if (_isReleasing)
		{
			StopRescue();
		}
	}

	private void ReleaseStudent(Unit catcher)
	{
		StudentReleaseMessageRequest_C2S studentReleaseMessageRequest_C2S = new StudentReleaseMessageRequest_C2S
		{
			teacherUID = (catcher.IsTeacher ? catcher.UID : 0),
			pillarUID = catcher.UID,
			studentUID = base.owner.UID,
			pliersUID = _rescuePliersUID,
			pillarBindingVersion = _rescueBindingVersion
		};
		StopRescue();
		if (MonoSingletonT<NetManager>.Instance.IsHost())
		{
			NetworkConnectionToClient connectByPlayerUID = MonoSingletonT<RoomManager>.Instance.GetConnectByPlayerUID(MonoSingletonT<UnitManager>.Instance.localPlayerUID);
			MonoSingletonT<RoomManager>.Instance.GetSkillMessageHandler().OnStudentReleaseMessageRequest(connectByPlayerUID, studentReleaseMessageRequest_C2S);
		}
		else
		{
			MonoSingletonT<RoomManager>.Instance.SendToServer(studentReleaseMessageRequest_C2S);
		}
	}

	public void OnDisSelect()
	{
		if (SingletonT<UIManager>.Instance.IsUIOpen(EUIWindowType.Interection))
		{
			SingletonT<UIManager>.Instance.CloseUI(EUIWindowType.Interection);
			MsgCenter.Broadcast(310, argument0: false);
		}
		StopRescue();
	}

	public void OnUse(bool use, bool result)
	{
	}

	public override void OnUpdate(float iDt)
	{
		base.OnUpdate(iDt);
		if (!_isReleasing)
		{
			return;
		}
		Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
		if (localPlayer == null || localPlayer.IsStun || localPlayer.IsControllingRemoteDevice || base.owner.CurState() != 103)
		{
			StopRescue();
			return;
		}
		Unit unit = base.owner.GetComponent<BeCatchedComponent>()?.catcher;
		if (_rescuePliersUID != 0L)
		{
			unit = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(_rescuePillarUID);
			PunishPillarComponent punishPillarComponent = unit?.GetComponent<PunishPillarComponent>();
			if (!MonoSingletonT<InputManager>.Instance.IsUseActionPressed(_rescueCommand) || MonoSingletonT<TargetManager>.Instance.SearchInterectTarget(out var _) != base.owner || localPlayer.GetComponent<BeCatchedComponent>()?.FindPliersForRescue()?.owner.UID != _rescuePliersUID || punishPillarComponent == null || (_rescueBindingVersion != 0 && punishPillarComponent.BindingVersion != _rescueBindingVersion) || !punishPillarComponent.TryGetRescuePoint(base.owner, base.owner.Position, out var _))
			{
				StopRescue();
				return;
			}
		}
		_releaseTime += iDt;
		float num = PunishPillarComponent.GetRescueDuration(_recentRescuePenalty);
		if (_rescuePliersUID != 0L)
		{
			num *= 0.7f;
		}
		float argument = ((num > 0f) ? Mathf.Clamp01(_releaseTime / num) : 1f);
		MsgCenter.Broadcast(MsgID.OnHoldStateChanged, argument0: true, argument);
		if ((num <= 0f || _releaseTime >= num) && unit != null && unit.GetComponent<PunishPillarComponent>() != null)
		{
			bool num2 = _rescuePliersUID != 0;
			ReleaseStudent(unit);
			if (!num2)
			{
				OnDisSelect();
			}
		}
	}
}
