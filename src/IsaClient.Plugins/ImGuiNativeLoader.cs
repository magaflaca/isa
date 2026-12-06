using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using IsaClient.Core;

namespace IsaClient.Plugins;

/// <summary>
/// Puts the native ImGui library (cimgui, embedded in the executable for each system) next to the client's settings and
/// loads it, so ImGui.NET's calls find it already in the process. Failing here only turns ImGui and the plugins off.
/// </summary>
internal static class ImGuiNativeLoader
{
	private static bool? _loaded;

	/// <summary>Why the native library could not be loaded; null when it loaded.</summary>
	public static string Error { get; private set; }

	public static bool EnsureLoaded()
	{
		if (_loaded.HasValue)
		{
			return _loaded.Value;
		}
		try
		{
			if (!NativeLibs.Load("cimgui", NativeLibs.FileName("cimgui")))
			{
				throw new InvalidOperationException("cimgui is not embedded for " + NativeLibs.Rid);
			}
			_loaded = true;
		}
		catch (Exception ex)
		{
			Error = ex.Message;
			ClientLog.LogException(ex);
			_loaded = false;
		}
		return _loaded.Value;
	}
}
