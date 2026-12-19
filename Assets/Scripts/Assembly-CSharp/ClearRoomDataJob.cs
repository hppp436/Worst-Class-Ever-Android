using System;
using Cysharp.Threading.Tasks;
using Mirror;
using UnityEngine;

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
		try
		{
			if (MonoSingletonT<SceneManager>.Instance.CurrentScene != null)
			{
				bool netActive = MonoSingletonT<NetManager>.IsSingletonActive() && (NetworkClient.active || NetworkServer.active);
				if (netActive)
				{
					try
					{
						await MonoSingletonT<NetManager>.Instance.Clear(base.CancellationToken);
					}
					catch (OperationCanceledException)
					{
						throw;
					}
					catch (Exception e)
					{
						Debug.LogWarning("[Port] 清理网络状态失败（继续加载）: " + e);
					}
				}
				base.CancellationToken.ThrowIfCancellationRequested();
				try
				{
					MonoSingletonT<UnitManager>.Instance?.ClearRoomState();
				}
				catch (Exception e)
				{
					Debug.LogWarning("[Port] 清理实体状态失败（继续加载）: " + e);
				}
				try
				{
					SingletonT<RoomRuleDataManager>.Instance.ClearRoomData();
				}
				catch (Exception e)
				{
					Debug.LogWarning("[Port] 清理房间规则失败（继续加载）: " + e);
				}
				try
				{
					SingletonT<AppFacade>.Destroy();
				}
				catch (Exception e)
				{
					Debug.LogWarning("[Port] 重置 AppFacade 失败（继续加载）: " + e);
				}
			}
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception e)
		{
			Debug.LogWarning("[Port] 登录前清理异常（继续加载）: " + e);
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
