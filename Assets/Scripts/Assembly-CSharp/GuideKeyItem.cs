using System;
using DG.Tweening;
using Rewired;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

public class GuideKeyItem : MonoBehaviour
{
	[SerializeField]
	private Image mActionImg;

	[SerializeField]
	private Text mBindingName;

	[SerializeField]
	private Text mActionNameTxt;

	[SerializeField]
	private GameObject mLongPressRoot;

	[SerializeField]
	private Image rightSkillFill;

	[SerializeField]
	private Color cooldownTextColor = new Color(0.62f, 0.62f, 0.62f, 1f);

	private bool wasCooling;

	private bool hintStyleCached;

	private Color readyTextColor;

	private Color readyIconColor;

	private GuideKeyItemPanel.GuideKeyData data;

	private void ApplyCooldownStyle(bool cooling)
	{
		if (!hintStyleCached)
		{
			readyTextColor = mActionNameTxt.color;
			readyIconColor = mActionImg.color;
			hintStyleCached = true;
		}
		mActionNameTxt.color = (cooling ? cooldownTextColor : readyTextColor);
		mBindingName.color = mActionNameTxt.color;
		mActionImg.color = (cooling ? new Color(0.55f, 0.63f, 0.65f, 0.5f) : readyIconColor);
	}

	private void Update()
	{
		if (rightSkillFill == null)
		{
			return;
		}
		Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
		bool flag = data?.ActionKey == "UseItem2" && localPlayer != null && localPlayer.IsTeacher && localPlayer.GetComponent<StudentItemUseComponent>()?.currentHoldUnit?.GetComponent<ExamAnswerItemComponent>() == null;
		rightSkillFill.transform.parent.gameObject.SetActive(flag);
		if (!flag)
		{
			ApplyCooldownStyle(cooling: false);
			return;
		}
		SkillComponent component = localPlayer.GetComponent<SkillComponent>();
		float num = component?.RightSkillRemaining ?? 0f;
		float num2 = component?.RightSkillDuration ?? 0f;
		rightSkillFill.fillAmount = ((num2 > 0f) ? Mathf.Clamp01(1f - num / num2) : 1f);
		bool flag2 = num > 0f;
		ApplyCooldownStyle(flag2);
		rightSkillFill.color = (flag2 ? new Color(0.58f, 0.72f, 0.68f) : new Color(0.8f, 1f, 0.82f));
		if (wasCooling && !flag2)
		{
			mActionImg.transform.DOKill();
			mActionImg.transform.localScale = Vector3.one;
			mActionImg.transform.DOPunchScale(Vector3.one * 0.12f, 0.25f, 1, 0.3f).SetUpdate(isIndependentUpdate: true);
		}
		wasCooling = flag2;
	}

	private void OnEnable()
	{
		MsgCenter.Register<ESettingType, string>(1001, OnSettingChanged);
		MsgCenter.Register(151, UpdateKeyShow);
		MsgCenter.Register(292, UpdateKeyShow);
	}

	private void OnSettingChanged(ESettingType type, string value)
	{
		if (type == ESettingType.GamepadSprintMode)
		{
			UpdateKeyShow();
		}
	}

	private void OnDisable()
	{
		mActionImg.transform.DOKill();
		mActionImg.transform.localScale = Vector3.one;
		ApplyCooldownStyle(cooling: false);
		wasCooling = false;
		MsgCenter.UnRegister(1001, this);
		MsgCenter.UnRegister(151, this);
		MsgCenter.UnRegister(292, this);
	}

	public void SetData(GuideKeyItemPanel.GuideKeyData guideKeyData)
	{
		data = guideKeyData;
		wasCooling = false;
		ApplyCooldownStyle(cooling: false);
		UpdateKeyShow();
	}

	private void UpdateKeyShow()
	{
		if (data != null)
		{
			mActionNameTxt.SetTextKey(data.ActionName);
			InputManager instance = MonoSingletonT<InputManager>.Instance;
			Sprite actionBindedKey = instance.GetActionBindedKey(data.ActionKey);
			mActionImg.sprite = actionBindedKey;
			mActionImg.enabled = actionBindedKey != null;
			mBindingName.gameObject.SetActive(actionBindedKey == null);
			if (actionBindedKey == null)
			{
				string text = (Enum.TryParse<eCmdType>(data.ActionKey, out var result) ? instance.BindingName(result) : null);
				mBindingName.SetLocalizedContent((string.IsNullOrEmpty(text) || text == data.ActionKey) ? "—" : text);
			}
			bool flag = data.IsLongPress && (data.ActionKey != "Sprint" || InputManager.currentControllerType != ControllerType.Joystick || SettingManager.HoldGamepadSprint);
			mLongPressRoot.SafeSetActive(flag);
			if (flag)
			{
				PositionLongPressTip(actionBindedKey);
			}
		}
	}

	private void PositionLongPressTip(Sprite glyph)
	{
		RectTransform rectTransform = mActionImg.rectTransform;
		Rect pixelAdjustedRect = mActionImg.GetPixelAdjustedRect();
		float num = pixelAdjustedRect.yMin;
		if (glyph != null)
		{
			Rect rect = glyph.rect;
			float num2 = (mActionImg.preserveAspect ? Mathf.Min(pixelAdjustedRect.height, pixelAdjustedRect.width * rect.height / rect.width) : pixelAdjustedRect.height);
			num += (pixelAdjustedRect.height - num2) * rectTransform.pivot.y;
			num += num2 * DataUtility.GetPadding(glyph).y / (float)Mathf.RoundToInt(rect.height);
		}
		RectTransform obj = (RectTransform)mLongPressRoot.transform;
		Vector3 localPosition = obj.localPosition;
		localPosition.y = rectTransform.localPosition.y + num;
		obj.localPosition = localPosition;
	}
}
