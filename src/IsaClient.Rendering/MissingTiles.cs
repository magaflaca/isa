using System;
using Terraria;

namespace IsaClient.Rendering;

public static class MissingTiles
{
	private static readonly Tile Empty = new Tile();

	public static Tile ForReading(int x, int y)
	{
		return WorldGen.InWorld(x, y) ? (Main.tile[x, y] ?? Empty) : Empty;
	}

	public static void Fill(int left, int right, int top, int bottom)
	{
		left = Math.Max(0, left);
		top = Math.Max(0, top);
		right = Math.Min(Main.maxTilesX, right);
		bottom = Math.Min(Main.maxTilesY, bottom);
		for (int x = left; x < right; x++)
		{
			for (int y = top; y < bottom; y++)
			{
				if (Main.tile[x, y] == null)
				{
					Main.tile[x, y] = new Tile();
				}
			}
		}
	}
}
