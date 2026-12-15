using Cinemachine;
using UnityEngine;

public class CameraCtr : MonoBehaviour
{
	public Transform mousePos;

	[SerializeField]
	private Camera mMainCamera;

	[SerializeField]
	private CinemachineVirtualCamera mVirtualCamera;

	public Camera MainCamera => mMainCamera;

	public CinemachineVirtualCamera VirtualCamera => mVirtualCamera;

	private void Start()
	{
		Init();
	}

	private void Init()
	{
		SingletonT<SettingManager>.Instance.ApplyCameraAntiAliasing(mMainCamera);
		if (mVirtualCamera != null && !mVirtualCamera.TryGetComponent<SwayDanceCameraEffect>(out var _))
		{
			mVirtualCamera.gameObject.AddComponent<SwayDanceCameraEffect>();
		}
		SetTarget();
	}

	private void SetTarget()
	{
		Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
		if (localPlayer == null)
		{
			DebugUtil.LogE("[CameraCtr][SetTarget]localPlayer is nil");
			return;
		}
		CharacterObject characterObject = localPlayer.model as CharacterObject;
		if (characterObject == null || characterObject.TargetObj == null)
		{
			DebugUtil.LogE("[CameraCtr][SetTarget]playerModel is nil");
			return;
		}
		mVirtualCamera.Follow = characterObject.TargetObj.transform;
		localPlayer.GetComponent<CameraComponent>()?.ReBindCamera(MainCamera, VirtualCamera);
	}
}
