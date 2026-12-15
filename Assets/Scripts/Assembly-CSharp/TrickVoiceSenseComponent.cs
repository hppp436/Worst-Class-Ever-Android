using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

public sealed class TrickVoiceSenseComponent : UnitComponent
{
	public struct Voice
	{
		public Vector3 position;

		public float updatedAt;

		public float Alpha(float now)
		{
			return Mathf.Clamp01((ConfigManager.GameSetting.TeacherVoiceSenseMemoryDuration - (now - updatedAt)) / 0.8f);
		}
	}

	private bool hasAbility;

	private readonly Dictionary<ulong, Voice> sources = new Dictionary<ulong, Voice>();

	private readonly List<ulong> expired = new List<ulong>();

	private UITeacherTrickTipsView view;

	private bool openingView;

	private int viewVersion;

	private double nextAbilitySync;

	public bool HasAbility
	{
		get
		{
			return hasAbility;
		}
		private set
		{
			if (hasAbility != value)
			{
				hasAbility = value;
				Unit unit = base.owner;
				if (unit != null && unit.isLocalPlayer)
				{
					LocalAbilityChanged?.Invoke();
				}
			}
		}
	}

	internal static event Action LocalAbilityChanged;

	public override void OnActive()
	{
		MsgCenter.UnRegister(2014, this);
		if (base.owner.isLocalPlayer)
		{
			MsgCenter.Register<ulong, Vector3>(2014, OnVoice);
		}
		nextAbilitySync = 0.0;
	}

	public static bool IsFinite(Vector3 value)
	{
		if (!float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z) && !float.IsInfinity(value.x) && !float.IsInfinity(value.y))
		{
			return !float.IsInfinity(value.z);
		}
		return false;
	}

	public static void NotifySound(PlaySoundResponse sound)
	{
		if (sound.IsTrickVoice && sound.UserUID != 0L && IsFinite(sound.Position) && (sound.PlaySoundType == EPlaySoundType.Position || sound.PlaySoundType == EPlaySoundType.UID || sound.PlaySoundType == EPlaySoundType.OneShoot))
		{
			Unit localPlayer = MonoSingletonT<UnitManager>.Instance.localPlayer;
			if (localPlayer != null && localPlayer.IsTeacher)
			{
				MsgCenter.Broadcast(2014, sound.UserUID, sound.Position);
			}
		}
	}

	private void OnVoice(ulong uid, Vector3 position)
	{
		if (base.IsActive && HasAbility && base.owner.isLocalPlayer && base.owner.IsTeacher && !base.owner.IsDead && uid != 0L && IsFinite(position) && MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing)
		{
			sources[uid] = new Voice
			{
				position = position,
				updatedAt = Time.unscaledTime
			};
		}
	}

	public void Grant()
	{
		if (NetRuntime.IsServer && base.owner != null && base.owner.IsTeacher)
		{
			HasAbility = true;
			PublishAbility();
		}
	}

	private void PublishAbility()
	{
		nextAbilitySync = Time.timeAsDouble + 1.0;
		if (NetRuntime.IsServer && base.owner != null && !base.owner.isLocalPlayer)
		{
			MonoSingletonT<RoomManager>.Instance.SendToClientByUID(base.owner.UID, new TrickVoiceSense_S2C
			{
				teacherUID = base.owner.UID,
				enabled = HasAbility
			});
		}
	}

	public void ApplyAbilityState(TrickVoiceSense_S2C message)
	{
		if (base.owner != null && base.owner.isLocalPlayer && message.teacherUID == base.owner.UID)
		{
			HasAbility = message.enabled && base.owner.IsTeacher && MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing;
			if (!HasAbility)
			{
				sources.Clear();
				DestroyView();
			}
		}
	}

	public override void OnLateUpdate(float dt)
	{
		if (!base.IsActive || base.owner == null)
		{
			return;
		}
		if (!base.owner.IsTeacher || MonoSingletonT<ClassroomManager>.Instance.curState != EClassroomState.Classing)
		{
			ResetAbility();
		}
		if (NetRuntime.IsServer && Time.timeAsDouble >= nextAbilitySync)
		{
			PublishAbility();
		}
		if (!base.owner.isLocalPlayer)
		{
			return;
		}
		float unscaledTime = Time.unscaledTime;
		expired.Clear();
		foreach (KeyValuePair<ulong, Voice> source in sources)
		{
			if (unscaledTime - source.Value.updatedAt >= ConfigManager.GameSetting.TeacherVoiceSenseMemoryDuration)
			{
				expired.Add(source.Key);
			}
		}
		foreach (ulong item in expired)
		{
			sources.Remove(item);
		}
		Camera mainCamera = MonoSingletonT<SceneManager>.Instance.MainCamera;
		if (!HasAbility || base.owner.IsDead || !(base.owner.transform != null) || !(mainCamera != null) || sources.Count <= 0)
		{
			if (view != null)
			{
				view.ClearArrows();
			}
		}
		else if (view == null || !view.GetVisible())
		{
			if (!openingView)
			{
				OpenView().Forget();
			}
		}
		else
		{
			view.UpdateArrows(sources, mainCamera.transform, unscaledTime);
		}
	}

	private async UniTask OpenView()
	{
		openingView = true;
		int version = viewVersion;
		try
		{
			UITeacherTrickTipsView uITeacherTrickTipsView = (await SingletonT<UIManager>.Instance.ShowUI(EUIWindowType.TeacherTrickTips)) as UITeacherTrickTipsView;
			if (version != viewVersion || !base.IsActive || !HasAbility || base.owner == null || !base.owner.isLocalPlayer)
			{
				TrickVoiceSenseComponent trickVoiceSenseComponent = MonoSingletonT<UnitManager>.Instance.localPlayer?.GetComponent<TrickVoiceSenseComponent>();
				if (uITeacherTrickTipsView != null && (trickVoiceSenseComponent == null || !trickVoiceSenseComponent.IsActive || !trickVoiceSenseComponent.HasAbility))
				{
					SingletonT<UIManager>.Instance.CloseUI(EUIWindowType.TeacherTrickTips);
				}
			}
			else
			{
				view = uITeacherTrickTipsView;
			}
		}
		finally
		{
			if (version == viewVersion)
			{
				openingView = false;
			}
		}
	}

	public void ResetAbility()
	{
		bool num = HasAbility;
		HasAbility = false;
		sources.Clear();
		DestroyView();
		if (num)
		{
			PublishAbility();
		}
	}

	private void DestroyView()
	{
		viewVersion++;
		openingView = false;
		if (view != null)
		{
			view.ClearArrows();
			SingletonT<UIManager>.Instance.CloseUI(EUIWindowType.TeacherTrickTips);
		}
		view = null;
	}

	public override void OnPassive()
	{
		MsgCenter.UnRegister(2014, this);
		ResetAbility();
	}

	public override void OnRecycle()
	{
		MsgCenter.UnRegister(2014, this);
		ResetAbility();
		expired.Clear();
		base.owner = null;
	}
}
