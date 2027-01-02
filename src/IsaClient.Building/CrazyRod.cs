using IsaClient.Community;
using IsaClient.Core;
using IsaClient.Items;
using IsaClient.Languages;
using IsaClient.Networking;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.ID;

namespace IsaClient.Building;

public static class CrazyRod
{
	public static readonly Color Tint = new Color(255, 0, 122);

	public static readonly Color Violet = new Color(190, 120, 255);

	private static readonly Color Keys = new Color(255, 120, 215);

	public static bool Is(Item item)
	{
		return item != null && item.type == ItemID.CrazyRod;
	}

	public static bool Works(Player player)
	{
		return Is(player.HeldItem) && player.whoAmI == Main.myPlayer && !Main.gameMenu && !ServerModes.CheatsBlocked;
	}

	public static void SetDefaults(Item item)
	{
		item.useStyle = 1;
		item.useAnimation = 9;
		item.useTime = 3;
		item.autoReuse = true;
		item.noMelee = true;
		item.UseSound = SoundID.Item28;
		item.rare = 11;
		item.value = Item.sellPrice(6, 6, 6, 6);
		item.color = Tint;
	}

	public static bool ClaimsRightClick(Player player)
	{
		return Works(player) && PointsAtTile();
	}

	private static bool PointsAtTile()
	{
		return WorldGen.InWorld(Player.tileTargetX, Player.tileTargetY, 1) && Framing.GetTileSafely(Player.tileTargetX, Player.tileTargetY).active();
	}

	public static void Update(Player player)
	{
		if (!Main.mouseRight || !Main.mouseRightRelease || !ClaimsRightClick(player) || player.dead || player.mouseInterface || player.lastMouseInterface || Main.HoveringOverAnNPC || Main.mapFullscreen || Main.drawingPlayerChat || PaintWheel.Open)
		{
			return;
		}
		Main.mouseRightRelease = false;
		Copy(player, Player.tileTargetX, Player.tileTargetY);
	}

	public static void Copy(Player player, int x, int y)
	{
		CrazyIceRod.TileKind kind = CrazyIceRod.KindAt(x, y);
		CrazyIceRod.Pick(kind);
		SoundEngine.PlaySound(SoundID.Item25);
		CombatText.NewText(new Rectangle(x * 16, y * 16, 16, 16), Violet, kind.Name);
		Vector2 from = new Vector2(x * 16 + 8, y * 16 + 8);
		for (int i = 0; i < 16; i++)
		{
			Vector2 at = from + Main.rand.NextVector2Circular(10f, 10f);
			Dust dust = Dust.NewDustPerfect(at, DustID.PurpleTorch, (player.Center - at) * 0.06f, 0, default(Color), 1.5f);
			dust.noGravity = true;
		}
	}

	public static void Sparkle(int x, int y)
	{
		for (int i = 0; i < 3; i++)
		{
			Dust dust = Dust.NewDustDirect(new Vector2(x * 16, y * 16), 16, 16, DustID.PurpleTorch, 0f, 0f, 0, default(Color), 1.2f);
			dust.noGravity = true;
			dust.velocity *= 0.7f;
		}
	}

	public static void AddTooltip(string[] lines, ref int count)
	{
		CrazyIceRod.TileKind kind = CrazyIceRod.Current;
		string icon = (kind.Item > 0) ? ("[i:" + kind.Item + "] ") : "";
		string[] added =
		{
			ChatColor.Colorize(L10n.T("Right click"), Keys) + " " + L10n.T("a tile to copy it"),
			ChatColor.Colorize(L10n.T("Left click"), Keys) + " " + L10n.T("to place it, hold to keep placing"),
			L10n.T("Free: no mana, no materials"),
			L10n.T("Now places:") + " " + icon + ChatColor.Colorize(kind.Name + " #" + kind.Id, Violet),
			L10n.T("'The whole world is in your inventory'"),
			ChatColor.Colorize(L10n.T("Turns into a normal Ice Rod when dropped in multiplayer"), new Color(150, 160, 185)),
			ChatColor.Colorize(L10n.T("IsaClient Item"), Color.Lerp(TagArt.ColorOf(TagArt.Purple), Color.White, 0.25f))
		};
		foreach (string line in added)
		{
			if (count < lines.Length - 1)
			{
				lines[count++] = line;
			}
		}
	}
}
