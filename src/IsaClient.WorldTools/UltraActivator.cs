using System;
using System.Reflection;
using IsaClient.Community;
using IsaClient.Core;
using IsaClient.Items;
using IsaClient.Languages;
using IsaClient.Networking;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;

namespace IsaClient.WorldTools;

public static class UltraActivator
{
	public static readonly Color Tint = new Color(255, 225, 40);

	private static readonly Color Refused = new Color(255, 120, 100);

	private static Texture2D _yellow;

	private static bool _noTexture;

	public static bool Is(Item item)
	{
		return item != null && item.type == ItemID.UltraActivator;
	}

	public static void SetDefaults(Item item)
	{
		item.useStyle = 1;
		item.useTurn = true;
		item.useAnimation = 15;
		item.useTime = 15;
		item.noMelee = true;
		item.tileBoost = 20;
		item.rare = 8;
		item.value = Item.sellPrice(0, 5);
	}

	public static void PrepareTexture()
	{
		if (_noTexture || Main.dedServ || (_yellow != null && !_yellow.IsDisposed))
		{
			return;
		}
		try
		{
			Asset<Texture2D> original = Main.Assets.Request<Texture2D>("Images/Item_" + ItemID.ActuationRod, AssetRequestMode.ImmediateLoad);
			Texture2D rod = original.Value;
			Color[] pixels = new Color[rod.Width * rod.Height];
			rod.GetData(pixels);
			for (int i = 0; i < pixels.Length; i++)
			{
				pixels[i] = Yellowed(pixels[i]);
			}
			Texture2D yellow = new Texture2D(Main.instance.GraphicsDevice, rod.Width, rod.Height);
			yellow.SetData(pixels);
			BindingFlags inside = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
			Asset<Texture2D> asset = (Asset<Texture2D>)Activator.CreateInstance(typeof(Asset<Texture2D>), inside, null, new object[] { "Images/Item_" + ItemID.UltraActivator }, null);
			typeof(Asset<Texture2D>).GetMethod("SubmitLoadedContent", inside).Invoke(asset, new object[] { yellow, original.Source });
			TextureAssets.Item[ItemID.UltraActivator] = asset;
			_yellow = yellow;
		}
		catch (Exception ex)
		{
			_noTexture = true;
			ClientLog.LogException(ex);
		}
	}

	private static Color Yellowed(Color color)
	{
		int high = Math.Max(color.R, Math.Max(color.G, color.B));
		if (high == 0)
		{
			return color;
		}
		float strength = (high - Math.Min(color.R, Math.Min(color.G, color.B))) / (float)high;
		Color yellow = new Color(high, high * Tint.G / 255, high * Tint.B / 255, color.A);
		return Color.Lerp(new Color(high, high, high, (int)color.A), yellow, strength);
	}

	public static void Use(Player player, int x, int y)
	{
		Tile tile = Framing.GetTileSafely(x, y);
		if (ServerModes.CheatsBlocked || !tile.active())
		{
			return;
		}
		string error = Wireless.Activate(x, y);
		if (error != null)
		{
			CombatText.NewText(new Rectangle(x * 16, y * 16, 16, 16), Refused, L10n.T(error));
			return;
		}
		Sparkle(x, y);
	}

	public static void Sparkle(int x, int y)
	{
		SoundEngine.PlaySound(SoundID.Item25, new Vector2(x * 16 + 8, y * 16 + 8));
		for (int i = 0; i < 10; i++)
		{
			Dust dust = Dust.NewDustDirect(new Vector2(x * 16, y * 16), 16, 16, DustID.YellowTorch, 0f, 0f, 0, default(Color), 1.3f);
			dust.noGravity = true;
			dust.velocity *= 1.2f;
		}
	}

	public static void AddTooltip(string[] lines, ref int count)
	{
		string[] added =
		{
			ChatColor.Colorize(L10n.T("Left click"), Tint) + " " + L10n.T("to activate what you point at, with no wires"),
			L10n.T("Statues, explosives, lamps, traps, cannons, fireworks..."),
			ChatColor.Colorize(L10n.T("Turns into a normal Actuation Rod when dropped in multiplayer"), new Color(150, 160, 185)),
			ChatColor.Colorize(L10n.T("IsaClient Item"), Color.Lerp(TagArt.ColorOf(TagArt.Yellow), Color.White, 0.25f))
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
