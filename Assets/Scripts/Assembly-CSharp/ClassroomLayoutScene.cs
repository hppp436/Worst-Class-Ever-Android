using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class ClassroomLayoutScene
{
	private static readonly HashSet<string> loadingPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	internal static async UniTask<Scene> LoadAsync(string path, Func<bool> isCurrent)
	{
		if (!isCurrent())
		{
			return default;
		}
		while (!loadingPaths.Add(path))
		{
			await UniTask.NextFrame();
			if (!isCurrent())
			{
				return default;
			}
		}
		Scene result = default;
		UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnLoaded;
		try
		{
			AsyncOperation asyncOperation = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(path, LoadSceneMode.Additive);
			if (asyncOperation == null)
			{
				return default;
			}
			await asyncOperation;
			return result;
		}
		catch (Exception exception)
		{
			Debug.LogException(exception);
			Unload(result);
			return default;
		}
		finally
		{
			UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnLoaded;
			loadingPaths.Remove(path);
		}
		void OnLoaded(Scene scene, LoadSceneMode mode)
		{
			if (mode == LoadSceneMode.Additive && string.Equals(scene.path, path, StringComparison.OrdinalIgnoreCase))
			{
				result = scene;
			}
		}
	}

	internal static void Unload(Scene scene)
	{
		if (scene.IsValid() && scene.isLoaded)
		{
			UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
		}
	}
}
