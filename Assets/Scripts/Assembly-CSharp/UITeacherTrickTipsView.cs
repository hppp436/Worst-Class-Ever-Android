using System.Collections.Generic;
using UnityEngine;

public class UITeacherTrickTipsView : UIWindow
{
	private sealed class Arrow
	{
		public UILableCtrl ctrl;

		public RectTransform rect;

		public CanvasGroup group;

		public Quaternion forwardRotation;
	}

	[SerializeField]
	private UILableListCtrl arrowList;

	[SerializeField]
	[Min(0f)]
	private float arrowRadius = 150f;

	private Quaternion templateRotation;

	private readonly Dictionary<ulong, Arrow> arrows = new Dictionary<ulong, Arrow>();

	private readonly Dictionary<UILableCtrl, Arrow> cachedArrows = new Dictionary<UILableCtrl, Arrow>();

	private readonly List<ulong> removed = new List<ulong>();

	protected override void Initialize()
	{
		base.Initialize();
		base.m_WindowType = EUIWindowType.TeacherTrickTips;
		base.m_CanvasOrder = ECanvasOrderType.HUD;
	}

	protected override void OnActive(IUIParam param)
	{
		base.OnActive(param);
		if (arrowList != null && arrowList.m_LablePrefab != null)
		{
			arrowList.SetNeedCache(cache: true);
			ClearArrows();
			templateRotation = arrowList.m_LablePrefab.transform.localRotation;
		}
		canvasGroup.interactable = false;
		canvasGroup.blocksRaycasts = false;
	}

	protected override void OnPassive()
	{
		ClearArrows();
		base.OnPassive();
	}

	protected override void OnRecycle()
	{
		ClearArrows();
		cachedArrows.Clear();
		base.OnRecycle();
	}

	public void UpdateArrows(Dictionary<ulong, TrickVoiceSenseComponent.Voice> sources, Transform camera, float now)
	{
		if (arrowList == null || arrowList.m_LablePrefab == null)
		{
			return;
		}
		removed.Clear();
		foreach (ulong key in arrows.Keys)
		{
			if (!sources.ContainsKey(key))
			{
				removed.Add(key);
			}
		}
		foreach (ulong item in removed)
		{
			arrowList.RemoveCtrl(arrows[item].ctrl);
			arrows.Remove(item);
		}
		Vector3 position = camera.position;
		Vector3 rhs = Vector3.ProjectOnPlane(camera.forward, Vector3.up);
		if (rhs.sqrMagnitude < 0.0001f)
		{
			rhs = Vector3.Cross(camera.right, Vector3.up);
		}
		rhs.Normalize();
		Vector3 rhs2 = Vector3.Cross(Vector3.up, rhs);
		foreach (KeyValuePair<ulong, TrickVoiceSenseComponent.Voice> source in sources)
		{
			if (!arrows.TryGetValue(source.Key, out var value))
			{
				UILableCtrl ctrlOfCache = arrowList.GetCtrlOfCache();
				if (!cachedArrows.TryGetValue(ctrlOfCache, out value))
				{
					value = new Arrow
					{
						ctrl = ctrlOfCache,
						rect = (RectTransform)ctrlOfCache.transform,
						group = (ctrlOfCache.GetComponent<CanvasGroup>() ?? ctrlOfCache.gameObject.AddComponent<CanvasGroup>()),
						forwardRotation = templateRotation
					};
					cachedArrows[ctrlOfCache] = value;
				}
				arrows[source.Key] = value;
				ctrlOfCache.SetVisible(value: true);
				value.group.interactable = false;
				value.group.blocksRaycasts = false;
			}
			Vector3 lhs = Vector3.ProjectOnPlane(source.Value.position - position, Vector3.up);
			value.group.alpha = ((lhs.sqrMagnitude < 1E-06f) ? 0f : source.Value.Alpha(now));
			if (!(lhs.sqrMagnitude < 1E-06f))
			{
				lhs.Normalize();
				Vector2 normalized = new Vector2(Vector3.Dot(lhs, rhs2), Vector3.Dot(lhs, rhs)).normalized;
				value.rect.anchoredPosition = normalized * arrowRadius;
				float z = (0f - Mathf.Atan2(normalized.x, normalized.y)) * 57.29578f;
				value.rect.localRotation = Quaternion.Euler(0f, 0f, z) * value.forwardRotation;
			}
		}
	}

	public void ClearArrows()
	{
		foreach (Arrow value in cachedArrows.Values)
		{
			if (value.ctrl != null)
			{
				value.rect.localRotation = value.forwardRotation;
				value.group.alpha = 1f;
			}
		}
		arrows.Clear();
		removed.Clear();
		if (arrowList != null && arrowList.m_LablePrefab != null)
		{
			arrowList.Clear();
		}
	}
}
