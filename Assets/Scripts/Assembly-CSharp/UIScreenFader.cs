using System;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class UIScreenFader : MonoBehaviour
{
	private const int FaderSortingOrder = 32000;

	private static UIScreenFader s_Instance;

	[SerializeField]
	private float m_FadeInDuration = 0.18f;

	[SerializeField]
	private float m_FadeOutDuration = 0.22f;

	[SerializeField]
	private Color m_Color = Color.black;

	private CanvasGroup m_Group;

	private Image m_Image;

	private Tween m_Tween;

	private int m_FadeToken;

	public static UIScreenFader Instance
	{
		get
		{
			if (s_Instance == null)
			{
				s_Instance = CreateInstance();
			}
			return s_Instance;
		}
	}

	private static UIScreenFader CreateInstance()
	{
		GameObject gameObject = new GameObject("UIScreenFader", typeof(RectTransform));
		Transform transform = ((GameRoot.Inst != null) ? GameRoot.Inst.transform : null);
		if (transform != null)
		{
			gameObject.transform.SetParent(transform, worldPositionStays: false);
		}
		else
		{
			UnityEngine.Object.DontDestroyOnLoad(gameObject);
		}
		return gameObject.AddComponent<UIScreenFader>();
	}

	private void Awake()
	{
		if (s_Instance != null && s_Instance != this)
		{
			UnityEngine.Object.Destroy(base.gameObject);
			return;
		}
		s_Instance = this;
		Build();
		SetVisible(visible: false);
	}

	private void Build()
	{
		if (!(m_Group != null))
		{
			Canvas canvas = base.gameObject.AddComponent<Canvas>();
			canvas.renderMode = RenderMode.ScreenSpaceOverlay;
			canvas.sortingOrder = 32000;
			base.gameObject.AddComponent<GraphicRaycaster>();
			GameObject gameObject = new GameObject("Mask", typeof(RectTransform));
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			RectTransform obj = (RectTransform)gameObject.transform;
			obj.anchorMin = Vector2.zero;
			obj.anchorMax = Vector2.one;
			obj.offsetMin = Vector2.zero;
			obj.offsetMax = Vector2.zero;
			m_Image = gameObject.AddComponent<Image>();
			m_Image.color = m_Color;
			m_Image.raycastTarget = true;
			m_Group = gameObject.AddComponent<CanvasGroup>();
			m_Group.alpha = 0f;
			m_Group.interactable = false;
			m_Group.blocksRaycasts = true;
		}
	}

	private void SetVisible(bool visible)
	{
		if (!(m_Group == null) && m_Group.gameObject.activeSelf != visible)
		{
			m_Group.gameObject.SetActive(visible);
		}
	}

	public static void ClearIfExists()
	{
		if (s_Instance != null)
		{
			s_Instance.SetAlpha(0f);
		}
	}

	public UniTask FadeInAsync()
	{
		return FadeAsync(1f, m_FadeInDuration, visibleAfter: true);
	}

	public UniTask FadeOutAsync()
	{
		return FadeAsync(0f, m_FadeOutDuration, visibleAfter: false);
	}

	public void SetAlpha(float alpha)
	{
		Build();
		m_FadeToken++;
		KillTween();
		alpha = Mathf.Clamp01(alpha);
		SetVisible(alpha > 0f);
		m_Group.alpha = alpha;
	}

	private async UniTask FadeAsync(float target, float duration, bool visibleAfter)
	{
		Build();
		int token = ++m_FadeToken;
		KillTween();
		if (visibleAfter)
		{
			SetVisible(visible: true);
			m_Group.alpha = 0f;
		}
		if (duration <= 0f)
		{
			m_Group.alpha = target;
			if (!visibleAfter)
			{
				SetVisible(visible: false);
			}
			return;
		}
		m_Tween = m_Group.DOFade(target, duration).SetEase(Ease.OutQuad).SetUpdate(isIndependentUpdate: true);
		await UniTask.Delay(TimeSpan.FromSeconds(duration), ignoreTimeScale: true);
		if (token == m_FadeToken)
		{
			m_Tween = null;
			if (!visibleAfter)
			{
				SetVisible(visible: false);
			}
		}
	}

	private void KillTween()
	{
		if (m_Tween != null)
		{
			m_Tween.Kill();
			m_Tween = null;
		}
	}
}
