using System;
using System.IO;

namespace IsaClient.Core;

public static class ImageInfo
{
	public static bool TryMeasure(byte[] data, out int width, out int height, out bool animated)
	{
		width = height = 0;
		animated = false;
		if (data == null || data.Length < 24)
		{
			return false;
		}
		if (GifDecoder.IsGif(data))
		{
			try
			{
				GifDecoder gif = new GifDecoder(data);
				width = gif.Width;
				height = gif.Height;
				animated = gif.FrameCount > 1;
				return true;
			}
			catch
			{
				return false;
			}
		}
		if (data[0] == 0x89 && data[1] == 'P' && data[2] == 'N' && data[3] == 'G')
		{
			width = BigEndian(data, 16);
			height = BigEndian(data, 20);
			return width > 0 && height > 0;
		}
		if (data[0] == 'B' && data[1] == 'M' && data.Length >= 26)
		{
			width = BitConverter.ToInt32(data, 18);
			height = Math.Abs(BitConverter.ToInt32(data, 22));
			return width > 0 && height > 0;
		}
		if (data[0] == 0xFF && data[1] == 0xD8)
		{
			int pos = 2;
			while (pos + 9 < data.Length)
			{
				if (data[pos] != 0xFF)
				{
					pos++;
					continue;
				}
				int marker = data[pos + 1];
				if (marker == 0xD8 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7))
				{
					pos += 2;
					continue;
				}
				int length = (data[pos + 2] << 8) | data[pos + 3];
				if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC)
				{
					height = (data[pos + 5] << 8) | data[pos + 6];
					width = (data[pos + 7] << 8) | data[pos + 8];
					int orientation = Orientation(data);
					if (orientation >= 5 && orientation <= 8)
					{
						int t = width;
						width = height;
						height = t;
					}
					return width > 0 && height > 0;
				}
				pos += 2 + length;
			}
			return false;
		}
		if (data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F' && data[8] == 'W' && data[9] == 'E' && data[10] == 'B' && data[11] == 'P')
		{
			return false;
		}
		try
		{
			Pixels pixels = Pixels.Decode(data);
			width = pixels.Width;
			height = pixels.Height;
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static bool IsWebP(byte[] data)
	{
		return data != null && data.Length >= 12 && data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F' && data[8] == 'W' && data[9] == 'E' && data[10] == 'B' && data[11] == 'P';
	}

	public static int Orientation(byte[] data)
	{
		try
		{
			if (data == null || data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
			{
				return 1;
			}
			int pos = 2;
			while (pos + 4 < data.Length)
			{
				if (data[pos] != 0xFF)
				{
					return 1;
				}
				int marker = data[pos + 1];
				int length = (data[pos + 2] << 8) | data[pos + 3];
				if (marker == 0xDA)
				{
					return 1;
				}
				if (marker == 0xE1 && pos + 10 < data.Length && data[pos + 4] == 'E' && data[pos + 5] == 'x' && data[pos + 6] == 'i' && data[pos + 7] == 'f')
				{
					int tiff = pos + 10;
					bool little = data[tiff] == 'I';
					int ifd = tiff + Read32(data, tiff + 4, little);
					int entries = Read16(data, ifd, little);
					for (int i = 0; i < entries; i++)
					{
						int entry = ifd + 2 + i * 12;
						if (entry + 12 > data.Length)
						{
							break;
						}
						if (Read16(data, entry, little) == 0x0112)
						{
							int value = Read16(data, entry + 8, little);
							return (value >= 1 && value <= 8) ? value : 1;
						}
					}
					return 1;
				}
				pos += 2 + length;
			}
		}
		catch
		{
		}
		return 1;
	}

	private static int BigEndian(byte[] data, int at)
	{
		return (data[at] << 24) | (data[at + 1] << 16) | (data[at + 2] << 8) | data[at + 3];
	}

	private static int Read16(byte[] data, int at, bool little)
	{
		return little ? (data[at] | (data[at + 1] << 8)) : ((data[at] << 8) | data[at + 1]);
	}

	private static int Read32(byte[] data, int at, bool little)
	{
		return little ? (data[at] | (data[at + 1] << 8) | (data[at + 2] << 16) | (data[at + 3] << 24)) : ((data[at] << 24) | (data[at + 1] << 16) | (data[at + 2] << 8) | data[at + 3]);
	}
}
