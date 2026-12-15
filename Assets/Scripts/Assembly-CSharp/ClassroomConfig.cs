using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

public class ClassroomConfig : MonoBehaviour
{
	public List<ClassroomItem> classroomTransList = new List<ClassroomItem>();

	[SerializeField]
	private CleaningFloorSunset cleaningSunset;

	private readonly Dictionary<int, GameObject> mFloorRoots = new Dictionary<int, GameObject>();

	private bool mInitializationAttempted;

	private bool mVisibilityInitialized;

	private int mCurrentFloor;

	private int mPreparedFloor;

	private readonly List<GameObject> mOutsideRoots = new List<GameObject>();

	private readonly Dictionary<GameObject, bool> mClassHiddenRoots = new Dictionary<GameObject, bool>();

	private bool mClassSessionActive;

	private int mClassSessionFloor;

	public static ClassroomConfig Active { get; private set; }

	internal int VisibleFloor
	{
		get
		{
			if (!mClassSessionActive)
			{
				return mCurrentFloor;
			}
			return mClassSessionFloor;
		}
	}

	internal double CleaningElevatorArrivalTime { get; private set; } = double.NegativeInfinity;

	private void Awake()
	{
		Active = this;
		CacheOutsideRoots();
	}

	private void OnEnable()
	{
		if (mVisibilityInitialized)
		{
			UpdateFloorLighting();
		}
	}

	private void OnDisable()
	{
		cleaningSunset?.SetActive(value: false);
	}

	private void UpdateFloorLighting()
	{
		cleaningSunset?.SetActive(base.isActiveAndEnabled && mCurrentFloor == 12);
	}

	private void OnDestroy()
	{
		if (Active == this)
		{
			Active = null;
		}
	}

	public void InitializeFloorVisibility()
	{
		if (mInitializationAttempted)
		{
			return;
		}
		mInitializationAttempted = true;
		CacheFloorRoots();
		UnitManager instance = MonoSingletonT<UnitManager>.Instance;
		int num = ((!(instance != null) || instance.localPlayer == null) ? 2 : (instance.localPlayer.LastArrivedFloor ?? 2));
		if (!mFloorRoots.ContainsKey(num))
		{
			Debug.LogWarning($"本地玩家所在的 {num} 楼缺少 ClassroomItem，保留场景原有显示状态。", this);
			return;
		}
		mCurrentFloor = num;
		mPreparedFloor = 0;
		mVisibilityInitialized = true;
		UpdateFloorLighting();
		if (instance != null && instance.unitsDict != null)
		{
			foreach (Unit value in instance.unitsDict.Values)
			{
				ElevatorComponent elevatorComponent = value?.GetComponent<ElevatorComponent>();
				if (elevatorComponent != null && !(elevatorComponent.Config == null) && elevatorComponent.Config.floorNumber == num)
				{
					int selectedFloor = elevatorComponent.SelectedFloor;
					if (selectedFloor != num && mFloorRoots.ContainsKey(selectedFloor))
					{
						mPreparedFloor = selectedFloor;
					}
					break;
				}
			}
		}
		ApplyFloorVisibility();
		if (MonoSingletonT<ClassroomManager>.IsSingletonActive())
		{
			ApplyClassSessionVisibility(MonoSingletonT<ClassroomManager>.Instance.curState, MonoSingletonT<ClassroomManager>.Instance.currentFloor);
		}
	}

	private void CacheOutsideRoots()
	{
		mOutsideRoots.Clear();
		GameObject[] rootGameObjects = base.gameObject.scene.GetRootGameObjects();
		for (int i = 0; i < rootGameObjects.Length; i++)
		{
			Transform[] componentsInChildren = rootGameObjects[i].GetComponentsInChildren<Transform>(includeInactive: true);
			foreach (Transform transform in componentsInChildren)
			{
				if (transform.name != "environment" && transform.name != "enviroment")
				{
					continue;
				}
				foreach (Transform item in transform)
				{
					if (item.name == "outside" || item.name.StartsWith("outside ("))
					{
						mOutsideRoots.Add(item.gameObject);
					}
				}
			}
		}
	}

	public void ApplyClassSessionVisibility(EClassroomState state, int floor)
	{
		if (!mVisibilityInitialized)
		{
			return;
		}
		bool flag = state == EClassroomState.Prepare || state == EClassroomState.Classing;
		if (flag && mClassSessionActive)
		{
			floor = mClassSessionFloor;
		}
		ClassroomItem classroomByFloor = GetClassroomByFloor(floor);
		Transform transform = ((classroomByFloor != null) ? classroomByFloor.transform : null);
		while (transform != null && transform.parent != base.transform)
		{
			transform = transform.parent;
		}
		bool flag2 = flag && transform != null;
		HashSet<GameObject> hashSet = new HashSet<GameObject>();
		if (flag2)
		{
			foreach (GameObject mOutsideRoot in mOutsideRoots)
			{
				if (mOutsideRoot != null && !transform.IsChildOf(mOutsideRoot.transform))
				{
					hashSet.Add(mOutsideRoot);
				}
			}
			foreach (Transform item in base.transform)
			{
				if (item != transform)
				{
					hashSet.Add(item.gameObject);
				}
			}
		}
		List<GameObject> list = new List<GameObject>();
		foreach (KeyValuePair<GameObject, bool> mClassHiddenRoot in mClassHiddenRoots)
		{
			if (!(mClassHiddenRoot.Key == null) && !hashSet.Contains(mClassHiddenRoot.Key))
			{
				if (mClassHiddenRoot.Key.activeSelf != mClassHiddenRoot.Value)
				{
					mClassHiddenRoot.Key.SetActive(mClassHiddenRoot.Value);
				}
				list.Add(mClassHiddenRoot.Key);
			}
		}
		foreach (GameObject item2 in list)
		{
			mClassHiddenRoots.Remove(item2);
		}
		foreach (GameObject item3 in hashSet)
		{
			if (!mClassHiddenRoots.ContainsKey(item3))
			{
				mClassHiddenRoots.Add(item3, item3.activeSelf);
			}
			if (item3.activeSelf)
			{
				item3.SetActive(value: false);
			}
		}
		mClassSessionActive = flag2;
		mClassSessionFloor = (flag2 ? floor : 0);
		ApplyFloorVisibility();
	}

	public void UpdatePreparedFloor(int sourceFloor, int targetFloor)
	{
		if (mVisibilityInitialized && sourceFloor == mCurrentFloor && (targetFloor == 0 || mFloorRoots.ContainsKey(targetFloor)))
		{
			int num = ((targetFloor != mCurrentFloor) ? targetFloor : 0);
			if (mPreparedFloor != num)
			{
				mPreparedFloor = num;
				ApplyFloorVisibility();
			}
		}
	}

	public void PrepareFloorForTransfer(int floor)
	{
		if (mVisibilityInitialized && mFloorRoots.ContainsKey(floor))
		{
			int num = ((floor != mCurrentFloor) ? floor : 0);
			if (mPreparedFloor != num)
			{
				mPreparedFloor = num;
				ApplyFloorVisibility();
			}
		}
	}

	public void CompleteFloorTransfer(int floor, bool byElevator = false)
	{
		if (mVisibilityInitialized && mFloorRoots.ContainsKey(floor) && (mCurrentFloor != floor || mPreparedFloor != 0))
		{
			if (mCurrentFloor != floor)
			{
				CleaningElevatorArrivalTime = ((byElevator && floor == 12) ? Time.realtimeSinceStartupAsDouble : double.NegativeInfinity);
			}
			mCurrentFloor = floor;
			mPreparedFloor = 0;
			UpdateFloorLighting();
			ApplyFloorVisibility();
		}
	}

	private void CacheFloorRoots()
	{
		mFloorRoots.Clear();
		if (classroomTransList == null)
		{
			return;
		}
		for (int i = 0; i < classroomTransList.Count; i++)
		{
			ClassroomItem classroomItem = classroomTransList[i];
			if (classroomItem == null)
			{
				continue;
			}
			if (classroomItem.floorIndex <= 0 || mFloorRoots.ContainsKey(classroomItem.floorIndex))
			{
				Debug.LogWarning($"楼层编号 {classroomItem.floorIndex} 无效或重复，跳过该 ClassroomItem 的显示控制。", classroomItem);
				continue;
			}
			GameObject gameObject = classroomItem.HideRoot;
			if (gameObject == null)
			{
				if (classroomItem.floorIndex != 1)
				{
					Debug.LogWarning($"{classroomItem.floorIndex} 楼未配置 HideRoot，保留该房间原有显示状态。", classroomItem);
				}
			}
			else if (!IsSafeHideRoot(classroomItem, gameObject.transform))
			{
				Debug.LogWarning($"{classroomItem.floorIndex} 楼的 HideRoot 包含控制节点、电梯或与其他楼层重叠，跳过该显示根。", classroomItem);
				gameObject = null;
			}
			mFloorRoots.Add(classroomItem.floorIndex, gameObject);
		}
	}

	private bool IsSafeHideRoot(ClassroomItem classroom, Transform hideRoot)
	{
		if (base.transform.IsChildOf(hideRoot) || classroom.transform.IsChildOf(hideRoot) || hideRoot.GetComponentInChildren<ElevatorConfig>(includeInactive: true) != null || hideRoot.GetComponentInChildren<ElevatorButtonConfig>(includeInactive: true) != null)
		{
			return false;
		}
		for (int i = 0; i < classroomTransList.Count; i++)
		{
			ClassroomItem classroomItem = classroomTransList[i];
			if (classroomItem == null || classroomItem == classroom)
			{
				continue;
			}
			if (classroomItem.transform.IsChildOf(hideRoot))
			{
				return false;
			}
			if (!(classroomItem.HideRoot == null))
			{
				Transform transform = classroomItem.HideRoot.transform;
				if (hideRoot.IsChildOf(transform) || transform.IsChildOf(hideRoot))
				{
					return false;
				}
			}
		}
		return true;
	}

	private void ApplyFloorVisibility()
	{
		if (mPreparedFloor == 13 || mCurrentFloor == 13)
		{
			ConfigManager.PreloadDoodleBrushAsync().Forget();
		}
		foreach (KeyValuePair<int, GameObject> mFloorRoot in mFloorRoots)
		{
			GameObject value = mFloorRoot.Value;
			if (!(value == null))
			{
				bool flag = (mClassSessionActive ? (mFloorRoot.Key == mClassSessionFloor) : (mFloorRoot.Key == 1 || mFloorRoot.Key == mCurrentFloor || mFloorRoot.Key == mPreparedFloor));
				if (value.activeSelf != flag)
				{
					value.SetActive(flag);
				}
			}
		}
	}

	internal ClassroomItem FindInterior(Vector3 position)
	{
		if (classroomTransList != null)
		{
			foreach (ClassroomItem classroomTrans in classroomTransList)
			{
				if (classroomTrans != null && classroomTrans.Contains(position))
				{
					return classroomTrans;
				}
			}
		}
		return null;
	}

	public ClassroomItem GetClassroomByFloor(int floor)
	{
		if (floor <= 0 || classroomTransList == null)
		{
			return null;
		}
		for (int i = 0; i < classroomTransList.Count; i++)
		{
			ClassroomItem classroomItem = classroomTransList[i];
			if (classroomItem != null && classroomItem.floorIndex == floor)
			{
				return classroomItem;
			}
		}
		return null;
	}
}
