using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 移植补丁：修复进入房间/场景后黑屏。
/// 1. 每帧检查主相机：确保启用、深度正常、未被误关；场景切换后重新激活 MainCamera。
/// 2. 兜底：若一段时间内没有任何已启用相机，保留启动场景的 temp_camera 不被隐藏。
/// </summary>
public class PortCameraFix : MonoBehaviour
{
    private Camera _tempCamera;
    private float _elapsed;

    public static void EnsureCreated()
    {
        if (Object.FindObjectOfType<PortCameraFix>() != null) return;
        var go = new GameObject("PortCameraFix");
        Object.DontDestroyOnLoad(go);
        go.AddComponent<PortCameraFix>();
    }

    private void Start()
    {
        // 记录启动场景的兜底相机（temp_camera），场景加载后若主相机没起来就用它
        var cams = FindObjectsOfType<Camera>(true);
        for (int i = 0; i < cams.Length; i++)
        {
            if (cams[i].name == "temp_camera") { _tempCamera = cams[i]; break; }
        }
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // 场景刚加载完，给主相机 Job 一点时间实例化，之后再检查
        StopCoroutine(nameof(DelayedCameraCheck));
        StartCoroutine(nameof(DelayedCameraCheck));
    }

    private IEnumerator DelayedCameraCheck()
    {
        yield return new WaitForSeconds(0.3f);
        EnsureMainCamera();
        yield return new WaitForSeconds(0.7f);
        EnsureMainCamera();
    }

    private void Update()
    {
        _elapsed += Time.unscaledDeltaTime;
        EnsureMainCamera();
    }

    private void EnsureMainCamera()
    {
        var cams = FindObjectsOfType<Camera>(true);
        Camera main = null;
        int enabledCount = 0;
        for (int i = 0; i < cams.Length; i++)
        {
            if (cams[i] == null) continue;
            if (cams[i].enabled && cams[i].gameObject.activeInHierarchy) enabledCount++;
            if (cams[i].tag == "MainCamera") main = cams[i];
        }

        if (main != null)
        {
            if (!main.gameObject.activeSelf) main.gameObject.SetActive(true);
            if (!main.enabled) main.enabled = true;
            // 主相机深度保持为正，避免被兜底相机盖掉画面
            if (main.depth < 0) main.depth = 0;
            return;
        }

        // 没有主相机：若存在已启用相机就不动；否则用启动场景兜底相机
        if (enabledCount == 0 && _tempCamera != null)
        {
            if (!_tempCamera.gameObject.activeSelf) _tempCamera.gameObject.SetActive(true);
            if (!_tempCamera.enabled) _tempCamera.enabled = true;
        }
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }
}
