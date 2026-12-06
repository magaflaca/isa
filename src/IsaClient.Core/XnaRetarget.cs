using System;
using System.Text;

namespace IsaClient.Core;

public static class XnaRetarget
{
	public static bool IsXnaName(string name)
	{
		return name != null && name.StartsWith("Microsoft.Xna.Framework", StringComparison.OrdinalIgnoreCase);
	}

	public static byte[] Patch(byte[] image)
	{
		try
		{
			return PatchCore(image) ?? image;
		}
		catch
		{
			return image;
		}
	}

	private static byte[] PatchCore(byte[] pe)
	{
		int lfanew = BitConverter.ToInt32(pe, 0x3C);
		if (BitConverter.ToUInt32(pe, lfanew) != 0x4550)
		{
			return null;
		}
		int coff = lfanew + 4;
		int sections = BitConverter.ToUInt16(pe, coff + 2);
		int optionalSize = BitConverter.ToUInt16(pe, coff + 16);
		int optional = coff + 20;
		int directories = optional + ((BitConverter.ToUInt16(pe, optional) == 0x20B) ? 112 : 96);
		int cliRva = BitConverter.ToInt32(pe, directories + 14 * 8);
		if (cliRva == 0)
		{
			return null;
		}
		int sectionTable = optional + optionalSize;
		int Offset(int rva)
		{
			for (int i = 0; i < sections; i++)
			{
				int s = sectionTable + i * 40;
				int va = BitConverter.ToInt32(pe, s + 12);
				int size = Math.Max(BitConverter.ToInt32(pe, s + 8), BitConverter.ToInt32(pe, s + 16));
				if (rva >= va && rva < va + size)
				{
					return rva - va + BitConverter.ToInt32(pe, s + 20);
				}
			}
			throw new FormatException();
		}
		int cli = Offset(cliRva);
		int root = Offset(BitConverter.ToInt32(pe, cli + 8));
		int versionLength = BitConverter.ToInt32(pe, root + 12);
		int at = root + 16 + versionLength + 2;
		int streamCount = BitConverter.ToUInt16(pe, at);
		at += 2;
		int tables = -1;
		int strings = -1;
		for (int i = 0; i < streamCount; i++)
		{
			int offset = BitConverter.ToInt32(pe, at);
			at += 8;
			int nameStart = at;
			while (pe[at] != 0)
			{
				at++;
			}
			string name = Encoding.ASCII.GetString(pe, nameStart, at - nameStart);
			at = nameStart + ((at - nameStart + 4) & ~3);
			if (name == "#~" || name == "#-")
			{
				tables = root + offset;
			}
			else if (name == "#Strings")
			{
				strings = root + offset;
			}
		}
		if (tables < 0 || strings < 0)
		{
			return null;
		}
		int heaps = pe[tables + 6];
		ulong valid = BitConverter.ToUInt64(pe, tables + 8);
		int[] rows = new int[64];
		int p = tables + 24;
		for (int t = 0; t < 64; t++)
		{
			if ((valid & (1UL << t)) != 0)
			{
				rows[t] = BitConverter.ToInt32(pe, p);
				p += 4;
			}
		}
		if ((heaps & 0x40) != 0)
		{
			p += 4;
		}
		if (rows[0x23] == 0)
		{
			return null;
		}
		int str = ((heaps & 1) != 0) ? 4 : 2;
		int guid = ((heaps & 2) != 0) ? 4 : 2;
		int blob = ((heaps & 4) != 0) ? 4 : 2;
		int Idx(int t) => (rows[t] < 65536) ? 2 : 4;
		int Coded(int bits, params int[] list)
		{
			int max = 0;
			foreach (int t in list)
			{
				if (t >= 0)
				{
					max = Math.Max(max, rows[t]);
				}
			}
			return (max < (1 << (16 - bits))) ? 2 : 4;
		}
		int typeDefOrRef = Coded(2, 0x02, 0x01, 0x1B);
		int hasConstant = Coded(2, 0x04, 0x08, 0x17);
		int hasCustomAttribute = Coded(5, 0x06, 0x04, 0x01, 0x02, 0x08, 0x09, 0x0A, 0x00, 0x0E, 0x17, 0x14, 0x11, 0x1A, 0x1B, 0x20, 0x23, 0x26, 0x27, 0x28, 0x2A, 0x2C, 0x2B);
		int hasFieldMarshal = Coded(1, 0x04, 0x08);
		int hasDeclSecurity = Coded(2, 0x02, 0x06, 0x20);
		int memberRefParent = Coded(3, 0x02, 0x01, 0x1A, 0x06, 0x1B);
		int hasSemantics = Coded(1, 0x14, 0x17);
		int methodDefOrRef = Coded(1, 0x06, 0x0A);
		int memberForwarded = Coded(1, 0x04, 0x06);
		int customAttributeType = Coded(3, -1, -1, 0x06, 0x0A, -1);
		int resolutionScope = Coded(2, 0x00, 0x1A, 0x23, 0x01);
		int[] size = new int[0x23];
		size[0x00] = 2 + str + guid * 3;
		size[0x01] = resolutionScope + str * 2;
		size[0x02] = 4 + str * 2 + typeDefOrRef + Idx(0x04) + Idx(0x06);
		size[0x03] = Idx(0x04);
		size[0x04] = 2 + str + blob;
		size[0x05] = Idx(0x06);
		size[0x06] = 8 + str + blob + Idx(0x08);
		size[0x07] = Idx(0x08);
		size[0x08] = 4 + str;
		size[0x09] = Idx(0x02) + typeDefOrRef;
		size[0x0A] = memberRefParent + str + blob;
		size[0x0B] = 2 + hasConstant + blob;
		size[0x0C] = hasCustomAttribute + customAttributeType + blob;
		size[0x0D] = hasFieldMarshal + blob;
		size[0x0E] = 2 + hasDeclSecurity + blob;
		size[0x0F] = 6 + Idx(0x02);
		size[0x10] = 4 + Idx(0x04);
		size[0x11] = blob;
		size[0x12] = Idx(0x02) + Idx(0x14);
		size[0x13] = Idx(0x14);
		size[0x14] = 2 + str + typeDefOrRef;
		size[0x15] = Idx(0x02) + Idx(0x17);
		size[0x16] = Idx(0x17);
		size[0x17] = 2 + str + blob;
		size[0x18] = 2 + Idx(0x06) + hasSemantics;
		size[0x19] = Idx(0x02) + methodDefOrRef * 2;
		size[0x1A] = str;
		size[0x1B] = blob;
		size[0x1C] = 2 + memberForwarded + str + Idx(0x1A);
		size[0x1D] = 4 + Idx(0x04);
		size[0x1E] = 8;
		size[0x1F] = 4;
		size[0x20] = 16 + blob + str * 2;
		size[0x21] = 4;
		size[0x22] = 12;
		for (int t = 0; t < 0x23; t++)
		{
			p += rows[t] * size[t];
		}
		int rowSize = 12 + blob * 2 + str * 2;
		byte[] result = null;
		for (int r = 0; r < rows[0x23]; r++)
		{
			int row = p + r * rowSize;
			int tokenField = row + 12;
			int nameField = tokenField + blob;
			int nameIndex = (str == 2) ? BitConverter.ToUInt16(pe, nameField) : BitConverter.ToInt32(pe, nameField);
			int end = strings + nameIndex;
			while (pe[end] != 0)
			{
				end++;
			}
			string name = Encoding.UTF8.GetString(pe, strings + nameIndex, end - strings - nameIndex);
			if (!IsXnaName(name))
			{
				continue;
			}
			result ??= (byte[])pe.Clone();
			for (int b = 0; b < blob; b++)
			{
				result[tokenField + b] = 0;
			}
			int flags = BitConverter.ToInt32(result, row + 8) & ~1;
			BitConverter.GetBytes(flags).CopyTo(result, row + 8);
		}
		return result;
	}
}
