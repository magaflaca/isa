using System;
using System.Runtime;
using System.Runtime.InteropServices;

namespace IsaClient.Core;

public static class MemoryGuard
{
	private const int RescuesPerMinute = 3;

	private static DateTime _firstRescue;

	private static int _rescues;

	[StructLayout(LayoutKind.Sequential)]
	private struct MemoryStatus
	{
		public uint Length;

		public uint Load;

		public ulong TotalPhysical;

		public ulong FreePhysical;

		public ulong TotalPageFile;

		public ulong FreePageFile;

		public ulong TotalVirtual;

		public ulong FreeVirtual;

		public ulong FreeExtendedVirtual;
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

	public static long FreeAddressSpace()
	{
		if (Environment.Is64BitProcess)
		{
			return -1L;
		}
		try
		{
			MemoryStatus status = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
			return GlobalMemoryStatusEx(ref status) ? (long)status.FreeVirtual : (-1L);
		}
		catch (Exception)
		{
			return -1L;
		}
	}

	private static void Clean()
	{
		GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
		GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
	}

	public static bool Rescue()
	{
		DateTime now = DateTime.UtcNow;
		if (now - _firstRescue > TimeSpan.FromMinutes(1))
		{
			_firstRescue = now;
			_rescues = 0;
		}
		if (++_rescues > RescuesPerMinute)
		{
			return false;
		}
		Clean();
		return true;
	}
}
