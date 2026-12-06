using System;
using System.IO;
using IsaClient.Core;

namespace IsaClient.Building;

/// <summary>Minimal 32bpp BGRA bitmap (replaces the SkiaSharp dependency of the original client).</summary>
public sealed class PixelImage : IDisposable
{
	public int Width { get; private set; }

	public int Height { get; private set; }

	public int RowBytes => Width * 4;

	/// <summary>Pixels in BGRA order, row-major, 4 bytes per pixel.</summary>
	public byte[] Data { get; private set; }

	public static PixelImage Decode(Stream stream)
	{
		return Decode(stream, 100f);
	}

	/// <summary>Decodes an image, optionally downscaled to <paramref name="scalePercent"/> % of its size (area-averaged).</summary>
	public static PixelImage Decode(Stream stream, float scalePercent)
	{
		try
		{
			Pixels source = Pixels.Decode(stream);
			float scale = Math.Max(0.001f, Math.Min(100f, scalePercent)) / 100f;
			int width = Math.Max(1, (int)Math.Round((float)source.Width * scale));
			int height = Math.Max(1, (int)Math.Round((float)source.Height * scale));
			return FromPixels(source, width, height, sharp: false);
		}
		catch
		{
			return null;
		}
	}

	/// <summary>
	/// A picture file in any format Windows reads (GDI+, then Windows' codecs: WebP, HEIC, AVIF...), turned upright as the
	/// camera saved it, at <paramref name="scalePercent"/> % and then fitted to <paramref name="maxSide"/> pixels per side
	/// (<paramref name="fitted"/> says so). Null when nothing reads it.
	/// </summary>
	public static PixelImage Load(string path, float scalePercent, int maxSide, bool sharp, out int sourceWidth, out int sourceHeight, out bool fitted)
	{
		sourceWidth = 0;
		sourceHeight = 0;
		fitted = false;
		Pixels source = IsaClient.ChatImages.PictureFiles.ReadPixels(File.ReadAllBytes(path));
		if (source == null)
		{
			return null;
		}
		sourceWidth = source.Width;
		sourceHeight = source.Height;
		float scale = Math.Max(0.001f, Math.Min(100f, scalePercent)) / 100f;
		double width = Math.Max(1.0, Math.Round(source.Width * scale));
		double height = Math.Max(1.0, Math.Round(source.Height * scale));
		if (maxSide > 0 && Math.Max(width, height) > maxSide)
		{
			double fit = maxSide / Math.Max(width, height);
			width = Math.Max(1.0, Math.Floor(width * fit));
			height = Math.Max(1.0, Math.Floor(height * fit));
			fitted = true;
		}
		return FromPixels(source, (int)width, (int)height, sharp);
	}

	private static PixelImage FromPixels(Pixels source, int width, int height, bool sharp)
	{
		Pixels sized = (width == source.Width && height == source.Height) ? source : source.Resized(width, height, !sharp);
		byte[] data = new byte[sized.Width * sized.Height * 4];
		for (int i = 0; i < data.Length; i += 4)
		{
			data[i] = sized.Data[i + 2];
			data[i + 1] = sized.Data[i + 1];
			data[i + 2] = sized.Data[i];
			data[i + 3] = sized.Data[i + 3];
		}
		return new PixelImage
		{
			Width = sized.Width,
			Height = sized.Height,
			Data = data
		};
	}

	public PixelImage PeekPixels()
	{
		return this;
	}

	public byte[] GetPixelSpan()
	{
		return Data;
	}

	public void Dispose()
	{
	}
}
