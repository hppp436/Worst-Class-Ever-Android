using UnityEngine;
using UnityEngine.UI;

public class LoadingUI : MonoBehaviour
{
	[SerializeField]
	private Slider mLoadProgress;

	private const float FallbackDelay = 2f;

	private const float FallbackDuration = 3f;

	private const float FallbackProgress = 0.1f;

	private float mOpenedTime;

	private bool mHasRealProgress;

	private void OnEnable()
	{
		mOpenedTime = Time.realtimeSinceStartup;
		mHasRealProgress = false;
		mLoadProgress.SetValue(0f);
		MsgCenter.Register<float>(50, OnSceneLoadProgress);
	}

	private void Update()
	{
		if (!(mLoadProgress == null) && !mHasRealProgress)
		{
			float num = Time.realtimeSinceStartup - mOpenedTime - 2f;
			if (num > 0f)
			{
				float b = Mathf.Lerp(0f, 0.1f, num / 3f);
				mLoadProgress.SetValue(Mathf.Max(mLoadProgress.value, b));
			}
		}
	}

	private void OnDisable()
	{
		MsgCenter.UnRegister(50, this);
		mLoadProgress.SetValue(0f);
	}

	private void OnSceneLoadProgress(float progress)
	{
		if (!(mLoadProgress == null))
		{
			mHasRealProgress |= progress > 0f;
			mLoadProgress.SetValue(Mathf.Max(mLoadProgress.value, Mathf.Clamp01(progress)));
		}
	}

	private void OnGUI()
	{
		float num = ((mLoadProgress != null) ? mLoadProgress.value : 0f);
		string text = "Loading " + (num * 100f).ToString("F0") + "%";
		if (!string.IsNullOrEmpty(GameRoot.DebugInitStage))
		{
			text = text + "  [Init] " + GameRoot.DebugInitStage;
		}
		if (!string.IsNullOrEmpty(SceneManager.DebugStage))
		{
			text = text + "  [Load] " + SceneManager.DebugStage;
		}
		if (!string.IsNullOrEmpty(GameRoot.DebugInitError))
		{
			text = text + "\nINIT-ERROR: " + GameRoot.DebugInitError;
		}
		if (!string.IsNullOrEmpty(SceneManager.LastError))
		{
			text = text + "\nERROR: " + SceneManager.LastError;
		}
		GUIStyle gUIStyle = new GUIStyle(GUI.skin.label);
		gUIStyle.fontSize = Mathf.Max(20, Screen.height / 32);
		gUIStyle.wordWrap = true;
		bool flag = !string.IsNullOrEmpty(GameRoot.DebugInitError) || !string.IsNullOrEmpty(SceneManager.LastError);
		gUIStyle.normal.textColor = (flag ? Color.red : Color.yellow);
		GUI.Label(new Rect(16f, 16f, Screen.width - 32f, Screen.height * 0.4f), text, gUIStyle);
	}
}
