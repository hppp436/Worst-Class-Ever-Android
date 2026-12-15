public class UI_CommonSettingContainer : UI_SettingPanel
{
	public UI_SettingDropBox languageItem;

	public UI_SettingSlider fovItem;

	public UI_SettingSlider mouseSensitivityItem;

	public UI_SettingSlider controllerSensitivityItem;

	public UI_SettingSlider leftStickDeadZoneItem;

	public UI_SettingSlider rightStickDeadZoneItem;

	public UI_SettingDropBox reduceCameraShakeItem;

	public UI_SettingDropBox gamepadSprintItem;

	public override void SetInfo()
	{
		languageItem.SetInfo(this);
		fovItem.SetInfo(this);
		mouseSensitivityItem.SetInfo(this);
		controllerSensitivityItem.SetInfo(this);
		leftStickDeadZoneItem.SetInfo(this);
		rightStickDeadZoneItem.SetInfo(this);
		reduceCameraShakeItem.SetInfo(this);
		gamepadSprintItem?.SetInfo(this);
	}
}
