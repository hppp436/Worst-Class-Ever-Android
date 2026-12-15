using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Mirror;
using TMPro;
using Unity.Collections;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Experimental.AI;
using WorstClassEver.Music;
using cfg;

public class StudentNPCComponent : UnitComponent
{
	private enum CleaningAction
	{
		SweepLitter = 0,
		SweepAnywhere = 1,
		Idle = 2,
		ReturnBroom = 3,
		CloseDrawer = 4,
		InspectDrawer = 5
	}

	private enum CleaningPhase
	{
		Waiting = 0,
		Fetching = 1,
		Walking = 2,
		Sweeping = 3,
		Idling = 4,
		WaitingToReturnBroom = 5,
		InspectingDrawer = 6
	}

	[StructLayout(LayoutKind.Sequential, Size = 1)]
	internal readonly struct SeatProjectionBatch : IDisposable
	{
		private static int depth;

		internal static SeatProjectionBatch Begin()
		{
			depth++;
			return default;
		}

		public void Dispose()
		{
			if (--depth == 0)
			{
				seatProjections.Clear();
			}
		}

		internal static bool Sample(Vector3 point, float radius, NavMeshQueryFilter filter, out NavMeshHit hit)
		{
			if (depth == 0)
			{
				return NavMesh.SamplePosition(point, out hit, radius, filter);
			}
			(Vector3, float, int, int) key = (point, radius, filter.agentTypeID, filter.areaMask);
			if (seatProjections.TryGetValue(key, out (bool, NavMeshHit) value))
			{
				hit = value.Item2;
				return value.Item1;
			}
			bool flag = NavMesh.SamplePosition(point, out hit, radius, filter);
			seatProjections.Add(key, (flag, hit));
			return flag;
		}
	}

	private struct TurnMotion
	{
		private int lastFrame;

		private float startAngle;

		private float direction;

		private TurnSpeedCurve curve;

		public float GetStep(float yawDelta, float topSpeed, float dt)
		{
			if (dt <= 0f || topSpeed <= 0f)
			{
				return 0f;
			}
			float num = Mathf.Abs(yawDelta);
			if (num <= 0.1f)
			{
				startAngle = 0f;
				return num;
			}
			float num2 = Mathf.Sign(yawDelta);
			if (startAngle == 0f || Time.frameCount - lastFrame > 1 || direction != num2 || num > startAngle + 8f)
			{
				startAngle = num;
				direction = num2;
				curve.Begin();
			}
			lastFrame = Time.frameCount;
			return curve.GetStep(Mathf.Clamp01(1f - num / startAngle), num, topSpeed, dt);
		}
	}

	private struct TurnSpeedCurve
	{
		private float speed;

		private float effort;

		private float inputRemaining;

		private float inputStrength;

		private float accelerationTime;

		public float PeakProgress { get; private set; }

		public void Begin()
		{
			speed = (inputRemaining = 0f);
			effort = UnityEngine.Random.Range(0.86f, 1.16f);
			PeakProgress = UnityEngine.Random.Range(0.18f, 0.48f);
			accelerationTime = UnityEngine.Random.Range(0.025f, 0.08f);
		}

		public float GetStep(float progress, float remaining, float topSpeed, float dt)
		{
			inputRemaining -= dt;
			if (inputRemaining <= 0f)
			{
				inputRemaining = UnityEngine.Random.Range(0.065f, 0.15f);
				inputStrength = UnityEngine.Random.Range(0.68f, 1.32f);
			}
			float num = ((progress < PeakProgress) ? Mathf.SmoothStep(0.62f, 1f, progress / PeakProgress) : Mathf.SmoothStep(1f, 0.68f, (progress - PeakProgress) / (1f - PeakProgress)));
			float num2 = topSpeed / accelerationTime;
			float target = Mathf.Min(topSpeed * effort * num * inputStrength, Mathf.Sqrt(2f * num2 * remaining));
			float num3 = speed;
			speed = Mathf.MoveTowards(speed, target, num2 * dt);
			return (num3 + speed) * 0.5f * dt;
		}
	}

	private struct HeadTurnMotion
	{
		private int lastFrame;

		private Quaternion aim;

		private Quaternion lastTarget;

		private float strokeAngle;

		private float travelled;

		private TurnSpeedCurve speedCurve;

		private Vector2 bend;

		private float correction;

		public Quaternion Update(Quaternion current, Quaternion target, float topSpeed, float dt)
		{
			if (dt <= 0f || topSpeed <= 0f)
			{
				return current;
			}
			float num = Quaternion.Angle(current, target);
			if (num <= 0.3f)
			{
				strokeAngle = 0f;
				return target;
			}
			if (strokeAngle <= 0f || Time.frameCount - lastFrame > 1 || Quaternion.Angle(lastTarget, target) > 8f || (travelled >= strokeAngle && num > 8f))
			{
				Begin(current, target, num);
			}
			lastTarget = target;
			lastFrame = Time.frameCount;
			float num2 = Quaternion.Angle(aim, target);
			float step = speedCurve.GetStep(Mathf.Clamp01(travelled / strokeAngle), num2, topSpeed, dt);
			if (num2 <= Mathf.Max(step, 0.3f))
			{
				strokeAngle = 0f;
				return target;
			}
			aim = Quaternion.RotateTowards(aim, target, step);
			travelled += step;
			float num3 = Mathf.Clamp01(travelled / strokeAngle);
			float peakProgress = speedCurve.PeakProgress;
			float num4 = ((num3 < peakProgress) ? Mathf.SmoothStep(0f, 1f, num3 / peakProgress) : ((num3 < 0.78f) ? Mathf.SmoothStep(1f, correction, (num3 - peakProgress) / (0.78f - peakProgress)) : Mathf.SmoothStep(correction, 0f, (num3 - 0.78f) / 0.22f)));
			Vector2 vector5 = bend * num4 * Mathf.Clamp01((num2 - step) / 7f);
			return aim * Quaternion.Euler(vector5.x, vector5.y, 0f);
		}

		private void Begin(Quaternion current, Quaternion target, float angle)
		{
			aim = current;
			strokeAngle = angle;
			travelled = 0f;
			speedCurve.Begin();
			correction = UnityEngine.Random.Range(-0.4f, 0f);
			Vector3 eulerAngles = (Quaternion.Inverse(current) * target).eulerAngles;
			Vector2 normalized = new Vector2(0f - Mathf.DeltaAngle(0f, eulerAngles.y), Mathf.DeltaAngle(0f, eulerAngles.x)).normalized;
			bend = normalized * (Mathf.Min(angle * 0.18f, UnityEngine.Random.Range(2.5f, 6f)) * ((UnityEngine.Random.value < 0.5f) ? (-1f) : 1f));
		}
	}

	private static class StateDebugNameCache<TState> where TState : struct, Enum
	{
		private static readonly Dictionary<TState, string> mNames = new Dictionary<TState, string>();

		public static string GetText(TState state)
		{
			if (!mNames.TryGetValue(state, out var value))
			{
				value = state.ToString();
				mNames.Add(state, value);
			}
			return value;
		}
	}

	private enum FakeBellStage
	{
		None = 0,
		Waiting = 1,
		Reacting = 2,
		Walking = 3,
		Ready = 4,
		Returning = 5
	}

	private enum HumanReleaseStage
	{
		None = 0,
		ReleasedReacting = 1,
		ReleasedShortStep = 2,
		ReleasedReturning = 3,
		ReleasedArrival = 4
	}

	private enum ReleaseLookTarget
	{
		None = 0,
		Teacher = 1,
		Seat = 2,
		Student = 3,
		Point = 4
	}

	private static readonly StudentNPCBehaviorPool.CleaningSettings DefaultCleaningSettings = new StudentNPCBehaviorPool.CleaningSettings();

	private readonly float[] cleaningWeights = new float[6];

	private const float CleaningArrivalDistance = 0.15f;

	private const float DrawerInspectionLeaveDistance = 1.3f;

	private const float BroomReturnMinDistance = 0.1f;

	private const float BroomReturnMaxDistance = 0.5f;

	private readonly List<ulong> cleaningCandidates = new List<ulong>();

	private ulong firstCleaningCandidate;

	private bool triedOtherCleaningCandidates;

	private bool choosingCleaningAction;

	private bool choosingCleaningTarget;

	private PlaygroundNavigationArea checkedLitterArea;

	private ToiletFoodComponent checkedLitter;

	private Vector3 checkedLitterPosition;

	private bool awaitingCleaningPath;

	private bool pendingFirstCleaningWalk;

	private Vector3 firstCleaningWalkStart;

	private bool walkedToCleaningBroom;

	private int randomPointAttempts;

	private int nextStorageSide;

	private static readonly ProfilerMarker CleaningChoiceMarker = new ProfilerMarker("NPC.Cleaning.SelectTarget");

	private static readonly ProfilerMarker CleaningPathMarker = new ProfilerMarker("NPC.Cleaning.RequestPath");

	private static readonly ProfilerMarker LitterFloorMarker = new ProfilerMarker("NPC.Cleaning.CheckLitterFloor");

	private ClassroomItem cleaningRoom;

	private CleaningAction cleaningAction;

	private CleaningPhase cleaningPhase;

	private Vector3 cleaningActionOrigin;

	private float cleaningActionRadius;

	private Vector3 cleaningDestination;

	private float cleaningBodyRadius;

	private int cleaningDrawerVersion;

	private ulong cleaningTarget;

	private ulong broomToFetch;

	private Vector3? plannedSweepPoint;

	private float cleaningTimer;

	private float cleaningCycle;

	private double nextCleaningCycle;

	private double sweepEndsAt;

	private bool canCloseAfterSweep;

	private int cleaningApproachRetries;

	private CleaningDrawerArea plannedDrawerArea;

	private Vector3 drawerApproachStart;

	private int nextDrawerSide;

	private int triedDrawerPoints;

	private Vector3[] drawerPoints;

	private bool drawerFacingSettled;

	private Vector3 drawerFacingOffset;

	private Quaternion drawerFacingRotation;

	private static readonly ProfilerMarker SeatPathMarker = new ProfilerMarker("NPC.Navigation.SeatPath");

	private const float PathLineHeight = 0.05f;

	private const float SeatApproachOffset = 0.5f;

	private const float SeatFrontApproachOffset = 0.75f;

	private const float SeatRearApproachOffset = 0.3f;

	private const float SeatApproachSampleRadius = 0.2f;

	private const float BusSeatHeightTolerance = 0.5f;

	private const float ToiletApproachSampleRadius = 0.05f;

	private const float SeatPathRetryInterval = 0.5f;

	private const float NavigationCheckInterval = 0.5f;

	private const float NavigationStuckTime = 2f;

	private const float NavigationRecoveryRadius = 1.5f;

	private const float LinkStartSpeed = 0.3f;

	private const float SeatedHeadMaxRotation = 180f;

	private const string StateDebugObjectName = "stateDebug";

	[SerializeField]
	private float stoppingDistance = 0.25f;

	private NavMeshAgent agent;

	private ObstacleAvoidanceType originalAvoidance;

	private float nextActivityCheck;

	private bool activityNavigationIdle;

	private float navigationTurnSpeed;

	private PlayerRunwayComponent runwaySpeed;

	private static int studentSpeedFrame = -1;

	private static float studentBaseSpeed;

	private RaycastHit[] sightHits = new RaycastHit[8];

	private Vector3[] pathCorners = new Vector3[16];

	private TurnMotion navigationTurn;

	private TurnMotion bodyTurn;

	private HeadTurnMotion headTurn;

	private float headTurnSensitivity = 1.6f;

	private float bodyTurnSensitivity = 1f;

	private bool hasDestination;

	private bool crossingLink;

	private bool linkUpdatePosition;

	private bool linkUpdateRotation;

	private Vector3 linkEndPosition;

	private float walkingSpeed;

	private float linkSpeed;

	private Vector3 seatApproachPosition;

	private ulong seatedChairUID;

	private Vector3 seatExitPosition;

	private float nextSeatPathRetryTime;

	private bool toiletEntering;

	private ulong leavingToiletUID;

	private float nextNavigationCheckTime;

	private float lastNavigationProgressTime;

	private Vector3 lastNavigationProgressPosition;

	private readonly NavMeshPath shortStepPath = new NavMeshPath();

	private readonly NavMeshPath[] seatApproachPaths = new NavMeshPath[4]
	{
		new NavMeshPath(),
		new NavMeshPath(),
		new NavMeshPath(),
		new NavMeshPath()
	};

	private readonly Vector3[] sampledChairPoints = new Vector3[12];

	private int sampledChairPointCount;

	private NavMeshPath checkedSeatPath;

	private NavMeshPath reusedSeatPath;

	private ChairComponent checkedChair;

	private Vector3 checkedSeatStart;

	private Vector3 checkedSeatEnd;

	private int checkedSeatFrame;

	private int checkedSeatMask;

	private bool animationInitialized;

	private bool lastMovingState;

	private bool lastSittingState;

	private bool hasDefaultHeadRotation;

	private Vector3 defaultHeadLocalEulerAngles;

	private Vector3 currentHeadLocalEulerAngles;

	private bool hasHeadOverride;

	private bool headResetRequested;

	private float headResetSpeed;

	private StudentNPCBehaviorPool behaviorPool;

	private StudentNPCBehaviorDefinition currentBehavior;

	private StudentNPCBehaviorDefinition previousBehavior;

	private IStudentNPCBehavior currentBehaviorExecutor;

	private float behaviorTimeRemaining;

	private float nextBehaviorDelay;

	private bool busToiletVisitPending;

	private bool classroomBehaviorLoopRunning;

	private int drawerItemLookFrame = -1;

	private bool teacherWasNearby;

	private float nextTeacherProximityCheck;

	private float teacherReactionAt = -1f;

	private float nextTeacherReactionAllowed;

	private TextMeshPro stateDebug;

	private string lastStateDebugText;

	private string stateDebugOverrideText;

	private float stateDebugOverrideEndTime;

	private bool npcActionStart;

	private ConveyorBeltComponent nearbyConveyor;

	private int nearbyConveyorSlot;

	private int teacherQueryFrame = -1;

	private float teacherQueryAngle;

	private Unit nearbyTeacher;

	private ulong nearbyTeacherUID;

	private int cacheAgentState;

	private static readonly Dictionary<(Vector3, float, int, int), (bool found, NavMeshHit hit)> seatProjections = new Dictionary<(Vector3, float, int, int), (bool, NavMeshHit)>();

	private AnimationComponent npcAnimation;

	private LocomotionComponent npcLocomotion;

	private SyncTransformComponet npcSync;

	private StudentItemUseComponent npcHand;

	private static readonly int MovingAnimationHash = Animator.StringToHash("IsMoving");

	private static readonly int SittingAnimationHash = Animator.StringToHash("IsSitting");

	private bool lightControlledSleep;

	private BedComponent lightReactionBed;

	private LightGroupComponent lightReactionGroup;

	private bool lightReactionIsOn;

	private float lightReactionRemaining;

	private float lightReactionPatience;

	private BedComponent targetBed;

	private float bedRetryTime;

	private float bedPathStarted;

	private bool navigatingToDoor;

	private ClassroomBackDoorComponent dormitoryDoor;

	private ulong dormitoryUnlockSoundUID;

	private float doorHoldTime;

	private float nextDormitoryDoorPathCheck;

	private bool bedDoorWasPassable;

	private float nextBedRenewal;

	private uint bedReservationRevision;

	private ulong reservedBedUID;

	private int bedPathRecoveryAttempts;

	private const float BedPathPendingTimeout = 2f;

	private const float BedPathTimeout = 60f;

	private const int MaxBedPathRecoveryAttempts = 2;

	private ulong failedBedUID;

	private float failedBedUntil;

	private int teacherSightFrame = -1;

	private ulong sightTeacherUID;

	private Vector3 sightStart;

	private Vector3 sightEnd;

	private bool teacherInSight;

	private FakeBellStage fakeBellStage;

	private float fakeBellTime;

	private float fakeBellInputTime;

	private float fakeBellStepTime;

	private float fakeBellGazeTime;

	private int fakeBellStepsRemaining;

	private bool fakeBellMoving;

	private Vector3 fakeBellStepTarget;

	private ChairComponent fakeBellReturnSeat;

	private bool fakeBellArrivalPending;

	private bool fakeBellSitWaiting;

	private float fakeBellSitTime;

	private bool fakeBellEager;

	private PlaygroundNavigationArea playgroundArea;

	private SportsEquipmentComponent playgroundEquipment;

	private ulong playgroundEquipmentUID;

	private ulong previousPlaygroundEquipment;

	private float playgroundExerciseEnd;

	private float? wanderArrivalYaw;

	private float wanderTurnStartTime;

	private float wanderTurnDegreesPerSecond;

	private float wanderTurnCorrection;

	private bool wanderPreviousUpdateRotation;

	private readonly List<SportsEquipmentComponent> playgroundEquipmentCandidates = new List<SportsEquipmentComponent>();

	private float nextEquipmentRenewal;

	private IEnumerator<Vector3> playgroundDestinations;

	private bool awaitingPlaygroundPath;

	private static readonly ProfilerMarker PlaygroundChoiceMarker = new ProfilerMarker("NPC.Playground.RequestPath");

	private Vector3 playgroundDestination;

	private float playgroundWaitUntil;

	private float playgroundPathStarted;

	private HumanReleaseStage humanReleaseStage;

	private float releasePreparationElapsed;

	private bool releasePreparationMoving;

	private float releasePreparationMoveRemaining;

	private float releasePreparationInputRemaining;

	private int releasePreparationMoveAttempts;

	private bool releaseNormalNavigationStarted;

	private float releasePhaseRemaining;

	private Vector3 releaseStepTarget;

	private Unit releaseTeacher;

	private float releaseGazeRemaining;

	private Vector2 releaseGazeError;

	private Vector2 releaseHeadAngles;

	private Vector2 releaseHeadVelocity;

	private bool releaseHeadControlActive;

	private bool releaseBodyRotationControlled;

	private bool releaseAgentUpdateRotation;

	private bool releaseAngularSpeedSaved;

	private float releaseOriginalAngularSpeed;

	private bool releasePreparationLookPending;

	private float releaseTurnIntensity = 1f;

	private float releaseTravelPauseDecision;

	private float releaseTravelPauseRemaining;

	private int releaseTravelPauseCount;

	private bool releaseArrivalAttempted;

	private float releaseArrivalElapsed;

	private float releaseArrivalLookRemaining;

	private float releaseArrivalHesitationRemaining;

	private bool releaseArrivalStepActive;

	private float releaseArrivalStepRemaining;

	private Vector3 releaseLookPoint;

	private ReleaseLookTarget releaseLookTarget;

	private Unit releaseLookStudent;

	private bool releaseSeatLookPending;

	private bool releaseLookSettled;

	private float releaseLookElapsed;

	private Vector2 releaseViewAngles;

	private Vector2 releaseViewVelocity;

	private float releaseLookBaseSpeed;

	private float releaseLookAcceleration;

	private float releaseLookDeceleration;

	private Vector2 releaseLookStrokeDistance;

	private float releaseLookRampDuration;

	private float releaseLookTargetYaw;

	private bool releaseLookTargetYawReady;

	private float releaseLookEyeHeight;

	private float releaseFluctuationTimer;

	private float releaseFluctuation = 1f;

	private float releaseFluctuationTarget = 1f;

	private Vector2 releaseNoiseTarget;

	private bool releaseArrivalReturningView;

	private float releaseMouseSampleRemaining;

	private float releaseMousePauseRemaining;

	private int releaseMousePauseCount;

	private Vector2 releaseMouseSpeed = Vector2.one;

	private Vector2 releaseMouseAimError;

	private RunwayPathConfig runwayPath;

	private int runwayLane;

	private float runwayDistance;

	private float runwayEndTime;

	private float runwayBlockedTime;

	private float nextBlockedStep;

	private bool runwayRunning;

	private bool runwayAligned;

	private bool runwayPreviousRotation;

	private float nextRunnerCheck;

	private float runnerSpeedFactor;

	private Vector3 runwayTangent;

	private Vector3 checkedRunwayEnd;

	private Vector3 checkedRunwayStart;

	private int checkedRunwayMask;

	private float checkedRunwayUntil;

	private NavMeshQuery? runwayQuery;

	private PolygonId checkedFloorPolygon;

	private float checkedLaneHeight;

	private static readonly ProfilerMarker RunwayStepMarker = new ProfilerMarker("NPC.Playground.RunStep");

	private readonly RaycastHit[] runwayObstacles = new RaycastHit[16];

	internal bool UsesCleaningBehavior => cleaningRoom != null;

	private StudentNPCBehaviorPool.CleaningSettings CleaningConfig => behaviorPool?.cleaning ?? DefaultCleaningSettings;

	private bool IsCleaningDrawerAction
	{
		get
		{
			CleaningAction cleaningAction = this.cleaningAction;
			return cleaningAction == CleaningAction.InspectDrawer || cleaningAction == CleaningAction.CloseDrawer;
		}
	}

	private Unit HeldBroom
	{
		get
		{
			Unit unit = npcHand?.currentHoldUnit;
			if (unit == null || unit.UnitSubType != EUnitSubType.Broom || !unit.isActived)
			{
				return null;
			}
			return unit;
		}
	}

	public static bool IsStateDebugVisible { get; private set; }

	internal StudentNPCArtBehaviorPool ArtBehaviorPool => behaviorPool as StudentNPCArtBehaviorPool;

	internal bool IsLookingAtDrawerItemThisFrame => drawerItemLookFrame == Time.frameCount;

	public ChairComponent TargetChair { get; private set; }

	public bool IsSitting { get; private set; }

	public StudentNPCBehaviorDefinition CurrentBehavior => currentBehavior;

	public IStudentNPCBehavior CurrentBehaviorExecutor => currentBehaviorExecutor;

	public Vector3 DefaultHeadLocalEulerAngles
	{
		get
		{
			if (!hasDefaultHeadRotation)
			{
				return Vector3.zero;
			}
			return defaultHeadLocalEulerAngles;
		}
	}

	internal bool CanQueueBusToiletVisit
	{
		get
		{
			if (classroomBehaviorLoopRunning)
			{
				return !busToiletVisitPending;
			}
			return false;
		}
	}

	internal bool CanSearchReplacementSeat
	{
		get
		{
			if (base.IsActive && !IsSitting && !hasDestination && FakeBellRoom == null && !HumanReleaseWaiting && !UsesDormitoryBehavior && !UsesCleaningBehavior && CanReturnToSeat() && agent != null && agent.enabled)
			{
				return agent.isOnNavMesh;
			}
			return false;
		}
	}

	internal Quaternion CurrentHeadRotation => Quaternion.Euler(currentHeadLocalEulerAngles);

	public bool UsesDormitoryBehavior
	{
		get
		{
			if (behaviorPool != null)
			{
				return behaviorPool.IsDormitory;
			}
			return false;
		}
	}

	private LightGroupComponent DormitoryLightGroup => LightGroupComponent.FindByRoom(base.owner.GetComponent<StudentBedComponent>()?.Bed?.Config?.Room?.roomId);

	private bool IsDormitorySleeping
	{
		get
		{
			if (UsesDormitoryBehavior && base.owner.IsFullyLying)
			{
				StudentNPCBehaviorDefinition studentNPCBehaviorDefinition = currentBehavior;
				if (studentNPCBehaviorDefinition == null)
				{
					return false;
				}
				return studentNPCBehaviorDefinition.BehaviorType == StudentNPCBehaviorType.BedSleep;
			}
			return false;
		}
	}

	private float dormitoryDoorHoldTime
	{
		get
		{
			return doorHoldTime;
		}
		set
		{
			doorHoldTime = value;
			if (value <= 0f && dormitoryUnlockSoundUID != 0L)
			{
				ClassroomBackDoorComponent.StopUnlockSound(dormitoryUnlockSoundUID);
				dormitoryUnlockSoundUID = 0uL;
			}
		}
	}

	private bool FakeBellStanding
	{
		get
		{
			FakeBellStage fakeBellStage = this.fakeBellStage;
			return fakeBellStage == FakeBellStage.Reacting || fakeBellStage == FakeBellStage.Walking || fakeBellStage == FakeBellStage.Ready || fakeBellStage == FakeBellStage.Returning;
		}
	}

	internal ClassroomItem FakeBellRoom { get; private set; }

	internal int BellSequence { get; private set; }

	internal bool HasBellSeat => fakeBellReturnSeat != null;

	internal bool WaitingToStandForBell => fakeBellStage == FakeBellStage.Waiting;

	internal bool ReadyForBellSeat
	{
		get
		{
			if (FakeBellStanding)
			{
				return leavingToiletUID == 0;
			}
			return false;
		}
	}

	internal bool BellReturnsToSeat
	{
		get
		{
			if (!UsesCleaningBehavior && !UsesPlaygroundBehavior)
			{
				return !UsesDormitoryBehavior;
			}
			return false;
		}
	}

	internal bool CanFinishBellWalk
	{
		get
		{
			if (FakeBellRoom != null && CanReturnToSeat() && IsInBellArea(FakeBellRoom, base.owner.Position))
			{
				int num = base.owner.CurState();
				return num == 0 || num == 1;
			}
			return false;
		}
	}

	public bool UsesPlaygroundBehavior => playgroundArea != null;

	private bool HumanReleaseActive => humanReleaseStage != HumanReleaseStage.None;

	private bool HumanReleaseWaiting
	{
		get
		{
			if (humanReleaseStage != HumanReleaseStage.ReleasedReacting && humanReleaseStage != HumanReleaseStage.ReleasedShortStep)
			{
				return humanReleaseStage == HumanReleaseStage.ReleasedArrival;
			}
			return true;
		}
	}

	private NPCReleaseSettings ReleaseSettings => ConfigManager.PlayerSetting.npcRelease;

	private float ReleaseLookSensitivity
	{
		get
		{
			uint num = (uint)(base.owner.UID ^ (base.owner.UID >> 32));
			num ^= num >> 16;
			num *= 2146121005;
			num ^= num >> 15;
			num *= 2221713035u;
			num ^= num >> 16;
			Vector2 lookSensitivity = ConfigManager.NpcLookSetting.lookSensitivity;
			return Mathf.Lerp(Mathf.Max(0.1f, Mathf.Min(lookSensitivity.x, lookSensitivity.y)), Mathf.Max(0.1f, Mathf.Max(lookSensitivity.x, lookSensitivity.y)), (float)(num & 0xFFFFFF) / 16777215f) * releaseTurnIntensity;
		}
	}

	private bool ReleaseTeacherValid
	{
		get
		{
			if (releaseTeacher != null && releaseTeacher.isActived && !releaseTeacher.IsDead)
			{
				return releaseTeacher.transform != null;
			}
			return false;
		}
	}

	private bool ReleaseLookActive => releaseLookTarget != ReleaseLookTarget.None;

	public event Action<StudentNPCBehaviorDefinition> ClassroomBehaviorStarted;

	public event Action<StudentNPCBehaviorDefinition> ClassroomBehaviorEnded;

	private void ReleaseCleaningTarget()
	{
		ReleaseCleaningReservation(ref cleaningTarget);
		ReleaseCleaningReservation(ref broomToFetch);
		plannedSweepPoint = null;
		walkedToCleaningBroom = false;
	}

	private void ReleaseCleaningReservation(ref ulong target)
	{
		if (target != 0L && MonoSingletonT<StudentNPCManager>.IsSingletonActive())
		{
			MonoSingletonT<StudentNPCManager>.Instance.ReleaseCleaningTarget(target, this);
		}
		target = 0uL;
	}

	internal void SetCleaningRoom(ClassroomItem room)
	{
		cleaningRoom = room;
		pendingFirstCleaningWalk = room != null;
		RefreshActivityAvoidance();
		EndCleaningAction();
	}

	internal bool DebugCancelCurrentCleaningAction()
	{
		if (!base.IsActive || !UsesCleaningBehavior || !npcActionStart || cleaningPhase == CleaningPhase.Waiting || agent == null || !CanReturnToSeat() || crossingLink || (agent.isActiveAndEnabled && agent.isOnNavMesh && agent.isOnOffMeshLink))
		{
			return false;
		}
		EndCleaningAction();
		ApplyAnimationState();
		return true;
	}

	private static float CleaningDuration(Vector2 range)
	{
		return Mathf.Max(0f, StudentNPCBehaviorRandom.Range(range.x, range.y));
	}

	private void EndCleaningAction(bool dropBroom = false, float? waitDuration = null)
	{
		Unit heldBroom = HeldBroom;
		if (cleaningPhase == CleaningPhase.Sweeping)
		{
			heldBroom?.GetComponent<BroomComponent>()?.OnItemStopUse(base.owner, EStudentItemUseType.Type1);
		}
		if (dropBroom && heldBroom != null && heldBroom.GetData<RoleData>().NetData.MountingPointNet.MountingUID == base.owner.UID)
		{
			base.owner.GetComponent<StudentItemUseComponent>().DropItemInPlace();
		}
		StopAgent();
		ClearLinkMovement();
		walkingSpeed = 0f;
		ReleaseCleaningTarget();
		canCloseAfterSweep = false;
		cleaningCandidates.Clear();
		choosingCleaningAction = (choosingCleaningTarget = false);
		checkedLitter = null;
		checkedLitterArea = null;
		awaitingCleaningPath = false;
		cleaningActionOrigin = default;
		firstCleaningWalkStart = default;
		cleaningActionRadius = 0f;
		triedDrawerPoints = 0;
		cleaningPhase = CleaningPhase.Waiting;
		cleaningTimer = waitDuration ?? CleaningDuration(CleaningConfig.interval);
		cleaningApproachRetries = 0;
	}

	private void UpdateCleaning(float dt)
	{
		EClassroomState curState = MonoSingletonT<ClassroomManager>.Instance.curState;
		if ((curState != EClassroomState.Prepare && curState != EClassroomState.Classing) || !npcActionStart || agent == null || !CanReturnToSeat())
		{
			if (HumanReleaseActive)
			{
				ClearReleaseDelay();
			}
			if (this.cleaningPhase != CleaningPhase.Waiting || HeldBroom != null)
			{
				EndCleaningAction(dropBroom: true);
			}
			ApplyAnimationState();
			return;
		}
		if (DebugPerformanceComparison.PauseCleaning)
		{
			CleaningPhase cleaningPhase = this.cleaningPhase;
			if ((cleaningPhase == CleaningPhase.Fetching || cleaningPhase == CleaningPhase.Walking) && agent.enabled && agent.isOnNavMesh && agent.isOnOffMeshLink)
			{
				MoveAcrossLink(dt);
			}
			else if (this.cleaningPhase != CleaningPhase.Waiting)
			{
				EndCleaningAction();
				ApplyAnimationState();
			}
			return;
		}
		float num = ((this.cleaningPhase == CleaningPhase.Idling && CleaningBeatAnimation.IsPrankMusicPlaying) ? 5f : 1f);
		cleaningTimer -= dt * num;
		switch (this.cleaningPhase)
		{
		case CleaningPhase.Waiting:
		case CleaningPhase.Idling:
			if (cleaningTimer > 0f)
			{
				if (!animationInitialized || lastMovingState)
				{
					ApplyAnimationState();
				}
				return;
			}
			break;
		case CleaningPhase.Fetching:
		case CleaningPhase.Walking:
			if (hasDestination && !awaitingCleaningPath && !ActivityWalkCheckDue(dt))
			{
				return;
			}
			break;
		case CleaningPhase.InspectingDrawer:
			if (drawerFacingSettled && cleaningTimer > 0f && !ActivityCheckDue())
			{
				return;
			}
			break;
		case CleaningPhase.WaitingToReturnBroom:
			if (cleaningTimer > 0f && !ActivityCheckDue())
			{
				return;
			}
			break;
		case CleaningPhase.Sweeping:
			if (npcHand?.currentHoldUnit != null && Time.timeAsDouble < nextCleaningCycle && Time.timeAsDouble < sweepEndsAt)
			{
				return;
			}
			break;
		}
		switch (this.cleaningPhase)
		{
		case CleaningPhase.Waiting:
			if (cleaningTimer <= 0f)
			{
				if (HumanReleaseActive)
				{
					ClearReleaseDelay();
				}
				if (!TryRestoreNavigationAgent() || !PickCleaningAction())
				{
					EndCleaningAction();
					cleaningTimer = Mathf.Max(0.5f, cleaningTimer);
				}
			}
			break;
		case CleaningPhase.Fetching:
		case CleaningPhase.Walking:
			UpdateCleaningWalk(dt);
			break;
		case CleaningPhase.InspectingDrawer:
			UpdateDrawerInspection(dt);
			break;
		case CleaningPhase.Sweeping:
		{
			Unit heldBroom = HeldBroom;
			if (!BroomComponent.CanSweep(base.owner, heldBroom))
			{
				EndCleaningAction();
				break;
			}
			double timeAsDouble = Time.timeAsDouble;
			if (timeAsDouble >= nextCleaningCycle)
			{
				heldBroom.GetComponent<BroomComponent>().OnItemUseSuccess(base.owner, EStudentItemUseType.Type1);
				nextCleaningCycle = timeAsDouble + (double)cleaningCycle;
			}
			if (timeAsDouble >= sweepEndsAt)
			{
				EndCleaningAction();
				canCloseAfterSweep = true;
			}
			break;
		}
		case CleaningPhase.WaitingToReturnBroom:
		{
			BroomStorageComponent broomStorageComponent = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(cleaningTarget)?.GetComponent<BroomStorageComponent>();
			if (HeldBroom == null || broomStorageComponent == null || !broomStorageComponent.TryGetFreeSlot(out var _))
			{
				RetryBroomReturn();
			}
			else if (!IsInBroomReturnRange(base.owner.Position, broomStorageComponent.owner.Position))
			{
				if (!agent.enabled || !agent.isOnNavMesh || !TryApproachBroomStorage(broomStorageComponent.owner.Position))
				{
					RetryBroomReturn();
				}
			}
			else if (cleaningTimer <= 0f)
			{
				if (broomStorageComponent.TryStore(base.owner))
				{
					EndCleaningAction();
				}
				else
				{
					RetryBroomReturn();
				}
			}
			break;
		}
		case CleaningPhase.Idling:
			if (cleaningTimer <= 0f)
			{
				EndCleaningAction();
			}
			break;
		}
		ApplyAnimationState();
	}

	private bool PickCleaningAction()
	{
		StudentNPCBehaviorPool.CleaningSettings cleaningConfig = CleaningConfig;
		cleaningActionOrigin = base.owner.Position;
		cleaningActionRadius = Mathf.Max(0f, cleaningConfig.actionRadius);
		choosingCleaningAction = true;
		cleaningWeights[0] = Mathf.Max(0f, cleaningConfig.litterWeight);
		cleaningWeights[1] = Mathf.Max(0f, cleaningConfig.sweepWeight);
		cleaningWeights[2] = Mathf.Max(0f, cleaningConfig.idleWeight);
		cleaningWeights[3] = Mathf.Max(0f, cleaningConfig.returnWeight);
		cleaningWeights[4] = (canCloseAfterSweep ? Mathf.Max(0f, cleaningConfig.drawerWeight) : 0f);
		cleaningWeights[5] = Mathf.Max(0f, cleaningConfig.inspectDrawerWeight);
		return TryRemainingCleaningActions();
	}

	private bool TryRemainingCleaningActions()
	{
		for (int i = 0; i < cleaningWeights.Length; i++)
		{
			float num = 0f;
			float[] array = cleaningWeights;
			foreach (float num2 in array)
			{
				num += num2;
			}
			if (num <= 0f)
			{
				break;
			}
			float num3 = UnityEngine.Random.value * num;
			for (int k = 0; k < cleaningWeights.Length; k++)
			{
				if (cleaningWeights[k] <= 0f)
				{
					continue;
				}
				num3 -= cleaningWeights[k];
				if (!(num3 > 0f))
				{
					cleaningWeights[k] = 0f;
					cleaningAction = (CleaningAction)k;
					choosingCleaningTarget = false;
					if (!TryStartCleaningAction())
					{
						break;
					}
					choosingCleaningAction = awaitingCleaningPath;
					canCloseAfterSweep = false;
					return true;
				}
			}
		}
		return false;
	}

	private bool TryStartCleaningAction()
	{
		Unit heldBroom = HeldBroom;
		switch (cleaningAction)
		{
		case CleaningAction.Idle:
			return TryChooseCleaningPoint();
		case CleaningAction.ReturnBroom:
			if (heldBroom != null)
			{
				return TryChooseCleaningTarget();
			}
			return false;
		case CleaningAction.CloseDrawer:
		case CleaningAction.InspectDrawer:
			return TryChooseCleaningTarget();
		default:
			if (heldBroom == null && base.owner.GetComponent<StudentItemUseComponent>()?.currentHoldUnit != null)
			{
				return false;
			}
			if (!((cleaningAction == CleaningAction.SweepLitter) ? TryChooseCleaningTarget() : TryChooseCleaningPoint()))
			{
				return false;
			}
			if (heldBroom != null || TryChooseCleaningTarget(fetchBroom: true))
			{
				return true;
			}
			ReleaseCleaningTarget();
			return false;
		}
	}

	private bool IsGroundLitter(Unit item, bool requireFresh = false)
	{
		using (LitterFloorMarker.Auto())
		{
			return item.GetComponent<ToiletFoodComponent>()?.IsOnCleaningFloor(cleaningRoom, MonoSingletonT<ClassroomManager>.Instance.CurrentCleaningArea, agent, requireFresh) ?? false;
		}
	}

	private bool CanSelectCleaningPosition(Vector3 position)
	{
		if (!pendingFirstCleaningWalk)
		{
			return IsInCleaningInteractionRange(position, cleaningActionOrigin, 0f, cleaningActionRadius);
		}
		return true;
	}

	private static bool IsValidCleaningTarget(Unit item)
	{
		if (item != null && item.isActived && !item.IsDead)
		{
			return item.transform != null;
		}
		return false;
	}

	private bool CanSelectCleaningTarget(Unit item, bool fetchBroom)
	{
		if (IsValidCleaningTarget(item))
		{
			if (!fetchBroom)
			{
				return CanSelectCleaningPosition(item.Position);
			}
			return true;
		}
		return false;
	}

	private static bool IsFreeBroom(Unit item)
	{
		if (item.UnitSubType != EUnitSubType.Broom)
		{
			return false;
		}
		UnitDataNet netData = item.GetData<RoleData>().NetData;
		MountingPointDataNet mountingPointNet = netData.MountingPointNet;
		if (netData.IsInteraction)
		{
			if (mountingPointNet.MountingUID != 0L)
			{
				if (mountingPointNet.MountingPoint == EUnitPartType.Part1)
				{
					Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(mountingPointNet.MountingUID);
					if (unitByUID == null)
					{
						return false;
					}
					return unitByUID.UnitSubType == EUnitSubType.BroomStorage;
				}
				return false;
			}
			return true;
		}
		return false;
	}

	private bool TryGetCleaningTargetPosition(Unit item, bool fetchBroom, out Vector3 position, out DrawerComponent drawer, bool walking = false)
	{
		position = default;
		drawer = null;
		if (!IsValidCleaningTarget(item))
		{
			return false;
		}
		bool flag = !fetchBroom && cleaningAction == CleaningAction.SweepLitter;
		if (flag && plannedSweepPoint.HasValue && !IsInCleaningInteractionRange(item.Position, plannedSweepPoint.Value, 0f, 0.15f))
		{
			return false;
		}
		Vector3 position2;
		if ((walking & flag) && checkedLitter != null && checkedLitter.owner == item && checkedLitterArea == MonoSingletonT<ClassroomManager>.Instance.CurrentCleaningArea)
		{
			position2 = item.Position - checkedLitterPosition;
			if (position2.sqrMagnitude < 0.0001f)
			{
				return checkedLitter.IsLooseLeftovers;
			}
		}
		bool num;
		if (!flag)
		{
			num = cleaningRoom.Contains(item.Position);
		}
		else
		{
			PlaygroundNavigationArea currentCleaningArea = MonoSingletonT<ClassroomManager>.Instance.CurrentCleaningArea;
			if (currentCleaningArea == null)
			{
				goto IL_00e7;
			}
			num = currentCleaningArea.Contains(item.Position);
		}
		if (num)
		{
			if (!fetchBroom && IsCleaningDrawerAction)
			{
				drawer = item.GetComponent<DrawerComponent>();
				if (drawer == null || !drawer.IsCleaningClassroomDesk || (cleaningAction == CleaningAction.CloseDrawer && !drawer.openState) || !drawer.CleaningInteractionArea.IsValid)
				{
					return false;
				}
				return true;
			}
			position = item.Position;
			if (!flag)
			{
				position.y = cleaningRoom.transform.position.y;
			}
			if (fetchBroom)
			{
				return IsFreeBroom(item);
			}
			if (cleaningAction == CleaningAction.ReturnBroom)
			{
				return item.GetComponent<BroomStorageComponent>()?.TryGetFreeSlot(out position2) ?? false;
			}
			checkedLitter = item.GetComponent<ToiletFoodComponent>();
			checkedLitterPosition = position;
			checkedLitterArea = MonoSingletonT<ClassroomManager>.Instance.CurrentCleaningArea;
			return IsGroundLitter(item);
		}
		goto IL_00e7;
		IL_00e7:
		return false;
	}

	private IReadOnlyList<Unit> GetCleaningCandidates(bool fetchBroom)
	{
		if (fetchBroom)
		{
			return MonoSingletonT<UnitManager>.Instance.GetCleaningTargets(cleaningRoom.floorIndex, EUnitSubType.Broom);
		}
		if (IsCleaningDrawerAction)
		{
			return MonoSingletonT<UnitManager>.Instance.GetCleaningTargets(cleaningRoom.floorIndex, EUnitSubType.Drawer);
		}
		if (cleaningAction == CleaningAction.ReturnBroom)
		{
			return MonoSingletonT<UnitManager>.Instance.GetCleaningTargets(cleaningRoom.floorIndex, EUnitSubType.BroomStorage);
		}
		return ToiletFoodComponent.GetGroundLeftovers(cleaningRoom.floorIndex);
	}

	private bool TryChooseCleaningTarget(bool fetchBroom = false)
	{
		IReadOnlyList<Unit> readOnlyList = GetCleaningCandidates(fetchBroom);
		if (readOnlyList.Count == 0)
		{
			return false;
		}
		if (!fetchBroom && cleaningAction == CleaningAction.SweepLitter && MonoSingletonT<StudentNPCManager>.Instance.KnowsNoFreeLitter(cleaningRoom, MonoSingletonT<ClassroomManager>.Instance.CurrentCleaningArea, agent))
		{
			return false;
		}
		cleaningCandidates.Clear();
		triedOtherCleaningCandidates = false;
		Unit unit = readOnlyList[UnityEngine.Random.Range(0, readOnlyList.Count)];
		firstCleaningCandidate = unit.UID;
		if (!TrySelectCleaningTarget(unit, fetchBroom))
		{
			return TryRemainingCleaningTargets(fetchBroom);
		}
		return true;
	}

	private bool TryRemainingCleaningTargets(bool fetchBroom)
	{
		if (!triedOtherCleaningCandidates)
		{
			triedOtherCleaningCandidates = true;
			IReadOnlyList<Unit> readOnlyList = GetCleaningCandidates(fetchBroom);
			StudentNPCManager instance = MonoSingletonT<StudentNPCManager>.Instance;
			if (!fetchBroom && cleaningAction == CleaningAction.SweepLitter && instance.HasCleaningReservation(firstCleaningCandidate))
			{
				int i;
				for (i = 0; i < readOnlyList.Count && instance.HasCleaningReservation(readOnlyList[i].UID); i++)
				{
				}
				if (i == readOnlyList.Count)
				{
					instance.RememberNoFreeLitter(cleaningRoom, MonoSingletonT<ClassroomManager>.Instance.CurrentCleaningArea, agent, allReserved: true);
					return false;
				}
			}
			for (int j = 0; j < readOnlyList.Count; j++)
			{
				Unit unit = readOnlyList[j];
				if (unit.UID != firstCleaningCandidate && CanSelectCleaningTarget(unit, fetchBroom))
				{
					cleaningCandidates.Add(unit.UID);
				}
			}
		}
		while (cleaningCandidates.Count > 0)
		{
			int num = cleaningCandidates.Count - 1;
			int index = UnityEngine.Random.Range(0, num + 1);
			ulong uID = cleaningCandidates[index];
			cleaningCandidates[index] = cleaningCandidates[num];
			cleaningCandidates.RemoveAt(num);
			if (TrySelectCleaningTarget(MonoSingletonT<UnitManager>.Instance.GetUnitByUID(uID), fetchBroom))
			{
				return true;
			}
		}
		return false;
	}

	private bool TrySelectCleaningTarget(Unit target, bool fetchBroom)
	{
		using (CleaningChoiceMarker.Auto())
		{
			StudentNPCManager instance = MonoSingletonT<StudentNPCManager>.Instance;
			if (!CanSelectCleaningTarget(target, fetchBroom) || !instance.TryReserveCleaningTarget(target.UID, this))
			{
				return false;
			}
			if (!TryStartCleaningTarget(target, fetchBroom, out var drawer))
			{
				instance.ReleaseCleaningTarget(target.UID, this);
				return false;
			}
			choosingCleaningTarget = awaitingCleaningPath;
			if (fetchBroom)
			{
				ReleaseCleaningReservation(ref broomToFetch);
				broomToFetch = target.UID;
				cleaningPhase = CleaningPhase.Fetching;
			}
			else
			{
				ReleaseCleaningReservation(ref cleaningTarget);
				cleaningTarget = target.UID;
				if (IsCleaningDrawerAction)
				{
					cleaningDrawerVersion = drawer.StateVersion;
				}
			}
			return true;
		}
	}

	private bool TryStartCleaningTarget(Unit target, bool fetchBroom, out DrawerComponent drawer)
	{
		if (!TryGetCleaningTargetPosition(target, fetchBroom, out var position, out drawer))
		{
			return false;
		}
		if (fetchBroom)
		{
			if (TrySampleCleaningDestination(position, 1f, out var hit))
			{
				return TryStartCleaningPath(hit.position, fetchBroom: true);
			}
			return false;
		}
		if (cleaningAction == CleaningAction.ReturnBroom)
		{
			if (!TryBeginBroomReturn(target))
			{
				return TryApproachBroomStorage(position);
			}
			return true;
		}
		if (IsCleaningDrawerAction)
		{
			return TryApproachCleaningDrawer(drawer.CleaningInteractionArea);
		}
		if (HeldBroom == null)
		{
			plannedSweepPoint = position;
			return true;
		}
		return TryApproachLitter(target);
	}

	private bool TryChooseCleaningPoint()
	{
		randomPointAttempts = 12;
		return TryNextCleaningPoint();
	}

	private bool TryNextCleaningPoint()
	{
		PlaygroundNavigationArea currentCleaningArea = MonoSingletonT<ClassroomManager>.Instance.CurrentCleaningArea;
		while (currentCleaningArea != null && randomPointAttempts-- > 0)
		{
			if ((pendingFirstCleaningWalk ? currentCleaningArea.TrySampleDestination(agent, out var destination) : currentCleaningArea.TrySampleNearbyDestination(agent, cleaningActionOrigin, cleaningActionRadius, out destination)) && HasCleaningSweepFloor(destination))
			{
				if (cleaningAction == CleaningAction.SweepAnywhere && HeldBroom == null)
				{
					plannedSweepPoint = destination;
					return true;
				}
				if (TryStartCleaningPath(destination))
				{
					return true;
				}
			}
		}
		return false;
	}

	private bool HasCleaningSweepFloor(Vector3 point)
	{
		RaycastHit hit;
		return BroomComponent.TryGetSweepFloor(point, cleaningRoom.Contains(point) ? cleaningRoom.transform.position.y : point.y, out hit);
	}

	private static bool IsInCleaningInteractionRange(Vector3 position, Vector3 targetPosition, float minDistance, float maxDistance)
	{
		float num = position.x - targetPosition.x;
		float num2 = position.z - targetPosition.z;
		float num3 = num * num + num2 * num2;
		if (num3 >= minDistance * minDistance)
		{
			return num3 <= maxDistance * maxDistance;
		}
		return false;
	}

	private static bool IsInBroomReturnRange(Vector3 position, Vector3 storagePosition)
	{
		return IsInCleaningInteractionRange(position, storagePosition, 0.1f, 0.5f);
	}

	private bool IsInCleaningDrawerRange(Vector3 position, CleaningDrawerArea area)
	{
		if (area.Clearance(position) >= cleaningBodyRadius + CleaningConfig.drawerBodyMargin)
		{
			return IsInCleaningInteractionRange(position, area.ClosestFrontPoint(position), 0f, CleaningConfig.drawerInteractionDistance);
		}
		return false;
	}

	private bool TryApproachCleaningDrawer(CleaningDrawerArea area)
	{
		drawerApproachStart = base.owner.Position;
		if (IsInCleaningDrawerRange(drawerApproachStart, area))
		{
			cleaningDestination = drawerApproachStart;
			cleaningPhase = CleaningPhase.Walking;
			return true;
		}
		plannedDrawerArea = area;
		nextDrawerSide = (triedDrawerPoints = 0);
		return TryNextDrawerSide();
	}

	private bool TryNextDrawerSide()
	{
		CleaningDrawerArea area = plannedDrawerArea;
		float drawerInteractionDistance = CleaningConfig.drawerInteractionDistance;
		float num = cleaningBodyRadius + CleaningConfig.drawerBodyMargin;
		if (num > drawerInteractionDistance)
		{
			return false;
		}
		float num2 = (num + drawerInteractionDistance) * 0.5f;
		Vector3 vector5 = area.ClosestFrontPoint(drawerApproachStart);
		while (nextDrawerSide < 6)
		{
			Vector3 position = nextDrawerSide++ switch
			{
				0 => vector5 + Vector3.ProjectOnPlane(drawerApproachStart - vector5, Vector3.up).normalized * num2, 
				1 => vector5 + area.Forward * num2, 
				2 => area.LeftEnd - area.Right * num2, 
				3 => area.RightEnd + area.Right * num2, 
				4 => area.LeftEnd + area.Forward * num2, 
				_ => area.RightEnd + area.Forward * num2, 
			};
			position.y = cleaningRoom.transform.position.y;
			if (!TrySampleCleaningDestination(position, drawerInteractionDistance, out var hit) || !IsInCleaningDrawerRange(hit.position, area))
			{
				continue;
			}
			if (drawerPoints == null)
			{
				drawerPoints = new Vector3[6];
			}
			bool flag = false;
			for (int i = 0; i < triedDrawerPoints; i++)
			{
				if ((drawerPoints[i] - hit.position).sqrMagnitude < 1E-06f)
				{
					flag = true;
					break;
				}
			}
			if (!flag)
			{
				drawerPoints[triedDrawerPoints++] = hit.position;
				if (TryStartCleaningPath(hit.position))
				{
					return true;
				}
			}
		}
		return false;
	}

	private bool TryBeginBroomReturn(Unit target, bool arrivedFromWalk = false)
	{
		if (!IsInBroomReturnRange(base.owner.Position, target.Position) || !target.GetComponent<BroomStorageComponent>().CanStore(base.owner, HeldBroom))
		{
			return false;
		}
		if (arrivedFromWalk)
		{
			CompleteFirstCleaningWalk();
		}
		StopAgent();
		walkingSpeed = 0f;
		cleaningPhase = CleaningPhase.WaitingToReturnBroom;
		cleaningTimer = CleaningDuration(CleaningConfig.returnDelay);
		return true;
	}

	private bool TryApproachBroomStorage(Vector3 storagePosition)
	{
		nextStorageSide = 0;
		return TryApproachCleaningTarget(storagePosition, 0.1f, 0.5f);
	}

	private bool TryApproachCleaningTarget(Vector3 targetPosition, float minDistance, float maxDistance)
	{
		Vector3 vector5 = Vector3.ProjectOnPlane(base.owner.Position - targetPosition, Vector3.up).normalized;
		if (vector5 == Vector3.zero)
		{
			vector5 = Vector3.forward;
		}
		float num = (minDistance + maxDistance) * 0.5f;
		while (nextStorageSide < 8)
		{
			Vector3 vector6 = Quaternion.AngleAxis((float)nextStorageSide++ * 45f, Vector3.up) * vector5 * num;
			if (TrySampleCleaningDestination(targetPosition + vector6, maxDistance, out var hit) && IsInCleaningInteractionRange(hit.position, targetPosition, minDistance, maxDistance) && TryStartCleaningPath(hit.position))
			{
				return true;
			}
		}
		return false;
	}

	private bool TrySampleCleaningDestination(Vector3 position, float radius, out NavMeshHit hit)
	{
		PlaygroundNavigationArea currentCleaningArea = MonoSingletonT<ClassroomManager>.Instance.CurrentCleaningArea;
		hit = default;
		if (currentCleaningArea == null)
		{
			return false;
		}
		NavMeshQueryFilter filter = new NavMeshQueryFilter
		{
			agentTypeID = agent.agentTypeID,
			areaMask = (agent.areaMask & currentCleaningArea.AreaMask)
		};
		return currentCleaningArea.TrySampleDestination(position, radius, filter, out hit);
	}

	private bool TryStartCleaningPath(Vector3 point, bool fetchBroom = false)
	{
		if (!fetchBroom && !CanSelectCleaningPosition(point))
		{
			return false;
		}
		agent.isStopped = true;
		using (CleaningPathMarker.Auto())
		{
			if (!agent.SetDestination(point))
			{
				return false;
			}
			awaitingCleaningPath = true;
			StartCleaningWalk(point);
			return true;
		}
	}

	private void CompleteFirstCleaningWalk()
	{
		if (pendingFirstCleaningWalk && hasDestination && (walkedToCleaningBroom || !IsInCleaningInteractionRange(base.owner.Position, firstCleaningWalkStart, 0f, 0.01f)))
		{
			pendingFirstCleaningWalk = false;
			cleaningActionOrigin = base.owner.Position;
		}
	}

	private void StartCleaningWalk(Vector3 point)
	{
		cleaningDestination = point;
		agent.stoppingDistance = ((cleaningAction == CleaningAction.ReturnBroom || IsCleaningDrawerAction) ? 0f : 0.05f);
		hasDestination = true;
		cleaningPhase = CleaningPhase.Walking;
		ResetNavigationProgress();
	}

	private bool TryApproachLitter(Unit litter)
	{
		Vector3 vector5 = Vector3.ProjectOnPlane(HeldBroom.Position - base.owner.Position, Vector3.up);
		Vector3 vector6 = (plannedSweepPoint.HasValue ? cleaningActionOrigin : base.owner.Position);
		Vector3 normalized = Vector3.ProjectOnPlane(litter.Position - vector6, Vector3.up).normalized;
		Vector3 position = litter.Position - ((normalized == Vector3.zero) ? vector5 : (normalized * vector5.magnitude));
		if (TrySampleCleaningDestination(position, 0.45f, out var hit))
		{
			return TryStartCleaningPath(hit.position);
		}
		return false;
	}

	private void PickUpCleaningBroom(Unit broom, Unit litter)
	{
		StopAgent();
		walkingSpeed = 0f;
		if (IsInCleaningInteractionRange(base.owner.Position, broom.Position, 0f, 1.3f))
		{
			broom.GetComponent<StudentItemComponent>()?.Interect(eCmdType.Interect1, eClickType.Down, 0f, base.owner);
		}
		if (HeldBroom != broom)
		{
			RetryCleaningPath(fetching: true, broom);
			return;
		}
		walkedToCleaningBroom = pendingFirstCleaningWalk && !IsInCleaningInteractionRange(base.owner.Position, firstCleaningWalkStart, 0f, 0.01f);
		ReleaseCleaningReservation(ref broomToFetch);
		if (!TryReturnToSweepPoint(litter))
		{
			EndCleaningAction();
		}
	}

	private bool TryReturnToSweepPoint(Unit litter)
	{
		if (!plannedSweepPoint.HasValue)
		{
			return false;
		}
		if (cleaningAction == CleaningAction.SweepLitter)
		{
			if (TryGetCleaningTargetPosition(litter, fetchBroom: false, out var _, out var _))
			{
				return TryApproachLitter(litter);
			}
			return false;
		}
		Vector3 value = plannedSweepPoint.Value;
		PlaygroundNavigationArea currentCleaningArea = MonoSingletonT<ClassroomManager>.Instance.CurrentCleaningArea;
		if (currentCleaningArea != null && currentCleaningArea.Contains(value) && HasCleaningSweepFloor(value))
		{
			return TryStartCleaningPath(value);
		}
		return false;
	}

	private void UpdateCleaningWalk(float dt)
	{
		if (awaitingCleaningPath && agent.isActiveAndEnabled && agent.isOnNavMesh && agent.pathPending)
		{
			if (Time.time - lastNavigationProgressTime >= 60f)
			{
				EndCleaningAction();
			}
			return;
		}
		bool flag = cleaningPhase == CleaningPhase.Fetching;
		Unit unit = ((cleaningTarget == 0L) ? null : MonoSingletonT<UnitManager>.Instance.GetUnitByUID(cleaningTarget));
		if (flag && cleaningAction == CleaningAction.SweepLitter && !TryGetCleaningTargetPosition(unit, fetchBroom: false, out var position, out var _, walking: true))
		{
			EndCleaningAction();
			return;
		}
		Unit unit2 = (flag ? MonoSingletonT<UnitManager>.Instance.GetUnitByUID(broomToFetch) : unit);
		DrawerComponent drawer2 = null;
		if (((flag || cleaningTarget != 0L) && (!TryGetCleaningTargetPosition(unit2, flag, out position, out drawer2, walking: true) || (drawer2 != null && drawer2.StateVersion != cleaningDrawerVersion))) || (!flag && !IsCleaningDrawerAction && cleaningAction != CleaningAction.Idle && HeldBroom == null) || !agent.enabled || !agent.isOnNavMesh)
		{
			if (flag && agent.enabled && agent.isOnNavMesh)
			{
				RetryCleaningPath(fetching: true, unit2);
			}
			else if (cleaningAction == CleaningAction.ReturnBroom)
			{
				RetryBroomReturn();
			}
			else
			{
				EndCleaningAction();
			}
			return;
		}
		if (awaitingCleaningPath)
		{
			awaitingCleaningPath = false;
			if (agent.pathStatus != NavMeshPathStatus.PathComplete || (!agent.hasPath && (agent.nextPosition - cleaningDestination).sqrMagnitude > 0.0225f))
			{
				if (!IsCleaningDrawerAction || !TryNextDrawerSide())
				{
					RetryCleaningPath(flag, unit2);
				}
				return;
			}
			if (pendingFirstCleaningWalk)
			{
				firstCleaningWalkStart = base.owner.Position;
			}
			agent.isStopped = false;
			choosingCleaningAction = (choosingCleaningTarget = false);
			ResetNavigationProgress();
		}
		if (agent.isOnOffMeshLink)
		{
			MoveAcrossLink(dt);
			lastNavigationProgressTime = Time.time;
			return;
		}
		ClearLinkMovement();
		walkingSpeed = Vector3.ProjectOnPlane(agent.velocity, Vector3.up).magnitude;
		if ((base.owner.Position - lastNavigationProgressPosition).sqrMagnitude > 0.0025f)
		{
			lastNavigationProgressPosition = base.owner.Position;
			lastNavigationProgressTime = Time.time;
		}
		bool flag2 = cleaningAction == CleaningAction.ReturnBroom;
		if (flag2 && TryBeginBroomReturn(unit2, arrivedFromWalk: true))
		{
			return;
		}
		bool flag3 = ((drawer2 != null) ? IsInCleaningDrawerRange(base.owner.Position, drawer2.CleaningInteractionArea) : (!agent.pathPending && (agent.nextPosition - cleaningDestination).sqrMagnitude <= 0.0225f));
		if (drawer2 != null && !flag3 && !hasDestination)
		{
			if (!TryApproachCleaningDrawer(drawer2.CleaningInteractionArea))
			{
				EndCleaningAction();
			}
			return;
		}
		if (flag2 || !flag3)
		{
			if (Time.time - lastNavigationProgressTime > 2f || (!agent.pathPending && (!agent.hasPath || agent.pathStatus != NavMeshPathStatus.PathComplete)))
			{
				if (flag)
				{
					RetryCleaningPath(fetching: true, unit2);
				}
				else if (flag2)
				{
					RetryBroomReturn();
				}
				else
				{
					EndCleaningAction();
				}
			}
			return;
		}
		if (flag)
		{
			PickUpCleaningBroom(unit2, unit);
			return;
		}
		CompleteFirstCleaningWalk();
		StopAgent();
		walkingSpeed = 0f;
		if (drawer2 == null || FaceCleaningDrawer(unit2, dt))
		{
			switch (cleaningAction)
			{
			case CleaningAction.CloseDrawer:
				drawer2.CloseDrawer(isLocalPlayer: false);
				EndCleaningAction();
				break;
			case CleaningAction.InspectDrawer:
				drawer2.OpenDrawer(isLocalPlayer: false);
				cleaningDestination = base.owner.Position;
				cleaningDrawerVersion = drawer2.StateVersion;
				cleaningTimer = CleaningDuration(CleaningConfig.inspectDrawerDuration);
				drawerFacingSettled = false;
				cleaningPhase = CleaningPhase.InspectingDrawer;
				break;
			case CleaningAction.Idle:
				cleaningPhase = CleaningPhase.Idling;
				cleaningTimer = CleaningDuration(CleaningConfig.idleDuration);
				break;
			default:
				StartCleaningSweep(unit2);
				break;
			}
		}
	}

	private bool FaceCleaningDrawer(Unit target, float dt, float tolerance = 10f)
	{
		Vector3 forward = Vector3.ProjectOnPlane(target.Position - base.owner.Position, Vector3.up);
		if (forward.sqrMagnitude < 0.0001f)
		{
			return true;
		}
		Quaternion target2 = Quaternion.LookRotation(forward);
		TurnBodyTowards(target2, navigationTurnSpeed, dt);
		return Mathf.Abs(Mathf.DeltaAngle(base.owner.Rotation.y, target2.eulerAngles.y)) <= tolerance;
	}

	private void UpdateDrawerInspection(float dt)
	{
		Unit unitByUID = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(cleaningTarget);
		if (!TryGetCleaningTargetPosition(unitByUID, fetchBroom: false, out var _, out var drawer) || !drawer.openState || drawer.StateVersion != cleaningDrawerVersion || Vector3.ProjectOnPlane(base.owner.Position - cleaningDestination, Vector3.up).sqrMagnitude > 1.6899998f)
		{
			EndCleaningAction();
			return;
		}
		Vector3 vector5 = unitByUID.Position - base.owner.Position;
		Quaternion rotation = base.owner.transform.rotation;
		if (!drawerFacingSettled || vector5 != drawerFacingOffset || rotation != drawerFacingRotation)
		{
			drawerFacingSettled = FaceCleaningDrawer(unitByUID, dt, 0.1f);
			drawerFacingOffset = vector5;
			drawerFacingRotation = base.owner.transform.rotation;
		}
		if (cleaningTimer <= 0f)
		{
			cleaningAction = CleaningAction.CloseDrawer;
			if (!agent.enabled || !agent.isOnNavMesh || !TryApproachCleaningDrawer(drawer.CleaningInteractionArea))
			{
				EndCleaningAction();
			}
		}
	}

	private void RetryCleaningPath(bool fetching, Unit target)
	{
		awaitingCleaningPath = false;
		if (cleaningAction == CleaningAction.ReturnBroom && target != null)
		{
			Vector3 position = target.Position;
			position.y = cleaningRoom.transform.position.y;
			if (TryApproachCleaningTarget(position, 0.1f, 0.5f))
			{
				return;
			}
		}
		if (!fetching && !plannedSweepPoint.HasValue && target == null && (cleaningAction == CleaningAction.Idle || cleaningAction == CleaningAction.SweepAnywhere) && TryNextCleaningPoint())
		{
			return;
		}
		StopAgent();
		if ((fetching || (target != null && choosingCleaningTarget)) && TryRemainingCleaningTargets(fetching))
		{
			return;
		}
		if (cleaningAction == CleaningAction.ReturnBroom && !choosingCleaningTarget)
		{
			RetryBroomReturn();
			return;
		}
		ReleaseCleaningTarget();
		if (!choosingCleaningAction || !TryRemainingCleaningActions())
		{
			EndCleaningAction();
		}
	}

	private void RetryBroomReturn()
	{
		awaitingCleaningPath = false;
		if (HeldBroom == null || !agent.enabled || !agent.isOnNavMesh || !TryChooseCleaningTarget())
		{
			EndCleaningAction();
		}
	}

	private void StartCleaningSweep(Unit litter)
	{
		Unit heldBroom = HeldBroom;
		Item orDefault = Tables.TbItem.GetOrDefault(heldBroom.ID);
		if (!BroomComponent.CanSweep(base.owner, heldBroom) || orDefault == null || orDefault.UseType1Duration <= 0f)
		{
			EndCleaningAction();
			return;
		}
		if (litter != null)
		{
			if (!IsGroundLitter(litter, requireFresh: true))
			{
				EndCleaningAction();
				return;
			}
			Vector3 vector5 = Vector3.ProjectOnPlane(heldBroom.Position - base.owner.Position, Vector3.up);
			Vector3 to = Vector3.ProjectOnPlane(litter.Position - base.owner.Position, Vector3.up);
			base.owner.SetRotation(base.owner.transform.eulerAngles + Vector3.up * Vector3.SignedAngle(vector5, to, Vector3.up));
			if (Vector3.ProjectOnPlane(heldBroom.Position - litter.Position, Vector3.up).sqrMagnitude > orDefault.BroomSweepRadius * orDefault.BroomSweepRadius)
			{
				if (++cleaningApproachRetries > 2 || !TryApproachLitter(litter))
				{
					EndCleaningAction();
				}
				return;
			}
		}
		cleaningPhase = CleaningPhase.Sweeping;
		cleaningCycle = orDefault.UseType1Duration;
		double timeAsDouble = Time.timeAsDouble;
		nextCleaningCycle = timeAsDouble + (double)cleaningCycle;
		sweepEndsAt = timeAsDouble + (double)Mathf.Max(cleaningCycle, CleaningDuration(CleaningConfig.sweepDuration));
		heldBroom.GetComponent<BroomComponent>().OnItemStartUse(base.owner, EStudentItemUseType.Type1);
	}

	private void RefreshActivityAvoidance()
	{
		if (!(agent == null) && base.owner.isLocal && NetRuntime.IsServer)
		{
			agent.obstacleAvoidanceType = (((UsesCleaningBehavior || UsesPlaygroundBehavior) && originalAvoidance > ObstacleAvoidanceType.LowQualityObstacleAvoidance) ? ObstacleAvoidanceType.LowQualityObstacleAvoidance : originalAvoidance);
		}
	}

	private bool ActivityCheckDue()
	{
		if (Time.time < nextActivityCheck && !IsStateDebugVisible)
		{
			return false;
		}
		nextActivityCheck = Time.time + 0.15f + (float)(base.owner.UID % 7) * 0.01f;
		return true;
	}

	private bool ActivityWalkCheckDue(float dt)
	{
		if (ActivityCheckDue())
		{
			return true;
		}
		if (agent == null || !agent.enabled || !agent.isOnNavMesh)
		{
			return true;
		}
		if (agent.isOnOffMeshLink)
		{
			MoveAcrossLink(dt);
			lastNavigationProgressTime = Time.time;
			lastNavigationProgressPosition = base.owner.Position;
		}
		return false;
	}

	public static void SetStateDebugVisible(bool visible)
	{
		IsStateDebugVisible = visible;
		if (!MonoSingletonT<UnitManager>.IsSingletonActive() || MonoSingletonT<UnitManager>.Instance.unitsDict == null)
		{
			return;
		}
		foreach (Unit npcCharacter in MonoSingletonT<UnitManager>.Instance.NpcCharacters)
		{
			npcCharacter?.GetComponent<StudentNPCComponent>()?.ApplyStateDebugVisibility();
		}
	}

	public void ShowStateDebugText(string text, float duration)
	{
		stateDebugOverrideText = text;
		stateDebugOverrideEndTime = Time.unscaledTime + Mathf.Max(0f, duration);
		lastStateDebugText = null;
		ApplyStateDebugVisibility();
		UpdateStateDebug();
	}

	public override void Init(Unit owner)
	{
		base.Init(owner);
		nearbyConveyor = null;
		teacherQueryFrame = -1;
		nearbyTeacher = null;
		playgroundArea = null;
		playgroundWaitUntil = (playgroundPathStarted = 0f);
		playgroundDestination = default;
	}

	public override void OnBindObj(ObjectModel obj)
	{
		base.OnBindObj(obj);
		npcAnimation = base.owner.GetComponent<AnimationComponent>();
		npcLocomotion = base.owner.GetComponent<LocomotionComponent>();
		npcSync = base.owner.GetComponent<SyncTransformComponet>();
		npcHand = base.owner.GetComponent<StudentItemUseComponent>();
		base.owner.GetComponent<ForceComponent>()?.SetKinematic(isKinematic: true);
		failedBedUID = 0uL;
		failedBedUntil = 0f;
		lightReactionPatience = UnityEngine.Random.value;
		headTurnSensitivity = UnityEngine.Random.Range(0.2f, 3f);
		bodyTurnSensitivity = UnityEngine.Random.Range(0.8f, 1.35f);
		headTurn = default;
		ClearReleaseDelay();
		BindStateDebug(obj);
		agent = obj.GetComponent<NavMeshAgent>();
		float num = (obj.TryGetComponent<CapsuleCollider>(out var component) ? component.radius : (agent?.radius ?? 0f));
		Vector3 lossyScale = obj.transform.lossyScale;
		cleaningBodyRadius = num * Mathf.Max(Mathf.Abs(lossyScale.x), Mathf.Abs(lossyScale.z));
		runwaySpeed = base.owner.GetComponent<PlayerRunwayComponent>();
		walkingSpeed = 0f;
		ResetNavigationProgress();
		if (agent != null)
		{
			originalAvoidance = agent.obstacleAvoidanceType;
			RefreshActivityAvoidance();
			navigationTurnSpeed = agent.angularSpeed;
			navigationTurn = (bodyTurn = default);
			RefreshMoveSpeed();
			agent.autoTraverseOffMeshLink = false;
			agent.avoidancePriority = (int)(base.owner.UID % 100);
			agent.enabled = base.owner.isLocal && !IsSitting && MonoSingletonT<NetManager>.Instance != null && MonoSingletonT<NetManager>.Instance.IsHost();
		}
		animationInitialized = false;
		CaptureDefaultHeadRotation();
		ApplyAnimationState();
		TryStartMoving();
		UpdateStateDebug();
		base.owner.RefreshBodyMesh();
		StartNPCAction();
	}

	public override void OnDisBindObj(ObjectModel obj)
	{
		checkedSeatPath = null;
		checkedChair = null;
		ClearPlaygroundEquipment();
		ClearReleaseDelay();
		ClearDormitoryNavigation();
		StopClassroomBehaviorLoop();
		StopAgent();
		ClearLinkMovement();
		if (agent != null)
		{
			agent.obstacleAvoidanceType = originalAvoidance;
			agent.angularSpeed = navigationTurnSpeed;
			agent.enabled = false;
		}
		agent = null;
		cleaningBodyRadius = 0f;
		runwaySpeed = null;
		walkingSpeed = 0f;
		stateDebug = null;
		lastStateDebugText = null;
		stateDebugOverrideText = null;
		stateDebugOverrideEndTime = 0f;
		StopNPCAction();
		npcAnimation = null;
		npcLocomotion = null;
		npcSync = null;
		npcHand = null;
		base.OnDisBindObj(obj);
	}

	public override void OnPassive()
	{
		if (MonoSingletonT<StudentNPCManager>.IsSingletonActive())
		{
			MonoSingletonT<StudentNPCManager>.Instance.OnNpcSeatStateChanged(base.owner);
		}
		checkedSeatPath = null;
		checkedChair = null;
		if (UsesCleaningBehavior)
		{
			EndCleaningAction(dropBroom: true);
		}
		else
		{
			ReleaseCleaningTarget();
		}
		cleaningRoom = null;
		pendingFirstCleaningWalk = false;
		EndFakeBell();
		ClearPlaygroundEquipment();
		previousPlaygroundEquipment = 0uL;
		playgroundArea = null;
		RefreshActivityAvoidance();
		playgroundWaitUntil = (playgroundPathStarted = 0f);
		playgroundDestination = default;
		base.OnPassive();
		nearbyConveyor = null;
		nearbyTeacher = null;
		teacherQueryFrame = -1;
		ClearReleaseDelay();
		ClearDormitoryNavigation();
		StopClassroomBehaviorLoop();
		StopAgent();
		ClearLinkMovement();
		TargetChair = null;
		seatedChairUID = 0uL;
		toiletEntering = false;
		leavingToiletUID = 0uL;
		walkingSpeed = 0f;
		IsSitting = false;
		hasDestination = false;
		ResetNavigationProgress();
		animationInitialized = false;
		lastMovingState = false;
		lastSittingState = false;
		hasHeadOverride = false;
		headResetRequested = false;
		hasDefaultHeadRotation = false;
		defaultHeadLocalEulerAngles = Vector3.zero;
		currentHeadLocalEulerAngles = Vector3.zero;
		stateDebug = null;
		lastStateDebugText = null;
		stateDebugOverrideText = null;
		stateDebugOverrideEndTime = 0f;
	}

	public override void OnUpdate(float iDt)
	{
		base.OnUpdate(iDt);
		UpdateStateDebug();
		if (!base.owner.isLocal || MonoSingletonT<NetManager>.Instance == null || !MonoSingletonT<NetManager>.Instance.IsHost())
		{
			return;
		}
		bool flag = (IsSitting && agent != null && !agent.enabled) || ((UsesCleaningBehavior || UsesPlaygroundBehavior) && !hasDestination && !runwayRunning && !crossingLink && !HumanReleaseActive && fakeBellStage == FakeBellStage.None);
		if (!flag)
		{
			RefreshMoveSpeed();
			if (!HumanReleaseActive)
			{
				UpdateNavigationTurnRate(iDt, navigationTurnSpeed);
			}
		}
		else if (!activityNavigationIdle && agent != null)
		{
			navigationTurn = default;
			agent.angularSpeed = navigationTurnSpeed;
		}
		activityNavigationIdle = flag;
		if (UpdateFakeBell(iDt))
		{
			return;
		}
		if (UsesCleaningBehavior)
		{
			UpdateCleaning(iDt);
		}
		else if (base.owner.CurState() == 106)
		{
			if (UsesPlaygroundBehavior)
			{
				UpdatePlaygroundExercise(iDt);
			}
			else
			{
				StopAgent();
			}
		}
		else if (UsesPlaygroundBehavior)
		{
			UpdatePlayground(iDt);
		}
		else if (UsesDormitoryBehavior)
		{
			UpdateDormitory(iDt);
		}
		else if (IsSitting)
		{
			UpdateClassroomBehaviorLoop(iDt);
		}
		else if (!CanReturnToSeat())
		{
			if (HumanReleaseActive)
			{
				ClearReleaseDelay();
				StopAgent();
				ApplyAnimationState();
			}
			ResetNavigationProgress();
		}
		else
		{
			if (UpdateFakeBellSitWait(iDt) || UpdateHumanRelease(iDt) || UpdateToiletExit(iDt))
			{
				return;
			}
			if (TargetChair is ToiletComponent toiletComponent)
			{
				if (!MonoSingletonT<StudentNPCManager>.Instance.CanUseReservedSeat(toiletComponent, base.owner))
				{
					MonoSingletonT<StudentNPCManager>.Instance.ReassignInvalidSeat(base.owner);
					return;
				}
				if (toiletEntering)
				{
					ToiletDoorComponent toiletDoorComponent = toiletComponent.Config?.GetDoor();
					if (toiletDoorComponent != null && !toiletDoorComponent.IsPassable)
					{
						StopAgent();
						toiletDoorComponent.SetOpenOnServer(open: true);
						ApplyAnimationState();
						return;
					}
				}
			}
			CheckSeatNavigation();
			if (TargetChair == null || !TargetChair.IsActive || TargetChair.sitPosTrans == null || !npcActionStart)
			{
				return;
			}
			ApplyAnimationState();
			if (agent == null || !agent.enabled || !agent.isOnNavMesh)
			{
				return;
			}
			if (agent.isOnOffMeshLink)
			{
				MoveAcrossLink(iDt);
				return;
			}
			ClearLinkMovement();
			walkingSpeed = Vector3.ProjectOnPlane(agent.velocity, Vector3.up).magnitude;
			if (hasDestination && !agent.pathPending && agent.pathStatus != NavMeshPathStatus.PathComplete)
			{
				ChangeSeatAfterPathFailed();
				return;
			}
			if (!hasDestination)
			{
				if (Time.time < nextSeatPathRetryTime || MonoSingletonT<StudentNPCManager>.Instance.IsWaitingForSeatChange(base.owner))
				{
					return;
				}
				nextSeatPathRetryTime = Time.time + 0.5f;
				reusedSeatPath = null;
				if (!TryFindSeatApproach(out var position, out var path))
				{
					ChangeSeatAfterPathFailed();
					return;
				}
				agent.isStopped = false;
				agent.stoppingDistance = stoppingDistance;
				hasDestination = agent.SetPath(path);
				if (!hasDestination && path == reusedSeatPath && TryFindSeatApproach(out position, out var path2))
				{
					hasDestination = agent.SetPath(path2);
				}
				if (!hasDestination)
				{
					ChangeSeatAfterPathFailed();
					return;
				}
				seatApproachPosition = position;
			}
			if (agent.pathPending || agent.pathStatus != NavMeshPathStatus.PathComplete)
			{
				return;
			}
			float num = Mathf.Max(stoppingDistance, 0.15f);
			Vector3 vector5 = Vector3.ProjectOnPlane(agent.nextPosition - seatApproachPosition, Vector3.up);
			if (!(agent.remainingDistance <= num) || !(vector5.sqrMagnitude <= num * num) || TryBeginReleaseArrival() || TryBeginFakeBellSitWait())
			{
				return;
			}
			if (TargetChair is ToiletComponent toiletComponent2 && toiletComponent2.Config != null)
			{
				if (!MonoSingletonT<StudentNPCManager>.Instance.CanUseReservedSeat(toiletComponent2, base.owner))
				{
					MonoSingletonT<StudentNPCManager>.Instance.ReassignInvalidSeat(base.owner);
					return;
				}
				ToiletDoorComponent door = toiletComponent2.Config.GetDoor();
				if (door != null && !(door.EntryPoint == null) && !(door.OutsidePoint == null))
				{
					if (!door.IsPassable)
					{
						door.SetOpenOnServer(open: true);
					}
					else if (!toiletEntering)
					{
						toiletEntering = true;
						StopAgent();
					}
					else if (Vector3.ProjectOnPlane(base.owner.Position - door.EntryPoint.position, Vector3.up).sqrMagnitude > 0.09f)
					{
						StopAgent();
					}
					else if (SitDown())
					{
						door.SetOpenOnServer(open: false);
					}
				}
			}
			else
			{
				SitDown();
			}
		}
	}

	private void PrepareToLeaveToilet()
	{
		if (leavingToiletUID != 0L || base.owner == null || base.owner.transform == null)
		{
			return;
		}
		if (TargetChair is ToiletComponent toiletComponent && (toiletEntering || IsSitting || IsInsideToilet(toiletComponent)))
		{
			leavingToiletUID = toiletComponent.owner.UID;
			return;
		}
		foreach (Unit npcToilet in MonoSingletonT<UnitManager>.Instance.NpcToilets)
		{
			ToiletComponent component = npcToilet.GetComponent<ToiletComponent>();
			if (component != null && IsInsideToilet(component))
			{
				leavingToiletUID = npcToilet.UID;
				break;
			}
		}
	}

	private bool IsInsideToilet(ToiletComponent toilet)
	{
		ToiletDoorComponent toiletDoorComponent = toilet.Config?.GetDoor();
		if (toiletDoorComponent?.OutsidePoint == null || toiletDoorComponent.EntryPoint == null || toilet.sitPosTrans == null)
		{
			return false;
		}
		Vector3 position = toiletDoorComponent.OutsidePoint.position;
		Vector3 position2 = toiletDoorComponent.EntryPoint.position;
		Vector3 rhs = Vector3.ProjectOnPlane(position2 - position, Vector3.up);
		if (rhs.sqrMagnitude < 0.0001f || Mathf.Abs(base.owner.Position.y - position2.y) > 1.5f)
		{
			return false;
		}
		rhs.Normalize();
		Vector3 rhs2 = Vector3.Cross(Vector3.up, rhs);
		Vector3 vector5 = (position + position2) * 0.5f;
		Vector3 lhs = base.owner.Position - vector5;
		Vector3 lhs2 = toilet.sitPosTrans.position - vector5;
		float num = Mathf.Max(Vector3.Dot(position2 - vector5, rhs), Vector3.Dot(lhs2, rhs)) + 0.6f;
		float num2 = Mathf.Max(0.6f, Mathf.Abs(Vector3.Dot(lhs2, rhs2)) + 0.35f);
		float num3 = Vector3.Dot(lhs, rhs);
		if (num3 > 0.02f && num3 < num)
		{
			return Mathf.Abs(Vector3.Dot(lhs, rhs2)) < num2;
		}
		return false;
	}

	private bool UpdateToiletExit(float dt)
	{
		if (leavingToiletUID == 0L)
		{
			return false;
		}
		ToiletComponent toiletComponent = MonoSingletonT<UnitManager>.Instance.GetUnitByUID(leavingToiletUID)?.GetComponent<ToiletComponent>();
		ToiletDoorComponent toiletDoorComponent = toiletComponent?.Config?.GetDoor();
		if (toiletComponent == null || !toiletComponent.IsActive || toiletDoorComponent?.OutsidePoint == null)
		{
			FinishToiletExit();
			return false;
		}
		float magnitude = Vector3.ProjectOnPlane(base.owner.Position - toiletDoorComponent.OutsidePoint.position, Vector3.up).magnitude;
		float b = ((toiletComponent.sitPosTrans != null) ? (Vector3.Distance(toiletDoorComponent.OutsidePoint.position, toiletComponent.sitPosTrans.position) + 1f) : 2f);
		if (magnitude <= Mathf.Max(stoppingDistance, 0.2f) || (!IsInsideToilet(toiletComponent) && magnitude > Mathf.Max(2f, b)))
		{
			FinishToiletExit();
			return false;
		}
		toiletDoorComponent.SetOpenOnServer(open: true);
		if (!toiletDoorComponent.IsPassable || agent == null)
		{
			StopAgent();
			ApplyAnimationState();
			return true;
		}
		if (!TryRestoreNavigationAgent())
		{
			return true;
		}
		npcActionStart = true;
		if (agent.isOnOffMeshLink)
		{
			MoveAcrossLink(dt);
			return true;
		}
		ClearLinkMovement();
		Vector3 position = base.owner.Position - lastNavigationProgressPosition;
		if (position.sqrMagnitude >= 0.0025000002f)
		{
			lastNavigationProgressPosition = base.owner.Position;
			lastNavigationProgressTime = Time.time;
		}
		else if (Time.time - lastNavigationProgressTime >= 2f)
		{
			StopAgent();
			lastNavigationProgressTime = Time.time;
		}
		if (hasDestination && !agent.pathPending && agent.pathStatus != NavMeshPathStatus.PathComplete)
		{
			StopAgent();
		}
		if (!hasDestination && Time.time >= nextSeatPathRetryTime)
		{
			nextSeatPathRetryTime = Time.time + 0.5f;
			NavMeshPath path = seatApproachPaths[0];
			if (TryCalculateSeatApproach(toiletDoorComponent.OutsidePoint.position, 0.05f, path, out position))
			{
				agent.isStopped = false;
				agent.stoppingDistance = stoppingDistance;
				hasDestination = agent.SetPath(path);
			}
		}
		walkingSpeed = Vector3.ProjectOnPlane(agent.velocity, Vector3.up).magnitude;
		ApplyAnimationState();
		return true;
	}

	private void FinishToiletExit()
	{
		leavingToiletUID = 0uL;
		if (FakeBellRoom != null)
		{
			MonoSingletonT<StudentNPCManager>.Instance.NotifyBellSeatReadiness();
		}
		toiletEntering = false;
		StopAgent();
		ResetNavigationProgress();
	}

	private bool CanReturnToSeat()
	{
		if (!base.owner.isActived || base.owner.IsDead || base.owner.IsStun || base.owner.transform == null)
		{
			return false;
		}
		int num = base.owner.CurState();
		if (num == 102 || num == 103)
		{
			return false;
		}
		MountingPointDataNet mountingPointNet = base.owner.GetData<RoleData>().NetData.MountingPointNet;
		if (mountingPointNet.HaveValue)
		{
			return mountingPointNet.MountingUID == 0;
		}
		return true;
	}

	private void ResetNavigationProgress()
	{
		nextActivityCheck = 0f;
		nextNavigationCheckTime = 0f;
		lastNavigationProgressTime = Time.time;
		lastNavigationProgressPosition = ((base.owner.transform != null) ? base.owner.Position : Vector3.zero);
	}

	private void CheckSeatNavigation()
	{
		if (Time.time < nextNavigationCheckTime || agent == null)
		{
			return;
		}
		nextNavigationCheckTime = Time.time + 0.5f;
		if (TargetChair == null || !TargetChair.IsActive || TargetChair.sitPosTrans == null)
		{
			lastNavigationProgressTime = Time.time;
			return;
		}
		npcActionStart = true;
		if (!TryRestoreNavigationAgent())
		{
			lastNavigationProgressTime = Time.time;
		}
		else if (agent.isOnOffMeshLink)
		{
			lastNavigationProgressTime = Time.time;
			lastNavigationProgressPosition = base.owner.Position;
		}
		else if (!agent.pathPending || !(Time.time - lastNavigationProgressTime < 2f))
		{
			if (!agent.hasPath)
			{
				hasDestination = false;
			}
			if ((base.owner.Position - lastNavigationProgressPosition).sqrMagnitude >= 0.0025000002f)
			{
				lastNavigationProgressPosition = base.owner.Position;
				lastNavigationProgressTime = Time.time;
			}
			else if (Time.time - lastNavigationProgressTime >= 2f)
			{
				StopAgent();
				nextSeatPathRetryTime = Time.time;
				lastNavigationProgressTime = Time.time;
				lastNavigationProgressPosition = base.owner.Position;
			}
		}
	}

	private bool TryRestoreNavigationAgent()
	{
		if (agent.enabled && agent.isOnNavMesh)
		{
			return true;
		}
		NavMeshQueryFilter filter = new NavMeshQueryFilter
		{
			agentTypeID = agent.agentTypeID,
			areaMask = agent.areaMask
		};
		if (TryGetNavigationStart(filter, out var hit))
		{
			return RestoreNavigationAt(hit.position);
		}
		return false;
	}

	private bool RestoreNavigationAt(Vector3 position)
	{
		Vector3 position2 = base.owner.Position;
		agent.enabled = false;
		ClearLinkMovement();
		base.owner.SetPosition(position);
		EnableNavigationAgent();
		if (!agent.isOnNavMesh || !agent.Warp(position))
		{
			agent.enabled = false;
			base.owner.SetPosition(position2);
			return false;
		}
		Rigidbody rigidbody = base.owner.GetComponent<ForceComponent>()?.rigidBody;
		if (rigidbody != null)
		{
			rigidbody.position = position;
		}
		base.owner.GetComponent<ForceComponent>()?.SetVelocity(Vector3.zero);
		base.owner.GetComponent<SyncTransformComponet>()?.ApplyTransformImmediately(position, base.owner.Rotation);
		base.owner.GetComponent<SyncTransformComponet>()?.ForceSendTransformSync();
		hasDestination = false;
		nextSeatPathRetryTime = Time.time;
		lastNavigationProgressTime = Time.time;
		lastNavigationProgressPosition = position;
		return true;
	}

	private bool TryGetNavigationStart(NavMeshQueryFilter filter, out NavMeshHit hit)
	{
		Vector3 position = base.owner.Position;
		if (!NavMesh.SamplePosition(position, out hit, 1.5f, filter))
		{
			return false;
		}
		Vector3 delta = hit.position - position;
		if (delta.sqrMagnitude <= 0.0001f)
		{
			return true;
		}
		Physics.SyncTransforms();
		return !HasObstacleBetween(position + Vector3.up * 0.5f, delta, delta.magnitude);
	}

	private bool HasObstacleBetween(Vector3 origin, Vector3 delta, float distance, Transform target = null)
	{
		Vector3 normalized = delta.normalized;
		int num;
		while ((num = Physics.RaycastNonAlloc(origin, normalized, sightHits, distance, -5, QueryTriggerInteraction.Ignore)) == sightHits.Length)
		{
			Array.Resize(ref sightHits, sightHits.Length * 2);
		}
		for (int i = 0; i < num; i++)
		{
			Transform transform = sightHits[i].transform;
			if (!transform.IsChildOf(base.owner.transform) && (target == null || !transform.IsChildOf(target)))
			{
				return true;
			}
		}
		return false;
	}

	private int ReadPathCorners(NavMeshPath path)
	{
		int cornersNonAlloc;
		while ((cornersNonAlloc = path.GetCornersNonAlloc(pathCorners)) == pathCorners.Length)
		{
			Array.Resize(ref pathCorners, pathCorners.Length * 2);
		}
		return cornersNonAlloc;
	}

	private void RefreshMoveSpeed()
	{
		if (agent != null)
		{
			if (studentSpeedFrame != Time.frameCount)
			{
				studentBaseSpeed = Mathf.Max(0f, SingletonT<RoomRuleDataManager>.Instance.GetCurrentFloatValue(ERoomRuleId.StudentSpeed));
				studentSpeedFrame = Time.frameCount;
			}
			float num = studentBaseSpeed * (runwaySpeed?.MoveSpeedMultiplier ?? 1f);
			if (agent.speed != num)
			{
				agent.speed = num;
			}
		}
	}

	private void EnableNavigationAgent()
	{
		if (!agent.enabled)
		{
			agent.enabled = true;
			RefreshMoveSpeed();
		}
	}

	private void MoveAcrossLink(float dt)
	{
		RestoreReleaseBodyRotation();
		if (!crossingLink)
		{
			OffMeshLinkData currentOffMeshLinkData = agent.currentOffMeshLinkData;
			if (currentOffMeshLinkData.valid)
			{
				crossingLink = true;
				linkEndPosition = currentOffMeshLinkData.endPos + Vector3.up * agent.baseOffset;
				linkUpdatePosition = agent.updatePosition;
				linkUpdateRotation = agent.updateRotation;
				agent.updatePosition = false;
				agent.updateRotation = false;
				linkSpeed = Mathf.Clamp(walkingSpeed, 0f, Mathf.Max(0f, agent.speed));
			}
			return;
		}
		Vector3 position = base.owner.Position;
		Vector3 forward = Vector3.ProjectOnPlane(linkEndPosition - position, Vector3.up);
		if (forward.sqrMagnitude > 0.0001f)
		{
			TurnBodyTowards(Quaternion.LookRotation(forward), navigationTurnSpeed, dt);
		}
		float num = Mathf.Max(0f, dt);
		float num2 = Mathf.Min(linkSpeed, agent.speed);
		float target = Mathf.Min(agent.speed, Mathf.Max(0.3f, num2));
		linkSpeed = Mathf.MoveTowards(num2, target, Mathf.Max(0.1f, agent.acceleration) * num);
		float num3 = (num2 + linkSpeed) * 0.5f;
		Vector3 vector5 = Vector3.MoveTowards(position, linkEndPosition, num3 * num);
		base.owner.SetPosition(vector5);
		ApplyAnimationState();
		if (!((vector5 - linkEndPosition).sqrMagnitude > 1E-06f))
		{
			agent.CompleteOffMeshLink();
			ClearLinkMovement();
		}
	}

	private void ClearLinkMovement()
	{
		if (crossingLink && agent != null)
		{
			agent.updatePosition = linkUpdatePosition;
			agent.updateRotation = linkUpdateRotation;
		}
		crossingLink = false;
		linkEndPosition = Vector3.zero;
		linkSpeed = 0f;
	}

	private bool TryFindSeatApproach(out Vector3 position, out NavMeshPath path)
	{
		return TryFindSeatApproach(TargetChair, out position, out path);
	}

	public bool CanReachSeat(ChairComponent chair)
	{
		if (chair == null || chair.sitPosTrans == null || agent == null || !agent.enabled || !agent.isOnNavMesh)
		{
			return false;
		}
		Vector3 position;
		NavMeshPath path;
		return TryFindSeatApproach(chair, out position, out path, firstReachable: true);
	}

	internal bool CanReachSeatForAssignment(ChairComponent chair)
	{
		checkedSeatPath = null;
		if (chair == null || chair.sitPosTrans == null || agent == null || !agent.enabled || !agent.isOnNavMesh || !TryFindSeatApproach(chair, out checkedSeatEnd, out var path, firstReachable: true))
		{
			return false;
		}
		checkedChair = chair;
		checkedSeatPath = path;
		checkedSeatFrame = Time.frameCount;
		checkedSeatStart = agent.nextPosition;
		checkedSeatMask = agent.areaMask;
		return true;
	}

	internal bool CanWalkFromSeatToToilet(Vector3 outsideDoor)
	{
		if (agent == null)
		{
			return false;
		}
		NavMeshQueryFilter filter = new NavMeshQueryFilter
		{
			agentTypeID = agent.agentTypeID,
			areaMask = agent.areaMask
		};
		if (TryGetNavigationStart(filter, out var hit) && NavMesh.SamplePosition(outsideDoor, out var hit2, 0.05f, filter) && NavMesh.CalculatePath(hit.position, hit2.position, filter, shortStepPath))
		{
			return shortStepPath.status == NavMeshPathStatus.PathComplete;
		}
		return false;
	}

	internal void QueueBusToiletVisit()
	{
		busToiletVisitPending = true;
	}

	public float GetSeatPathLength(ChairComponent chair)
	{
		if (agent == null || !agent.enabled || !agent.isOnNavMesh || !TryFindSeatApproach(chair, out var _, out var path))
		{
			return float.PositiveInfinity;
		}
		float num = 0f;
		int num2 = ReadPathCorners(path);
		for (int i = 1; i < num2; i++)
		{
			num += Vector3.Distance(pathCorners[i - 1], pathCorners[i]);
		}
		return num;
	}

	private void ChangeSeatAfterPathFailed()
	{
		StopAgent();
		MonoSingletonT<StudentNPCManager>.Instance?.RequestSeatChange(base.owner);
		nextSeatPathRetryTime = Time.time + 0.5f;
	}

	private bool TryFindSeatApproach(ChairComponent chair, out Vector3 position, out NavMeshPath path, bool firstReachable = false)
	{
		using (SeatPathMarker.Auto())
		{
			position = default;
			path = null;
			if (chair is ToiletComponent toiletComponent && toiletComponent.Config != null)
			{
				ToiletDoorComponent door = toiletComponent.Config.GetDoor();
				Transform transform = ((chair != TargetChair || !toiletEntering) ? door?.OutsidePoint : door?.EntryPoint);
				if (transform == null)
				{
					return false;
				}
				path = seatApproachPaths[0];
				return TryCalculateSeatApproach(transform.position, 0.05f, path, out position);
			}
			Transform sitPosTrans = chair.sitPosTrans;
			Vector3 right = Vector3.ProjectOnPlane(sitPosTrans.right, Vector3.up);
			if (right.sqrMagnitude < 0.0001f)
			{
				right = Vector3.ProjectOnPlane(chair.owner.transform.right, Vector3.up);
			}
			if (right.sqrMagnitude < 0.0001f)
			{
				right = Vector3.right;
			}
			right.Normalize();
			sampledChairPointCount = 0;
			if (TryFindChairApproach(sitPosTrans.position, right, firstReachable, expandHeight: false, out position, out path))
			{
				return true;
			}
			return MonoSingletonT<StudentNPCManager>.IsSingletonActive() && MonoSingletonT<StudentNPCManager>.Instance.IsBusPassengerSeat(chair) && TryFindChairApproach(sitPosTrans.position, right, firstReachable, expandHeight: true, out position, out path);
		}
	}

	private bool TryFindChairApproach(Vector3 sitPosition, Vector3 right, bool firstReachable, bool expandHeight, out Vector3 position, out NavMeshPath path)
	{
		position = default;
		path = null;
		Vector3 normalized = Vector3.Cross(right, Vector3.up).normalized;
		float num = float.PositiveInfinity;
		Vector3 vector5 = default;
		for (int i = 0; i < seatApproachPaths.Length; i++)
		{
			Vector3 candidate = sitPosition + i switch
			{
				0 => -right * 0.5f, 
				1 => right * 0.5f, 
				2 => normalized * 0.75f, 
				_ => -normalized * 0.3f, 
			};
			if (!expandHeight && num < float.PositiveInfinity)
			{
				float num2 = candidate.x - vector5.x;
				float num3 = candidate.z - vector5.z;
				float num4 = num + 0.2f + 0.01f;
				if (num2 * num2 + num3 * num3 > num4 * num4)
				{
					continue;
				}
			}
			NavMeshPath navMeshPath = seatApproachPaths[i];
			if (!TryCalculateSeatApproach(candidate, 0.2f, navMeshPath, out var position2, expandHeight, skipRepeatedPoint: true))
			{
				continue;
			}
			int num5 = ReadPathCorners(navMeshPath);
			if (num5 != 0)
			{
				if (firstReachable)
				{
					position = position2;
					path = navMeshPath;
					return true;
				}
				float num6 = 0f;
				for (int j = 1; j < num5; j++)
				{
					num6 += Vector3.Distance(pathCorners[j - 1], pathCorners[j]);
				}
				if (!(num6 >= num))
				{
					num = num6;
					vector5 = pathCorners[0];
					position = position2;
					path = navMeshPath;
				}
			}
		}
		return path != null;
	}

	private bool TryWalkShortStep(Vector3 direction, float distance, out Vector3 target)
	{
		target = default;
		NavMeshQueryFilter filter = new NavMeshQueryFilter
		{
			agentTypeID = agent.agentTypeID,
			areaMask = agent.areaMask
		};
		if (!NavMesh.SamplePosition(base.owner.Position + direction * distance, out var hit, 0.15f, filter) || !MonoSingletonT<StudentNPCManager>.Instance.AllowsRandomStep(hit.position) || Mathf.Abs(hit.position.y - base.owner.Position.y) > 0.3f || agent.Raycast(hit.position, out var _) || !agent.CalculatePath(hit.position, shortStepPath) || shortStepPath.status != NavMeshPathStatus.PathComplete)
		{
			return false;
		}
		int num = ReadPathCorners(shortStepPath);
		float num2 = 0f;
		for (int i = 1; i < num; i++)
		{
			num2 += Vector3.Distance(pathCorners[i - 1], pathCorners[i]);
		}
		if (num2 > distance * 1.3f + 0.1f || !agent.SetPath(shortStepPath))
		{
			return false;
		}
		target = hit.position;
		agent.stoppingDistance = 0.05f;
		agent.isStopped = false;
		return true;
	}

	private bool TryCalculateSeatApproach(Vector3 candidate, float sampleRadius, NavMeshPath path, out Vector3 position, bool expandHeight = false, bool skipRepeatedPoint = false)
	{
		NavMeshQueryFilter filter = new NavMeshQueryFilter
		{
			agentTypeID = agent.agentTypeID,
			areaMask = agent.areaMask
		};
		if (!expandHeight)
		{
			return TryAtHeight(0f, sampleRadius, out position);
		}
		float num = 0.25f;
		float radius = Mathf.Sqrt(sampleRadius * sampleRadius + num * num);
		if (!TryAtHeight(num, radius, out position))
		{
			return TryAtHeight(0f - num, radius, out position);
		}
		return true;
		bool TryAtHeight(float heightOffset, float radius2, out Vector3 target)
		{
			target = default;
			if (!SeatProjectionBatch.Sample(candidate + Vector3.up * heightOffset, radius2, filter, out var hit))
			{
				return false;
			}
			if (expandHeight)
			{
				Vector3 vector5 = hit.position - candidate;
				if (Mathf.Abs(vector5.y) > 0.5f || vector5.x * vector5.x + vector5.z * vector5.z > sampleRadius * sampleRadius)
				{
					return false;
				}
			}
			if (skipRepeatedPoint)
			{
				for (int i = 0; i < sampledChairPointCount; i++)
				{
					if ((sampledChairPoints[i] - hit.position).sqrMagnitude <= 9.999999E-09f)
					{
						return false;
					}
				}
				sampledChairPoints[sampledChairPointCount++] = hit.position;
			}
			if (path == checkedSeatPath)
			{
				checkedSeatPath = null;
				if (TargetChair == checkedChair && Time.frameCount - checkedSeatFrame <= 1 && checkedSeatMask == filter.areaMask && checkedSeatStart.Equals(agent.nextPosition) && checkedSeatEnd.Equals(hit.position) && path.status == NavMeshPathStatus.PathComplete)
				{
					reusedSeatPath = path;
					target = hit.position;
					return true;
				}
			}
			if (!agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete)
			{
				return false;
			}
			target = hit.position;
			return true;
		}
	}

	public override void OnLateUpdate(float iDt)
	{
		base.OnLateUpdate(iDt);
		UpdateStateDebugBillboard();
		if (!base.owner.isLocal || MonoSingletonT<NetManager>.Instance == null || !MonoSingletonT<NetManager>.Instance.IsHost())
		{
			return;
		}
		Transform partRoot = base.owner.GetPartRoot(EUnitPartType.HeadPosition);
		Quaternion animationHeadRotation = ((partRoot != null) ? partRoot.localRotation : Quaternion.identity);
		if (partRoot != null && !hasHeadOverride)
		{
			currentHeadLocalEulerAngles = animationHeadRotation.eulerAngles;
		}
		if (FakeBellStanding || (fakeBellSitWaiting && CanReturnToSeat()))
		{
			UpdateFakeBellLook(iDt);
		}
		else if (HumanReleaseActive && CanReturnToSeat())
		{
			UpdateHumanReleaseLook(iDt);
		}
		else if ((IsSitting || base.owner.IsOnBed) && classroomBehaviorLoopRunning && currentBehavior != null && CanUseBedPostureBehavior(currentBehavior.BehaviorType))
		{
			if (currentBehaviorExecutor is StudentNPCCheckDrawerBehavior { IsLookingAtItem: not false })
			{
				drawerItemLookFrame = Time.frameCount;
			}
			currentBehaviorExecutor?.Update(iDt);
		}
		bool flag = UpdateHeadReset(animationHeadRotation, iDt);
		if (partRoot != null && hasHeadOverride)
		{
			partRoot.localEulerAngles = currentHeadLocalEulerAngles;
		}
		if (((IsSitting || hasHeadOverride) | flag) || CanReturnToSeat())
		{
			SyncHeadRotation(partRoot, flag);
		}
		else if (partRoot != null)
		{
			npcSync?.FinishPendingNpcHeadSync();
		}
	}

	public void SetTargetSeat(ChairComponent chair)
	{
		ResetNavigationProgress();
		if (TargetChair == chair && !IsSitting)
		{
			TryStartMoving();
			return;
		}
		PrepareToLeaveToilet();
		toiletEntering = false;
		StopClassroomBehaviorLoop();
		StopAgent();
		RestoreIdleFsmStateIfNeeded();
		TargetChair = chair;
		IsSitting = false;
		hasDestination = false;
		ApplyAnimationState();
		TryStartMoving();
	}

	public void ClearTargetSeat()
	{
		EndFakeBell();
		PrepareToLeaveToilet();
		toiletEntering = false;
		StopClassroomBehaviorLoop();
		StopNavigation(cancelRelease: false);
		RestoreIdleFsmStateIfNeeded();
		TargetChair = null;
		IsSitting = false;
		hasDestination = false;
		ApplyAnimationState();
	}

	public void StopNavigation(bool cancelRelease = true)
	{
		if (cancelRelease)
		{
			ClearReleaseDelay();
		}
		StopAgent();
		ApplyAnimationState();
	}

	public void SetBehaviorPool(StudentNPCBehaviorPool pool)
	{
		if (!(behaviorPool == pool))
		{
			StopClassroomBehaviorLoop();
			ClearDormitoryNavigation();
			behaviorPool = pool;
			teacherQueryFrame = -1;
			if (IsSitting)
			{
				StartClassroomBehaviorLoop();
			}
		}
	}

	public bool TryInterruptCurrentBehavior()
	{
		if (currentBehavior == null)
		{
			return true;
		}
		if (!currentBehavior.Interruptible)
		{
			return false;
		}
		EndCurrentBehavior(completedNormally: false);
		ScheduleNextBehavior();
		return true;
	}

	private void TryStartMoving()
	{
		ApplyAnimationState();
		if (!HumanReleaseWaiting && TargetChair != null && !IsSitting && !(agent == null) && agent.enabled && agent.isOnNavMesh)
		{
			agent.isStopped = false;
			agent.stoppingDistance = stoppingDistance;
		}
	}

	private Unit FindReleaseLookTeacher()
	{
		if (MonoSingletonT<UnitManager>.Instance?.unitsDict == null)
		{
			return null;
		}
		Unit result = null;
		float num = float.MaxValue;
		foreach (Unit npcTeacher in MonoSingletonT<UnitManager>.Instance.NpcTeachers)
		{
			if (npcTeacher != null && npcTeacher.IsTeacher && npcTeacher.isActived && !npcTeacher.IsDead && !(npcTeacher.transform == null))
			{
				float sqrMagnitude = (npcTeacher.Position - base.owner.Position).sqrMagnitude;
				if (sqrMagnitude < num)
				{
					num = sqrMagnitude;
					result = npcTeacher;
				}
			}
		}
		return result;
	}

	public void ResetHeadForMovement()
	{
		hasHeadOverride = false;
		headResetRequested = false;
		headResetSpeed = 0f;
		Transform transform = base.owner?.GetPartRoot(EUnitPartType.HeadPosition);
		if (!(transform == null))
		{
			if (hasDefaultHeadRotation)
			{
				transform.localEulerAngles = defaultHeadLocalEulerAngles;
			}
			currentHeadLocalEulerAngles = transform.localEulerAngles;
			NotifyHeadRotationChanged(force: true);
		}
	}

	public void RequestHeadReset(float speed)
	{
		if (hasHeadOverride && base.owner != null && !(base.owner.GetPartRoot(EUnitPartType.HeadPosition) == null))
		{
			headResetRequested = true;
			headResetSpeed = Mathf.Max(0f, speed);
		}
	}

	public void CancelHeadReset()
	{
		headResetRequested = false;
	}

	public void SetHeadLocalEulerAngles(Vector3 localEulerAngles)
	{
		if (!(base.owner?.GetPartRoot(EUnitPartType.HeadPosition) == null))
		{
			headResetRequested = false;
			ApplyHeadLocalEulerAngles(ClampHeadLocalEulerAngles(localEulerAngles));
		}
	}

	public Vector3 ClampHeadLocalEulerAngles(Vector3 localEulerAngles)
	{
		return ClampHeadLocalEulerAngles(localEulerAngles, 180f);
	}

	public void MoveHeadToLocalEulerAngles(Vector3 targetLocalEulerAngles, float speed, float deltaTime)
	{
		if (!(base.owner?.GetPartRoot(EUnitPartType.HeadPosition) == null))
		{
			MoveHeadTowards(GetHeadAimRotation(targetLocalEulerAngles, 180f), speed, deltaTime);
		}
	}

	public void NotifyHeadRotationChanged(bool force = false)
	{
		SyncHeadRotation(base.owner?.GetPartRoot(EUnitPartType.HeadPosition), force);
	}

	private void SyncHeadRotation(Transform head, bool force)
	{
		if (!(head == null))
		{
			Vector3 eulerAngles = head.eulerAngles;
			npcLocomotion?.SetHeadRotation(eulerAngles);
			npcSync?.TrySendHeadTransformSync(eulerAngles, force);
		}
	}

	public bool RotateHeadTowards(Vector3 targetPosition, float speed, float maxAngle, float deltaTime)
	{
		if (!TryGetHeadLookOffset(targetPosition, out var offset))
		{
			return false;
		}
		return MoveHeadTowards(GetHeadAimRotation(DefaultHeadLocalEulerAngles + offset, maxAngle), speed, deltaTime);
	}

	internal Quaternion GetHeadAimRotation(Vector3 localAngles, float maxAngle, Vector2? axisLimits = null)
	{
		if (axisLimits.HasValue)
		{
			Vector3 vector5 = DefaultHeadLocalEulerAngles;
			Vector2 value = axisLimits.Value;
			localAngles.x = vector5.x + Mathf.Clamp(Mathf.DeltaAngle(vector5.x, localAngles.x), 0f - value.x, value.x);
			localAngles.y = vector5.y + Mathf.Clamp(Mathf.DeltaAngle(vector5.y, localAngles.y), 0f - value.y, value.y);
		}
		return Quaternion.Euler(ClampHeadLocalEulerAngles(localAngles, Mathf.Min(maxAngle, 180f)));
	}

	internal bool MoveHeadTowards(Quaternion target, float speed, float deltaTime)
	{
		headResetRequested = false;
		Quaternion a = TurnHeadTowards(target, speed, deltaTime);
		ApplyHeadLocalEulerAngles(a.eulerAngles);
		return Quaternion.Angle(a, target) <= 0.1f;
	}

	public bool IsHeadTargetWithinAngle(Vector3 targetPosition, float maxAngle)
	{
		if (TryGetHeadLookOffset(targetPosition, out var offset))
		{
			return offset.magnitude <= Mathf.Clamp(maxAngle, 0f, 180f);
		}
		return false;
	}

	internal bool TryGetHeadLookOffset(Vector3 targetPosition, out Vector3 offset)
	{
		offset = default;
		Transform transform = base.owner?.GetPartRoot(EUnitPartType.HeadPosition);
		if (transform == null)
		{
			return false;
		}
		Vector3 vector5 = targetPosition - transform.position;
		if (vector5.sqrMagnitude <= 0.0001f)
		{
			return false;
		}
		Vector3 vector6 = (transform.parent ?? base.owner.transform).InverseTransformDirection(vector5.normalized);
		float magnitude = new Vector2(vector6.x, vector6.z).magnitude;
		offset = new Vector3((0f - Mathf.Atan2(vector6.y, magnitude)) * 57.29578f, Mathf.Atan2(vector6.x, vector6.z) * 57.29578f, 0f);
		return true;
	}

	public void CompleteCurrentBehavior()
	{
		if (currentBehavior != null)
		{
			EndCurrentBehavior(completedNormally: true);
			ScheduleNextBehavior();
		}
	}

	private void CaptureDefaultHeadRotation()
	{
		hasHeadOverride = false;
		headResetRequested = false;
		Transform transform = base.owner?.GetPartRoot(EUnitPartType.HeadPosition);
		if (transform == null)
		{
			hasDefaultHeadRotation = false;
			defaultHeadLocalEulerAngles = Vector3.zero;
			currentHeadLocalEulerAngles = Vector3.zero;
		}
		else
		{
			defaultHeadLocalEulerAngles = transform.localEulerAngles;
			currentHeadLocalEulerAngles = defaultHeadLocalEulerAngles;
			hasDefaultHeadRotation = true;
		}
	}

	private bool UpdateHeadReset(Quaternion animationHeadRotation, float deltaTime)
	{
		if (!headResetRequested)
		{
			return false;
		}
		if (base.owner?.GetPartRoot(EUnitPartType.HeadPosition) == null)
		{
			hasHeadOverride = false;
			headResetRequested = false;
			return false;
		}
		Quaternion a = TurnHeadTowards(animationHeadRotation, headResetSpeed, deltaTime);
		bool flag = Quaternion.Angle(a, animationHeadRotation) <= 0.1f;
		ApplyHeadLocalEulerAngles(flag ? animationHeadRotation.eulerAngles : a.eulerAngles);
		if (flag)
		{
			hasHeadOverride = false;
			headResetRequested = false;
		}
		return flag;
	}

	private void ApplyHeadLocalEulerAngles(Vector3 localEulerAngles)
	{
		Transform transform = base.owner?.GetPartRoot(EUnitPartType.HeadPosition);
		if (!(transform == null))
		{
			currentHeadLocalEulerAngles = NormalizeEulerAngles(localEulerAngles);
			hasHeadOverride = true;
			transform.localEulerAngles = currentHeadLocalEulerAngles;
		}
	}

	private Vector3 ClampHeadLocalEulerAngles(Vector3 localEulerAngles, float maxAngle)
	{
		Vector3 vector5 = DefaultHeadLocalEulerAngles;
		Vector3 vector6 = new Vector3(Mathf.DeltaAngle(vector5.x, localEulerAngles.x), Mathf.DeltaAngle(vector5.y, localEulerAngles.y), Mathf.DeltaAngle(vector5.z, localEulerAngles.z));
		float num = Mathf.Clamp(maxAngle, 0f, 180f);
		if (vector6.magnitude > num)
		{
			vector6 = vector6.normalized * num;
		}
		return NormalizeEulerAngles(vector5 + vector6);
	}

	private Quaternion TurnHeadTowards(Quaternion target, float speed, float deltaTime)
	{
		Quaternion current = Quaternion.Euler(currentHeadLocalEulerAngles);
		return headTurn.Update(current, target, speed * headTurnSensitivity, deltaTime);
	}

	private void TurnBodyTowards(Quaternion target, float speed, float deltaTime)
	{
		Quaternion rotation = base.owner.transform.rotation;
		float yawDelta = Mathf.DeltaAngle(rotation.eulerAngles.y, target.eulerAngles.y);
		float step = bodyTurn.GetStep(yawDelta, speed * bodyTurnSensitivity, deltaTime);
		base.owner.SetRotation(Quaternion.RotateTowards(rotation, target, step).eulerAngles);
	}

	private void UpdateNavigationTurnRate(float deltaTime, float topSpeed)
	{
		if (agent == null)
		{
			return;
		}
		float angularSpeed = topSpeed;
		if (deltaTime <= 0f || !agent.isActiveAndEnabled || !agent.isOnNavMesh || !agent.updateRotation || agent.isStopped)
		{
			navigationTurn = default;
		}
		else
		{
			Vector3 to = Vector3.ProjectOnPlane(agent.desiredVelocity, Vector3.up);
			float num = Vector3.SignedAngle(base.owner.transform.forward, to, Vector3.up);
			if (to.sqrMagnitude > 0.01f && Mathf.Abs(num) > 0.5f)
			{
				angularSpeed = navigationTurn.GetStep(num, topSpeed * bodyTurnSensitivity, deltaTime) / deltaTime;
			}
			else
			{
				navigationTurn = default;
			}
		}
		agent.angularSpeed = angularSpeed;
	}

	private static Vector3 NormalizeEulerAngles(Vector3 eulerAngles)
	{
		return new Vector3(Mathf.Repeat(eulerAngles.x, 360f), Mathf.Repeat(eulerAngles.y, 360f), Mathf.Repeat(eulerAngles.z, 360f));
	}

	private bool SitDown()
	{
		if (ChairComponent.IsClassFinishSitBlocked())
		{
			return false;
		}
		if (TargetChair == null || TargetChair.sitPosTrans == null || TargetChair.isSitted)
		{
			return false;
		}
		if (agent == null || !agent.enabled || !agent.isOnNavMesh || !MonoSingletonT<StudentNPCManager>.Instance.CanUseReservedSeat(TargetChair, base.owner))
		{
			return false;
		}
		Vector3 position = TargetChair.sitPosTrans.position;
		Vector3 nextPosition = agent.nextPosition;
		StopNavigation();
		agent.enabled = false;
		if (!base.owner.ChangeState(EUnitFsmStateType.StudentSit, new FSMChangeStateParam
		{
			uintVal1 = TargetChair.owner.UID,
			boolVal1 = true,
			vec3Val1 = position
		}))
		{
			return false;
		}
		IsSitting = true;
		seatedChairUID = TargetChair.owner.UID;
		seatExitPosition = nextPosition;
		ClearReleaseDelay();
		base.owner.GetComponent<SyncTransformComponet>()?.ForceSendTransformSync();
		NetworkConnectionToClient connectByPlayerUID = MonoSingletonT<RoomManager>.Instance.GetConnectByPlayerUID(MonoSingletonT<UnitManager>.Instance.localPlayerUID);
		MonoSingletonT<RoomManager>.Instance.GetUnitMessageHandler().OnChairSittedMessageRequest(connectByPlayerUID, new ChairSittedMessageRequest_C2S
		{
			chairUID = TargetChair.owner.UID,
			playerUID = base.owner.UID,
			isSit = true
		});
		ApplyAnimationState();
		StartClassroomBehaviorLoop();
		return true;
	}

	private void RestoreIdleFsmStateIfNeeded()
	{
		if (base.owner != null && base.owner.CurState() == 100)
		{
			base.owner.ExitSitState();
		}
	}

	private void StopAgent()
	{
		hasDestination = false;
		nextSeatPathRetryTime = 0f;
		if (!(agent == null) && agent.enabled && agent.isOnNavMesh && (!agent.isStopped || agent.hasPath || agent.pathPending))
		{
			agent.isStopped = true;
			if (!agent.isOnOffMeshLink)
			{
				agent.ResetPath();
			}
		}
	}

	private void StartClassroomBehaviorLoop()
	{
		StopClassroomBehaviorLoop();
		if (npcActionStart && (IsSitting || base.owner.IsOnBed) && !(behaviorPool == null) && (!(TargetChair is ToiletComponent) || !MonoSingletonT<StudentNPCManager>.Instance.IsBusClassroom))
		{
			classroomBehaviorLoopRunning = true;
			nextBehaviorDelay = behaviorPool.GetRandomInitialDelay();
		}
	}

	private void StopClassroomBehaviorLoop()
	{
		busToiletVisitPending = false;
		lightControlledSleep = false;
		if (currentBehavior != null)
		{
			currentBehaviorExecutor?.Stop(interrupted: true);
			ClassroomBehaviorEnded?.Invoke(currentBehavior);
		}
		currentBehavior = null;
		previousBehavior = null;
		currentBehaviorExecutor = null;
		behaviorTimeRemaining = 0f;
		nextBehaviorDelay = 0f;
		classroomBehaviorLoopRunning = false;
		teacherWasNearby = false;
		nextTeacherProximityCheck = 0f;
		teacherReactionAt = -1f;
		nextTeacherReactionAllowed = 0f;
	}

	private void UpdateClassroomBehaviorLoop(float deltaTime)
	{
		if (!npcActionStart)
		{
			if (classroomBehaviorLoopRunning || currentBehavior != null)
			{
				StopClassroomBehaviorLoop();
			}
		}
		else
		{
			if (!classroomBehaviorLoopRunning || behaviorPool == null)
			{
				return;
			}
			StudentNPCBehaviorDefinition nearbyTeacherReaction = GetNearbyTeacherReaction();
			if (nearbyTeacherReaction != null)
			{
				EndCurrentBehavior(completedNormally: false);
				StartClassroomBehavior(nearbyTeacherReaction, refreshComputerScreen: false);
				return;
			}
			if (currentBehavior != null)
			{
				if (!CanUseBehaviorItems(currentBehavior.BehaviorType))
				{
					EndCurrentBehavior(completedNormally: false);
					ScheduleNextBehavior();
					return;
				}
				if (currentBehaviorExecutor is StudentNPCExamPaperBehavior studentNPCExamPaperBehavior)
				{
					behaviorTimeRemaining = studentNPCExamPaperBehavior.RemainingDuration;
				}
				else
				{
					behaviorTimeRemaining -= deltaTime;
				}
				if (behaviorTimeRemaining <= 0f && !(currentBehaviorExecutor is StudentNPCLookAroundBehavior { IsHoldingSideLook: not false }))
				{
					EndCurrentBehavior(completedNormally: true);
					ScheduleNextBehavior();
				}
				return;
			}
			nextBehaviorDelay -= deltaTime;
			if (nextBehaviorDelay > 0f)
			{
				return;
			}
			if (busToiletVisitPending)
			{
				busToiletVisitPending = false;
				if (MonoSingletonT<StudentNPCManager>.Instance.TryStartBusToiletVisit(this))
				{
					return;
				}
			}
			StudentNPCBehaviorDefinition randomAvailableBehavior = behaviorPool.GetRandomAvailableBehavior(previousBehavior, this);
			if (randomAvailableBehavior == null)
			{
				ScheduleNextBehavior();
			}
			else
			{
				StartClassroomBehavior(randomAvailableBehavior);
			}
		}
	}

	private StudentNPCBehaviorDefinition GetNearbyTeacherReaction()
	{
		if (ArtBehaviorPool != null)
		{
			return null;
		}
		float time = Time.time;
		if (time >= nextTeacherProximityCheck)
		{
			nextTeacherProximityCheck = time + UnityEngine.Random.Range(0.2f, 0.45f);
			bool flag = FindNearbyTeacher() != null;
			if (flag && !teacherWasNearby && time >= nextTeacherReactionAllowed)
			{
				teacherReactionAt = time + UnityEngine.Random.Range(0.2f, 0.9f);
			}
			else if (!flag)
			{
				teacherReactionAt = -1f;
			}
			teacherWasNearby = flag;
		}
		if (!(teacherReactionAt < 0f) && !(time < teacherReactionAt))
		{
			StudentNPCBehaviorDefinition studentNPCBehaviorDefinition = currentBehavior;
			if (studentNPCBehaviorDefinition == null || studentNPCBehaviorDefinition.Interruptible)
			{
				teacherReactionAt = -1f;
				nextTeacherReactionAllowed = time + 2f;
				if (currentBehaviorExecutor is StudentNPCLookTeacherBehavior { IsObserving: not false } || FindNearbyTeacher() == null)
				{
					return null;
				}
				StudentNPCBehaviorDefinition randomAvailableBehavior = behaviorPool.GetRandomAvailableBehavior(previousBehavior, this);
				if (randomAvailableBehavior == null || randomAvailableBehavior.BehaviorType != StudentNPCBehaviorType.LookTeacher)
				{
					return null;
				}
				return randomAvailableBehavior;
			}
		}
		return null;
	}

	internal Unit FindNearbyTeacher(float maxAngle = 140f)
	{
		if (teacherQueryFrame != Time.frameCount || teacherQueryAngle != maxAngle || (nearbyTeacher != null && (nearbyTeacher.UID != nearbyTeacherUID || nearbyTeacher.IsDead || !nearbyTeacher.isActived)))
		{
			teacherQueryFrame = Time.frameCount;
			teacherQueryAngle = maxAngle;
			nearbyTeacher = behaviorPool?.FindNearbyTeacher(this, maxAngle);
			nearbyTeacherUID = nearbyTeacher?.UID ?? 0;
		}
		return nearbyTeacher;
	}

	private void StartClassroomBehavior(StudentNPCBehaviorDefinition nextBehavior, bool refreshComputerScreen = true)
	{
		currentBehavior = nextBehavior;
		previousBehavior = nextBehavior;
		IStudentNPCBehavior studentNPCBehavior;
		if (!base.owner.IsOnBed || nextBehavior.BehaviorType != StudentNPCBehaviorType.CheckDrawer)
		{
			studentNPCBehavior = StudentNPCBehaviorFactory.Create(nextBehavior.BehaviorType);
		}
		else
		{
			IStudentNPCBehavior studentNPCBehavior2 = new StudentNPCBedDrawerBehavior();
			studentNPCBehavior = studentNPCBehavior2;
		}
		currentBehaviorExecutor = studentNPCBehavior;
		behaviorTimeRemaining = nextBehavior.GetRandomDuration();
		currentBehaviorExecutor.Start(new StudentNPCBehaviorContext(this, nextBehavior, behaviorTimeRemaining));
		if (currentBehaviorExecutor is StudentNPCExamPaperBehavior studentNPCExamPaperBehavior)
		{
			behaviorTimeRemaining = studentNPCExamPaperBehavior.RemainingDuration;
		}
		if (refreshComputerScreen && NetRuntime.IsServer)
		{
			ComputerChairComponent computerChairComponent = base.owner.currentSitUnit?.GetComponent<ComputerChairComponent>();
			if (computerChairComponent != null)
			{
				MonoSingletonT<ClassroomComputerManager>.Instance?.FindByChair(computerChairComponent)?.RandomizeNPCScreen(base.owner);
			}
		}
		ClassroomBehaviorStarted?.Invoke(nextBehavior);
	}

	private bool CanUseBedPostureBehavior(StudentNPCBehaviorType behaviorType)
	{
		if (!base.owner.IsOnBed)
		{
			return true;
		}
		StudentBedComponent component = base.owner.GetComponent<StudentBedComponent>();
		if (component == null)
		{
			return false;
		}
		if (component.Phase != BedPhase.HalfLying)
		{
			if (component.Phase == BedPhase.FullyLying)
			{
				return behaviorType == StudentNPCBehaviorType.BedSleep;
			}
			return false;
		}
		return true;
	}

	internal bool CanUseBehaviorItems(StudentNPCBehaviorType behaviorType)
	{
		if (!CanUseBedPostureBehavior(behaviorType))
		{
			return false;
		}
		if (UsesDormitoryBehavior && base.owner.IsOnBed && DormitoryLightGroup != null && behaviorType == StudentNPCBehaviorType.BedSleep)
		{
			return !DormitoryLightGroup.IsOn;
		}
		switch (behaviorType)
		{
		case StudentNPCBehaviorType.LookConveyorItem:
			if (StudentNPCLookConveyorItemBehavior.IsNearbySlot(nearbyConveyor, nearbyConveyorSlot, base.owner.Position))
			{
				return true;
			}
			nearbyConveyor = StudentNPCLookConveyorItemBehavior.FindNearbyBelt(base.owner, out nearbyConveyorSlot);
			return nearbyConveyor != null;
		case StudentNPCBehaviorType.Write:
			if (HasStandingBookOnTargetTable())
			{
				return false;
			}
			break;
		}
		if (base.owner.IsOnBed)
		{
			switch (behaviorType)
			{
			case StudentNPCBehaviorType.LookTeacher:
			{
				StudentNPCBehaviorDefinition studentNPCBehaviorDefinition = currentBehavior;
				if (studentNPCBehaviorDefinition == null || studentNPCBehaviorDefinition.BehaviorType != behaviorType)
				{
					return FindVisibleDormitoryTeacher() != null;
				}
				return true;
			}
			case StudentNPCBehaviorType.CheckDrawer:
				return base.owner.GetComponent<StudentBedComponent>()?.Bed?.Config?.Drawer != null;
			default:
				if (behaviorType != StudentNPCBehaviorType.LookTeacher)
				{
					return behaviorType == StudentNPCBehaviorType.BedSleep;
				}
				break;
			case StudentNPCBehaviorType.Idle:
			case StudentNPCBehaviorType.LookAround:
				break;
			}
			return true;
		}
		TableConfig tableConfig = TargetChair?.config;
		switch (behaviorType)
		{
		case StudentNPCBehaviorType.Sketch:
		case StudentNPCBehaviorType.InspectSketch:
		{
			DoodleBoardComponent doodleBoardComponent = tableConfig?.DrawingBoard;
			if (ArtBehaviorPool != null && doodleBoardComponent != null && doodleBoardComponent.CanViewNpcSketch(base.owner))
			{
				if (behaviorType != StudentNPCBehaviorType.InspectSketch)
				{
					return !doodleBoardComponent.State.IsComplete(prank: false);
				}
				return true;
			}
			return false;
		}
		case StudentNPCBehaviorType.ExamPaper:
			if ((object)tableConfig != null && tableConfig.IsExamDesk)
			{
				Unit examPaperUnit = tableConfig.GetExamPaperUnit();
				if (examPaperUnit != null && examPaperUnit.GetComponent<ExamPaperComponent>()?.CanBeUsedBy(base.owner) == true && MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing)
				{
					break;
				}
			}
			return false;
		}
		switch (behaviorType)
		{
		case StudentNPCBehaviorType.ReadBook:
		case StudentNPCBehaviorType.TurnBookPage:
		{
			BookComponent bookComponent = ((tableConfig?.bookObject == null) ? null : MonoSingletonT<UnitManager>.Instance.GetUnitByUID(tableConfig.bookObject.UID)?.GetComponent<BookComponent>());
			if (tableConfig?.bookStandPos != null)
			{
				return bookComponent?.CanBeHeldBy(base.owner) ?? false;
			}
			return false;
		}
		case StudentNPCBehaviorType.Write:
		case StudentNPCBehaviorType.PenSpinning:
		case StudentNPCBehaviorType.ExamPaper:
		{
			StudentNPCBehaviorDefinition studentNPCBehaviorDefinition2 = currentBehavior;
			if (studentNPCBehaviorDefinition2 != null && studentNPCBehaviorDefinition2.BehaviorType == behaviorType && currentBehaviorExecutor is StudentNPCPenBehaviorBase studentNPCPenBehaviorBase)
			{
				return studentNPCPenBehaviorBase.IsHoldingPen;
			}
			return SeatInteractionUtility.GetUsablePen(base.owner, tableConfig) != null;
		}
		default:
			return true;
		}
	}

	private bool HasStandingBookOnTargetTable()
	{
		if (TargetChair != null)
		{
			return BookComponent.HasStandingBook(TargetChair.owner.UID);
		}
		return false;
	}

	private void EndCurrentBehavior(bool completedNormally)
	{
		if (currentBehavior != null)
		{
			StudentNPCBehaviorDefinition obj = currentBehavior;
			currentBehaviorExecutor?.Stop(!completedNormally);
			currentBehavior = null;
			currentBehaviorExecutor = null;
			behaviorTimeRemaining = 0f;
			ClassroomBehaviorEnded?.Invoke(obj);
		}
	}

	private void ScheduleNextBehavior()
	{
		if (!(behaviorPool == null))
		{
			nextBehaviorDelay = GetRandomBehaviorRepeatDelay();
		}
	}

	internal float GetRandomBehaviorRepeatDelay()
	{
		return behaviorPool?.GetRandomRepeatDelay() ?? 0f;
	}

	public static int GetActiveBehaviorCount(StudentNPCBehaviorType behaviorType)
	{
		if (MonoSingletonT<UnitManager>.Instance?.unitsDict == null)
		{
			return 0;
		}
		int num = 0;
		foreach (Unit npcCharacter in MonoSingletonT<UnitManager>.Instance.NpcCharacters)
		{
			StudentNPCComponent obj = npcCharacter?.GetComponent<StudentNPCComponent>();
			if (obj != null && obj.CurrentBehavior?.BehaviorType == behaviorType)
			{
				num++;
			}
		}
		return num;
	}

	private void ApplyAnimationState()
	{
		if (base.owner == null || !base.owner.isLocal || MonoSingletonT<NetManager>.Instance == null || !MonoSingletonT<NetManager>.Instance.IsHost())
		{
			return;
		}
		AnimationComponent animationComponent = npcAnimation;
		if (animationComponent != null && !(animationComponent.animator == null))
		{
			bool flag = IsNavigating();
			bool isSitting = IsSitting;
			if (!animationInitialized || flag != lastMovingState || isSitting != lastSittingState || animationComponent.animator.GetBool(MovingAnimationHash) != flag || animationComponent.animator.GetBool(SittingAnimationHash) != isSitting)
			{
				animationInitialized = true;
				lastMovingState = flag;
				lastSittingState = isSitting;
				animationComponent.PlayAnimSync("IsMoving", ESyncAnimType.Bool, flag.ToString());
				animationComponent.PlayAnimSync("IsSitting", ESyncAnimType.Bool, isSitting.ToString());
			}
		}
	}

	private bool IsNavigating()
	{
		if (runwayRunning)
		{
			return walkingSpeed > 0.01f;
		}
		if (crossingLink)
		{
			if (npcActionStart && agent != null && agent.enabled && agent.isOnNavMesh && !agent.isStopped)
			{
				return agent.speed > 0f;
			}
			return false;
		}
		if ((fakeBellMoving || releasePreparationMoving || humanReleaseStage == HumanReleaseStage.ReleasedShortStep || releaseArrivalStepActive) && agent != null && agent.enabled && agent.isOnNavMesh)
		{
			if (!agent.isStopped)
			{
				if (!(agent.velocity.sqrMagnitude > 0.01f))
				{
					return agent.desiredVelocity.sqrMagnitude > 0.01f;
				}
				return true;
			}
			return false;
		}
		if (!IsSitting && agent != null && agent.enabled && agent.isOnNavMesh && !agent.isStopped && !agent.pathPending && agent.hasPath && agent.remainingDistance > stoppingDistance)
		{
			return agent.desiredVelocity.sqrMagnitude > 0.01f;
		}
		return false;
	}

	private void BindStateDebug(ObjectModel obj)
	{
		Transform transform = obj?.transform.Find("stateDebug");
		stateDebug = ((transform == null) ? null : transform.GetComponent<TextMeshPro>());
		lastStateDebugText = null;
		ApplyStateDebugVisibility();
	}

	private void ApplyStateDebugVisibility()
	{
		if (stateDebug != null)
		{
			bool flag = IsStateDebugVisible || HasStateDebugOverride();
			if (stateDebug.gameObject.activeSelf != flag)
			{
				stateDebug.gameObject.SetActive(flag);
			}
		}
	}

	private void UpdateStateDebug()
	{
		if (stateDebug == null || base.owner == null)
		{
			return;
		}
		bool flag = HasStateDebugOverride();
		if (!flag)
		{
			if (!string.IsNullOrEmpty(stateDebugOverrideText))
			{
				stateDebugOverrideText = null;
				ApplyStateDebugVisibility();
			}
			if (!IsStateDebugVisible)
			{
				return;
			}
		}
		string text = (flag ? stateDebugOverrideText : GetStateDebugText());
		if (!(text == lastStateDebugText))
		{
			lastStateDebugText = text;
			stateDebug.text = text;
		}
	}

	private void UpdateStateDebugBillboard()
	{
		if (stateDebug == null || (!IsStateDebugVisible && !HasStateDebugOverride()))
		{
			return;
		}
		Camera camera = MonoSingletonT<SceneManager>.Instance?.MainCamera;
		if (camera == null)
		{
			camera = Camera.main;
		}
		if (!(camera == null))
		{
			Transform transform = stateDebug.transform;
			Vector3 forward = transform.position - camera.transform.position;
			if (!(forward.sqrMagnitude <= 0.0001f))
			{
				transform.rotation = Quaternion.LookRotation(forward, camera.transform.up);
			}
		}
	}

	private bool HasStateDebugOverride()
	{
		if (!string.IsNullOrEmpty(stateDebugOverrideText))
		{
			return Time.unscaledTime < stateDebugOverrideEndTime;
		}
		return false;
	}

	private string GetStateDebugText()
	{
		EUnitFsmStateType eUnitFsmStateType = (EUnitFsmStateType)base.owner.CurState();
		if (eUnitFsmStateType != EUnitFsmStateType.PlayerIdle && eUnitFsmStateType != EUnitFsmStateType.PlayerMove && eUnitFsmStateType != EUnitFsmStateType.StudentSit)
		{
			return StateDebugNameCache<EUnitFsmStateType>.GetText(eUnitFsmStateType);
		}
		if (currentBehavior != null)
		{
			return StateDebugNameCache<StudentNPCBehaviorType>.GetText(currentBehavior.BehaviorType);
		}
		if (IsSitting)
		{
			return StateDebugNameCache<StudentNPCBehaviorType>.GetText(StudentNPCBehaviorType.Idle);
		}
		if (HumanReleaseActive)
		{
			return StateDebugNameCache<HumanReleaseStage>.GetText(humanReleaseStage);
		}
		if (UsesCleaningBehavior)
		{
			if (cleaningPhase != CleaningPhase.Walking)
			{
				return StateDebugNameCache<CleaningPhase>.GetText(cleaningPhase);
			}
			return StateDebugNameCache<CleaningAction>.GetText(cleaningAction);
		}
		if (TargetChair != null)
		{
			if (!IsNavigating())
			{
				return "WaitingForSeat";
			}
			return "MovingToSeat";
		}
		return StateDebugNameCache<EUnitFsmStateType>.GetText(eUnitFsmStateType);
	}

	[Conditional("UNITY_EDITOR")]
	[Conditional("DEVELOPMENT_BUILD")]
	private void DrawNavigationPath()
	{
		if (!IsStateDebugVisible || agent == null || !agent.enabled || !agent.hasPath)
		{
			return;
		}
		Vector3[] corners = agent.path.corners;
		if (corners != null && corners.Length >= 2)
		{
			for (int i = 0; i < corners.Length - 1; i++)
			{
				Vector3 start = corners[i] + Vector3.up * 0.05f;
				Vector3 end = corners[i + 1] + Vector3.up * 0.05f;
				UnityEngine.Debug.DrawLine(start, end, Color.cyan);
			}
		}
	}

	public void StopNPCAction(bool stopSitting = true)
	{
		if (!MonoSingletonT<NetManager>.Instance.IsHost())
		{
			return;
		}
		EndFakeBell();
		if (UsesCleaningBehavior)
		{
			EndCleaningAction(dropBroom: true);
		}
		if (MonoSingletonT<StudentNPCManager>.IsSingletonActive())
		{
			MonoSingletonT<StudentNPCManager>.Instance.OnNpcSeatStateChanged(base.owner);
		}
		if (!stopSitting && IsDormitorySleeping)
		{
			StopAgent();
			if (agent != null)
			{
				agent.enabled = false;
			}
			return;
		}
		ClearReleaseDelay();
		ClearPlaygroundEquipment();
		if (!(agent == null))
		{
			ResetNavigationProgress();
			cacheAgentState = (agent.enabled ? 1 : 0);
			npcActionStart = false;
			ClearDormitoryNavigation();
			StopClassroomBehaviorLoop();
			StopAgent();
			agent.enabled = false;
			ClearLinkMovement();
			if (stopSitting)
			{
				IsSitting = false;
				hasDestination = false;
			}
			ApplyAnimationState();
		}
	}

	public void StartNPCAction()
	{
		if (!MonoSingletonT<NetManager>.Instance.IsHost())
		{
			return;
		}
		int num = base.owner.CurState();
		if (num == 102 || num == 103 || agent == null)
		{
			return;
		}
		npcActionStart = true;
		if (MonoSingletonT<StudentNPCManager>.IsSingletonActive())
		{
			MonoSingletonT<StudentNPCManager>.Instance.OnNpcSeatStateChanged(base.owner);
		}
		if (IsDormitorySleeping && classroomBehaviorLoopRunning)
		{
			StopAgent();
			agent.enabled = false;
			return;
		}
		if (IsSitting)
		{
			StartClassroomBehaviorLoop();
		}
		if (cacheAgentState == 1)
		{
			EnableNavigationAgent();
		}
		else if (cacheAgentState == -1)
		{
			agent.enabled = false;
		}
		animationInitialized = false;
		TryStartMoving();
	}

	public void EnableAgent()
	{
		if (!(agent == null))
		{
			if (crossingLink || (agent.enabled && agent.isOnNavMesh && agent.isOnOffMeshLink))
			{
				agent.enabled = false;
				ClearLinkMovement();
				hasDestination = false;
			}
			EnableNavigationAgent();
		}
	}

	internal void SetLyingHeadRotation(Quaternion worldRotation)
	{
		Transform partRoot = base.owner.GetPartRoot(EUnitPartType.HeadPosition);
		if (base.owner.IsFullyLying && !(partRoot == null))
		{
			Quaternion quaternion = ((partRoot.parent != null) ? (Quaternion.Inverse(partRoot.parent.rotation) * worldRotation) : worldRotation);
			CancelHeadReset();
			ApplyHeadLocalEulerAngles(quaternion.eulerAngles);
		}
	}

	private void ClearLightReaction()
	{
		lightReactionBed = null;
		lightReactionGroup = null;
		lightReactionRemaining = 0f;
	}

	private bool UpdateLightControlledPosture(StudentBedComponent actor, float dt)
	{
		if (!NetRuntime.IsServer)
		{
			return false;
		}
		LightGroupComponent dormitoryLightGroup = DormitoryLightGroup;
		if (dormitoryLightGroup == null)
		{
			ClearLightReaction();
			return lightControlledSleep;
		}
		bool flag = !dormitoryLightGroup.IsOn;
		if (actor.Phase == BedPhase.FullyLying != flag)
		{
			if (lightReactionBed != actor.Bed || lightReactionGroup != dormitoryLightGroup || lightReactionIsOn != dormitoryLightGroup.IsOn)
			{
				lightReactionBed = actor.Bed;
				lightReactionGroup = dormitoryLightGroup;
				lightReactionIsOn = dormitoryLightGroup.IsOn;
				lightReactionRemaining = UnityEngine.Random.Range(0.3f, 1.8f) + lightReactionPatience * UnityEngine.Random.Range(1.2f, flag ? 5f : 4f);
				return true;
			}
			lightReactionRemaining -= Mathf.Max(0f, dt);
			if (lightReactionRemaining > 0f)
			{
				if (flag && currentBehavior != null && !lightControlledSleep)
				{
					behaviorTimeRemaining -= dt;
					if (behaviorTimeRemaining <= 0f)
					{
						EndCurrentBehavior(completedNormally: true);
						ScheduleNextBehavior();
					}
				}
				return true;
			}
		}
		ClearLightReaction();
		if (dormitoryLightGroup.IsOn)
		{
			if (!lightControlledSleep)
			{
				StudentNPCBehaviorDefinition studentNPCBehaviorDefinition = currentBehavior;
				if (studentNPCBehaviorDefinition == null || studentNPCBehaviorDefinition.BehaviorType != StudentNPCBehaviorType.BedSleep)
				{
					goto IL_014e;
				}
			}
			StopClassroomBehaviorLoop();
			goto IL_014e;
		}
		if (!lightControlledSleep)
		{
			StopClassroomBehaviorLoop();
			currentBehavior = StudentNPCBehaviorDefinition.CreateLightControlledSleep();
			currentBehaviorExecutor = new StudentNPCBedSleepBehavior();
			classroomBehaviorLoopRunning = true;
			lightControlledSleep = true;
			currentBehaviorExecutor.Start(new StudentNPCBehaviorContext(this, currentBehavior, float.PositiveInfinity));
			ClassroomBehaviorStarted?.Invoke(currentBehavior);
		}
		return true;
		IL_014e:
		if (actor.Phase == BedPhase.FullyLying)
		{
			actor.Bed.Execute(base.owner, new BedRequest_C2S
			{
				bedUID = actor.Bed.owner.UID,
				playerUID = base.owner.UID,
				expectedVersion = actor.Bed.Version,
				action = BedAction.TogglePosture
			});
		}
		return false;
	}

	private bool MaintainBedReservation()
	{
		if (!targetBed.Ready || targetBed.owner.UID != reservedBedUID || targetBed.OccupantUID != 0L)
		{
			return false;
		}
		if (Time.unscaledTime < nextBedRenewal && bedReservationRevision == BedManager.ReservationRevision)
		{
			return true;
		}
		if (!BedManager.RenewReservation(targetBed, base.owner))
		{
			return false;
		}
		RecordBedRenewal();
		return true;
	}

	private void RecordBedRenewal()
	{
		reservedBedUID = targetBed.owner.UID;
		bedReservationRevision = BedManager.ReservationRevision;
		nextBedRenewal = Time.unscaledTime + 7.5f;
	}

	private bool CanSeeDormitoryTeacher(Unit teacher, Vector3 origin, Vector3 target, float distance)
	{
		if (teacherSightFrame != Time.frameCount || sightTeacherUID != teacher.UID || sightStart != origin || sightEnd != target)
		{
			teacherSightFrame = Time.frameCount;
			sightTeacherUID = teacher.UID;
			sightStart = origin;
			sightEnd = target;
			teacherInSight = !HasObstacleBetween(origin, target - origin, distance, teacher.transform);
		}
		return teacherInSight;
	}

	internal Unit FindVisibleDormitoryTeacher(float maxAngle = 110f, float maxDistance = 10f)
	{
		if (base.owner.transform == null)
		{
			return null;
		}
		Transform partRoot = base.owner.GetPartRoot(EUnitPartType.HeadPosition);
		Vector3 vector5 = ((partRoot != null) ? partRoot.position : (base.owner.Position + Vector3.up));
		Unit result = null;
		float num = maxDistance;
		foreach (Unit npcTeacher in MonoSingletonT<UnitManager>.Instance.NpcTeachers)
		{
			if (npcTeacher != null && npcTeacher.IsTeacher && npcTeacher.isActived && !npcTeacher.IsDead && !(npcTeacher.transform == null))
			{
				Vector3 vector6 = npcTeacher.GetPartRoot(EUnitPartType.HeadPosition)?.position ?? (npcTeacher.Position + Vector3.up);
				Vector3 direction = vector6 - vector5;
				float magnitude = direction.magnitude;
				if (!(magnitude >= num) && (base.owner.IsFullyLying ? CameraComponent.TryGetBedViewOffsets(base.owner.Rotation.y, direction, out var _) : IsHeadTargetWithinAngle(vector6, maxAngle)) && CanSeeDormitoryTeacher(npcTeacher, vector5, vector6, magnitude))
				{
					result = npcTeacher;
					num = magnitude;
				}
			}
		}
		return result;
	}

	private void ClearDormitoryNavigation()
	{
		teacherSightFrame = -1;
		ClearLightReaction();
		BedManager.ReleaseReservation(base.owner.UID);
		targetBed = null;
		bedRetryTime = 0f;
		bedPathRecoveryAttempts = 0;
		hasDestination = false;
		navigatingToDoor = false;
		dormitoryDoor = null;
		dormitoryDoorHoldTime = 0f;
		nextDormitoryDoorPathCheck = 0f;
	}

	private bool CanSelectDormitoryBed(BedComponent bed)
	{
		if (bed.owner.UID == failedBedUID && Time.time < failedBedUntil)
		{
			return false;
		}
		DormitoryRoomConfig room = bed.Config.Room;
		if (!(room == null) && room.floorNumber != 0)
		{
			return room.floorNumber == MonoSingletonT<ClassroomManager>.Instance.currentFloor;
		}
		return true;
	}

	private bool TryGetBedPath(BedComponent bed, out NavMeshPath path, out Vector3 destination, out bool toDoor, bool directOnly = false)
	{
		path = seatApproachPaths[0];
		destination = default;
		toDoor = false;
		if (bed == null || !bed.Ready || agent == null || !agent.enabled || !agent.isOnNavMesh)
		{
			return false;
		}
		BedConfig config = bed.Config;
		DormitoryRoomConfig room = config.Room;
		if (room != null && room.floorNumber != 0 && room.floorNumber != MonoSingletonT<ClassroomManager>.Instance.currentFloor)
		{
			return false;
		}
		ClassroomBackDoorComponent classroomBackDoorComponent = null;
		if (room != null && room.doorApproachPoint != null)
		{
			classroomBackDoorComponent = room.FindDoor();
			if (classroomBackDoorComponent == null)
			{
				return false;
			}
		}
		NavMeshQueryFilter filter = new NavMeshQueryFilter
		{
			agentTypeID = agent.agentTypeID,
			areaMask = agent.areaMask
		};
		if (NavMesh.SamplePosition(config.ApproachPoint.position, out var hit, 0.5f, filter) && agent.CalculatePath(hit.position, path) && path.status == NavMeshPathStatus.PathComplete)
		{
			destination = hit.position;
			return true;
		}
		if (directOnly || classroomBackDoorComponent == null || classroomBackDoorComponent.IsPassable)
		{
			return false;
		}
		if (!TryGetDormitoryDoorPath(room, classroomBackDoorComponent, filter, out path, out destination))
		{
			return false;
		}
		toDoor = true;
		return true;
	}

	private bool TryGetDormitoryDoorPath(DormitoryRoomConfig room, ClassroomBackDoorComponent door, NavMeshQueryFilter filter, out NavMeshPath path, out Vector3 destination)
	{
		path = null;
		destination = default;
		Vector3 position = door.owner.Position;
		position.y = agent.nextPosition.y;
		float num = float.PositiveInfinity;
		float num2 = float.PositiveInfinity;
		float num3 = Mathf.Max(0.1f, ClassroomBackDoorComponent.NPCInteractDistance - Mathf.Max(stoppingDistance, 0.2f) - 0.1f);
		Vector3 nPCInteractionPosition = door.NPCInteractionPosition;
		foreach (DormitoryRoomConfig.DoorPoint doorPoint in room.GetDoorPoints(position, nPCInteractionPosition, filter))
		{
			float distance = doorPoint.Distance;
			if (distance > num3 || distance > num2 + 0.01f)
			{
				break;
			}
			Vector3 position2 = doorPoint.Position;
			NavMeshPath navMeshPath = ((path == seatApproachPaths[0]) ? seatApproachPaths[1] : seatApproachPaths[0]);
			if (agent.CalculatePath(position2, navMeshPath) && navMeshPath.status == NavMeshPathStatus.PathComplete)
			{
				float num4 = 0f;
				Vector3 a = agent.nextPosition;
				int num5 = ReadPathCorners(navMeshPath);
				for (int i = 0; i < num5; i++)
				{
					Vector3 vector5 = pathCorners[i];
					num4 += Vector3.Distance(a, vector5);
					a = vector5;
				}
				num4 += Vector3.Distance(a, position2);
				if (!(Mathf.Abs(distance - num2) <= 0.01f) || !(num4 >= num))
				{
					num2 = Mathf.Min(num2, distance);
					num = num4;
					path = navMeshPath;
					destination = position2;
				}
			}
		}
		return path != null;
	}

	private void RetryDormitoryBed()
	{
		failedBedUID = targetBed?.owner.UID ?? 0;
		failedBedUntil = Time.time + 5f;
		ClearDormitoryNavigation();
		StopAgent();
		bedRetryTime = Time.time + 1f;
		ApplyAnimationState();
	}

	private void ReplanDormitoryPath()
	{
		dormitoryDoorHoldTime = 0f;
		dormitoryDoor = null;
		if (++bedPathRecoveryAttempts > 2)
		{
			RetryDormitoryBed();
			return;
		}
		StopAgent();
		bedRetryTime = Time.time + 0.5f;
		ApplyAnimationState();
	}

	private bool UpdateDormitoryDoorRoute()
	{
		DormitoryRoomConfig dormitoryRoomConfig = targetBed?.Config.Room;
		if (dormitoryRoomConfig == null || dormitoryRoomConfig.doorApproachPoint == null)
		{
			return false;
		}
		if (dormitoryDoor == null || !dormitoryDoor.IsActive || dormitoryDoor.Config == null || !dormitoryDoor.owner.isActived)
		{
			dormitoryDoor = dormitoryRoomConfig.FindDoor();
			nextDormitoryDoorPathCheck = 0f;
			dormitoryDoorHoldTime = 0f;
			if (dormitoryDoor == null)
			{
				ReplanDormitoryPath();
				return true;
			}
		}
		if (navigatingToDoor && dormitoryDoor.IsOpen)
		{
			dormitoryDoorHoldTime = 0f;
			StopAgent();
			walkingSpeed = 0f;
			ApplyAnimationState();
			if (dormitoryDoor.IsPassable)
			{
				navigatingToDoor = false;
				bedPathRecoveryAttempts = 0;
				bedRetryTime = Time.time + 0.5f;
			}
			return true;
		}
		bool isPassable = dormitoryDoor.IsPassable;
		bool flag = bedDoorWasPassable && !isPassable;
		bedDoorWasPassable = isPassable;
		if (!navigatingToDoor && hasDestination && !isPassable && (flag || Time.time >= nextDormitoryDoorPathCheck))
		{
			nextDormitoryDoorPathCheck = Time.time + (flag ? 0.25f : 1.5f);
			if (!TryGetBedPath(targetBed, out var _, out var _, out var _, directOnly: true))
			{
				dormitoryDoorHoldTime = 0f;
				StopAgent();
				walkingSpeed = 0f;
				ApplyAnimationState();
				return true;
			}
		}
		return false;
	}

	private void UpdateDormitory(float dt)
	{
		EClassroomState curState = MonoSingletonT<ClassroomManager>.Instance.curState;
		if ((curState == EClassroomState.Prepare || curState == EClassroomState.Classing) && base.owner.IsStun && IsDormitorySleeping)
		{
			StopAgent();
			if (agent != null)
			{
				agent.enabled = false;
			}
			return;
		}
		if ((curState != EClassroomState.Prepare && curState != EClassroomState.Classing) || !CanReturnToSeat())
		{
			StopClassroomBehaviorLoop();
			ClearDormitoryNavigation();
			StopAgent();
			ApplyAnimationState();
			return;
		}
		StudentBedComponent component = base.owner.GetComponent<StudentBedComponent>();
		if (base.owner.IsOnBed && component?.Bed != null)
		{
			StopAgent();
			if (agent != null)
			{
				agent.enabled = false;
			}
			if (component.Phase == BedPhase.Entering || component.Phase == BedPhase.Leaving)
			{
				ClearLightReaction();
			}
			else if (!UpdateLightControlledPosture(component, dt))
			{
				if (!classroomBehaviorLoopRunning)
				{
					StartClassroomBehaviorLoop();
				}
				UpdateClassroomBehaviorLoop(dt);
			}
			return;
		}
		ClearLightReaction();
		if (classroomBehaviorLoopRunning)
		{
			StopClassroomBehaviorLoop();
		}
		if (UpdateHumanRelease(dt) || agent == null || Time.time < bedRetryTime)
		{
			return;
		}
		npcActionStart = true;
		if (!TryRestoreNavigationAgent())
		{
			bedRetryTime = Time.time + 1f;
			return;
		}
		if (agent.isOnOffMeshLink)
		{
			if (targetBed != null)
			{
				MaintainBedReservation();
			}
			MoveAcrossLink(dt);
			lastNavigationProgressPosition = base.owner.Position;
			lastNavigationProgressTime = Time.time;
			return;
		}
		ClearLinkMovement();
		walkingSpeed = Vector3.ProjectOnPlane(agent.velocity, Vector3.up).magnitude;
		if (targetBed != null && !MaintainBedReservation())
		{
			RetryDormitoryBed();
			return;
		}
		if (targetBed == null)
		{
			targetBed = BedManager.TryReserve(base.owner, 15f, CanSelectDormitoryBed);
			if (targetBed == null)
			{
				StopAgent();
				ApplyAnimationState();
				bedRetryTime = Time.time + 1f;
				return;
			}
			RecordBedRenewal();
			hasDestination = false;
		}
		if (UpdateDormitoryDoorRoute())
		{
			return;
		}
		if (!hasDestination)
		{
			dormitoryDoorHoldTime = 0f;
			if (!TryGetBedPath(targetBed, out var path, out seatApproachPosition, out navigatingToDoor))
			{
				ReplanDormitoryPath();
				return;
			}
			dormitoryDoor = targetBed.Config.Room?.FindDoor();
			bedDoorWasPassable = dormitoryDoor != null && dormitoryDoor.IsPassable;
			nextDormitoryDoorPathCheck = Time.time + (bedDoorWasPassable ? 1.5f : 0.25f);
			agent.isStopped = false;
			agent.stoppingDistance = stoppingDistance;
			hasDestination = agent.SetPath(path);
			if (!hasDestination)
			{
				ReplanDormitoryPath();
				return;
			}
			bedPathStarted = Time.time;
			lastNavigationProgressPosition = base.owner.Position;
			lastNavigationProgressTime = Time.time;
		}
		ApplyAnimationState();
		float num = Time.time - bedPathStarted;
		if (num > 60f || (agent.pathPending && num > 2f))
		{
			ReplanDormitoryPath();
		}
		else
		{
			if (agent.pathPending)
			{
				return;
			}
			float num2 = Mathf.Max(stoppingDistance, 0.2f);
			bool flag = Vector3.ProjectOnPlane(agent.nextPosition - seatApproachPosition, Vector3.up).sqrMagnitude <= num2 * num2;
			if ((!agent.hasPath && !flag) || agent.pathStatus != NavMeshPathStatus.PathComplete)
			{
				ReplanDormitoryPath();
				return;
			}
			if ((base.owner.Position - lastNavigationProgressPosition).sqrMagnitude >= 0.0025000002f)
			{
				lastNavigationProgressPosition = base.owner.Position;
				lastNavigationProgressTime = Time.time;
				bedPathRecoveryAttempts = 0;
			}
			if (!flag || (agent.hasPath && agent.remainingDistance > num2))
			{
				dormitoryDoorHoldTime = 0f;
				if (Time.time - lastNavigationProgressTime >= 2f)
				{
					ReplanDormitoryPath();
				}
			}
			else if (navigatingToDoor)
			{
				ClassroomBackDoorComponent classroomBackDoorComponent = dormitoryDoor;
				if (classroomBackDoorComponent == null || !classroomBackDoorComponent.IsActive || classroomBackDoorComponent.Config == null || !classroomBackDoorComponent.owner.isActived)
				{
					RetryDormitoryBed();
					return;
				}
				agent.isStopped = true;
				walkingSpeed = 0f;
				ApplyAnimationState();
				if (!classroomBackDoorComponent.IsOpen)
				{
					if (!classroomBackDoorComponent.CanOpenForNPC(base.owner))
					{
						dormitoryDoorHoldTime = 0f;
						return;
					}
					if (dormitoryDoorHoldTime <= 0f && dt > 0f && classroomBackDoorComponent.owner.ID == 3018)
					{
						dormitoryUnlockSoundUID = base.owner.UID;
						classroomBackDoorComponent.PlayUnlockSound(dormitoryUnlockSoundUID);
					}
					dormitoryDoorHoldTime += Mathf.Max(0f, dt);
					if (!classroomBackDoorComponent.TryOpenForNPC(base.owner, dormitoryDoorHoldTime))
					{
						return;
					}
					dormitoryDoorHoldTime = 0f;
				}
				UpdateDormitoryDoorRoute();
			}
			else
			{
				BedComponent bedComponent = targetBed;
				StopAgent();
				ApplyAnimationState();
				agent.enabled = false;
				if (!bedComponent.Execute(base.owner, new BedRequest_C2S
				{
					bedUID = bedComponent.owner.UID,
					playerUID = base.owner.UID,
					expectedVersion = bedComponent.Version,
					action = BedAction.Enter
				}))
				{
					RetryDormitoryBed();
					return;
				}
				ClearReleaseDelay();
				ClearDormitoryNavigation();
			}
		}
	}

	internal bool PrepareBellNavigation()
	{
		if (agent != null && CanReturnToSeat())
		{
			return TryRestoreNavigationAgent();
		}
		return false;
	}

	internal bool CanHearFakeBell(ClassroomItem room)
	{
		if (fakeBellStage == FakeBellStage.None)
		{
			return CanLeaveForBell(room);
		}
		return false;
	}

	private bool IsInBellArea(ClassroomItem room, Vector3 position)
	{
		if (room != null)
		{
			if (!UsesCleaningBehavior)
			{
				if (!BellReturnsToSeat)
				{
					return room.floorIndex == MonoSingletonT<ClassroomManager>.Instance.currentFloor;
				}
				return room.Contains(position);
			}
			return room == cleaningRoom;
		}
		return false;
	}

	private bool CanLeaveForBell(ClassroomItem room)
	{
		if (base.owner != null && base.owner.isActived && !base.owner.IsDead && !base.owner.IsStun && !(base.owner.transform == null) && npcActionStart && !(agent == null) && IsInBellArea(room, base.owner.Position) && !HumanReleaseActive && base.owner.GetComponent<BeCatchedComponent>()?.catcher == null)
		{
			int num = base.owner.CurState();
			if (num != 102 && num != 103)
			{
				StudentNPCBehaviorDefinition studentNPCBehaviorDefinition = currentBehavior;
				if (studentNPCBehaviorDefinition != null && !studentNPCBehaviorDefinition.Interruptible)
				{
					StudentNPCBehaviorType behaviorType = currentBehavior.BehaviorType;
					if (behaviorType != StudentNPCBehaviorType.ExamPaper && behaviorType != StudentNPCBehaviorType.BedSleep)
					{
						return false;
					}
				}
				if (UsesDormitoryBehavior && base.owner.IsOnBed)
				{
					StudentBedComponent component = base.owner.GetComponent<StudentBedComponent>();
					if (component?.Bed?.OccupantUID == base.owner.UID)
					{
						BedPhase phase = component.Phase;
						return phase == BedPhase.HalfLying || phase == BedPhase.FullyLying;
					}
					return false;
				}
				if (UsesPlaygroundBehavior && base.owner.CurState() == 106)
				{
					return base.owner.GetComponent<StudentSportsComponent>()?.Equipment?.OccupantUID == base.owner.UID;
				}
				if (!CanReturnToSeat())
				{
					return false;
				}
				if (!BellReturnsToSeat)
				{
					num = base.owner.CurState();
					return num == 0 || num == 1;
				}
				if (IsSitting && base.owner.IsSitting && TargetChair != null && TargetChair.sitter == base.owner && TargetChair.owner == base.owner.currentSitUnit)
				{
					return MonoSingletonT<StudentNPCManager>.Instance.CanUseReservedSeat(TargetChair, base.owner);
				}
				return false;
			}
		}
		return false;
	}

	private bool LeaveActivityForBell()
	{
		if (BellReturnsToSeat && base.owner.IsSitting && !(TargetChair is ToiletComponent) && !TryStandBesideBellSeat())
		{
			return false;
		}
		StopClassroomBehaviorLoop();
		if (UsesCleaningBehavior)
		{
			EndCleaningAction();
		}
		if (UsesDormitoryBehavior)
		{
			ClearDormitoryNavigation();
			BedComponent bedComponent = base.owner.GetComponent<StudentBedComponent>()?.Bed;
			if (bedComponent != null && !bedComponent.Execute(base.owner, new BedRequest_C2S
			{
				bedUID = bedComponent.owner.UID,
				playerUID = base.owner.UID,
				expectedVersion = bedComponent.Version,
				action = BedAction.Leave
			}))
			{
				return false;
			}
		}
		if (UsesPlaygroundBehavior)
		{
			base.owner.GetComponent<StudentSportsComponent>()?.Equipment?.Release(base.owner.UID, normalExit: true);
			ClearPlaygroundEquipment();
		}
		if (base.owner.IsSitting)
		{
			if (TargetChair is ToiletComponent)
			{
				PrepareToLeaveToilet();
			}
			base.owner.ExitSitState();
		}
		if (base.owner.IsSitting || base.owner.IsOnBed || base.owner.CurState() == 106)
		{
			return false;
		}
		IsSitting = false;
		return CanReturnToSeat();
	}

	private bool TryStandBesideBellSeat()
	{
		NavMeshQueryFilter filter = new NavMeshQueryFilter
		{
			agentTypeID = agent.agentTypeID,
			areaMask = agent.areaMask
		};
		bool flag = TargetChair.owner.UID == seatedChairUID;
		if (flag && NavMesh.SamplePosition(seatExitPosition, out var hit, 0.2f, filter) && IsInBellArea(FakeBellRoom, hit.position) && RestoreNavigationAt(hit.position))
		{
			return true;
		}
		if (TryGetNavigationStart(filter, out var hit2) && (!flag || Mathf.Abs(hit2.position.y - seatExitPosition.y) <= 0.2f) && IsInBellArea(FakeBellRoom, hit2.position))
		{
			return RestoreNavigationAt(hit2.position);
		}
		return false;
	}

	internal void ScheduleFakeBell(ClassroomItem room, float delay, bool eager)
	{
		BellSequence++;
		FakeBellRoom = room;
		fakeBellTime = delay;
		fakeBellStage = FakeBellStage.Waiting;
		fakeBellEager = eager;
	}

	internal void ScheduleBellSeatReturn(ChairComponent seat)
	{
		fakeBellReturnSeat = seat;
		if (fakeBellStage == FakeBellStage.Ready)
		{
			SetTargetSeat(seat);
			StopAgent();
			fakeBellMoving = false;
			fakeBellStage = FakeBellStage.Returning;
			fakeBellTime = UnityEngine.Random.Range(0f, 5f);
			ApplyAnimationState();
		}
	}

	private bool UpdateFakeBell(float dt)
	{
		if (fakeBellStage == FakeBellStage.None)
		{
			return false;
		}
		if (FakeBellRoom == null || (fakeBellStage != FakeBellStage.Waiting && !CanFinishBellWalk))
		{
			EndFakeBell();
			return false;
		}
		fakeBellTime -= dt;
		if (fakeBellStage == FakeBellStage.Waiting)
		{
			if (!CanLeaveForBell(FakeBellRoom))
			{
				EndFakeBell();
				return false;
			}
			if (fakeBellTime > 0f)
			{
				return false;
			}
			if (!LeaveActivityForBell())
			{
				EndFakeBell();
				return false;
			}
			base.owner.GetComponent<ForceComponent>()?.SetKinematic(isKinematic: true);
			fakeBellStage = FakeBellStage.Reacting;
			if (BellReturnsToSeat)
			{
				MonoSingletonT<StudentNPCManager>.Instance.NotifyBellSeatReadiness();
			}
			fakeBellTime = (fakeBellEager ? UnityEngine.Random.Range(0.15f, 0.5f) : UnityEngine.Random.Range(1.8f, 3.8f));
			fakeBellInputTime = 0f;
			fakeBellStepsRemaining = (fakeBellEager ? UnityEngine.Random.Range(2, 5) : UnityEngine.Random.Range(1, 3));
			fakeBellMoving = false;
			fakeBellGazeTime = 0f;
			releaseTeacher = FindReleaseLookTeacher();
			ResetReleaseLookController();
			if (TryRestoreNavigationAgent())
			{
				StopAgent();
			}
		}
		else if (fakeBellStage == FakeBellStage.Reacting && fakeBellTime <= 0f)
		{
			fakeBellStage = FakeBellStage.Walking;
			fakeBellTime = (fakeBellEager ? UnityEngine.Random.Range(4f, 7f) : UnityEngine.Random.Range(3f, 5f));
		}
		else if (fakeBellStage == FakeBellStage.Walking)
		{
			if (UpdateToiletExit(dt))
			{
				ApplyAnimationState();
				return true;
			}
			if (!fakeBellMoving && (fakeBellTime <= 0f || fakeBellStepsRemaining <= 0))
			{
				StopAgent();
				fakeBellMoving = false;
				fakeBellStage = FakeBellStage.Ready;
				if (!BellReturnsToSeat)
				{
					EndFakeBell();
					if (UsesCleaningBehavior)
					{
						EndCleaningAction();
					}
					if (UsesPlaygroundBehavior)
					{
						WaitForNextPlaygroundDestination(arrived: true);
					}
					return false;
				}
				if (fakeBellReturnSeat != null)
				{
					ScheduleBellSeatReturn(fakeBellReturnSeat);
				}
			}
		}
		else if (fakeBellStage == FakeBellStage.Returning && fakeBellTime <= 0f)
		{
			EndFakeBell();
			StartSeatReturnReaction(chooseRandomSeat: false);
			fakeBellArrivalPending = true;
			return false;
		}
		if (fakeBellStage == FakeBellStage.Walking)
		{
			UpdateFakeBellSteps(dt);
		}
		ApplyAnimationState();
		return true;
	}

	private void UpdateFakeBellSteps(float dt)
	{
		if (fakeBellMoving)
		{
			fakeBellStepTime -= dt;
			if (agent != null && agent.enabled && agent.isOnNavMesh)
			{
				if (agent.isOnOffMeshLink)
				{
					if (fakeBellStepTime > -12f && agent.currentOffMeshLinkData.valid)
					{
						MoveAcrossLink(dt);
						return;
					}
					agent.ResetPath();
				}
				ClearLinkMovement();
				walkingSpeed = Vector3.ProjectOnPlane(agent.velocity, Vector3.up).magnitude;
				if (fakeBellStepTime > 0f && (agent.pathPending || (agent.hasPath && agent.pathStatus == NavMeshPathStatus.PathComplete && (base.owner.Position - fakeBellStepTarget).sqrMagnitude > 0.0144f)))
				{
					return;
				}
			}
			StopAgent();
			fakeBellMoving = false;
			fakeBellInputTime = (fakeBellEager ? UnityEngine.Random.Range(0.15f, 0.65f) : UnityEngine.Random.Range(0.6f, 1.4f));
			fakeBellGazeTime = 0f;
			return;
		}
		fakeBellInputTime -= dt;
		if (fakeBellInputTime > 0f || fakeBellStepsRemaining <= 0)
		{
			return;
		}
		fakeBellInputTime = UnityEngine.Random.Range(0.15f, 0.4f);
		if (TryRestoreNavigationAgent())
		{
			fakeBellMoving = WalkNearBellSeat();
			if (fakeBellMoving)
			{
				fakeBellStepsRemaining--;
				EndReleaseLook();
			}
		}
	}

	private bool WalkNearBellSeat()
	{
		NavMeshQueryFilter filter = new NavMeshQueryFilter
		{
			agentTypeID = agent.agentTypeID,
			areaMask = agent.areaMask
		};
		Vector3 nextPosition = agent.nextPosition;
		float num = UnityEngine.Random.Range(0f, 360f);
		Span<Vector3> span = stackalloc Vector3[8];
		int num2 = 0;
		for (int i = 0; i < 8; i++)
		{
			Vector3 vector5 = Quaternion.AngleAxis(num + (float)i * 45f, Vector3.up) * Vector3.forward;
			float num3 = UnityEngine.Random.Range(0.45f, 1.2f);
			Vector3 vector6 = nextPosition + vector5 * num3;
			if (!(UsesCleaningBehavior ? TrySampleCleaningDestination(vector6, 0.45f, out var hit) : NavMesh.SamplePosition(vector6, out hit, 0.45f, filter)) || Mathf.Abs(hit.position.y - nextPosition.y) > 0.45f || !IsInBellArea(FakeBellRoom, hit.position) || !FakeBellRoom.AllowsNpcWanderPoint(hit.position) || Vector3.ProjectOnPlane(hit.position - nextPosition, Vector3.up).sqrMagnitude < 0.040000003f)
			{
				continue;
			}
			int j;
			for (j = 0; j < num2 && !span[j].Equals(hit.position); j++)
			{
			}
			if (j < num2)
			{
				continue;
			}
			if (!agent.CalculatePath(hit.position, shortStepPath) || shortStepPath.status != NavMeshPathStatus.PathComplete)
			{
				span[num2++] = hit.position;
				continue;
			}
			int num4 = ReadPathCorners(shortStepPath);
			float num5 = 0f;
			bool flag = true;
			for (int k = 0; k < num4; k++)
			{
				Vector3 vector7 = pathCorners[k];
				if (Mathf.Abs(vector7.y - nextPosition.y) > 0.45f || !IsInBellArea(FakeBellRoom, vector7))
				{
					flag = false;
					break;
				}
				if (k > 0)
				{
					num5 += Vector3.Distance(pathCorners[k - 1], vector7);
				}
			}
			if (!flag || num4 < 2 || num5 > 3f)
			{
				span[num2++] = hit.position;
			}
			else if (agent.SetPath(shortStepPath))
			{
				agent.stoppingDistance = 0.05f;
				agent.isStopped = false;
				fakeBellStepTarget = hit.position;
				fakeBellStepTime = Mathf.Clamp(num5 / Mathf.Max(0.1f, agent.speed) + 0.75f, 1.2f, 6f);
				return true;
			}
		}
		return false;
	}

	private void UpdateFakeBellLook(float dt)
	{
		if (dt <= 0f || fakeBellMoving)
		{
			return;
		}
		fakeBellGazeTime -= dt;
		if (fakeBellGazeTime <= 0f || !ReleaseLookActive)
		{
			fakeBellGazeTime = UnityEngine.Random.Range(0.55f, 1.5f);
			Unit unit = FindReleaseOtherStudent();
			float value = UnityEngine.Random.value;
			if (value < 0.25f && ReleaseTeacherValid)
			{
				BeginReleaseLook(ReleaseLookTarget.Teacher);
			}
			else if (value < 0.6f && unit != null)
			{
				BeginReleaseLook(ReleaseLookTarget.Student, unit);
			}
			else
			{
				Vector3 vector5 = Quaternion.AngleAxis(UnityEngine.Random.Range(-110f, 110f), Vector3.up) * base.owner.transform.forward;
				releaseLookPoint = base.owner.Position + vector5 * UnityEngine.Random.Range(2f, 4f) + Vector3.up * UnityEngine.Random.Range(0.8f, 1.7f);
				BeginReleaseLook(ReleaseLookTarget.Point);
			}
		}
		UpdateReleaseLookMotion(dt);
	}

	private bool TryBeginFakeBellSitWait()
	{
		if (!fakeBellArrivalPending)
		{
			return false;
		}
		fakeBellArrivalPending = false;
		fakeBellSitWaiting = true;
		fakeBellSitTime = UnityEngine.Random.Range(0f, 5f);
		fakeBellGazeTime = 0f;
		StopAgent();
		ApplyAnimationState();
		return true;
	}

	private bool UpdateFakeBellSitWait(float dt)
	{
		if (!fakeBellSitWaiting)
		{
			return false;
		}
		fakeBellSitTime -= dt;
		if (fakeBellSitTime > 0f && TargetChair != null && TargetChair.IsActive && !TargetChair.isSitted)
		{
			ApplyAnimationState();
			return true;
		}
		fakeBellSitWaiting = false;
		EndReleaseLook();
		ResetNavigationProgress();
		return false;
	}

	internal void EndFakeBell()
	{
		if (fakeBellStage != FakeBellStage.None && MonoSingletonT<StudentNPCManager>.IsSingletonActive())
		{
			MonoSingletonT<StudentNPCManager>.Instance.NotifyBellSeatReadiness();
			MonoSingletonT<StudentNPCManager>.Instance.OnNpcSeatStateChanged(base.owner);
		}
		if (FakeBellStanding)
		{
			StopAgent();
			EndReleaseLook();
		}
		fakeBellMoving = false;
		fakeBellEager = false;
		fakeBellReturnSeat = null;
		fakeBellStage = FakeBellStage.None;
		FakeBellRoom = null;
	}

	private void ClearPlaygroundEquipment()
	{
		playgroundDestinations?.Dispose();
		playgroundDestinations = null;
		awaitingPlaygroundPath = false;
		EndWanderArrivalTurn();
		ClearPlaygroundRun();
		if (playgroundEquipment?.owner?.UID == playgroundEquipmentUID)
		{
			playgroundEquipment.ReleaseNPCReservation(base.owner.UID);
		}
		playgroundEquipment = null;
		playgroundExerciseEnd = 0f;
		playgroundEquipmentCandidates.Clear();
	}

	private void EndWanderArrivalTurn()
	{
		if (wanderArrivalYaw.HasValue && agent != null)
		{
			agent.updateRotation = wanderPreviousUpdateRotation;
		}
		wanderArrivalYaw = null;
		wanderTurnStartTime = 0f;
		wanderTurnDegreesPerSecond = 0f;
		wanderTurnCorrection = 0f;
	}

	private bool RenewEquipment(SportsEquipmentComponent equipment)
	{
		if (!equipment.TryReserveNPC(base.owner))
		{
			return false;
		}
		nextEquipmentRenewal = Time.time + ConfigManager.GameSetting.NpcSportsReservationDuration * 0.5f;
		return true;
	}

	private IEnumerable<Vector3> EquipmentApproaches()
	{
		playgroundEquipmentCandidates.Clear();
		TableSettingComponent currentSetting = MonoSingletonT<ClassroomManager>.Instance.currentSetting;
		if (currentSetting == null)
		{
			yield break;
		}
		foreach (SportsEquipmentComponent item in currentSetting.SportsEquipment)
		{
			if (item != null && item.Ready && item.OccupantUID == 0L)
			{
				playgroundEquipmentCandidates.Add(item);
			}
		}
		if (playgroundEquipmentCandidates.Count > 1)
		{
			for (int num = playgroundEquipmentCandidates.Count - 1; num >= 0; num--)
			{
				if (playgroundEquipmentCandidates[num].owner.UID == previousPlaygroundEquipment)
				{
					playgroundEquipmentCandidates.RemoveAt(num);
				}
			}
		}
		while (playgroundEquipmentCandidates.Count > 0)
		{
			int index = UnityEngine.Random.Range(0, playgroundEquipmentCandidates.Count);
			SportsEquipmentComponent equipment = playgroundEquipmentCandidates[index];
			int index2 = playgroundEquipmentCandidates.Count - 1;
			playgroundEquipmentCandidates[index] = playgroundEquipmentCandidates[index2];
			playgroundEquipmentCandidates.RemoveAt(index2);
			if (!RenewEquipment(equipment))
			{
				continue;
			}
			playgroundEquipment = equipment;
			playgroundEquipmentUID = equipment.owner.UID;
			Vector3 origin = equipment.ActPos.position;
			origin.y = equipment.owner.Position.y;
			NavMeshQueryFilter filter = new NavMeshQueryFilter
			{
				agentTypeID = agent.agentTypeID,
				areaMask = (agent.areaMask & playgroundArea.AreaMask)
			};
			for (int side = 0; side < 4; side++)
			{
				if (equipment.owner?.UID != playgroundEquipmentUID)
				{
					break;
				}
				if (!equipment.Ready)
				{
					break;
				}
				if (equipment.OccupantUID != 0L)
				{
					break;
				}
				Vector3 vector5 = ((side < 2) ? equipment.ActPos.forward : equipment.ActPos.right);
				if (NavMesh.SamplePosition(origin + vector5 * ((side % 2 == 0) ? 0.8f : (-0.8f)), out var hit, 1f, filter) && !((hit.position - equipment.owner.Position).sqrMagnitude > 12.25f))
				{
					yield return hit.position;
				}
			}
			if (equipment.owner?.UID == playgroundEquipmentUID)
			{
				equipment.ReleaseNPCReservation(base.owner.UID);
			}
			playgroundEquipment = null;
		}
	}

	private void UpdatePlaygroundExercise(float dt)
	{
		SportsEquipmentComponent sportsEquipmentComponent = base.owner.GetComponent<StudentSportsComponent>()?.Equipment;
		if (sportsEquipmentComponent == null)
		{
			ClearPlaygroundEquipment();
			return;
		}
		if (agent != null && agent.enabled)
		{
			StopAgent();
			agent.enabled = false;
		}
		EClassroomState curState = MonoSingletonT<ClassroomManager>.Instance.curState;
		if (playgroundExerciseEnd <= 0f)
		{
			playgroundExerciseEnd = Time.time + ((behaviorPool != null) ? behaviorPool.GetPlaygroundExerciseDuration() : UnityEngine.Random.Range(8f, 15f));
		}
		if (DebugPerformanceComparison.PauseEquipment || Time.time >= playgroundExerciseEnd || base.owner.IsBeControlled() || (curState != EClassroomState.Prepare && curState != EClassroomState.Classing))
		{
			previousPlaygroundEquipment = sportsEquipmentComponent.owner.UID;
			sportsEquipmentComponent.Release(base.owner.UID, normalExit: true);
			ClearPlaygroundEquipment();
			WaitForNextPlaygroundDestination(arrived: true);
		}
	}

	private IEnumerable<Vector3> GetPlaygroundDestinations()
	{
		float num = ((behaviorPool != null) ? behaviorPool.PlaygroundWanderWeight : 1f);
		float num2 = ((behaviorPool != null) ? behaviorPool.PlaygroundExerciseWeight : 1f);
		float num3 = ((behaviorPool != null) ? behaviorPool.PlaygroundRunWeight : 1f);
		if (DebugPerformanceComparison.PauseWander)
		{
			num = 0f;
		}
		if (DebugPerformanceComparison.PauseEquipment)
		{
			num2 = 0f;
		}
		if (DebugPerformanceComparison.PauseRun)
		{
			num3 = 0f;
		}
		float num4 = num + num2 + num3;
		if (num4 <= 0f)
		{
			yield break;
		}
		float num5 = UnityEngine.Random.value * num4;
		if (num5 < num3)
		{
			foreach (Vector3 item in RunwayEntrances())
			{
				yield return item;
			}
		}
		else if (num5 < num3 + num2)
		{
			foreach (Vector3 item2 in EquipmentApproaches())
			{
				yield return item2;
			}
		}
		if (DebugPerformanceComparison.PauseWander)
		{
			yield break;
		}
		for (int i = 0; i < 12; i++)
		{
			if (playgroundArea.TrySampleDestination(agent, out var destination))
			{
				yield return destination;
			}
		}
	}

	public void SetPlaygroundArea(PlaygroundNavigationArea area)
	{
		ClearPlaygroundEquipment();
		ClearTargetSeat();
		ClearReleaseDelay();
		playgroundArea = area;
		RefreshActivityAvoidance();
		playgroundWaitUntil = Time.time + ((behaviorPool != null) ? behaviorPool.GetRandomInitialDelay() : UnityEngine.Random.Range(0f, 3f));
	}

	private void WaitForNextPlaygroundDestination(bool arrived)
	{
		float delay = ((!arrived) ? UnityEngine.Random.Range(0.5f, 1.5f) : ((behaviorPool != null) ? behaviorPool.GetRandomRepeatDelay() : UnityEngine.Random.Range(1f, 3f)));
		ScheduleNextPlaygroundAction(delay);
	}

	private void ScheduleNextPlaygroundAction(float delay)
	{
		ClearPlaygroundEquipment();
		StopAgent();
		playgroundWaitUntil = Time.time + delay;
		walkingSpeed = 0f;
		ApplyAnimationState();
	}

	private void UpdatePlayground(float dt)
	{
		EClassroomState curState = MonoSingletonT<ClassroomManager>.Instance.curState;
		if (!playgroundArea.IsValid || (curState != EClassroomState.Prepare && curState != EClassroomState.Classing) || !CanReturnToSeat() || base.owner.IsOnBed || IsSitting)
		{
			ClearPlaygroundEquipment();
			StopAgent();
			walkingSpeed = 0f;
			ApplyAnimationState();
		}
		else if ((runwayPath != null && DebugPerformanceComparison.PauseRun) || (playgroundEquipment != null && DebugPerformanceComparison.PauseEquipment) || (runwayPath == null && playgroundEquipment == null && DebugPerformanceComparison.PauseWander && (wanderArrivalYaw.HasValue || hasDestination)))
		{
			if (agent != null && agent.enabled && agent.isOnNavMesh && agent.isOnOffMeshLink)
			{
				MoveAcrossLink(dt);
			}
			else
			{
				WaitForNextPlaygroundDestination(arrived: false);
			}
		}
		else
		{
			if (DebugPerformanceComparison.PauseWander && DebugPerformanceComparison.PauseEquipment && DebugPerformanceComparison.PauseRun)
			{
				return;
			}
			if (runwayRunning)
			{
				UpdatePlaygroundRun(dt);
			}
			else if (playgroundEquipment != null && Time.time >= nextEquipmentRenewal && (playgroundEquipment.owner?.UID != playgroundEquipmentUID || !RenewEquipment(playgroundEquipment)))
			{
				WaitForNextPlaygroundDestination(arrived: false);
			}
			else
			{
				if (hasDestination && !awaitingPlaygroundPath && !ActivityWalkCheckDue(dt))
				{
					return;
				}
				npcActionStart = true;
				if (agent != null && wanderArrivalYaw.HasValue && Time.time >= wanderTurnStartTime)
				{
					float value = wanderArrivalYaw.Value;
					TurnBodyTowards(Quaternion.Euler(0f, value, 0f), wanderTurnDegreesPerSecond, dt);
					if (Mathf.Abs(Mathf.DeltaAngle(base.owner.Rotation.y, value)) <= 0.1f)
					{
						if (wanderTurnCorrection != 0f)
						{
							wanderArrivalYaw = value - wanderTurnCorrection;
							wanderTurnCorrection = 0f;
						}
						else
						{
							EndWanderArrivalTurn();
						}
					}
				}
				if (agent == null || Time.time < playgroundWaitUntil || wanderArrivalYaw.HasValue)
				{
					return;
				}
				if (!TryRestoreNavigationAgent())
				{
					playgroundWaitUntil = Time.time + 1f;
					return;
				}
				if (agent.isOnOffMeshLink)
				{
					MoveAcrossLink(dt);
					lastNavigationProgressTime = Time.time;
					lastNavigationProgressPosition = base.owner.Position;
					ApplyAnimationState();
					return;
				}
				ClearLinkMovement();
				walkingSpeed = Vector3.ProjectOnPlane(agent.velocity, Vector3.up).magnitude;
				if (awaitingPlaygroundPath)
				{
					if (agent.pathPending)
					{
						if (Time.time - playgroundPathStarted > 60f)
						{
							WaitForNextPlaygroundDestination(arrived: false);
						}
						return;
					}
					awaitingPlaygroundPath = false;
					if (agent.pathStatus == NavMeshPathStatus.PathComplete && (agent.hasPath || (agent.nextPosition - playgroundDestination).sqrMagnitude <= 0.0001f))
					{
						playgroundDestinations.Dispose();
						playgroundDestinations = null;
						agent.isStopped = false;
						ResetNavigationProgress();
					}
					else
					{
						hasDestination = false;
					}
				}
				if (!hasDestination)
				{
					using (PlaygroundChoiceMarker.Auto())
					{
						if (playgroundDestinations == null)
						{
							playgroundDestinations = GetPlaygroundDestinations().GetEnumerator();
						}
						if (!playgroundDestinations.MoveNext())
						{
							WaitForNextPlaygroundDestination(arrived: false);
						}
						else
						{
							playgroundDestination = playgroundDestinations.Current;
							agent.stoppingDistance = stoppingDistance;
							agent.isStopped = true;
							hasDestination = agent.SetDestination(playgroundDestination);
							awaitingPlaygroundPath = hasDestination;
							playgroundPathStarted = Time.time;
						}
						return;
					}
				}
				if (Time.time - playgroundPathStarted > 60f || (!agent.pathPending && agent.pathStatus != NavMeshPathStatus.PathComplete))
				{
					WaitForNextPlaygroundDestination(arrived: false);
					return;
				}
				if (agent.pathPending)
				{
					ApplyAnimationState();
					return;
				}
				float num = Mathf.Max(stoppingDistance, 0.2f);
				if (agent.remainingDistance <= num && Vector3.ProjectOnPlane(base.owner.Position - playgroundDestination, Vector3.up).sqrMagnitude <= num * num)
				{
					if (runwayPath != null)
					{
						if (playgroundArea.IsRunwayEntryOccupied(base.owner, playgroundDestination, atArrival: true))
						{
							WaitForNextPlaygroundDestination(arrived: false);
						}
						else
						{
							BeginPlaygroundRun();
						}
					}
					else if (playgroundEquipment != null)
					{
						SportsEquipmentComponent sportsEquipmentComponent = playgroundEquipment;
						if (sportsEquipmentComponent.owner?.UID != playgroundEquipmentUID || !RenewEquipment(sportsEquipmentComponent))
						{
							WaitForNextPlaygroundDestination(arrived: false);
							return;
						}
						StopAgent();
						ApplyAnimationState();
						agent.enabled = false;
						bool num2 = sportsEquipmentComponent.Execute(base.owner, new SportsEquipmentRequest_C2S
						{
							equipmentUID = sportsEquipmentComponent.owner.UID,
							playerUID = base.owner.UID,
							expectedVersion = sportsEquipmentComponent.Version,
							enter = true
						});
						sportsEquipmentComponent.ReleaseNPCReservation(base.owner.UID);
						if (num2)
						{
							previousPlaygroundEquipment = sportsEquipmentComponent.owner.UID;
							playgroundExerciseEnd = Time.time + ((behaviorPool != null) ? behaviorPool.GetPlaygroundExerciseDuration() : UnityEngine.Random.Range(8f, 15f));
						}
						else
						{
							EnableNavigationAgent();
							WaitForNextPlaygroundDestination(arrived: false);
						}
					}
					else
					{
						WaitForNextPlaygroundDestination(arrived: true);
						float num3 = ((behaviorPool != null) ? behaviorPool.WanderArrivalTurnChance : 0.3f);
						if (num3 >= 1f || UnityEngine.Random.value < num3)
						{
							float num4 = UnityEngine.Random.Range(20f, 105f);
							float num5 = ((UnityEngine.Random.value < 0.5f) ? (-1f) : 1f);
							wanderTurnCorrection = ((UnityEngine.Random.value < 0.3f) ? (num5 * UnityEngine.Random.Range(2f, 5f)) : 0f);
							wanderArrivalYaw = base.owner.Rotation.y + num5 * num4 + wanderTurnCorrection;
							Vector2 vector5 = ((behaviorPool != null) ? behaviorPool.WanderArrivalTurnDelay : StudentNPCBehaviorPool.DefaultWanderArrivalTurnDelay);
							wanderTurnStartTime = Time.time + Mathf.Max(0f, StudentNPCBehaviorRandom.Range(vector5.x, vector5.y));
							Vector2 vector6 = ((behaviorPool != null) ? behaviorPool.WanderArrivalTurnDuration : StudentNPCBehaviorPool.DefaultWanderArrivalTurnDuration);
							float num6 = Mathf.Max(0.01f, StudentNPCBehaviorRandom.Range(vector6.x, vector6.y));
							wanderTurnDegreesPerSecond = Mathf.Clamp(num4 / num6, 65f, 180f);
							wanderPreviousUpdateRotation = agent.updateRotation;
							agent.updateRotation = false;
						}
					}
				}
				else
				{
					if ((base.owner.Position - lastNavigationProgressPosition).sqrMagnitude >= 0.0025000002f)
					{
						lastNavigationProgressPosition = base.owner.Position;
						lastNavigationProgressTime = Time.time;
					}
					else if (Time.time - lastNavigationProgressTime >= 2f)
					{
						WaitForNextPlaygroundDestination(arrived: false);
						return;
					}
					ApplyAnimationState();
				}
			}
		}
	}

	private static float SampleReleaseRange(Vector2 range)
	{
		return UnityEngine.Random.Range(Mathf.Max(0f, Mathf.Min(range.x, range.y)), Mathf.Max(0f, Mathf.Max(range.x, range.y)));
	}

	public void SetReleaseFacing(float yaw)
	{
		if (!(base.owner?.transform == null))
		{
			Vector3 vector5 = new Vector3(0f, yaw, 0f);
			base.owner.SetRotation(vector5);
			Rigidbody rigidbody = base.owner.GetComponent<ForceComponent>()?.rigidBody;
			if (rigidbody != null)
			{
				rigidbody.rotation = Quaternion.Euler(vector5);
			}
			base.owner.GetComponent<SyncTransformComponet>()?.ApplyTransformImmediately(base.owner.Position, vector5);
		}
	}

	public bool StartReleaseDelay()
	{
		return StartSeatReturnReaction(chooseRandomSeat: true);
	}

	private bool StartSeatReturnReaction(bool chooseRandomSeat)
	{
		if (UsesCleaningBehavior)
		{
			ClearReleaseDelay();
			EnableAgent();
			npcActionStart = true;
			animationInitialized = false;
			float num = (ReleaseSettings.enabled ? SampleReleaseRange(ConfigManager.NpcReleaseSetting.reactionDuration) : 0f);
			EndCleaningAction(dropBroom: false, num);
			if (num > 0f)
			{
				BeginReleaseReactionLook(lookAtSeat: false);
			}
			ApplyAnimationState();
			return true;
		}
		if (UsesPlaygroundBehavior)
		{
			ClearReleaseDelay();
			EnableAgent();
			npcActionStart = true;
			animationInitialized = false;
			ScheduleNextPlaygroundAction(SampleReleaseRange(ConfigManager.NpcReleaseSetting.playgroundReleaseDelay));
			return true;
		}
		if (!base.owner.isLocal || MonoSingletonT<NetManager>.Instance == null || !MonoSingletonT<NetManager>.Instance.IsHost() || !CanReturnToSeat() || agent == null || !ReleaseSettings.enabled)
		{
			return false;
		}
		ClearReleaseDelay();
		StopClassroomBehaviorLoop();
		StopAgent();
		IsSitting = false;
		npcActionStart = true;
		EnableAgent();
		releasePreparationElapsed = 0f;
		releasePreparationMoving = false;
		releasePreparationMoveAttempts = 0;
		releasePreparationInputRemaining = SampleReleaseRange(ConfigManager.NpcReleaseSetting.preparationInputStartDelay);
		releaseNormalNavigationStarted = false;
		releasePhaseRemaining = SampleReleaseRange(ConfigManager.NpcReleaseSetting.reactionDuration);
		releaseTurnIntensity = Mathf.Max(0.1f, SampleReleaseRange(ConfigManager.NpcLookSetting.turnIntensity));
		releaseTravelPauseRemaining = 0f;
		releaseTravelPauseCount = 0;
		releaseArrivalAttempted = false;
		releaseArrivalStepActive = false;
		releaseHeadAngles = new Vector2(Mathf.DeltaAngle(DefaultHeadLocalEulerAngles.y, currentHeadLocalEulerAngles.y), Mathf.DeltaAngle(DefaultHeadLocalEulerAngles.x, currentHeadLocalEulerAngles.x));
		releaseHeadVelocity = Vector2.zero;
		releaseHeadControlActive = false;
		releaseOriginalAngularSpeed = navigationTurnSpeed;
		releaseAngularSpeedSaved = true;
		BeginReleaseReactionLook(lookAtSeat: true);
		if (chooseRandomSeat)
		{
			MonoSingletonT<StudentNPCManager>.Instance.TryReturnToRandomSeat(base.owner);
		}
		ApplyAnimationState();
		return true;
	}

	private void BeginReleaseReactionLook(bool lookAtSeat)
	{
		ResetReleaseLookController();
		releaseSeatLookPending = lookAtSeat;
		releaseTeacher = FindReleaseLookTeacher();
		releasePreparationLookPending = UnityEngine.Random.value < Mathf.Clamp01(ConfigManager.NpcReleaseSetting.releaseTeacherLookChance);
		releaseGazeRemaining = 0f;
		humanReleaseStage = HumanReleaseStage.ReleasedReacting;
	}

	private bool UpdateHumanRelease(float dt)
	{
		if (!HumanReleaseActive)
		{
			return false;
		}
		dt = Mathf.Max(0f, dt);
		if (!ReleaseSettings.enabled)
		{
			ClearReleaseDelay();
			hasDestination = false;
			nextSeatPathRetryTime = 0f;
			ResetNavigationProgress();
			return false;
		}
		if (humanReleaseStage == HumanReleaseStage.ReleasedReturning)
		{
			if (!releaseNormalNavigationStarted)
			{
				return BeginNormalSeatReturn();
			}
			UpdateNavigationTurnRate(dt, Mathf.Max(1f, ConfigManager.NpcLookSetting.bodyTurnSpeed) * ReleaseLookSensitivity);
			return UpdateReleaseTravelPause(dt);
		}
		if (humanReleaseStage == HumanReleaseStage.ReleasedArrival)
		{
			return UpdateReleaseArrival(dt);
		}
		releasePreparationElapsed += dt;
		releasePhaseRemaining -= dt;
		if (releasePreparationElapsed >= Mathf.Max(0f, ConfigManager.NpcReleaseSetting.maxPreparationDuration))
		{
			return BeginNormalSeatReturn();
		}
		if (humanReleaseStage == HumanReleaseStage.ReleasedReacting)
		{
			if (releasePhaseRemaining <= 0f)
			{
				return BeginNormalSeatReturn();
			}
			UpdateReleasePreparationInput(dt);
			return true;
		}
		if (releasePhaseRemaining <= 0f || agent == null || !agent.enabled || !agent.isOnNavMesh || agent.isOnOffMeshLink || (!agent.pathPending && (!agent.hasPath || agent.pathStatus != NavMeshPathStatus.PathComplete || Vector3.ProjectOnPlane(base.owner.Position - releaseStepTarget, Vector3.up).sqrMagnitude <= 0.0144f)))
		{
			return BeginNormalSeatReturn();
		}
		ApplyAnimationState();
		return true;
	}

	private void UpdateReleasePreparationInput(float dt)
	{
		if (releasePreparationMoving)
		{
			releasePreparationMoveRemaining -= dt;
			if (agent != null && agent.enabled && agent.isOnNavMesh && !agent.isOnOffMeshLink && releasePreparationMoveRemaining > 0f && (agent.pathPending || (agent.hasPath && agent.pathStatus == NavMeshPathStatus.PathComplete && Vector3.ProjectOnPlane(base.owner.Position - releaseStepTarget, Vector3.up).sqrMagnitude > 0.010000001f)))
			{
				ApplyAnimationState();
				return;
			}
			releasePreparationMoving = false;
			StopAgent();
			releasePreparationInputRemaining = Mathf.Max(0.1f, SampleReleaseRange(ConfigManager.NpcReleaseSetting.preparationInputInterval));
			ApplyAnimationState();
			return;
		}
		releasePreparationInputRemaining -= dt;
		if (!(releasePreparationInputRemaining > 0f) && releasePreparationMoveAttempts < Mathf.Clamp(ConfigManager.NpcReleaseSetting.maxPreparationMoves, 0, 3))
		{
			releasePreparationInputRemaining = Mathf.Max(0.1f, SampleReleaseRange(ConfigManager.NpcReleaseSetting.preparationInputInterval));
			if (!(UnityEngine.Random.value >= Mathf.Clamp01(ConfigManager.NpcReleaseSetting.releaseStepChance)))
			{
				releasePreparationMoveAttempts++;
				releasePreparationMoving = TryReleaseShortStep(ConfigManager.NpcReleaseSetting.releaseStepDuration, ConfigManager.NpcReleaseSetting.driftStep, out releasePreparationMoveRemaining, freeDirection: true);
				ApplyAnimationState();
			}
		}
	}

	private bool TryReleaseShortStep(Vector2 durationRange, Vector2 distanceRange, out float stepDuration, bool freeDirection = false)
	{
		stepDuration = SampleReleaseRange(durationRange);
		if (agent == null || !agent.enabled || !agent.isOnNavMesh || agent.isOnOffMeshLink)
		{
			return false;
		}
		float num = Mathf.Min(SampleReleaseRange(distanceRange), Mathf.Max(0f, agent.speed) * stepDuration);
		if (num < 0.1f)
		{
			return false;
		}
		Vector3 vector5;
		if (freeDirection)
		{
			Vector3 normalized = Vector3.ProjectOnPlane(base.owner.transform.forward, Vector3.up).normalized;
			if (normalized.sqrMagnitude < 0.001f)
			{
				return false;
			}
			float num2 = Mathf.Clamp(ConfigManager.NpcReleaseSetting.preparationMoveHalfAngle, 0f, 180f);
			vector5 = Quaternion.AngleAxis(UnityEngine.Random.Range(0f - num2, num2), Vector3.up) * normalized;
		}
		else
		{
			Vector3 vector6 = (ReleaseTeacherValid ? (releaseTeacher.Position - base.owner.Position) : base.owner.transform.forward);
			vector6 = Vector3.ProjectOnPlane(vector6, Vector3.up).normalized;
			if (vector6.sqrMagnitude < 0.001f)
			{
				return false;
			}
			Vector3 vector7 = Vector3.Cross(Vector3.up, vector6) * ((UnityEngine.Random.value < 0.5f) ? (-1f) : 1f);
			float num3 = Mathf.Max(0f, ConfigManager.NpcReleaseSetting.teacherBackWeight);
			float num4 = Mathf.Max(0f, ConfigManager.NpcReleaseSetting.teacherSideWeight);
			float num5 = num3 + num4 + Mathf.Max(0f, ConfigManager.NpcReleaseSetting.teacherDiagonalWeight);
			float num6 = UnityEngine.Random.value * num5;
			vector5 = ((num5 <= 0f || num6 < num3) ? (-vector6) : ((num6 < num3 + num4) ? vector7 : (-vector6 + vector7).normalized));
		}
		float num7 = Mathf.Clamp(ConfigManager.NpcReleaseSetting.inputYawError, 0f, 30f);
		vector5 = Quaternion.AngleAxis(UnityEngine.Random.Range(0f - num7, num7), Vector3.up) * vector5;
		if (!TryWalkShortStep(vector5, num, out var target))
		{
			return false;
		}
		releaseStepTarget = target;
		return true;
	}

	private bool BeginNormalSeatReturn()
	{
		bool num = !releaseNormalNavigationStarted;
		humanReleaseStage = HumanReleaseStage.ReleasedReturning;
		releasePreparationMoving = false;
		releaseNormalNavigationStarted = true;
		releasePreparationLookPending = false;
		releaseSeatLookPending = false;
		EndReleaseLook();
		if (agent != null)
		{
			agent.autoBraking = true;
			agent.updateRotation = true;
		}
		hasDestination = false;
		nextSeatPathRetryTime = 0f;
		if (num)
		{
			releaseTravelPauseDecision = Mathf.Max(0.5f, SampleReleaseRange(ConfigManager.NpcReleaseSetting.travelPauseInterval));
		}
		ResetNavigationProgress();
		StartNPCAction();
		return false;
	}

	private bool UpdateReleaseTravelPause(float dt)
	{
		if (releaseTravelPauseRemaining > 0f)
		{
			releaseTravelPauseRemaining -= dt;
			if (releaseTravelPauseRemaining > 0f && agent != null && agent.enabled && agent.isOnNavMesh && !agent.isOnOffMeshLink)
			{
				return true;
			}
			releaseTravelPauseRemaining = 0f;
			if (agent != null && agent.enabled && agent.isOnNavMesh)
			{
				agent.isStopped = false;
			}
			ResetNavigationProgress();
			return false;
		}
		if (releaseTravelPauseCount >= Mathf.Clamp(ConfigManager.NpcReleaseSetting.maxTravelPauses, 0, 3) || agent == null || !agent.enabled || !agent.isOnNavMesh || agent.isOnOffMeshLink || agent.isStopped || agent.pathPending || !agent.hasPath || agent.velocity.sqrMagnitude < 0.01f)
		{
			return false;
		}
		if (TargetChair?.sitPosTrans != null && Vector3.ProjectOnPlane(TargetChair.sitPosTrans.position - base.owner.Position, Vector3.up).sqrMagnitude <= 1f)
		{
			return false;
		}
		releaseTravelPauseDecision -= dt;
		if (releaseTravelPauseDecision > 0f)
		{
			return false;
		}
		releaseTravelPauseDecision = Mathf.Max(0.5f, SampleReleaseRange(ConfigManager.NpcReleaseSetting.travelPauseInterval));
		if (UnityEngine.Random.value >= Mathf.Clamp01(ConfigManager.NpcReleaseSetting.travelPauseChance))
		{
			return false;
		}
		releaseTravelPauseRemaining = Mathf.Min(0.35f, SampleReleaseRange(ConfigManager.NpcReleaseSetting.travelPauseDuration));
		if (releaseTravelPauseRemaining <= 0f)
		{
			return false;
		}
		releaseTravelPauseCount++;
		agent.isStopped = true;
		ApplyAnimationState();
		return true;
	}

	private bool TryBeginReleaseArrival()
	{
		if (!HumanReleaseActive || !ReleaseSettings.enabled || releaseArrivalAttempted || humanReleaseStage != HumanReleaseStage.ReleasedReturning)
		{
			return false;
		}
		releaseArrivalAttempted = true;
		float num = Mathf.Max(0f, ConfigManager.NpcReleaseSetting.maxArrivalDuration);
		if (num <= 0f || UnityEngine.Random.value < Mathf.Clamp01(ConfigManager.NpcReleaseSetting.arrivalDirectSitChance))
		{
			return false;
		}
		Unit unit = FindReleaseOtherStudent();
		ReleaseLookTarget releaseLookTarget = ((ReleaseTeacherValid && (unit == null || UnityEngine.Random.value < Mathf.Clamp01(ConfigManager.NpcReleaseSetting.arrivalTeacherLookChance))) ? ReleaseLookTarget.Teacher : ((unit != null) ? ReleaseLookTarget.Student : ReleaseLookTarget.None));
		bool flag = UnityEngine.Random.value < Mathf.Clamp01(ConfigManager.NpcReleaseSetting.arrivalStepChance);
		releaseArrivalLookRemaining = ((releaseLookTarget != ReleaseLookTarget.None) ? SampleReleaseRange(ConfigManager.NpcReleaseSetting.arrivalTeacherDuration) : 0f);
		releaseArrivalHesitationRemaining = ((UnityEngine.Random.value < Mathf.Clamp01(ConfigManager.NpcReleaseSetting.arrivalHesitationChance)) ? SampleReleaseRange(ConfigManager.NpcReleaseSetting.arrivalHesitationDuration) : 0f);
		if (!flag && releaseArrivalLookRemaining <= 0f && releaseArrivalHesitationRemaining <= 0f)
		{
			return false;
		}
		StopAgent();
		releaseArrivalStepActive = flag && TryReleaseShortStep(ConfigManager.NpcReleaseSetting.arrivalStepDuration, ConfigManager.NpcReleaseSetting.arrivalStepDistance, out releaseArrivalStepRemaining);
		if (!releaseArrivalStepActive && releaseArrivalLookRemaining <= 0f && releaseArrivalHesitationRemaining <= 0f)
		{
			return false;
		}
		humanReleaseStage = HumanReleaseStage.ReleasedArrival;
		releasePhaseRemaining = num;
		releaseArrivalElapsed = 0f;
		releaseArrivalReturningView = false;
		if (releaseLookTarget != ReleaseLookTarget.None)
		{
			BeginReleaseLook(releaseLookTarget, unit);
		}
		else
		{
			EndReleaseLook();
		}
		ApplyAnimationState();
		return true;
	}

	private bool UpdateReleaseArrival(float dt)
	{
		releaseArrivalElapsed += dt;
		releasePhaseRemaining -= dt;
		releaseArrivalHesitationRemaining -= dt;
		releaseArrivalStepRemaining -= dt;
		bool num = agent != null && agent.enabled && agent.isOnNavMesh;
		bool flag = TargetChair != null && TargetChair.IsActive && TargetChair.sitPosTrans != null && !TargetChair.isSitted;
		if (!num || !flag || releasePhaseRemaining <= 0f || releaseArrivalElapsed >= Mathf.Max(0f, ConfigManager.NpcReleaseSetting.maxArrivalDuration))
		{
			return FinishReleaseArrival();
		}
		if (releaseArrivalStepActive && (releaseArrivalStepRemaining <= 0f || agent.isOnOffMeshLink || (!agent.pathPending && (!agent.hasPath || agent.pathStatus != NavMeshPathStatus.PathComplete || Vector3.ProjectOnPlane(base.owner.Position - releaseStepTarget, Vector3.up).sqrMagnitude <= 0.0144f))))
		{
			releaseArrivalStepActive = false;
			StopAgent();
		}
		if (releaseArrivalReturningView)
		{
			if (!ReleaseLookActive || releaseLookSettled)
			{
				return FinishReleaseArrival();
			}
		}
		else
		{
			if (!ReleaseLookActive)
			{
				releaseArrivalLookRemaining = 0f;
			}
			else if (releaseLookSettled || releaseLookElapsed >= Mathf.Max(0.1f, ConfigManager.NpcLookSetting.lookMaxTurnTime))
			{
				releaseArrivalLookRemaining -= dt;
			}
			if (!releaseArrivalStepActive && releaseArrivalHesitationRemaining <= 0f && releaseArrivalLookRemaining <= 0f)
			{
				releaseArrivalReturningView = true;
				BeginReleaseLook(ReleaseLookTarget.Seat);
			}
		}
		ApplyAnimationState();
		return true;
	}

	private bool FinishReleaseArrival()
	{
		releaseArrivalStepActive = false;
		EndReleaseLook();
		releaseGazeRemaining = Mathf.Max(0.5f, SampleReleaseRange(ConfigManager.NpcLookSetting.gazeInterval));
		StopAgent();
		return BeginNormalSeatReturn();
	}

	private void RestoreReleaseBodyRotation()
	{
		if (releaseBodyRotationControlled && agent != null)
		{
			agent.updateRotation = releaseAgentUpdateRotation;
		}
		releaseBodyRotationControlled = false;
	}

	public override void OnResetData()
	{
		base.OnResetData();
		EndWanderArrivalTurn();
		EndFakeBell();
		ClearReleaseDelay();
		StopAgent();
		ResetNavigationProgress();
	}

	private void ClearReleaseDelay()
	{
		if (fakeBellSitWaiting)
		{
			EndReleaseLook();
		}
		fakeBellArrivalPending = false;
		fakeBellSitWaiting = false;
		bool humanReleaseActive = HumanReleaseActive;
		humanReleaseStage = HumanReleaseStage.None;
		releaseNormalNavigationStarted = false;
		releaseHeadControlActive = false;
		ResetReleaseLookController();
		releaseTeacher = null;
		releaseArrivalStepActive = false;
		releasePreparationMoving = false;
		releasePreparationMoveAttempts = 0;
		if (releaseTravelPauseRemaining > 0f && agent != null && agent.enabled && agent.isOnNavMesh)
		{
			agent.isStopped = false;
		}
		releaseTravelPauseRemaining = 0f;
		RestoreReleaseBodyRotation();
		if (releaseAngularSpeedSaved && agent != null)
		{
			agent.angularSpeed = releaseOriginalAngularSpeed;
		}
		releaseAngularSpeedSaved = false;
		if (humanReleaseActive)
		{
			ResetHeadForMovement();
		}
	}

	private void ResetReleaseLookController()
	{
		releaseLookTarget = ReleaseLookTarget.None;
		releaseLookStudent = null;
		releaseSeatLookPending = true;
		releaseLookSettled = false;
		releaseLookElapsed = 0f;
		releaseViewVelocity = Vector2.zero;
		releaseArrivalReturningView = false;
		ResetReleaseMouseInput();
	}

	private void ResetReleaseMouseInput()
	{
		releaseMouseSampleRemaining = 0f;
		releaseMousePauseRemaining = 0f;
		releaseMousePauseCount = 0;
		releaseMouseSpeed = Vector2.one;
		releaseMouseAimError = Vector2.zero;
	}

	private bool UpdateReleaseMouseInput(float dt)
	{
		if (!ReleaseSettings.mouseInputEnabled)
		{
			ResetReleaseMouseInput();
			return false;
		}
		if (releaseMousePauseRemaining > 0f)
		{
			releaseMousePauseRemaining = Mathf.Max(0f, releaseMousePauseRemaining - dt);
			if (releaseMousePauseRemaining > 0f)
			{
				return true;
			}
			releaseMouseSampleRemaining = 0f;
		}
		releaseMouseSampleRemaining -= dt;
		if (releaseMouseSampleRemaining > 0f)
		{
			return false;
		}
		releaseMouseSampleRemaining = Mathf.Max(0.02f, SampleReleaseRange(ConfigManager.NpcLookSetting.mouseInputInterval));
		releaseMouseSpeed = new Vector2(Mathf.Max(0.1f, SampleReleaseRange(ConfigManager.NpcLookSetting.mouseSpeedVariation)), Mathf.Max(0.1f, SampleReleaseRange(ConfigManager.NpcLookSetting.mouseSpeedVariation)));
		releaseMouseAimError = new Vector2(UnityEngine.Random.Range(-1f, 1f) * Mathf.Clamp(ConfigManager.NpcLookSetting.mouseAimJitter.x, 0f, 3f), UnityEngine.Random.Range(-1f, 1f) * Mathf.Clamp(ConfigManager.NpcLookSetting.mouseAimJitter.y, 0f, 3f));
		if (!releaseLookSettled && releaseViewVelocity.sqrMagnitude > 400f && releaseMousePauseCount < Mathf.Clamp(ConfigManager.NpcLookSetting.mouseMaxPauses, 0, 4) && UnityEngine.Random.value < Mathf.Clamp01(ConfigManager.NpcLookSetting.mousePauseChance))
		{
			float num = Mathf.Min(0.12f, SampleReleaseRange(ConfigManager.NpcLookSetting.mousePauseDuration));
			if (num > 0f)
			{
				releaseMousePauseCount++;
				releaseMousePauseRemaining = num;
				releaseViewVelocity = Vector2.zero;
				return true;
			}
		}
		return false;
	}

	private Unit FindReleaseOtherStudent()
	{
		if (!MonoSingletonT<UnitManager>.IsSingletonActive() || MonoSingletonT<UnitManager>.Instance.unitsDict == null)
		{
			return null;
		}
		float num = Mathf.Max(0f, ConfigManager.NpcReleaseSetting.arrivalOtherLookDistance);
		Unit result = null;
		int num2 = 0;
		foreach (Unit npcCharacter in MonoSingletonT<UnitManager>.Instance.NpcCharacters)
		{
			if (npcCharacter != null && npcCharacter != base.owner && npcCharacter.isActived && !npcCharacter.IsDead && npcCharacter.IsStudent && !(npcCharacter.transform == null) && !((npcCharacter.Position - base.owner.Position).sqrMagnitude > num * num))
			{
				num2++;
				if (UnityEngine.Random.Range(0, num2) == 0)
				{
					result = npcCharacter;
				}
			}
		}
		return result;
	}

	private bool TryGetReleaseLookPoint(out Vector3 point)
	{
		point = default;
		switch (releaseLookTarget)
		{
		case ReleaseLookTarget.Point:
			point = releaseLookPoint;
			return true;
		case ReleaseLookTarget.Teacher:
		{
			if (!ReleaseTeacherValid)
			{
				return false;
			}
			Transform partRoot2 = releaseTeacher.GetPartRoot(EUnitPartType.HeadPosition);
			point = ((partRoot2 != null) ? partRoot2.position : (releaseTeacher.Position + Vector3.up * releaseLookEyeHeight));
			return true;
		}
		case ReleaseLookTarget.Student:
		{
			if (releaseLookStudent == null || !releaseLookStudent.isActived || releaseLookStudent.IsDead || releaseLookStudent.transform == null)
			{
				return false;
			}
			Transform partRoot = releaseLookStudent.GetPartRoot(EUnitPartType.HeadPosition);
			point = ((partRoot != null) ? partRoot.position : (releaseLookStudent.Position + Vector3.up * releaseLookEyeHeight));
			return true;
		}
		case ReleaseLookTarget.Seat:
			if (TargetChair == null || !TargetChair.IsActive || TargetChair.sitPosTrans == null)
			{
				return false;
			}
			point = TargetChair.sitPosTrans.position + Vector3.up * 0.7f;
			return true;
		default:
			return false;
		}
	}

	private void BeginReleaseLook(ReleaseLookTarget target, Unit student = null)
	{
		bool num = ReleaseLookActive && releaseHeadControlActive;
		releaseLookTarget = target;
		if (target == ReleaseLookTarget.Seat)
		{
			releaseSeatLookPending = false;
		}
		releaseLookStudent = student;
		releaseLookElapsed = 0f;
		releaseLookSettled = false;
		releaseLookTargetYawReady = false;
		releaseLookBaseSpeed = Mathf.Max(1f, SampleReleaseRange(ConfigManager.NpcLookSetting.lookTurnSpeed));
		releaseLookAcceleration = Mathf.Max(1f, SampleReleaseRange(ConfigManager.NpcLookSetting.lookAcceleration));
		releaseLookDeceleration = Mathf.Max(1f, SampleReleaseRange(ConfigManager.NpcLookSetting.lookDeceleration));
		releaseLookStrokeDistance = Vector2.zero;
		releaseLookRampDuration = Mathf.Max(0.02f, SampleReleaseRange(ConfigManager.NpcLookSetting.lookStartRampDuration));
		releaseTurnIntensity = Mathf.Max(0.1f, SampleReleaseRange(ConfigManager.NpcLookSetting.turnIntensity));
		releaseFluctuationTimer = 0f;
		ResetReleaseMouseInput();
		Transform partRoot = base.owner.GetPartRoot(EUnitPartType.HeadPosition);
		releaseLookEyeHeight = ((partRoot != null) ? Mathf.Clamp(partRoot.position.y - base.owner.Position.y, 0.5f, 2.5f) : 1.4f);
		if (!num)
		{
			float num2 = Mathf.Clamp(ConfigManager.NpcLookSetting.headMaxYaw, 0f, 25f);
			releaseHeadAngles = new Vector2(Mathf.Clamp(Mathf.DeltaAngle(DefaultHeadLocalEulerAngles.y, currentHeadLocalEulerAngles.y), 0f - num2, num2), Mathf.DeltaAngle(DefaultHeadLocalEulerAngles.x, currentHeadLocalEulerAngles.x));
			releaseViewAngles = new Vector2(base.owner.transform.eulerAngles.y + releaseHeadAngles.x, releaseHeadAngles.y);
			releaseViewVelocity = Vector2.zero;
			releaseGazeError = Vector2.zero;
			releaseFluctuation = (releaseFluctuationTarget = 1f);
		}
		releaseHeadVelocity = Vector2.zero;
		releaseHeadControlActive = true;
		CancelHeadReset();
	}

	private void EndReleaseLook()
	{
		releaseLookTarget = ReleaseLookTarget.None;
		releaseLookStudent = null;
		ResetReleaseMouseInput();
		RestoreReleaseBodyRotation();
		if (releaseHeadControlActive)
		{
			releaseHeadControlActive = false;
			RequestHeadReset(Mathf.Max(1f, ConfigManager.NpcLookSetting.headTurnSpeed) * ReleaseLookSensitivity);
		}
	}

	private void UpdateHumanReleaseLook(float dt)
	{
		if (dt <= 0f)
		{
			return;
		}
		if (humanReleaseStage == HumanReleaseStage.ReleasedReturning)
		{
			if (ReleaseLookActive || releaseHeadControlActive || releaseBodyRotationControlled)
			{
				EndReleaseLook();
			}
			return;
		}
		if (humanReleaseStage != HumanReleaseStage.ReleasedArrival)
		{
			if (!ReleaseLookActive || releaseLookSettled || releaseLookElapsed >= Mathf.Max(0.1f, ConfigManager.NpcLookSetting.lookMaxTurnTime))
			{
				releaseGazeRemaining -= dt;
			}
			if (releaseGazeRemaining <= 0f)
			{
				if (releasePreparationLookPending && ReleaseTeacherValid)
				{
					releasePreparationLookPending = false;
					BeginReleaseLook(ReleaseLookTarget.Teacher);
					releaseGazeRemaining = SampleReleaseRange(ConfigManager.NpcLookSetting.teacherObserveDuration);
				}
				else if (releaseSeatLookPending && TargetChair?.sitPosTrans != null)
				{
					releasePreparationLookPending = false;
					releaseSeatLookPending = false;
					BeginReleaseLook(ReleaseLookTarget.Seat);
					releaseGazeRemaining = SampleReleaseRange(ConfigManager.NpcReleaseSetting.releaseSeatLookDuration);
				}
				else
				{
					EndReleaseLook();
					releaseGazeRemaining = Mathf.Max(0.1f, SampleReleaseRange(ConfigManager.NpcLookSetting.gazeInterval));
				}
			}
		}
		UpdateReleaseLookMotion(dt);
	}

	private void UpdateReleaseLookMotion(float dt)
	{
		if (dt <= 0f || !ReleaseLookActive)
		{
			return;
		}
		releaseLookElapsed += dt;
		if (!TryGetReleaseLookPoint(out var point))
		{
			EndReleaseLook();
			releaseGazeRemaining = 0f;
			return;
		}
		if (agent == null || !agent.enabled || !agent.isOnNavMesh || agent.isOnOffMeshLink || crossingLink)
		{
			RestoreReleaseBodyRotation();
			if (releaseHeadControlActive)
			{
				releaseHeadControlActive = false;
				RequestHeadReset(Mathf.Max(1f, ConfigManager.NpcLookSetting.headTurnSpeed));
			}
			return;
		}
		if (!releaseHeadControlActive)
		{
			releaseViewAngles.x = base.owner.transform.eulerAngles.y;
			releaseViewVelocity = Vector2.zero;
			releaseLookTargetYawReady = false;
			releaseHeadControlActive = true;
			CancelHeadReset();
		}
		releaseFluctuationTimer -= dt;
		if (releaseFluctuationTimer <= 0f)
		{
			releaseFluctuationTimer = Mathf.Max(0.05f, SampleReleaseRange(ConfigManager.NpcLookSetting.turnFluctuationInterval));
			releaseFluctuationTarget = Mathf.Max(0.1f, SampleReleaseRange(ConfigManager.NpcLookSetting.turnFluctuationRange));
			releaseNoiseTarget = new Vector2(UnityEngine.Random.Range(-1f, 1f) * Mathf.Clamp(ConfigManager.NpcLookSetting.gazeYawError, 0f, 15f), UnityEngine.Random.Range(-1f, 1f) * Mathf.Clamp(ConfigManager.NpcLookSetting.gazePitchError, 0f, 10f));
		}
		releaseFluctuation = Mathf.Lerp(releaseFluctuation, releaseFluctuationTarget, 1f - Mathf.Exp((0f - dt) / Mathf.Max(0.02f, ConfigManager.NpcLookSetting.turnFluctuationSmoothTime)));
		releaseGazeError = Vector2.Lerp(releaseGazeError, releaseNoiseTarget, 1f - Mathf.Exp((0f - dt) / Mathf.Max(0.02f, ConfigManager.NpcLookSetting.lookNoiseSmoothTime)));
		bool flag = UpdateReleaseMouseInput(dt);
		float t = Mathf.Clamp01(releaseViewVelocity.magnitude / Mathf.Max(30f, releaseLookBaseSpeed * 0.4f));
		Vector2 vector5 = releaseMouseAimError * Mathf.Lerp(0.25f, 1f, t);
		Vector3 vector6 = point - (base.owner.Position + Vector3.up * releaseLookEyeHeight);
		float magnitude = new Vector2(vector6.x, vector6.z).magnitude;
		float target = ((magnitude > 0.2f) ? (Mathf.Atan2(vector6.x, vector6.z) * 57.29578f + releaseGazeError.x + vector5.x) : (releaseLookTargetYawReady ? releaseLookTargetYaw : releaseViewAngles.x));
		if (!releaseLookTargetYawReady)
		{
			releaseLookTargetYaw = releaseViewAngles.x + Mathf.DeltaAngle(releaseViewAngles.x, target);
			releaseLookTargetYawReady = true;
		}
		else
		{
			releaseLookTargetYaw += Mathf.DeltaAngle(releaseLookTargetYaw, target);
		}
		float num = Mathf.Clamp(ConfigManager.NpcLookSetting.headMaxPitch, 0f, 60f);
		float num2 = Mathf.Clamp((0f - Mathf.Atan2(vector6.y, magnitude)) * 57.29578f + releaseGazeError.y + vector5.y, 0f - num, num);
		float num3 = Mathf.Abs(releaseLookTargetYaw - releaseViewAngles.x);
		float num4 = Mathf.Abs(num2 - releaseViewAngles.y);
		if (releaseLookStrokeDistance.x <= 0f || num3 > releaseLookStrokeDistance.x * 1.5f)
		{
			releaseLookStrokeDistance.x = Mathf.Max(1f, num3);
		}
		if (releaseLookStrokeDistance.y <= 0f || num4 > releaseLookStrokeDistance.y * 1.5f)
		{
			releaseLookStrokeDistance.y = Mathf.Max(1f, num4);
		}
		float num5 = releaseLookBaseSpeed * ReleaseLookSensitivity * releaseFluctuation * Mathf.SmoothStep(0f, 1f, releaseLookElapsed / releaseLookRampDuration);
		if (!flag)
		{
			AdvanceReleaseLookAxis(ref releaseViewAngles.x, ref releaseViewVelocity.x, releaseLookTargetYaw, num5 * releaseMouseSpeed.x, releaseLookAcceleration, releaseLookDeceleration, dt, releaseLookStrokeDistance.x, ConfigManager.NpcLookSetting.lookSpeedPeakProgress, ConfigManager.NpcLookSetting.lookEdgeSpeedFactor);
			AdvanceReleaseLookAxis(ref releaseViewAngles.y, ref releaseViewVelocity.y, num2, num5 * 0.65f * releaseMouseSpeed.y, releaseLookAcceleration * 0.65f, releaseLookDeceleration * 0.65f, dt, releaseLookStrokeDistance.y, ConfigManager.NpcLookSetting.lookSpeedPeakProgress, ConfigManager.NpcLookSetting.lookEdgeSpeedFactor);
		}
		if (!releaseBodyRotationControlled)
		{
			releaseBodyRotationControlled = true;
			releaseAgentUpdateRotation = agent.updateRotation;
			agent.updateRotation = false;
		}
		float num6 = Mathf.Clamp(ConfigManager.NpcLookSetting.headMaxYaw, 0f, 25f);
		float current = Mathf.LerpAngle(base.owner.transform.eulerAngles.y, releaseViewAngles.x, 1f - Mathf.Exp((0f - dt) / Mathf.Max(0.02f, ConfigManager.NpcLookSetting.bodySmoothTime)));
		float num7 = Mathf.Clamp(Mathf.DeltaAngle(current, releaseViewAngles.x), 0f - num6, num6);
		current = releaseViewAngles.x - num7;
		base.owner.SetRotation(new Vector3(0f, current, 0f));
		Rigidbody rigidbody = base.owner.GetComponent<ForceComponent>()?.rigidBody;
		if (rigidbody != null)
		{
			rigidbody.rotation = Quaternion.Euler(0f, current, 0f);
		}
		float maxSpeed = Mathf.Max(1f, ConfigManager.NpcLookSetting.headTurnSpeed) * ReleaseLookSensitivity;
		float smoothTime = Mathf.Max(0.005f, ConfigManager.NpcLookSetting.headSmoothTime);
		releaseHeadAngles.x = Mathf.SmoothDamp(releaseHeadAngles.x, num7, ref releaseHeadVelocity.x, smoothTime, maxSpeed, dt);
		releaseHeadAngles.y = Mathf.SmoothDamp(releaseHeadAngles.y, releaseViewAngles.y, ref releaseHeadVelocity.y, smoothTime, maxSpeed, dt);
		SetHeadLocalEulerAngles(DefaultHeadLocalEulerAngles + new Vector3(releaseHeadAngles.y, releaseHeadAngles.x, 0f));
		float num8 = Mathf.Clamp(ConfigManager.NpcLookSetting.lookSettleTolerance, 1f, 15f);
		releaseLookSettled = !flag && Mathf.Abs(releaseLookTargetYaw - releaseViewAngles.x) <= num8 && Mathf.Abs(num2 - releaseViewAngles.y) <= num8 && Mathf.Abs(releaseViewVelocity.x) <= 25f && Mathf.Abs(releaseViewVelocity.y) <= 25f && Mathf.Abs(num7) <= num8;
	}

	private static void AdvanceReleaseLookAxis(ref float angle, ref float velocity, float target, float maxSpeed, float acceleration, float deceleration, float dt, float strokeDistance, float peakProgress, float edgeFactor)
	{
		float num = Mathf.Clamp(peakProgress, 0.08f, 0.6f);
		float num2 = Mathf.Clamp(edgeFactor, 0.02f, 0.3f);
		float num3 = Mathf.Max(1f, deceleration);
		float num4 = Mathf.Max(0f, dt);
		while (num4 > 0f)
		{
			float num5 = Mathf.Min(num4, 1f / 120f);
			num4 -= num5;
			float num6 = target - angle;
			float num7 = Mathf.Clamp01(1f - Mathf.Abs(num6) / Mathf.Max(1f, strokeDistance));
			float num8 = 1f - Mathf.Clamp01(num7 / num);
			float num9 = ((num7 < num) ? (num2 + (1f - num2) * (1f - num8 * num8 * num8)) : Mathf.SmoothStep(1f, num2, (num7 - num) / (1f - num)));
			float num10 = ((Mathf.Abs(num6) < 0.2f) ? 0f : (Mathf.Sign(num6) * Mathf.Min(Mathf.Max(1f, maxSpeed) * num9, Mathf.Sqrt(2f * num3 * Mathf.Abs(num6)))));
			bool flag = velocity * num10 < 0f || Mathf.Abs(num10) < Mathf.Abs(velocity);
			float num11 = velocity;
			velocity = Mathf.MoveTowards(velocity, num10, Mathf.Max(1f, flag ? num3 : acceleration) * num5);
			float num12 = (num11 + velocity) * 0.5f * num5;
			if (num12 * num6 > 0f && Mathf.Abs(num12) >= Mathf.Abs(num6))
			{
				angle = target;
				velocity = 0f;
			}
			else
			{
				angle += num12;
			}
		}
	}

	private void ClearPlaygroundRun()
	{
		runwayQuery?.Dispose();
		runwayQuery = null;
		checkedFloorPolygon = default;
		if (runwayRunning && agent != null)
		{
			agent.updateRotation = runwayPreviousRotation;
		}
		runwayPath = null;
		runwayLane = 0;
		runwayDistance = (runwayEndTime = (runwayBlockedTime = 0f));
		runwayRunning = (runwayAligned = false);
	}

	private IEnumerable<Vector3> RunwayEntrances()
	{
		TableSettingComponent setting = MonoSingletonT<ClassroomManager>.Instance.currentSetting;
		if (setting == null)
		{
			yield break;
		}
		NavMeshQueryFilter filter = new NavMeshQueryFilter
		{
			agentTypeID = agent.agentTypeID,
			areaMask = (agent.areaMask & playgroundArea.AreaMask)
		};
		for (int i = 0; i < setting.Playgrounds.Count; i++)
		{
			RunwayPathConfig path = setting.Playgrounds[i].RunwayPath;
			if (path == null || !path.isActiveAndEnabled || !path.IsValid)
			{
				continue;
			}
			int first = UnityEngine.Random.Range(0, path.laneCount);
			for (int attempt = 0; attempt < path.laneCount; attempt++)
			{
				int lane = (first + attempt) % path.laneCount;
				float nearestDistance = path.GetNearestDistance(lane, base.owner.Position);
				path.Evaluate(lane, nearestDistance, out var position, out var tangent);
				if (!playgroundArea.IsRunwayEntryOccupied(base.owner, position) && NavMesh.SamplePosition(position, out var hit, 0.3f, filter))
				{
					tangent = Vector3.ProjectOnPlane(hit.position - position, Vector3.up);
					if (!(tangent.sqrMagnitude > 0.01f))
					{
						runwayPath = path;
						runwayLane = lane;
						runwayDistance = nearestDistance;
						yield return hit.position;
						runwayPath = null;
					}
				}
			}
		}
	}

	private void BeginPlaygroundRun()
	{
		StopAgent();
		runwayPreviousRotation = agent.updateRotation;
		agent.updateRotation = false;
		runwayRunning = true;
		runwayAligned = false;
		runwayEndTime = 0f;
		runwayBlockedTime = 0f;
		checkedRunwayMask = 0;
		nextRunnerCheck = (nextBlockedStep = 0f);
		runnerSpeedFactor = 1f;
		walkingSpeed = 0f;
		ApplyAnimationState();
	}

	private void UpdatePlaygroundRun(float dt)
	{
		if (runwayPath == null || !runwayPath.isActiveAndEnabled || !runwayPath.IsValid || agent == null || !agent.enabled || !agent.isOnNavMesh || agent.isOnOffMeshLink)
		{
			WaitForNextPlaygroundDestination(arrived: false);
		}
		else if (runwayAligned && Time.time >= runwayEndTime)
		{
			WaitForNextPlaygroundDestination(arrived: true);
		}
		else
		{
			if (dt <= 0f)
			{
				return;
			}
			if (!(Time.time < nextBlockedStep))
			{
				using (RunwayStepMarker.Auto())
				{
					Vector3 position = base.owner.Position;
					Vector3 tangent = runwayTangent;
					if (!runwayAligned)
					{
						runwayPath.Evaluate(runwayLane, runwayDistance, out position, out tangent);
					}
					if (Time.time >= nextRunnerCheck)
					{
						nextRunnerCheck = Time.time + 0.1f + (float)(base.owner.UID % 13) * 0.003f;
						runnerSpeedFactor = playgroundArea.GetRunnerSpeedFactor(base.owner, tangent);
					}
					float num = Mathf.Max(0f, agent.speed) * runnerSpeedFactor;
					float num2 = runwayDistance + num * dt;
					Vector3 position2;
					if (runwayAligned && num > 0.01f)
					{
						runwayPath.Evaluate(runwayLane, num2, out position2, out tangent);
					}
					else
					{
						position2 = Vector3.MoveTowards(base.owner.Position, position, num * dt);
					}
					NavMeshQueryFilter filter = new NavMeshQueryFilter
					{
						agentTypeID = agent.agentTypeID,
						areaMask = (agent.areaMask & playgroundArea.AreaMask)
					};
					float height = position2.y;
					bool flag = num > 0.01f && TryGetRunwayFloor(agent.nextPosition, position2, num2, tangent, filter, out height);
					Vector3 vector5 = position2 - base.owner.Position;
					vector5.y = 0f;
					if (flag && vector5.sqrMagnitude > 1E-06f)
					{
						int num3 = Physics.SphereCastNonAlloc(base.owner.Position + Vector3.up * 0.5f, Mathf.Max(0.1f, agent.radius), vector5.normalized, runwayObstacles, vector5.magnitude, -5, QueryTriggerInteraction.Ignore);
						for (int i = 0; i < num3; i++)
						{
							if (!runwayObstacles[i].transform.IsChildOf(base.owner.transform))
							{
								flag = false;
								break;
							}
						}
					}
					if (!flag && num > 0.01f)
					{
						nextBlockedStep = Time.time + 0.1f;
					}
					Vector3 position3 = base.owner.Position;
					if (flag && num > 0.01f)
					{
						position2.y = height;
						agent.Move(position2 - agent.nextPosition);
						base.owner.SetPosition(agent.nextPosition);
						runwayTangent = tangent;
						TurnBodyTowards(Quaternion.LookRotation(tangent), navigationTurnSpeed, dt);
					}
					bool flag2 = walkingSpeed > 0.01f;
					walkingSpeed = Vector3.ProjectOnPlane(base.owner.Position - position3, Vector3.up).magnitude / dt;
					if (walkingSpeed > 0.01f)
					{
						runwayBlockedTime = 0f;
						if (runwayAligned)
						{
							runwayDistance = Mathf.Repeat(num2, runwayPath.GetLaneLengthUnchecked(runwayLane));
						}
					}
					else
					{
						runwayBlockedTime += dt;
					}
					if (!runwayAligned && Vector3.ProjectOnPlane(base.owner.Position - position, Vector3.up).sqrMagnitude < 0.0025000002f)
					{
						runwayAligned = true;
						runwayTangent = tangent;
						runwayEndTime = Time.time + ((behaviorPool != null) ? behaviorPool.GetPlaygroundRunDuration() : UnityEngine.Random.Range(15f, 30f));
					}
					if (runwayBlockedTime >= 3f || (runwayAligned && Vector3.ProjectOnPlane(base.owner.Position - position2, Vector3.up).sqrMagnitude > 0.09f))
					{
						WaitForNextPlaygroundDestination(arrived: false);
					}
					else if (flag2 != walkingSpeed > 0.01f || !animationInitialized)
					{
						ApplyAnimationState();
					}
					return;
				}
			}
			runwayBlockedTime += dt;
			if (runwayBlockedTime >= 3f)
			{
				WaitForNextPlaygroundDestination(arrived: false);
			}
		}
	}

	private bool TryGetRunwayFloor(Vector3 start, Vector3 desired, float distance, Vector3 forward, NavMeshQueryFilter filter, out float height)
	{
		bool flag = runwayAligned && Time.time < checkedRunwayUntil && checkedRunwayMask == filter.areaMask && IsOnCheckedSegment(start);
		height = checkedRunwayEnd.y;
		if (flag && !checkedFloorPolygon.IsNull() && desired.y == checkedLaneHeight && runwayPath.IsStraightAhead(runwayLane, distance, 0f) && IsOnCheckedSegment(new Vector3(desired.x, height, desired.z)))
		{
			if (runwayQuery.Value.IsValid(checkedFloorPolygon))
			{
				return true;
			}
			flag = false;
		}
		if (!NavMesh.SamplePosition(desired, out var hit, 0.2f, filter) || Vector3.ProjectOnPlane(hit.position - desired, Vector3.up).sqrMagnitude > 0.01f)
		{
			return false;
		}
		Vector3 position = hit.position;
		height = position.y;
		if (flag && IsOnCheckedSegment(position))
		{
			return true;
		}
		checkedRunwayMask = 0;
		checkedFloorPolygon = default;
		NavMeshHit hit2;
		if (runwayAligned && runwayPath.IsStraightAhead(runwayLane, distance, 0.5f))
		{
			NavMeshQuery valueOrDefault = runwayQuery.GetValueOrDefault();
			if (!runwayQuery.HasValue)
			{
				valueOrDefault = new NavMeshQuery(NavMeshWorld.GetDefaultWorld(), Allocator.Persistent);
				runwayQuery = valueOrDefault;
			}
			NavMeshQuery value = runwayQuery.Value;
			Vector3 vector5 = position + forward * 0.5f;
			NavMeshLocation location = value.MapLocation(vector5, Vector3.one * 0.2f, filter.agentTypeID, filter.areaMask);
			if (!location.polygon.IsNull() && (location.position - vector5).sqrMagnitude < 0.0001f && !NavMesh.Raycast(start, location.position, out hit2, filter))
			{
				checkedRunwayStart = start;
				checkedRunwayEnd = location.position;
				checkedRunwayMask = filter.areaMask;
				checkedRunwayUntil = Time.time + 0.15f;
				if (IsOnCheckedSegment(position))
				{
					if (Mathf.Abs(start.y - height) < 0.0001f && Mathf.Abs(location.position.y - height) < 0.0001f && Mathf.Abs(desired.y - height) < 0.2f)
					{
						NavMeshLocation navMeshLocation = value.MoveLocation(location, start, filter.areaMask);
						if (navMeshLocation.polygon == location.polygon && (navMeshLocation.position - start).sqrMagnitude < 1E-06f)
						{
							checkedFloorPolygon = location.polygon;
							checkedLaneHeight = desired.y;
						}
					}
					return true;
				}
			}
		}
		return !NavMesh.Raycast(start, position, out hit2, filter);
	}

	private bool IsOnCheckedSegment(Vector3 point)
	{
		Vector3 vector5 = checkedRunwayEnd - checkedRunwayStart;
		Vector3 vector6 = point - checkedRunwayStart;
		float num = Vector3.Dot(vector6, vector5);
		float sqrMagnitude = vector5.sqrMagnitude;
		if (sqrMagnitude > 0f && num >= 0f && num <= sqrMagnitude)
		{
			return (vector6 - vector5 * (num / sqrMagnitude)).sqrMagnitude < 1E-06f;
		}
		return false;
	}
}
