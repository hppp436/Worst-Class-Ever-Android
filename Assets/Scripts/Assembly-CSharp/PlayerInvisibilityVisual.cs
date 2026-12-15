using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class PlayerInvisibilityVisual
{
	private sealed class RendererState
	{
		public Renderer renderer;

		public Material[] materials;

		public MaterialPropertyBlock[] propertyBlocks;

		public ShadowCastingMode shadows;

		public bool receiveShadows;
	}

	private static readonly int MaskID = Shader.PropertyToID("_CloakMask");

	private static readonly int MaskSTID = Shader.PropertyToID("_CloakMask_ST");

	private static readonly int CutoffID = Shader.PropertyToID("_CloakCutoff");

	private static readonly int GroupID = Shader.PropertyToID("_CloakGroup");

	private static readonly int VisibilityID = Shader.PropertyToID("_CloakVisibility");

	private static readonly HashSet<int> activeGroups = new HashSet<int>();

	private static Material template;

	private static Material cloakMaterial;

	private readonly List<RendererState> renderers = new List<RendererState>();

	private bool applied;

	private float visibility;

	private MaterialPropertyBlock updateBlock;

	private int group;

	internal static bool HasActiveCloaks => activeGroups.Count != 0;

	internal static Material RuntimeMaterial
	{
		get
		{
			if (cloakMaterial != null)
			{
				return cloakMaterial;
			}
			if (template == null)
			{
				template = Resources.Load<Material>("PlayerInvisibility");
			}
			if (template == null)
			{
				return null;
			}
			cloakMaterial = new Material(template)
			{
				name = "PlayerInvisibility (Runtime)",
				hideFlags = HideFlags.DontSave
			};
			((GameRoot.Inst != null) ? ConfigManager.PlayerSetting : null)?.invisibilityPotion?.ApplyTo(cloakMaterial);
			Application.quitting += ReleaseRuntimeMaterial;
			return cloakMaterial;
		}
	}

	public static void ResetPreview()
	{
		if (!(cloakMaterial == null) && !(template == null))
		{
			cloakMaterial.CopyPropertiesFromMaterial(template);
			((GameRoot.Inst != null) ? ConfigManager.PlayerSetting : null)?.invisibilityPotion?.ApplyTo(cloakMaterial);
		}
	}

	private static void ReleaseRuntimeMaterial()
	{
		Application.quitting -= ReleaseRuntimeMaterial;
		if (cloakMaterial != null)
		{
			Object.Destroy(cloakMaterial);
		}
		cloakMaterial = null;
		activeGroups.Clear();
	}

	internal void Apply(ObjectModel model, float initialVisibility)
	{
		if (applied || model == null)
		{
			return;
		}
		Material runtimeMaterial = RuntimeMaterial;
		if (runtimeMaterial == null)
		{
			Debug.LogError("缺少 Resources/PlayerInvisibility 隐身材质。", model);
			return;
		}
		group = 1;
		while (!activeGroups.Add(group))
		{
			group++;
		}
		applied = true;
		visibility = initialVisibility;
		Renderer[] componentsInChildren = model.GetComponentsInChildren<Renderer>(includeInactive: true);
		foreach (Renderer renderer in componentsInChildren)
		{
			if ((!(renderer is SkinnedMeshRenderer) && !(renderer is MeshRenderer)) || renderer.GetComponentInParent<ObjectModel>() != model || renderer.GetComponent<TMP_Text>() != null)
			{
				continue;
			}
			Material[] sharedMaterials = renderer.sharedMaterials;
			if (sharedMaterials.Length == 0)
			{
				continue;
			}
			RendererState rendererState = new RendererState
			{
				renderer = renderer,
				materials = sharedMaterials,
				propertyBlocks = new MaterialPropertyBlock[sharedMaterials.Length],
				shadows = renderer.shadowCastingMode,
				receiveShadows = renderer.receiveShadows
			};
			Material[] array = new Material[sharedMaterials.Length];
			for (int j = 0; j < sharedMaterials.Length; j++)
			{
				MaterialPropertyBlock materialPropertyBlock = new MaterialPropertyBlock();
				renderer.GetPropertyBlock(materialPropertyBlock, j);
				rendererState.propertyBlocks[j] = materialPropertyBlock;
				Material material = sharedMaterials[j];
				if (!(material == null))
				{
					array[j] = runtimeMaterial;
					MaterialPropertyBlock materialPropertyBlock2 = new MaterialPropertyBlock();
					renderer.GetPropertyBlock(materialPropertyBlock2, j);
					if (materialPropertyBlock2.isEmpty)
					{
						renderer.GetPropertyBlock(materialPropertyBlock2);
					}
					string text = (material.HasProperty("_MainTex") ? "_MainTex" : (material.HasProperty("_BaseMap") ? "_BaseMap" : null));
					Texture texture = ((text != null) ? material.GetTexture(text) : null);
					Vector2 vector = ((text != null) ? material.GetTextureScale(text) : Vector2.one);
					Vector2 vector2 = ((text != null) ? material.GetTextureOffset(text) : Vector2.zero);
					materialPropertyBlock2.SetTexture(MaskID, (texture != null) ? texture : Texture2D.whiteTexture);
					materialPropertyBlock2.SetVector(MaskSTID, new Vector4(vector.x, vector.y, vector2.x, vector2.y));
					materialPropertyBlock2.SetFloat(CutoffID, material.HasProperty("_Cutoff") ? material.GetFloat("_Cutoff") : 0f);
					materialPropertyBlock2.SetFloat(GroupID, group);
					materialPropertyBlock2.SetFloat(VisibilityID, visibility);
					renderer.SetPropertyBlock(materialPropertyBlock2, j);
				}
			}
			renderer.sharedMaterials = array;
			renderer.shadowCastingMode = ShadowCastingMode.Off;
			renderer.receiveShadows = false;
			renderers.Add(rendererState);
		}
	}

	internal void SetVisibility(float value)
	{
		if (!applied || value == visibility)
		{
			return;
		}
		visibility = value;
		if (updateBlock == null)
		{
			updateBlock = new MaterialPropertyBlock();
		}
		foreach (RendererState renderer in renderers)
		{
			if (renderer.renderer == null)
			{
				continue;
			}
			for (int i = 0; i < renderer.materials.Length; i++)
			{
				if (!(renderer.materials[i] == null))
				{
					renderer.renderer.GetPropertyBlock(updateBlock, i);
					updateBlock.SetFloat(VisibilityID, value);
					renderer.renderer.SetPropertyBlock(updateBlock, i);
				}
			}
		}
	}

	internal void Restore()
	{
		if (!applied)
		{
			return;
		}
		foreach (RendererState renderer in renderers)
		{
			if (!(renderer.renderer == null))
			{
				renderer.renderer.sharedMaterials = renderer.materials;
				renderer.renderer.shadowCastingMode = renderer.shadows;
				renderer.renderer.receiveShadows = renderer.receiveShadows;
				for (int i = 0; i < renderer.propertyBlocks.Length; i++)
				{
					MaterialPropertyBlock materialPropertyBlock = renderer.propertyBlocks[i];
					renderer.renderer.SetPropertyBlock(materialPropertyBlock.isEmpty ? null : materialPropertyBlock, i);
				}
			}
		}
		renderers.Clear();
		activeGroups.Remove(group);
		group = 0;
		applied = false;
	}
}
