using System;
using System.IO;
using Microsoft.Xna.Framework.Graphics;

namespace IsaClient.Fna;

internal static class FnaImage
{
	public static IntPtr Read(Stream stream, out int width, out int height, out int length)
	{
		return FNA3D.ReadImageStream(stream, out width, out height, out length);
	}

	public static void Free(IntPtr memory)
	{
		FNA3D.FNA3D_Image_Free(memory);
	}

	public static void WritePng(Stream stream, int width, int height, IntPtr data)
	{
		FNA3D.WritePNGStream(stream, width, height, width, height, data);
	}

	public static void WriteJpg(Stream stream, int width, int height, IntPtr data, int quality)
	{
		FNA3D.WriteJPGStream(stream, width, height, width, height, data, quality);
	}
}
