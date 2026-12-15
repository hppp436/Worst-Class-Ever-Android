using Mirror;

public struct ElevatorState_S2C : NetworkMessage
{
	public ulong unitUID;

	public ElevatorState state;

	public bool hasSelection;

	public ElevatorButtonType selectedButtonType;

	public float rideRemaining;

	public float rideStartDuration;

	public float rideRunningDuration;

	public float rideStopDuration;

	public int rideDirection;
}
