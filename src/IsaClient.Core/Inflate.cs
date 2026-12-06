using System;
using System.IO;

namespace IsaClient.Core;

public sealed class Inflate
{
	private static readonly ushort[] LengthBase = { 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258 };

	private static readonly byte[] LengthExtra = { 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0 };

	private static readonly ushort[] DistanceBase = { 1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577 };

	private static readonly byte[] DistanceExtra = { 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13 };

	private static readonly byte[] CodeOrder = { 16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15 };

	private sealed class Huffman
	{
		public readonly short[] Counts = new short[16];

		public readonly short[] Symbols;

		public Huffman(int size)
		{
			Symbols = new short[size];
		}

		public void Build(byte[] lengths, int offset, int count)
		{
			Array.Clear(Counts, 0, 16);
			for (int i = 0; i < count; i++)
			{
				Counts[lengths[offset + i]]++;
			}
			Counts[0] = 0;
			short[] starts = new short[16];
			for (int i = 1; i < 16; i++)
			{
				starts[i] = (short)(starts[i - 1] + Counts[i - 1]);
			}
			for (int i = 0; i < count; i++)
			{
				if (lengths[offset + i] != 0)
				{
					Symbols[starts[lengths[offset + i]]++] = (short)i;
				}
			}
		}
	}

	private readonly byte[] _input;

	private int _position;

	private int _bits;

	private int _bitCount;

	private byte[] _output;

	private int _length;

	private Inflate(byte[] input, int start, int sizeHint)
	{
		_input = input;
		_position = start;
		_output = new byte[Math.Max(1024, sizeHint)];
	}

	public static byte[] Gunzip(byte[] data)
	{
		if (data.Length < 18 || data[0] != 0x1F || data[1] != 0x8B || data[2] != 8)
		{
			throw new InvalidDataException("Not a gzip stream");
		}
		int flags = data[3];
		int at = 10;
		if ((flags & 4) != 0)
		{
			at += 2 + (data[at] | (data[at + 1] << 8));
		}
		if ((flags & 8) != 0)
		{
			while (data[at++] != 0)
			{
			}
		}
		if ((flags & 16) != 0)
		{
			while (data[at++] != 0)
			{
			}
		}
		if ((flags & 2) != 0)
		{
			at += 2;
		}
		int size = data[data.Length - 4] | (data[data.Length - 3] << 8) | (data[data.Length - 2] << 16) | (data[data.Length - 1] << 24);
		Inflate inflate = new Inflate(data, at, size);
		inflate.Run();
		return inflate.Result();
	}

	public static byte[] Gunzip(Stream stream)
	{
		using MemoryStream memory = new MemoryStream();
		stream.CopyTo(memory);
		return Gunzip(memory.ToArray());
	}

	private byte[] Result()
	{
		if (_length == _output.Length)
		{
			return _output;
		}
		byte[] result = new byte[_length];
		Buffer.BlockCopy(_output, 0, result, 0, _length);
		return result;
	}

	private int Bits(int need)
	{
		int value = _bits;
		while (_bitCount < need)
		{
			if (_position >= _input.Length)
			{
				throw new InvalidDataException("Compressed data ended early");
			}
			value |= _input[_position++] << _bitCount;
			_bitCount += 8;
		}
		_bits = value >> need;
		_bitCount -= need;
		return value & ((1 << need) - 1);
	}

	private void Put(byte value)
	{
		if (_length == _output.Length)
		{
			Array.Resize(ref _output, _output.Length * 2);
		}
		_output[_length++] = value;
	}

	private void Run()
	{
		Huffman lengths = new Huffman(288);
		Huffman distances = new Huffman(30);
		int last;
		do
		{
			last = Bits(1);
			switch (Bits(2))
			{
			case 0:
				Stored();
				break;
			case 1:
				Fixed(lengths, distances);
				Codes(lengths, distances);
				break;
			case 2:
				Dynamic(lengths, distances);
				Codes(lengths, distances);
				break;
			default:
				throw new InvalidDataException("Bad block type");
			}
		}
		while (last == 0);
	}

	private void Stored()
	{
		_bits = 0;
		_bitCount = 0;
		int length = _input[_position] | (_input[_position + 1] << 8);
		_position += 4;
		if (_position + length > _input.Length)
		{
			throw new InvalidDataException("Stored block ended early");
		}
		while (_length + length > _output.Length)
		{
			Array.Resize(ref _output, _output.Length * 2);
		}
		Buffer.BlockCopy(_input, _position, _output, _length, length);
		_length += length;
		_position += length;
	}

	private int Decode(Huffman huffman)
	{
		int code = 0;
		int first = 0;
		int index = 0;
		for (int length = 1; length < 16; length++)
		{
			code |= Bits(1);
			int count = huffman.Counts[length];
			if (code - count < first)
			{
				return huffman.Symbols[index + (code - first)];
			}
			index += count;
			first += count;
			first <<= 1;
			code <<= 1;
		}
		throw new InvalidDataException("Bad Huffman code");
	}

	private static void Fixed(Huffman lengths, Huffman distances)
	{
		byte[] table = new byte[318];
		int i = 0;
		for (; i < 144; i++)
		{
			table[i] = 8;
		}
		for (; i < 256; i++)
		{
			table[i] = 9;
		}
		for (; i < 280; i++)
		{
			table[i] = 7;
		}
		for (; i < 288; i++)
		{
			table[i] = 8;
		}
		for (; i < 318; i++)
		{
			table[i] = 5;
		}
		lengths.Build(table, 0, 288);
		distances.Build(table, 288, 30);
	}

	private void Dynamic(Huffman lengths, Huffman distances)
	{
		int literalCount = Bits(5) + 257;
		int distanceCount = Bits(5) + 1;
		int codeCount = Bits(4) + 4;
		byte[] table = new byte[320];
		for (int i = 0; i < codeCount; i++)
		{
			table[CodeOrder[i]] = (byte)Bits(3);
		}
		Huffman codes = new Huffman(19);
		codes.Build(table, 0, 19);
		Array.Clear(table, 0, 19);
		int index = 0;
		while (index < literalCount + distanceCount)
		{
			int symbol = Decode(codes);
			if (symbol < 16)
			{
				table[index++] = (byte)symbol;
				continue;
			}
			byte value = 0;
			int repeat;
			if (symbol == 16)
			{
				if (index == 0)
				{
					throw new InvalidDataException("Repeat with no previous length");
				}
				value = table[index - 1];
				repeat = 3 + Bits(2);
			}
			else if (symbol == 17)
			{
				repeat = 3 + Bits(3);
			}
			else
			{
				repeat = 11 + Bits(7);
			}
			if (index + repeat > literalCount + distanceCount)
			{
				throw new InvalidDataException("Too many lengths");
			}
			while (repeat-- > 0)
			{
				table[index++] = value;
			}
		}
		lengths.Build(table, 0, literalCount);
		distances.Build(table, literalCount, distanceCount);
	}

	private void Codes(Huffman lengths, Huffman distances)
	{
		while (true)
		{
			int symbol = Decode(lengths);
			if (symbol < 256)
			{
				Put((byte)symbol);
				continue;
			}
			if (symbol == 256)
			{
				return;
			}
			symbol -= 257;
			if (symbol >= 29)
			{
				throw new InvalidDataException("Bad length code");
			}
			int length = LengthBase[symbol] + Bits(LengthExtra[symbol]);
			int distanceSymbol = Decode(distances);
			if (distanceSymbol >= 30)
			{
				throw new InvalidDataException("Bad distance code");
			}
			int distance = DistanceBase[distanceSymbol] + Bits(DistanceExtra[distanceSymbol]);
			if (distance > _length)
			{
				throw new InvalidDataException("Distance too far back");
			}
			while (_length + length > _output.Length)
			{
				Array.Resize(ref _output, _output.Length * 2);
			}
			int from = _length - distance;
			for (int i = 0; i < length; i++)
			{
				_output[_length++] = _output[from + i];
			}
		}
	}
}
