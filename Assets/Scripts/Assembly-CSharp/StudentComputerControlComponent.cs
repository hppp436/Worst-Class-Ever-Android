using UnityEngine;

public class StudentComputerControlComponent : UnitComponent
{
	public ComputerStationComponent currentComputer;

	public InputComponent inputComp;

	private Unit cachedSeat;

	private ulong cachedSeatUID;

	private int chairIndexVersion;

	private float _nextMoveTime;

	private int _computerEnteredFrame = -1;

	private int _computerAnimationIndex = -1;

	private float _computerAnimationTimeRemaining;

	private static readonly string[] ComputerAnimationParameters = new string[3] { "ComputerIdle2", "ComputerIdle3", "ComputerIdle4" };

	public override void OnUpdate(float iDt)
	{
		base.OnUpdate(iDt);
		if (base.IsActive && base.owner != null && base.owner.isLocalPlayer)
		{
			bool num = TryRefreshComputer(immediate: false);
			if (num)
			{
				UpdateComputerAnimation(iDt);
			}
			if (!num || !MonoSingletonT<InputManager>.Instance.CanUseItemInput)
			{
				currentComputer?.tetris?.SetSoftDrop(enabled: false);
				currentComputer?.breakout?.ClearInput();
			}
		}
	}

	public override void OnDisBindObj(ObjectModel obj)
	{
		ClearComputerState();
		base.OnDisBindObj(obj);
	}

	public override void OnResetData()
	{
		ClearComputerState();
		_nextMoveTime = 0f;
		base.OnResetData();
	}

	public override void OnActive()
	{
		base.OnActive();
		if (base.owner.isLocalPlayer)
		{
			MsgCenter.Register<eCmdType, eClickType, float>(100, GetCmdInput);
			MsgCenter.Register<eCmdType, float>(150, GetAxisInput);
		}
	}

	public override void OnPassive()
	{
		MsgCenter.UnRegister(100, this);
		MsgCenter.UnRegister(150, this);
		ClearComputerState();
		base.OnPassive();
	}

	private void GetCmdInput(eCmdType cmdType, eClickType clickType, float holdTime)
	{
		if (!TryRefreshComputer())
		{
			return;
		}
		if (cmdType == eCmdType.Jump && clickType == eClickType.Release && !MonoSingletonT<InputManager>.Instance.JumpStartedOnGamepad)
		{
			ClearComputerState();
		}
		else
		{
			if (clickType != eClickType.Down)
			{
				return;
			}
			switch (cmdType)
			{
			case eCmdType.Interect1:
			{
				if (_computerEnteredFrame == Time.frameCount)
				{
					return;
				}
				TargetComponent component = base.owner.GetComponent<TargetComponent>();
				if (component != null && component.HasItemInteractionTarget)
				{
					return;
				}
				if (currentComputer.IsGoldMinerForeground)
				{
					currentComputer.goldMiner?.Interact();
				}
				else if (currentComputer.IsBreakoutForeground)
				{
					currentComputer.breakout?.Launch();
				}
				else if (currentComputer.IsTetrisForeground)
				{
					TetrisComponent tetris = currentComputer.tetris;
					if (tetris != null && tetris.game.IsDead)
					{
						currentComputer.tetris.StartOrResume();
					}
					else
					{
						currentComputer.tetris?.RotateClockwise();
					}
				}
				else
				{
					currentComputer.OpenSelectedApp();
				}
				break;
			}
			case eCmdType.ThrowItem:
				currentComputer.tetris?.SetSoftDrop(enabled: false);
				currentComputer.breakout?.ClearInput();
				currentComputer.ShowDesktop();
				break;
			}
			UpdateComputerAnimation(0f);
		}
	}

	private void GetAxisInput(eCmdType cmdType, float value)
	{
		if (cmdType == eCmdType.MoveBack && value <= 0.5f)
		{
			currentComputer?.tetris?.SetSoftDrop(enabled: false);
		}
		if (!TryRefreshComputer(value != 0f))
		{
			currentComputer?.breakout?.ClearInput();
		}
		else
		{
			if (currentComputer.IsGoldMinerForeground)
			{
				return;
			}
			if (currentComputer.IsBreakoutForeground)
			{
				if (cmdType == eCmdType.MoveLeft || cmdType == eCmdType.MoveRight)
				{
					currentComputer.breakout?.SetMoveInput(cmdType == eCmdType.MoveLeft, value);
				}
			}
			else
			{
				if (value <= 0.5f)
				{
					return;
				}
				if (currentComputer.IsTetrisForeground && cmdType == eCmdType.MoveBack)
				{
					currentComputer.tetris?.SetSoftDrop(enabled: true);
				}
				else
				{
					if (Time.unscaledTime < _nextMoveTime)
					{
						return;
					}
					int num;
					int num2;
					switch (cmdType)
					{
					default:
						return;
					case eCmdType.MoveForward:
						num = -1;
						num2 = 0;
						break;
					case eCmdType.MoveBack:
						num = 1;
						num2 = 0;
						break;
					case eCmdType.MoveRight:
						num = 0;
						num2 = 1;
						break;
					case eCmdType.MoveLeft:
						num = 0;
						num2 = -1;
						break;
					}
					_nextMoveTime = Time.unscaledTime + 0.15f;
					if (currentComputer.IsSnakeForeground)
					{
						currentComputer.snake?.ChangeDirection(num2, -num);
					}
					else if (currentComputer.IsTetrisForeground)
					{
						if (num2 != 0)
						{
							currentComputer.tetris?.Move(num2);
						}
						else if (num < 0)
						{
							currentComputer.tetris?.RotateClockwise();
						}
					}
					else
					{
						currentComputer.MoveDesktopSelection(num, num2);
					}
				}
			}
		}
	}

	private bool TryRefreshComputer(bool immediate = true)
	{
		ClassroomManager instance = MonoSingletonT<ClassroomManager>.Instance;
		if (instance != null && instance.curState == EClassroomState.Prepare)
		{
			StopComputerAnimation();
			return false;
		}
		if (base.owner == null || !base.owner.isLocalPlayer || base.owner.CurState() != 100)
		{
			ClearComputerState();
			return false;
		}
		if (base.owner.IsStun)
		{
			StopComputerAnimation();
			return false;
		}
		Unit currentSitUnit = base.owner.currentSitUnit;
		ClassroomComputerManager instance2 = MonoSingletonT<ClassroomComputerManager>.Instance;
		ComputerStationComponent computerStationComponent = ((currentComputer != null && instance2 != null && currentSitUnit != null && currentSitUnit == cachedSeat && currentSitUnit.UID == cachedSeatUID && chairIndexVersion == instance2.ChairIndexVersion) ? currentComputer : instance2?.FindByChair(currentSitUnit?.GetComponent<ChairComponent>(), immediate));
		if (computerStationComponent == null)
		{
			ClearComputerState();
			return false;
		}
		if (currentComputer != computerStationComponent)
		{
			ClearComputerState();
			currentComputer = computerStationComponent;
			_computerEnteredFrame = Time.frameCount;
			currentComputer.SetSeatedPlayer(base.owner.UID);
			currentComputer.SetLocalRealtime(enabled: true);
		}
		else if (computerStationComponent.computerManager?.activeComputer != computerStationComponent)
		{
			currentComputer.SetLocalRealtime(enabled: true);
		}
		cachedSeat = currentSitUnit;
		cachedSeatUID = currentSitUnit.UID;
		chairIndexVersion = instance2.ChairIndexVersion;
		return true;
	}

	private void ClearComputerState()
	{
		cachedSeat = null;
		_computerEnteredFrame = -1;
		StopComputerAnimation();
		currentComputer?.tetris?.SetSoftDrop(enabled: false);
		currentComputer?.breakout?.ClearInput();
		if (currentComputer != null)
		{
			currentComputer.ShowDesktop();
			currentComputer.SetSeatedPlayer(0uL);
			currentComputer.SetLocalRealtime(enabled: false);
			currentComputer = null;
		}
	}

	private void UpdateComputerAnimation(float deltaTime)
	{
		if (base.owner == null || !base.owner.isLocalPlayer || currentComputer?.data == null || currentComputer.data.ForegroundAppID <= 0)
		{
			StopComputerAnimation();
			return;
		}
		AnimationComponent component = base.owner.GetComponent<AnimationComponent>();
		if (!(component?.animator == null))
		{
			_computerAnimationTimeRemaining -= deltaTime;
			if (_computerAnimationIndex < 0 || !(_computerAnimationTimeRemaining > 0f))
			{
				int computerAnimationIndex = _computerAnimationIndex;
				StopComputerAnimation();
				int num = ((computerAnimationIndex < 0) ? Random.Range(0, ComputerAnimationParameters.Length) : ((computerAnimationIndex + Random.Range(1, ComputerAnimationParameters.Length)) % ComputerAnimationParameters.Length));
				component.PlayAnimSync(ComputerAnimationParameters[num], ESyncAnimType.Bool, true.ToString());
				_computerAnimationIndex = num;
				_computerAnimationTimeRemaining = Random.Range(3f, 12f);
			}
		}
	}

	private void StopComputerAnimation()
	{
		if (_computerAnimationIndex >= 0 && base.owner != null && base.owner.isLocalPlayer)
		{
			base.owner.GetComponent<AnimationComponent>()?.PlayAnimSync(ComputerAnimationParameters[_computerAnimationIndex], ESyncAnimType.Bool, false.ToString());
		}
		_computerAnimationIndex = -1;
		_computerAnimationTimeRemaining = 0f;
	}

	public override void OnRecycle()
	{
		ClearComputerState();
		inputComp = null;
		_nextMoveTime = 0f;
		base.owner = null;
		base.OnRecycle();
	}
}
