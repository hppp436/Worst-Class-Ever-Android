using Mirror;

public struct TrickCountChangeMessageResponse_S2C : NetworkMessage
{
	public ulong unitUID;

	public float changedCount;

	public bool playgroundMusic;
}
