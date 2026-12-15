using UnityEngine;

public class LocomotionComponent : UnitComponent
{
	private TransformData mTransformData;

	private RoleData mRoleData;

	private Quaternion sampledRotation;

	private Vector3 sampledEulerAngles;

	internal override bool ShouldRunUpdate
	{
		get
		{
			if (!base.HasInactiveModel)
			{
				return true;
			}
			if (mTransformData == null && mRoleData == null)
			{
				return false;
			}
			base.owner.transform.GetPositionAndRotation(out var position, out var rotation);
			Vector3 eulerAngles = GetEulerAngles(rotation);
			if (mTransformData == null || (position.Equals(mTransformData.Position) && eulerAngles.Equals(mTransformData.Rotation)))
			{
				if (mRoleData != null)
				{
					if (position.Equals(mRoleData.NetData.Position))
					{
						return !eulerAngles.Equals(mRoleData.NetData.Rotation);
					}
					return true;
				}
				return false;
			}
			return true;
		}
	}

	public override void Init(Unit unit)
	{
		base.Init(unit);
		mTransformData = base.owner.GetData<TransformData>();
		mRoleData = base.owner.GetData<RoleData>();
	}

	public override void OnBindObj(ObjectModel obj)
	{
		base.OnBindObj(obj);
		if (base.owner.transform != null)
		{
			base.owner.transform.position = mTransformData.Position;
			base.owner.transform.eulerAngles = mTransformData.Rotation;
		}
	}

	public void SetPosition(Vector3 position)
	{
		if (base.owner.transform != null && base.owner.transform.position != position)
		{
			base.owner.transform.position = position;
			RoleData roleData = mRoleData;
			if (roleData != null && roleData.NetData.ToiletFoodLeftovers)
			{
				base.owner.GetComponent<ToiletFoodComponent>()?.OnLooseItemMoved(position);
			}
		}
		if (mTransformData != null)
		{
			mTransformData.Position = position;
		}
	}

	public void SetRotation(Vector3 rotation)
	{
		if (base.owner.transform != null && base.owner.transform.eulerAngles != rotation)
		{
			base.owner.transform.eulerAngles = rotation;
		}
		if (mTransformData != null)
		{
			mTransformData.Rotation = rotation;
		}
	}

	public void SetHeadRotation(Vector3 rotation)
	{
		if (!base.owner.IsStun)
		{
			Transform partRoot = base.owner.GetPartRoot(EUnitPartType.HeadPosition);
			if (partRoot != null && partRoot.eulerAngles != rotation)
			{
				partRoot.eulerAngles = rotation;
			}
			mTransformData.HeadRotation = rotation;
		}
	}

	public override void OnRecycle()
	{
		base.OnRecycle();
		mTransformData = null;
		mRoleData = null;
	}

	private Vector3 GetEulerAngles(Quaternion rotation)
	{
		if (!rotation.Equals(sampledRotation))
		{
			sampledRotation = rotation;
			sampledEulerAngles = rotation.eulerAngles;
		}
		return sampledEulerAngles;
	}

	public override void OnUpdate(float iDt)
	{
		base.OnUpdate(iDt);
		Transform transform = base.owner.transform;
		if (!(transform == null) && (mTransformData != null || mRoleData != null))
		{
			transform.GetPositionAndRotation(out var position, out var rotation);
			Vector3 eulerAngles = GetEulerAngles(rotation);
			if (mTransformData != null)
			{
				mTransformData.Position = position;
				mTransformData.Rotation = eulerAngles;
			}
			if (mRoleData != null)
			{
				mRoleData.NetData.Position = position;
				mRoleData.NetData.Rotation = eulerAngles;
			}
		}
	}
}
