using Cysharp.Threading.Tasks;

public class ClearRoomDataJob : SceneJob
{
	public ClearRoomDataJob(int percentage)
		: base(percentage)
	{
	}

	public override void Start(SceneData data)
	{
		RunAsync(ClearData()).Forget();
	}

	private async UniTask ClearData()
	{
		mProgress = 0f;
		if (MonoSingletonT<SceneManager>.Instance.CurrentScene != null)
		{
			if (MonoSingletonT<NetManager>.IsSingletonActive())
			{
				await MonoSingletonT<NetManager>.Instance.Clear(base.CancellationToken);
			}
			base.CancellationToken.ThrowIfCancellationRequested();
			MonoSingletonT<UnitManager>.Instance?.ClearRoomState();
			SingletonT<RoomRuleDataManager>.Instance.ClearRoomData();
			SingletonT<AppFacade>.Destroy();
		}
		mProgress = 1f;
	}

	public override void Finish()
	{
	}

	public override void Update()
	{
	}
}
