using System;
using System.Collections.Generic;
using Mirror;
using cfg;

[NetMessageHandler(ENetMessageHandlerType.Classroom)]
public class ClassroomMessageHandler : INetMessageHandler
{
	private ClientClassSettingWait mClassSettingLoad;

	private static bool IsLocalServer => NetworkServer.active;

	public void RegisterClientMessageHandlers()
	{
		NetworkClient.RegisterHandler<TrickCountChangeMessageResponse_S2C>(OnTrickCountChangeMessageResponse);
		NetworkClient.RegisterHandler<ForceChangeIndentifyMessageResponse_S2C>(OnForceChangeIndentifyMessageResponse);
		NetworkClient.RegisterHandler<ClassroomStateChangeMessageResponse_S2C>(OnClassroomStateChangeMessageResponse);
		NetworkClient.RegisterHandler<ClassSettingCreatedMessageResponse_S2C>(OnClassSettingCreatedMessageResponse);
		NetworkClient.RegisterHandler<ClassEndMessageResponse_S2C>(OnClassEndMessageResponse);
		NetworkClient.RegisterHandler<UnLockAchievement_S2C>(OnUnlockAchievement);
		NetworkClient.RegisterHandler<MechanismUses_S2C>(OnMechanismUses);
		NetworkClient.RegisterHandler<MechanismActivatedTips_S2C>(OnMechanismActivatedTips);
		NetworkClient.RegisterHandler<RadioBroadcastState_S2C>(OnRadioBroadcastState);
		NetworkClient.RegisterHandler<TrickVoiceSense_S2C>(OnTrickVoiceSense);
		NetworkClient.RegisterHandler<MechanismActivatedTipsToStudent_S2C>(OnMechanismActivatedTipsToStudent);
		NetworkClient.RegisterHandler<LoadTableSettingSceneResponse_S2C>(OnLoadTableSettingSceneResponse);
		NetworkClient.RegisterHandler<BusBoarding_S2C>(OnBusBoarding);
		NetworkClient.RegisterHandler<ClassroomTeacherSpawnPlan_S2C>(OnTeacherSpawnPlan);
		NetworkClient.RegisterHandler<ClassroomTeacherPlacement_S2C>(OnTeacherPlacement);
		NetworkClient.RegisterHandler<ComputerScreenStateResponse_S2C>(OnComputerScreenStateResponse);
		NetworkClient.RegisterHandler<StudentGameStateResponse_S2C>(OnStudentGameStateResponse);
		NetworkClient.RegisterHandler<CaughtStudents_S2C>(OnCaughtStudents);
	}

	public void UnRegisterClientMessageHandlers()
	{
		mClassSettingLoad?.Cancel();
		mClassSettingLoad = null;
		NetworkClient.UnregisterHandler<TrickCountChangeMessageResponse_S2C>();
		NetworkClient.UnregisterHandler<ForceChangeIndentifyMessageResponse_S2C>();
		NetworkClient.UnregisterHandler<ClassroomStateChangeMessageResponse_S2C>();
		NetworkClient.UnregisterHandler<ClassSettingCreatedMessageResponse_S2C>();
		NetworkClient.UnregisterHandler<ClassEndMessageResponse_S2C>();
		NetworkClient.UnregisterHandler<UnLockAchievement_S2C>();
		NetworkClient.UnregisterHandler<MechanismUses_S2C>();
		NetworkClient.UnregisterHandler<MechanismActivatedTips_S2C>();
		NetworkClient.UnregisterHandler<RadioBroadcastState_S2C>();
		NetworkClient.UnregisterHandler<TrickVoiceSense_S2C>();
		NetworkClient.UnregisterHandler<MechanismActivatedTipsToStudent_S2C>();
		NetworkClient.UnregisterHandler<LoadTableSettingSceneResponse_S2C>();
		NetworkClient.UnregisterHandler<BusBoarding_S2C>();
		NetworkClient.UnregisterHandler<ClassroomTeacherSpawnPlan_S2C>();
		NetworkClient.UnregisterHandler<ClassroomTeacherPlacement_S2C>();
		NetworkClient.UnregisterHandler<ComputerScreenStateResponse_S2C>();
		NetworkClient.UnregisterHandler<StudentGameStateResponse_S2C>();
		NetworkClient.UnregisterHandler<CaughtStudents_S2C>();
	}

	private void OnCaughtStudents(CaughtStudents_S2C response)
	{
		MonoSingletonT<ClassroomManager>.Instance.ApplyCaughtStudents(response);
	}

	private void OnUnlockAchievement(UnLockAchievement_S2C response)
	{
		MonoSingletonT<SteamAchievementManager>.Instance.ReceiveServerAchievement(response);
	}

	private void OnMechanismActivatedTips(MechanismActivatedTips_S2C response)
	{
		MonoSingletonT<ClassroomManager>.Instance?.ShowMechanismActivatedTips(response);
	}

	private void OnRadioBroadcastState(RadioBroadcastState_S2C response)
	{
		MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.unitUID)?.GetComponent<RadioBroadcastComponent>()?.ApplyNetworkState(response);
	}

	private void OnTrickVoiceSense(TrickVoiceSense_S2C response)
	{
		if (!IsLocalServer)
		{
			MonoSingletonT<UnitManager>.Instance.localPlayer?.GetComponent<TrickVoiceSenseComponent>()?.ApplyAbilityState(response);
		}
	}

	public void OnTrickCountChangeMessageResponse(TrickCountChangeMessageResponse_S2C response)
	{
		MonoSingletonT<ClassroomManager>.Instance.OnResponseTrickCountData(response.unitUID, response.changedCount, response.playgroundMusic);
	}

	public void OnForceChangeIndentifyMessageResponse(ForceChangeIndentifyMessageResponse_S2C response)
	{
		if (response.unitUID == MonoSingletonT<UnitManager>.Instance.localPlayerUID && MonoSingletonT<UnitManager>.Instance.localPlayer != null && MonoSingletonT<UnitManager>.Instance.localPlayer.IsTeacher == response.isTeacher)
		{
			ClassroomNotify.IdentifyChanged(response.isTeacher);
		}
	}

	public void OnClassroomStateChangeMessageResponse(ClassroomStateChangeMessageResponse_S2C response)
	{
		if (!IsLocalServer)
		{
			EClassroomState state = response.state;
			if (state == EClassroomState.ClassFinish || state == EClassroomState.BeforeClass)
			{
				mClassSettingLoad?.Cancel();
			}
		}
		if (response.studentBodyMeshes != null)
		{
			foreach (StudentBodyMeshData studentBodyMesh in response.studentBodyMeshes)
			{
				Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(studentBodyMesh.unitUID);
				RoleData roleData = unitByUID?.GetData<RoleData>();
				if (unitByUID != null && unitByUID.isActived && unitByUID.IsStudent && roleData != null && studentBodyMesh.bodyMeshIndex >= 1 && studentBodyMesh.bodyMeshIndex <= 4)
				{
					roleData.NetData.BodyMeshIndex = studentBodyMesh.bodyMeshIndex;
				}
			}
		}
		if (response.currentFloor > 0)
		{
			MonoSingletonT<ClassroomManager>.Instance.currentFloor = response.currentFloor;
		}
		if (!MonoSingletonT<NetManager>.Instance.IsHost())
		{
			Unit unit = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.ringUID);
			if (unit != null && (unit.ID != 4007 || !unit.isActived || unit.transform == null || unit.GetComponent<StartClassRingComponent>() == null))
			{
				unit = null;
			}
			if (unit != null || response.state == EClassroomState.Prepare)
			{
				MonoSingletonT<ClassroomManager>.Instance.currentRing = unit;
			}
		}
		MonoSingletonT<ClassroomManager>.Instance.OnResponseClassroomStateChanged(response.state);
	}

	public void OnClassSettingCreatedMessageResponse(ClassSettingCreatedMessageResponse_S2C response)
	{
		mClassSettingLoad?.Receive(response);
	}

	internal void CacheUnboundDoodle(DoodleState state)
	{
		mClassSettingLoad?.CacheUnboundDoodle(state);
	}

	internal void CacheUnboundDoodle(DoodleRequest edit)
	{
		mClassSettingLoad?.CacheUnboundDoodle(edit);
	}

	internal void CacheUnboundDrawerState(DrawerStateMessageResponse_S2C response)
	{
		mClassSettingLoad?.CacheUnboundDrawerState(response);
	}

	public void OnClassEndMessageResponse(ClassEndMessageResponse_S2C response)
	{
		if (!NetworkServer.active)
		{
			MonoSingletonT<SteamAchievementManager>.Instance.RecordLocalClassAchievements(response);
			GiftListSession.RecordResult(response);
			SingletonT<UIManager>.Instance.ShowUI(EUIWindowType.ClassFinish, new UIClassFinishData(response));
		}
	}

	private void OnMechanismUses(MechanismUses_S2C response)
	{
		MonoSingletonT<ClassroomManager>.Instance?.ApplyMechanismUses(response);
	}

	public void OnMechanismActivatedTipsToStudent(MechanismActivatedTipsToStudent_S2C response)
	{
		if (MonoSingletonT<UnitManager>.Instance.localPlayer != null && MonoSingletonT<UnitManager>.Instance.localPlayer.IsStudent)
		{
			cfg.Unit orDefault = Tables.TbUnit.GetOrDefault(response.activedMechanism);
			if (orDefault != null)
			{
				MonoSingletonT<GameNotifyManager>.Instance.ShowCommonNotify(string.Format(SingletonT<LocalizationMgr>.Instance.GetText("UI_Notify_MechanismActivated"), orDefault.Name), null, 3f);
			}
		}
	}

	public void OnLoadTableSettingSceneResponse(LoadTableSettingSceneResponse_S2C response)
	{
		if (!IsLocalServer && response.dataNet.UID != 0L && !string.IsNullOrWhiteSpace(response.scenePath) && mClassSettingLoad?.SettingUID != response.dataNet.UID)
		{
			mClassSettingLoad?.Cancel();
			mClassSettingLoad = new ClientClassSettingWait(in response.dataNet);
			MonoSingletonT<ClassroomManager>.Instance.OnResponseLoadTableSettingScene(response.scenePath, response.dataNet, response.bookSubject, mClassSettingLoad);
		}
	}

	private void OnStudentGameStateResponse(StudentGameStateResponse_S2C response)
	{
		Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.playerUID);
		if (unitByUID != null && !unitByUID.isLocalPlayer)
		{
			unitByUID.GetComponent<StudentComputerExpressionComponent>()?.ApplyPlayingGameState(response.isPlayingGame);
		}
	}

	private void OnTeacherSpawnPlan(ClassroomTeacherSpawnPlan_S2C plan)
	{
		if (!IsLocalServer)
		{
			MonoSingletonT<ClassroomManager>.Instance.ApplyTeacherSpawnPlan(plan);
		}
	}

	private void OnTeacherPlacement(ClassroomTeacherPlacement_S2C message)
	{
		if (!IsLocalServer)
		{
			MonoSingletonT<ClassroomManager>.Instance.ApplyTeacherPlacement(message);
		}
	}

	private void OnBusBoarding(BusBoarding_S2C response)
	{
		ClientClassSettingWait clientClassSettingWait = mClassSettingLoad;
		if (IsLocalServer || clientClassSettingWait == null || !clientClassSettingWait.IsCurrent || clientClassSettingWait.SettingUID != response.settingUID || MonoSingletonT<ClassroomManager>.Instance.curState != EClassroomState.Classing || response.passengers == null)
		{
			return;
		}
		bool flag = MonoSingletonT<ClassroomManager>.Instance.currentSetting?.owner?.UID == response.settingUID;
		UnitMessageHandler unitMessageHandler = MonoSingletonT<RoomManager>.Instance.GetUnitMessageHandler();
		foreach (UnitTeleportPositionMessageResponse_S2C passenger in response.passengers)
		{
			if (!flag && passenger.unitUID == MonoSingletonT<UnitManager>.Instance.localPlayerUID)
			{
				clientClassSettingWait.PendingBusTeleport = passenger;
			}
			else
			{
				unitMessageHandler.OnUnitTeleportPositionMessageResponse(passenger);
			}
		}
	}

	public void OnComputerScreenStateResponse(ComputerScreenStateResponse_S2C response)
	{
		MonoSingletonT<UnitManager>.Instance.GetUnitByUID(response.computerUID)?.GetComponent<ComputerStationComponent>()?.ApplyNetworkScreenState(response);
	}

	internal static IEnumerable<ClassSettingCreatedMessageResponse_S2C> SplitClassroomLayout(ulong settingUID, IReadOnlyList<ClassroomUnitSpawn> entries, int maxBytes)
	{
		NetworkWriterPooled writer = NetworkWriterPool.Get();
		int MeasureHeader(int offset)
		{
			writer.Reset();
			NetworkMessages.Pack(new ClassSettingCreatedMessageResponse_S2C
			{
				settingUID = settingUID,
				total = entries.Count,
				offset = offset
			}, writer);
			return writer.Position - 1;
		}
		try
		{
			ClassSettingCreatedMessageResponse_S2C chunk = new ClassSettingCreatedMessageResponse_S2C
			{
				settingUID = settingUID,
				total = entries.Count
			};
			int num = MeasureHeader(0);
			if (num + 1 > maxBytes)
			{
				throw new InvalidOperationException($"教室清单头超过可靠分包上限 {maxBytes} 字节。");
			}
			chunk.entries = new List<ClassroomUnitSpawn>();
			int num2 = 0;
			foreach (ClassroomUnitSpawn entry in entries)
			{
				writer.Reset();
				writer.WriteClassroomUnitSpawn(entry);
				int entryBytes = writer.Position;
				int count = chunk.entries.Count;
				if (count > 0 && num + Compression.VarUIntSize((ulong)count + 2uL) + num2 + entryBytes > maxBytes)
				{
					yield return chunk;
					chunk.offset += count;
					chunk.entries = new List<ClassroomUnitSpawn>();
					num = MeasureHeader(chunk.offset);
					num2 = 0;
				}
				if (num + 1 + entryBytes > maxBytes)
				{
					throw new InvalidOperationException($"教室子单位 {entry.unitUID} 超过可靠分包上限 {maxBytes} 字节。");
				}
				chunk.entries.Add(entry);
				num2 += entryBytes;
			}
			yield return chunk;
		}
		finally
		{
			if (writer != null)
			{
				((IDisposable)writer).Dispose();
			}
		}
	}

	public void RegisterServerMessageHandlers()
	{
		NetworkServer.RegisterHandler<TrickCountChangeMessageRequest_C2S>(OnTrickCountChangeMessageRequest);
		NetworkServer.RegisterHandler<ClassroomStateChangeMessageRequest_C2S>(OnClassroomStateChangeMessageRequest);
		NetworkServer.RegisterHandler<StartClassMessageRequest_C2S>(OnStartClassMessageRequest);
		NetworkServer.RegisterHandler<ClassroomTeacherReady_C2S>(OnTeacherReady);
		NetworkServer.RegisterHandler<ClassroomTeacherPlaced_C2S>(OnTeacherPlaced);
		NetworkServer.RegisterHandler<ActivateSurveillanceCamera_C2S>(OnActivateSurveillanceCamera);
		NetworkServer.RegisterHandler<ActivateRadioBroadcast_C2S>(OnActivateRadioBroadcast);
		NetworkServer.RegisterHandler<ComputerScreenStateRequest_C2S>(OnComputerScreenStateRequest);
		NetworkServer.RegisterHandler<StudentGameStateRequest_C2S>(OnStudentGameStateRequest);
	}

	public void UnRegisterServerMessageHandlers()
	{
		NetworkServer.UnregisterHandler<TrickCountChangeMessageRequest_C2S>();
		NetworkServer.UnregisterHandler<ClassroomStateChangeMessageRequest_C2S>();
		NetworkServer.UnregisterHandler<StartClassMessageRequest_C2S>();
		NetworkServer.UnregisterHandler<ClassroomTeacherReady_C2S>();
		NetworkServer.UnregisterHandler<ClassroomTeacherPlaced_C2S>();
		NetworkServer.UnregisterHandler<ActivateSurveillanceCamera_C2S>();
		NetworkServer.UnregisterHandler<ActivateRadioBroadcast_C2S>();
		NetworkServer.UnregisterHandler<ComputerScreenStateRequest_C2S>();
		NetworkServer.UnregisterHandler<StudentGameStateRequest_C2S>();
	}

	public void OnTrickCountChangeMessageRequest(NetworkConnectionToClient connectionToClient, TrickCountChangeMessageRequest_C2S request)
	{
		if (MonoSingletonT<ClassroomManager>.Instance.currentFloor != 10 || connectionToClient == null || connectionToClient == NetworkServer.localConnection)
		{
			TrickCountChangeMessageResponse_S2C response = new TrickCountChangeMessageResponse_S2C
			{
				unitUID = request.unitUID,
				changedCount = request.changedCount
			};
			PublishTrickCountChange(response);
		}
	}

	public void AwardPlaygroundMusicScore(ulong studentUID)
	{
		if (NetRuntime.IsServer && studentUID != 0L && MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing)
		{
			TrickCountChangeMessageResponse_S2C response = new TrickCountChangeMessageResponse_S2C
			{
				unitUID = studentUID,
				changedCount = GameUtility.CalculateScore(ConfigManager.GameSetting.PlaygroundMusicScorePerTick),
				playgroundMusic = true
			};
			PublishTrickCountChange(response);
		}
	}

	public void AwardExamScore(ulong studentUID, float score)
	{
		if (NetRuntime.IsServer && !(score <= 0f) && MonoSingletonT<ClassroomManager>.Instance.currentFloor == 10 && MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing)
		{
			TrickCountChangeMessageResponse_S2C response = new TrickCountChangeMessageResponse_S2C
			{
				unitUID = studentUID,
				changedCount = score
			};
			PublishTrickCountChange(response);
		}
	}

	private void PublishTrickCountChange(TrickCountChangeMessageResponse_S2C response)
	{
		if (!MonoSingletonT<ClassroomManager>.Instance.DebugFreezeTrickCount)
		{
			MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(response);
			OnTrickCountChangeMessageResponse(response);
		}
	}

	private static Unit GetTeacherMessageSender(NetworkConnectionToClient connection)
	{
		Room currentRoom = MonoSingletonT<RoomManager>.Instance.CurrentRoom;
		if (currentRoom == null || connection == null)
		{
			return null;
		}
		if (!currentRoom.GetPlayers().TryGetValue(currentRoom.GetPlayerUIDByConnection(connection), out var value))
		{
			return null;
		}
		return value;
	}

	private void OnTeacherReady(NetworkConnectionToClient connection, ClassroomTeacherReady_C2S message)
	{
		Unit teacherMessageSender = GetTeacherMessageSender(connection);
		if (teacherMessageSender != null)
		{
			MonoSingletonT<ClassroomManager>.Instance.OnTeacherReady(message.round, teacherMessageSender, message.loadFailed);
		}
	}

	private void OnTeacherPlaced(NetworkConnectionToClient connection, ClassroomTeacherPlaced_C2S message)
	{
		Unit teacherMessageSender = GetTeacherMessageSender(connection);
		if (teacherMessageSender != null)
		{
			MonoSingletonT<ClassroomManager>.Instance.OnTeacherPlaced(message.round, message.placedUID, teacherMessageSender);
		}
	}

	public Unit OnForceChangeIndentifyMessageRequest(NetworkConnectionToClient connectionToClient, ForceChangeIndentifyMessageRequest_C2S request, bool waitForTeacherPlacement = false)
	{
		if (!NetRuntime.IsServer || (connectionToClient != null && connectionToClient != NetworkServer.localConnection))
		{
			return null;
		}
		Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.unitUID);
		Unit unit = MonoSingletonT<RoomManager>.Instance.GetRoomMessageHandler().ChangePlayerIdentifyOnServer(unitByUID, request.isTeacher, request.position, 1001, waitForTeacherPlacement);
		if (unit == null)
		{
			return null;
		}
		ForceChangeIndentifyMessageResponse_S2C forceChangeIndentifyMessageResponse_S2C = new ForceChangeIndentifyMessageResponse_S2C
		{
			isTeacher = request.isTeacher,
			unitUID = unit.UID,
			position = request.position
		};
		NetworkConnectionToClient connectByPlayerUID = MonoSingletonT<RoomManager>.Instance.GetConnectByPlayerUID(unit.UID);
		if (connectByPlayerUID != null)
		{
			connectByPlayerUID.Send(forceChangeIndentifyMessageResponse_S2C);
		}
		else
		{
			OnForceChangeIndentifyMessageResponse(forceChangeIndentifyMessageResponse_S2C);
		}
		return unit;
	}

	public void OnClassroomStateChangeMessageRequest(NetworkConnectionToClient connectionToClient, ClassroomStateChangeMessageRequest_C2S request)
	{
		ClassroomStateChangeMessageResponse_S2C classroomStateChangeMessageResponse_S2C = MonoSingletonT<ClassroomManager>.Instance.CreateClassroomStateResponse(request.state);
		OnClassroomStateChangeMessageResponse(classroomStateChangeMessageResponse_S2C);
		MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(classroomStateChangeMessageResponse_S2C);
	}

	public void OnStartClassMessageRequest(NetworkConnectionToClient connectionToClient, StartClassMessageRequest_C2S request)
	{
		bool isHost = connectionToClient != null && connectionToClient == NetworkServer.localConnection;
		if (NetRuntime.IsServer && MonoSingletonT<ClassroomManager>.Instance.CanRingClassBell(isHost) && MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.BeforeClass)
		{
			Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.ringUID);
			if (unitByUID != null && unitByUID.ID == 4007 && unitByUID.isActived && unitByUID.GetComponent<StartClassRingComponent>() != null)
			{
				MonoSingletonT<ClassroomManager>.Instance.ClassPrepare(request.ringUID);
			}
		}
	}

	public void OnActivateSurveillanceCamera(NetworkConnectionToClient connectionToClient, ActivateSurveillanceCamera_C2S request)
	{
		if (IsLocalServer && MonoSingletonT<RoomManager>.Instance?.CurrentRoom != null && !(MonoSingletonT<UnitManager>.Instance == null))
		{
			Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(MonoSingletonT<RoomManager>.Instance.GetPlayerUIDByConnection(connectionToClient));
			if (unitByUID != null && unitByUID.isPlayer && unitByUID.IsTeacher && unitByUID.isActived && !unitByUID.IsDead)
			{
				SurveillanceCameraComponent mechanism = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.cameraUID)?.GetComponent<SurveillanceCameraComponent>();
				MonoSingletonT<ClassroomManager>.Instance.TryActivateMechanism(unitByUID, mechanism, request.hitPoint);
			}
		}
	}

	public void OnActivateRadioBroadcast(NetworkConnectionToClient connectionToClient, ActivateRadioBroadcast_C2S request)
	{
		if (IsLocalServer && MonoSingletonT<RoomManager>.Instance?.CurrentRoom != null && !(MonoSingletonT<UnitManager>.Instance == null))
		{
			Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(MonoSingletonT<RoomManager>.Instance.GetPlayerUIDByConnection(connectionToClient));
			if (unitByUID != null && unitByUID.isPlayer && unitByUID.IsTeacher && unitByUID.isActived && !unitByUID.IsDead)
			{
				RadioBroadcastComponent mechanism = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.unitUID)?.GetComponent<RadioBroadcastComponent>();
				MonoSingletonT<ClassroomManager>.Instance.TryActivateMechanism(unitByUID, mechanism, request.hitPoint);
			}
		}
	}

	public void OnStudentGameStateRequest(NetworkConnectionToClient connectionToClient, StudentGameStateRequest_C2S request)
	{
		if (!NetRuntime.IsServer || MonoSingletonT<UnitManager>.Instance == null)
		{
			return;
		}
		ulong num = ((connectionToClient == null || connectionToClient == NetworkServer.localConnection) ? MonoSingletonT<UnitManager>.Instance.localPlayerUID : MonoSingletonT<RoomManager>.Instance.GetPlayerUIDByConnection(connectionToClient));
		if (num != 0L && num == request.playerUID)
		{
			Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(num);
			StudentComputerExpressionComponent studentComputerExpressionComponent = unitByUID?.GetComponent<StudentComputerExpressionComponent>();
			if (unitByUID != null && unitByUID.isPlayer && unitByUID.isActived && studentComputerExpressionComponent != null)
			{
				studentComputerExpressionComponent.ApplyPlayingGameState(request.isPlayingGame);
				MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(new StudentGameStateResponse_S2C
				{
					playerUID = num,
					isPlayingGame = request.isPlayingGame
				});
			}
		}
	}

	public void OnComputerScreenStateRequest(NetworkConnectionToClient connectionToClient, ComputerScreenStateRequest_C2S request)
	{
		if (!(MonoSingletonT<UnitManager>.Instance == null) && MonoSingletonT<UnitManager>.Instance.GetUnitByUID(request.computerUID)?.GetComponent<ComputerStationComponent>() != null && request.foregroundAppID >= 0)
		{
			ulong playerUIDByConnection = MonoSingletonT<RoomManager>.Instance.GetPlayerUIDByConnection(connectionToClient);
			if (playerUIDByConnection == 0L || request.playerUID == 0L || playerUIDByConnection == request.playerUID)
			{
				ComputerScreenStateResponse_S2C computerScreenStateResponse_S2C = new ComputerScreenStateResponse_S2C
				{
					computerUID = request.computerUID,
					foregroundAppID = request.foregroundAppID,
					pageID = request.pageID
				};
				OnComputerScreenStateResponse(computerScreenStateResponse_S2C);
				MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(computerScreenStateResponse_S2C);
			}
		}
	}
}
