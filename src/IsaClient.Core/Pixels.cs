using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace IsaClient.Core;

public sealed class Pixels
{
	public readonly int Width;

	public readonly int Height;

	public readonly byte[] Data;

	public Pixels(int width, int height)
		: this(width, height, new byte[Math.Max(1, width) * Math.Max(1, height) * 4])
	{
	}

	public Pixels(int width, int height, byte[] data)
	{
		Width = Math.Max(1, width);
		Height = Math.Max(1, height);
		Data = data;
	}

	public Color this[int x, int y]
	{
		get
		{
			int i = (y * Width + x) * 4;
			return new Color(Data[i], Data[i + 1], Data[i + 2], Data[i + 3]);
		}
		set
		{
			int i = (y * Width + x) * 4;
			Data[i] = value.R;
			Data[i + 1] = value.G;
			Data[i + 2] = value.B;
			Data[i + 3] = value.A;
		}
	}

	public static Pixels Decode(byte[] data)
	{
		if (data == null || data.Length < 4)
		{
			throw new InvalidDataException("Not a picture");
		}
		if (GifDecoder.IsGif(data))
		{
			GifDecoder gif = new GifDecoder(data);
			return gif.Next();
		}
		using MemoryStream stream = new MemoryStream(data);
		Pixels pixels = Load(stream);
		int orientation = ImageInfo.Orientation(data);
		return (orientation > 1) ? pixels.Oriented(orientation) : pixels;
	}

	public static Pixels Decode(Stream stream)
	{
		using MemoryStream memory = new MemoryStream();
		stream.CopyTo(memory);
		return Decode(memory.ToArray());
	}

	public static Pixels TryDecode(byte[] data)
	{
		try
		{
			return Decode(data);
		}
		catch
		{
			return null;
		}
	}

	public static Pixels FromFile(string path)
	{
		return Decode(File.ReadAllBytes(path));
	}

	private static Pixels Load(Stream stream)
	{
		IntPtr native = FNA3D.ReadImageStream(stream, out int width, out int height, out int len);
		if (native == IntPtr.Zero || width <= 0 || height <= 0)
		{
			throw new InvalidDataException("Not a picture");
		}
		try
		{
			byte[] bytes = new byte[width * height * 4];
			Marshal.Copy(native, bytes, 0, Math.Min(len, bytes.Length));
			return new Pixels(width, height, bytes);
		}
		finally
		{
			FNA3D.FNA3D_Image_Free(native);
		}
	}

	public static Pixels FromIcon(byte[] ico, int size)
	{
		int count = BitConverter.ToUInt16(ico, 4);
		int best = -1;
		int bestSize = 0;
		for (int i = 0; i < count; i++)
		{
			int entry = 6 + i * 16;
			int width = (ico[entry] == 0) ? 256 : ico[entry];
			bool better = best < 0 || (width >= size && (bestSize < size || width < bestSize)) || (bestSize < size && width > bestSize);
			if (better)
			{
				best = i;
				bestSize = width;
			}
		}
		if (best < 0)
		{
			throw new InvalidDataException("Empty icon");
		}
		int at = 6 + best * 16;
		int length = BitConverter.ToInt32(ico, at + 8);
		int offset = BitConverter.ToInt32(ico, at + 12);
		byte[] image = new byte[length];
		Array.Copy(ico, offset, image, 0, length);
		Pixels pixels = (image.Length > 4 && image[0] == 0x89 && image[1] == 'P') ? Decode(image) : FromDib(image);
		return (pixels.Width == size) ? pixels : pixels.Resized(size, size);
	}

	private static Pixels FromDib(byte[] dib)
	{
		int header = BitConverter.ToInt32(dib, 0);
		int width = BitConverter.ToInt32(dib, 4);
		int height = Math.Abs(BitConverter.ToInt32(dib, 8)) / 2;
		int bpp = BitConverter.ToUInt16(dib, 14);
		if (bpp != 32)
		{
			throw new InvalidDataException("Only 32-bit icons");
		}
		Pixels pixels = new Pixels(width, height);
		for (int y = 0; y < height; y++)
		{
			int row = header + (height - 1 - y) * width * 4;
			for (int x = 0; x < width; x++)
			{
				int s = row + x * 4;
				int d = (y * width + x) * 4;
				pixels.Data[d] = dib[s + 2];
				pixels.Data[d + 1] = dib[s + 1];
				pixels.Data[d + 2] = dib[s];
				pixels.Data[d + 3] = dib[s + 3];
			}
		}
		return pixels;
	}

	public static Pixels FromTexture(Texture2D texture)
	{
		Color[] colors = new Color[texture.Width * texture.Height];
		texture.GetData(colors);
		Pixels pixels = new Pixels(texture.Width, texture.Height);
		for (int i = 0; i < colors.Length; i++)
		{
			Color c = colors[i];
			pixels.Data[i * 4] = c.R;
			pixels.Data[i * 4 + 1] = c.G;
			pixels.Data[i * 4 + 2] = c.B;
			pixels.Data[i * 4 + 3] = c.A;
		}
		return pixels;
	}

	public static Pixels FromColors(Color[] colors, int width, int height)
	{
		Pixels pixels = new Pixels(width, height);
		for (int i = 0; i < width * height; i++)
		{
			Color c = colors[i];
			pixels.Data[i * 4] = c.R;
			pixels.Data[i * 4 + 1] = c.G;
			pixels.Data[i * 4 + 2] = c.B;
			pixels.Data[i * 4 + 3] = c.A;
		}
		return pixels;
	}

	public Pixels Clone()
	{
		return new Pixels(Width, Height, (byte[])Data.Clone());
	}

	public bool HasTransparency
	{
		get
		{
			for (int i = 3; i < Data.Length; i += 4)
			{
				if (Data[i] != 255)
				{
					return true;
				}
			}
			return false;
		}
	}

	public byte[] ToPng()
	{
		using MemoryStream stream = new MemoryStream();
		WritePng(stream);
		return stream.ToArray();
	}

	public void WritePng(Stream stream)
	{
		GCHandle handle = GCHandle.Alloc(Data, GCHandleType.Pinned);
		try
		{
			FNA3D.WritePNGStream(stream, Width, Height, Width, Height, handle.AddrOfPinnedObject());
		}
		finally
		{
			handle.Free();
		}
	}

	public void SavePng(string path)
	{
		using FileStream stream = File.Create(path);
		WritePng(stream);
	}

	public byte[] ToJpeg(int quality = 90)
	{
		return ToJpeg(quality, Color.White);
	}

	public byte[] ToJpeg(int quality, Color background)
	{
		Pixels flat = Flattened(background);
		using MemoryStream stream = new MemoryStream();
		GCHandle handle = GCHandle.Alloc(flat.Data, GCHandleType.Pinned);
		try
		{
			FNA3D.WriteJPGStream(stream, Width, Height, Width, Height, handle.AddrOfPinnedObject(), Math.Max(1, Math.Min(100, quality)));
		}
		finally
		{
			handle.Free();
		}
		return stream.ToArray();
	}

	public Pixels Flattened(Color background)
	{
		Pixels flat = new Pixels(Width, Height);
		for (int i = 0; i < Data.Length; i += 4)
		{
			int a = Data[i + 3];
			flat.Data[i] = (byte)((Data[i] * a + background.R * (255 - a)) / 255);
			flat.Data[i + 1] = (byte)((Data[i + 1] * a + background.G * (255 - a)) / 255);
			flat.Data[i + 2] = (byte)((Data[i + 2] * a + background.B * (255 - a)) / 255);
			flat.Data[i + 3] = 255;
		}
		return flat;
	}

	public Color[] ToColors(bool premultiply = true)
	{
		Color[] colors = new Color[Width * Height];
		for (int i = 0; i < colors.Length; i++)
		{
			int p = i * 4;
			int a = Data[p + 3];
			colors[i] = (!premultiply || a == 255) ? new Color(Data[p], Data[p + 1], Data[p + 2], (byte)a) : new Color(Data[p] * a / 255, Data[p + 1] * a / 255, Data[p + 2] * a / 255, a);
		}
		return colors;
	}

	public Texture2D ToTexture(GraphicsDevice device, bool premultiply = true)
	{
		Texture2D texture = new Texture2D(device, Width, Height, mipMap: false, SurfaceFormat.Color);
		texture.SetData(ToColors(premultiply));
		return texture;
	}

	public Pixels Fit(int maxWidth, int maxHeight, bool smooth = true)
	{
		double scale = Math.Min(1.0, Math.Min((double)maxWidth / Width, (double)maxHeight / Height));
		if (scale >= 1.0)
		{
			return this;
		}
		return Resized(Math.Max(1, (int)Math.Round(Width * scale)), Math.Max(1, (int)Math.Round(Height * scale)), smooth);
	}

	public Pixels Resized(int width, int height, bool smooth = true)
	{
		width = Math.Max(1, width);
		height = Math.Max(1, height);
		if (width == Width && height == Height)
		{
			return Clone();
		}
		Pixels result = new Pixels(width, height);
		if (!smooth)
		{
			for (int y = 0; y < height; y++)
			{
				int sy = Math.Min(Height - 1, (int)((long)y * Height / height));
				for (int x = 0; x < width; x++)
				{
					int sx = Math.Min(Width - 1, (int)((long)x * Width / width));
					Buffer.BlockCopy(Data, (sy * Width + sx) * 4, result.Data, (y * width + x) * 4, 4);
				}
			}
			return result;
		}
		if (width <= Width && height <= Height)
		{
			AreaAverage(result);
		}
		else
		{
			Bilinear(result);
		}
		return result;
	}

	private void AreaAverage(Pixels result)
	{
		double fx = (double)Width / result.Width;
		double fy = (double)Height / result.Height;
		for (int y = 0; y < result.Height; y++)
		{
			double y0 = y * fy;
			double y1 = y0 + fy;
			for (int x = 0; x < result.Width; x++)
			{
				double x0 = x * fx;
				double x1 = x0 + fx;
				double r = 0, g = 0, b = 0, a = 0, total = 0;
				for (int sy = (int)y0; sy < Math.Min(Height, (int)Math.Ceiling(y1)); sy++)
				{
					double wy = Math.Min(y1, sy + 1) - Math.Max(y0, sy);
					for (int sx = (int)x0; sx < Math.Min(Width, (int)Math.Ceiling(x1)); sx++)
					{
						double w = (Math.Min(x1, sx + 1) - Math.Max(x0, sx)) * wy;
						int p = (sy * Width + sx) * 4;
						double pa = Data[p + 3] * w;
						r += Data[p] * pa;
						g += Data[p + 1] * pa;
						b += Data[p + 2] * pa;
						a += pa;
						total += w;
					}
				}
				int o = (y * result.Width + x) * 4;
				if (a > 0)
				{
					result.Data[o] = (byte)Math.Min(255.0, r / a + 0.5);
					result.Data[o + 1] = (byte)Math.Min(255.0, g / a + 0.5);
					result.Data[o + 2] = (byte)Math.Min(255.0, b / a + 0.5);
				}
				result.Data[o + 3] = (byte)Math.Min(255.0, (total > 0) ? (a / total + 0.5) : 0.0);
			}
		}
	}

	private void Bilinear(Pixels result)
	{
		double fx = (double)Width / result.Width;
		double fy = (double)Height / result.Height;
		for (int y = 0; y < result.Height; y++)
		{
			double sy = Math.Max(0.0, (y + 0.5) * fy - 0.5);
			int y0 = Math.Min(Height - 1, (int)sy);
			int y1 = Math.Min(Height - 1, y0 + 1);
			double ty = sy - y0;
			for (int x = 0; x < result.Width; x++)
			{
				double sx = Math.Max(0.0, (x + 0.5) * fx - 0.5);
				int x0 = Math.Min(Width - 1, (int)sx);
				int x1 = Math.Min(Width - 1, x0 + 1);
				double tx = sx - x0;
				int o = (y * result.Width + x) * 4;
				for (int c = 0; c < 4; c++)
				{
					double top = Data[(y0 * Width + x0) * 4 + c] * (1 - tx) + Data[(y0 * Width + x1) * 4 + c] * tx;
					double bottom = Data[(y1 * Width + x0) * 4 + c] * (1 - tx) + Data[(y1 * Width + x1) * 4 + c] * tx;
					result.Data[o + c] = (byte)Math.Min(255.0, top * (1 - ty) + bottom * ty + 0.5);
				}
			}
		}
	}

	public Pixels Crop(Rectangle area)
	{
		area = Rectangle.Intersect(area, new Rectangle(0, 0, Width, Height));
		Pixels result = new Pixels(area.Width, area.Height);
		for (int y = 0; y < area.Height; y++)
		{
			Buffer.BlockCopy(Data, ((area.Y + y) * Width + area.X) * 4, result.Data, y * result.Width * 4, area.Width * 4);
		}
		return result;
	}

	public Pixels Oriented(int orientation)
	{
		bool turned = orientation >= 5 && orientation <= 8;
		int w = turned ? Height : Width;
		int h = turned ? Width : Height;
		Pixels result = new Pixels(w, h);
		for (int y = 0; y < Height; y++)
		{
			for (int x = 0; x < Width; x++)
			{
				int dx, dy;
				switch (orientation)
				{
				case 2: dx = Width - 1 - x; dy = y; break;
				case 3: dx = Width - 1 - x; dy = Height - 1 - y; break;
				case 4: dx = x; dy = Height - 1 - y; break;
				case 5: dx = y; dy = x; break;
				case 6: dx = Height - 1 - y; dy = x; break;
				case 7: dx = Height - 1 - y; dy = Width - 1 - x; break;
				case 8: dx = y; dy = Width - 1 - x; break;
				default: dx = x; dy = y; break;
				}
				Buffer.BlockCopy(Data, (y * Width + x) * 4, result.Data, (dy * w + dx) * 4, 4);
			}
		}
		return result;
	}

	public void Clear(Color color)
	{
		for (int i = 0; i < Data.Length; i += 4)
		{
			Data[i] = color.R;
			Data[i + 1] = color.G;
			Data[i + 2] = color.B;
			Data[i + 3] = color.A;
		}
	}

	public void Blend(int x, int y, Color color)
	{
		if (x < 0 || y < 0 || x >= Width || y >= Height || color.A == 0)
		{
			return;
		}
		int i = (y * Width + x) * 4;
		if (color.A == 255)
		{
			Data[i] = color.R;
			Data[i + 1] = color.G;
			Data[i + 2] = color.B;
			Data[i + 3] = 255;
			return;
		}
		int sa = color.A;
		int da = Data[i + 3];
		int oa = sa + da * (255 - sa) / 255;
		if (oa == 0)
		{
			return;
		}
		Data[i] = (byte)((color.R * sa + Data[i] * da * (255 - sa) / 255) / oa);
		Data[i + 1] = (byte)((color.G * sa + Data[i + 1] * da * (255 - sa) / 255) / oa);
		Data[i + 2] = (byte)((color.B * sa + Data[i + 2] * da * (255 - sa) / 255) / oa);
		Data[i + 3] = (byte)oa;
	}

	public void Fill(Rectangle area, Color color)
	{
		area = Rectangle.Intersect(area, new Rectangle(0, 0, Width, Height));
		for (int y = area.Top; y < area.Bottom; y++)
		{
			for (int x = area.Left; x < area.Right; x++)
			{
				Blend(x, y, color);
			}
		}
	}

	public void FillGradient(Rectangle area, Color top, Color bottom)
	{
		Rectangle clip = Rectangle.Intersect(area, new Rectangle(0, 0, Width, Height));
		for (int y = clip.Top; y < clip.Bottom; y++)
		{
			float t = (area.Height <= 1) ? 0f : (float)(y - area.Top) / (area.Height - 1);
			Color color = Color.Lerp(top, bottom, t);
			for (int x = clip.Left; x < clip.Right; x++)
			{
				Blend(x, y, color);
			}
		}
	}

	public void Frame(Rectangle area, Color color, int thickness = 1)
	{
		Fill(new Rectangle(area.X, area.Y, area.Width, thickness), color);
		Fill(new Rectangle(area.X, area.Bottom - thickness, area.Width, thickness), color);
		Fill(new Rectangle(area.X, area.Y + thickness, thickness, area.Height - thickness * 2), color);
		Fill(new Rectangle(area.Right - thickness, area.Y + thickness, thickness, area.Height - thickness * 2), color);
	}

	public void Draw(Pixels source, Rectangle area, bool smooth = true)
	{
		Pixels sized = (source.Width == area.Width && source.Height == area.Height) ? source : source.Resized(area.Width, area.Height, smooth);
		for (int y = 0; y < sized.Height; y++)
		{
			int dy = area.Y + y;
			if (dy < 0 || dy >= Height)
			{
				continue;
			}
			for (int x = 0; x < sized.Width; x++)
			{
				int p = (y * sized.Width + x) * 4;
				Blend(area.X + x, dy, new Color(sized.Data[p], sized.Data[p + 1], sized.Data[p + 2], sized.Data[p + 3]));
			}
		}
	}
}
