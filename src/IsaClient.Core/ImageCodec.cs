using System;
using System.IO;
using System.Runtime.InteropServices;

namespace IsaClient.Core;

internal static class ImageCodec
{
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int ReadFunc(IntPtr context, IntPtr data, int size);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate void SkipFunc(IntPtr context, int n);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate int EofFunc(IntPtr context);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	private delegate void WriteFunc(IntPtr context, IntPtr data, int size);

	[DllImport("FNA3D", CallingConvention = CallingConvention.Cdecl)]
	private static extern IntPtr FNA3D_Image_Load(ReadFunc readFunc, SkipFunc skipFunc, EofFunc eofFunc, IntPtr context, out int width, out int height, out int length, int forceWidth, int forceHeight, byte zoom);

	[DllImport("FNA3D", CallingConvention = CallingConvention.Cdecl, EntryPoint = "FNA3D_Image_Free")]
	private static extern void NativeFree(IntPtr memory);

	public static void FNA3D_Image_Free(IntPtr memory)
	{
		if (Engine.IsFna)
		{
			IsaClient.Fna.FnaImage.Free(memory);
			return;
		}
		NativeFree(memory);
	}

	[DllImport("FNA3D", CallingConvention = CallingConvention.Cdecl)]
	private static extern void FNA3D_Image_SavePNG(WriteFunc writeFunc, IntPtr context, int sourceWidth, int sourceHeight, int width, int height, IntPtr data);

	[DllImport("FNA3D", CallingConvention = CallingConvention.Cdecl)]
	private static extern void FNA3D_Image_SaveJPG(WriteFunc writeFunc, IntPtr context, int sourceWidth, int sourceHeight, int width, int height, IntPtr data, int quality);

	public static IntPtr Read(Stream stream, out int width, out int height, out int length)
	{
		if (Engine.IsFna)
		{
			return IsaClient.Fna.FnaImage.Read(stream, out width, out height, out length);
		}
		byte[] buffer = new byte[4096];
		ReadFunc read = delegate(IntPtr context, IntPtr data, int size)
		{
			int total = 0;
			while (total < size)
			{
				int chunk = stream.Read(buffer, 0, Math.Min(buffer.Length, size - total));
				if (chunk <= 0)
				{
					break;
				}
				Marshal.Copy(buffer, 0, data + total, chunk);
				total += chunk;
			}
			return total;
		};
		SkipFunc skip = delegate(IntPtr context, int n)
		{
			if (stream.CanSeek)
			{
				stream.Seek(n, SeekOrigin.Current);
				return;
			}
			while (n > 0)
			{
				int chunk = stream.Read(buffer, 0, Math.Min(buffer.Length, n));
				if (chunk <= 0)
				{
					break;
				}
				n -= chunk;
			}
		};
		EofFunc eof = context => (stream.CanSeek && stream.Position >= stream.Length) ? 1 : 0;
		IntPtr result = FNA3D_Image_Load(read, skip, eof, IntPtr.Zero, out width, out height, out length, -1, -1, 0);
		GC.KeepAlive(read);
		GC.KeepAlive(skip);
		GC.KeepAlive(eof);
		return result;
	}

	public static void WritePng(Stream stream, int width, int height, IntPtr data)
	{
		if (Engine.IsFna)
		{
			IsaClient.Fna.FnaImage.WritePng(stream, width, height, data);
			return;
		}
		WriteFunc write = Writer(stream);
		FNA3D_Image_SavePNG(write, IntPtr.Zero, width, height, width, height, data);
		GC.KeepAlive(write);
	}

	public static void WriteJpg(Stream stream, int width, int height, IntPtr data, int quality)
	{
		if (Engine.IsFna)
		{
			IsaClient.Fna.FnaImage.WriteJpg(stream, width, height, data, quality);
			return;
		}
		WriteFunc write = Writer(stream);
		FNA3D_Image_SaveJPG(write, IntPtr.Zero, width, height, width, height, data, quality);
		GC.KeepAlive(write);
	}

	private static WriteFunc Writer(Stream stream)
	{
		return delegate(IntPtr context, IntPtr data, int size)
		{
			byte[] bytes = new byte[size];
			Marshal.Copy(data, bytes, 0, size);
			stream.Write(bytes, 0, size);
		};
	}
}
