using System;
using System.IO;

namespace IsaClient.Core;

public enum HostKind
{
	Windows,
	Linux,
	Mac
}

public static class HostOS
{
	public static readonly HostKind Kind = Detect();

	public static readonly bool IsMono = Type.GetType("Mono.Runtime") != null;

	public static bool IsWindows => Kind == HostKind.Windows;

	public static bool IsLinux => Kind == HostKind.Linux;

	public static bool IsMac => Kind == HostKind.Mac;

	public static bool IsUnix => Kind != HostKind.Windows;

	public static string Name => Kind switch
	{
		HostKind.Linux => "Linux",
		HostKind.Mac => "macOS",
		_ => "Windows"
	};

	public static string Tag => Kind switch
	{
		HostKind.Linux => "linux",
		HostKind.Mac => "osx",
		_ => "windows"
	};

	public static System.Net.DecompressionMethods HttpDecompression => IsMono ? System.Net.DecompressionMethods.None : (System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate);

	public static long TotalMemory
	{
		get
		{
			try
			{
				if (IsLinux)
				{
					foreach (string line in File.ReadAllLines("/proc/meminfo"))
					{
						if (line.StartsWith("MemTotal:", StringComparison.Ordinal))
						{
							return long.Parse(line.Substring(9).Trim().Split(' ')[0]) * 1024;
						}
					}
				}
				else if (IsMac)
				{
					using System.Diagnostics.Process process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/sbin/sysctl", "-n hw.memsize")
					{
						UseShellExecute = false,
						RedirectStandardOutput = true,
						CreateNoWindow = true
					});
					string output = process.StandardOutput.ReadToEnd();
					process.WaitForExit(3000);
					return long.Parse(output.Trim());
				}
			}
			catch
			{
			}
			return 0;
		}
	}

	private static HostKind Detect()
	{
		PlatformID id = Environment.OSVersion.Platform;
		if (id == PlatformID.Win32NT || id == PlatformID.Win32Windows || id == PlatformID.Win32S || id == PlatformID.WinCE)
		{
			return HostKind.Windows;
		}
		if (id == PlatformID.MacOSX || File.Exists("/System/Library/CoreServices/SystemVersion.plist"))
		{
			return HostKind.Mac;
		}
		return HostKind.Linux;
	}
}
