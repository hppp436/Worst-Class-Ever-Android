using UnityEngine;

public class VendingMachineConfig : MonoBehaviour
{
	[Tooltip("非操场关卡使用的固定随机池。操场按楼层读取售货机池，人数倍率另算。")]
	public int randomPoolID;

	[Min(0.01f)]
	[Tooltip("垃圾桶盖单程开合时长（秒）。")]
	public float trashCanLidMoveDuration = 0.25f;

	public int GetRandomPoolId(int floor, int studentCount)
	{
		if (floor != 1)
		{
			return randomPoolID;
		}
		return StudentRandomPoolIds.GetExistingId(floor, studentCount, 1);
	}
}
