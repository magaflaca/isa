using System;
using System.Collections;
using System.Reflection;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using ReLogic.Graphics;
using Terraria;
using IsaClient.Core;

namespace IsaClient.Rendering;

public static class GraphicsRebuild
{
	private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

	private static GraphicsDevice _device;

	private static bool _pending;

	private static bool _deviceChanged;

	private static DateTime _last = DateTime.MinValue;

	public static int Rebuilds { get; private set; }

	public static void ResourceWasReleased()
	{
		if ((DateTime.Now - _last).TotalSeconds > 3.0)
		{
			_pending = true;
		}
	}

	public static void BeforeDraw()
	{
		GraphicsDevice device = Main.instance?.GraphicsDevice;
		if (device == null)
		{
			return;
		}
		if (_device == null)
		{
			_device = device;
		}
		else if (!ReferenceEquals(_device, device))
		{
			_device = device;
			_pending = true;
			_deviceChanged = true;
		}
		if (!_pending)
		{
			return;
		}
		_pending = false;
		_last = DateTime.Now;
		try
		{
			int reloaded = ReloadReleasedAssets(_deviceChanged);
			_deviceChanged = false;
			MapRenderer.ForgetReleasedTargets();
			Rebuilds++;
			GraphicsBackend.Remember("warn", "Graphics device was recreated, reloaded " + reloaded + " assets");
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
	}

	private static int ReloadReleasedAssets(bool fonts)
	{
		object repository = Main.Assets;
		if (repository == null)
		{
			return 0;
		}
		Type type = repository.GetType();
		while (type != null && type.GetField("_assets", Private) == null)
		{
			type = type.BaseType;
		}
		if (type == null)
		{
			return 0;
		}
		MethodInfo reload = null;
		foreach (MethodInfo method in type.GetMethods(Private))
		{
			ParameterInfo[] parameters = method.GetParameters();
			if (method.Name == "ForceReloadAsset" && !method.IsGenericMethodDefinition && parameters.Length == 2 && parameters[0].ParameterType == typeof(IAsset))
			{
				reload = method;
				break;
			}
		}
		if (!(type.GetField("_assets", Private).GetValue(repository) is IDictionary assets) || reload == null)
		{
			return 0;
		}
		ArrayList released = new ArrayList();
		lock (assets.SyncRoot ?? assets)
		{
			foreach (object value in assets.Values)
			{
				if (value is IAsset asset && asset.IsLoaded && IsReleased(asset, fonts))
				{
					released.Add(asset);
				}
			}
		}
		int count = 0;
		foreach (IAsset asset in released)
		{
			try
			{
				reload.Invoke(repository, new object[] { asset, AssetRequestMode.ImmediateLoad });
				count++;
			}
			catch (Exception ex)
			{
				ClientLog.LogOnce(ex);
			}
		}
		return count;
	}

	private static bool IsReleased(IAsset asset, bool fonts)
	{
		object value = asset.GetType().GetProperty("Value")?.GetValue(asset, null);
		if (value is GraphicsResource resource)
		{
			return resource.IsDisposed || !ReferenceEquals(resource.GraphicsDevice, _device);
		}
		return fonts && value is DynamicSpriteFont;
	}
}
