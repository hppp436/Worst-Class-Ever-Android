using System;
using System.Collections.Generic;
using UnityEngine;

public class TargetManager : MonoSingletonT<TargetManager>
{
	private sealed class HitParts
	{
		private Collider source;

		private uint version;

		private readonly List<Transform> ancestors = new List<Transform>();

		public ObjectModel model;

		public ElevatorButtonConfig button;

		public SurveillanceCameraConfig camera;

		public RadioBroadcastConfig radio;

		public void Resolve(Collider collider)
		{
			Transform transform = collider.transform;
			if ((object)source != collider || version != ObjectModel.BindingVersion || !SameParents(transform))
			{
				source = collider;
				version = ObjectModel.BindingVersion;
				ancestors.Clear();
				Transform parent = transform.parent;
				while (parent != null)
				{
					ancestors.Add(parent);
					parent = parent.parent;
				}
				model = collider.GetComponentInParent<ObjectModel>();
				button = collider.GetComponentInParent<ElevatorButtonConfig>();
				if (model == null && button == null)
				{
					camera = null;
					radio = null;
				}
				else
				{
					camera = collider.GetComponentInParent<SurveillanceCameraConfig>(includeInactive: true);
					radio = collider.GetComponentInParent<RadioBroadcastConfig>(includeInactive: true);
				}
			}
		}

		private bool SameParents(Transform leaf)
		{
			Transform parent = leaf.parent;
			for (int i = 0; i < ancestors.Count; i++)
			{
				if ((object)parent != ancestors[i])
				{
					return false;
				}
				parent = parent.parent;
			}
			return parent == null;
		}
	}

	private float mSearchRadius = 1.5f;

	private float mMaxViewAngle = 60f;

	private LayerMask mGroundLayerMask;

	private LayerMask mInteractionWallLayerMask;

	private int playerLayer;

	private int hitBoxLayer;

	private int interactionPhysicsLayer;

	private readonly HitParts[] recentHits = new HitParts[8];

	private RaycastHit[] interactionHits = new RaycastHit[32];

	private static readonly IComparer<RaycastHit> HitDistanceComparer = Comparer<RaycastHit>.Create((RaycastHit left, RaycastHit right) => left.distance.CompareTo(right.distance));

	private HitParts GetHitParts(Collider collider)
	{
		int num = (collider.GetInstanceID() >> 1) & (recentHits.Length - 1);
		ref HitParts reference = ref recentHits[num];
		HitParts obj = reference ?? (reference = new HitParts());
		obj.Resolve(collider);
		return obj;
	}

	protected override void Awake()
	{
		base.Awake();
		playerLayer = LayerMask.NameToLayer("Player");
		hitBoxLayer = LayerMask.NameToLayer("HitBox");
		interactionPhysicsLayer = LayerMask.NameToLayer("Interaction");
	}

	protected override void OnInit()
	{
		base.OnInit();
		mGroundLayerMask = LayerMask.GetMask("Ground", "Obstacle", "Wall");
		mInteractionWallLayerMask = LayerMask.GetMask("Wall");
	}

	public Unit SearchInterectTarget(out RaycastHit hit)
	{
		return SearchInterectTarget(out hit, explainRejection: false);
	}

	private Unit SearchInterectTarget(out RaycastHit hit, bool explainRejection)
	{
		hit = default;
		Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
		if (localPlayer == null || (IsStudentInteractionBlocked(localPlayer) && (!explainRejection || !localPlayer.IsFullyLying)))
		{
			return null;
		}
		Camera mainCamera = MonoSingletonT<SceneManager>.Instance.MainCamera;
		if (mainCamera == null)
		{
			return null;
		}
		Vector3 pos = new Vector3((float)Screen.width * 0.5f, (float)Screen.height * 0.5f, 0f);
		Ray ray = mainCamera.ScreenPointToRay(pos);
		float rayDistance = ConfigManager.LevelInteractionSetting.rayDistance;
		float num = rayDistance + 0.6f;
		bool flag = MonoSingletonT<ClassroomManager>.IsSingletonActive() && MonoSingletonT<ClassroomManager>.Instance.currentFloor == 12;
		if ((localPlayer.IsStudent || localPlayer.IsTeacher) && (flag || PlaygroundBroadcastComponent.IsBusClassroom))
		{
			num = Mathf.Max(num, rayDistance + 0.8f);
		}
		StudentItemUseComponent component = localPlayer.GetComponent<StudentItemUseComponent>();
		if (component != null && component.IsItemUseCameraLocked)
		{
			return null;
		}
		LayerMask layerMask = (localPlayer.IsTeacher ? ConstantDefine.InteractionLayerMask_Teacher : ConstantDefine.InteractionLayerMask_Student);
		if (Physics.Raycast(ray, out hit, num, layerMask))
		{
			Collider collider = hit.collider;
			if (collider == null)
			{
				return null;
			}
			HitParts hitParts = GetHitParts(collider);
			Unit unit = ResolveInteractionHit(localPlayer, hit, explainRejection, rayDistance, hitParts);
			if (!CanInteractionRayPassThrough(localPlayer, hit, unit, hitParts.model))
			{
				return unit;
			}
			return SearchInteractionTargetThroughHits(ray, num, rayDistance, layerMask, localPlayer, explainRejection, out hit);
		}
		return null;
	}

	private Unit SearchInteractionTargetThroughHits(Ray ray, float rayDistance, float maxRayDistance, int layerMask, Unit player, bool explainRejection, out RaycastHit hit)
	{
		hit = default;
		int num;
		for (num = Physics.RaycastNonAlloc(ray, interactionHits, rayDistance, layerMask); num == interactionHits.Length; num = Physics.RaycastNonAlloc(ray, interactionHits, rayDistance, layerMask))
		{
			Array.Resize(ref interactionHits, interactionHits.Length * 2);
		}
		Array.Sort(interactionHits, 0, num, HitDistanceComparer);
		for (int i = 0; i < num; i++)
		{
			hit = interactionHits[i];
			Collider collider = hit.collider;
			if (!(collider == null))
			{
				HitParts hitParts = GetHitParts(collider);
				Unit unit = ResolveInteractionHit(player, hit, explainRejection, maxRayDistance, hitParts);
				if (!CanInteractionRayPassThrough(player, hit, unit, hitParts.model))
				{
					return unit;
				}
			}
		}
		hit = default;
		return null;
	}

	private bool CanInteractionRayPassThrough(Unit player, RaycastHit hit, Unit target, ObjectModel model)
	{
		if (player.IsTeacher)
		{
			return CanTeacherRayPassThrough(player, hit, target, model);
		}
		if (!player.IsStudent || hit.collider == null || (target != null && !target.IsTeacher))
		{
			return false;
		}
		int layer = hit.collider.gameObject.layer;
		if (layer != playerLayer && layer != hitBoxLayer)
		{
			return false;
		}
		Unit unit = ((model != null) ? MonoSingletonT<UnitManager>.Instance.GetUnitByUID(model.UID) : null);
		if (unit != null)
		{
			if (!unit.IsTeacher)
			{
				if (target == null)
				{
					return unit.IsStudent;
				}
				return false;
			}
			return true;
		}
		return false;
	}

	private bool CanTeacherRayPassThrough(Unit player, RaycastHit hit, Unit target, ObjectModel model)
	{
		Collider collider = hit.collider;
		if (collider == null)
		{
			return false;
		}
		int layer = collider.gameObject.layer;
		if (layer == interactionPhysicsLayer)
		{
			if (target != null)
			{
				return target.GetComponent<IInterectComponent>() == null;
			}
			return true;
		}
		if (layer != playerLayer && layer != hitBoxLayer)
		{
			return false;
		}
		CatchComponent component = player.GetComponent<CatchComponent>();
		if (component == null || component.catchedUnitUID == 0L)
		{
			return false;
		}
		if (model != null)
		{
			return model.UID == component.catchedUnitUID;
		}
		return false;
	}

	private Unit ResolveInteractionHit(Unit currentPlayer, RaycastHit hit, bool explainRejection, float maxRayDistance, HitParts parts)
	{
		ElevatorButtonConfig button = parts.button;
		ObjectModel objectModel = ((!(button != null)) ? null : button.Elevator?.GetComponent<ObjectModel>());
		if (objectModel == null)
		{
			objectModel = parts.model;
		}
		if (objectModel == null || objectModel.transform == null)
		{
			return null;
		}
		Unit unit = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(objectModel.UID);
		ElevatorComponent elevatorComponent = unit?.GetComponent<ElevatorComponent>();
		if (button != null)
		{
			if (elevatorComponent == null || !elevatorComponent.CanSelect(currentPlayer, button))
			{
				return null;
			}
		}
		else if (elevatorComponent != null)
		{
			return null;
		}
		SurveillanceCameraConfig camera = parts.camera;
		if (camera != null)
		{
			ObjectModel component = camera.GetComponent<ObjectModel>();
			unit = ((component != null) ? MonoSingletonT<UnitManager>.Instance.GetUnitByUID(component.UID) : null);
			if (unit?.GetComponent<SurveillanceCameraComponent>() == null)
			{
				return null;
			}
		}
		RadioBroadcastConfig radio = parts.radio;
		if (radio != null)
		{
			ObjectModel component2 = radio.GetComponent<ObjectModel>();
			unit = ((component2 != null) ? MonoSingletonT<UnitManager>.Instance.GetUnitByUID(component2.UID) : null);
			if (unit?.GetComponent<RadioBroadcastComponent>() == null)
			{
				return null;
			}
		}
		Vector3 interactionPoint = hit.point;
		if (currentPlayer.IsStudent && unit != null && unit.UnitSubType == EUnitSubType.PunishPillar)
		{
			PunishPillarComponent component3 = unit.GetComponent<PunishPillarComponent>();
			if (component3 != null && component3.TryGetPrisoner(hit.point, out var student, out interactionPoint))
			{
				unit = student;
			}
		}
		if (unit == null || unit == currentPlayer || (!unit.GetData<RoleData>().NetData.IsInteraction && !BeCatchedComponent.CanTeacherTakeNpcShield(currentPlayer, unit)))
		{
			return null;
		}
		float num = ((button != null) ? 0.6f : (unit.GetComponent<PlaygroundBroadcastComponent>()?.ExtraInteractionDistance ?? 0f));
		if (hit.distance > maxRayDistance + num)
		{
			return null;
		}
		float num2 = Vector3.Distance(currentPlayer.Position, new Vector3(interactionPoint.x, currentPlayer.Position.y, interactionPoint.z));
		float interactionDistance = ConfigManager.LevelInteractionSetting.GetInteractionDistance(currentPlayer);
		interactionDistance += unit.UnitTable?.ExtraInterectDistance ?? 0f;
		interactionDistance += num;
		if (currentPlayer.IsStudent && currentPlayer.IsSitting && unit.GetComponent<StudentItemComponent>() != null)
		{
			UnitDataNet netData = unit.GetData<RoleData>().NetData;
			MountingPointDataNet mountingPointNet = netData.MountingPointNet;
			if (netData.SourceConveyorUID != 0L && mountingPointNet.HaveValue && mountingPointNet.MountingUID == 0L && mountingPointNet.IsKinematic)
			{
				interactionDistance += Mathf.Max(0f, ConfigManager.LevelInteractionSetting.seatedConveyorExtraDistance);
			}
		}
		if (BeCatchedComponent.CanGrabNpcShield(currentPlayer, unit))
		{
			interactionDistance += Mathf.Max(0f, ConfigManager.LevelInteractionSetting.studentGrabExtraDistance);
		}
		if (num2 > interactionDistance)
		{
			return null;
		}
		if (unit.UnitType == EUnitType.ClassSet)
		{
			return null;
		}
		if (currentPlayer.IsStudent && unit.IsStudent && unit.CurState() != 103 && !BeCatchedComponent.CanGrabNpcShield(currentPlayer, unit))
		{
			return null;
		}
		IClassroomMechanism component4 = unit.GetComponent<IClassroomMechanism>();
		if (component4 != null && !component4.CanBeSelectedBy(currentPlayer))
		{
			return null;
		}
		if (unit.isLocalPlayer)
		{
			return null;
		}
		if (!TargetCanBeSelectedByLocalPlayer(unit, explainRejection))
		{
			return null;
		}
		Transform partRoot = currentPlayer.GetPartRoot(EUnitPartType.RayCheckPos);
		if (partRoot != null && Physics.Linecast(partRoot.position, interactionPoint, mInteractionWallLayerMask, QueryTriggerInteraction.Ignore))
		{
			return null;
		}
		return unit;
	}

	public bool TargetCanBeSelectedByLocalPlayer(Unit targetUnit)
	{
		return TargetCanBeSelectedByLocalPlayer(targetUnit, explainRejection: false);
	}

	private bool TargetCanBeSelectedByLocalPlayer(Unit targetUnit, bool explainRejection)
	{
		Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
		if (localPlayer != null && (!IsStudentInteractionBlocked(localPlayer) || (explainRejection && localPlayer.IsFullyLying)) && targetUnit != null && targetUnit.isActived && !targetUnit.IsDead && targetUnit != localPlayer)
		{
			RoleData data = targetUnit.GetData<RoleData>();
			if ((data != null && data.NetData.IsInteraction) || BeCatchedComponent.CanTeacherTakeNpcShield(localPlayer, targetUnit))
			{
				if (!explainRejection && !SeatInteractionUtility.CanInteract(localPlayer, targetUnit))
				{
					return false;
				}
				if (localPlayer.GetComponent<StudentItemUseComponent>()?.currentHoldUnit == targetUnit || localPlayer.GetComponent<MouthItemUseComponent>()?.currentMouthItem == targetUnit)
				{
					return false;
				}
				if (targetUnit.UnitSubType == EUnitSubType.BroomStorage)
				{
					return targetUnit.GetComponent<BroomStorageComponent>()?.CanSelect(localPlayer) ?? false;
				}
				if (targetUnit.UnitSubType == EUnitSubType.TrashCan)
				{
					return targetUnit.GetComponent<ItemDispenserComponent>()?.CanDispense(localPlayer) ?? false;
				}
				if (targetUnit.UnitSubType == EUnitSubType.DoodleBoard)
				{
					return targetUnit.GetComponent<DoodleBoardComponent>()?.CanAimAtPaper(localPlayer) ?? false;
				}
				if (targetUnit.UnitSubType == EUnitSubType.LightGroup)
				{
					return false;
				}
				if (targetUnit.UnitSubType == EUnitSubType.PlaygroundBroadcast)
				{
					PlaygroundBroadcastComponent component = targetUnit.GetComponent<PlaygroundBroadcastComponent>();
					if (component != null && !component.IsInInteractionArea(localPlayer.Position))
					{
						return false;
					}
				}
				if (targetUnit.UnitSubType == EUnitSubType.LightSwitch)
				{
					return targetUnit.GetComponent<LightSwitchComponent>()?.CanSelect(localPlayer) ?? false;
				}
				if (targetUnit.UnitSubType == EUnitSubType.ClassroomBackDoor)
				{
					return targetUnit.GetComponent<ClassroomBackDoorComponent>()?.CanSelect(localPlayer) ?? false;
				}
				if (localPlayer.IsTeacher && targetUnit.UnitSubType != EUnitSubType.ExamCheatSheet)
				{
					EUnitType unitType = targetUnit.UnitType;
					if (unitType == EUnitType.ClassRoomUnit_Student || unitType == EUnitType.StudentStudyItem || unitType == EUnitType.StudentTrickItem)
					{
						return false;
					}
				}
				if (localPlayer.IsStudent && targetUnit.UnitType == EUnitType.ClassRoomUnit_Teacher)
				{
					return false;
				}
				return targetUnit.UnitSubType switch
				{
					EUnitSubType.Cabinet_Teacher => MonoSingletonT<ClassroomManager>.Instance.CanChangeIdentify(localPlayer, 1001), 
					EUnitSubType.Cabinet_Teacher2 => MonoSingletonT<ClassroomManager>.Instance.CanChangeIdentify(localPlayer, 1002), 
					EUnitSubType.Cabinet_Student => MonoSingletonT<ClassroomManager>.Instance.CanChangeIdentify(localPlayer, 2001), 
					_ => true, 
				};
			}
		}
		return false;
	}

	public bool TryShowInteractionRejection()
	{
		Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
		if (localPlayer != null && localPlayer.isLocalPlayer && !localPlayer.IsDead && !localPlayer.IsStun)
		{
			InputComponent component = localPlayer.GetComponent<InputComponent>();
			if ((component == null || !component.IsControlLocked) && !MonoSingletonT<InputManager>.Instance.isCursorShowing && !MonoSingletonT<InputManager>.Instance.FrozedPlayerInput && localPlayer.GetComponent<BeCatchedComponent>()?.ShieldTarget == null)
			{
				Unit unit = SearchInterectTarget(out var _, explainRejection: true);
				string text = SeatInteractionUtility.GetBlockedTip(localPlayer, unit) ?? unit?.GetComponent<HotPotComponent>()?.GetPickupBlockedTip(localPlayer);
				if (text == null)
				{
					return false;
				}
				MonoSingletonT<GameNotifyManager>.Instance.ShowRejected(text);
				return true;
			}
		}
		return false;
	}

	private static bool IsStudentInteractionBlocked(Unit player)
	{
		if (player.BedBlocksItems || player.IsControllingRemoteDevice)
		{
			return true;
		}
		if (player.IsStudent)
		{
			int num = player.CurState();
			return num == 102 || num == 103;
		}
		return false;
	}

	public (GameObject, Unit, Vector3) SearchUseItemTarget(EItemUseType itemUseType)
	{
		Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
		if (localPlayer == null)
		{
			return (null, null, Vector3.zero);
		}
		Camera mainCamera = MonoSingletonT<SceneManager>.Instance.MainCamera;
		if (mainCamera == null)
		{
			return (null, null, Vector3.zero);
		}
		Vector3 pos = new Vector3((float)Screen.width * 0.5f, (float)Screen.height * 0.5f, 0f);
		Ray ray = mainCamera.ScreenPointToRay(pos);
		int layerMask = -1;
		float num = 100f;
		RaycastHit hitInfo;
		switch (itemUseType)
		{
		case EItemUseType.ProgressOnGround:
			num = ConfigManager.LevelInteractionSetting.itemUseDistance;
			if (Physics.Raycast(ray, out hitInfo, num, ConstantDefine.GroundLayerMask, QueryTriggerInteraction.Ignore))
			{
				return (hitInfo.collider.gameObject, null, hitInfo.point);
			}
			break;
		case EItemUseType.ProgressToUnit:
		case EItemUseType.ProgressOrUnit:
		case EItemUseType.ContinuesOrUnit:
		case EItemUseType.InstantToUnit:
			num = ConfigManager.LevelInteractionSetting.rayDistance;
			if (Physics.Raycast(ray, out hitInfo, num, layerMask, QueryTriggerInteraction.Ignore))
			{
				if (hitInfo.collider.gameObject == null)
				{
					return (null, null, Vector3.zero);
				}
				ObjectModel component = hitInfo.collider.gameObject.GetComponent<ObjectModel>();
				if (component == null || component.transform == null)
				{
					return (null, null, Vector3.zero);
				}
				Vector3 point = hitInfo.point;
				float num2 = Vector3.Distance(localPlayer.Position, new Vector3(point.x, localPlayer.Position.y, point.z));
				float interactionDistance = ConfigManager.LevelInteractionSetting.GetInteractionDistance(localPlayer);
				if (num2 > interactionDistance)
				{
					return (null, null, Vector3.zero);
				}
				Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(component.UID);
				if (unitByUID == null || !unitByUID.GetData<RoleData>().NetData.IsInteraction || unitByUID.isLocalPlayer)
				{
					return (null, null, Vector3.zero);
				}
				return (hitInfo.collider.gameObject, unitByUID, hitInfo.point);
			}
			break;
		}
		return (null, null, Vector3.zero);
	}

	public Unit SearchSkillTarget(out RaycastHit hit)
	{
		hit = default;
		Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
		if (localPlayer == null)
		{
			return null;
		}
		Camera mainCamera = MonoSingletonT<SceneManager>.Instance.MainCamera;
		if (mainCamera == null)
		{
			return null;
		}
		Vector3 pos = new Vector3((float)Screen.width * 0.5f, (float)Screen.height * 0.5f, 0f);
		Ray ray = mainCamera.ScreenPointToRay(pos);
		float rayDistance = ConfigManager.LevelInteractionSetting.rayDistance;
		if (Physics.Raycast(ray, out hit, rayDistance, localPlayer.IsTeacher ? ConstantDefine.InteractionLayerMask_Teacher : ConstantDefine.InteractionLayerMask_Student))
		{
			Collider collider = hit.collider;
			if (collider == null)
			{
				return null;
			}
			ObjectModel objectModel = collider.GetComponent<ObjectModel>();
			if (objectModel == null)
			{
				objectModel = collider.GetComponentInParent<ObjectModel>();
			}
			if (objectModel == null || objectModel.transform == null)
			{
				return null;
			}
			Vector3 point = hit.point;
			if (Vector3.Distance(localPlayer.Position, new Vector3(point.x, localPlayer.Position.y, point.z)) > ConfigManager.LevelInteractionSetting.skillTargetDistance)
			{
				return null;
			}
			Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(objectModel.UID);
			if (unitByUID == null || !unitByUID.GetData<RoleData>().NetData.IsInteraction || unitByUID == localPlayer)
			{
				return null;
			}
			if (!unitByUID.IsStudent)
			{
				return null;
			}
			if (unitByUID.isLocalPlayer)
			{
				return null;
			}
			return unitByUID;
		}
		return null;
	}

	public Quaternion GetCameraForwardRotation()
	{
		Camera mainCamera = MonoSingletonT<SceneManager>.Instance.MainCamera;
		if (mainCamera == null || mainCamera.transform == null)
		{
			return Quaternion.identity;
		}
		return Quaternion.Euler(0f, mainCamera.transform.eulerAngles.y, 0f);
	}
}
