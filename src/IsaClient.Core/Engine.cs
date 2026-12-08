using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace IsaClient.Core;

public static class Engine
{
	public const string XnaAssemblySuffix = ", Version=4.0.0.0, Culture=neutral, PublicKeyToken=842cf8be1de50553";

	[Setting("UseFna")]
	public static bool UseFna;

	public static bool IsXna { get; private set; }

	public static bool IsFna => !IsXna;

	public static bool XnaMissing { get; private set; }

	public static bool UsedFnaAtStart { get; private set; }

	public static string Name => IsXna ? "XNA" : "FNA";

	public static void Decide(string[] args)
	{
		if (!HostOS.IsWindows)
		{
			IsXna = false;
			UsedFnaAtStart = true;
			return;
		}
		bool fna = ConfigSaysFna(args);
		foreach (string arg in args)
		{
			if (string.Equals(arg, "-fna", StringComparison.OrdinalIgnoreCase))
			{
				fna = true;
			}
			else if (string.Equals(arg, "-xna", StringComparison.OrdinalIgnoreCase))
			{
				fna = false;
			}
		}
		if (!fna && !XnaInstalled())
		{
			XnaMissing = true;
			fna = true;
		}
		IsXna = !fna;
		UsedFnaAtStart = fna;
	}

	public static void Set(bool useFna)
	{
		UseFna = useFna;
		ClientSettings.Save();
		string now = (useFna == UsedFnaAtStart) ? " (this session already uses it)." : ".";
		ClientChat.Info((useFna ? "FNA engine on" : "FNA engine off, back to XNA") + ": restart the game to use it" + now);
	}

	private static bool XnaInstalled()
	{
		try
		{
			Assembly.Load("Microsoft.Xna.Framework.Game" + XnaAssemblySuffix);
			Assembly.Load("Microsoft.Xna.Framework.Graphics" + XnaAssemblySuffix);
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static bool ConfigSaysFna(string[] args)
	{
		try
		{
			string save = null;
			for (int i = 0; i + 1 < args.Length; i++)
			{
				if (string.Equals(args[i], "-savedirectory", StringComparison.OrdinalIgnoreCase))
				{
					save = args[i + 1];
				}
			}
			save ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Terraria");
			string config = Path.Combine(save, "IsaClient", "IsaConfig.json");
			return File.Exists(config) && Regex.IsMatch(File.ReadAllText(config), "\"UseFna\"\\s*:\\s*true", RegexOptions.IgnoreCase);
		}
		catch
		{
			return false;
		}
	}
}
