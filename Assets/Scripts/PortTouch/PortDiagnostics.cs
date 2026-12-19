using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 运行时诊断叠层（仅用于排查 Android 渲染/布局问题）：
/// 屏幕左上角显示 渲染 API / 分辨率 / 场景 / 相机 / UI 窗口 / 初始化阶段 / 最近日志错误。
/// 同时把最近错误通过 Application.logMessageReceived 收集显示，无需 adb logcat。
/// </summary>
public class PortDiagnostics : MonoBehaviour
{
    private const int MaxLogs = 5;

    private readonly List<string> _logs = new List<string>();
    private string _text = "";
    private float _next;
    private float _logCooldown;
    private GUIStyle _style;

    public static void EnsureCreated()
    {
        if (UnityEngine.Object.FindObjectOfType<PortDiagnostics>() != null) return;
        var go = new GameObject("PortDiagnostics");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<PortDiagnostics>();
    }

    private void OnEnable()
    {
        Application.logMessageReceived += HandleLog;
    }

    private void OnDisable()
    {
        Application.logMessageReceived -= HandleLog;
    }

    private void HandleLog(string condition, string stackTrace, LogType type)
    {
        if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
        if (string.IsNullOrEmpty(condition)) return;
        if (condition.Contains("[Port]") && condition.Contains("解压")) return; // 首次解压进度不刷屏
        string line = condition.Replace("\r", " ").Replace("\n", " ");
        if (line.Length > 220) line = line.Substring(0, 220);
        if (_logs.Count > 0 && _logs[_logs.Count - 1] == line) return;
        _logs.Add(line);
        while (_logs.Count > MaxLogs) _logs.RemoveAt(0);
        if (Time.unscaledTime - _logCooldown > 1f)
        {
            _logCooldown = Time.unscaledTime;
            Debug.Log("[Port] 捕获运行时错误: " + line);
        }
    }

    private void Update()
    {
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 0.4f;
        try { _text = BuildText(); }
        catch (Exception e) { _text = "diag error: " + e.Message + "\n" + _logsTail(); }
    }

    private string _logsTail()
    {
        if (_logs.Count == 0) return "";
        var sb = new StringBuilder();
        for (int i = 0; i < _logs.Count; i++) sb.Append("\nERR ").Append(_logs[i]);
        return sb.ToString();
    }

    private string BuildText()
    {
        var sb = new StringBuilder();
        string pipe = "";
        try
        {
            var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            pipe = (rp != null) ? rp.GetType().Name : "Builtin";
        }
        catch { pipe = "?"; }

        sb.Append("Gfx=").Append(SystemInfo.graphicsDeviceType)
          .Append(" RP=").Append(pipe)
          .Append(" Screen=").Append(Screen.width).Append("x").Append(Screen.height)
          .Append(" Ori=").Append(Screen.orientation)
          .Append(" HUD[").Append(TouchHud.DebugInfo).Append("]")
          .Append(" FPS=").Append((1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime)).ToString("F0"));

        UnityEngine.SceneManagement.Scene sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();

        sb.Append("\nScene=").Append(sc.name).Append(" roots=").Append(sc.rootCount)
          .Append(" loaded=").Append(UnityEngine.SceneManagement.SceneManager.sceneCount)
          .Append(" Init=").Append(GameRoot.DebugInitStage);
        if (!string.IsNullOrEmpty(GameRoot.DebugInitError)) sb.Append(" InitErr=").Append(GameRoot.DebugInitError);
        if (!string.IsNullOrEmpty(SceneManager.DebugStage)) sb.Append(" Stage=").Append(SceneManager.DebugStage);
        if (!string.IsNullOrEmpty(SceneManager.LastError)) sb.Append(" ScnErr=").Append(SceneManager.LastError);

        // 相机
        Camera[] cams = null;
        try { cams = FindObjectsOfType<Camera>(true); } catch { cams = Camera.allCameras; }
        int camCount = cams != null ? cams.Length : 0;
        sb.Append("\nCams=").Append(camCount);
        if (cams != null)
        {
            int shown = 0;
            for (int i = 0; i < cams.Length && shown < 3; i++)
            {
                Camera c = cams[i];
                if (c == null) continue;
                sb.Append(" [").Append(c.name)
                  .Append(" en=").Append(c.enabled ? 1 : 0)
                  .Append(" act=").Append(c.gameObject.activeInHierarchy ? 1 : 0)
                  .Append(" dep=").Append(c.depth.ToString("F0"))
                  .Append(" clr=").Append(c.clearFlags)
                  .Append(" bg=").Append(ColorUtility.ToHtmlStringRGB(c.backgroundColor))
                  .Append(" tag=").Append(c.tag)
                  .Append(" rt=").Append(c.targetTexture != null ? "Y" : "N")
                  .Append(" mask=").Append(c.cullingMask.ToString("X"))
                  .Append(" pos=").Append(c.transform.position.ToString("F0"))
                  .Append("]");
                shown++;
            }
        }

        // UI 窗口
        try
        {
            var instField = typeof(SingletonT<UIManager>).GetField("_instance",
                BindingFlags.Static | BindingFlags.NonPublic);
            object ui = instField != null ? instField.GetValue(null) : null;
            if (ui == null) sb.Append("\nUI=<none>");
            else
            {
                var listField = typeof(UIManager).GetField("m_ShowUIList",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                IList list = listField != null ? listField.GetValue(ui) as IList : null;
                sb.Append("\nUI=");
                if (list == null) sb.Append("<null list>");
                else if (list.Count == 0) sb.Append("<empty>");
                else
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        object w = list[i];
                        if (w == null) { sb.Append("null,"); continue; }
                        object wt = null;
                        try
                        {
                            var p = w.GetType().GetProperty("m_WindowType",
                                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                            if (p != null) wt = p.GetValue(w);
                            else
                            {
                                var f = w.GetType().GetField("m_WindowType",
                                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                                if (f != null) wt = f.GetValue(w);
                            }
                        }
                        catch { }
                        sb.Append(wt != null ? wt.ToString() : w.GetType().Name).Append(",");
                    }
                }
            }
        }
        catch (Exception e) { sb.Append("\nUI=ERR " + e.Message); }

        if (!string.IsNullOrEmpty(TouchHud.RuntimeError)) sb.Append("\nHUDE=").Append(TouchHud.RuntimeError);
        sb.Append(_logsTail());
        return sb.ToString();
    }

    private void OnGUI()
    {
        if (string.IsNullOrEmpty(_text)) return;
        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.label);
            _style.wordWrap = true;
            _style.richText = false;
        }
        _style.fontSize = Mathf.Max(14, Mathf.RoundToInt(Screen.height / 56f));
        _style.normal.textColor = Color.yellow;
        float w = Screen.width * 0.92f;
        float h = Screen.height * 0.42f;
        GUI.color = new Color(0f, 0f, 0f, 0.72f);
        GUI.DrawTexture(new Rect(0f, 0f, w, h), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(8f, 6f, w - 16f, h - 12f), _text, _style);
    }
}
