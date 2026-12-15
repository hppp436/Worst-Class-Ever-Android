using Steamworks;
using UnityEngine;
using UnityEngine.UI;

public class UIClassFinishView : UIWindow
{
	[SerializeField]
	private GameObject teacherWinNode;

	[SerializeField]
	private Text teacherWinSummary;

	[SerializeField]
	private GameObject studentWinNode;

	[SerializeField]
	private UILableListCtrl playerScoreList;

	[SerializeField]
	private Text trickScoreTotal;

	[SerializeField]
	private Text catchScoreTotal;

	[SerializeField]
	[Tooltip("打开游戏的 Steam 商店页面，供玩家添加至愿望单")]
	private Button mWYDBtn;

	protected override void Initialize()
	{
		base.Initialize();
		base.m_WindowType = EUIWindowType.ClassFinish;
		base.m_CanvasOrder = ECanvasOrderType.Menu;
	}

	protected override void OnActive(IUIParam param)
	{
		base.OnActive(param);
		mWYDBtn.AddCallback(OnWYDBtnClick);
		MonoSingletonT<UnitManager>.Instance.localPlayer?.GetComponent<InputComponent>()?.ForceStopMove();
		if (!(param is UIClassFinishData uIClassFinishData))
		{
			return;
		}
		teacherWinNode.SafeSetActive(uIClassFinishData.isTeacherWin);
		studentWinNode.SafeSetActive(!uIClassFinishData.isTeacherWin);
		if (teacherWinSummary != null)
		{
			teacherWinSummary.SetLocalizedContent((uIClassFinishData.studentCount > 0 && uIClassFinishData.teacherScore == uIClassFinishData.studentCount) ? SingletonT<LocalizationMgr>.Instance.GetText("UI_ClassFinish_AllStudentsCaught") : SingletonT<LocalizationMgr>.Instance.GetText("UI_ClassFinish_ClassTimeEnded"));
		}
		trickScoreTotal.text = $"{uIClassFinishData.studentScore:F0}/{uIClassFinishData.studentTargetScore:F0}";
		catchScoreTotal.text = $"{uIClassFinishData.teacherScore}/{uIClassFinishData.studentCount}";
		ClearPlayerAvatars();
		for (int i = 0; i < uIClassFinishData.playerScores.Count; i++)
		{
			playerScoreList.GetCtrlByIdx(i);
		}
		for (int j = 0; j < uIClassFinishData.playerScores.Count; j++)
		{
			ClassFinishPlayerScore classFinishPlayerScore = uIClassFinishData.playerScores[j];
			UIFinishPlayerCellItem uIFinishPlayerCellItem = playerScoreList.GetCtrlByIdx(j) as UIFinishPlayerCellItem;
			if (!(uIFinishPlayerCellItem == null))
			{
				uIFinishPlayerCellItem.SafeSetActive(active: true);
				uIFinishPlayerCellItem.SetUID(classFinishPlayerScore.uid);
				uIFinishPlayerCellItem.SetSelect(classFinishPlayerScore.uid == MonoSingletonT<UnitManager>.Instance.localPlayerUID);
				uIFinishPlayerCellItem.SetName(classFinishPlayerScore.playerName + (classFinishPlayerScore.isTeacher ? SingletonT<LocalizationMgr>.Instance.GetText("UI_ClassFinish_TeacherSuffix") : SingletonT<LocalizationMgr>.Instance.GetText("UI_ClassFinish_StudentSuffix")));
				uIFinishPlayerCellItem.SetScore(classFinishPlayerScore.score, classFinishPlayerScore.isTeacher);
				uIFinishPlayerCellItem.SetSteamAvatar(classFinishPlayerScore.steamID);
			}
		}
		for (int k = uIClassFinishData.playerScores.Count; k < playerScoreList.m_Lables.Count; k++)
		{
			playerScoreList.m_Lables[k].SafeSetActive(active: false);
		}
		if (MonoSingletonT<UnitManager>.Instance.localPlayer != null)
		{
			AudioEvents eventName = (((MonoSingletonT<UnitManager>.Instance.localPlayer.IsTeacher && uIClassFinishData.isTeacherWin) || (MonoSingletonT<UnitManager>.Instance.localPlayer.IsStudent && !uIClassFinishData.isTeacherWin)) ? AudioEvents.sfx_Success_sfx : AudioEvents.sfx_Failure_sfx);
			MonoSingletonT<AudioManager>.Instance.PlayOneShot(eventName);
		}
	}

	protected override void OnPassive()
	{
		ClearPlayerAvatars();
		mWYDBtn.RemoveCallback(OnWYDBtnClick);
		base.OnPassive();
	}

	protected override void OnRecycle()
	{
		ClearPlayerAvatars();
		base.OnRecycle();
	}

	private void ClearPlayerAvatars()
	{
		if (playerScoreList == null)
		{
			return;
		}
		foreach (UILableCtrl lable in playerScoreList.m_Lables)
		{
			if (lable is UIFinishPlayerCellItem uIFinishPlayerCellItem)
			{
				uIFinishPlayerCellItem.ClearSteamAvatar();
			}
		}
	}

	public void OnClickConfirm()
	{
		CloseWindow();
	}

	private void OnWYDBtnClick()
	{
		if (SteamManager.Initialized && SteamUtils.IsOverlayEnabled())
		{
			SteamFriends.ActivateGameOverlayToStore(ConstantDefine.STEAM_APPID, EOverlayToStoreFlag.k_EOverlayToStoreFlag_None);
		}
		else
		{
			Application.OpenURL($"https://store.steampowered.com/app/{ConstantDefine.STEAM_APPID.m_AppId}/");
		}
	}
}
