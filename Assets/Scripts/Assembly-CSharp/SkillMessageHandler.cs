using Mirror;
using UnityEngine;
using cfg;

[NetMessageHandler(ENetMessageHandlerType.Skill)]
public class SkillMessageHandler : INetMessageHandler
{
	public void RegisterClientMessageHandlers()
	{
		NetworkClient.RegisterHandler<NpcShieldResponse_S2C>(OnNpcShieldResponse);
		NetworkClient.RegisterHandler<UseSkillMessageResponse_S2C>(OnUseSkillMessageResponse);
		NetworkClient.RegisterHandler<AnswerQuestionMessageResponse_S2C>(OnAnswerQuestionMessageResponse);
		NetworkClient.RegisterHandler<TeacherStopWatchMessageResponse_S2C>(OnTeacherStopWatchMessageResponse);
		NetworkClient.RegisterHandler<TeacherBindStudentMessageResponse_S2C>(OnTeacherBindStudentMessageResponse);
		NetworkClient.RegisterHandler<StudentReleaseMessageResponse_S2C>(OnStudentReleaseMessageResponse);
	}

	public void UnRegisterClientMessageHandlers()
	{
		NetworkClient.UnregisterHandler<NpcShieldResponse_S2C>();
		NetworkClient.UnregisterHandler<UseSkillMessageResponse_S2C>();
		NetworkClient.UnregisterHandler<AnswerQuestionMessageResponse_S2C>();
		NetworkClient.UnregisterHandler<TeacherStopWatchMessageResponse_S2C>();
		NetworkClient.UnregisterHandler<TeacherBindStudentMessageResponse_S2C>();
		NetworkClient.UnregisterHandler<StudentReleaseMessageResponse_S2C>();
	}

	public void OnUseSkillMessageResponse(UseSkillMessageResponse_S2C response)
	{
		switch (response.skillID)
		{
		case 1:
			if (response.targetUID == MonoSingletonT<UnitManager>.Instance.localPlayerUID)
			{
				Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
				localPlayer.GetComponent<StudentItemUseComponent>().ForceDropItem();
				localPlayer.GetComponent<MouthItemUseComponent>().ForceDropItem();
				localPlayer.ExitSitState();
			}
			if (MonoSingletonT<UnitManager>.Instance.localPlayer.IsTeacher || response.targetUID == MonoSingletonT<UnitManager>.Instance.localPlayerUID)
			{
				int questionID = ((response.intParam1 == 0) ? 10001 : response.intParam1);
				SingletonT<UIManager>.Instance.ShowUI(EUIWindowType.Question, new UIQuestionData
				{
					answererUID = response.targetUID,
					questionID = questionID
				});
			}
			break;
		case 3:
		{
			Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.userUID);
			Unit unitByUID2 = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.targetUID);
			if (unitByUID == null || unitByUID2 == null)
			{
				return;
			}
			CatchComponent component = unitByUID.GetComponent<CatchComponent>();
			BeCatchedComponent component2 = unitByUID2.GetComponent<BeCatchedComponent>();
			if (component == null || component2 == null)
			{
				return;
			}
			component.CatchUnit(unitByUID2);
			component2.OnGetCatched(unitByUID, EUnitPartType.Part1, isInteraction: false);
			MonoSingletonT<SteamAchievementManager>.Instance.RecordLocalStudentCaught(response.targetUID, MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing);
			MonoSingletonT<SteamAchievementManager>.Instance.RecordServerStudentCaught(response.targetUID, MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing);
			if (unitByUID.isLocalPlayer)
			{
				if (MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing)
				{
					SteamTelemetry.MarkOnce(SteamTelemetryEvent.CoreActionCompleted);
				}
				unitByUID.ChangeState(EUnitFsmStateType.TeacherCatch, new FSMChangeStateParam
				{
					uintVal1 = response.targetUID
				});
			}
			if (unitByUID2.isLocal)
			{
				unitByUID2.ChangeState(EUnitFsmStateType.StudentBeCatched, new FSMChangeStateParam
				{
					uintVal1 = response.userUID
				});
			}
			if (unitByUID2.UID == MonoSingletonT<UnitManager>.Instance.localPlayerUID)
			{
				ClassroomNotify.LocalStudentCaught();
			}
			break;
		}
		}
		if (response.targetUID == MonoSingletonT<UnitManager>.Instance.localPlayerUID)
		{
			_ = MonoSingletonT<UnitManager>.Instance.localPlayer;
		}
	}

	public void OnAnswerQuestionMessageResponse(AnswerQuestionMessageResponse_S2C response)
	{
		if (MonoSingletonT<UnitManager>.Instance.localPlayer.IsTeacher)
		{
			UIWindow openUI = SingletonT<UIManager>.Instance.GetOpenUI(EUIWindowType.Question);
			if (openUI != null && openUI is UIQuestionView uIQuestionView && uIQuestionView != null)
			{
				uIQuestionView.ResponseShowAnswer(response.chooseAnswer);
			}
			MonoSingletonT<UnitManager>.Instance.localPlayer.GetComponent<SkillComponent>().isSkillActing = false;
		}
	}

	public void OnTeacherStopWatchMessageResponse(TeacherStopWatchMessageResponse_S2C response)
	{
		Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.teacherUID);
		if (!unitByUID.returnView)
		{
			unitByUID.returnView = true;
		}
		if (unitByUID.isLocalPlayer)
		{
			unitByUID.ChangeState(EUnitFsmStateType.PlayerIdle);
			unitByUID.GetComponent<CameraComponent>().ChangeToSelfView();
		}
	}

	public void OnTeacherBindStudentMessageResponse(TeacherBindStudentMessageResponse_S2C response)
	{
		Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.teacherUID);
		Unit unitByUID2 = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.studentUID);
		Unit unitByUID3 = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.pillarUID);
		if (unitByUID2 == null || unitByUID3 == null || unitByUID == null)
		{
			return;
		}
		PunishPillarComponent component = unitByUID3.GetComponent<PunishPillarComponent>();
		if (component != null && response.pillarBindingVersion > component.BindingVersion)
		{
			unitByUID2.releaseFromPillar = false;
			if (unitByUID2.CurState() != 103)
			{
				unitByUID2.GetComponent<FsmComponent>().ForceRestoreState(103);
			}
			unitByUID2.GetComponent<BeCatchedComponent>().OnGetCatched(unitByUID3, EUnitPartType.Part1, isInteraction: true);
			Transform partRoot = unitByUID3.GetPartRoot(EUnitPartType.Part1);
			if (partRoot != null)
			{
				unitByUID2.GetComponent<SyncTransformComponet>()?.ApplyTransformImmediately(partRoot.position, partRoot.eulerAngles);
			}
			component.OnResponseBindStudent(unitByUID2, response.pillarBindingVersion);
			if (unitByUID.isLocalPlayer)
			{
				MonoSingletonT<InputManager>.Instance.QueueInteractionPulse();
			}
			unitByUID.GetComponent<CatchComponent>()?.ReleaseUnit(clearMount: false, sendMsg: false);
			if (unitByUID.CurState() == 202)
			{
				unitByUID.GetComponent<FsmComponent>().ForceRestoreState(0);
			}
			component.RewardTeacherForRealStudent(unitByUID, unitByUID2, response.recoveredEnergy);
			MonoSingletonT<ClassroomManager>.Instance.OnStudentGetCatched(unitByUID2);
		}
	}

	public void OnStudentReleaseMessageResponse(StudentReleaseMessageResponse_S2C response)
	{
		Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.studentUID);
		Unit unitByUID2 = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.pillarUID);
		PunishPillarComponent punishPillarComponent = unitByUID2?.GetComponent<PunishPillarComponent>();
		bool flag = response.pillarUID != 0;
		if (flag && (punishPillarComponent == null || (punishPillarComponent.BoundStudentUID != 0L && punishPillarComponent.BoundStudentUID != response.studentUID) || (punishPillarComponent.BindingVersion != 0 && punishPillarComponent.BindingVersion != response.pillarBindingVersion)))
		{
			return;
		}
		if (unitByUID == null)
		{
			if (flag && !response.releaseBlocked && punishPillarComponent.BoundStudentUID == response.studentUID)
			{
				punishPillarComponent.OnResponseReleaseStudent();
			}
			Unit unitByUID3 = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.teacherUID);
			CatchComponent catchComponent = unitByUID3?.GetComponent<CatchComponent>();
			if (catchComponent != null && catchComponent.catchedUnitUID == response.studentUID)
			{
				catchComponent.ReleaseUnit(clearMount: false, sendMsg: false);
				if (unitByUID3.CurState() == 202)
				{
					unitByUID3.GetComponent<FsmComponent>()?.ForceRestoreState(0);
				}
			}
			return;
		}
		if (flag)
		{
			MountingPointDataNet mountingPointNet = unitByUID.GetData<RoleData>().NetData.MountingPointNet;
			bool num = mountingPointNet.HaveValue && mountingPointNet.MountingUID == response.pillarUID && mountingPointNet.MountingPoint == EUnitPartType.Part1;
			Unit unit = unitByUID.GetComponent<BeCatchedComponent>()?.catcher;
			bool flag2 = punishPillarComponent.BoundStudentUID == response.studentUID && mountingPointNet.MountingUID == 0L && (unit == null || unit.UID == response.pillarUID);
			if (!num && !flag2)
			{
				return;
			}
		}
		if (response.releaseBlocked)
		{
			Unit unit2 = unitByUID.GetComponent<BeCatchedComponent>()?.catcher;
			if (unit2 != null && unit2.isLocalPlayer)
			{
				CatchComponent component = unit2.GetComponent<CatchComponent>();
				if (component != null && component.catchedUnitUID == response.studentUID)
				{
					component.LocalDropRequested = false;
				}
				MonoSingletonT<GameNotifyManager>.Instance.ShowCommonNotify("附近没有位置放下学生，请移到空旷处", null, 3f);
			}
			return;
		}
		bool num2 = unitByUID.isLocalPlayer && (unitByUID.GetComponent<BeCatchedComponent>()?.catcher != null || (flag && (unitByUID2.GetComponent<PunishPillarComponent>().bindStudent == unitByUID || unitByUID.CurState() == 103)));
		if (flag)
		{
			Vector3 rotation = unitByUID.Rotation;
			punishPillarComponent.OnResponseReleaseStudent();
			unitByUID.releaseFromPillar = unitByUID.CurState() == 103;
			unitByUID.GetComponent<BeCatchedComponent>()?.OnGetReleased(response.hasReleasePosition ? new Vector3?(response.releasePosition) : ((Vector3?)null), response.hasReleasePosition ? new Vector3?(rotation) : ((Vector3?)null));
			if (unitByUID.CurState() != 0)
			{
				unitByUID.GetComponent<FsmComponent>().ForceRestoreState(0);
			}
		}
		else
		{
			Vector3? releaseRotation = null;
			CameraComponent component2 = unitByUID.GetComponent<CameraComponent>();
			if (unitByUID.isPlayer)
			{
				float y = ((unitByUID.isLocalPlayer && component2 != null) ? component2.GetMovementBasisYaw() : unitByUID.Rotation.y);
				releaseRotation = new Vector3(0f, y, 0f);
			}
			Unit catcher = unitByUID.GetComponent<BeCatchedComponent>().catcher;
			if (response.teacherRequestedDrop && (unitByUID.isLocalPlayer || response.teacherUID == MonoSingletonT<UnitManager>.Instance.localPlayerUID))
			{
				MonoSingletonT<AudioManager>.Instance.PlayOneShot(AudioEvents.sfx_ItemPickup_sfx);
			}
			if (catcher != null && catcher.isActived)
			{
				CatchComponent component3 = catcher.GetComponent<CatchComponent>();
				if (catcher.isLocalPlayer && component3 != null && component3.LocalDropRequested && component3.catchedUnitUID == response.studentUID)
				{
					MonoSingletonT<InputManager>.Instance.QueueInteractionPulse();
				}
				component3?.ReleaseUnit(clearMount: false, sendMsg: false);
				catcher.GetComponent<FsmComponent>()?.ForceExitState();
			}
			unitByUID.GetComponent<BeCatchedComponent>().OnGetReleased(response.hasReleasePosition ? new Vector3?(response.releasePosition) : ((Vector3?)null), releaseRotation);
			unitByUID.GetComponent<FsmComponent>().ForceExitState();
			if (releaseRotation.HasValue)
			{
				component2?.AlignReleasedView(releaseRotation.Value.y, resetHeadPitch: true);
			}
			else
			{
				unitByUID.SetRotation(Vector3.zero);
			}
		}
		AnimationComponent component4 = unitByUID.GetComponent<AnimationComponent>();
		component4?.ResetCatchAnim(!flag);
		if (response.pliersUID != 0L)
		{
			OnNpcShieldResponse(new NpcShieldResponse_S2C
			{
				carrierUID = response.rescuerUID,
				npcUID = response.studentUID,
				pliersUID = response.pliersUID
			});
		}
		MonoSingletonT<ClassroomManager>.Instance.OnStudentGetRelease(unitByUID);
		if (flag && response.rescuerUID != 0L)
		{
			if (unitByUID.isLocalPlayer || (response.pliersUID == 0L && response.rescuerUID == MonoSingletonT<UnitManager>.Instance.localPlayerUID))
			{
				MonoSingletonT<AudioManager>.Instance.PlayOneShot(AudioEvents.sfx_ItemPickup_sfx);
			}
			unitByUID.GetComponent<BeCatchedComponent>()?.ApplyRecentRescuePenalty(response.recentRescuePenaltyUntil);
			MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.rescuerUID)?.GetComponent<BeCatchedComponent>()?.ApplyRecentRescuePenalty(response.recentRescuePenaltyUntil);
		}
		if (num2)
		{
			ClassroomNotify.LocalStudentReleased(flag);
		}
		if (response.pliersUID != 0L)
		{
			return;
		}
		StudentNPCComponent component5 = unitByUID.GetComponent<StudentNPCComponent>();
		if (component5 == null)
		{
			return;
		}
		if (response.hasReleaseYaw)
		{
			component5.SetReleaseFacing(response.releaseYaw);
		}
		component4?.ClearAllStudentSitAnim();
		component5.ResetHeadForMovement();
		if (MonoSingletonT<NetManager>.Instance.IsHost() && !component5.StartReleaseDelay())
		{
			component5.EnableAgent();
			if (!MonoSingletonT<StudentNPCManager>.Instance.TryReturnToRandomSeat(unitByUID))
			{
				component5.StartNPCAction();
			}
		}
	}

	public void OnNpcShieldRequest(NetworkConnectionToClient connection, NpcShieldRequest_C2S request)
	{
		if (!MonoSingletonT<NetManager>.Instance.IsHost() || (connection != null && MonoSingletonT<RoomManager>.Instance.GetConnectByPlayerUID(request.carrierUID) != connection))
		{
			return;
		}
		Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.carrierUID);
		Unit unitByUID2 = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.npcUID);
		BeCatchedComponent beCatchedComponent = unitByUID2?.GetComponent<BeCatchedComponent>();
		if (unitByUID == null || beCatchedComponent == null)
		{
			return;
		}
		if (request.takeByTeacher)
		{
			if (!request.release)
			{
				TryTeacherTakeNpcShield(unitByUID, unitByUID2);
			}
		}
		else if (request.release)
		{
			if (beCatchedComponent.IsNpcShield && beCatchedComponent.catcher == unitByUID)
			{
				ReleaseNpcShield(unitByUID2, forced: false);
			}
		}
		else
		{
			if (!BeCatchedComponent.CanGrabNpcShield(unitByUID, unitByUID2, requireDebugMode: false))
			{
				return;
			}
			PliersComponent pliersComponent = PliersComponent.FindHeld(unitByUID);
			if (pliersComponent != null && (float)pliersComponent.owner.GetData<RoleData>().NetData.PliersUsesCompleted >= Tables.TbItem.Get(pliersComponent.owner.ID).Durability)
			{
				return;
			}
			if (pliersComponent == null)
			{
				if (connection != null || !unitByUID.isLocalPlayer)
				{
					return;
				}
				BeCatchedComponent component = unitByUID.GetComponent<BeCatchedComponent>();
				if (component == null || !component.DebugNpcShieldEnabled)
				{
					return;
				}
			}
			float num = ConfigManager.LevelInteractionSetting.GetInteractionDistance(unitByUID) + Mathf.Max(0f, ConfigManager.LevelInteractionSetting.studentGrabExtraDistance) + (unitByUID2.UnitTable?.ExtraInterectDistance ?? 0f);
			Vector3 vector5 = unitByUID2.Position - unitByUID.Position;
			vector5.y = 0f;
			if (vector5.sqrMagnitude > num * num || Physics.Linecast(unitByUID.Position + Vector3.up * 0.5f, unitByUID2.Position + Vector3.up * 0.5f, LayerMask.GetMask("Ground", "Obstacle", "Wall"), QueryTriggerInteraction.Ignore))
			{
				return;
			}
			if (unitByUID.IsSitting)
			{
				FsmComponent component2 = unitByUID.GetComponent<FsmComponent>();
				if (component2 == null || !component2.ForceChangeStateAndSync(EUnitFsmStateType.PlayerIdle))
				{
					return;
				}
			}
			NpcShieldResponse_S2C npcShieldResponse_S2C = new NpcShieldResponse_S2C
			{
				carrierUID = unitByUID.UID,
				npcUID = unitByUID2.UID,
				pliersUID = (pliersComponent?.owner.UID ?? 0)
			};
			OnNpcShieldResponse(npcShieldResponse_S2C);
			MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(npcShieldResponse_S2C);
		}
	}

	private void TryTeacherTakeNpcShield(Unit teacher, Unit npc)
	{
		if (BeCatchedComponent.CanTeacherTakeNpcShield(teacher, npc))
		{
			Vector3 npcShieldBodyPosition = npc.GetComponent<BeCatchedComponent>().NpcShieldBodyPosition;
			float num = ConfigManager.LevelInteractionSetting.teacherDistance + (npc.UnitTable?.ExtraInterectDistance ?? 0f) + ConfigManager.GameSetting.TeacherTakeShieldExtraDistance;
			Vector3 vector5 = npcShieldBodyPosition - teacher.Position;
			vector5.y = 0f;
			if (!(vector5.sqrMagnitude > num * num) && !Physics.Linecast(teacher.Position + Vector3.up * 0.75f, npcShieldBodyPosition, LayerMask.GetMask("Ground", "Obstacle", "Wall"), QueryTriggerInteraction.Ignore))
			{
				UseSkillMessageResponse_S2C useSkillMessageResponse_S2C = new UseSkillMessageResponse_S2C
				{
					userUID = teacher.UID,
					targetUID = npc.UID,
					skillID = 3
				};
				OnUseSkillMessageResponse(useSkillMessageResponse_S2C);
				MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(useSkillMessageResponse_S2C);
			}
		}
	}

	public void ReleaseNpcShield(Unit npc, bool forced)
	{
		BeCatchedComponent beCatchedComponent = npc?.GetComponent<BeCatchedComponent>();
		if (beCatchedComponent != null && beCatchedComponent.IsNpcShield && beCatchedComponent.catcher != null)
		{
			Unit catcher = beCatchedComponent.catcher;
			bool flag = beCatchedComponent.TryGetReleasePosition(out var position);
			if (!flag && !forced)
			{
				StudentReleaseMessageResponse_S2C studentReleaseMessageResponse_S2C = new StudentReleaseMessageResponse_S2C
				{
					studentUID = npc.UID,
					releaseBlocked = true
				};
				OnStudentReleaseMessageResponse(studentReleaseMessageResponse_S2C);
				MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(studentReleaseMessageResponse_S2C);
			}
			else
			{
				NpcShieldResponse_S2C npcShieldResponse_S2C = new NpcShieldResponse_S2C
				{
					carrierUID = catcher.UID,
					npcUID = npc.UID,
					release = true,
					position = (flag ? position : (catcher.Position + Vector3.up * 0.03f)),
					yaw = catcher.Rotation.y
				};
				OnNpcShieldResponse(npcShieldResponse_S2C);
				MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(npcShieldResponse_S2C);
			}
		}
	}

	private void OnNpcShieldResponse(NpcShieldResponse_S2C response)
	{
		Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.npcUID);
		BeCatchedComponent beCatchedComponent = unitByUID?.GetComponent<BeCatchedComponent>();
		if (beCatchedComponent == null)
		{
			return;
		}
		Unit unitByUID2 = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.carrierUID);
		if (!response.release)
		{
			if (beCatchedComponent.IsNpcShield)
			{
				return;
			}
			if (response.pliersUID != 0L)
			{
				unitByUID.GetData<RoleData>().NetData.PliersCarrierUID = response.carrierUID;
				unitByUID.GetData<RoleData>().NetData.PliersItemUID = response.pliersUID;
				if (unitByUID2?.transform == null || unitByUID.transform == null || MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.pliersUID)?.GetComponent<PliersComponent>()?.Config == null)
				{
					return;
				}
			}
			if (unitByUID2?.GetComponent<BeCatchedComponent>() == null)
			{
				return;
			}
			beCatchedComponent.BeginNpcShield(unitByUID2, response.pliersUID);
			if (response.pliersUID != 0L)
			{
				MonoSingletonT<AudioManager>.Instance.PlayOneShot(AudioEvents.sfx_PliersGrab_sfx, beCatchedComponent.NpcShieldBodyPosition);
				if (unitByUID2.isLocalPlayer)
				{
					MonoSingletonT<InputManager>.Instance.QueueInteractionPulse();
					MonoSingletonT<AudioManager>.Instance.PlayOneShot(AudioEvents.sfx_ItemPickup_sfx);
				}
			}
			return;
		}
		if (!beCatchedComponent.IsNpcShield)
		{
			if (unitByUID.GetData<RoleData>().NetData.PliersCarrierUID != response.carrierUID)
			{
				return;
			}
		}
		else if (beCatchedComponent.catcher?.UID != response.carrierUID)
		{
			return;
		}
		beCatchedComponent.OnGetReleased(response.position, new Vector3(0f, response.yaw, 0f));
		unitByUID.GetComponent<FsmComponent>()?.ForceRestoreState(0);
		unitByUID.GetComponent<AnimationComponent>()?.ResetCatchAnim();
		StudentNPCComponent component = unitByUID.GetComponent<StudentNPCComponent>();
		component?.ResetHeadForMovement();
		if (MonoSingletonT<NetManager>.Instance.IsHost() && component != null && !component.StartReleaseDelay())
		{
			component.EnableAgent();
			if (!MonoSingletonT<StudentNPCManager>.Instance.TryReturnToRandomSeat(unitByUID))
			{
				component.StartNPCAction();
			}
		}
	}

	public void RegisterServerMessageHandlers()
	{
		NetworkServer.RegisterHandler<NpcShieldRequest_C2S>(OnNpcShieldRequest);
		NetworkServer.RegisterHandler<UseSkillMessageRequest_C2S>(OnUseSkillMessageRequest);
		NetworkServer.RegisterHandler<AnswerQuestionMessageRequest_C2S>(OnAnswerQuestionMessageRequest);
		NetworkServer.RegisterHandler<TeacherStopWatchMessageRequest_C2S>(OnTeacherStopWatchMessageRequest);
		NetworkServer.RegisterHandler<TeacherBindStudentMessageRequest_C2S>(OnTeacherBindStudentMessageRequest);
		NetworkServer.RegisterHandler<StudentReleaseMessageRequest_C2S>(OnStudentReleaseMessageRequest);
	}

	public void UnRegisterServerMessageHandlers()
	{
		NetworkServer.UnregisterHandler<NpcShieldRequest_C2S>();
		NetworkServer.UnregisterHandler<UseSkillMessageRequest_C2S>();
		NetworkServer.UnregisterHandler<AnswerQuestionMessageRequest_C2S>();
		NetworkServer.UnregisterHandler<TeacherStopWatchMessageRequest_C2S>();
		NetworkServer.UnregisterHandler<TeacherBindStudentMessageRequest_C2S>();
		NetworkServer.UnregisterHandler<StudentReleaseMessageRequest_C2S>();
	}

	public void OnUseSkillMessageRequest(NetworkConnectionToClient connectionToClient, UseSkillMessageRequest_C2S request)
	{
		if (request.skillID == 1 || request.skillID == 2)
		{
			return;
		}
		Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.userUID);
		if (unitByUID != null && unitByUID.IsStun)
		{
			return;
		}
		if (request.skillID == 3)
		{
			Unit unitByUID2 = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.userUID);
			Unit unitByUID3 = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.targetUID);
			if (unitByUID2 == null || unitByUID3 == null || unitByUID2 == unitByUID3 || !unitByUID2.isActived || !unitByUID3.isActived || !unitByUID2.IsTeacher || !unitByUID3.IsStudent || unitByUID2.IsDead || unitByUID3.IsDead)
			{
				return;
			}
			CatchComponent component = unitByUID2.GetComponent<CatchComponent>();
			BeCatchedComponent component2 = unitByUID3.GetComponent<BeCatchedComponent>();
			if (component == null || component2 == null || component.catchedUnit != null || component.catchedUnitUID != 0L || component2.catcher != null || component2.IsNpcShield)
			{
				return;
			}
		}
		UseSkillMessageResponse_S2C useSkillMessageResponse_S2C = new UseSkillMessageResponse_S2C
		{
			skillID = request.skillID,
			targetUID = request.targetUID,
			userUID = request.userUID
		};
		OnUseSkillMessageResponse(useSkillMessageResponse_S2C);
		MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(useSkillMessageResponse_S2C);
	}

	public void OnAnswerQuestionMessageRequest(NetworkConnectionToClient connectionToClient, AnswerQuestionMessageRequest_C2S request)
	{
		AnswerQuestionMessageResponse_S2C answerQuestionMessageResponse_S2C = new AnswerQuestionMessageResponse_S2C
		{
			chooseAnswer = request.chooseAnswer
		};
		OnAnswerQuestionMessageResponse(answerQuestionMessageResponse_S2C);
		MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(answerQuestionMessageResponse_S2C);
	}

	public void OnTeacherStopWatchMessageRequest(NetworkConnectionToClient connectionToClient, TeacherStopWatchMessageRequest_C2S request)
	{
		TeacherStopWatchMessageResponse_S2C teacherStopWatchMessageResponse_S2C = new TeacherStopWatchMessageResponse_S2C
		{
			teacherUID = request.teacherUID
		};
		OnTeacherStopWatchMessageResponse(teacherStopWatchMessageResponse_S2C);
		MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(teacherStopWatchMessageResponse_S2C);
	}

	public void OnTeacherBindStudentMessageRequest(NetworkConnectionToClient connectionToClient, TeacherBindStudentMessageRequest_C2S request)
	{
		Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.teacherUID);
		Unit unitByUID2 = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.studentUID);
		PunishPillarComponent punishPillarComponent = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.pillarUID)?.GetComponent<PunishPillarComponent>();
		if (unitByUID != null && unitByUID.IsTeacher && !unitByUID.IsStun && unitByUID2 != null && unitByUID.CurrentCatchUnit == unitByUID2 && punishPillarComponent != null && punishPillarComponent.bindStudent == null)
		{
			TeacherBindStudentMessageResponse_S2C teacherBindStudentMessageResponse_S2C = new TeacherBindStudentMessageResponse_S2C
			{
				teacherUID = request.teacherUID,
				pillarUID = request.pillarUID,
				studentUID = request.studentUID,
				pillarBindingVersion = punishPillarComponent.BindingVersion + 1,
				recoveredEnergy = ((unitByUID2.isPlayer && unitByUID2.IsStudent) ? PunishPillarComponent.GetRealStudentEnergyReward() : 0)
			};
			OnTeacherBindStudentMessageResponse(teacherBindStudentMessageResponse_S2C);
			MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(teacherBindStudentMessageResponse_S2C);
		}
	}

	public void OnStudentReleaseMessageRequest(NetworkConnectionToClient connectionToClient, StudentReleaseMessageRequest_C2S request)
	{
		OnStudentReleaseMessageRequest(connectionToClient, request, notifyIfBlocked: true);
	}

	internal void OnStudentReleaseMessageRequest(NetworkConnectionToClient connectionToClient, StudentReleaseMessageRequest_C2S request, bool notifyIfBlocked)
	{
		ulong num = ((connectionToClient == null || connectionToClient == NetworkServer.localConnection) ? MonoSingletonT<UnitManager>.Instance.localPlayerUID : MonoSingletonT<RoomManager>.Instance.GetPlayerUIDByConnection(connectionToClient));
		if (request.pillarUID != 0L)
		{
			Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(num);
			if (unitByUID != null && unitByUID.IsControllingRemoteDevice)
			{
				return;
			}
		}
		ReleaseStudentOnServer(num, request, notifyIfBlocked);
	}

	internal bool ReleaseStudentOnServer(ulong rescuerUID, StudentReleaseMessageRequest_C2S request, bool notifyIfBlocked = true, Vector3? operatorReleasePosition = null)
	{
		if (!NetRuntime.IsServer)
		{
			return false;
		}
		StudentReleaseMessageResponse_S2C studentReleaseMessageResponse_S2C = new StudentReleaseMessageResponse_S2C
		{
			teacherUID = request.teacherUID,
			pillarUID = request.pillarUID,
			studentUID = request.studentUID
		};
		Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.studentUID);
		BeCatchedComponent beCatchedComponent = unitByUID?.GetComponent<BeCatchedComponent>();
		if (DebugUtil.IsLogEnabled)
		{
			UnitStateStudentPunished.TraceBinding(unitByUID, $"release-request rescuer={rescuerUID} teacher={request.teacherUID} pillar={request.pillarUID}", includeStack: true);
		}
		PunishPillarComponent punishPillarComponent = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.pillarUID)?.GetComponent<PunishPillarComponent>();
		RoleData roleData = unitByUID?.GetData<RoleData>();
		Unit unitByUID2 = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(rescuerUID);
		bool flag = unitByUID != null && punishPillarComponent != null && punishPillarComponent.bindStudent == unitByUID && beCatchedComponent?.catcher != null && beCatchedComponent.catcher.UID == request.pillarUID && roleData != null && roleData.NetData.MountingPointNet.HaveValue && roleData.NetData.MountingPointNet.MountingUID == request.pillarUID;
		if (request.pillarUID != 0L && !flag)
		{
			return false;
		}
		if (flag)
		{
			studentReleaseMessageResponse_S2C.pillarBindingVersion = punishPillarComponent.BindingVersion;
		}
		if (request.pliersUID != 0L)
		{
			if (!flag || (request.pillarBindingVersion != 0 && request.pillarBindingVersion != punishPillarComponent.BindingVersion) || !TryPreparePliersRescue(unitByUID2, unitByUID, request.pliersUID))
			{
				return false;
			}
			studentReleaseMessageResponse_S2C.pliersUID = request.pliersUID;
		}
		if (request.pillarUID == 0L)
		{
			Unit unitByUID3 = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.teacherUID);
			if (unitByUID3 == null || !unitByUID3.IsTeacher || beCatchedComponent?.catcher != unitByUID3 || unitByUID3.CurrentCatchUnit != unitByUID)
			{
				return false;
			}
			studentReleaseMessageResponse_S2C.teacherRequestedDrop = request.teacherRequestedDrop && rescuerUID == unitByUID3.UID;
		}
		if (operatorReleasePosition.HasValue)
		{
			studentReleaseMessageResponse_S2C.hasReleasePosition = true;
			studentReleaseMessageResponse_S2C.releasePosition = operatorReleasePosition.Value;
		}
		else if (studentReleaseMessageResponse_S2C.pliersUID == 0L && beCatchedComponent?.catcher != null && (beCatchedComponent.catcher.IsTeacher || (flag && unitByUID.isPlayer)))
		{
			studentReleaseMessageResponse_S2C.hasReleasePosition = beCatchedComponent.TryGetReleasePosition(out studentReleaseMessageResponse_S2C.releasePosition);
			studentReleaseMessageResponse_S2C.releaseBlocked = !studentReleaseMessageResponse_S2C.hasReleasePosition;
			if (studentReleaseMessageResponse_S2C.releaseBlocked && !notifyIfBlocked)
			{
				return false;
			}
			if (studentReleaseMessageResponse_S2C.hasReleasePosition && unitByUID.GetComponent<StudentNPCComponent>() != null)
			{
				Vector3 forward = beCatchedComponent.catcher.Position - studentReleaseMessageResponse_S2C.releasePosition;
				forward.y = 0f;
				if (forward.sqrMagnitude > 0.0001f)
				{
					studentReleaseMessageResponse_S2C.hasReleaseYaw = true;
					studentReleaseMessageResponse_S2C.releaseYaw = Quaternion.LookRotation(forward).eulerAngles.y;
				}
			}
		}
		if (flag && !studentReleaseMessageResponse_S2C.releaseBlocked && unitByUID2 != null && unitByUID2.isPlayer && unitByUID2.IsStudent && rescuerUID != request.studentUID)
		{
			studentReleaseMessageResponse_S2C.rescuerUID = rescuerUID;
			studentReleaseMessageResponse_S2C.recentRescuePenaltyUntil = NetworkTime.time + 5.0;
		}
		OnStudentReleaseMessageResponse(studentReleaseMessageResponse_S2C);
		MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(studentReleaseMessageResponse_S2C);
		bool flag2 = flag && !studentReleaseMessageResponse_S2C.releaseBlocked && punishPillarComponent.bindStudent == null && ((studentReleaseMessageResponse_S2C.pliersUID == 0L) ? (beCatchedComponent.catcher == null && roleData.NetData.MountingPointNet.MountingUID == 0) : (beCatchedComponent.catcher == unitByUID2 && roleData.NetData.PliersItemUID == studentReleaseMessageResponse_S2C.pliersUID));
		MonoSingletonT<SteamAchievementManager>.Instance.RecordServerStudentRescue(rescuerUID, request.studentUID, flag2, MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing);
		return flag2;
	}

	private static bool TryPreparePliersRescue(Unit rescuer, Unit student, ulong pliersUID)
	{
		PliersComponent pliersComponent = rescuer?.GetComponent<BeCatchedComponent>()?.FindPliersForRescue();
		if (rescuer?.transform == null || rescuer == student || pliersComponent?.Config == null || pliersComponent.owner.UID != pliersUID || student.GetComponent<BeCatchedComponent>()?.ShieldTarget != null)
		{
			return false;
		}
		if (rescuer.IsSitting)
		{
			return rescuer.GetComponent<FsmComponent>()?.ForceChangeStateAndSync(EUnitFsmStateType.PlayerIdle) ?? false;
		}
		return true;
	}
}
