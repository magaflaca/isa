using System.Collections.Generic;
using IsaClient.Core;
using IsaClient.Languages;
using IsaClient.Movement;
using IsaClient.Networking;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;

namespace IsaClient.Building;

public static partial class PaintWheel
{
	private struct PaintedCell
	{
		public int X;

		public int Y;

		public bool Wall;

		public bool Coating;

		public byte Value;
	}

	[Setting("PaintPlaced")]
	public static bool PaintPlaced;

	private static readonly List<PaintedCell> _unsent = new List<PaintedCell>();

	private static int _placedPaint;

	private static bool _placedGlow;

	private static bool _placedEcho;

	private static bool PlacesPlain => _placedPaint == 0 && !_placedGlow && !_placedEcho;

	private static bool HoldingPaintable
	{
		get
		{
			Item item = Main.LocalPlayer.HeldItem;
			return PaintPlaced && item.stack > 0 && (item.createTile >= 0 || item.createWall > 0);
		}
	}

	public static bool PaintsPlaced(Player player)
	{
		return PaintPlaced && !PlacesPlain && player.whoAmI == Main.myPlayer;
	}

	private static void TakePlain()
	{
		_placedPaint = 0;
		_placedGlow = false;
		_placedEcho = false;
	}

	private static bool IsOn(int type)
	{
		return type switch
		{
			ItemID.GlowPaint => _placedGlow,
			ItemID.EchoCoating => _placedEcho,
			_ => _placedPaint == type
		};
	}

	private static void Toggle(int type)
	{
		if (type == ItemID.GlowPaint)
		{
			_placedGlow = !_placedGlow;
		}
		else if (type == ItemID.EchoCoating)
		{
			_placedEcho = !_placedEcho;
		}
		else
		{
			_placedPaint = (_placedPaint == type) ? 0 : type;
		}
	}

	private static string PlacingText(int hovered)
	{
		if (hovered == Spots.Length)
		{
			return "Auto\n" + L10n.T("Places it as it is, without paint");
		}
		int type = Spots[hovered].Type;
		return Lang.GetItemNameValue(type) + "\n" + L10n.T(IsOn(type) ? "Click to take it out" : "Click to place with it") + "\n" + L10n.T("One paint and both coatings can go together");
	}

	public static bool PaintAsPlaced(Player player, int x, int y, bool wall)
	{
		if (!PaintsPlaced(player))
		{
			return false;
		}
		foreach (PaintedCell cell in Paint(x, y, wall, effects: true))
		{
			if (Main.netMode == 1)
			{
				_unsent.Add(cell);
			}
		}
		return true;
	}

	public static void PaintAsBrushed(int left, int top, int width, int height, int type, bool wall)
	{
		if (!PaintsPlaced(Main.LocalPlayer))
		{
			return;
		}
		for (int x = left; x < left + width; x++)
		{
			for (int y = top; y < top + height; y++)
			{
				Tile tile = Framing.GetTileSafely(x, y);
				if (!(wall ? (tile.wall == type) : (tile.active() && tile.type == type)))
				{
					continue;
				}
				foreach (PaintedCell cell in Paint(x, y, wall, effects: false))
				{
					Queue(x, y, cell.Value, (cell.Coating ? 2 : 0) + (wall ? 1 : 0), ItemID.Paintbrush);
				}
			}
		}
	}

	private static List<PaintedCell> Paint(int x, int y, bool wall, bool effects)
	{
		List<PaintedCell> changed = new List<PaintedCell>();
		if (_placedPaint != 0)
		{
			byte paint = ContentSamples.ItemsByType[_placedPaint].paint;
			if (wall ? WorldGen.paintWall(x, y, paint, broadCast: false, effects) : WorldGen.paintTile(x, y, paint, broadCast: false, effects))
			{
				changed.Add(new PaintedCell { X = x, Y = y, Wall = wall, Value = paint });
			}
		}
		for (byte coating = PaintCoatingID.Glow; coating <= PaintCoatingID.Echo; coating++)
		{
			if (!((coating == PaintCoatingID.Glow) ? _placedGlow : _placedEcho))
			{
				continue;
			}
			if (wall ? WorldGen.paintCoatWall(x, y, coating, broadcast: false, effects) : WorldGen.paintCoatTile(x, y, coating, broadcast: false, effects))
			{
				changed.Add(new PaintedCell { X = x, Y = y, Wall = wall, Coating = true, Value = coating });
			}
		}
		return changed;
	}

	public static void SendPlacedPaint()
	{
		if (_unsent.Count == 0)
		{
			return;
		}
		Player player = Main.LocalPlayer;
		bool pretend = !player.autoPaint;
		if (pretend)
		{
			TeleportTools.FakeNetMessage13(player.position, PlayerItemSlotID.InventoryMouseItem);
			RawPackets.SendModifiedData(5, -1, -1, null, player.whoAmI, PlayerItemSlotID.InventoryMouseItem, 0f, ItemID.Paintbrush);
		}
		foreach (PaintedCell cell in _unsent)
		{
			NetMessage.SendData(cell.Wall ? 64 : 63, -1, -1, null, cell.X, cell.Y, cell.Value, cell.Coating ? 1f : 0f);
		}
		_unsent.Clear();
		if (pretend)
		{
			NetMessage.SendData(13, -1, -1, null, player.whoAmI);
			NetMessage.SendData(5, -1, -1, null, player.whoAmI, PlayerItemSlotID.InventoryMouseItem, player.inventory[PlayerItemSlotID.InventoryMouseItem].prefix);
		}
	}

	public static void DrawPicks(SpriteBatch sb, float scale)
	{
		if (Main.LocalPlayer.cursorItemIconID != 0)
		{
			return;
		}
		List<int> picks = new List<int>();
		if (ScrapedOnly != null)
		{
			picks.Add(ScrapedOnly.type);
		}
		else if (HoldingPaintable)
		{
			if (_placedPaint != 0)
			{
				picks.Add(_placedPaint);
			}
			if (_placedGlow)
			{
				picks.Add(ItemID.GlowPaint);
			}
			if (_placedEcho)
			{
				picks.Add(ItemID.EchoCoating);
			}
		}
		for (int i = 0; i < picks.Count; i++)
		{
			Main.instance.LoadItem(picks[i]);
			sb.Draw(TextureAssets.Item[picks[i]].Value, new Vector2(Main.mouseX + 32 + i * 16, Main.mouseY + 32), null, Color.White, 0f, Vector2.Zero, scale * 0.8f, SpriteEffects.None, 0f);
		}
	}
}
