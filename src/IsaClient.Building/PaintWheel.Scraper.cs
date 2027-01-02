using Terraria;
using Terraria.ID;

namespace IsaClient.Building;

public static partial class PaintWheel
{
	private static Item _scraped;

	public static Item ScrapedOnly => (Enabled && BrushState.HoldingPaintScraper) ? _scraped : null;

	public static bool Scrapes(Tile tile)
	{
		return ScrapedOnly == null || Has(tile, wall: false) || Has(tile, wall: true);
	}

	public static bool Scrape(Player player, int x, int y)
	{
		if (player.whoAmI != Main.myPlayer || ScrapedOnly == null)
		{
			return false;
		}
		Tile tile = Main.tile[x, y];
		bool block = Has(tile, wall: false);
		if (!block && !Has(tile, wall: true))
		{
			return true;
		}
		player.cursorItemIconEnabled = true;
		if (player.ItemTimeIsZero && player.itemAnimation > 0 && player.controlUseItem)
		{
			TakeOff(x, y, !block, queued: false);
			player.ApplyItemTime(player.HeldItem, block ? player.tileSpeed : player.wallSpeed);
		}
		return true;
	}

	public static bool ScrapeWithBrush(int x, int y)
	{
		Tile tile = Framing.GetTileSafely(x, y);
		bool block = Has(tile, wall: false) && (Placement.PaintOnlyTile == -1 || tile.type == Placement.PaintOnlyTile);
		bool wall = Has(tile, wall: true) && (Placement.PaintOnlyWall == 0 || tile.wall == Placement.PaintOnlyWall);
		if (block)
		{
			TakeOff(x, y, wall: false, queued: true);
		}
		if (wall)
		{
			TakeOff(x, y, wall: true, queued: true);
		}
		return block || wall;
	}

	private static bool Has(Tile tile, bool wall)
	{
		if (tile == null || !(wall ? (tile.wall > 0) : tile.active()))
		{
			return false;
		}
		if (_scraped.paint != 0)
		{
			return (wall ? tile.wallColor() : tile.color()) == _scraped.paint;
		}
		return HasCoating(tile, wall, _scraped.paintCoating);
	}

	private static bool HasCoating(Tile tile, bool wall, int coating)
	{
		if (coating == PaintCoatingID.Glow)
		{
			return wall ? tile.fullbrightWall() : tile.fullbrightBlock();
		}
		return wall ? tile.invisibleWall() : tile.invisibleBlock();
	}

	private static void TakeOff(int x, int y, bool wall, bool queued)
	{
		if (_scraped.paint != 0)
		{
			if (wall)
			{
				WorldGen.paintWall(x, y, 0, broadCast: false, paintEffects: !queued);
			}
			else
			{
				WorldGen.paintTile(x, y, 0, broadCast: false, paintEffects: !queued);
			}
			if (queued)
			{
				Queue(x, y, 0, wall ? 1 : 0, Main.LocalPlayer.HeldItem.type);
			}
			else if (Main.netMode != 0)
			{
				NetMessage.SendData(wall ? 64 : 63, -1, -1, null, x, y);
			}
			return;
		}
		Tile tile = Main.tile[x, y];
		byte other = (_scraped.paintCoating == PaintCoatingID.Glow) ? PaintCoatingID.Echo : PaintCoatingID.Glow;
		bool repaint = HasCoating(tile, wall, other);
		ClearCoating(tile, wall);
		if (wall)
		{
			WorldGen.SquareWallFrame(x, y, resetFrame: false);
		}
		else
		{
			WorldGen.SquareTileFrame(x, y, resetFrame: false);
		}
		byte kept = repaint ? other : PaintCoatingID.None;
		if (queued)
		{
			Queue(x, y, kept, wall ? 6 : 5, Main.LocalPlayer.HeldItem.type);
			return;
		}
		WorldGen.paintCoatEffect(x, y, _scraped.paintCoating, null);
		if (Main.netMode != 0)
		{
			SendCoating(x, y, wall, kept);
		}
	}

	private static void ClearCoating(Tile tile, bool wall)
	{
		bool glow = _scraped.paintCoating == PaintCoatingID.Glow;
		if (glow && wall)
		{
			tile.fullbrightWall(fullbrightWall: false);
		}
		else if (glow)
		{
			tile.fullbrightBlock(fullbrightBlock: false);
		}
		else if (wall)
		{
			tile.invisibleWall(invisibleWall: false);
		}
		else
		{
			tile.invisibleBlock(invisibleBlock: false);
		}
	}

	public static void SendCoating(int x, int y, bool wall, byte kept)
	{
		int packet = wall ? 64 : 63;
		NetMessage.SendData(packet, -1, -1, null, x, y, PaintCoatingID.None, 1f);
		if (kept != PaintCoatingID.None)
		{
			NetMessage.SendData(packet, -1, -1, null, x, y, kept, 1f);
		}
	}

	private static void Queue(int x, int y, byte value, int style, int tool)
	{
		if (Main.netMode == 0)
		{
			return;
		}
		lock (BrushOperations.TilesToBrush)
		{
			BrushOperations.TilesToBrush.Add(new BrushOperations.BrushData(4, x, y, value, (byte)style, hasObj: false, tool));
		}
	}
}
