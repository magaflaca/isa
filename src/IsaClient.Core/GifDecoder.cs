using System;
using System.Collections.Generic;
using System.IO;

namespace IsaClient.Core;

public sealed class GifDecoder
{
	private struct FrameInfo
	{
		public int Offset;

		public int Delay;

		public int Disposal;

		public int Transparent;
	}

	private readonly byte[] _data;

	private readonly byte[] _global;

	private readonly int _background;

	private readonly List<FrameInfo> _frames = new List<FrameInfo>();

	private byte[] _canvas;

	private byte[] _previous;

	private int _next;

	private int _lastDisposal;

	private int _lastX, _lastY, _lastW, _lastH;

	public int Width { get; }

	public int Height { get; }

	public int FrameCount => _frames.Count;

	public int NextIndex => _next;

	public static bool IsGif(byte[] data)
	{
		return data != null && data.Length >= 6 && data[0] == 'G' && data[1] == 'I' && data[2] == 'F';
	}

	public GifDecoder(byte[] data)
	{
		if (!IsGif(data) || data.Length < 13)
		{
			throw new InvalidDataException("Not a GIF");
		}
		_data = data;
		Width = data[6] | (data[7] << 8);
		Height = data[8] | (data[9] << 8);
		if (Width <= 0 || Height <= 0)
		{
			throw new InvalidDataException("Bad GIF size");
		}
		int flags = data[10];
		_background = data[11];
		int pos = 13;
		if ((flags & 0x80) != 0)
		{
			int size = 3 << ((flags & 7) + 1);
			_global = new byte[size];
			Array.Copy(data, pos, _global, 0, Math.Min(size, data.Length - pos));
			pos += size;
		}
		Scan(pos);
		if (_frames.Count == 0)
		{
			throw new InvalidDataException("GIF without frames");
		}
		Reset();
	}

	public int Delay(int index)
	{
		return _frames[index].Delay;
	}

	public int[] Delays()
	{
		int[] delays = new int[_frames.Count];
		for (int i = 0; i < delays.Length; i++)
		{
			delays[i] = _frames[i].Delay;
		}
		return delays;
	}

	public void Reset()
	{
		_canvas = new byte[Width * Height * 4];
		_previous = null;
		_next = 0;
		_lastDisposal = 0;
	}

	public Pixels Frame(int index)
	{
		if (index < _next)
		{
			Reset();
		}
		Pixels result = null;
		while (_next <= index)
		{
			result = Next();
		}
		return result;
	}

	public Pixels Next()
	{
		if (_next >= _frames.Count)
		{
			Reset();
		}
		FrameInfo frame = _frames[_next];
		if (_lastDisposal == 2)
		{
			ClearArea(_lastX, _lastY, _lastW, _lastH);
		}
		else if (_lastDisposal == 3 && _previous != null)
		{
			Buffer.BlockCopy(_previous, 0, _canvas, 0, _canvas.Length);
		}
		if (frame.Disposal == 3)
		{
			_previous = (byte[])_canvas.Clone();
		}
		DecodeImage(frame);
		_lastDisposal = frame.Disposal;
		_next++;
		return new Pixels(Width, Height, (byte[])_canvas.Clone());
	}

	private void ClearArea(int x, int y, int w, int h)
	{
		for (int yy = Math.Max(0, y); yy < Math.Min(Height, y + h); yy++)
		{
			for (int xx = Math.Max(0, x); xx < Math.Min(Width, x + w); xx++)
			{
				int i = (yy * Width + xx) * 4;
				_canvas[i] = _canvas[i + 1] = _canvas[i + 2] = _canvas[i + 3] = 0;
			}
		}
	}

	private void Scan(int pos)
	{
		int delay = 100;
		int disposal = 0;
		int transparent = -1;
		while (pos < _data.Length)
		{
			int block = _data[pos++];
			if (block == 0x3B)
			{
				break;
			}
			if (block == 0x21)
			{
				if (pos >= _data.Length)
				{
					break;
				}
				int label = _data[pos++];
				if (label == 0xF9 && pos + 5 < _data.Length && _data[pos] >= 4)
				{
					int packed = _data[pos + 1];
					int hundredths = _data[pos + 2] | (_data[pos + 3] << 8);
					delay = (hundredths <= 1) ? 100 : (hundredths * 10);
					disposal = (packed >> 2) & 7;
					transparent = ((packed & 1) != 0) ? _data[pos + 4] : -1;
				}
				pos = SkipBlocks(pos);
				continue;
			}
			if (block == 0x2C)
			{
				int start = pos - 1;
				if (pos + 9 > _data.Length)
				{
					break;
				}
				int flags = _data[pos + 8];
				pos += 9;
				if ((flags & 0x80) != 0)
				{
					pos += 3 << ((flags & 7) + 1);
				}
				pos++;
				pos = SkipBlocks(pos);
				_frames.Add(new FrameInfo
				{
					Offset = start,
					Delay = delay,
					Disposal = disposal,
					Transparent = transparent
				});
				delay = 100;
				disposal = 0;
				transparent = -1;
				continue;
			}
			break;
		}
	}

	private int SkipBlocks(int pos)
	{
		while (pos < _data.Length)
		{
			int size = _data[pos++];
			if (size == 0)
			{
				break;
			}
			pos += size;
		}
		return pos;
	}

	private void DecodeImage(FrameInfo frame)
	{
		int pos = frame.Offset + 1;
		int fx = _data[pos] | (_data[pos + 1] << 8);
		int fy = _data[pos + 2] | (_data[pos + 3] << 8);
		int fw = _data[pos + 4] | (_data[pos + 5] << 8);
		int fh = _data[pos + 6] | (_data[pos + 7] << 8);
		int flags = _data[pos + 8];
		pos += 9;
		byte[] table = _global;
		if ((flags & 0x80) != 0)
		{
			int size = 3 << ((flags & 7) + 1);
			table = new byte[size];
			Array.Copy(_data, pos, table, 0, Math.Min(size, _data.Length - pos));
			pos += size;
		}
		bool interlaced = (flags & 0x40) != 0;
		_lastX = fx;
		_lastY = fy;
		_lastW = fw;
		_lastH = fh;
		if (table == null || fw <= 0 || fh <= 0 || pos >= _data.Length)
		{
			return;
		}
		int minCode = _data[pos++];
		byte[] indices = Lzw(ref pos, minCode, fw * fh);
		int colors = table.Length / 3;
		for (int i = 0; i < fh; i++)
		{
			int row = interlaced ? InterlacedRow(i, fh) : i;
			int y = fy + row;
			if (y < 0 || y >= Height)
			{
				continue;
			}
			for (int x = 0; x < fw; x++)
			{
				int cx = fx + x;
				if (cx < 0 || cx >= Width)
				{
					continue;
				}
				int index = indices[i * fw + x];
				if (index == frame.Transparent || index >= colors)
				{
					continue;
				}
				int o = (y * Width + cx) * 4;
				_canvas[o] = table[index * 3];
				_canvas[o + 1] = table[index * 3 + 1];
				_canvas[o + 2] = table[index * 3 + 2];
				_canvas[o + 3] = 255;
			}
		}
	}

	private static int InterlacedRow(int i, int height)
	{
		int pass1 = (height + 7) / 8;
		if (i < pass1)
		{
			return i * 8;
		}
		i -= pass1;
		int pass2 = (height + 3) / 8;
		if (i < pass2)
		{
			return i * 8 + 4;
		}
		i -= pass2;
		int pass3 = (height + 1) / 4;
		if (i < pass3)
		{
			return i * 4 + 2;
		}
		i -= pass3;
		return i * 2 + 1;
	}

	private byte[] Lzw(ref int pos, int minCode, int count)
	{
		byte[] output = new byte[count];
		if (minCode < 2 || minCode > 11)
		{
			pos = SkipBlocks(pos);
			return output;
		}
		int clear = 1 << minCode;
		int end = clear + 1;
		int[] prefix = new int[4096];
		byte[] suffix = new byte[4096];
		byte[] stack = new byte[4097];
		int codeSize = minCode + 1;
		int next = clear + 2;
		int old = -1;
		byte first = 0;
		int bits = 0;
		int buffer = 0;
		int written = 0;
		int blockLeft = 0;
		for (int i = 0; i < clear; i++)
		{
			prefix[i] = -1;
			suffix[i] = (byte)i;
		}
		while (written < count)
		{
			while (bits < codeSize)
			{
				if (blockLeft == 0)
				{
					if (pos >= _data.Length)
					{
						return output;
					}
					blockLeft = _data[pos++];
					if (blockLeft == 0)
					{
						return output;
					}
				}
				if (pos >= _data.Length)
				{
					return output;
				}
				buffer |= _data[pos++] << bits;
				bits += 8;
				blockLeft--;
			}
			int code = buffer & ((1 << codeSize) - 1);
			buffer >>= codeSize;
			bits -= codeSize;
			if (code == clear)
			{
				codeSize = minCode + 1;
				next = clear + 2;
				old = -1;
				continue;
			}
			if (code == end)
			{
				break;
			}
			if (old == -1)
			{
				if (code >= clear)
				{
					break;
				}
				output[written++] = suffix[code];
				old = code;
				first = suffix[code];
				continue;
			}
			int top = 0;
			int current = code;
			if (code >= next)
			{
				stack[top++] = first;
				current = old;
			}
			while (current >= clear && top < 4096)
			{
				stack[top++] = suffix[current];
				current = prefix[current];
			}
			if (current < 0 || current >= 4096)
			{
				break;
			}
			first = suffix[current];
			stack[top++] = first;
			while (top > 0 && written < count)
			{
				output[written++] = stack[--top];
			}
			if (next < 4096)
			{
				prefix[next] = old;
				suffix[next] = first;
				next++;
				if (next == (1 << codeSize) && codeSize < 12)
				{
					codeSize++;
				}
			}
			old = code;
		}
		while (blockLeft > 0 && pos < _data.Length)
		{
			pos++;
			blockLeft--;
		}
		pos = SkipBlocks(pos);
		return output;
	}
}
