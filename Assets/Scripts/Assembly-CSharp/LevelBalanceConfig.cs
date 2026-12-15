using UnityEngine;
using cfg;

internal static class LevelBalanceConfig
{
	private static LevelBalance GetCurrent()
	{
		TbLevelBalance tbLevelBalance = Tables.TbLevelBalance;
		int key = (MonoSingletonT<ClassroomManager>.IsSingletonActive() ? MonoSingletonT<ClassroomManager>.Instance.currentFloor : 2);
		object obj = tbLevelBalance?.GetOrDefault(key);
		if (obj == null)
		{
			if (tbLevelBalance == null)
			{
				return null;
			}
			obj = tbLevelBalance.GetOrDefault(2);
		}
		return (LevelBalance)obj;
	}

	private static bool IsFemaleTeacher(Unit teacher)
	{
		if (teacher == null)
		{
			return false;
		}
		return teacher.ID == 1002;
	}

	public static float GetPassiveDrainMultiplier(Unit teacher)
	{
		LevelBalance current = GetCurrent();
		return Mathf.Max(0f, ((!IsFemaleTeacher(teacher)) ? current?.TeacherPassiveDrainMultiplierMale : current?.TeacherPassiveDrainMultiplierFemale) ?? 1f);
	}

	public static float GetSprintDrainMultiplier(Unit teacher)
	{
		LevelBalance current = GetCurrent();
		return Mathf.Max(0f, ((!IsFemaleTeacher(teacher)) ? current?.TeacherSprintDrainMultiplierMale : current?.TeacherSprintDrainMultiplierFemale) ?? 1f);
	}

	public static float GetBlackboardRecoveryRateMultiplier(Unit teacher)
	{
		LevelBalance current = GetCurrent();
		return Mathf.Max(0f, ((!IsFemaleTeacher(teacher)) ? current?.BlackboardRecoveryRateMultiplierMale : current?.BlackboardRecoveryRateMultiplierFemale) ?? 1f);
	}

	public static float GetSprintSpeedMultiplier(Unit teacher)
	{
		LevelBalance current = GetCurrent();
		return Mathf.Max(0f, ((!IsFemaleTeacher(teacher)) ? current?.TeacherSprintSpeedMultiplierMale : current?.TeacherSprintSpeedMultiplierFemale) ?? 1f);
	}

	public static float GetChalkThrowSpeed(Unit teacher)
	{
		LevelBalance current = GetCurrent();
		return Mathf.Max(1f, ((!IsFemaleTeacher(teacher)) ? current?.ChalkThrowSpeedMale : current?.ChalkThrowSpeedFemale) ?? 16f);
	}

	public static float GetEraserThrowSpeed(Unit teacher)
	{
		LevelBalance current = GetCurrent();
		return Mathf.Max(0.1f, ((!IsFemaleTeacher(teacher)) ? current?.EraserThrowSpeedMale : current?.EraserThrowSpeedFemale) ?? 16f);
	}
}
