using System;
using IsaClient.Core;
using IsaClient.Languages;
using IsaClient.WorldTools;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.ID;

namespace IsaClient.Building;

/// <summary>
/// Right click with a paintbrush or a roller: a wheel with every paint and coating, like the Grand Design's. The picked
/// one is used without having it or spending it; the middle goes back to the paint of the inventory. The game asks for
/// its paint in one place (Player.FindPaintOrCoating), so the paint brush of the client, the smart cursor and the icon
/// beside the tool follow the wheel too. With a paint scraper the wheel picks the only paint or coating it takes off,
/// and with a block or a wall what it is painted with as it is placed (PaintPlaced).
/// </summary>
public static partial class PaintWheel
{
	private struct Spot
	{
		public int Type;

		public Vector2 At;
	}

	private const float InnerRadius = 90f;

	private const float OuterRadius = 150f;

	private const float WheelRadius = 176f;

	private const float SpotSize = 42f;

	private static readonly Spot[] Spots = MakeSpots();

	/// <summary>How grown each spot is under the mouse (the last one is the middle).</summary>
	private static readonly float[] _grow = new float[Spots.Length + 1];

	[Setting("PaintWheel")]
	public static bool Enabled = true;

	private static Item _picked;

	private static Vector2 _center;

	private static float _shown;

	private static int _hovered = -1;

	private static bool _swallowClick;

	private static bool _askingInventory;

	public static bool Open { get; private set; }

	/// <summary>The twelve paints inside; around them their deep versions, the shades, the special paints and the coatings.</summary>
	private static Spot[] MakeSpots()
	{
		int[] others = { ItemID.BlackPaint, ItemID.WhitePaint, ItemID.GrayPaint, ItemID.BrownPaint, ItemID.ShadowPaint, ItemID.NegativePaint, ItemID.GlowPaint, ItemID.EchoCoating };
		int outer = 12 + others.Length;
		Spot[] spots = new Spot[12 + outer];
		for (int i = 0; i < spots.Length; i++)
		{
			int o = i - 12;
			spots[i] = new Spot
			{
				Type = (i < 12) ? (ItemID.RedPaint + i) : ((o < 12) ? (ItemID.DeepRedPaint + o) : others[o - 12]),
				At = (((i < 12) ? (i / 12f) : ((float)o / outer)) * MathHelper.TwoPi - MathHelper.PiOver2).ToRotationVector2() * ((i < 12) ? InnerRadius : OuterRadius)
			};
		}
		return spots;
	}

	/// <summary>The paint picked for this player, or null: the inventory's.</summary>
	public static Item PaintFor(Player player)
	{
		if (_askingInventory || _picked == null || !Enabled || player.whoAmI != Main.myPlayer)
		{
			return null;
		}
		// Painting takes one from the stack: it is always full.
		_picked.stack = _picked.maxStack;
		return _picked;
	}

	public static bool IsPicked(Item item)
	{
		return item != null && ReferenceEquals(item, _picked);
	}

	public static void Reset()
	{
		Close();
		_picked = null;
		_scraped = null;
		TakePlain();
		_unsent.Clear();
	}

	private static void Close()
	{
		Open = false;
		_shown = 0f;
		_hovered = -1;
		Array.Clear(_grow, 0, _grow.Length);
	}

	private static Item InventoryPaint()
	{
		_askingInventory = true;
		try
		{
			return Main.LocalPlayer.FindPaintOrCoating();
		}
		finally
		{
			_askingInventory = false;
		}
	}

	private static bool CanBeOpen(Player player)
	{
		if (player.dead || player.talkNPC != -1 || Main.mouseItem.type > 0 || PlayerInput.UsingGamepad)
		{
			return false;
		}
		if (Main.gameMenu || !Main.hasFocus || Main.mapFullscreen || Main.playerInventory || Main.ingameOptionsWindow || Main.InGameUI.IsVisible || Main.drawingPlayerChat)
		{
			return false;
		}
		return ((Enabled && BrushState.HoldingAnyPaintTool) || HoldingPaintable) && !Selection.SelectionMode && !Selection.PasteMode && !Selection.CopyMode;
	}

	private static bool PointsAtSmartTile()
	{
		return Main.SmartInteractShowingGenuine && Main.SmartInteractNPC == -1 && Main.SmartInteractProj == -1 && Main.SmartInteractTileCoordsSelected.Contains(Main.MouseWorld.ToTileCoordinates());
	}

	public static bool ClaimsRightClick(Player player)
	{
		return player.whoAmI == Main.myPlayer && CanBeOpen(player) && !PointsAtSmartTile();
	}

	private static bool ActivatesInstead()
	{
		return Wireless.RightClick && Wireless.CanActivate(Framing.GetTileSafely(Player.tileTargetX, Player.tileTargetY));
	}

	/// <summary>The right click is for something else: a chest, an NPC, the panel, or the client's own paint brush.</summary>
	private static bool RightClickTaken(Player player)
	{
		if (player.mouseInterface || player.lastMouseInterface || player.noThrow != 0 || Main.HoveringOverAnNPC || PointsAtSmartTile() || ActivatesInstead())
		{
			return true;
		}
		return BrushState.IsInAnyBrush && PlayerInput.Triggers.Current.KeyStatusHandler(BrushState.UseBrushKeyName);
	}

	/// <summary>Drawn with the wire wheel of the game, in interface coordinates.</summary>
	public static void Draw(SpriteBatch sb)
	{
		Player player = Main.LocalPlayer;
		if (_swallowClick)
		{
			// The click that picked a paint doesn't also paint.
			_swallowClick = Main.mouseLeft;
			player.mouseInterface = true;
		}
		if (!CanBeOpen(player))
		{
			Close();
			return;
		}
		if (Main.mouseRight && Main.mouseRightRelease)
		{
			if (Open)
			{
				Close();
				SoundEngine.PlaySound(11);
				player.mouseInterface = true;
				Main.mouseRightRelease = false;
				return;
			}
			if (!RightClickTaken(player))
			{
				Open = true;
				_center = Main.MouseScreen;
				Main.mouseRightRelease = false;
				SoundEngine.PlaySound(10);
			}
		}
		if (!Open)
		{
			return;
		}
		player.mouseInterface = true;
		player.cursorItemIconEnabled = false;
		player.cursorItemIconID = 0;
		_shown = Math.Min(1f, _shown + 0.09f);
		float ease = 1f - (float)Math.Pow(1f - _shown, 3.0);
		float fit = Math.Min(1f, Math.Min(Main.screenWidth, Main.screenHeight) / (WheelRadius * 2f));
		Vector2 edge = new Vector2(WheelRadius * fit);
		Vector2 center = Vector2.Clamp(_center, edge, new Vector2(Main.screenWidth, Main.screenHeight) - edge);
		int hovered = FindHovered(center, fit * ease);
		if (hovered != _hovered && hovered >= 0)
		{
			SoundEngine.PlaySound(12);
		}
		_hovered = hovered;
		bool scraping = BrushState.HoldingPaintScraper;
		bool placing = HoldingPaintable;
		Item current = scraping ? _scraped : _picked;
		for (int i = 0; i < Spots.Length; i++)
		{
			DrawSpot(sb, i, center + Spots[i].At * (fit * ease), fit, ContentSamples.ItemsByType[Spots[i].Type], placing ? IsOn(Spots[i].Type) : (current?.type == Spots[i].Type), ease);
		}
		DrawSpot(sb, Spots.Length, center, fit, null, placing ? PlacesPlain : (current == null), ease);
		if (placing && hovered >= 0)
		{
			Main.instance.MouseText(PlacingText(hovered));
		}
		else if (scraping && hovered >= 0)
		{
			Main.instance.MouseText((hovered == Spots.Length) ? ("Auto\n" + L10n.T("Scrapes off every paint and coating")) : (Lang.GetItemNameValue(Spots[hovered].Type) + "\n" + L10n.T("Scrapes off only this one")));
		}
		else if (hovered == Spots.Length)
		{
			Item own = InventoryPaint();
			Main.instance.MouseText("Auto\n" + ((own != null) ? L10n.F("Your own paint: {0} ({1})", own.Name, own.stack) : L10n.T("Your own paint: none in your inventory")));
		}
		else if (hovered >= 0)
		{
			Main.instance.MouseText(Lang.GetItemNameValue(Spots[hovered].Type) + "\n" + L10n.T("Free: it doesn't use up your paint"));
		}
		if (!Main.mouseLeft || !Main.mouseLeftRelease)
		{
			return;
		}
		Main.mouseLeftRelease = false;
		_swallowClick = true;
		if (placing && hovered >= 0 && hovered < Spots.Length)
		{
			Toggle(Spots[hovered].Type);
			SoundEngine.PlaySound(7);
			return;
		}
		if (placing && hovered == Spots.Length)
		{
			TakePlain();
			SoundEngine.PlaySound(7);
			Close();
			return;
		}
		if (hovered >= 0)
		{
			Item chosen = (hovered == Spots.Length) ? null : ContentSamples.ItemsByType[Spots[hovered].Type].Clone();
			if (scraping)
			{
				_scraped = chosen;
			}
			else
			{
				_picked = chosen;
			}
			SoundEngine.PlaySound(7);
		}
		else
		{
			SoundEngine.PlaySound(11);
		}
		Close();
	}

	private static int FindHovered(Vector2 center, float scale)
	{
		Vector2 mouse = Main.MouseScreen;
		if (Vector2.Distance(mouse, center) < 22f * scale)
		{
			return Spots.Length;
		}
		for (int i = 0; i < Spots.Length; i++)
		{
			if (Vector2.Distance(mouse, center + Spots[i].At * scale) < 22f * scale)
			{
				return i;
			}
		}
		return -1;
	}

	private static void DrawSpot(SpriteBatch sb, int index, Vector2 at, float fit, Item item, bool picked, float ease)
	{
		bool hover = _hovered == index;
		_grow[index] += ((hover ? 1f : 0f) - _grow[index]) * 0.3f;
		float size = SpotSize * fit * (1f + 0.16f * _grow[index]);
		Texture2D slot = TextureAssets.WireUi[(hover || picked) ? 9 : 8].Value;
		sb.Draw(slot, at, null, (picked ? Color.Gold : Color.White) * ease, 0f, slot.Size() / 2f, size / slot.Width, SpriteEffects.None, 0f);
		if (item == null)
		{
			Utils.DrawBorderString(sb, "Auto", at + new Vector2(0f, 2f), Color.White * ease, 0.7f * fit, 0.5f, 0.5f);
			return;
		}
		Main.instance.LoadItem(item.type);
		Texture2D icon = TextureAssets.Item[item.type].Value;
		sb.Draw(icon, at, null, Color.White * ease, 0f, icon.Size() / 2f, size * 0.63f / Math.Max(icon.Width, icon.Height), SpriteEffects.None, 0f);
	}

	/// <summary>.paintwheel</summary>
	internal static void Command(CommandContext command)
	{
		Enabled = !Enabled;
		ClientSettings.Save();
		ClientChat.Info(Enabled ? "Paint wheel on: right click with a paintbrush, roller or scraper to pick any paint." : "Paint wheel off.");
	}
}
