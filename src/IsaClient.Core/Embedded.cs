using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace IsaClient.Core;

public static class Embedded
{
	private static readonly Assembly Exe = typeof(Embedded).Assembly;

	private static string[] _names;

	public static string[] Names
	{
		get
		{
			if (_names == null)
			{
				string[] raw = Exe.GetManifestResourceNames();
				List<string> names = new List<string>(raw.Length);
				foreach (string name in raw)
				{
					names.Add(IsPacked(name) ? name.Substring(0, name.Length - 3) : name);
				}
				_names = names.ToArray();
			}
			return _names;
		}
	}

	private static bool IsPacked(string name)
	{
		return name.EndsWith(".gz", StringComparison.Ordinal) && !name.StartsWith("IsaClient.Native.", StringComparison.Ordinal) && !name.StartsWith("IsaClient.Gba.", StringComparison.Ordinal);
	}

	public static Stream Open(string name)
	{
		Stream plain = Exe.GetManifestResourceStream(name);
		if (plain != null)
		{
			return plain;
		}
		Stream packed = Exe.GetManifestResourceStream(name + ".gz");
		if (packed == null)
		{
			return null;
		}
		using (packed)
		{
			return new MemoryStream(Inflate.Gunzip(packed), writable: false);
		}
	}

	public static byte[] Bytes(string name)
	{
		using Stream stream = Open(name);
		if (stream == null)
		{
			return null;
		}
		if (stream is MemoryStream memory)
		{
			return memory.ToArray();
		}
		using MemoryStream copy = new MemoryStream();
		stream.CopyTo(copy);
		return copy.ToArray();
	}
}
