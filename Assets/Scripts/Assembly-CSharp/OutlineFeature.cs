using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Volumes;

public class OutlineFeature : ScriptableRendererFeature
{
	private class OutlinePass : ScriptableRenderPass
	{
		private static readonly List<ShaderTagId> _shaderTagIds = new List<ShaderTagId>
		{
			new ShaderTagId("SRPDefaultUnlit"),
			new ShaderTagId("UniversalForward"),
			new ShaderTagId("UniversalForwardOnly")
		};

		private static readonly int _outlineMaskId = Shader.PropertyToID("_OutlineMask");

		private static readonly int _outlineColorId = Shader.PropertyToID("_OutlineColor");

		private static readonly int _outlineWidthId = Shader.PropertyToID("_OutlineWidth");

		private readonly OutlineSettings _defaultSettings;

		private Material _outlineMaterial;

		private FilteringSettings _filteringSettings;

		private readonly MaterialPropertyBlock _propertyBlock;

		private RTHandle _outlineMaskRT;

		public OutlinePass(Material outlineMaterial, OutlineSettings defaultSettings)
		{
			base.renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
			_outlineMaterial = outlineMaterial;
			_defaultSettings = defaultSettings;
			_propertyBlock = new MaterialPropertyBlock();
			_filteringSettings = new FilteringSettings(RenderQueueRange.all, -1, (uint)_defaultSettings.outlineRenderingLayerMask);
		}

		public void Dispose()
		{
			_outlineMaskRT?.Release();
			_outlineMaskRT = null;
		}

		public void SetMaterial(Material material)
		{
			_outlineMaterial = material;
		}

		public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
		{
			ResetTarget();
			RenderTextureDescriptor descriptor = renderingData.cameraData.cameraTargetDescriptor;
			descriptor.msaaSamples = 1;
			descriptor.depthBufferBits = 0;
			descriptor.colorFormat = RenderTextureFormat.ARGB32;
			RenderingUtils.ReAllocateIfNeeded(ref _outlineMaskRT, in descriptor, FilterMode.Point, TextureWrapMode.Repeat, isShadowMap: false, 1, 0f, "_OutlineMaskRT");
		}

		public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
		{
			CommandBuffer commandBuffer = CommandBufferPool.Get("Outline");
			commandBuffer.SetRenderTarget(_outlineMaskRT);
			commandBuffer.ClearRenderTarget(clearDepth: true, clearColor: true, Color.clear);
			DrawingSettings drawSettings = CreateDrawingSettings(_shaderTagIds, ref renderingData, SortingCriteria.None);
			RendererListParams param = new RendererListParams(renderingData.cullResults, drawSettings, _filteringSettings);
			RendererList rendererList = context.CreateRendererList(ref param);
			commandBuffer.DrawRendererList(rendererList);
			commandBuffer.SetRenderTarget(renderingData.cameraData.renderer.cameraColorTargetHandle);
			_propertyBlock.SetTexture(_outlineMaskId, _outlineMaskRT);
			commandBuffer.DrawProcedural(Matrix4x4.identity, _outlineMaterial, 0, MeshTopology.Triangles, 3, 1, _propertyBlock);
			context.ExecuteCommandBuffer(commandBuffer);
			commandBuffer.Clear();
			CommandBufferPool.Release(commandBuffer);
		}

		public override void OnCameraCleanup(CommandBuffer cmd)
		{
		}

		public bool PrepareForCamera(int cameraCullingMask)
		{
			Outline component = VolumeManager.instance.stack.GetComponent<Outline>();
			bool flag = component != null && component.isActive.value;
			uint num = ((flag && component.outlineRenderingLayerMask.overrideState) ? component.outlineRenderingLayerMask.value : ((uint)_defaultSettings.outlineRenderingLayerMask));
			if (num == 0 || (num == 2 && !ObjectModel.HasOutlineTarget(cameraCullingMask)))
			{
				return false;
			}
			_filteringSettings.renderingLayerMask = num;
			Color value = ((flag && component.outlineColor.overrideState) ? component.outlineColor.value : _defaultSettings.outlineColor);
			float value2 = ((flag && component.outlineWidth.overrideState) ? component.outlineWidth.value : _defaultSettings.outlineWidth);
			_outlineMaterial.SetColor(_outlineColorId, value);
			_outlineMaterial.SetFloat(_outlineWidthId, value2);
			return true;
		}
	}

	[SerializeField]
	private Shader shader;

	[SerializeField]
	private OutlineSettings settings;

	private OutlinePass _outlinePass;

	private Material _outlineMaterial;

	public override void Create()
	{
		if (!shader || !shader.isSupported)
		{
			Debug.LogWarning("OutlineFeature: Missing or unsupported Outline Shader.");
			return;
		}
		CreateMaterial();
		_outlinePass = new OutlinePass(_outlineMaterial, settings);
	}

	public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
	{
		ref CameraData cameraData = ref renderingData.cameraData;
		if (cameraData.cameraType != CameraType.Game || cameraData.renderType != CameraRenderType.Base || cameraData.targetTexture != null)
		{
			return;
		}
		if (_outlineMaterial == null)
		{
			CreateMaterial();
			if (_outlinePass != null)
			{
				_outlinePass.SetMaterial(_outlineMaterial);
			}
		}
		if (_outlinePass != null && !(_outlineMaterial == null) && _outlinePass.PrepareForCamera(cameraData.camera.cullingMask))
		{
			renderer.EnqueuePass(_outlinePass);
		}
	}

	private void CreateMaterial()
	{
		if (shader != null && shader.isSupported)
		{
			_outlineMaterial = new Material(shader);
			_outlineMaterial.hideFlags = HideFlags.HideAndDontSave;
		}
		else
		{
			Debug.LogWarning("OutlineFeature: Cannot create material - shader is missing or not supported.");
		}
	}

	protected override void Dispose(bool disposing)
	{
		base.Dispose(disposing);
		_outlinePass?.Dispose();
		_outlinePass = null;
		if (_outlineMaterial != null)
		{
			CoreUtils.Destroy(_outlineMaterial);
			_outlineMaterial = null;
		}
	}
}
