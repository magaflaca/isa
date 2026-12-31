using System;
using System.Collections.Generic;
using System.Linq;
using IsaClient.Building;
using IsaClient.Core;
using IsaClient.Languages;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;

namespace IsaClient.Hub;

internal static class HubIceRod
{
	private static HubTheme Theme => HubTheme.Current;

	private static readonly Color Ice = new Color(120, 205, 255);

	private static readonly string[] Filters = { "All", "Blocks", "Furniture", "No item", "Favorites" };

	private const int Cell = 46;

	private static int GridRows => HubInput.Clipping ? Math.Max(3, Math.Min(10, (HubInput.Clip.Height - 232) / (Cell + 4))) : 4;

	private static int _filter;

	private static string _query = "";

	private static string _shownFor;

	private static List<CrazyIceRod.TileKind> _shown = new List<CrazyIceRod.TileKind>();

	private sealed class GridScroll
	{
		public float At;

		public string Drag;

		public float DragFrom;

		public bool Show = true;
	}

	private static readonly GridScroll _tiles = new GridScroll();

	private static readonly GridScroll _variants = new GridScroll();

	private static string _picked;

	private static float _pickedAt;

	public static int Draw(SpriteBatch sb, int x, int y, int width)
	{
		int start = y;
		y = Hero(sb, x, y, width) + 12;
		y = FilterRow(sb, x, y, width) + 8;
		y = Picker(sb, x, y, width) + 12;
		y = Toggle(sb, "icerod:replace", x, y, width, "Replace blocks", "Swaps the block you point at. Off, it only fills empty spots. Chests, furniture and what they stand on are left alone.", CrazyIceRod.Replace, v => CrazyIceRod.Replace = v) + 6;
		y = Toggle(sb, "icerod:fast", x, y, width, "Fast", "About 20 tiles per second. Off, it goes at the speed of the Ice Rod.", CrazyIceRod.Fast, v => CrazyIceRod.Fast = v) + 6;
		y = Toggle(sb, "icerod:preview", x, y, width, "Preview", "Shows the tile where you point, in red where it can't go.", CrazyIceRod.Preview, v => CrazyIceRod.Preview = v) + 10;
		HubKit.Text(sb, "Trees, grass and moss bring their own ground.", x + 4, y, Theme.Muted, 0.66f);
		HubKit.Text(sb, "Command: .icerod <name, tile id or id:style>", x + 4, y + 18, Theme.Muted, 0.66f);
		return y + 38 - start;
	}

	private static int Hero(SpriteBatch sb, int x, int y, int width)
	{
		CrazyIceRod.TileKind kind = CrazyIceRod.Current;
		bool on = CrazyIceRod.Enabled;
		float now = (float)Main.GlobalTimeWrappedHourly;
		if (_picked != kind.Id)
		{
			_variants.Show = true;
			_tiles.Show = true;
			_picked = kind.Id;
			_pickedAt = now;
		}
		Rectangle r = new Rectangle(x, y, width, 92);
		HubKit.Box(sb, r, Color.Lerp(Theme.Card, Ice, on ? 0.16f : 0.04f) * HubPrefs.Opacity);
		Rectangle stage = new Rectangle(r.X + 8, r.Y + 8, 132, 76);
		HubKit.Box(sb, stage, Color.Lerp(Theme.Slot, Ice, on ? 0.12f : 0f));
		Stage(sb, stage, kind, on, now);
		int tx = stage.Right + 16;
		int room = r.Right - 14 - tx;
		HubKit.RawText(sb, kind.Name, tx, r.Y + 8, Color.White, 0.94f, room - 74);
		string about = "#" + kind.Id + "  ·  " + kind.Internal;
		HubKit.RawText(sb, about, tx, r.Y + 38, Theme.Muted, 0.66f, room - 230);
		int cx = tx + (int)Math.Min(HubKit.RawMeasure(about, 0.66f), room - 230) + 12;
		cx = HubKit.Chip(sb, L10n.T(kind.Block ? "Block" : (kind.Object ? "Furniture" : "Other")), cx, r.Y + 36, Color.Lerp(Theme.Slot, Theme.Accent, 0.4f), Color.White, 0.64f).Right + 6;
		if (kind.Width * kind.Height > 1)
		{
			cx = HubKit.Chip(sb, kind.Width + " x " + kind.Height, cx, r.Y + 36, Theme.Slot, Color.White, 0.64f).Right + 6;
		}
		if (kind.Item == 0)
		{
			HubKit.Chip(sb, L10n.T("No item"), cx, r.Y + 36, new Color(120, 84, 160), Color.White, 0.64f);
		}
		Rectangle sw = new Rectangle(r.Right - 66, r.Y + 14, 52, 26);
		bool hover = HubInput.In(sw);
		HubKit.Switch(sb, "icerod:on", sw, on, hover);
		if (hover && HubInput.Hover("icerod:on", on ? "Turn off: a normal Ice Rod again" : "Turn on"))
		{
			CrazyIceRod.SetEnabled(!on);
		}
		(string text, Color color) = Status(on);
		HubKit.Fill(sb, new Rectangle(tx + 1, r.Y + 67, 8, 8), color);
		HubKit.Text(sb, text, tx + 17, r.Y + 62, on ? Color.White : Theme.Muted, 0.7f, room - 17);
		return r.Bottom;
	}

	private static (string, Color) Status(bool on)
	{
		if (!on)
		{
			return ("Off: your Ice Rod is a normal one", Theme.Off);
		}
		if (Main.gameMenu)
		{
			return ("Ready for when you enter a world", Theme.On);
		}
		Player player = Main.LocalPlayer;
		if (CrazyIceRod.Holding(player))
		{
			return ("Ready: hold left click to place", Theme.On);
		}
		bool have = player.inventory.Any(i => i.type == ItemID.IceRod);
		return have ? ("Hold your Ice Rod to use it", new Color(255, 200, 90)) : ("You need an Ice Rod in your inventory", Theme.Danger);
	}

	private static void Stage(SpriteBatch sb, Rectangle r, CrazyIceRod.TileKind kind, bool on, float now)
	{
		float shown = MathHelper.Clamp((now - _pickedAt) * 3.5f, 0f, 1f);
		float ease = 1f - (float)Math.Pow(1f - shown, 3.0);
		float fit = Math.Min(3f, Math.Min(52f / (kind.Width * 16), 60f / (kind.Height * 16)));
		Vector2 size = new Vector2(kind.Width, kind.Height) * 16f * fit;
		Vector2 middle = new Vector2(r.Right - 36, r.Center.Y);
		float light = on ? 1f : 0.55f;
		CrazyIceRod.DrawTile(sb, kind, middle - size * ease / 2f, fit * ease, Color.White * light);
		Main.instance.LoadItem(ItemID.IceRod);
		Texture2D rod = TextureAssets.Item[ItemID.IceRod].Value;
		float swing = on ? ((float)Math.Sin(now * 2.4f) * 0.12f) : 0f;
		sb.Draw(rod, new Vector2(r.X + 12, r.Bottom - 14), null, Color.White * light, swing, new Vector2(0f, rod.Height), 1.35f, SpriteEffects.None, 0f);
		if (!on)
		{
			return;
		}
		Vector2 tip = new Vector2(r.X + 12, r.Bottom - 14) + (new Vector2(rod.Width, -rod.Height) * 1.2f).RotatedBy(swing);
		for (int i = 0; i < 7; i++)
		{
			float t = (now * 0.7f + i / 7f) % 1f;
			Vector2 at = Vector2.Lerp(tip, middle, t) + new Vector2(0f, (float)Math.Sin(t * MathHelper.Pi) * (i % 2 == 0 ? -12f : 9f));
			int side = (t < 0.5f) ? 3 : 2;
			HubKit.Fill(sb, new Rectangle((int)at.X, (int)at.Y, side, side), Color.Lerp(Color.White, Ice, t) * (float)Math.Sin(t * MathHelper.Pi));
		}
	}

	private static int FilterRow(SpriteBatch sb, int x, int y, int width)
	{
		int w = (width - (Filters.Length - 1) * 6) / Filters.Length;
		for (int i = 0; i < Filters.Length; i++)
		{
			if (HubKit.Button(sb, "icerod:f" + i, new Rectangle(x + i * (w + 6), y, w, 30), Filters[i], (_filter == i) ? Color.Lerp(Theme.Slot, Theme.Accent, 0.55f) : Theme.Slot, (i == 3) ? "Tiles that no item places" : ((i == 4) ? "Right click a tile to add or remove it" : null)))
			{
				_filter = i;
			}
		}
		return y + 30;
	}

	private static int Picker(SpriteBatch sb, int x, int y, int width)
	{
		_query = HubKit.Field(sb, "icerod:q", new Rectangle(x, y, width, 34), _query, "Find a tile: name or id (gold, cloud, lihzahrd door, 226...)", 40, HubIcon.Item(ItemID.IceRod));
		y += 42;
		HashSet<int> favorites = CrazyIceRod.Favorites();
		string key = _filter + "|" + _query + ((_filter == 4) ? ("|" + CrazyIceRod.FavoriteTiles) : "");
		if (_shownFor != key)
		{
			_shownFor = key;
			_shown = CrazyIceRod.Find(_query).Where(k => _filter switch
			{
				1 => k.Block,
				2 => k.Object,
				3 => k.Item == 0,
				4 => favorites.Contains(k.Type),
				_ => true
			}).ToList();
			_tiles.At = 0f;
		}
		int stylesWidth = Math.Max(6 + 3 * (Cell + 4) + 16, width * 2 / 5);
		int tilesWidth = width - stylesWidth - 10;
		int sx = x + tilesWidth + 10;
		string count = L10n.F("{0} tiles", _shown.Count);
		HubKit.Text(sb, "Tiles", x + 4, y, Theme.Muted, 0.72f);
		HubKit.RawText(sb, count, x + tilesWidth - HubKit.RawMeasure(count, 0.62f) - 4, y + 2, Theme.Muted * 0.8f, 0.62f);
		List<CrazyIceRod.TileKind> styles = CrazyIceRod.AllStyles(CrazyIceRod.Tile);
		string of = L10n.F("Styles of {0}", CrazyIceRod.Kinds[CrazyIceRod.Tile].Name);
		HubKit.RawText(sb, of, sx + 4, y, Theme.Muted, 0.72f, stylesWidth - 50);
		if (styles.Count > 1)
		{
			string many = styles.Count.ToString();
			HubKit.RawText(sb, many, x + width - HubKit.RawMeasure(many, 0.62f) - 4, y + 2, Theme.Muted * 0.8f, 0.62f);
		}
		y += 20;
		Rectangle left = new Rectangle(x, y, tilesWidth, GridRows * (Cell + 4) + 8);
		Rectangle right = new Rectangle(sx, y, stylesWidth, left.Height);
		if (_shown.Count == 0)
		{
			HubKit.Box(sb, left, Theme.Card * HubPrefs.Opacity);
			HubKit.TextCentered(sb, (_filter == 4 && _query.Length == 0) ? "Right click a tile to keep it here." : "No tile has that name.", left, Theme.Muted, 0.74f);
		}
		else
		{
			Grid(sb, "icerod:tiles", _shown, left, _tiles, favorites);
		}
		if (styles.Count > 1)
		{
			Grid(sb, "icerod:styles", styles, right, _variants, null);
		}
		else
		{
			HubKit.Box(sb, right, Theme.Card * HubPrefs.Opacity);
			HubKit.TextCentered(sb, "It only has one style.", right, Theme.Muted, 0.74f);
		}
		return left.Bottom;
	}

	private static void Grid(SpriteBatch sb, string id, List<CrazyIceRod.TileKind> kinds, Rectangle box, GridScroll scroll, HashSet<int> favorites)
	{
		int columns = Math.Max(1, (box.Width - 16) / (Cell + 4));
		int rows = (kinds.Count + columns - 1) / columns;
		HubKit.Box(sb, box, Theme.Card * HubPrefs.Opacity);
		float content = rows * (Cell + 4) + 8;
		if (scroll.Show)
		{
			scroll.Show = false;
			int at = kinds.FindIndex(k => IsPicked(k, favorites));
			float top = Math.Max(0, at) / columns * (Cell + 4);
			if (at >= 0 && (top < scroll.At || top + Cell + 8 > scroll.At + box.Height))
			{
				scroll.At = top - box.Height / 2 + Cell / 2;
			}
		}
		Rectangle view = new Rectangle(box.X + 4, box.Y + 4, box.Width - 20, box.Height - 8);
		if (content > box.Height)
		{
			if (HubInput.In(box))
			{
				HubInput.InnerScroll = box;
			}
			if (HubInput.Wheel != 0 && HubInput.In(box))
			{
				scroll.At -= HubInput.Wheel / 2f;
				HubInput.Wheel = 0;
			}
			scroll.At = MathHelper.Clamp(scroll.At, 0f, content - box.Height);
			scroll.At = HubKit.Scrollbar(sb, id + ":bar", new Rectangle(box.Right - 12, box.Y + 4, 8, box.Height - 8), scroll.At, content, box.Height, ref scroll.Drag, ref scroll.DragFrom);
		}
		else
		{
			scroll.At = 0f;
		}
		bool outer = HubInput.Clipping;
		Rectangle outerClip = HubInput.Clip;
		HubInput.BeginClip(sb, outer ? Rectangle.Intersect(view, outerClip) : view);
		int left = view.X + (view.Width - (columns * (Cell + 4) - 4)) / 2;
		for (int i = Math.Max(0, (int)(scroll.At / (Cell + 4))) * columns; i < kinds.Count; i++)
		{
			Rectangle r = new Rectangle(left + (i % columns) * (Cell + 4), view.Y + i / columns * (Cell + 4) - (int)scroll.At, Cell, Cell);
			if (r.Y > view.Bottom)
			{
				break;
			}
			Slot(sb, id, r, kinds[i], favorites);
		}
		HubInput.EndClip(sb);
		if (outer)
		{
			HubInput.BeginClip(sb, outerClip);
		}
	}

	private static bool IsPicked(CrazyIceRod.TileKind kind, HashSet<int> favorites)
	{
		return CrazyIceRod.Tile == kind.Type && (CrazyIceRod.Style == kind.Style || (favorites != null && kind.Style == 0));
	}

	private static void Slot(SpriteBatch sb, string grid, Rectangle r, CrazyIceRod.TileKind kind, HashSet<int> favorites)
	{
		string id = grid + kind.Id;
		bool picked = IsPicked(kind, favorites);
		bool refused = CrazyIceRod.ServerRefuses(kind);
		bool hover = HubInput.In(r);
		if (hover)
		{
			if (HubInput.Hover(id, kind.Name + "  #" + kind.Id + (refused ? ("\n" + L10n.T("This server doesn't let you place it")) : "")))
			{
				CrazyIceRod.Pick(kind);
				if (!CrazyIceRod.Enabled)
				{
					CrazyIceRod.SetEnabled(true);
				}
			}
			else if (HubInput.RightClicked && favorites != null)
			{
				HubInput.RightClicked = false;
				CrazyIceRod.ToggleFavorite(kind.Type);
			}
		}
		float glow = HubInput.Anim(id, hover || picked);
		HubKit.Box(sb, r, picked ? Color.Lerp(Theme.Slot, Ice, 0.5f) : Color.Lerp(Theme.Slot, Theme.CardHover, glow));
		float fit = Math.Min(kind.Object ? 2f : 1.75f, 32f / (Math.Max(kind.Width, kind.Height) * 16)) * (1f + 0.1f * glow);
		CrazyIceRod.DrawTile(sb, kind, r.Center.ToVector2() - new Vector2(kind.Width, kind.Height) * 8f * fit, fit, refused ? new Color(150, 70, 80) : Color.White);
		if (favorites != null && favorites.Contains(kind.Type))
		{
			HubIcon.Texture("Images/UI/ButtonFavoriteActive").Draw(sb, new Rectangle(r.Right - 16, r.Y + 2, 14, 14), Color.White);
		}
	}

	private static int Toggle(SpriteBatch sb, string id, int x, int y, int width, string title, string text, bool value, Action<bool> set)
	{
		string[] lines = HubKit.Wrap(text, width - 110, 0.66f, 4);
		int h = Math.Max(52, 34 + lines.Length * 17);
		Rectangle r = new Rectangle(x, y, width, h);
		bool hover = HubInput.In(r);
		HubKit.Box(sb, r, (hover ? Theme.CardHover : Theme.Card) * HubPrefs.Opacity);
		HubKit.Text(sb, title, r.X + 14, r.Y + 8, Color.White, 0.8f, width - 110);
		HubKit.RawText(sb, string.Join("\n", lines), r.X + 14, r.Y + 28, Theme.Muted, 0.66f);
		HubKit.Switch(sb, id, new Rectangle(r.Right - 66, r.Y + (h - 26) / 2, 52, 26), value, hover);
		if (hover && HubInput.Hover(id))
		{
			set(!value);
			ClientSettings.Save();
		}
		return r.Bottom;
	}
}
