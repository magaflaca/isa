using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace IsaClient.Core;

public static class GraphicsBackend
{
	public static readonly string[] Drivers = { "Automatic", "Direct3D 11", "OpenGL", "Vulkan" };

	private static readonly string[] DriverIds = { "", "D3D11", "OpenGL", "Vulkan" };

	[Setting("GraphicsDriver")]
	public static int Driver;

	private const string FallbackDriver = "OpenGL";

	private static readonly List<string> _lines = new List<string>();

	private static string _savePath;

	public static string Active { get; private set; } = "";

	public static string Adapter { get; private set; } = "";

	public static string Summary => (Active.Length > 0 ? Active : "?") + (Adapter.Length > 0 ? " · " + Adapter : "");

	private static string FallbackFile => Path.Combine(_savePath ?? "", "IsaClient", "GraphicsFallback.txt");

	public static List<string> RecentLines
	{
		get
		{
			lock (_lines)
			{
				return new List<string>(_lines);
			}
		}
	}

	public static void ApplyAtStart(string savePath)
	{
		_savePath = savePath;
		HookLogger();
		if (!HostOS.IsWindows || Engine.IsXna || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FNA3D_FORCE_DRIVER")))
		{
			return;
		}
		string driver = "";
		try
		{
			string config = Path.Combine(savePath, "IsaClient", "IsaConfig.json");
			int chosen = File.Exists(config) ? ((int?)JObject.Parse(File.ReadAllText(config))["GraphicsDriver"] ?? 0) : 0;
			if (chosen > 0 && chosen < DriverIds.Length)
			{
				driver = DriverIds[chosen];
			}
			else if (File.Exists(FallbackFile))
			{
				driver = File.ReadAllText(FallbackFile).Trim();
			}
		}
		catch
		{
		}
		if (driver.Length > 0)
		{
			Environment.SetEnvironmentVariable("FNA3D_FORCE_DRIVER", driver);
		}
	}

	public static bool IsDeviceFailure(Exception ex)
	{
		for (Exception e = ex; e != null; e = e.InnerException)
		{
			if (e is InvalidOperationException && e.Message != null && e.Message.StartsWith("Failed to create", StringComparison.Ordinal))
			{
				return true;
			}
		}
		return false;
	}

	public static void NoteFailure(Exception ex)
	{
		if (!HostOS.IsWindows || Engine.IsXna || _savePath == null || Driver != 0 || !IsDeviceFailure(ex))
		{
			return;
		}
		if (Active.IndexOf(FallbackDriver, StringComparison.OrdinalIgnoreCase) >= 0 || File.Exists(FallbackFile))
		{
			return;
		}
		try
		{
			File.WriteAllText(FallbackFile, FallbackDriver);
			ClientLog.LogException(new Exception("The graphics card stopped making textures with " + Summary + ". Next start uses " + FallbackDriver + " (Client > Graphics Driver changes it)."));
		}
		catch
		{
		}
	}

	public static void Set(int driver)
	{
		Driver = driver;
		ClientSettings.Save();
		try
		{
			if (File.Exists(FallbackFile))
			{
				File.Delete(FallbackFile);
			}
		}
		catch
		{
		}
		ClientChat.Info("Graphics driver: " + Drivers[driver] + ". Restart the game to use it.");
	}

	private static void HookLogger()
	{
		if (Engine.IsXna)
		{
			Active = "XNA (Direct3D 9)";
			return;
		}
		IsaClient.Fna.FnaBridge.HookLogger(Remember);
	}

	private static void Remember(string level, string msg)
	{
		if (string.IsNullOrEmpty(msg))
		{
			return;
		}
		string text = msg.Trim();
		if (text.StartsWith("FNA3D Driver:", StringComparison.Ordinal))
		{
			Active = text.Substring("FNA3D Driver:".Length).Trim();
		}
		else if (text.IndexOf("Adapter:", StringComparison.Ordinal) >= 0 || text.StartsWith("OpenGL Renderer:", StringComparison.Ordinal) || text.StartsWith("Vulkan Device:", StringComparison.Ordinal))
		{
			Adapter = text.Substring(text.IndexOf(':') + 1).Trim();
		}
		lock (_lines)
		{
			_lines.Add(DateTime.Now.ToString("HH:mm:ss") + " [" + level + "] " + text);
			if (_lines.Count > 40)
			{
				_lines.RemoveAt(0);
			}
		}
	}
}
