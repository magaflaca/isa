using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using IsaClient.Core;
using Newtonsoft.Json.Linq;

namespace IsaClient.Feedback;

/// <summary>
/// The report of a game that couldn't start because Steam or Terraria isn't there: not a crash to fix, but it says where
/// IsaClient was opened from and what that PC has, to see how often it happens and why. No player name goes in the paths.
/// </summary>
internal static class SteamMissingReport
{
	private const int Color = 0x5B7FA6;

	/// <summary>Why it couldn't start, in one line.</summary>
	public static string Reason()
	{
		string folder = GameFolder.Path;
		if (GameFolder.HasSteamApi(folder))
		{
			return "steam_api.dll is there, but Windows couldn't load it.";
		}
		if (GameFolder.HasGame(folder))
		{
			return "It was opened in a Terraria folder without steam_api.dll.";
		}
		return Place(folder) + ", not in Terraria's folder.";
	}

	private static string Place(string folder)
	{
		string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		if (Inside(folder, Path.GetTempPath()))
		{
			return "It was opened from inside a zip or a temporary folder";
		}
		if (Inside(folder, Path.Combine(home, "Downloads")))
		{
			return "It was opened from Downloads";
		}
		if (Inside(folder, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)))
		{
			return "It was opened from the desktop";
		}
		return "It was opened from another folder";
	}

	private static bool Inside(string folder, string parent)
	{
		return !string.IsNullOrEmpty(parent) && (folder.TrimEnd('\\') + "\\").StartsWith(parent.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>A path without the Windows user's name.</summary>
	private static string Hide(string path)
	{
		string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		string name = Environment.UserName;
		string hidden = Inside(path, home) ? ("%USERPROFILE%" + path.Substring(home.TrimEnd('\\').Length)) : path;
		return (name.Length > 2) ? hidden.Replace("\\" + name + "\\", "\\<user>\\") : hidden;
	}

	public static List<(string Name, string Value)> Facts()
	{
		string folder = GameFolder.Path;
		string steam = Try(StartupHelp.SteamFolder);
		string terraria = Try(StartupHelp.FindTerrariaFolder);
		return new List<(string, string)>
		{
			("Version", ClientInfo.DisplayName),
			("IsaClient ID", Try(() => IsaClient.Identity.ClientIdentity.Text)),
			("System", Environment.OSVersion.VersionString.Replace("Microsoft ", "") + (Environment.Is64BitOperatingSystem ? " 64-bit" : " 32-bit") + " · " + CultureInfo.CurrentUICulture.Name),
			("Opened from", Try(() => Hide(folder))),
			("steam_api.dll", GameFolder.HasSteamApi(folder) ? "Here" : "Not here"),
			("Terraria's files", GameFolder.HasGame(folder) ? "Here" : "Not here"),
			("Steam", string.IsNullOrEmpty(steam) ? "Not installed" : (Try(() => (Process.GetProcessesByName("steam").Length > 0) ? "yes" : null) != null ? "Installed, open" : "Installed, closed")),
			("Terraria on this PC", string.IsNullOrEmpty(terraria) ? "Not found" : Try(() => Hide(terraria)))
		};
	}

	private static string Try(Func<string> read)
	{
		try
		{
			return read();
		}
		catch
		{
			return null;
		}
	}

	public static string Payload(FeedbackReport report, List<(string Name, string Value)> facts)
	{
		JObject payload = JObject.Parse(ReportBuilder.Payload(report, "**" + report.Text + "**\nThe player got the screen that explains what to do.", facts, withInfo: false, null));
		JObject embed = (JObject)payload["embeds"][0];
		embed["title"] = report.Title;
		embed["color"] = Color;
		return payload.ToString(Newtonsoft.Json.Formatting.None);
	}
}
