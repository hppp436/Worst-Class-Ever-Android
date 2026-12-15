using System.Collections.Generic;
using cfg;

public static class StudentRandomPoolIds
{
	private const int DrawerInitialLarge = 1;

	private const int DrawerInitialSmall = 2;

	private const int DrawerRefill = 3;

	public const int PlaygroundVending = 1;

	public const int PlaygroundIceBoxInitial = 2;

	public const int PlaygroundIceBoxRefill = 3;

	public const int Snake = 1;

	public const int TetrisReward = 2;

	public const int BreakoutReward = 3;

	public const int GoldMinerReward = 4;

	public const int ConveyorInitial = 1;

	public const int ConveyorRefill = 2;

	public const int ExamFallbackSnack = 4;

	private const int FloorIdStep = 10000;

	public static int GetId(int floor, int studentCount, int sequence)
	{
		if (studentCount < 1 || sequence < 1 || sequence > 99)
		{
			return 0;
		}
		return ((floor >= 1 && floor <= 12) ? floor : 2) * 10000 + sequence;
	}

	public static int GetExistingId(int floor, int studentCount, int sequence)
	{
		int id = GetId(floor, studentCount, sequence);
		if (id <= 0 || Tables.TbRandomPool?.GetOrDefault(id) == null)
		{
			return 0;
		}
		return id;
	}

	public static List<int> GetInitialPoolIds(int floor, int studentCount)
	{
		List<int> list = new List<int>(2);
		if (!UsesDrawerPools(floor))
		{
			return list;
		}
		if (floor == 9)
		{
			int existingId = GetExistingId(floor, studentCount, 1);
			if (existingId != 0)
			{
				list.Add(existingId);
			}
			return list;
		}
		int existingId2 = GetExistingId(floor, studentCount, 1);
		int existingId3 = GetExistingId(floor, studentCount, 2);
		if (existingId2 != 0)
		{
			list.Add(existingId2);
		}
		if (existingId3 != 0)
		{
			list.Add(existingId3);
		}
		return list;
	}

	public static int GetDrawerRefillId(int floor, int studentCount)
	{
		if (!UsesDrawerPools(floor))
		{
			return 0;
		}
		int sequence = ((floor == 9) ? 2 : 3);
		return GetExistingId(floor, studentCount, sequence);
	}

	private static bool UsesDrawerPools(int floor)
	{
		if (floor != 1)
		{
			return floor != 5;
		}
		return false;
	}
}
