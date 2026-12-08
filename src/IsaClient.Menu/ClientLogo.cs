using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria.GameContent;
using IsaClient.Core;
using Terraria;

namespace IsaClient.Menu;

/// <summary>
/// The IsaClient logo on the title screen (day and night versions, cross-faded like Terraria's own). It replaces the
/// modern, classic and boulder logos; [F4] in the main menu switches back to Terraria's original logo (saved as
/// "IsaClientLogo" in the client settings). The window icon follows it (IsaClient tree / Terraria's icon), and so does
/// the menu music (IsaClient.Music.TitleMusic / Terraria's title theme).
/// </summary>
public static class ClientLogo
{
	[Setting("IsaClientLogo", Remembered = true)]
	public static bool Enabled = true;

	private static Texture2D _day;

	private static Texture2D _night;

	private static bool _failed;

	private static Texture2D _tree;

	private static bool _treeFailed;

	private static bool? _iconShown;


	/// <summary>Draws the logo where Terraria draws its own; false when the original logo should be drawn instead.</summary>
	public static bool TryDraw(SpriteBatch spriteBatch, Microsoft.Xna.Framework.Color dayColor, Microsoft.Xna.Framework.Color nightColor, float rotation, float scale)
	{
		UpdateWindowIcon();
		if (!Enabled || _failed || !EnsureLoaded())
		{
			return false;
		}
		Vector2 position = new Vector2(Main.screenWidth / 2, 100f);
		Vector2 origin = new Vector2(_day.Width / 2f, _day.Height / 2f);
		spriteBatch.Draw(_day, position, null, dayColor, rotation, origin, scale, SpriteEffects.None, 0f);
		spriteBatch.Draw(_night, position, null, nightColor, rotation, origin, scale, SpriteEffects.None, 0f);
		return true;
	}

	public static void Toggle()
	{
		Enabled = !Enabled;
		ClientSettings.Save();
		UpdateWindowIcon();
	}

	/// <summary>The window / taskbar icon follows the same choice: the IsaClient tree, or Terraria's original icon.</summary>
	private static void UpdateWindowIcon()
	{
		if (_iconShown == Enabled)
		{
			return;
		}
		_iconShown = Enabled;
		try
		{
			IntPtr window = Main.instance.Window.Handle;
			string resource = Enabled ? "IsaClient.Assets.IsaIcon.ico" : "IsaClient.Assets.TerrariaIcon.ico";
			byte[] ico;
			using (Stream stream = typeof(ClientLogo).Assembly.GetManifestResourceStream(resource))
			using (MemoryStream memory = new MemoryStream())
			{
				stream.CopyTo(memory);
				ico = memory.ToArray();
			}
			if (Engine.IsXna)
			{
				XnaWindowIcon(window, ico);
				return;
			}
			IsaClient.Fna.FnaBridge.SetWindowIcon(window, Pixels.FromIcon(ico, HostOS.IsMac ? 256 : 64));
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}

	private static System.Drawing.Icon _iconBig;

	private static System.Drawing.Icon _iconSmall;

	[DllImport("user32.dll", CharSet = CharSet.Auto)]
	private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

	private static void XnaWindowIcon(IntPtr window, byte[] ico)
	{
		System.Drawing.Icon big;
		System.Drawing.Icon small;
		using (MemoryStream stream = new MemoryStream(ico))
		using (System.Drawing.Icon all = new System.Drawing.Icon(stream))
		{
			big = new System.Drawing.Icon(all, 48, 48);
			small = new System.Drawing.Icon(all, 16, 16);
		}
		SendMessage(window, 128, (IntPtr)1, big.Handle);
		SendMessage(window, 128, IntPtr.Zero, small.Handle);
		_iconBig?.Dispose();
		_iconSmall?.Dispose();
		_iconBig = big;
		_iconSmall = small;
	}

	private static bool EnsureLoaded()
	{
		if (_day != null && !_day.IsDisposed && _night != null && !_night.IsDisposed)
		{
			return true;
		}
		try
		{
			// Same width as Terraria's logo, so it sits and sways exactly like the original.
			int width = Math.Max(64, TextureAssets.Logo.Width());
			_day = Load("IsaClient.Assets.IsaLogoDay.png", width);
			_night = Load("IsaClient.Assets.IsaLogoNight.png", width);
			return true;
		}
		catch (Exception ex)
		{
			_failed = true;
			ClientLog.LogException(ex);
			return false;
		}
	}

	/// <summary>Embedded PNG, smoothly resized to the given width, with premultiplied alpha (what the sprite batch expects).</summary>
	private static Texture2D Load(string resource, int width)
	{
		using Stream stream = typeof(ClientLogo).Assembly.GetManifestResourceStream(resource);
		return ToTexture(Pixels.Decode(stream), width);
	}

	/// <summary>The IsaClient tree (the window icon) as a small texture for buttons; null if it could not be loaded.</summary>
	public static Texture2D Tree
	{
		get
		{
			if ((_tree == null || _tree.IsDisposed) && !_treeFailed)
			{
				try
				{
					using Stream stream = typeof(ClientLogo).Assembly.GetManifestResourceStream("IsaClient.Assets.IsaIcon.ico");
					using MemoryStream memory = new MemoryStream();
					stream.CopyTo(memory);
					Pixels source = Pixels.FromIcon(memory.ToArray(), 64);
					_tree = ToTexture(source, source.Width);
				}
				catch (Exception ex)
				{
					_treeFailed = true;
					ClientLog.LogException(ex);
				}
			}
			return _tree;
		}
	}

	private static Texture2D ToTexture(Pixels source, int width)
	{
		int height = Math.Max(1, (int)Math.Round((double)source.Height * width / source.Width));
		Pixels sized = (width == source.Width && height == source.Height) ? source : source.Resized(width, height);
		return sized.ToTexture(Main.instance.GraphicsDevice);
	}
}
