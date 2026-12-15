using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Mirror;
using UnityEngine;

public class PunishPillarComponent : UnitComponent, IInterectComponent, IUnitComponent, IComponent, IRecycle, IDisposable
{
	public Unit bindStudent { get; private set; }

	public ulong BoundStudentUID { get; private set; }

	public uint BindingVersion { get; private set; }

	internal bool TryGetPrisoner(Vector3 hitPoint, out Unit student, out Vector3 interactionPoint)
	{
		student = bindStudent;
		return TryGetRescuePoint(student, hitPoint, out interactionPoint);
	}

	internal bool TryGetRescuePoint(Unit student, Vector3 hitPoint, out Vector3 interactionPoint)
	{
		interactionPoint = hitPoint;
		if (student?.transform == null || !student.isActived || student.IsDead || !student.IsStudent || student.CurState() != 103 || base.owner?.transform == null || !base.owner.isActived || base.owner.IsDead)
		{
			return false;
		}
		MountingPointDataNet mountingPointDataNet = student.GetData<RoleData>()?.NetData.MountingPointNet ?? default(MountingPointDataNet);
		if (!mountingPointDataNet.HaveValue || mountingPointDataNet.MountingUID != base.owner.UID || mountingPointDataNet.MountingPoint != EUnitPartType.Part1 || !student.transform.TryGetComponent<CapsuleCollider>(out var component) || !component.enabled)
		{
			return false;
		}
		if ((bindStudent != null && bindStudent != student) || (NetRuntime.IsServer && (bindStudent != student || student.GetComponent<BeCatchedComponent>()?.catcher != base.owner)))
		{
			return false;
		}
		interactionPoint = component.ClosestPoint(hitPoint);
		return true;
	}

	internal static float GetRecentRescuePenalty(Unit rescuer)
	{
		if (rescuer == null || !rescuer.isPlayer || !rescuer.IsStudent || (rescuer.GetComponent<BeCatchedComponent>()?.RecentRescuePenaltyUntil ?? 0.0) <= NetworkTime.time)
		{
			return 0f;
		}
		return StudentNumBalanceConfig.GetRecentRescueExtraTime(MonoSingletonT<UnitManager>.Instance.StudentCount);
	}

	internal static float GetRescueDuration(float recentRescuePenalty = 0f)
	{
		int num = MonoSingletonT<UnitManager>.Instance.StudentCount - MonoSingletonT<ClassroomManager>.Instance.catchedPlayerList.Count;
		RoomRuleDataManager instance = SingletonT<RoomRuleDataManager>.Instance;
		return Mathf.Max(0f, instance.GetCurrentFloatValue(ERoomRuleId.StudentJYJCSJ) + (float)num * instance.GetCurrentFloatValue(ERoomRuleId.StudentJYSJXZ)) + Mathf.Max(0f, recentRescuePenalty);
	}

	public override void OnActive()
	{
		base.OnActive();
		OnResponseReleaseStudent();
		MsgCenter.Register<ulong, bool>(2017, OnPlayerUnitRemoved);
	}

	public override void OnPassive()
	{
		base.OnPassive();
		MsgCenter.UnRegister(2017, this);
	}

	public override void OnRecycle()
	{
		base.OnRecycle();
		MsgCenter.UnRegister(2017, this);
		OnResponseReleaseStudent();
		BindingVersion = 0u;
	}

	private void OnPlayerUnitRemoved(ulong playerUID, bool isStudentPlayer)
	{
		if (base.owner != null && base.owner.isActived && playerUID != 0L && BoundStudentUID == playerUID)
		{
			OnResponseReleaseStudent();
		}
	}

	public static int GetRealStudentEnergyReward()
	{
		return StudentNumBalanceConfig.GetStudentCaptureEnergyReward(MonoSingletonT<UnitManager>.Instance.StudentCount);
	}

	public void RewardTeacherForRealStudent(Unit teacher, Unit student, int recoveredEnergy)
	{
		if (teacher != null && teacher.IsTeacher && teacher.isLocalPlayer && student != null && student.isPlayer && student.IsStudent && recoveredEnergy > 0)
		{
			teacher.GetComponent<SkillComponent>()?.AddSkillEnergy(recoveredEnergy);
			ClassroomNotify.TeacherCaughtTrueTarget(recoveredEnergy);
		}
	}

	public void GetInterectShow(ref List<InterectData> interectDatas)
	{
		interectDatas.Clear();
		if (bindStudent != MonoSingletonT<UnitManager>.Instance.localPlayer && MonoSingletonT<UnitManager>.Instance.localPlayer.IsTeacher && MonoSingletonT<UnitManager>.Instance.localPlayer.CurrentCatchUnit != null && bindStudent == null)
		{
			interectDatas.Add(new InterectData(eCmdType.Interect1, SingletonT<LocalizationMgr>.Instance.GetText("Unit_Interact_MountPillar")));
		}
	}

	public void Interect(eCmdType cmdType, eClickType eClickType, float holdTime)
	{
		if (bindStudent == MonoSingletonT<UnitManager>.Instance.localPlayer || !MonoSingletonT<UnitManager>.Instance.localPlayer.IsTeacher || bindStudent != null || MonoSingletonT<UnitManager>.Instance.localPlayer.CurrentCatchUnit == null || cmdType != eCmdType.Interect1 || eClickType != eClickType.Down)
		{
			return;
		}
		CatchComponent component = MonoSingletonT<UnitManager>.Instance.localPlayer.GetComponent<CatchComponent>();
		if (component != null && component.CanReleaseOrBindStudent)
		{
			BeCatchedComponent component2 = MonoSingletonT<UnitManager>.Instance.localPlayer.CurrentCatchUnit.GetComponent<BeCatchedComponent>();
			if (component2 != null && component2.catcher != null)
			{
				MonoSingletonT<AudioManager>.Instance.PlayOneShot(AudioEvents.sfx_ItemDrop_sfx);
				BindStudentToPillar(MonoSingletonT<UnitManager>.Instance.localPlayer.CurrentCatchUnit);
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

	public void OnDisSelect()
	{
		if (SingletonT<UIManager>.Instance.IsUIOpen(EUIWindowType.Interection))
		{
			SingletonT<UIManager>.Instance.CloseUI(EUIWindowType.Interection);
			MsgCenter.Broadcast(310, argument0: false);
		}
	}

	public void OnUse(bool use, bool result)
	{
	}

	public void BindStudentToPillar(Unit student)
	{
		TeacherBindStudentMessageRequest_C2S teacherBindStudentMessageRequest_C2S = new TeacherBindStudentMessageRequest_C2S
		{
			teacherUID = MonoSingletonT<UnitManager>.Instance.localPlayerUID,
			studentUID = student.UID,
			pillarUID = base.owner.UID
		};
		if (MonoSingletonT<NetManager>.Instance.IsHost())
		{
			NetworkConnectionToClient connectByPlayerUID = MonoSingletonT<RoomManager>.Instance.GetConnectByPlayerUID(MonoSingletonT<UnitManager>.Instance.localPlayerUID);
			MonoSingletonT<RoomManager>.Instance.GetSkillMessageHandler().OnTeacherBindStudentMessageRequest(connectByPlayerUID, teacherBindStudentMessageRequest_C2S);
		}
		else
		{
			MonoSingletonT<RoomManager>.Instance.SendToServer(teacherBindStudentMessageRequest_C2S);
		}
		if (student.UnitSubType == EUnitSubType.Student_NPC)
		{
			MonoSingletonT<UnitManager>.Instance.localPlayer.GetComponent<SkillComponent>()?.UseSkillEnergy(ConfigManager.TeacherSetting.energyPunish);
			ClassroomNotify.TeacherCaughtWrongTarget(ConfigManager.TeacherSetting.energyPunish);
		}
	}

	public void ReleaseStudent()
	{
		StudentReleaseMessageRequest_C2S studentReleaseMessageRequest_C2S = new StudentReleaseMessageRequest_C2S
		{
			pillarUID = base.owner.UID,
			studentUID = bindStudent.UID
		};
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

	public void OnResponseBindStudent(Unit student, uint version)
	{
		bindStudent = student;
		BoundStudentUID = student.UID;
		BindingVersion = version;
	}

	public void OnResponseReleaseStudent()
	{
		bindStudent = null;
		BoundStudentUID = 0uL;
	}

	public override void OnResetData()
	{
		base.OnResetData();
		OnResponseReleaseStudent();
	}
}
