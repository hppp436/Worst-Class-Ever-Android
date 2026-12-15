using UnityEngine;

public sealed class GroundItemMovementComponent : UnitComponent
{
	private static readonly int PlayerBodyLayers = LayerMask.GetMask("Player", "PlayerSelf");

	private bool isThrowing;

	public override void OnBindObj(ObjectModel obj)
	{
		base.OnBindObj(obj);
		RefreshCollisionLayers();
	}

	internal void SetThrowing(bool throwing)
	{
		if (isThrowing != throwing)
		{
			isThrowing = throwing;
			RefreshCollisionLayers();
		}
	}

	internal void RefreshCollisionLayers()
	{
		if (base.owner.model != null)
		{
			base.owner.model.SetSolidColliderExclusions(PlayerBodyLayers, !isThrowing);
		}
	}

	public override void OnDisBindObj(ObjectModel obj)
	{
		obj.SetSolidColliderExclusions(PlayerBodyLayers, exclude: false);
		base.OnDisBindObj(obj);
	}

	public override void OnRecycle()
	{
		isThrowing = false;
		base.owner = null;
		base.OnRecycle();
	}
}
