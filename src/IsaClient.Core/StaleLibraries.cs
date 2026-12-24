using System;
using System.Collections.Generic;
using System.IO;

namespace IsaClient.Core;

public static class StaleLibraries
{
	private static readonly string[] Names = { "ReLogic.dll", "FNA.dll" };

	public static readonly List<string> Moved = new List<string>();

	public static readonly List<string> Stuck = new List<string>();

	public static void MoveAside()
	{
		if (!HostOS.IsWindows)
		{
			return;
		}
		string folder = AppDomain.CurrentDomain.BaseDirectory;
		foreach (string name in Names)
		{
			string path = Path.Combine(folder, name);
			try
			{
				if (!File.Exists(path))
				{
					continue;
				}
				string aside = path + ".isaclient-old";
				if (File.Exists(aside))
				{
					File.Delete(aside);
				}
				File.Move(path, aside);
				Moved.Add(name);
			}
			catch (Exception)
			{
				Stuck.Add(name);
			}
		}
	}

	public static string Summary
	{
		get
		{
			List<string> parts = new List<string>();
			if (Moved.Count > 0)
			{
				parts.Add("moved aside " + string.Join(", ", Moved));
			}
			if (Stuck.Count > 0)
			{
				parts.Add("could not move " + string.Join(", ", Stuck));
			}
			return string.Join("; ", parts);
		}
	}
}
