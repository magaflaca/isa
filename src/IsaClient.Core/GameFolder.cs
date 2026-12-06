using System;
using System.IO;

namespace IsaClient.Core;

/// <summary>
/// The game folder the exe runs from. It can be a 1.4.6.2 install or an older one, which lacks the files 1.4.6 added
/// (msvcr100, d3dx9_41 and X3DAudio next to the exe, GNS_Wrapper for crossplay): those are only used when present.
/// </summary>
public static class GameFolder
{
	public const string GogGameId = "1207665503";

	public const string GogMarker = "goggame-" + GogGameId + ".info";

	public static string Path => AppDomain.CurrentDomain.BaseDirectory;

	public static bool IsGog => IsGogFolder(Path);

	public static bool HasFile(string name)
	{
		return File.Exists(System.IO.Path.Combine(Path, name));
	}

	public static bool IsSteamFolder(string folder)
	{
		return HasGame(folder) && HasSteamApi(folder);
	}

	public static bool IsGogFolder(string folder)
	{
		return HasGame(folder) && File.Exists(System.IO.Path.Combine(folder, GogMarker)) && !HasSteamApi(folder);
	}

	public static bool HasSteamApi(string folder)
	{
		try
		{
			return HostOS.Kind switch
			{
				HostKind.Linux => File.Exists(System.IO.Path.Combine(folder, "lib64", "libsteam_api.so")),
				HostKind.Mac => File.Exists(System.IO.Path.Combine(folder, "..", "MacOS", "osx", "libsteam_api.dylib")) || File.Exists(System.IO.Path.Combine(folder, "libsteam_api.dylib")),
				_ => File.Exists(System.IO.Path.Combine(folder, "steam_api.dll"))
			};
		}
		catch
		{
			return false;
		}
	}

	public static string NativeFolder => HostOS.Kind switch
	{
		HostKind.Linux => System.IO.Path.Combine(Path, "lib64"),
		HostKind.Mac => System.IO.Path.GetFullPath(System.IO.Path.Combine(Path, "..", "MacOS", "osx")),
		_ => Path
	};

	public static bool HasNative(string name)
	{
		return File.Exists(System.IO.Path.Combine(NativeFolder, NativeLibs.FileName(name))) || (HostOS.IsLinux && File.Exists(System.IO.Path.Combine(NativeFolder, NativeLibs.FileName(name) + ".0")));
	}

	public static bool HasGame(string folder)
	{
		try
		{
			return !string.IsNullOrEmpty(folder) && Directory.Exists(System.IO.Path.Combine(folder, "Content"));
		}
		catch
		{
			return false;
		}
	}
}
