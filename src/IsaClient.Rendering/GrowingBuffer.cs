using System;
using System.Runtime;

namespace IsaClient.Rendering;

public static class GrowingBuffer
{
	public static void Fit<T>(ref T[] buffer, int length)
	{
		if (buffer.Length >= length)
		{
			return;
		}
		bool grown = buffer.Length > 1;
		buffer = new T[1];
		if (grown)
		{
			try
			{
				buffer = new T[length + length / 4];
				return;
			}
			catch (OutOfMemoryException)
			{
				GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
				GC.Collect();
			}
		}
		buffer = new T[length];
	}
}
