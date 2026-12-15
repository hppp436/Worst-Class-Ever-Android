using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using Mirror;
using Unity.AI.Navigation;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using cfg;

public class ClassroomManager : MonoSingletonT<ClassroomManager>
{
	private sealed class TeacherPlacement
	{
		public Vector3 rotation;

		public bool playerReady;

		public ulong hiddenTeacherUID;

		public ulong sentToUID;
	}

	private const double CleaningGroundBudgetSeconds = 0.001;

	private static readonly ProfilerMarker ExteriorGroundMarker = new ProfilerMarker("Cleaning.ValidateExteriorGround");

	private static readonly ProfilerMarker InteriorGroundMarker = new ProfilerMarker("Cleaning.ValidateInteriorGround");

	private static readonly (int id, float groundOffset)[] CleaningLeftovers = new (int, float)[3]
	{
		(6001, 0.0325f),
		(6004, 0.022f),
		(6007, 0.063f)
	};

	private readonly List<Vector3> cleaningExteriorPoints = new List<Vector3>();

	private readonly List<ulong> cleaningExteriorUnits = new List<ulong>();

	private ClassroomItem cleaningExteriorRoom;

	private readonly List<float> mechanismGrantPercents = new List<float>();

	private int mechanismGrants;

	private bool mechanismRoundActive;

	private bool mechanismProgressDirty;

	private MechanismUses_S2C? mLastPublishedMechanismUses;

	public float currentTrickCount;

	public bool classing;

	public float classTimeCount;

	public float prepareTimeCount;

	public bool preparing;

	public float finishTimeCount;

	public bool finishing;

	public TableSettingComponent currentSetting;

	public EClassroomState curState;

	public Dictionary<ulong, float> playerScoreList = new Dictionary<ulong, float>();

	public List<ulong> catchedPlayerList = new List<ulong>();

	private int captureFinishVersion;

	private bool captureFinishPending;

	private bool busStartSoundPending;

	private bool hasCompletedClass;

	private readonly HashSet<uint> lastClassTeacherJoinIDs = new HashSet<uint>();

	private bool hasShownFirstElevatorArrival;

	public int currentFloor = 2;

	public const int PlaygroundClassroomFloor = 1;

	public const int NormalClassroomFloor = 2;

	public const int NightClassroomFloor = 3;

	public const int LectureClassroomFloor = 4;

	public const int ComputerClassroomFloor = 5;

	public const int ToiletClassroomFloor = 6;

	public const int HotPotClassroomFloor = 7;

	public const int DormitoryFloor = 8;

	public const int BuffetClassroomFloor = 9;

	public const int ExamClassroomFloor = 10;

	public const int BusClassroomFloor = 11;

	public const int CleaningClassroomFloor = 12;

	public const int ArtClassroomFloor = 13;

	public const int InitialFloor = 2;

	private bool telemetryRoundParticipated;

	private int telemetryRoundFloor;

	private readonly SteamHostRoundTracker hostRoundTelemetry = new SteamHostRoundTracker();

	private int hostPreparedClassroomFloor;

	private bool returnFromCleaningRound;

	private int classroomLoadVersion;

	private UnityEngine.SceneManagement.Scene currentLayoutScene;

	public Unit currentRing;

	private ulong teacherFlashlightUID;

	private ulong bookLayoutUID;

	private readonly Dictionary<uint, TeacherPlacement> pendingTeachers = new Dictionary<uint, TeacherPlacement>();

	private Transform teacherSpawnPoint;

	private uint nextTeacherSpawnRound;

	private ClassroomTeacherSpawnPlan_S2C teacherSpawnPlan;

	private bool teacherLayoutReady;

	internal PlaygroundNavigationArea CurrentCleaningArea
	{
		get
		{
			if (curState != EClassroomState.Classing)
			{
				return currentSetting?.CleaningInteriorArea;
			}
			return currentSetting?.CleaningFloorArea;
		}
	}

	public int MechanismUses { get; private set; }

	public bool CanUseMechanism
	{
		get
		{
			if (curState == EClassroomState.Classing)
			{
				return MechanismUses > 0;
			}
			return false;
		}
	}

	public float StudentTargetScore => GetStudentTargetScore(MonoSingletonT<UnitManager>.Instance.StudentCount);

	public float ClassDuration { get; private set; }

	private bool IsPreparingOrClassing
	{
		get
		{
			EClassroomState eClassroomState = curState;
			return eClassroomState == EClassroomState.Prepare || eClassroomState == EClassroomState.Classing;
		}
	}

	public bool IsAssigningClassRoles { get; private set; }

	public bool DebugPauseCountdown { get; set; }

	public bool DebugFreezeTrickCount { get; set; }

	public bool DebugFastEating { get; set; }

	public bool SupportsTeacherFlashlight
	{
		get
		{
			if (currentFloor != 3)
			{
				return currentFloor == 8;
			}
			return true;
		}
	}

	internal int ClassroomLoadVersion => classroomLoadVersion;

	public EBookSubject BookSubject { get; private set; }

	public event Action<int> MechanismUsesChanged;

	internal async UniTask CacheCleaningExteriorGroundAsync(ClassroomItem room, CancellationToken cancellationToken)
	{
		cleaningExteriorRoom = null;
		cleaningExteriorPoints.Clear();
		if (room == null || room.CleaningFloorBox == null)
		{
			return;
		}
		IReadOnlyList<Vector3> points = room.CleaningExteriorLocalPoints;
		int areaFromName = NavMesh.GetAreaFromName("Walkable");
		if (points == null || points.Count == 0 || areaFromName < 0)
		{
			Debug.LogWarning("大扫除室外缺少已烘焙的候选点或 Walkable 区域。", room);
			return;
		}
		NavMeshQueryFilter filter = new NavMeshQueryFilter
		{
			agentTypeID = 0,
			areaMask = 1 << areaFromName
		};
		Transform space = room.CleaningFloorBox.transform;
		Func<Vector3, bool> contains = room.ContainsCleaningExterior;
		int index = 0;
		while (index < points.Count)
		{
			await UniTask.NextFrame(cancellationToken);
			if (this == null || room == null || space == null || !NetRuntime.IsServer)
			{
				return;
			}
			if (index == 0)
			{
				Physics.SyncTransforms();
			}
			using (ExteriorGroundMarker.Auto())
			{
				double num = Time.realtimeSinceStartupAsDouble + 0.001;
				int num2 = Mathf.Min(index + 128, points.Count);
				do
				{
					Vector3 ground = space.TransformPoint(points[index++]);
					if (TryGetCleaningGround(ground, ground.y, filter, contains, 0.1f, out var hit))
					{
						cleaningExteriorPoints.Add(hit.point);
					}
				}
				while (index < num2 && Time.realtimeSinceStartupAsDouble < num);
			}
		}
		cleaningExteriorRoom = room;
		if (curState == EClassroomState.BeforeClass && HasPlayerOnCleaningFloor())
		{
			SpawnCleaningExteriorVisit();
		}
	}

	private static bool TryGetCleaningGround(Vector3 ground, float feetY, NavMeshQueryFilter filter, Func<Vector3, bool> contains, float maxHorizontalOffset, out RaycastHit hit)
	{
		hit = default;
		if (!NavMesh.SamplePosition(ground, out var hit2, 0.25f, filter) || !contains(hit2.position))
		{
			return false;
		}
		Vector3 vector5 = hit2.position - ground;
		if (vector5.x * vector5.x + vector5.z * vector5.z <= maxHorizontalOffset * maxHorizontalOffset && BroomComponent.TryGetSweepFloor(hit2.position, feetY, out hit) && contains(hit.point))
		{
			return HasCleaningLeftoverClearance(hit.point);
		}
		return false;
	}

	internal void OnCleaningElevatorArrived(int sourceFloor, int destinationFloor)
	{
		if (NetRuntime.IsServer && curState == EClassroomState.BeforeClass)
		{
			if (destinationFloor == 12)
			{
				SpawnCleaningExteriorVisit();
			}
			else if (sourceFloor == 12)
			{
				OnCleaningPlayersChanged();
			}
		}
	}

	private void OnCleaningPlayersChanged()
	{
		if (NetRuntime.IsServer && curState == EClassroomState.BeforeClass && cleaningExteriorUnits.Count != 0 && !HasPlayerOnCleaningFloor())
		{
			ClearCleaningExteriorVisit();
		}
	}

	private static bool HasPlayerOnCleaningFloor()
	{
		foreach (Unit player in MonoSingletonT<UnitManager>.Instance.playerList)
		{
			if (player != null && player.isActived && player.LastArrivedFloor == 12)
			{
				return true;
			}
		}
		return false;
	}

	private void OnCleaningReturnToCorridor(int floor)
	{
		if (NetRuntime.IsServer && floor == 12 && curState == EClassroomState.BeforeClass)
		{
			SpawnCleaningExteriorVisit();
		}
	}

	private void SpawnCleaningExteriorVisit()
	{
		int cleaningExteriorLeftoversCount = ConfigManager.GameSetting.CleaningExteriorLeftoversCount;
		if (cleaningExteriorUnits.Count > 0 || cleaningExteriorRoom == null || cleaningExteriorLeftoversCount <= 0)
		{
			return;
		}
		if (cleaningExteriorPoints.Count == 0)
		{
			Debug.LogWarning("大扫除室外范围缺少有效的 Walkable 地面落点。", cleaningExteriorRoom);
			return;
		}
		int remaining = cleaningExteriorPoints.Count;
		for (int i = 0; i < cleaningExteriorLeftoversCount; i++)
		{
			if (remaining == 0)
			{
				remaining = cleaningExteriorPoints.Count;
			}
			Unit unit = CreateCleaningLeftover(DrawCleaningGround(cleaningExteriorPoints, ref remaining), locked: true);
			if (unit != null)
			{
				cleaningExteriorUnits.Add(unit.UID);
			}
		}
	}

	private static Vector3 DrawCleaningGround(List<Vector3> points, ref int remaining)
	{
		int index = UnityEngine.Random.Range(0, remaining);
		Vector3 vector5 = points[index];
		remaining--;
		points[index] = points[remaining];
		points[remaining] = vector5;
		return vector5;
	}

	private void UnlockCleaningExteriorLeftovers()
	{
		foreach (ulong cleaningExteriorUnit in cleaningExteriorUnits)
		{
			Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(cleaningExteriorUnit);
			if (unitByUID != null)
			{
				MountingPointDataNet mountingPointNet = unitByUID.GetData<RoleData>().NetData.MountingPointNet;
				mountingPointNet.IsInteraction = true;
				mountingPointNet.IsKinematic = false;
				unitByUID.SetMountingPoint(mountingPointNet);
			}
		}
		cleaningExteriorUnits.Clear();
	}

	private void ClearCleaningExteriorVisit()
	{
		if (cleaningExteriorUnits.Count > 0 && MonoSingletonT<NetManager>.IsSingletonActive() && MonoSingletonT<UnitManager>.IsSingletonActive() && MonoSingletonT<RoomManager>.IsSingletonActive() && NetRuntime.IsServer)
		{
			foreach (ulong cleaningExteriorUnit in cleaningExteriorUnits)
			{
				if (MonoSingletonT<UnitManager>.Instance.GetUnitByUID(cleaningExteriorUnit) != null)
				{
					MonoSingletonT<RoomManager>.Instance.GetUnitMessageHandler().OnUnitDestroyMessageRequest(null, new UnitDestroyMessageRequest_C2S
					{
						unitUID = cleaningExteriorUnit
					});
				}
			}
		}
		cleaningExteriorUnits.Clear();
	}

	private async UniTask SpawnCleaningLeftoversAsync(GameObject layout, ClassroomItem classroom, Func<bool> isCurrentLoad)
	{
		int count = ConfigManager.GameSetting.CleaningInitialLeftoversCount;
		int areaFromName = NavMesh.GetAreaFromName("CleaningArea");
		NavMeshSurface navMeshSurface = Array.Find(layout.GetComponentsInChildren<NavMeshSurface>(), (NavMeshSurface candidate) => candidate.isActiveAndEnabled && candidate.navMeshData != null);
		if (areaFromName < 0 || navMeshSurface == null)
		{
			Debug.LogWarning("大扫除布局缺少已烘焙的 CleaningArea 导航面，无法生成开局残渣。", layout);
			return;
		}
		float floorY = classroom.transform.position.y;
		Func<Vector3, bool> contains = classroom.Contains;
		PlaygroundNavigationArea sampler = new PlaygroundNavigationArea(navMeshSurface, 1 << areaFromName, classroom.InteriorWorldBounds, contains, floorY, classroom);
		currentSetting.CleaningInteriorArea = sampler;
		int areaFromName2 = NavMesh.GetAreaFromName("Walkable");
		int areaMask = ((areaFromName2 >= 0) ? ((1 << areaFromName) | (1 << areaFromName2)) : (1 << areaFromName));
		currentSetting.CleaningFloorArea = new PlaygroundNavigationArea(navMeshSurface, areaMask, classroom.CleaningFloorWorldBounds, classroom.ContainsCleaningFloor, floorY, classroom);
		if (count <= 0 || !CanContinue())
		{
			return;
		}
		IReadOnlyList<Vector3> baked = layout.GetComponent<CleaningInteriorGround>()?.LocalPoints;
		if (baked == null || baked.Count == 0)
		{
			Debug.LogWarning("大扫除布局缺少已烘焙的室内残渣落点。", layout);
			return;
		}
		List<Vector3> candidates = new List<Vector3>(baked);
		int remaining = candidates.Count;
		List<Vector3> spawnPoints = new List<Vector3>(Mathf.Min(count, remaining));
		Transform space = layout.transform;
		NavMeshQueryFilter filter = new NavMeshQueryFilter
		{
			agentTypeID = navMeshSurface.agentTypeID,
			areaMask = 1 << areaFromName
		};
		Physics.SyncTransforms();
		while (remaining > 0 && spawnPoints.Count < count)
		{
			using (InteriorGroundMarker.Auto())
			{
				int num = Mathf.Max(0, remaining - 128);
				double num2 = Time.realtimeSinceStartupAsDouble + 0.001;
				do
				{
					Vector3 vector5 = space.TransformPoint(DrawCleaningGround(candidates, ref remaining));
					if (TryGetCleaningGround(vector5, floorY, filter, contains, 0.001f, out var hit))
					{
						vector5.y = hit.point.y;
						spawnPoints.Add(vector5);
					}
				}
				while (remaining > num && spawnPoints.Count < count && Time.realtimeSinceStartupAsDouble < num2);
			}
			if (remaining > 0 && spawnPoints.Count < count)
			{
				await UniTask.NextFrame();
				if (!CanContinue())
				{
					return;
				}
			}
		}
		int spawned = 0;
		for (int i = 0; i < spawnPoints.Count; i++)
		{
			if (i > 0 && i % 16 == 0)
			{
				await UniTask.NextFrame();
				if (!CanContinue())
				{
					return;
				}
			}
			if (CreateCleaningLeftover(spawnPoints[i], locked: false) != null)
			{
				spawned++;
			}
		}
		if (spawned < count)
		{
			Debug.LogWarning($"大扫除开局残渣生成了 {spawned}/{count} 个，{baked.Count} 个烘焙点中选出 {spawnPoints.Count} 个，请检查落点和道具配置。", layout);
		}
		bool CanContinue()
		{
			if (isCurrentLoad() && layout != null && classroom != null && sampler.IsValid)
			{
				return currentSetting?.CleaningInteriorArea == sampler;
			}
			return false;
		}
	}

	internal static bool HasCleaningLeftoverClearance(Vector3 ground)
	{
		return !Physics.CheckCapsule(ground + Vector3.up * 0.12f, ground + Vector3.up * 0.8f, 0.1f, -5, QueryTriggerInteraction.Ignore);
	}

	private static Unit CreateCleaningLeftover(Vector3 ground, bool locked)
	{
		(int, float) tuple = CleaningLeftovers[UnityEngine.Random.Range(0, CleaningLeftovers.Length)];
		Vector3 pos = ground + Vector3.up * (locked ? tuple.Item2 : 0.12f);
		UnitDataNet data = MonoSingletonT<UnitManager>.Instance.CreateUnitNetData(tuple.Item1, pos, Vector3.up * UnityEngine.Random.Range(0f, 360f), locked ? new UnitManager.RefAction(SetLockedCleaningLeftoverSpawnData) : new UnitManager.RefAction(SetCleaningLeftoverSpawnData), 0uL);
		return MonoSingletonT<UnitManager>.Instance.CreateCommonUnit(data, isLocal: true);
	}

	private static void SetLockedCleaningLeftoverSpawnData(ref UnitDataNet data)
	{
		SetCleaningLeftoverSpawnData(ref data);
		data.IsInteraction = false;
		data.MountingPointNet.IsInteraction = false;
		data.MountingPointNet.IsKinematic = true;
	}

	private static void SetCleaningLeftoverSpawnData(ref UnitDataNet data)
	{
		data.ToiletFoodLeftovers = true;
		data.MountingPointNet = new MountingPointDataNet
		{
			HaveValue = true,
			MountingPoint = EUnitPartType.None,
			IsInteraction = true,
			LayerName = "Interaction",
			isSync = true
		};
	}

	internal static void InvalidateMechanismProgress()
	{
		if (MonoSingletonT<ClassroomManager>.IsSingletonActive() && MonoSingletonT<ClassroomManager>.Instance.mechanismRoundActive)
		{
			MonoSingletonT<ClassroomManager>.Instance.mechanismProgressDirty = true;
		}
	}

	protected override void OnInit()
	{
		base.OnInit();
		teacherFlashlightUID = 0uL;
		MsgCenter.Register(161, RefreshTeacherFlashlight);
		MsgCenter.Register<ulong, bool>(2017, OnPlayerUnitRemoved);
		curState = EClassroomState.BeforeClass;
		IsAssigningClassRoles = false;
		telemetryRoundParticipated = false;
		telemetryRoundFloor = 0;
		SteamAchievementManager.ResetLocalClassParticipation();
		hostRoundTelemetry.Cancel();
		hostPreparedClassroomFloor = 0;
		mLastPublishedMechanismUses = null;
		playerScoreList.Clear();
		catchedPlayerList.Clear();
		lastClassTeacherJoinIDs.Clear();
		currentFloor = 2;
		currentTrickCount = 0f;
		classing = false;
		preparing = false;
		finishing = false;
		hasCompletedClass = false;
		hasShownFirstElevatorArrival = false;
	}

	private void OnDestroy()
	{
		ClearCleaningExteriorVisit();
		ClearTeacherPlacements();
		SteamAchievementManager.ResetLocalClassParticipation();
		hostRoundTelemetry.Cancel();
		CancelCaptureFinish();
		MsgCenter.UnRegister(161, this);
		MsgCenter.UnRegister(2017, this);
		teacherFlashlightUID = 0uL;
		playerScoreList.Clear();
		catchedPlayerList.Clear();
		lastClassTeacherJoinIDs.Clear();
		currentFloor = 2;
		currentTrickCount = 0f;
		classing = false;
		preparing = false;
		finishing = false;
	}

	private bool CanStartIdentifyChange(Unit player)
	{
		if (!IsAssigningClassRoles && player != null && player.isPlayer)
		{
			return player.isActived;
		}
		return false;
	}

	internal bool CanRequestChangeIdentify(Unit player, int targetID)
	{
		return CanChangeIdentify(player, targetID);
	}

	internal bool CanChangeIdentify(Unit player, int targetID)
	{
		if (!CanStartIdentifyChange(player))
		{
			return false;
		}
		if (curState == EClassroomState.BeforeClass)
		{
			return true;
		}
		if (curState == EClassroomState.Prepare && player.IsTeacher && player.ID != targetID)
		{
			if (targetID != 1001)
			{
				return targetID == 1002;
			}
			return true;
		}
		return false;
	}

	private void BeginBookLayout(ulong layoutUID, EBookSubject subject)
	{
		if (bookLayoutUID == layoutUID)
		{
			return;
		}
		bookLayoutUID = layoutUID;
		BookSubject = subject;
		foreach (Unit value in MonoSingletonT<UnitManager>.Instance.unitsDict.Values)
		{
			if (value != null && value.isActived)
			{
				value.GetComponent<BookComponent>()?.ApplyPage(subject, 1, animate: false);
			}
		}
	}

	public void ChangeState(EClassroomState newState)
	{
		if (!MonoSingletonT<NetManager>.Instance.IsHost())
		{
			return;
		}
		bool num = newState == EClassroomState.Prepare && curState != newState;
		bool flag = newState == EClassroomState.Classing && curState != newState;
		ClassroomStateChangeMessageResponse_S2C message = CreateClassroomStateResponse(newState);
		HandleHostRoundTelemetryState(newState);
		ApplyClassroomState(newState);
		HandleMechanismClassState(newState);
		MonoSingletonT<RoomManager>.Instance.BroadcastToAll(message);
		if (num)
		{
			returnFromCleaningRound = message.currentFloor == 12;
			if (!returnFromCleaningRound)
			{
				ClearCleaningExteriorVisit();
			}
		}
		if (!flag)
		{
			return;
		}
		if (message.currentFloor == 12)
		{
			UnlockCleaningExteriorLeftovers();
			DrawerComponent[] array = (from unit in MonoSingletonT<UnitManager>.Instance.unitsDict.Values
				select unit?.GetComponent<DrawerComponent>() into drawer
				where drawer != null && drawer.IsCleaningClassroomDesk && drawer.openState
				select drawer).ToArray();
			for (int num2 = 0; num2 < array.Length; num2++)
			{
				array[num2].TryInitOpenCleaningDrawer();
			}
		}
		BoardBusStudents();
	}

	private void ApplyClassroomState(EClassroomState newState)
	{
		if (newState != EClassroomState.Classing)
		{
			busStartSoundPending = false;
		}
		if (NetRuntime.IsServer && curState != newState && newState == EClassroomState.Classing)
		{
			RecordClassTeachers();
		}
		bool num = curState != newState && newState == EClassroomState.ClassFinish;
		if (newState == EClassroomState.BeforeClass || newState == EClassroomState.ClassFinish)
		{
			ClearTeacherPlacements();
		}
		if (newState != EClassroomState.Classing)
		{
			DebugFreezeTrickCount = false;
		}
		curState = newState;
		ClassroomConfig.Active?.ApplyClassSessionVisibility(newState, currentFloor);
		if (num)
		{
			BalloonComponent.ClearHitEffects();
		}
	}

	private void RecordClassTeachers()
	{
		lastClassTeacherJoinIDs.Clear();
		Dictionary<ulong, Unit> dictionary = MonoSingletonT<RoomManager>.Instance.CurrentRoom?.GetPlayers();
		if (dictionary == null)
		{
			return;
		}
		foreach (Unit value in dictionary.Values)
		{
			if (value != null && value.isPlayer && value.isActived && !value.IsDead && value.IsTeacher)
			{
				uint classPlayerJoinID = GetClassPlayerJoinID(value);
				if (classPlayerJoinID != 0)
				{
					lastClassTeacherJoinIDs.Add(classPlayerJoinID);
				}
			}
		}
	}

	private static uint GetClassPlayerJoinID(Unit unit)
	{
		Room currentRoom = MonoSingletonT<RoomManager>.Instance.CurrentRoom;
		if (currentRoom == null || unit == null)
		{
			return 0u;
		}
		return currentRoom.GetPlayerJoinId(unit.UID);
	}

	public ClassroomStateChangeMessageResponse_S2C CreateClassroomStateResponse(EClassroomState newState)
	{
		ClassroomStateChangeMessageResponse_S2C result = new ClassroomStateChangeMessageResponse_S2C
		{
			state = newState,
			currentFloor = ((hostPreparedClassroomFloor > 0 && (newState == EClassroomState.Prepare || newState == EClassroomState.Classing)) ? hostPreparedClassroomFloor : currentFloor),
			ringUID = ((currentRing != null) ? currentRing.UID : 0)
		};
		if (!MonoSingletonT<NetManager>.Instance.IsHost() || newState != EClassroomState.Prepare)
		{
			return result;
		}
		bool flag = curState != EClassroomState.Prepare;
		result.studentBodyMeshes = new List<StudentBodyMeshData>();
		foreach (Unit value in MonoSingletonT<UnitManager>.Instance.unitsDict.Values)
		{
			if (value == null || !value.isActived || !value.IsStudent)
			{
				continue;
			}
			RoleData data = value.GetData<RoleData>();
			if (data != null)
			{
				if (flag)
				{
					data.NetData.BodyMeshIndex = UnityEngine.Random.Range(1, 5);
				}
				result.studentBodyMeshes.Add(new StudentBodyMeshData
				{
					unitUID = value.UID,
					bodyMeshIndex = data.NetData.BodyMeshIndex
				});
			}
		}
		return result;
	}

	private int CountHostRoundParticipants()
	{
		Room currentRoom = MonoSingletonT<RoomManager>.Instance.CurrentRoom;
		if (currentRoom == null)
		{
			return 0;
		}
		int num = 0;
		foreach (Unit value2 in currentRoom.GetPlayers().Values)
		{
			if (value2 == null || !value2.isPlayer || !value2.isActived || (!value2.IsTeacher && !value2.IsStudent))
			{
				continue;
			}
			if (value2.isLocalPlayer)
			{
				num++;
				continue;
			}
			NetworkConnectionToClient connectByPlayerUID = currentRoom.GetConnectByPlayerUID(value2.UID);
			if (connectByPlayerUID != null && connectByPlayerUID.isReady && NetworkServer.connections.TryGetValue(connectByPlayerUID.connectionId, out var value) && connectByPlayerUID == value)
			{
				num++;
			}
		}
		return num;
	}

	private void HandleHostRoundTelemetryState(EClassroomState state)
	{
		try
		{
			if (!NetRuntime.IsServer || !MonoSingletonT<NetManager>.Instance.IsHost())
			{
				hostRoundTelemetry.Cancel();
				return;
			}
			if (state == EClassroomState.Classing)
			{
				if (hostRoundTelemetry.IsActive)
				{
					return;
				}
				int playerCount = CountHostRoundParticipants();
				bool isPrivateRoom = MonoSingletonT<NetManager>.Instance.IsPrivateRoom;
				bool isCustom = SingletonT<RoomRuleDataManager>.Instance.HasNonDefaultTelemetryRules();
				SteamTelemetryTeacher hostTelemetryTeacher = GetHostTelemetryTeacher();
				if (hostRoundTelemetry.Begin((hostPreparedClassroomFloor > 0) ? hostPreparedClassroomFloor : currentFloor, playerCount, isPrivateRoom, isCustom, hostTelemetryTeacher, MonoSingletonT<NetManager>.Instance.IsLanSession))
				{
					SteamTelemetry.RecordHostRoundStarted(hostRoundTelemetry.Context);
				}
			}
			else
			{
				hostRoundTelemetry.Cancel();
			}
			if (state == EClassroomState.BeforeClass)
			{
				hostPreparedClassroomFloor = 0;
			}
		}
		catch (Exception ex)
		{
			hostRoundTelemetry.Cancel();
			Debug.LogWarning("[SteamTelemetry] Host round tracking skipped: " + ex.GetType().Name + ". Gameplay continues.");
		}
	}

	private SteamTelemetryTeacher GetHostTelemetryTeacher()
	{
		Room currentRoom = MonoSingletonT<RoomManager>.Instance.CurrentRoom;
		if (currentRoom == null)
		{
			return SteamTelemetryTeacher.Unknown;
		}
		Unit unit = null;
		foreach (Unit value in currentRoom.GetPlayers().Values)
		{
			if (value != null && value.isPlayer && value.isActived && value.IsTeacher)
			{
				if (unit != null)
				{
					return SteamTelemetryTeacher.Unknown;
				}
				unit = value;
			}
		}
		if (unit == null)
		{
			return SteamTelemetryTeacher.Unknown;
		}
		if (unit.ID != 1001)
		{
			if (unit.ID != 1002)
			{
				return SteamTelemetryTeacher.Unknown;
			}
			return SteamTelemetryTeacher.Female;
		}
		return SteamTelemetryTeacher.Male;
	}

	public void OnResponseClassroomStateChanged(EClassroomState newState)
	{
		if (newState != EClassroomState.Classing)
		{
			CancelCaptureFinish();
		}
		if (newState == EClassroomState.ClassFinish && telemetryRoundParticipated)
		{
			if (NetRuntime.IsConnected && MonoSingletonT<UnitManager>.Instance.localPlayer != null)
			{
				SteamTelemetry.MarkOnce(SteamTelemetryEvent.RoundCompleted);
			}
			telemetryRoundParticipated = false;
		}
		else if (newState == EClassroomState.BeforeClass || newState == EClassroomState.Prepare)
		{
			SteamAchievementManager.ResetLocalClassParticipation();
			telemetryRoundParticipated = false;
			telemetryRoundFloor = 0;
		}
		if (newState == EClassroomState.Prepare && curState != newState)
		{
			goto IL_0072;
		}
		if (newState == EClassroomState.Classing)
		{
			EClassroomState eClassroomState = curState;
			if (eClassroomState != EClassroomState.Prepare && eClassroomState != EClassroomState.Classing)
			{
				goto IL_0072;
			}
		}
		goto IL_0077;
		IL_0077:
		ApplyClassroomState(newState);
		if (newState != EClassroomState.Classing)
		{
			MonoSingletonT<GameNotifyManager>.Instance.ClearPersistentTips();
		}
		if (newState == EClassroomState.Prepare || newState == EClassroomState.BeforeClass)
		{
			foreach (Unit value in MonoSingletonT<UnitManager>.Instance.unitsDict.Values)
			{
				if (value != null && value.isActived && value.IsStudent)
				{
					value.RefreshBodyMesh();
				}
			}
		}
		HandleMechanismClassState(newState);
		MsgCenter.Broadcast(MsgID.OnClassroomStateChanged, newState);
		preparing = curState == EClassroomState.Prepare;
		if (currentRing == null && MonoSingletonT<UnitManager>.Instance.localPlayer != null)
		{
			currentRing = FindNearestRing();
		}
		if (curState == EClassroomState.Prepare)
		{
			RefreshTeacherFlashlight();
			prepareTimeCount = ConfigManager.LevelSceneSetting.maxPrepareTimeCount;
			MonoSingletonT<AudioManager>.Instance.PlayOneShot(AudioEvents.sfx_ClassBell_sfx, currentRing?.Position ?? Vector3.zero);
			MonoSingletonT<AudioManager>.Instance.StopBGM();
		}
		bool flag = classing;
		classing = curState == EClassroomState.Classing;
		if (curState == EClassroomState.Classing)
		{
			RefreshTeacherFlashlight();
			classTimeCount = SingletonT<RoomRuleDataManager>.Instance.GetCurrentIntValue(ERoomRuleId.ClassDuration);
			ClassDuration = classTimeCount;
			MonoSingletonT<SteamAchievementManager>.Instance.RecordServerClassStarted(classTimeCount);
			if (currentFloor != 11)
			{
				MonoSingletonT<AudioManager>.Instance.PlayOneShot(AudioEvents.sfx_ClassBell_sfx, currentRing?.Position ?? Vector3.zero);
			}
			else if (!flag)
			{
				busStartSoundPending = true;
				TryPlayBusStartSound();
			}
			MonoSingletonT<AudioManager>.Instance.StopBGM();
		}
		finishing = curState == EClassroomState.ClassFinish;
		if (curState == EClassroomState.ClassFinish)
		{
			hasCompletedClass = true;
			finishTimeCount = ConfigManager.LevelSceneSetting.maxFinishTimeCount;
			MonoSingletonT<AudioManager>.Instance.PlayOneShot(AudioEvents.sfx_ClassBell_sfx, currentRing?.Position ?? Vector3.zero);
			ReleaseStudentsFromPillars();
			ClearSlipperyFruit();
			MonoSingletonT<AudioManager>.Instance.StopBGM();
		}
		if (curState == EClassroomState.BeforeClass)
		{
			BackClassSetting();
			if (hasCompletedClass && !hasShownFirstElevatorArrival)
			{
				hasShownFirstElevatorArrival = true;
				ClassroomNotify.ElevatorArrived();
				if (MonoSingletonT<NetManager>.Instance.IsHost())
				{
					foreach (Unit value2 in MonoSingletonT<UnitManager>.Instance.unitsDict.Values)
					{
						ElevatorComponent component = value2.GetComponent<ElevatorComponent>();
						if (!(component?.Config == null) && component.Config.floorNumber == currentFloor)
						{
							component.OpenDoors();
							component.PlayArrivalSound();
							break;
						}
					}
				}
			}
			if (MonoSingletonT<NetManager>.Instance.IsHost())
			{
				MonoSingletonT<NetManager>.Instance.SetRoomStarted(started: false);
			}
		}
		ClassroomNotify.ClassroomStateChanged(curState);
		return;
		IL_0072:
		StudentItemWeights.ResetRefillCooldown();
		goto IL_0077;
	}

	private void RefreshTeacherFlashlight()
	{
		Unit teacher = MonoSingletonT<UnitManager>.Instance.localPlayer;
		Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(teacherFlashlightUID);
		bool flag = SupportsTeacherFlashlight && teacher != null && teacher.IsTeacher && (curState == EClassroomState.Prepare || curState == EClassroomState.Classing || curState == EClassroomState.ClassFinish);
		if (unitByUID != null && unitByUID.isActived)
		{
			if (flag && unitByUID.GetData<RoleData>().NetData.MountingPointNet.MountingUID == teacher.UID)
			{
				return;
			}
			RecycleTeacherFlashlight(unitByUID);
		}
		teacherFlashlightUID = 0uL;
		if (flag && !(teacher.model == null) && curState != EClassroomState.ClassFinish && !teacher.GetData<RoleData>().NetData.WaitingForTeacherPlacement)
		{
			int id = ((teacher.ID == 1002) ? 4016 : 4012);
			teacherFlashlightUID = MonoSingletonT<UnitManager>.Instance.CreateCommonUnitDirectly(id, teacher.Position, default, delegate(ref UnitDataNet data)
			{
				data.IsInteraction = false;
				data.FlashlightOn = true;
				data.MountingPointNet = new MountingPointDataNet
				{
					HaveValue = true,
					IsKinematic = true,
					IsTrigger = true,
					IsInteraction = false,
					MountingUID = teacher.UID,
					MountingPoint = EUnitPartType.HandPosition_L,
					OtherPlayerMountingPoint = EUnitPartType.HandPosition_L,
					LayerName = "Interaction",
					isSync = false
				};
			})?.UID ?? 0;
		}
	}

	private static void RecycleTeacherFlashlight(Unit flashlight)
	{
		if (NetRuntime.IsServer)
		{
			MonoSingletonT<RoomManager>.Instance.GetUnitMessageHandler().OnUnitDestroyMessageRequest(null, new UnitDestroyMessageRequest_C2S
			{
				unitUID = flashlight.UID
			});
		}
		else
		{
			flashlight.SyncBack();
			flashlight.Back();
		}
	}

	private void ClearTeacherFlashlights()
	{
		teacherFlashlightUID = 0uL;
		if (!MonoSingletonT<NetManager>.Instance.IsHost() || MonoSingletonT<UnitManager>.Instance.unitsDict == null)
		{
			return;
		}
		List<Unit> list = new List<Unit>();
		foreach (Unit value in MonoSingletonT<UnitManager>.Instance.unitsDict.Values)
		{
			if (value.isActived && value.GetComponent<FlaslightComponent>() != null)
			{
				list.Add(value);
			}
		}
		foreach (Unit item in list)
		{
			RecycleTeacherFlashlight(item);
		}
	}

	private void ClearSlipperyFruit()
	{
		if (!MonoSingletonT<NetManager>.Instance.IsHost() || MonoSingletonT<UnitManager>.Instance.unitsDict == null)
		{
			return;
		}
		List<Unit> list = new List<Unit>();
		foreach (Unit value in MonoSingletonT<UnitManager>.Instance.unitsDict.Values)
		{
			if (value.isActived)
			{
				ThrowablePeelFoodComponent component = value.GetComponent<ThrowablePeelFoodComponent>();
				if (component != null && (component is BananaComponent || component.State == PeelFoodState.ThrownPeel))
				{
					list.Add(value);
				}
			}
		}
		foreach (Unit item in list)
		{
			item.SyncBack();
		}
	}

	private void ClearClassItems()
	{
		if (!MonoSingletonT<NetManager>.Instance.IsHost() || MonoSingletonT<UnitManager>.Instance.unitsDict == null)
		{
			return;
		}
		List<Unit> list = new List<Unit>();
		foreach (Unit value in MonoSingletonT<UnitManager>.Instance.unitsDict.Values)
		{
			if (value != null && value.isActived && (value.UnitType == EUnitType.StudentTrickItem || value.UnitType == EUnitType.StudentStudyItem) && (currentSetting == null || !currentSetting.OwnsBoundUnit(value)) && !cleaningExteriorUnits.Contains(value.UID))
			{
				list.Add(value);
			}
		}
		foreach (Unit item in list)
		{
			item?.SyncBack();
		}
	}

	private void ReleaseStudentsFromPillars()
	{
		if (!MonoSingletonT<NetManager>.Instance.IsHost() || MonoSingletonT<UnitManager>.Instance.unitsDict == null)
		{
			return;
		}
		foreach (Unit value in MonoSingletonT<UnitManager>.Instance.unitsDict.Values)
		{
			PunishPillarComponent punishPillarComponent = value?.GetComponent<PunishPillarComponent>();
			if (punishPillarComponent != null && punishPillarComponent.bindStudent != null)
			{
				StudentReleaseMessageRequest_C2S request = new StudentReleaseMessageRequest_C2S
				{
					pillarUID = value.UID,
					studentUID = punishPillarComponent.bindStudent.UID
				};
				MonoSingletonT<RoomManager>.Instance.GetSkillMessageHandler().ReleaseStudentOnServer(0uL, request);
			}
		}
	}

	public void ClassPrepare(ulong ringUID = 0uL, bool allowSinglePlayerDebug = false)
	{
		if (!MonoSingletonT<NetManager>.Instance.IsHost() || curState != EClassroomState.BeforeClass || IsAssigningClassRoles)
		{
			return;
		}
		currentRing = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(ringUID);
		if (ringUID == 0L && MonoSingletonT<UnitManager>.Instance.localPlayer != null)
		{
			currentRing = FindNearestRing();
		}
		if (currentRing == null || currentRing.ID != 4007 || !currentRing.isActived || currentRing.GetComponent<StartClassRingComponent>() == null)
		{
			return;
		}
		StudentNPCSpawner studentNPCSpawner = ((currentRing.model != null) ? currentRing.model.GetComponent<StudentNPCSpawner>() : null);
		if (studentNPCSpawner == null)
		{
			Debug.LogWarning("上课铃没有配置 StudentNPCSpawner，无法开始上课。");
			return;
		}
		ClassroomConfig classroomConfig = UnityEngine.Object.FindFirstObjectByType<ClassroomConfig>();
		if (classroomConfig == null || classroomConfig.classroomTransList.IsNullOrEmpty())
		{
			return;
		}
		ClassroomItem classroomItem = null;
		float num = float.MaxValue;
		foreach (ClassroomItem classroomTrans in classroomConfig.classroomTransList)
		{
			if (!(classroomTrans == null) && classroomTrans.floorIndex > 0)
			{
				float sqrMagnitude = (classroomTrans.transform.position - currentRing.Position).sqrMagnitude;
				if (!(sqrMagnitude >= num))
				{
					num = sqrMagnitude;
					classroomItem = classroomTrans;
				}
			}
		}
		if (classroomItem == null || classroomItem.teacherPos == null)
		{
			return;
		}
		currentFloor = classroomItem.floorIndex;
		int targetSubtype = GetTableSetSubtype(currentFloor);
		ResetClassState();
		hostPreparedClassroomFloor = classroomItem.floorIndex;
		bool flag = hostPreparedClassroomFloor == 11;
		teacherSpawnPoint = (flag ? classroomItem.teacherPos : null);
		Vector3 position = classroomItem.teacherPos.position;
		List<Unit> list = MonoSingletonT<RoomManager>.Instance.CurrentRoom?.GetPlayers().Values.Where((Unit unit2) => unit2 != null && unit2.isPlayer && unit2.isActived && !unit2.IsDead).ToList();
		if (list == null || list.Count == 0)
		{
			return;
		}
		for (int num2 = 0; num2 < list.Count; num2++)
		{
			Unit unit = list[num2];
			if (unit != null && unit.isPlayer && unit.isActived && (unit.LastArrivedFloor ?? 2) != currentFloor)
			{
				(Vector3, Vector3) playerRoomInitPosition = MonoSingletonT<RoomManager>.Instance.GetPlayerRoomInitPosition(num2, currentFloor);
				TeleportClassPlayer(unit, playerRoomInitPosition.Item1, playerRoomInitPosition.Item2, currentFloor);
			}
		}
		IsAssigningClassRoles = true;
		try
		{
			if (false)
			{
				if (list[0].IsTeacher)
				{
					if (flag)
					{
						RememberTeacher(list[0]);
					}
					else
					{
						TeleportClassPlayer(list[0], position, Vector3.zero);
					}
				}
			}
			else if (!AssignClassTeacher(list, position, flag))
			{
				ClearTeacherPlacements();
				Debug.LogWarning("上课身份分配未完成，请重新按铃。");
				return;
			}
			ChangeState(EClassroomState.Prepare);
		}
		finally
		{
			IsAssigningClassRoles = false;
		}
		List<cfg.Unit> list2 = Tables.TbUnit.DataList.FindAll((cfg.Unit unit2) => unit2.SubType == targetSubtype && !string.IsNullOrWhiteSpace(unit2.ModelPath));
		cfg.Unit unitConfig = ((list2.Count > 0) ? list2[UnityEngine.Random.Range(0, list2.Count)] : null);
		HostLoadTableSettingScene(unitConfig, classroomItem.transform.position, studentNPCSpawner, classroomItem);
		MonoSingletonT<NetManager>.Instance.SetRoomStarted(started: true);
	}

	private void TryPlayBusStartSound()
	{
		TableSettingComponent tableSettingComponent = currentSetting;
		if (busStartSoundPending && !(tableSettingComponent?.owner?.model == null) && tableSettingComponent.owner.UnitTable?.SubType == GetTableSetSubtype(11))
		{
			busStartSoundPending = false;
			BusBoardingArea componentInChildren = tableSettingComponent.owner.model.GetComponentInChildren<BusBoardingArea>(includeInactive: true);
			if (componentInChildren != null)
			{
				MonoSingletonT<AudioManager>.Instance.PlayOneShot(AudioEvents.sfx_BusMove_sfx, componentInChildren.CabinCenter);
			}
		}
	}

	private void BoardBusStudents()
	{
		TableSettingComponent tableSettingComponent = currentSetting;
		if (curState != EClassroomState.Classing || hostPreparedClassroomFloor != 11 || tableSettingComponent == null || !tableSettingComponent.loadFinished || tableSettingComponent.owner?.model == null || tableSettingComponent.owner.UnitTable?.SubType != GetTableSetSubtype(11))
		{
			return;
		}
		Room currentRoom = MonoSingletonT<RoomManager>.Instance.CurrentRoom;
		if (currentRoom == null)
		{
			return;
		}
		BusBoardingArea componentInChildren = tableSettingComponent.owner.model.GetComponentInChildren<BusBoardingArea>();
		if (componentInChildren == null || componentInChildren.studentBoardingPoint == null)
		{
			Debug.LogWarning("校巴没有配置学生上车点。", tableSettingComponent.owner.model);
			return;
		}
		Vector3 position = componentInChildren.studentBoardingPoint.position;
		List<UnitTeleportPositionMessageResponse_S2C> list = new List<UnitTeleportPositionMessageResponse_S2C>();
		foreach (Unit value in currentRoom.GetPlayers().Values)
		{
			if (value != null && value.isPlayer && value.UnitSubType == EUnitSubType.Student && value.isActived && !value.IsDead && !(value.transform == null) && !componentInChildren.Contains(value.Position))
			{
				list.Add(new UnitTeleportPositionMessageResponse_S2C
				{
					unitUID = value.UID,
					position = position,
					rotation = value.Rotation,
					floor = 11
				});
			}
		}
		if (list.Count == 0)
		{
			return;
		}
		UnitMessageHandler unitMessageHandler = MonoSingletonT<RoomManager>.Instance.GetUnitMessageHandler();
		foreach (UnitTeleportPositionMessageResponse_S2C item in list)
		{
			unitMessageHandler.OnUnitTeleportPositionMessageResponse(item);
		}
		MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(new BusBoarding_S2C
		{
			settingUID = tableSettingComponent.owner.UID,
			passengers = list
		});
	}

	internal void TeleportClassPlayer(Unit unit, Vector3 position, Vector3 rotation, int floor = 0)
	{
		UnitTeleportPositionMessageResponse_S2C unitTeleportPositionMessageResponse_S2C = new UnitTeleportPositionMessageResponse_S2C
		{
			unitUID = unit.UID,
			position = position,
			rotation = rotation,
			floor = floor
		};
		MonoSingletonT<RoomManager>.Instance.GetUnitMessageHandler().OnUnitTeleportPositionMessageResponse(unitTeleportPositionMessageResponse_S2C);
		MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(unitTeleportPositionMessageResponse_S2C);
	}

	private bool AssignClassTeacher(List<Unit> players, Vector3 teacherPosition, bool waitForBusLayout)
	{
		int num = 1;
		if (players == null || players.Count < 2)
		{
			Debug.LogWarning("至少需要两名玩家才能分配老师和学生。");
			return false;
		}
		num = Math.Min(players.Count - 1, MonoSingletonT<RoomManager>.Instance.PlayerLimit - 1);
		if (num < 1)
		{
			Debug.LogWarning("房间容量至少为两人才能分配老师和学生。");
			return false;
		}
		int num2 = Mathf.Clamp(SingletonT<RoomRuleDataManager>.Instance.GetCurrentIntValue(ERoomRuleId.ClassTeacherCount), 1, num);
		List<Unit> list = players.FindAll((Unit unit2) => unit2.IsTeacher);
		List<Unit> list2 = new List<Unit>(num2);
		List<Unit> list3 = new List<Unit>(players);
		AddRandomTeachers(list.FindAll((Unit unit2) => unit2.ID == 1002), list2, num2);
		RemoveSelectedTeachers(list3, list2);
		AddRandomTeachers(list3.FindAll((Unit unit2) => unit2.IsTeacher), list2, num2);
		RemoveSelectedTeachers(list3, list2);
		if (num2 == 1 && list.Count == 0)
		{
			AddRandomTeachers(list3.FindAll((Unit unit2) => !lastClassTeacherJoinIDs.Contains(GetClassPlayerJoinID(unit2))), list2, num2);
			RemoveSelectedTeachers(list3, list2);
		}
		AddRandomTeachers(list3, list2, num2);
		NetworkConnectionToClient connectByPlayerUID = MonoSingletonT<RoomManager>.Instance.GetConnectByPlayerUID(MonoSingletonT<UnitManager>.Instance.localPlayerUID);
		foreach (Unit player in players)
		{
			bool flag = list2.Contains(player);
			TeacherPlacement teacherPlacement = ((flag & waitForBusLayout) ? RememberTeacher(player) : null);
			if (player.IsTeacher != flag)
			{
				ForceChangeIndentifyMessageRequest_C2S request = new ForceChangeIndentifyMessageRequest_C2S
				{
					unitUID = player.UID,
					isTeacher = flag,
					position = ((flag && !waitForBusLayout) ? teacherPosition : Vector3.zero)
				};
				Unit unit = MonoSingletonT<RoomManager>.Instance.GetClassroomMessageHandler().OnForceChangeIndentifyMessageRequest(connectByPlayerUID, request, teacherPlacement != null);
				if (teacherPlacement != null && unit != null)
				{
					teacherPlacement.hiddenTeacherUID = unit.UID;
				}
			}
			else if (flag && !waitForBusLayout)
			{
				TeleportClassPlayer(player, teacherPosition, Vector3.zero);
			}
		}
		return MonoSingletonT<RoomManager>.Instance.CurrentRoom.GetPlayers().Values.Count((Unit unit2) => unit2 != null && unit2.isPlayer && unit2.isActived && !unit2.IsDead && unit2.IsTeacher) == num2;
	}

	private static void AddRandomTeachers(List<Unit> candidates, List<Unit> selectedTeachers, int targetCount)
	{
		while (selectedTeachers.Count < targetCount && candidates.Count > 0)
		{
			int index = UnityEngine.Random.Range(0, candidates.Count);
			selectedTeachers.Add(candidates[index]);
			candidates.RemoveAt(index);
		}
	}

	private static void RemoveSelectedTeachers(List<Unit> candidates, List<Unit> selectedTeachers)
	{
		for (int num = candidates.Count - 1; num >= 0; num--)
		{
			if (selectedTeachers.Contains(candidates[num]))
			{
				candidates.RemoveAt(num);
			}
		}
	}

	public Unit FindNearestRing()
	{
		float num = float.MaxValue;
		Unit result = null;
		foreach (Unit value in MonoSingletonT<UnitManager>.Instance.unitsDict.Values)
		{
			if (value != null && value.ID == 4007 && value.isActived && !(value.transform == null) && value.GetComponent<StartClassRingComponent>() != null)
			{
				float sqrMagnitude = (value.Position - MonoSingletonT<UnitManager>.Instance.localPlayer.Position).sqrMagnitude;
				if (!(sqrMagnitude >= num))
				{
					num = sqrMagnitude;
					result = value;
				}
			}
		}
		return result;
	}

	public async void HostLoadTableSettingScene(cfg.Unit unitConfig, Vector3 createPos, StudentNPCSpawner npcSpawner, ClassroomItem classroom = null)
	{
		if (!MonoSingletonT<NetManager>.Instance.IsHost())
		{
			return;
		}
		string scenePath = unitConfig?.ModelPath;
		if (string.IsNullOrWhiteSpace(scenePath))
		{
			BeginTeacherPlacement(0uL);
			await StartClassroomNpcs(npcSpawner, classroom);
			return;
		}
		int loadVersion = ++classroomLoadVersion;
		SceneManager sceneManager = MonoSingletonT<SceneManager>.Instance;
		int roomSceneVersion = sceneManager.SceneChangeVersion;
		RoomManager roomManager = MonoSingletonT<RoomManager>.Instance;
		Room room = roomManager.CurrentRoom;
		double sceneLoadStarted = Time.realtimeSinceStartupAsDouble;
		UnityEngine.SceneManagement.Scene scene = await ClassroomLayoutScene.LoadAsync(scenePath, IsCurrentLoad);
		if (!IsCurrentLoad() || !scene.IsValid() || !scene.isLoaded)
		{
			if (IsCurrentLoad())
			{
				ClearTeacherPlacements();
			}
			ClassroomLayoutScene.Unload(scene);
			return;
		}
		GameObject gameObject = scene.GetRootGameObjects().FirstOrDefault((GameObject o) => o.GetComponent<TableSettingConfig>() != null);
		ObjectModel objModel = ((gameObject != null) ? gameObject.GetComponent<ObjectModel>() : null);
		if (objModel == null)
		{
			ClearTeacherPlacements();
			ClassroomLayoutScene.Unload(scene);
			return;
		}
		UnitDataNet dataNet = MonoSingletonT<UnitManager>.Instance.CreateUnitNetData(unitConfig.Id, createPos, Vector3.zero, null, 0uL, syncMsg: false, fromPool: false);
		NetworkQualityLog.RecordClassroomLayout(dataNet.UID, "scene_load_finished", 0, (Time.realtimeSinceStartupAsDouble - sceneLoadStarted) * 1000.0);
		BeginBookLayout(dataNet.UID, (EBookSubject)UnityEngine.Random.Range(0, 3));
		Unit settingUnit = MonoSingletonT<UnitManager>.Instance.CreateCommonUnitAndBindObject(dataNet, MonoSingletonT<NetManager>.Instance.IsHost(), objModel);
		TableSettingComponent tableComp = settingUnit?.GetComponent<TableSettingComponent>();
		if (tableComp == null || !IsCurrentLoad())
		{
			if (IsCurrentLoad())
			{
				ClearTeacherPlacements();
			}
			DiscardLayout(scene, settingUnit, dataNet.UID, objModel);
			return;
		}
		LoadTableSettingSceneResponse_S2C message = new LoadTableSettingSceneResponse_S2C
		{
			bookSubject = BookSubject,
			scenePath = scenePath,
			dataNet = dataNet
		};
		BeginTeacherPlacement(tableComp.owner.UID);
		MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(message);
		tableComp.CreateUnitFromModel();
		await UniTask.WaitUntil(() => !IsCurrentLoad() || tableComp.loadFinished || tableComp.LoadFailed || !settingUnit.isActived || settingUnit.UID != dataNet.UID || settingUnit.model != objModel);
		if (!IsCurrentLoad() || !tableComp.loadFinished || tableComp.LoadFailed || !settingUnit.isActived || settingUnit.UID != dataNet.UID || settingUnit.model != objModel)
		{
			if (IsCurrentLoad())
			{
				ClearTeacherPlacements();
			}
			DiscardLayout(scene, settingUnit, dataNet.UID, objModel);
			return;
		}
		currentSetting = tableComp;
		currentLayoutScene = scene;
		if (classroom != null && classroom.floorIndex == 12)
		{
			foreach (Unit allUnit in tableComp.allUnits)
			{
				allUnit.GetComponent<BroomStorageComponent>()?.TrySpawnInitialBroom();
			}
		}
		OnTeacherLayoutReady(tableComp.owner.UID);
		if (curState == EClassroomState.Classing)
		{
			BoardBusStudents();
		}
		TryPlayBusStartSound();
		GameObject settingObject = ((settingUnit.model != null) ? settingUnit.model.gameObject : null);
		if (settingObject == null)
		{
			return;
		}
		await RefreshTableObstaclesAsync(settingObject);
		if (!IsCurrentLoad() || settingObject == null || currentSetting != tableComp || !settingUnit.isActived || settingUnit.model == null || settingUnit.model.gameObject != settingObject)
		{
			return;
		}
		if (classroom != null && classroom.floorIndex == 12)
		{
			await SpawnCleaningLeftoversAsync(settingObject, classroom, IsCurrentLoad);
			if (!IsCurrentLoad() || currentSetting != tableComp || settingObject == null)
			{
				return;
			}
		}
		await StartClassroomNpcs(npcSpawner, classroom);
		bool IsCurrentLoad()
		{
			if (this != null && loadVersion == classroomLoadVersion && sceneManager != null && sceneManager.SceneChangeVersion == roomSceneVersion && roomManager != null && room != null && roomManager.CurrentRoom == room && NetworkServer.active)
			{
				return IsPreparingOrClassing;
			}
			return false;
		}
	}

	private async UniTask StartClassroomNpcs(StudentNPCSpawner npcSpawner, ClassroomItem classroom)
	{
		NavMeshLink[] array = UnityEngine.Object.FindObjectsByType<NavMeshLink>(FindObjectsSortMode.None);
		foreach (NavMeshLink navMeshLink in array)
		{
			if (navMeshLink.isActiveAndEnabled)
			{
				navMeshLink.UpdateLink();
			}
		}
		if (npcSpawner != null)
		{
			await MonoSingletonT<StudentNPCManager>.Instance.CreateNPCsAsync(new StudentNPCSpawner[1] { npcSpawner }, classroom);
		}
	}

	internal async void OnResponseLoadTableSettingScene(string scenePath, UnitDataNet dataNet, EBookSubject subject, ClientClassSettingWait wait)
	{
		if (MonoSingletonT<NetManager>.Instance.IsHost())
		{
			return;
		}
		double sceneLoadStarted = Time.realtimeSinceStartupAsDouble;
		NetworkQualityLog.RecordClassroomLayout(dataNet.UID, "scene_load_started");
		UnityEngine.SceneManagement.Scene scene = await ClassroomLayoutScene.LoadAsync(scenePath, () => wait.IsCurrent);
		NetworkQualityLog.RecordClassroomLayout(dataNet.UID, "scene_load_finished", 0, (Time.realtimeSinceStartupAsDouble - sceneLoadStarted) * 1000.0);
		if (!wait.IsCurrent || !scene.IsValid() || !scene.isLoaded)
		{
			if (wait.IsSameLoad)
			{
				ReportTeacherLayoutFailure(dataNet.UID);
			}
			wait.Cancel();
			ClassroomLayoutScene.Unload(scene);
			return;
		}
		GameObject gameObject = scene.GetRootGameObjects().FirstOrDefault((GameObject o) => o.GetComponent<TableSettingConfig>() != null);
		ObjectModel objModel = ((gameObject != null) ? gameObject.GetComponent<ObjectModel>() : null);
		if (objModel == null)
		{
			ReportTeacherLayoutFailure(dataNet.UID);
			wait.Cancel();
			ClassroomLayoutScene.Unload(scene);
			return;
		}
		double realtimeSinceStartupAsDouble = Time.realtimeSinceStartupAsDouble;
		BeginBookLayout(dataNet.UID, subject);
		Unit settingUnit = MonoSingletonT<UnitManager>.Instance.CreateCommonUnitAndBindObject(dataNet, isLocal: false, objModel);
		NetworkQualityLog.RecordClassroomLayout(dataNet.UID, "root_bound", 0, (Time.realtimeSinceStartupAsDouble - realtimeSinceStartupAsDouble) * 1000.0);
		List<ClassroomUnitSpawn> list = await wait.WaitForManifest();
		TableSettingComponent tableSettingComponent = null;
		if (list != null && wait.IsCurrent && settingUnit != null && settingUnit.isActived && settingUnit.UID == dataNet.UID && settingUnit.model == objModel)
		{
			settingUnit.GetComponent<TableSettingComponent>()?.OnResponseLoadSetting(list, wait);
			tableSettingComponent = await wait.WaitForSetting();
		}
		if (!wait.IsCurrent || tableSettingComponent == null || settingUnit == null || !settingUnit.isActived || settingUnit.UID != dataNet.UID || settingUnit.model != objModel || tableSettingComponent.owner != settingUnit)
		{
			if (wait.IsSameLoad)
			{
				ReportTeacherLayoutFailure(dataNet.UID);
			}
			wait.Cancel();
			DiscardLayout(scene, settingUnit, dataNet.UID, objModel);
		}
		else
		{
			currentSetting = tableSettingComponent;
			currentLayoutScene = scene;
			OnTeacherLayoutReady(tableSettingComponent.owner.UID);
			wait.ApplyPendingBusTeleport();
			TryPlayBusStartSound();
		}
	}

	private static void DiscardLayout(UnityEngine.SceneManagement.Scene scene, Unit unit, ulong uid, ObjectModel model)
	{
		if (unit != null && unit.isActived && unit.UID == uid && model != null && unit.model == model && MonoSingletonT<UnitManager>.IsSingletonActive() && MonoSingletonT<UnitManager>.Instance.GetUnitByUID(uid) == unit)
		{
			TableSettingComponent component = unit.GetComponent<TableSettingComponent>();
			if (component != null && component.loadFinished)
			{
				component.ReleaseBoundUnits();
			}
			unit.Back();
		}
		ClassroomLayoutScene.Unload(scene);
	}

	private async UniTask RefreshTableObstaclesAsync(GameObject settingObject)
	{
		List<NavMeshObstacle> obstacles = (from obstacle in settingObject.GetComponentsInChildren<NavMeshObstacle>(includeInactive: true)
			where obstacle.isActiveAndEnabled && obstacle.carving
			select obstacle).ToList();
		if (obstacles.Count == 0)
		{
			return;
		}
		float waitTime = 0f;
		foreach (NavMeshObstacle item in obstacles)
		{
			if (item.carveOnlyStationary)
			{
				waitTime = Mathf.Max(waitTime, item.carvingTimeToStationary);
			}
			item.enabled = false;
		}
		try
		{
			await UniTask.DelayFrame(1);
		}
		finally
		{
			foreach (NavMeshObstacle item2 in obstacles)
			{
				if (item2 != null)
				{
					item2.enabled = true;
				}
			}
		}
		if (!(settingObject == null))
		{
			if (waitTime > 0f)
			{
				await UniTask.Delay(Mathf.CeilToInt(waitTime * 1000f));
			}
			await UniTask.DelayFrame(2);
		}
	}

	public static string GetClassroomNameKey(int floor)
	{
		return $"Unit_Floor_{floor}";
	}

	internal static bool IsClassroomFloor(int floor)
	{
		if (floor >= 1)
		{
			return floor <= 13;
		}
		return false;
	}

	public int GetTableSetSubtype(int floor)
	{
		return LayoutSubtypeForFloor(floor);
	}

	public static int LayoutSubtypeForFloor(int floor)
	{
		int num = (IsClassroomFloor(floor) ? floor : 2);
		return 700 + num;
	}

	public void ClassEnd(bool teacherWin)
	{
		FinishClass(teacherWin, null);
	}

	private void FinishClass(bool teacherWin, SteamMatchOutcome? outcome, bool allowDuringPrepare = false)
	{
		if (MonoSingletonT<NetManager>.Instance.IsHost() && (curState == EClassroomState.Classing || (allowDuringPrepare && curState == EClassroomState.Prepare)))
		{
			ClassEndMessageResponse_S2C classEndMessageResponse_S2C = CreateClassFinishResult(teacherWin);
			MonoSingletonT<SteamAchievementManager>.Instance.RecordServerClassAchievements(classEndMessageResponse_S2C, classTimeCount, outcome);
			MonoSingletonT<SteamAchievementManager>.Instance.RecordLocalClassAchievements(classEndMessageResponse_S2C);
			GiftListSession.RecordResult(classEndMessageResponse_S2C);
			if (outcome.HasValue && hostRoundTelemetry.TryFinish(out var snapshot))
			{
				SteamTelemetry.RecordHostRound(snapshot, outcome.Value);
			}
			ChangeState(EClassroomState.ClassFinish);
			SingletonT<UIManager>.Instance.ShowUI(EUIWindowType.ClassFinish, new UIClassFinishData(classEndMessageResponse_S2C));
			MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(classEndMessageResponse_S2C);
		}
	}

	private ClassEndMessageResponse_S2C CreateClassFinishResult(bool teacherWin)
	{
		List<Unit> list = MonoSingletonT<UnitManager>.Instance.playerList.FindAll((Unit player) => player?.isPlayer ?? false);
		Dictionary<ulong, int> dictionary = new Dictionary<ulong, int>();
		int num = 0;
		int num2 = 0;
		foreach (Unit item in list)
		{
			if (item.IsStudent)
			{
				num2++;
				BeCatchedComponent component = item.GetComponent<BeCatchedComponent>();
				MountingPointDataNet mountingPointNet = item.GetData<RoleData>().NetData.MountingPointNet;
				if (component?.catcher != null && mountingPointNet.HaveValue && mountingPointNet.MountingUID != 0L && mountingPointNet.MountingUID == component.catcher.UID)
				{
					num++;
					ulong capturingTeacherUID = component.CapturingTeacherUID;
					dictionary.TryGetValue(capturingTeacherUID, out var value);
					dictionary[capturingTeacherUID] = value + 1;
				}
			}
		}
		List<ClassFinishPlayerScore> list2 = new List<ClassFinishPlayerScore>();
		foreach (Unit item2 in list)
		{
			float value2 = 0f;
			if (item2.IsTeacher)
			{
				dictionary.TryGetValue(item2.UID, out var value3);
				value2 = value3;
			}
			else
			{
				playerScoreList.TryGetValue(item2.UID, out value2);
			}
			list2.Add(new ClassFinishPlayerScore
			{
				uid = item2.UID,
				steamID = item2.GetData<RoleData>().NetData.SteamID,
				playerName = item2.GetPlayerUnitName(),
				isTeacher = item2.IsTeacher,
				score = value2
			});
		}
		list2.Sort((ClassFinishPlayerScore left, ClassFinishPlayerScore right) =>
		{
			int num3 = right.isTeacher.CompareTo(left.isTeacher);
			if (num3 != 0)
			{
				return num3;
			}
			int num4 = right.score.CompareTo(left.score);
			return (num4 == 0) ? left.uid.CompareTo(right.uid) : num4;
		});
		return new ClassEndMessageResponse_S2C
		{
			isTeacherWin = teacherWin,
			studentScore = currentTrickCount,
			studentTargetScore = GetStudentTargetScore(num2),
			teacherScore = num,
			studentCount = num2,
			playerScores = list2.ToArray()
		};
	}

	private float GetStudentTargetScore(int studentCount)
	{
		return StudentNumBalanceConfig.GetStudentTargetScore(studentCount);
	}

	public void AddTrickCount(ulong playerUID, float count, bool applyScoreMultiplier = true)
	{
		if ((count > 0f) & applyScoreMultiplier)
		{
			count = GameUtility.CalculateScore(count);
		}
		TrickCountChangeMessageRequest_C2S trickCountChangeMessageRequest_C2S = new TrickCountChangeMessageRequest_C2S
		{
			unitUID = playerUID,
			changedCount = count
		};
		if (MonoSingletonT<NetManager>.Instance.IsHost())
		{
			NetworkConnectionToClient connectByPlayerUID = MonoSingletonT<RoomManager>.Instance.GetConnectByPlayerUID(MonoSingletonT<UnitManager>.Instance.localPlayerUID);
			MonoSingletonT<RoomManager>.Instance.GetClassroomMessageHandler().OnTrickCountChangeMessageRequest(connectByPlayerUID, trickCountChangeMessageRequest_C2S);
		}
		else
		{
			MonoSingletonT<RoomManager>.Instance.SendToServer(trickCountChangeMessageRequest_C2S);
		}
	}

	public void OnResponseTrickCountData(ulong uid, float count, bool playgroundMusic = false)
	{
		float previousScore = currentTrickCount;
		currentTrickCount += count;
		if (mechanismRoundActive)
		{
			mechanismProgressDirty = true;
		}
		Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
		if (curState == EClassroomState.Classing && count > 0f && localPlayer != null && localPlayer.IsStudent && uid == localPlayer.UID)
		{
			SteamTelemetry.MarkOnce(SteamTelemetryEvent.CoreActionCompleted);
		}
		if (playerScoreList.TryGetValue(uid, out var value))
		{
			playerScoreList.SetKeyValue(uid, value + count);
		}
		else
		{
			playerScoreList.SetKeyValue(uid, count);
		}
		MsgCenter.Broadcast(MsgID.OnTrickCountChanged);
		MsgCenter.Broadcast(MsgID.OnPlayerTrickCountChanged, uid, count, playgroundMusic);
		float studentTargetScore = StudentTargetScore;
		if (studentTargetScore > 0f && currentTrickCount >= studentTargetScore)
		{
			MonoSingletonT<SteamAchievementManager>.Instance.RecordServerTrickScore(uid, previousScore, currentTrickCount, studentTargetScore, classTimeCount, curState == EClassroomState.Classing);
			FinishClass(teacherWin: false, SteamMatchOutcome.StudentTrick);
		}
	}

	public void OnStudentGetCatched(Unit student)
	{
		if (student != null)
		{
			if (NetRuntime.IsServer && student.isPlayer && student.IsStudent && !catchedPlayerList.Contains(student.UID))
			{
				catchedPlayerList.Add(student.UID);
				PublishCaughtStudents();
			}
			if (student.UID == MonoSingletonT<UnitManager>.Instance.localPlayerUID)
			{
				ClassroomNotify.LocalStudentPunished();
			}
			MsgCenter.Broadcast(MsgID.OnStudentGetCaught);
			CheckIfAllStudengPunished();
		}
	}

	public void OnStudentGetRelease(Unit student)
	{
		if (student != null && NetRuntime.IsServer && student.isPlayer && student.IsStudent)
		{
			if (catchedPlayerList.Remove(student.UID))
			{
				PublishCaughtStudents();
			}
			CancelCaptureFinish();
			MsgCenter.Broadcast(MsgID.OnStudentGetCaught);
		}
	}

	private CaughtStudents_S2C CreateCaughtStudentsResponse()
	{
		return new CaughtStudents_S2C
		{
			studentUIDs = catchedPlayerList.ToArray()
		};
	}

	private void PublishCaughtStudents()
	{
		if (NetRuntime.IsServer)
		{
			MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(CreateCaughtStudentsResponse());
		}
	}

	public void ApplyCaughtStudents(CaughtStudents_S2C response)
	{
		if (!NetRuntime.IsServer)
		{
			catchedPlayerList.Clear();
			if (response.studentUIDs != null)
			{
				catchedPlayerList.AddRange(response.studentUIDs);
			}
			MsgCenter.Broadcast(MsgID.OnStudentGetCaught);
		}
	}

	private void TrackLocalRoundParticipation()
	{
		if (curState == EClassroomState.Classing && !telemetryRoundParticipated)
		{
			GameRoot inst = GameRoot.Inst;
			Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
			if (!(inst == null) && !inst.IsLoadingUIVisible && SceneHelper.CurSceneIsRoom() && NetRuntime.IsConnected && localPlayer != null && localPlayer.isActived && !(localPlayer.model == null))
			{
				telemetryRoundParticipated = true;
				telemetryRoundFloor = currentFloor;
				MonoSingletonT<SteamAchievementManager>.Instance.RecordLocalClassParticipation(localPlayer.UID);
				SteamTelemetry.MarkOnce(SteamTelemetryEvent.RoundStarted);
			}
		}
	}

	protected override void OnUpdate(float iDt)
	{
		base.OnUpdate(iDt);
		TrackLocalRoundParticipation();
		if (mechanismProgressDirty)
		{
			UpdateMechanisms();
		}
		if (classing)
		{
			classTimeCount -= iDt;
			if (classTimeCount < 0f)
			{
				classing = false;
				FinishClass(teacherWin: true, SteamMatchOutcome.TeacherTimeout);
			}
		}
		if (preparing && curState == EClassroomState.Prepare)
		{
			prepareTimeCount -= iDt;
			if (prepareTimeCount < 0f)
			{
				preparing = false;
				if (MonoSingletonT<NetManager>.Instance.IsHost())
				{
					ChangeState(EClassroomState.Classing);
				}
			}
		}
		if (!finishing)
		{
			return;
		}
		finishTimeCount -= iDt;
		if (finishTimeCount < 0f)
		{
			finishing = false;
			if (MonoSingletonT<NetManager>.Instance.IsHost())
			{
				ResetClassState();
				ChangeState(EClassroomState.BeforeClass);
			}
		}
	}

	public bool CanRingClassBell(bool isHost)
	{
		if (!isHost)
		{
			return !MonoSingletonT<RoomManager>.Instance.ClassBellHostOnly;
		}
		return true;
	}

	public void SendStartClassMsg(ulong ringUID)
	{
		if (!CanRingClassBell(MonoSingletonT<NetManager>.Instance.IsHost()))
		{
			MonoSingletonT<GameNotifyManager>.Instance.ShowRejected("Unit_StartClass_HostOnly");
			return;
		}
		if (MonoSingletonT<UnitManager>.Instance.playerList.Count <= 1)
		{
			MonoSingletonT<GameNotifyManager>.Instance.ShowRejected("Unit_CantSingleStart");
			return;
		}
		if (MonoSingletonT<NetManager>.Instance.IsHost())
		{
			ClassPrepare(ringUID);
			return;
		}
		StartClassMessageRequest_C2S message = new StartClassMessageRequest_C2S
		{
			ringUID = ringUID
		};
		MonoSingletonT<RoomManager>.Instance.SendToServer(message);
	}

	private void OnPlayerUnitRemoved(ulong playerUID, bool isStudentPlayer)
	{
		if (NetRuntime.IsServer && curState == EClassroomState.BeforeClass)
		{
			OnCleaningPlayersChanged();
		}
		if (!NetRuntime.IsServer || !IsPreparingOrClassing)
		{
			return;
		}
		Dictionary<ulong, Unit> dictionary = MonoSingletonT<RoomManager>.Instance.CurrentRoom?.GetPlayers();
		if (dictionary != null && dictionary.ContainsKey(playerUID))
		{
			RemoveTeacherPlacement(GetClassPlayerJoinID(dictionary[playerUID]));
			if (!dictionary.Values.Any((Unit player) => player.UID != playerUID && ((!isStudentPlayer) ? player.IsTeacher : player.IsStudent)))
			{
				FinishClass(isStudentPlayer, null, allowDuringPrepare: true);
			}
			else if (isStudentPlayer)
			{
				CheckIfAllStudengPunished();
			}
		}
	}

	public void CheckIfAllStudengPunished()
	{
		if (!NetRuntime.IsServer || curState != EClassroomState.Classing || captureFinishPending || !AreAllStudentsPunished())
		{
			return;
		}
		captureFinishPending = true;
		int version = ++captureFinishVersion;
		MonoSingletonT<TimeManager>.Instance.DelayCall(0.5f, (object args) =>
		{
			if (!(this == null) && version == captureFinishVersion)
			{
				captureFinishPending = false;
				if (NetRuntime.IsServer && curState == EClassroomState.Classing && AreAllStudentsPunished())
				{
					FinishClass(teacherWin: true, SteamMatchOutcome.TeacherCatch);
				}
			}
		});
	}

	private bool AreAllStudentsPunished()
	{
		if (!MonoSingletonT<UnitManager>.IsSingletonActive())
		{
			return false;
		}
		bool result = false;
		foreach (Unit player in MonoSingletonT<UnitManager>.Instance.playerList)
		{
			if (player != null && player.isPlayer && player.IsStudent)
			{
				result = true;
				if (player.CurState() != 103)
				{
					return false;
				}
			}
		}
		return result;
	}

	private void CancelCaptureFinish()
	{
		captureFinishVersion++;
		captureFinishPending = false;
	}

	public void ResetClassState()
	{
		ClearTeacherPlacements();
		classroomLoadVersion++;
		ExamAuthority.ResetRound();
		SteamAchievementManager.ResetLocalClassParticipation();
		hostRoundTelemetry.Cancel();
		hostPreparedClassroomFloor = 0;
		CancelCaptureFinish();
		busStartSoundPending = false;
		if (NetRuntime.IsServer)
		{
			ResetMechanisms();
		}
		classing = false;
		preparing = false;
		prepareTimeCount = 60f;
		classTimeCount = 600f;
		ClassDuration = 0f;
		DebugFreezeTrickCount = false;
		currentTrickCount = 0f;
		finishing = false;
		finishTimeCount = 60f;
		playerScoreList.Clear();
		catchedPlayerList.Clear();
		PublishCaughtStudents();
		MsgCenter.Broadcast(MsgID.OnStudentGetCaught);
	}

	public void BackClassSetting()
	{
		foreach (Unit item in new List<Unit>(MonoSingletonT<UnitManager>.Instance.unitsDict.Values))
		{
			if (item != null && item.isActived)
			{
				item.GetComponent<ClassroomBackDoorComponent>()?.ResetForBreak();
			}
		}
		Unit[] array = MonoSingletonT<UnitManager>.Instance.playerList.ToArray();
		UnityEngine.SceneManagement.Scene sceneByPath = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(MonoSingletonT<SceneManager>.Instance.CurrentScene.SceneData.Name);
		DebugUtil.LogI("开始重置课堂状态");
		Unit[] array2 = array;
		foreach (Unit unit in array2)
		{
			if (unit != null && unit.isActived)
			{
				if (unit.transform == null)
				{
					unit.GetComponent<AnimationComponent>()?.OnResetData();
					continue;
				}
				unit.GetComponent<FsmComponent>()?.ForceExitState();
				unit.GetComponent<AnimationComponent>()?.ResetCatchAnim();
				unit.GetComponent<AnimationComponent>()?.ClearAllStudentSitAnim();
				unit.GetComponent<AnimationComponent>()?.ResetTeacherAnim();
				unit.ClearMountingPos(resetScale: true, sendMsg: false);
				unit.ResetCompData();
				UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(unit.gameObject, sceneByPath);
			}
		}
		if (MonoSingletonT<NetManager>.Instance.IsHost())
		{
			for (int j = 0; j < array.Length; j++)
			{
				Unit unit2 = array[j];
				if (unit2 != null && unit2.isActived && !(unit2.transform == null))
				{
					(Vector3, Vector3) playerRoomInitPosition = MonoSingletonT<RoomManager>.Instance.GetPlayerRoomInitPosition(j, currentFloor);
					UnitTeleportPositionMessageResponse_S2C unitTeleportPositionMessageResponse_S2C = new UnitTeleportPositionMessageResponse_S2C
					{
						position = playerRoomInitPosition.Item1,
						rotation = playerRoomInitPosition.Item2,
						unitUID = unit2.UID,
						floor = currentFloor
					};
					MonoSingletonT<RoomManager>.Instance.GetUnitMessageHandler().OnUnitTeleportPositionMessageResponse(unitTeleportPositionMessageResponse_S2C);
					MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(unitTeleportPositionMessageResponse_S2C);
				}
			}
			ClearTeacherFlashlights();
			MonoSingletonT<StudentNPCManager>.Instance.BackAllNpcStudent();
		}
		if (returnFromCleaningRound)
		{
			cleaningExteriorUnits.Clear();
		}
		ClearClassItems();
		if (currentSetting != null)
		{
			TableSettingComponent tableSettingComponent = currentSetting;
			currentSetting = null;
			tableSettingComponent.ReleaseBoundUnits();
			tableSettingComponent.owner.Back();
		}
		ClassroomLayoutScene.Unload(currentLayoutScene);
		currentLayoutScene = default;
		ResetClassState();
		MsgCenter.Broadcast(MsgID.OnHoldStateChanged, argument0: false, 0f);
		Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
		if (localPlayer != null && localPlayer.IsTeacher)
		{
			(Vector3, Vector3) playerRoomInitPosition2 = MonoSingletonT<RoomManager>.Instance.GetPlayerRoomInitPosition(0, currentFloor);
			var (vector5, _) = playerRoomInitPosition2;
			vector5.x += UnityEngine.Random.Range(-0.5f, 0.5f);
			vector5.z += UnityEngine.Random.Range(-0.5f, 0.5f);
			localPlayer.SetPosition(vector5);
			localPlayer.SetRotation(playerRoomInitPosition2.Item2);
			MonoSingletonT<RoomManager>.Instance.ChangeIdentify(isTeacher: false, 1001, vector5);
		}
		if (returnFromCleaningRound && NetRuntime.IsServer)
		{
			returnFromCleaningRound = false;
			OnCleaningReturnToCorridor(currentFloor);
		}
	}

	private void HandleMechanismClassState(EClassroomState state)
	{
		if (!NetRuntime.IsServer)
		{
			return;
		}
		if (state == EClassroomState.Classing)
		{
			if (!mechanismRoundActive)
			{
				ResetMechanisms();
				LoadMechanismGrantPercents();
				mechanismRoundActive = true;
				mechanismProgressDirty = true;
			}
		}
		else if (mechanismRoundActive || MechanismUses != 0 || mechanismGrants != 0)
		{
			ResetMechanisms();
		}
	}

	private void LoadMechanismGrantPercents()
	{
		RoomRuleDataManager instance = SingletonT<RoomRuleDataManager>.Instance;
		if (!instance.GetCurrentBoolValue(ERoomRuleId.ClassMechanismEnabled))
		{
			return;
		}
		float num = instance.GetCurrentFloatValue(ERoomRuleId.ClassMechanismGrantPercent) * 100f;
		mechanismGrantPercents.Clear();
		float[] array = new float[3]
		{
			num,
			num * ConfigManager.GameSetting.MechanismSecondGrantProgressMultiplier,
			num * ConfigManager.GameSetting.MechanismThirdGrantProgressMultiplier
		};
		foreach (float num2 in array)
		{
			if (!float.IsNaN(num2) && !float.IsInfinity(num2) && num2 >= 0f && num2 <= 100f)
			{
				mechanismGrantPercents.Add(num2);
			}
		}
		mechanismGrantPercents.Sort();
	}

	private void ResetMechanisms()
	{
		UnitManager instance = MonoSingletonT<UnitManager>.Instance;
		if (instance != null)
		{
			ulong[] array = instance.TrickVoiceSenseUIDs.ToArray();
			foreach (ulong uID in array)
			{
				instance.GetUnitByUID(uID)?.GetComponent<TrickVoiceSenseComponent>()?.ResetAbility();
			}
		}
		mechanismRoundActive = false;
		mechanismProgressDirty = false;
		mechanismGrants = 0;
		mechanismGrantPercents.Clear();
		SetMechanismUses(0);
		if (instance != null)
		{
			ulong[] array = instance.ClassroomMechanismUIDs.ToArray();
			foreach (ulong uID2 in array)
			{
				instance.GetUnitByUID(uID2)?.GetComponent<IClassroomMechanism>()?.ResetMechanismForRound();
			}
		}
		PublishMechanismUses();
	}

	internal static int CountReachedMechanismGrants(float score, float targetScore, IReadOnlyList<float> percents, int alreadyGranted = 0)
	{
		if (targetScore <= 0f || float.IsNaN(targetScore) || float.IsInfinity(targetScore) || float.IsNaN(score) || float.IsInfinity(score))
		{
			return alreadyGranted;
		}
		int i;
		for (i = alreadyGranted; i < percents.Count && score >= targetScore * (percents[i] / 100f); i++)
		{
		}
		return i;
	}

	private void UpdateMechanisms()
	{
		if (!NetRuntime.IsServer || !classing || curState != EClassroomState.Classing || !mechanismRoundActive)
		{
			return;
		}
		mechanismProgressDirty = false;
		if (mechanismGrants >= mechanismGrantPercents.Count)
		{
			return;
		}
		int num = CountReachedMechanismGrants(currentTrickCount, StudentTargetScore, mechanismGrantPercents, mechanismGrants);
		if (mechanismGrants < num)
		{
			while (mechanismGrants < num)
			{
				mechanismGrants++;
				SetMechanismUses(MechanismUses + ConfigManager.GameSetting.MechanismUsesGrantedPerNode);
			}
			NotifyMechanismGranted();
			RefreshMechanismAvailability();
			PublishMechanismUses();
		}
	}

	public bool TryActivateMechanism(Unit teacher, IClassroomMechanism mechanism, Vector3 hitPoint)
	{
		if (!NetRuntime.IsServer || curState != EClassroomState.Classing || !mechanismRoundActive || !CanUseMechanism || mechanism == null || !mechanism.CanActivateBy(teacher, hitPoint))
		{
			return false;
		}
		MechanismUses--;
		mechanism.ActivateMechanism(teacher);
		if (mechanism is SurveillanceCameraComponent || mechanism is RadioBroadcastComponent)
		{
			MonoSingletonT<SteamAchievementManager>.Instance.RecordServerTeacherMechanismUsed(teacher.UID);
		}
		MonoSingletonT<GameNotifyManager>.Instance.HidePersistentTip("MechanismAvailable");
		if (mechanism.owner != null && MonoSingletonT<AudioManager>.Instance != null)
		{
			PlaySoundRequest request = new PlaySoundRequest
			{
				AudioName = AudioEvents.sfx_MechanismActive_sfx,
				UserUID = mechanism.owner.UID,
				Position = mechanism.owner.Position,
				PlaySoundType = EPlaySoundType.OneShoot
			};
			MonoSingletonT<AudioManager>.Instance.PlayOneShot(request.AudioName, request.Position, request);
		}
		MechanismUsesChanged?.Invoke(MechanismUses);
		RefreshMechanismAvailability();
		PublishMechanismUses();
		MechanismActivatedTips_S2C mechanismActivatedTips_S2C = new MechanismActivatedTips_S2C
		{
			remainingUses = MechanismUses,
			nextGrantTrickPercent = ((mechanismGrants < mechanismGrantPercents.Count) ? mechanismGrantPercents[mechanismGrants] : (-1f))
		};
		if (teacher.isLocalPlayer)
		{
			ShowMechanismActivatedTips(mechanismActivatedTips_S2C);
		}
		else
		{
			MonoSingletonT<RoomManager>.Instance.SendToClientByUID(teacher.UID, mechanismActivatedTips_S2C);
		}
		if (mechanism.owner != null)
		{
			MechanismActivatedTipsToStudent_S2C message = new MechanismActivatedTipsToStudent_S2C
			{
				activedMechanism = mechanism.owner.ID
			};
			NetworkConnectionToClient connectByPlayerUID = MonoSingletonT<RoomManager>.Instance.GetConnectByPlayerUID(teacher.UID);
			MonoSingletonT<RoomManager>.Instance.BroadcastToAllExcept(message, connectByPlayerUID);
		}
		return true;
	}

	private void RefreshMechanismAvailability()
	{
		UnitManager instance = MonoSingletonT<UnitManager>.Instance;
		if (!(instance == null))
		{
			ulong[] array = instance.ClassroomMechanismUIDs.ToArray();
			foreach (ulong uID in array)
			{
				instance.GetUnitByUID(uID)?.GetComponent<IClassroomMechanism>()?.RefreshMechanismAvailability();
			}
		}
	}

	private void SetMechanismUses(int uses)
	{
		uses = Mathf.Max(0, uses);
		if (MechanismUses != uses)
		{
			if (uses < MechanismUses)
			{
				MonoSingletonT<GameNotifyManager>.Instance.HidePersistentTip("MechanismAvailable");
			}
			MechanismUses = uses;
			MechanismUsesChanged?.Invoke(uses);
		}
	}

	private void NotifyMechanismGranted()
	{
		if (CanUseMechanism)
		{
			UnitManager instance = MonoSingletonT<UnitManager>.Instance;
			if ((object)instance != null && instance.localPlayer?.IsTeacher == true)
			{
				MonoSingletonT<GameNotifyManager>.Instance.ShowPersistentTip("MechanismAvailable", SingletonT<LocalizationMgr>.Instance.GetText("UI_Notify_MechanismAvailable"));
			}
		}
	}

	public void ShowMechanismActivatedTips(MechanismActivatedTips_S2C value)
	{
		UnitManager instance = MonoSingletonT<UnitManager>.Instance;
		if ((object)instance != null && instance.localPlayer?.IsTeacher == true)
		{
			MonoSingletonT<GameNotifyManager>.Instance.HidePersistentTip("MechanismAvailable");
			string notifyInfo = ((value.remainingUses > 0) ? string.Format(SingletonT<LocalizationMgr>.Instance.GetText("UI_Notify_MechanismUsesRemaining"), value.remainingUses) : ((!(value.nextGrantTrickPercent >= 0f)) ? SingletonT<LocalizationMgr>.Instance.GetText("UI_Notify_MechanismUsesExhausted") : string.Format(SingletonT<LocalizationMgr>.Instance.GetText("UI_Notify_MechanismNextGrant"), value.nextGrantTrickPercent)));
			MonoSingletonT<GameNotifyManager>.Instance.ShowCommonNotify(notifyInfo, null, 3f);
		}
	}

	private void PublishMechanismUses()
	{
		if (!NetRuntime.IsServer || MonoSingletonT<RoomManager>.Instance == null)
		{
			return;
		}
		MechanismUses_S2C mechanismUses_S2C = CreateMechanismUsesState();
		MechanismUses_S2C? mechanismUses_S2C2 = mLastPublishedMechanismUses;
		if (mechanismUses_S2C2.HasValue)
		{
			MechanismUses_S2C valueOrDefault = mechanismUses_S2C2.GetValueOrDefault();
			if (valueOrDefault.uses == mechanismUses_S2C.uses && valueOrDefault.grants == mechanismUses_S2C.grants)
			{
				return;
			}
		}
		MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(mechanismUses_S2C);
		mLastPublishedMechanismUses = mechanismUses_S2C;
	}

	private MechanismUses_S2C CreateMechanismUsesState()
	{
		return new MechanismUses_S2C
		{
			uses = MechanismUses,
			grants = mechanismGrants
		};
	}

	public void ApplyMechanismUses(MechanismUses_S2C value)
	{
		if (!NetRuntime.IsServer)
		{
			bool num = value.grants > mechanismGrants;
			mechanismGrants = value.grants;
			SetMechanismUses(value.uses);
			if (num)
			{
				NotifyMechanismGranted();
			}
		}
	}

	public void OnStudentUnitPassive(Unit unit)
	{
		if (MonoSingletonT<NetManager>.Instance.IsHost())
		{
			float valueOrDefault = playerScoreList.GetValueOrDefault(unit.UID);
			AddTrickCount(unit.UID, 0f - valueOrDefault);
		}
		OnStudentGetRelease(unit);
	}

	private TeacherPlacement RememberTeacher(Unit player)
	{
		uint classPlayerJoinID = GetClassPlayerJoinID(player);
		if (classPlayerJoinID == 0)
		{
			return null;
		}
		Vector3 rotation = Vector3.zero;
		if (!player.IsTeacher)
		{
			rotation = ((player.transform != null) ? player.Rotation : player.GetData<TransformData>().Rotation);
		}
		return pendingTeachers[classPlayerJoinID] = new TeacherPlacement
		{
			rotation = rotation
		};
	}

	private void BeginTeacherPlacement(ulong layoutUID)
	{
		if (pendingTeachers.Count != 0 && !(teacherSpawnPoint == null) && IsPreparingOrClassing)
		{
			if (++nextTeacherSpawnRound == 0)
			{
				nextTeacherSpawnRound++;
			}
			ClassroomTeacherSpawnPlan_S2C classroomTeacherSpawnPlan_S2C = new ClassroomTeacherSpawnPlan_S2C
			{
				round = nextTeacherSpawnRound,
				floor = hostPreparedClassroomFloor,
				layoutUID = layoutUID
			};
			MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(classroomTeacherSpawnPlan_S2C);
			ApplyTeacherSpawnPlan(classroomTeacherSpawnPlan_S2C);
		}
	}

	internal void ApplyTeacherSpawnPlan(ClassroomTeacherSpawnPlan_S2C plan)
	{
		if (IsPreparingOrClassing && plan.round != 0 && teacherSpawnPlan.round == 0)
		{
			teacherSpawnPlan = plan;
			if (plan.layoutUID == 0L)
			{
				WaitForBaseClassroom(plan).Forget();
			}
		}
	}

	private async UniTask WaitForBaseClassroom(ClassroomTeacherSpawnPlan_S2C plan)
	{
		NetworkConnection connection = NetRuntime.Connection;
		if (!Loaded())
		{
			await UniTask.WaitUntil(() => !IsCurrent() || Loaded());
		}
		if (!IsCurrent())
		{
			return;
		}
		if (ClassroomConfig.Active.GetClassroomByFloor(plan.floor)?.teacherPos == null)
		{
			Debug.LogWarning($"第 {plan.floor} 层没有教师出生点。");
			if (NetRuntime.IsServer)
			{
				ClearTeacherPlacements();
			}
			else
			{
				ReportTeacherLayoutFailure(plan.layoutUID);
			}
		}
		else
		{
			OnTeacherLayoutReady(0uL);
		}
		bool IsCurrent()
		{
			if (this != null && teacherSpawnPlan.round == plan.round)
			{
				return connection == NetRuntime.Connection;
			}
			return false;
		}
		static bool Loaded()
		{
			if (ClassroomConfig.Active != null)
			{
				return ClassroomConfig.Active.gameObject.scene.isLoaded;
			}
			return false;
		}
	}

	private static bool IsActiveTeacher(Unit player)
	{
		if (player != null && player.isPlayer && player.isActived && !player.IsDead)
		{
			return player.IsTeacher;
		}
		return false;
	}

	private void OnTeacherLayoutReady(ulong layoutUID)
	{
		if (!IsPreparingOrClassing || teacherSpawnPlan.round == 0 || teacherSpawnPlan.layoutUID != layoutUID || teacherLayoutReady)
		{
			return;
		}
		teacherLayoutReady = true;
		if (NetRuntime.IsServer)
		{
			foreach (Unit value in MonoSingletonT<RoomManager>.Instance.CurrentRoom.GetPlayers().Values)
			{
				if (value.isLocalPlayer)
				{
					OnTeacherReady(teacherSpawnPlan.round, value);
				}
				else
				{
					TryPlaceTeacher(value);
				}
			}
			return;
		}
		if (IsActiveTeacher(MonoSingletonT<UnitManager>.Instance.localPlayer))
		{
			MonoSingletonT<RoomManager>.Instance.SendToServer(new ClassroomTeacherReady_C2S
			{
				round = teacherSpawnPlan.round
			});
		}
	}

	private void ReportTeacherLayoutFailure(ulong layoutUID)
	{
		if (teacherSpawnPlan.round != 0 && teacherSpawnPlan.layoutUID == layoutUID && NetRuntime.IsConnected && IsActiveTeacher(MonoSingletonT<UnitManager>.Instance.localPlayer))
		{
			MonoSingletonT<RoomManager>.Instance.SendToServer(new ClassroomTeacherReady_C2S
			{
				round = teacherSpawnPlan.round,
				loadFailed = true
			});
		}
	}

	internal void OnTeacherReady(uint round, Unit player, bool loadFailed = false)
	{
		if (!NetRuntime.IsServer || round == 0 || teacherSpawnPlan.round != round || !pendingTeachers.TryGetValue(GetClassPlayerJoinID(player), out var value))
		{
			return;
		}
		if (loadFailed)
		{
			if (!value.playerReady)
			{
				RemoveTeacherPlacement(GetClassPlayerJoinID(player));
			}
		}
		else
		{
			value.playerReady = true;
			TryPlaceTeacher(player);
		}
	}

	private void TryPlaceTeacher(Unit teacher)
	{
		if (!teacherLayoutReady)
		{
			return;
		}
		uint classPlayerJoinID = GetClassPlayerJoinID(teacher);
		if (!pendingTeachers.TryGetValue(classPlayerJoinID, out var value) || !value.playerReady || value.sentToUID != 0L)
		{
			return;
		}
		int floor = teacherSpawnPlan.floor;
		if (teacherSpawnPoint == null || !IsActiveTeacher(teacher) || ElevatorComponent.HasLeftOrIsLeavingFloor(teacher, floor))
		{
			RemoveTeacherPlacement(classPlayerJoinID);
			return;
		}
		UnitTeleportPositionMessageResponse_S2C teleport = new UnitTeleportPositionMessageResponse_S2C
		{
			unitUID = teacher.UID,
			floor = floor,
			position = teacherSpawnPoint.position,
			rotation = value.rotation
		};
		value.sentToUID = teacher.UID;
		SyncTransformComponet component = teacher.GetComponent<SyncTransformComponet>();
		if (!teacher.isLocalPlayer && component != null)
		{
			component.AwaitingTeleportAck = true;
		}
		ApplyTeacherSpawnPose(teacher, teleport);
		value.hiddenTeacherUID = 0uL;
		MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(new ClassroomTeacherPlacement_S2C
		{
			round = teacherSpawnPlan.round,
			teleport = teleport
		});
		if (teacher.isLocalPlayer)
		{
			RemoveTeacherPlacement(classPlayerJoinID);
			RefreshTeacherFlashlight();
		}
	}

	private static void ApplyTeacherSpawnPose(Unit teacher, UnitTeleportPositionMessageResponse_S2C teleport)
	{
		MonoSingletonT<RoomManager>.Instance.GetUnitMessageHandler().OnUnitTeleportPositionMessageResponse(teleport);
		RoleData data = teacher.GetData<RoleData>();
		data.NetData.Position = teleport.position;
		data.NetData.Rotation = teleport.rotation;
		teacher.GetComponent<PlayerInvisibilityComponent>()?.FinishTeacherPlacement();
	}

	internal void ApplyTeacherPlacement(ClassroomTeacherPlacement_S2C message)
	{
		Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(message.teleport.unitUID);
		if (!IsActiveTeacher(unitByUID))
		{
			return;
		}
		bool waitingForTeacherPlacement = unitByUID.GetData<RoleData>().NetData.WaitingForTeacherPlacement;
		if (message.cancelled)
		{
			if (waitingForTeacherPlacement)
			{
				unitByUID.GetComponent<PlayerInvisibilityComponent>()?.FinishTeacherPlacement();
				if (unitByUID.isLocalPlayer && IsPreparingOrClassing)
				{
					RefreshTeacherFlashlight();
				}
			}
		}
		else if (message.round != 0 && message.round == teacherSpawnPlan.round && (!unitByUID.isLocalPlayer || teacherLayoutReady))
		{
			ApplyTeacherSpawnPose(unitByUID, message.teleport);
			if (unitByUID.isLocalPlayer)
			{
				MonoSingletonT<RoomManager>.Instance.SendToServer(new ClassroomTeacherPlaced_C2S
				{
					round = message.round,
					placedUID = unitByUID.UID
				});
				RefreshTeacherFlashlight();
			}
		}
	}

	internal void OnTeacherPlaced(uint round, ulong placedUID, Unit player)
	{
		if (NetRuntime.IsServer && teacherSpawnPlan.round == round && placedUID != 0L)
		{
			uint classPlayerJoinID = GetClassPlayerJoinID(player);
			if (pendingTeachers.TryGetValue(classPlayerJoinID, out var value) && value.sentToUID == placedUID)
			{
				RemoveTeacherPlacement(classPlayerJoinID);
			}
		}
	}

	private void RemoveTeacherPlacement(uint joinID)
	{
		if (pendingTeachers.TryGetValue(joinID, out var value))
		{
			ReleaseTeacherPose(value);
			pendingTeachers.Remove(joinID);
		}
	}

	private void ReleaseTeacherPose(TeacherPlacement placement)
	{
		if (placement.hiddenTeacherUID != 0L && MonoSingletonT<UnitManager>.IsSingletonActive())
		{
			MonoSingletonT<UnitManager>.Instance.GetUnitByUID(placement.hiddenTeacherUID)?.GetComponent<PlayerInvisibilityComponent>()?.FinishTeacherPlacement();
			if (NetRuntime.IsServer && MonoSingletonT<RoomManager>.IsSingletonActive())
			{
				MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(new ClassroomTeacherPlacement_S2C
				{
					round = teacherSpawnPlan.round,
					cancelled = true,
					teleport = new UnitTeleportPositionMessageResponse_S2C
					{
						unitUID = placement.hiddenTeacherUID
					}
				});
			}
		}
		if (placement.sentToUID != 0L && MonoSingletonT<UnitManager>.IsSingletonActive())
		{
			SyncTransformComponet syncTransformComponet = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(placement.sentToUID)?.GetComponent<SyncTransformComponet>();
			if (syncTransformComponet != null)
			{
				syncTransformComponet.AwaitingTeleportAck = false;
			}
		}
	}

	private void ClearTeacherPlacements()
	{
		foreach (TeacherPlacement value in pendingTeachers.Values)
		{
			ReleaseTeacherPose(value);
		}
		pendingTeachers.Clear();
		teacherSpawnPoint = null;
		teacherSpawnPlan = default;
		teacherLayoutReady = false;
	}
}
