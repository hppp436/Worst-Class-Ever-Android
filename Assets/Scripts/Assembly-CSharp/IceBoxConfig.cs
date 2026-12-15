using UnityEngine;

public class IceBoxConfig : MonoBehaviour
{
	[Tooltip("非操场关卡使用的固定随机池。操场按楼层分别读取初始池和补货池，人数倍率另算。")]
	public int randomPool;

	[Tooltip("箱腔的本地范围，用于判断趴下的学生是否在箱内。")]
	public Bounds interiorBounds;

	public int GetRandomPoolId(int floor, int studentCount, bool initialStock)
	{
		if (floor != 1)
		{
			return randomPool;
		}
		return StudentRandomPoolIds.GetExistingId(floor, studentCount, initialStock ? 2 : 3);
	}
}
