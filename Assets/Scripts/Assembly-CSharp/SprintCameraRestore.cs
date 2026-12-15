using UnityEngine;

[DefaultExecutionOrder(-31000)]
public sealed class SprintCameraRestore : MonoBehaviour
{
	public SprintVisualFeedback Target { private get; set; }

	private void Update()
	{
		Target?.RestoreBeforeUpdate();
	}

	private void OnDisable()
	{
		Target?.RestoreBeforeUpdate();
	}
}
