using System.Collections.Generic;
using UnityEngine;

public class UpdateManager : MonoSingletonT<UpdateManager>
{
	private static readonly GameplayProbe.Group UpdateSamples = new GameplayProbe.Group("Gameplay.Entity.Update.");

	private static readonly GameplayProbe.Group FixedUpdateSamples = new GameplayProbe.Group("Gameplay.Entity.FixedUpdate.");

	private static readonly GameplayProbe.Group LateUpdateSamples = new GameplayProbe.Group("Gameplay.Entity.LateUpdate.");

	public bool allowLateUpdate = true;

	private static List<IEntityUpdate> updates;

	private static List<IEntityFixedUpdate> fixedUpdates;

	private static List<IEntityLateUpdate> lateUpdates;

	protected override void OnInit()
	{
		base.OnInit();
		updates = new List<IEntityUpdate>();
		fixedUpdates = new List<IEntityFixedUpdate>();
		lateUpdates = new List<IEntityLateUpdate>();
	}

	private void Update()
	{
		OnUpdate();
	}

	private void FixedUpdate()
	{
		OnFixedUpdate();
	}

	private void LateUpdate()
	{
		if (allowLateUpdate)
		{
			OnLateUpdate();
		}
	}

	private void OnUpdate()
	{
		bool flag = GameplayProbe.Enabled;
		for (int i = 0; i < updates.Count; i++)
		{
			IEntityUpdate entityUpdate = updates[i];
			if (flag)
			{
				using (UpdateSamples.Begin(entityUpdate.GetType(), entityUpdate as LogicObject))
				{
					entityUpdate.Update(Time.deltaTime);
				}
			}
			else
			{
				entityUpdate.Update(Time.deltaTime);
			}
		}
	}

	private void OnFixedUpdate()
	{
		bool flag = GameplayProbe.Enabled;
		for (int i = 0; i < fixedUpdates.Count; i++)
		{
			IEntityFixedUpdate entityFixedUpdate = fixedUpdates[i];
			if (flag)
			{
				using (FixedUpdateSamples.Begin(entityFixedUpdate.GetType(), entityFixedUpdate as LogicObject))
				{
					entityFixedUpdate.FixedUpdate(Time.fixedDeltaTime);
				}
			}
			else
			{
				entityFixedUpdate.FixedUpdate(Time.fixedDeltaTime);
			}
		}
	}

	private void OnLateUpdate()
	{
		bool flag = GameplayProbe.Enabled;
		for (int i = 0; i < lateUpdates.Count; i++)
		{
			IEntityLateUpdate entityLateUpdate = lateUpdates[i];
			if (flag)
			{
				using (LateUpdateSamples.Begin(entityLateUpdate.GetType(), entityLateUpdate as LogicObject))
				{
					entityLateUpdate.LateUpdate(Time.deltaTime);
				}
			}
			else
			{
				entityLateUpdate.LateUpdate(Time.deltaTime);
			}
		}
	}

	public static void AddUpdater(IEntityUpdate e)
	{
		if (!updates.Contains(e))
		{
			updates.Add(e);
		}
	}

	public static void AddFixedUpdater(IEntityFixedUpdate e)
	{
		if (!fixedUpdates.Contains(e))
		{
			fixedUpdates.Add(e);
		}
	}

	public static void AddLateUpdater(IEntityLateUpdate e)
	{
		if (!lateUpdates.Contains(e))
		{
			lateUpdates.Add(e);
		}
	}

	public static void RemoveUpdater(IEntityUpdate e)
	{
		if (updates.Contains(e))
		{
			updates.Remove(e);
		}
	}

	public static void RemoveFixedUpdater(IEntityFixedUpdate e)
	{
		if (fixedUpdates.Contains(e))
		{
			fixedUpdates.Remove(e);
		}
	}

	public static void RemoveLateUpdater(IEntityLateUpdate e)
	{
		if (lateUpdates.Contains(e))
		{
			lateUpdates.Remove(e);
		}
	}
}
