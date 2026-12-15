using System.Collections.Generic;
using UnityEngine;

public sealed class ElevatorConfig : MonoBehaviour
{
	[Tooltip("这台电梯所属的楼层，楼层号由 ClassroomItem.floorIndex 配置。")]
	public ClassroomItem classroomItem;

	[Tooltip("Menu 返回走廊按钮的落点。位置是玩家脚下，朝向决定返回后的朝向。")]
	public Transform corridorReturnPoint;

	[Tooltip("播放按钮和开关门动画的 Animator")]
	public Animator animator;

	public List<ElevatorButtonConfig> buttons = new List<ElevatorButtonConfig>();

	[Tooltip("用于判定哪些玩家在轿厢内部，建议使用独立的 Trigger BoxCollider")]
	public BoxCollider cabinArea;

	[Tooltip("初始化后自动开门，场景里的门板仍按关闭位置摆放")]
	public bool openOnStart = true;

	public AnimationCurve cameraMoveCurve = new AnimationCurve(new Keyframe(0f, 0f, 0f, 0f), new Keyframe(0.5f, 1f, 0f, 0f), new Keyframe(1f, 0f, 0f, 0f));

	public int floorNumber
	{
		get
		{
			if (!(classroomItem != null))
			{
				return 0;
			}
			return classroomItem.floorIndex;
		}
	}

	public bool ContainsPlayer(Vector3 position)
	{
		if (cabinArea == null)
		{
			return false;
		}
		Vector3 vector = cabinArea.transform.InverseTransformPoint(position) - cabinArea.center;
		Vector3 vector2 = cabinArea.size * 0.5f;
		if (Mathf.Abs(vector.x) <= vector2.x + 0.02f && Mathf.Abs(vector.y) <= vector2.y + 0.02f)
		{
			return Mathf.Abs(vector.z) <= vector2.z + 0.02f;
		}
		return false;
	}
}
