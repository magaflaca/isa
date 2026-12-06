using System;
using System.IO;
using Ionic.Zlib;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace IsaClient.Songs;

public static class OnnxRuntime
{
	public const string Version = "1.20.1";

	private const string Package = "https://api.nuget.org/v3-flatcontainer/microsoft.ml.onnxruntime/" + Version + "/microsoft.ml.onnxruntime." + Version + ".nupkg";

	private static string Rid => IsaClient.Core.HostOS.Kind switch
	{
		IsaClient.Core.HostKind.Linux => IsaClient.Core.LibretroCores.IsArm64 ? "linux-arm64" : "linux-x64",
		IsaClient.Core.HostKind.Mac => IsaClient.Core.LibretroCores.IsArm64 ? "osx-arm64" : "osx-x64",
		_ => "win-x86"
	};

	private static string LibraryName => IsaClient.Core.HostOS.Kind switch
	{
		IsaClient.Core.HostKind.Linux => "libonnxruntime.so",
		IsaClient.Core.HostKind.Mac => "libonnxruntime.dylib",
		_ => "onnxruntime.dll"
	};

	private static string Entry => "runtimes/" + Rid + "/native/" + LibraryName;

	private static string Sha256 => Rid switch
	{
		"linux-x64" => "a5faaf78a37590d3fe640f887620e74f6022d34550172b91ad2131bf0ad77d64",
		"linux-arm64" => "f8407a59e7e4c4dddf3b6e01198a24444aa66ac4ad93b4b4284b6e98d1f938b1",
		"osx-x64" => "2d2306de2ea691044b0afa552d1b8ffb0e51baee3172d0988be587f0b68f27a0",
		"osx-arm64" => "530cdb5a0de774677d369a83ec8912b0242e9769acd12d34b61412ee6ae368ae",
		_ => "8d2d4aab482f11efbf80b014d9428f90def03a4d417a75e8b2487b23af670d49"
	};

	private const int ApiVersion = 20;

	public static string Folder => _folder ?? Path.Combine(IsaClient.Core.ClientSettings.IsaClientFolder, "Tools", "onnxruntime-" + Version);

	private static string _folder;

	public static void UseFolder(string folder)
	{
		_folder = folder;
	}

	public static string DllPath => Path.Combine(Folder, LibraryName);

	public static bool Installed => File.Exists(DllPath);

	public static void Install(Action<float> progress)
	{
		if (Installed)
		{
			return;
		}
		ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
		long size = ContentLength();
		byte[] tail = Range(Math.Max(0, size - 65536), size - 1);
		int end = -1;
		for (int i = tail.Length - 22; i >= 0; i--)
		{
			if (tail[i] == 0x50 && tail[i + 1] == 0x4B && tail[i + 2] == 0x05 && tail[i + 3] == 0x06)
			{
				end = i;
				break;
			}
		}
		if (end < 0)
		{
			throw new IOException("The ONNX Runtime package could not be read.");
		}
		int dirSize = BitConverter.ToInt32(tail, end + 12);
		int dirOffset = BitConverter.ToInt32(tail, end + 16);
		byte[] dir = Range(dirOffset, dirOffset + dirSize - 1);
		int p = 0;
		while (p + 46 <= dir.Length)
		{
			int method = BitConverter.ToUInt16(dir, p + 10);
			int packed = BitConverter.ToInt32(dir, p + 20);
			int nameLength = BitConverter.ToUInt16(dir, p + 28);
			int extraLength = BitConverter.ToUInt16(dir, p + 30);
			int commentLength = BitConverter.ToUInt16(dir, p + 32);
			int local = BitConverter.ToInt32(dir, p + 42);
			string name = Encoding.UTF8.GetString(dir, p + 46, nameLength);
			p += 46 + nameLength + extraLength + commentLength;
			if (name != Entry)
			{
				continue;
			}
			byte[] header = Range(local, local + 29);
			int start = local + 30 + BitConverter.ToUInt16(header, 26) + BitConverter.ToUInt16(header, 28);
			byte[] data = RangeWithProgress(start, start + packed - 1, progress);
			byte[] dll;
			if (method == 8)
			{
				using MemoryStream output = new MemoryStream();
				using (DeflateStream inflate = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress))
				{
					inflate.CopyTo(output);
				}
				dll = output.ToArray();
			}
			else
			{
				dll = data;
			}
			using (SHA256 sha = SHA256.Create())
			{
				string hash = BitConverter.ToString(sha.ComputeHash(dll)).Replace("-", "").ToLowerInvariant();
				if (hash != Sha256)
				{
					throw new IOException("The downloaded ONNX Runtime did not match its checksum.");
				}
			}
			Directory.CreateDirectory(Folder);
			string tmp = DllPath + ".tmp";
			File.WriteAllBytes(tmp, dll);
			if (File.Exists(DllPath))
			{
				File.Delete(DllPath);
			}
			File.Move(tmp, DllPath);
			return;
		}
		throw new IOException("The ONNX Runtime package has no library for " + Rid + ".");
	}

	private static HttpWebRequest Request(long from, long to)
	{
		HttpWebRequest request = (HttpWebRequest)WebRequest.Create(Package);
		request.UserAgent = "IsaClient";
		request.Timeout = 30000;
		request.ReadWriteTimeout = 60000;
		if (from >= 0)
		{
			request.AddRange(from, to);
		}
		return request;
	}

	private static long ContentLength()
	{
		HttpWebRequest request = Request(0, 0);
		using HttpWebResponse response = (HttpWebResponse)request.GetResponse();
		string range = response.Headers["Content-Range"];
		int slash = range?.LastIndexOf('/') ?? -1;
		if (slash < 0 || !long.TryParse(range.Substring(slash + 1), out long total))
		{
			throw new IOException("The download server does not allow partial downloads.");
		}
		return total;
	}

	private static byte[] Range(long from, long to) => RangeWithProgress(from, to, null);

	private static byte[] RangeWithProgress(long from, long to, Action<float> progress)
	{
		HttpWebRequest request = Request(from, to);
		using HttpWebResponse response = (HttpWebResponse)request.GetResponse();
		using Stream stream = response.GetResponseStream();
		long expected = to - from + 1;
		byte[] buffer = new byte[expected];
		int read = 0;
		while (read < expected)
		{
			int n = stream.Read(buffer, read, (int)Math.Min(65536, expected - read));
			if (n <= 0)
			{
				break;
			}
			read += n;
			progress?.Invoke((float)read / expected);
		}
		if (read != expected)
		{
			throw new IOException("The download was cut short.");
		}
		return buffer;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr LoadLibraryW(string path);

	[DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
	private static extern IntPtr GetProcAddress(IntPtr module, string name);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr GetApiBaseFn();

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr GetApiFn(uint version);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr GetErrorMessageFn(IntPtr status);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr CreateEnvFn(int level, [MarshalAs(UnmanagedType.LPStr)] string id, out IntPtr env);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr CreateSessionFromArrayFn(IntPtr env, byte[] model, UIntPtr length, IntPtr options, out IntPtr session);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr RunFn(IntPtr session, IntPtr runOptions, IntPtr[] inputNames, IntPtr[] inputs, UIntPtr inputCount, IntPtr[] outputNames, UIntPtr outputCount, IntPtr[] outputs);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr CreateSessionOptionsFn(out IntPtr options);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr SetThreadsFn(IntPtr options, int threads);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr CreateTensorFn(IntPtr memoryInfo, IntPtr data, UIntPtr bytes, long[] shape, UIntPtr shapeLength, int type, out IntPtr value);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr GetTensorDataFn(IntPtr value, out IntPtr data);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr CreateCpuMemoryInfoFn(int allocator, int memType, out IntPtr info);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr GetTypeAndShapeFn(IntPtr value, out IntPtr info);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr GetDimensionsCountFn(IntPtr info, out UIntPtr count);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate IntPtr GetDimensionsFn(IntPtr info, [Out] long[] dims, UIntPtr length);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate void ReleaseFn(IntPtr handle);

	private static IntPtr _api;

	private static IntPtr _env;

	private static GetErrorMessageFn _errorMessage;

	private static ReleaseFn _releaseStatus;

	private static readonly object Sync = new object();

	private static T Fn<T>(int index) where T : Delegate
	{
		IntPtr pointer = Marshal.ReadIntPtr(_api, index * IntPtr.Size);
		return Marshal.GetDelegateForFunctionPointer<T>(pointer);
	}

	private static void Check(IntPtr status)
	{
		if (status == IntPtr.Zero)
		{
			return;
		}
		string message = Marshal.PtrToStringAnsi(_errorMessage(status)) ?? "unknown error";
		_releaseStatus(status);
		throw new InvalidOperationException("ONNX Runtime: " + message);
	}

	public static void Load()
	{
		lock (Sync)
		{
			if (_api != IntPtr.Zero)
			{
				return;
			}
			if (IsaClient.Core.HostOS.IsWindows && IntPtr.Size != 4)
			{
				throw new PlatformNotSupportedException("The note finder needs the 32-bit game.");
			}
			if (!IsaClient.Core.HostOS.IsWindows)
			{
				IsaClient.Core.FfmpegTool.MakeExecutable(DllPath);
			}
			IntPtr module = IsaClient.Core.LibretroCores.Open(DllPath, out string openError);
			if (module == IntPtr.Zero)
			{
				throw new DllNotFoundException((IsaClient.Core.HostOS.IsWindows && openError.Contains("error 126")) ? "ONNX Runtime needs the Microsoft Visual C++ Redistributable (x86). Get it from aka.ms/vs/17/release/vc_redist.x86.exe" : ("ONNX Runtime could not be loaded: " + openError));
			}
			IntPtr baseFn = IsaClient.Core.LibretroCores.Symbol(module, "OrtGetApiBase");
			if (baseFn == IntPtr.Zero)
			{
				throw new EntryPointNotFoundException("OrtGetApiBase");
			}
			IntPtr apiBase = Marshal.GetDelegateForFunctionPointer<GetApiBaseFn>(baseFn)();
			IntPtr api = Marshal.GetDelegateForFunctionPointer<GetApiFn>(Marshal.ReadIntPtr(apiBase, 0))(ApiVersion);
			if (api == IntPtr.Zero)
			{
				throw new InvalidOperationException("This ONNX Runtime is too old.");
			}
			_api = api;
			_errorMessage = Fn<GetErrorMessageFn>(2);
			_releaseStatus = Fn<ReleaseFn>(93);
			Check(Fn<CreateEnvFn>(3)(3, "IsaClient", out _env));
		}
	}

	public sealed class Session : IDisposable
	{
		private IntPtr _session;

		private IntPtr _memory;

		public Session(byte[] model, int threads)
		{
			Load();
			Check(Fn<CreateSessionOptionsFn>(10)(out IntPtr options));
			try
			{
				Check(Fn<SetThreadsFn>(24)(options, Math.Max(1, threads)));
				Check(Fn<SetThreadsFn>(23)(options, 99));
				Check(Fn<CreateSessionFromArrayFn>(8)(_env, model, (UIntPtr)model.Length, options, out _session));
			}
			finally
			{
				Fn<ReleaseFn>(100)(options);
			}
			Check(Fn<CreateCpuMemoryInfoFn>(69)(1, 0, out _memory));
		}

		public float[][] Run(string input, float[] data, long[] shape, string[] outputs, out long[][] shapes)
		{
			GCHandle pin = GCHandle.Alloc(data, GCHandleType.Pinned);
			IntPtr tensor = IntPtr.Zero;
			IntPtr[] results = new IntPtr[outputs.Length];
			IntPtr inputName = Marshal.StringToHGlobalAnsi(input);
			IntPtr[] outputNames = new IntPtr[outputs.Length];
			try
			{
				for (int i = 0; i < outputs.Length; i++)
				{
					outputNames[i] = Marshal.StringToHGlobalAnsi(outputs[i]);
				}
				Check(Fn<CreateTensorFn>(49)(_memory, pin.AddrOfPinnedObject(), (UIntPtr)(data.Length * 4), shape, (UIntPtr)shape.Length, 1, out tensor));
				Check(Fn<RunFn>(9)(_session, IntPtr.Zero, new[] { inputName }, new[] { tensor }, (UIntPtr)1, outputNames, (UIntPtr)outputs.Length, results));
				float[][] arrays = new float[outputs.Length][];
				shapes = new long[outputs.Length][];
				for (int i = 0; i < outputs.Length; i++)
				{
					Check(Fn<GetTypeAndShapeFn>(65)(results[i], out IntPtr info));
					try
					{
						Check(Fn<GetDimensionsCountFn>(61)(info, out UIntPtr count));
						long[] dims = new long[(int)count];
						Check(Fn<GetDimensionsFn>(62)(info, dims, count));
						shapes[i] = dims;
						long total = 1;
						foreach (long d in dims)
						{
							total *= d;
						}
						Check(Fn<GetTensorDataFn>(51)(results[i], out IntPtr pointer));
						arrays[i] = new float[total];
						Marshal.Copy(pointer, arrays[i], 0, (int)total);
					}
					finally
					{
						Fn<ReleaseFn>(99)(info);
					}
				}
				return arrays;
			}
			finally
			{
				foreach (IntPtr r in results)
				{
					if (r != IntPtr.Zero)
					{
						Fn<ReleaseFn>(96)(r);
					}
				}
				if (tensor != IntPtr.Zero)
				{
					Fn<ReleaseFn>(96)(tensor);
				}
				pin.Free();
				Marshal.FreeHGlobal(inputName);
				foreach (IntPtr n in outputNames)
				{
					if (n != IntPtr.Zero)
					{
						Marshal.FreeHGlobal(n);
					}
				}
			}
		}

		public void Dispose()
		{
			if (_session != IntPtr.Zero)
			{
				Fn<ReleaseFn>(95)(_session);
				_session = IntPtr.Zero;
			}
			if (_memory != IntPtr.Zero)
			{
				Fn<ReleaseFn>(94)(_memory);
				_memory = IntPtr.Zero;
			}
		}
	}
}
