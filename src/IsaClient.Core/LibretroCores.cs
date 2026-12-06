using System;
using System.Runtime.InteropServices;

namespace IsaClient.Core;

public static class LibretroCores
{
	public static bool IsArm64 => RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

	public static string Extension => HostOS.Kind switch
	{
		HostKind.Linux => ".so",
		HostKind.Mac => ".dylib",
		_ => ".dll"
	};

	public static string FileName(string core)
	{
		return core + "_libretro" + Extension;
	}

	public static string Url(string core)
	{
		string folder = HostOS.Kind switch
		{
			HostKind.Linux => IsArm64 ? "linux/armhf" : "linux/x86_64",
			HostKind.Mac => IsArm64 ? "apple/osx/arm64" : "apple/osx/x86_64",
			_ => (IntPtr.Size == 8) ? "windows/x86_64" : "windows/x86"
		};
		return "https://buildbot.libretro.com/nightly/" + folder + "/latest/" + FileName(core) + ".zip";
	}

	public static string Check(byte[] library)
	{
		if (library == null || library.Length < 0x400)
		{
			return "the library is missing or empty";
		}
		switch (HostOS.Kind)
		{
		case HostKind.Linux:
			if (library[0] != 0x7F || library[1] != (byte)'E' || library[2] != (byte)'L' || library[3] != (byte)'F')
			{
				return "it isn't a Linux library";
			}
			return null;
		case HostKind.Mac:
		{
			uint magic = BitConverter.ToUInt32(library, 0);
			if (magic != 0xFEEDFACFu && magic != 0xCAFEBABEu && magic != 0xBEBAFECAu)
			{
				return "it isn't a macOS library";
			}
			return null;
		}
		default:
		{
			if (library[0] != 'M' || library[1] != 'Z')
			{
				return "it isn't a Windows library";
			}
			int pe = BitConverter.ToInt32(library, 0x3C);
			ushort machine = (pe > 0 && pe + 6 <= library.Length) ? BitConverter.ToUInt16(library, pe + 4) : (ushort)0;
			ushort want = (IntPtr.Size == 8) ? (ushort)0x8664 : (ushort)0x14C;
			return (machine == want) ? null : ("it isn't a " + ((IntPtr.Size == 8) ? "64" : "32") + "-bit Windows library");
		}
		}
	}

	public static IntPtr Open(string path, out string error)
	{
		error = null;
		if (HostOS.IsWindows)
		{
			IntPtr module = LoadLibraryW(path);
			if (module == IntPtr.Zero)
			{
				error = "LoadLibrary failed (error " + Marshal.GetLastWin32Error() + ")";
			}
			return module;
		}
		if (HostOS.IsLinux)
		{
			ClearExecutableStack(path);
		}
		IntPtr handle = HostOS.IsMac ? MacDl.dlopen(path, 2) : LinuxDl.Open(path);
		if (handle == IntPtr.Zero)
		{
			IntPtr message = HostOS.IsMac ? MacDl.dlerror() : LinuxDl.Error();
			error = (message != IntPtr.Zero) ? Marshal.PtrToStringAnsi(message) : "dlopen failed";
		}
		return handle;
	}

	private static void ClearExecutableStack(string path)
	{
		try
		{
			using System.IO.FileStream file = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.ReadWrite);
			byte[] header = new byte[64];
			if (file.Read(header, 0, 64) < 64 || header[0] != 0x7F || header[1] != (byte)'E' || header[2] != (byte)'L' || header[3] != (byte)'F' || header[4] != 2)
			{
				return;
			}
			long table = BitConverter.ToInt64(header, 0x20);
			int size = BitConverter.ToUInt16(header, 0x36);
			int count = BitConverter.ToUInt16(header, 0x38);
			byte[] entry = new byte[8];
			for (int i = 0; i < count; i++)
			{
				file.Position = table + (long)i * size;
				if (file.Read(entry, 0, 8) < 8)
				{
					return;
				}
				if (BitConverter.ToUInt32(entry, 0) == 0x6474E551u && (BitConverter.ToUInt32(entry, 4) & 1u) != 0)
				{
					file.Position = table + (long)i * size + 4;
					byte[] flags = BitConverter.GetBytes(BitConverter.ToUInt32(entry, 4) & ~1u);
					file.Write(flags, 0, 4);
					return;
				}
			}
		}
		catch
		{
		}
	}

	public static IntPtr Symbol(IntPtr module, string name)
	{
		if (HostOS.IsWindows)
		{
			return GetProcAddress(module, name);
		}
		return HostOS.IsMac ? MacDl.dlsym(module, name) : LinuxDl.Symbol(module, name);
	}

	[DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
	private static extern IntPtr LoadLibraryW(string path);

	[DllImport("kernel32", SetLastError = true, CharSet = CharSet.Ansi, ExactSpelling = true)]
	private static extern IntPtr GetProcAddress(IntPtr module, string name);

	private static class LinuxDl
	{
		[DllImport("libdl.so.2", EntryPoint = "dlopen")]
		private static extern IntPtr dlopen2(string file, int mode);

		[DllImport("libdl.so.2", EntryPoint = "dlsym")]
		private static extern IntPtr dlsym2(IntPtr handle, string name);

		[DllImport("libdl.so.2", EntryPoint = "dlerror")]
		private static extern IntPtr dlerror2();

		[DllImport("libc", EntryPoint = "dlopen")]
		private static extern IntPtr dlopenc(string file, int mode);

		[DllImport("libc", EntryPoint = "dlsym")]
		private static extern IntPtr dlsymc(IntPtr handle, string name);

		[DllImport("libc", EntryPoint = "dlerror")]
		private static extern IntPtr dlerrorc();

		private static bool? _useLibc;

		private static bool UseLibc
		{
			get
			{
				if (!_useLibc.HasValue)
				{
					try
					{
						dlerror2();
						_useLibc = false;
					}
					catch (DllNotFoundException)
					{
						_useLibc = true;
					}
				}
				return _useLibc.Value;
			}
		}

		public static IntPtr Open(string file) => UseLibc ? dlopenc(file, 2) : dlopen2(file, 2);

		public static IntPtr Symbol(IntPtr handle, string name) => UseLibc ? dlsymc(handle, name) : dlsym2(handle, name);

		public static IntPtr Error() => UseLibc ? dlerrorc() : dlerror2();
	}

	private static class MacDl
	{
		[DllImport("/usr/lib/libSystem.B.dylib")]
		public static extern IntPtr dlopen(string file, int mode);

		[DllImport("/usr/lib/libSystem.B.dylib")]
		public static extern IntPtr dlsym(IntPtr handle, string name);

		[DllImport("/usr/lib/libSystem.B.dylib")]
		public static extern IntPtr dlerror();
	}
}
