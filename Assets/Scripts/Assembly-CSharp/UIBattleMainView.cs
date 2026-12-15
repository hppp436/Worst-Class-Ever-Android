using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class UIBattleMainView : UIWindow
{
	[SerializeField]
	[Tooltip("游戏中心点，打开表情轮盘时隐藏，关闭后恢复")]
	private Image mCenterPoint;

	[SerializeField]
	private Sprite drawingAimRing;

	private Vector2 centerPointSize;

	[SerializeField]
	private Image mHoldImageContainer;

	[SerializeField]
	private Image mHoldImage;

	public List<UISkillItem> mSkillItems = new List<UISkillItem>();

	public Transform skillContainer;

	public Transform energyContainer;

	public ImageEx energyFillImage;

	public Text EnergyCountText;

	public Image trickSlider;

	public Text trickText;

	[SerializeField]
	private Text trickGainText;

	[SerializeField]
	[Min(0.1f)]
	private float trickGainDuration = 1.5f;

	[SerializeField]
	[Min(1f)]
	private float trickGainPeakScale = 1.25f;

	[SerializeField]
	[Min(0.05f)]
	private float trickGainScaleDuration = 0.3f;

	private float trickGainRemaining;

	private float trickGainAmount;

	private float trickGainDisplayDuration;

	private bool trickGainIsMusic;

	private Sequence trickGainTween;

	private Sequence trickBarTween;

	private RectTransform trickBarRoot;

	private Vector2 trickBarBasePosition;

	private Vector3 trickBarBaseScale;

	public Transform countDownContainer;

	public Text countDownText;

	public GuideKeyItemPanel mGuideKeyItemPanel;

	[SerializeField]
	private ItemShortCutItemPanel mShortCutItemPanel;

	[SerializeField]
	private HudDurationPanel mDurationPanel;

	[SerializeField]
	private VoiceSpeakerPanel mVoiceSpeakerPanel;

	private float _interval;

	public Text caughtText;

	public UILableListCtrl rankListCtrl;

	public Transform rankContainer;

	[Header("正式上课后才显示的元素")]
	[Tooltip("课前隐藏（此时相关逻辑未生效），EClassroomState.Classing（打上课铃）时显示；配合 UIAppearAnimation 淡入")]
	[SerializeField]
	private Transform[] mClassingOnlyRoots;

	[SerializeField]
	private Text persistentTipText;

	[SerializeField]
	private Text shrinkPotionText;

	private int lastShrinkSeconds = -1;

	[SerializeField]
	[Range(0f, 0.3f)]
	private float tipScaleAmount = 0.06f;

	[SerializeField]
	[Min(0.1f)]
	private float tipPulseDuration = 1.2f;

	private string currentTipText;

	private float tipAnimationTime;

	private Canvas flashCanvas;

	private RawImage flashOverlay;

	private Texture2D flashBloomTexture;

	private RawImage inkOverlay;

	private Texture2D defaultInkTexture;

	private Texture2D balloonOverlayTexture;

	private int inkHitVersion = -1;

	protected override void Initialize()
	{
		base.Initialize();
		base.m_WindowType = EUIWindowType.BattleMain;
		base.m_CanvasOrder = ECanvasOrderType.HUD;
		if (mCenterPoint != null)
		{
			centerPointSize = mCenterPoint.rectTransform.sizeDelta;
		}
	}

	protected override void OnActive()
	{
		base.OnActive();
		AddEvent();
		OnHoldStateChanged(isHold: false, 0f);
		InitSkill();
		ResetUIState();
		lastShrinkSeconds = -1;
		if (shrinkPotionText != null)
		{
			shrinkPotionText.gameObject.SetActive(value: false);
		}
		mGuideKeyItemPanel.SetVisible(value: true);
		mShortCutItemPanel?.SetVisible(value: true);
		mDurationPanel?.SetVisible(value: true);
		mVoiceSpeakerPanel?.SetVisible(value: true);
		ClassroomNotify.OnEnterClassroomHud();
	}

	public void SetCenterPointVisible(bool visible)
	{
		if (mCenterPoint != null)
		{
			mCenterPoint.gameObject.SetActive(visible);
		}
	}

	internal void SetDrawingAim(Vector2? screenPoint, Vector2 screenDiameter = default(Vector2))
	{
		if (mCenterPoint == null)
		{
			return;
		}
		mCenterPoint.enabled = screenPoint.HasValue;
		if (!screenPoint.HasValue)
		{
			return;
		}
		RectTransform rectTransform = mCenterPoint.rectTransform;
		Canvas canvas = mCenterPoint.canvas;
		if (canvas == null)
		{
			return;
		}
		canvas = canvas.rootCanvas;
		Camera cam = ((canvas.renderMode == RenderMode.ScreenSpaceOverlay) ? null : canvas.worldCamera);
		RectTransform rect = (RectTransform)rectTransform.parent;
		if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screenPoint.Value, cam, out var localPoint) && RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screenPoint.Value + screenDiameter * 0.5f, cam, out var localPoint2))
		{
			mCenterPoint.overrideSprite = drawingAimRing;
			rectTransform.localPosition = localPoint;
			Vector2 vector = 2f * (localPoint2 - localPoint);
			if ((rectTransform.sizeDelta - vector).sqrMagnitude > 0.0001f)
			{
				rectTransform.sizeDelta = vector;
			}
		}
	}

	internal void ResetDrawingAim()
	{
		if (!(mCenterPoint == null))
		{
			mCenterPoint.overrideSprite = null;
			mCenterPoint.rectTransform.sizeDelta = centerPointSize;
			mCenterPoint.rectTransform.anchoredPosition = Vector2.zero;
			mCenterPoint.enabled = true;
		}
	}

	public void ResetUIState()
	{
		HideTrickGain();
		energyFillImage.fillAmount = 0f;
		OnTrickCountChanged();
		skillContainer.SafeSetActive(active: false);
		OnSkillEnergyChanged();
		OnRefreshCountDown();
		RefreshClassingOnlyState();
		ChangeRankAndCaughtState();
		if (MonoSingletonT<UnitManager>.Instance.localPlayer != null && !MonoSingletonT<UnitManager>.Instance.localPlayer.IsTeacher)
		{
			MonoSingletonT<GameNotifyManager>.Instance.ClearPersistentTips();
		}
		RefreshPersistentTip(0f);
	}

	public void RefreshClassingOnlyState()
	{
		if (mClassingOnlyRoots == null)
		{
			return;
		}
		bool flag = MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing;
		for (int i = 0; i < mClassingOnlyRoots.Length; i++)
		{
			Transform transform = mClassingOnlyRoots[i];
			if (!(transform == null))
			{
				bool flag2 = flag;
				if (flag2 && transform == energyContainer)
				{
					flag2 = MonoSingletonT<UnitManager>.Instance.localPlayer != null && MonoSingletonT<UnitManager>.Instance.localPlayer.IsTeacher;
				}
				transform.SafeSetActive(flag2);
			}
		}
	}

	protected override void OnPassive()
	{
		base.OnPassive();
		ResetDrawingAim();
		HideTrickGain();
		HideInkOverlay();
		if (shrinkPotionText != null)
		{
			shrinkPotionText.gameObject.SetActive(value: false);
		}
		lastShrinkSeconds = -1;
		RemoveEvent();
		mGuideKeyItemPanel.SetVisible(value: false);
		mShortCutItemPanel?.SetVisible(value: false);
		mDurationPanel?.SetVisible(value: false);
		mVoiceSpeakerPanel?.SetVisible(value: false);
		if (persistentTipText != null)
		{
			persistentTipText.gameObject.SetActive(value: false);
			persistentTipText.transform.localScale = Vector3.one;
		}
		currentTipText = null;
	}

	public void AfterLoadUI()
	{
	}

	protected override void OnRecycle()
	{
		HideTrickGain();
		ClearInkOverlay();
		base.OnRecycle();
	}

	private void AddEvent()
	{
		MsgCenter.Register<bool, float>(311, OnHoldStateChanged);
		MsgCenter.Register<int>(313, OnSelectedSkill);
		MsgCenter.Register(312, OnSkillEnergyChanged);
		MsgCenter.Register(300, OnTrickCountChanged);
		MsgCenter.Register<ulong, float, bool>(305, OnPlayerTrickCountChanged);
		MsgCenter.Register(161, ResetUIState);
		MsgCenter.Register<EClassroomState>(301, OnClassroomStateChanged);
		MsgCenter.Register(302, OnStudentGetCaught);
	}

	private void RemoveEvent()
	{
		MsgCenter.UnRegister(311, this);
		MsgCenter.UnRegister(313, this);
		MsgCenter.UnRegister(312, this);
		MsgCenter.UnRegister(300, this);
		MsgCenter.UnRegister(305, this);
		MsgCenter.UnRegister(161, this);
		MsgCenter.UnRegister(301, this);
	}

	public void OnHoldStateChanged(bool isHold, float percent)
	{
		mHoldImageContainer.SafeSetActive(isHold);
		mHoldImage.fillAmount = percent;
	}

	public void InitSkill()
	{
		for (int i = 0; i < mSkillItems.Count; i++)
		{
			mSkillItems[i].Init(i);
		}
	}

	public void OnSelectedSkill(int selectIndex)
	{
		for (int i = 0; i < mSkillItems.Count; i++)
		{
			mSkillItems[i].UpdateSelectSkill(selectIndex);
		}
	}

	public void OnSkillEnergyChanged()
	{
		SkillComponent skillComponent = MonoSingletonT<UnitManager>.Instance.localPlayer?.GetComponent<SkillComponent>();
		if (skillComponent == null)
		{
			skillContainer.SafeSetActive(active: false);
			energyContainer.SafeSetActive(active: false);
		}
		else
		{
			float num = skillComponent.currentSkillEnergy / ConfigManager.TeacherSetting.maxSkillEnergy;
			energyFillImage.fillAmount = num;
			EnergyCountText.text = $"{num * 100f:F0}%";
		}
	}

	private void PlayTrickGainFeedback(bool musicTick)
	{
		trickGainTween?.Kill();
		RectTransform rectTransform = trickGainText.rectTransform;
		rectTransform.anchoredPosition = new Vector2(trickText.preferredWidth + 12f, 0f);
		rectTransform.localScale = Vector3.one * 0.78f;
		Color color = trickGainText.color;
		color.a = 0f;
		trickGainText.color = color;
		float num = Mathf.Min(Mathf.Max(0.1f, trickGainScaleDuration), trickGainDisplayDuration * 0.6f);
		float num2 = Mathf.Min(0.35f, trickGainDisplayDuration * 0.4f);
		float endValue = Mathf.Max(1f, trickGainPeakScale);
		trickGainTween = DOTween.Sequence().SetUpdate(isIndependentUpdate: true);
		trickGainTween.Append(rectTransform.DOScale(endValue, num * 0.4f).SetEase(Ease.OutBack)).Join(trickGainText.DOFade(1f, Mathf.Min(0.08f, num * 0.4f))).Append(rectTransform.DOScale(1f, num * 0.6f).SetEase(Ease.OutSine))
			.Insert(0f, rectTransform.DOAnchorPosY(musicTick ? 7f : 12f, num).SetEase(Ease.OutCubic))
			.Insert(trickGainDisplayDuration - num2, trickGainText.DOFade(0f, num2).SetEase(Ease.InSine));
		RectTransform rectTransform2 = ((trickSlider != null) ? (trickSlider.rectTransform.parent as RectTransform) : null);
		if (!(rectTransform2 == null))
		{
			trickBarTween?.Kill();
			if (trickBarRoot != rectTransform2)
			{
				trickBarRoot = rectTransform2;
				trickBarBasePosition = rectTransform2.anchoredPosition;
				trickBarBaseScale = rectTransform2.localScale;
			}
			RestoreTrickBarPose();
			float num3 = (musicTick ? 0.55f : 1f);
			trickBarTween = DOTween.Sequence().SetUpdate(isIndependentUpdate: true);
			trickBarTween.Append(rectTransform2.DOShakeAnchorPos(0.24f, new Vector2(3.2f, 1.8f) * num3, 10, 60f)).Join(rectTransform2.DOPunchScale(new Vector3(0.025f, 0.06f, 0f) * num3, 0.24f, 6, 0.6f)).OnComplete(RestoreTrickBarPose);
		}
	}

	private void RestoreTrickBarPose()
	{
		if (!(trickBarRoot == null))
		{
			trickBarRoot.anchoredPosition = trickBarBasePosition;
			trickBarRoot.localScale = trickBarBaseScale;
		}
	}

	private void StopTrickGainFeedback()
	{
		trickGainTween?.Kill();
		trickBarTween?.Kill();
		trickGainTween = (trickBarTween = null);
		RestoreTrickBarPose();
		if (trickGainText != null)
		{
			RectTransform rectTransform = trickGainText.rectTransform;
			rectTransform.anchoredPosition = new Vector2(rectTransform.anchoredPosition.x, 0f);
			rectTransform.localScale = Vector3.one;
		}
	}

	public void OnTrickCountChanged()
	{
		float studentTargetScore = MonoSingletonT<ClassroomManager>.Instance.StudentTargetScore;
		float fillAmount = ((studentTargetScore > 0f) ? (MonoSingletonT<ClassroomManager>.Instance.currentTrickCount / studentTargetScore) : 0f);
		trickSlider.fillAmount = fillAmount;
		trickText.text = $"{Mathf.FloorToInt(MonoSingletonT<ClassroomManager>.Instance.currentTrickCount)}/{studentTargetScore:F0}";
		RefreshRank();
	}

	private void OnPlayerTrickCountChanged(ulong playerUID, float amount, bool playgroundMusic)
	{
		Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
		if (!(trickGainText == null) && localPlayer != null && !(amount <= 0f) && MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing && ((localPlayer.IsStudent && localPlayer.UID == playerUID) || (playgroundMusic && localPlayer.IsTeacher)))
		{
			trickGainAmount = ((!playgroundMusic && !trickGainIsMusic && trickGainRemaining > 0f) ? (trickGainAmount + amount) : amount);
			trickGainIsMusic = playgroundMusic;
			trickGainDisplayDuration = (playgroundMusic ? Mathf.Min(trickGainDuration, 0.9f) : trickGainDuration);
			trickGainRemaining = trickGainDisplayDuration;
			trickGainText.SetLocalizedContent(playgroundMusic ? string.Format(SingletonT<LocalizationMgr>.Instance.GetText("UI_TrickGain_PlaygroundMusic"), trickGainAmount.ToString("0.##")) : $"+{trickGainAmount:0.##}");
			trickGainText.rectTransform.localScale = Vector3.one;
			trickGainText.rectTransform.anchoredPosition = new Vector2(trickText.preferredWidth + 12f, 0f);
			Color color = trickGainText.color;
			color.a = 1f;
			trickGainText.color = color;
			trickGainText.gameObject.SetActive(value: true);
			PlayTrickGainFeedback(playgroundMusic);
		}
	}

	private void RefreshTrickGain(float dt)
	{
		if (!(trickGainText == null) && !(trickGainRemaining <= 0f))
		{
			trickGainRemaining = Mathf.Max(0f, trickGainRemaining - Mathf.Max(0f, dt));
			if (trickGainRemaining <= 0f)
			{
				HideTrickGain();
				return;
			}
			RectTransform rectTransform = trickGainText.rectTransform;
			rectTransform.anchoredPosition = new Vector2(trickText.preferredWidth + 12f, rectTransform.anchoredPosition.y);
		}
	}

	private void HideTrickGain()
	{
		StopTrickGainFeedback();
		trickGainRemaining = 0f;
		trickGainAmount = 0f;
		trickGainDisplayDuration = 0f;
		trickGainIsMusic = false;
		if (trickGainText != null)
		{
			trickGainText.rectTransform.localScale = Vector3.one;
			trickGainText.gameObject.SetActive(value: false);
		}
	}

	public void RefreshRank()
	{
		List<Unit> list = MonoSingletonT<UnitManager>.Instance.playerList.FindAll((Unit unit2) => unit2 != null && unit2.IsStudent && MonoSingletonT<ClassroomManager>.Instance.playerScoreList.GetValueOrDefault(unit2.UID) > 0f);
		list.Sort((Unit left, Unit right) =>
		{
			float valueOrDefault2 = MonoSingletonT<ClassroomManager>.Instance.playerScoreList.GetValueOrDefault(left.UID);
			return MonoSingletonT<ClassroomManager>.Instance.playerScoreList.GetValueOrDefault(right.UID).CompareTo(valueOrDefault2);
		});
		if (list.Count <= 0)
		{
			rankListCtrl.SafeSetActive(active: false);
			return;
		}
		rankListCtrl.SafeSetActive(active: true);
		for (int num = 0; num < list.Count; num++)
		{
			UIRankItem uIRankItem = rankListCtrl.GetCtrlByIdx(num) as UIRankItem;
			if (uIRankItem != null)
			{
				Unit unit = list[num];
				string playerUnitName = unit.GetPlayerUnitName();
				float valueOrDefault = MonoSingletonT<ClassroomManager>.Instance.playerScoreList.GetValueOrDefault(unit.UID);
				uIRankItem.SafeSetActive(active: true);
				uIRankItem.SetInfo(num, playerUnitName, valueOrDefault);
			}
		}
		for (int num2 = list.Count; num2 < rankListCtrl.m_Lables.Count; num2++)
		{
			rankListCtrl.m_Lables[num2].SafeSetActive(active: false);
		}
	}

	protected override void OnUpdate(float iDt)
	{
		base.OnUpdate(iDt);
		RefreshTrickGain(iDt);
		RefreshInkOverlay();
		RefreshPersistentTip(iDt);
		RefreshShrinkRestoreHint();
		if (_interval > 0f)
		{
			_interval -= iDt;
			return;
		}
		_interval = 1f;
		OnRefreshCountDown();
	}

	private void RefreshShrinkRestoreHint()
	{
		if (shrinkPotionText == null)
		{
			return;
		}
		PlayerShrinkComponent playerShrinkComponent = MonoSingletonT<UnitManager>.Instance.localPlayer?.GetComponent<PlayerShrinkComponent>();
		int num = ((playerShrinkComponent == null || !playerShrinkComponent.ShowTimer || playerShrinkComponent.SecondsLeft != 0) ? (-1) : 0);
		if (num != lastShrinkSeconds)
		{
			lastShrinkSeconds = num;
			shrinkPotionText.gameObject.SetActive(num == 0);
			if (num == 0)
			{
				shrinkPotionText.SetLocalizedContent(SingletonT<LocalizationMgr>.Instance.GetText("Potion_ShrinkWaiting"));
			}
		}
	}

	public void OnClassroomStateChanged(EClassroomState state)
	{
		if (state == EClassroomState.ClassFinish)
		{
			RefreshInkOverlay();
		}
		OnRefreshCountDown();
		RefreshClassingOnlyState();
		ChangeRankAndCaughtState();
		RefreshPersistentTip(0f);
		ResetUIState();
	}

	private void RefreshPersistentTip(float dt)
	{
		if (!(persistentTipText == null))
		{
			string text = ((MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing) ? MonoSingletonT<GameNotifyManager>.Instance.CurrentPersistentTip : string.Empty);
			if (text != currentTipText)
			{
				currentTipText = text;
				persistentTipText.SetLocalizedContent(text);
				tipAnimationTime = 0f;
			}
			bool flag = !string.IsNullOrEmpty(text);
			persistentTipText.gameObject.SetActive(flag);
			if (!flag)
			{
				persistentTipText.transform.localScale = Vector3.one;
				return;
			}
			tipAnimationTime += Mathf.Max(0f, dt);
			float num = (1f - Mathf.Cos(tipAnimationTime * MathF.PI * 2f / Mathf.Max(0.1f, tipPulseDuration))) * 0.5f;
			persistentTipText.transform.localScale = Vector3.one * (1f + num * tipScaleAmount);
		}
	}

	public void OnRefreshCountDown()
	{
		countDownContainer.SafeSetActive(MonoSingletonT<ClassroomManager>.Instance.curState != EClassroomState.BeforeClass);
		if (MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Prepare)
		{
			countDownText.SetLocalizedContent(string.Format(SingletonT<LocalizationMgr>.Instance.GetText("UI_Battle_CountdownToClass"), GameUtility.ConvertSecondToStr_ms((int)MonoSingletonT<ClassroomManager>.Instance.prepareTimeCount)));
		}
		else if (MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing)
		{
			countDownText.SetLocalizedContent(string.Format(SingletonT<LocalizationMgr>.Instance.GetText("UI_Battle_CountdownToRecess"), GameUtility.ConvertSecondToStr_ms((int)MonoSingletonT<ClassroomManager>.Instance.classTimeCount)));
		}
		else if (MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.ClassFinish)
		{
			countDownText.SetLocalizedContent(string.Format(SingletonT<LocalizationMgr>.Instance.GetText("UI_Battle_CountdownToFinish"), GameUtility.ConvertSecondToStr_ms((int)MonoSingletonT<ClassroomManager>.Instance.finishTimeCount)));
		}
	}

	public void OnStudentGetCaught()
	{
		int count = MonoSingletonT<UnitManager>.Instance.playerList.FindAll((Unit unit) => unit.IsStudent).Count;
		int count2 = MonoSingletonT<ClassroomManager>.Instance.catchedPlayerList.Count;
		caughtText.SetLocalizedContent(string.Format(SingletonT<LocalizationMgr>.Instance.GetText("UI_Battle_CaughtCount"), count2, count));
	}

	public void ChangeRankAndCaughtState()
	{
		if (MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing)
		{
			OnStudentGetCaught();
			RefreshRank();
		}
	}

	protected override void OnLateUpdate(float iDt)
	{
		base.OnLateUpdate(iDt);
		RefreshFlashOverlay();
	}

	private void RefreshFlashOverlay()
	{
		FlashBlindComponent flashBlindComponent = MonoSingletonT<UnitManager>.Instance.localPlayer?.GetComponent<FlashBlindComponent>();
		if (flashBlindComponent == null || !flashBlindComponent.Visible)
		{
			if (flashOverlay != null)
			{
				flashOverlay.gameObject.SetActive(value: false);
			}
			return;
		}
		if (flashOverlay == null)
		{
			CreateFlashOverlay();
		}
		flashOverlay.gameObject.SetActive(value: true);
		RectTransform rectTransform = flashOverlay.rectTransform;
		if (flashBlindComponent.SourceCueVisible)
		{
			Vector2 sourceCueViewport = flashBlindComponent.SourceCueViewport;
			Vector2 size = ((RectTransform)rectTransform.parent).rect.size;
			float num = Mathf.Max(6f, Mathf.Min(size.x, size.y) * 0.17f);
			Vector2 anchorMin = (rectTransform.anchorMax = sourceCueViewport);
			rectTransform.anchorMin = anchorMin;
			rectTransform.anchoredPosition = Vector2.zero;
			rectTransform.sizeDelta = Vector2.one * num;
			flashOverlay.texture = flashBloomTexture ?? (flashBloomTexture = CreateFlashBloomTexture());
			flashOverlay.color = Color.white;
		}
		else
		{
			rectTransform.anchorMin = Vector2.zero;
			rectTransform.anchorMax = Vector2.one;
			Vector2 anchorMin = (rectTransform.offsetMax = Vector2.zero);
			rectTransform.offsetMin = anchorMin;
			flashOverlay.texture = Texture2D.whiteTexture;
			flashOverlay.color = new Color(1f, 1f, 1f, flashBlindComponent.FadeAmount);
		}
	}

	private void CreateFlashOverlay()
	{
		GameObject gameObject = new GameObject("FlashOverlay", typeof(RectTransform), typeof(Canvas));
		gameObject.layer = base.gameObject.layer;
		gameObject.transform.SetParent(base.transform.parent, worldPositionStays: false);
		flashCanvas = gameObject.GetComponent<Canvas>();
		flashCanvas.renderMode = canvas.renderMode;
		flashCanvas.worldCamera = canvas.worldCamera;
		flashCanvas.planeDistance = canvas.planeDistance;
		flashCanvas.sortingLayerID = canvas.sortingLayerID;
		flashCanvas.sortingOrder = 7500;
		GameObject gameObject2 = new GameObject("FlashImage", typeof(RectTransform), typeof(RawImage));
		gameObject2.layer = base.gameObject.layer;
		gameObject2.transform.SetParent(gameObject.transform, worldPositionStays: false);
		flashOverlay = gameObject2.GetComponent<RawImage>();
		flashOverlay.raycastTarget = false;
	}

	private static Texture2D CreateFlashBloomTexture()
	{
		Texture2D texture2D = new Texture2D(128, 128, TextureFormat.RGBA32, mipChain: false)
		{
			name = "FlashBloom",
			wrapMode = TextureWrapMode.Clamp,
			filterMode = FilterMode.Bilinear
		};
		Color[] array = new Color[16384];
		for (int i = 0; i < 128; i++)
		{
			for (int j = 0; j < 128; j++)
			{
				float value = new Vector2((float)j / 127f - 0.5f, (float)i / 127f - 0.5f).magnitude * 2f;
				float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 1f, value));
				array[i * 128 + j] = new Color(1f, 1f, 1f, a);
			}
		}
		texture2D.SetPixels(array);
		texture2D.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		return texture2D;
	}

	private void OnDisable()
	{
		if (flashCanvas != null)
		{
			flashCanvas.gameObject.SetActive(value: false);
			UnityEngine.Object.Destroy(flashCanvas.gameObject);
			flashCanvas = null;
			flashOverlay = null;
		}
		if (flashBloomTexture != null)
		{
			UnityEngine.Object.Destroy(flashBloomTexture);
			flashBloomTexture = null;
		}
	}

	private void RefreshInkOverlay()
	{
		InkScreenComponent inkScreenComponent = MonoSingletonT<UnitManager>.Instance.localPlayer?.GetComponent<InkScreenComponent>();
		if (inkScreenComponent == null || !inkScreenComponent.Visible)
		{
			HideInkOverlay();
			return;
		}
		if (inkOverlay == null)
		{
			GameObject gameObject = new GameObject("InkOverlay", typeof(RectTransform), typeof(Canvas), typeof(RawImage));
			gameObject.layer = base.gameObject.layer;
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			inkOverlay = gameObject.GetComponent<RawImage>();
			inkOverlay.raycastTarget = false;
			Canvas component = gameObject.GetComponent<Canvas>();
			component.overrideSorting = true;
			component.sortingOrder = 7499;
			defaultInkTexture = Resources.Load<Texture2D>("InkScreenOverlay");
		}
		Texture2D inkScreenTexture = ConfigManager.PlayerSetting.inkScreenTexture;
		if (!string.IsNullOrEmpty(inkScreenComponent.TextureResource))
		{
			if (balloonOverlayTexture == null || balloonOverlayTexture.name != inkScreenComponent.TextureResource)
			{
				balloonOverlayTexture = Resources.Load<Texture2D>(inkScreenComponent.TextureResource);
			}
			inkOverlay.texture = balloonOverlayTexture;
		}
		else
		{
			inkOverlay.texture = ((inkScreenTexture != null) ? inkScreenTexture : defaultInkTexture);
		}
		inkOverlay.gameObject.SetActive(value: true);
		if (inkHitVersion != inkScreenComponent.HitVersion)
		{
			inkHitVersion = inkScreenComponent.HitVersion;
			inkOverlay.rectTransform.localRotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(-5f, 5f));
			inkOverlay.uvRect = ((UnityEngine.Random.value < 0.5f) ? new Rect(0f, 0f, 1f, 1f) : new Rect(1f, 0f, -1f, 1f));
		}
		Rect rect = ((RectTransform)base.transform).rect;
		RectTransform rectTransform = inkOverlay.rectTransform;
		Vector2 anchorMin = (rectTransform.anchorMax = new Vector2(0.5f, 0.5f));
		rectTransform.anchorMin = anchorMin;
		rectTransform.anchoredPosition = Vector2.zero;
		float num = ((inkOverlay.texture != null) ? ((float)inkOverlay.texture.width / (float)inkOverlay.texture.height) : 1.7777778f);
		float num2 = Mathf.Min(rect.width * 0.92f, rect.height * 0.92f * num);
		rectTransform.sizeDelta = new Vector2(num2, num2 / num);
		float num3 = Mathf.Lerp(0.75f, 1f, Mathf.Clamp01(inkScreenComponent.Elapsed / 0.15f));
		rectTransform.localScale = Vector3.one * num3;
		inkOverlay.color = new Color(1f, 1f, 1f, inkScreenComponent.Opacity);
	}

	private void HideInkOverlay()
	{
		if (inkOverlay != null)
		{
			inkOverlay.gameObject.SetActive(value: false);
		}
		inkHitVersion = -1;
	}

	private void ClearInkOverlay()
	{
		HideInkOverlay();
		if (inkOverlay != null)
		{
			UnityEngine.Object.Destroy(inkOverlay.gameObject);
			inkOverlay = null;
		}
		defaultInkTexture = null;
		balloonOverlayTexture = null;
	}
}
