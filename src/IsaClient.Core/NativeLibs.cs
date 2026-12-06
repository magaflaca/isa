using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using ReLogic.OS;

namespace IsaClient.Core;

public static class NativeLibs
{
	private const string Prefix = "IsaClient.Native.";

	private static readonly Dictionary<string, string> Loaded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private static string _folder;

	public static string Rid => HostOS.Kind switch
	{
		HostKind.Linux => "linux-x64",
		HostKind.Mac => "osx",
		_ => (IntPtr.Size == 4) ? "win-x86" : "win-x64"
	};

	public static string Folder
	{
		get
		{
			if (_folder == null)
			{
				string root;
				try
				{
					root = StorageRoot();
				}
				catch
				{
					root = Path.GetTempPath();
				}
				_folder = Path.Combine(root, "IsaClient", "Libraries", Rid);
			}
			return _folder;
		}
	}

	private static string StorageRoot()
	{
		return Platform.Get<IPathService>().GetStoragePath("Terraria");
	}

	public static string FileName(string name) => HostOS.Kind switch
	{
		HostKind.Linux => "lib" + name + ".so",
		HostKind.Mac => "lib" + name + ".dylib",
		_ => name + ".dll"
	};

	public static bool Has(string file)
	{
		return Find(Rid + "." + file) != null;
	}

	public static string Extract(string file)
	{
		string resource = Find(Rid + "." + file);
		if (resource == null)
		{
			return null;
		}
		byte[] bytes = Read(resource);
		Directory.CreateDirectory(Folder);
		string path = Path.Combine(Folder, file);
		if (!File.Exists(path) || !Same(path, bytes))
		{
			string temp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
			File.WriteAllBytes(temp, bytes);
			try
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
				File.Move(temp, path);
			}
			catch
			{
				File.Delete(temp);
				if (!File.Exists(path))
				{
					throw;
				}
			}
		}
		return path;
	}

	public static bool Load(string name, string file = null)
	{
		lock (Loaded)
		{
			if (Loaded.ContainsKey(name))
			{
				return true;
			}
			string path = Extract(file ?? FileName(name));
			if (path == null)
			{
				return false;
			}
			return Use(name, path);
		}
	}

	public static bool Use(string name, string path)
	{
		lock (Loaded)
		{
			if (HostOS.IsWindows)
			{
				if (LoadLibraryW(path) == IntPtr.Zero)
				{
					throw new InvalidOperationException("Could not load " + Path.GetFileName(path) + " (error " + Marshal.GetLastWin32Error() + ")");
				}
			}
			else
			{
				Map(name, path);
			}
			Loaded[name] = path;
			return true;
		}
	}

	public static void Map(string name, string path)
	{
		if (!HostOS.IsMono)
		{
			return;
		}
		mono_dllmap_insert(IntPtr.Zero, name, null, path, null);
		if (!name.StartsWith("lib", StringComparison.Ordinal))
		{
			mono_dllmap_insert(IntPtr.Zero, "lib" + name, null, path, null);
		}
		string bare = Path.GetFileNameWithoutExtension(name);
		if (bare != name)
		{
			mono_dllmap_insert(IntPtr.Zero, bare, null, path, null);
		}
	}

	public static byte[] Read(string resource)
	{
		using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
		if (stream == null)
		{
			return null;
		}
		if (resource.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
		{
			return Inflate.Gunzip(stream);
		}
		using MemoryStream memory = new MemoryStream();
		stream.CopyTo(memory);
		return memory.ToArray();
	}

	private static string Find(string name)
	{
		string plain = Prefix + name;
		foreach (string resource in Assembly.GetExecutingAssembly().GetManifestResourceNames())
		{
			if (resource.Equals(plain, StringComparison.OrdinalIgnoreCase) || resource.Equals(plain + ".gz", StringComparison.OrdinalIgnoreCase))
			{
				return resource;
			}
		}
		return null;
	}

	private static bool Same(string path, byte[] bytes)
	{
		FileInfo info = new FileInfo(path);
		if (info.Length != bytes.Length)
		{
			return false;
		}
		byte[] old = File.ReadAllBytes(path);
		for (int i = 0; i < old.Length; i++)
		{
			if (old[i] != bytes[i])
			{
				return false;
			}
		}
		return true;
	}

	[DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
	private static extern IntPtr LoadLibraryW(string path);

	[DllImport("__Internal")]
	private static extern void mono_dllmap_insert(IntPtr assembly, string dll, string func, string tdll, string tfunc);
}
