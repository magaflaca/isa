using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using Terraria.DataStructures;

namespace Terraria;

public partial class MapRenderer
{
	private const int VanillaTargetsX = 5;

	private const int VanillaTargetsY = 2;

	private static int _fittedTilesX;

	private static int _fittedTilesY;

	private static bool IsVanillaGrid => numTargetsX == VanillaTargetsX && numTargetsY == VanillaTargetsY;

	private static int LastTargetWidth => IsVanillaGrid ? 400 : Math.Max(400, Math.Min(textureMaxWidth, Main.maxTilesX - (numTargetsX - 1) * textureMaxWidth));

	private static int LastTargetHeight => IsVanillaGrid ? 600 : Math.Max(600, Math.Min(textureMaxHeight, Main.maxTilesY - (numTargetsY - 1) * textureMaxHeight));

	public static void ForgetReleasedTargets()
	{
		if (mapSectionTexture != null && mapSectionTexture.IsDisposed)
		{
			mapSectionTexture = null;
		}
		if (mapTarget == null)
		{
			return;
		}
		bool any = false;
		for (int i = 0; i < mapTarget.GetLength(0); i++)
		{
			for (int j = 0; j < mapTarget.GetLength(1); j++)
			{
				RenderTarget2D target = mapTarget[i, j];
				if (target != null && (target.IsDisposed || !ReferenceEquals(target.GraphicsDevice, Main.instance.GraphicsDevice)))
				{
					try
					{
						target.Dispose();
					}
					catch (Exception)
					{
					}
					mapTarget[i, j] = null;
					initMap[i, j] = false;
					any = true;
				}
			}
		}
		if (any)
		{
			Main.refreshMap = true;
			Main.clearMap = true;
		}
	}

	private static void FitTargetsToWorld()
	{
		int tilesX = Main.maxTilesX;
		int tilesY = Main.maxTilesY;
		if (tilesX == _fittedTilesX && tilesY == _fittedTilesY)
		{
			return;
		}
		_fittedTilesX = tilesX;
		_fittedTilesY = tilesY;
		int needX = Math.Max(VanillaTargetsX, tilesX / textureMaxWidth + 1);
		int needY = Math.Max(VanillaTargetsY, tilesY / textureMaxHeight + 1);
		if (IsVanillaGrid && needX == VanillaTargetsX && needY == VanillaTargetsY)
		{
			return;
		}
		for (int i = 0; i < numTargetsX; i++)
		{
			for (int j = 0; j < numTargetsY; j++)
			{
				try
				{
					mapTarget[i, j]?.Dispose();
				}
				catch (Exception)
				{
				}
			}
		}
		numTargetsX = needX;
		numTargetsY = needY;
		mapTarget = new RenderTarget2D[needX, needY];
		initMap = new bool[needX, needY];
		mapWasContentLost = new bool[needX, needY];
		changeQueues = new List<Point16>[needX, needY];
		for (int i = 0; i < needX; i++)
		{
			for (int j = 0; j < needY; j++)
			{
				changeQueues[i, j] = new List<Point16>(ChangeRefreshThreshold);
			}
		}
		Main.refreshMap = true;
		Main.clearMap = true;
	}
}
