using System;
using System.Diagnostics;
using IsaClient.Hub;
using IsaClient.Languages;
using IsaClient.Menu;
using IsaClient.Net.Pipe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using I = Terraria.ID.ItemID;

namespace IsaClient.Community;

/// <summary>
/// The notice, at the top of the screen, the first time a server that teleports the player to its map pings is met: the
/// pipe goes on working there, and a button turns it off on that server. It stays until it is answered.
/// </summary>
public static class PipeNotice
{
	private const float TextScale = 0.88f;

	private const float SmallScale = 0.78f;

	private static readonly Color Gold = new Color(255, 231, 69);

	private static readonly Color Back = new Color(73, 94, 171);

	private static readonly Color KeepColor = new Color(92, 190, 108);

	private static readonly Color OffColor = new Color(220, 92, 92);

	private static readonly Stopwatch Clock = new Stopwatch();

	private static bool _open;

	private static bool _over;

	private static bool _stashed;

	private static bool _mouseLeft;

	private static bool _mouseLeftRelease;

	public static void Show()
	{
		_open = true;
		_over = false;
		Clock.Restart();
		SoundEngine.PlaySound(10);
	}

	public static void Close()
	{
		_open = false;
		_over = false;
	}

	/// <summary>Before the game's interface: a click on the notice is not a click on what is under it.</summary>
	public static void BeforeInterface()
	{
		_stashed = false;
		if (_open && (Main.gameMenu || PipeNet.BlockedHere))
		{
			Close();
		}
		if (!_open || !_over)
		{
			return;
		}
		_stashed = true;
		_mouseLeft = Main.mouseLeft;
		_mouseLeftRelease = Main.mouseLeftRelease;
		Main.mouseLeft = false;
		Main.mouseLeftRelease = false;
	}

	public static void Draw(SpriteBatch sb)
	{
		if (_stashed)
		{
			Main.mouseLeft = _mouseLeft;
			Main.mouseLeftRelease = _mouseLeftRelease;
			_stashed = false;
		}
		if (!_open)
		{
			return;
		}
		int width = Math.Min(640, Main.screenWidth - 32);
		int textWidth = width - 60;
		string[] why = HubKit.Wrap("IsaClient sends its data inside map pings, so this server keeps trying to take you to the corner of the map. IsaClient ignores it: you stay where you are and the pipe works as always.", textWidth, TextScale, 6);
		string[] changes = HubKit.Wrap("Other players may see you flicker for a moment. If the server complains about it, turn the pipe off here.", textWidth, TextScale, 6);
		string[] choice = HubKit.Wrap("You can turn it on again with .pipe on.", width - 48, SmallScale, 2);
		int height = 70 + why.Length * 24 + 10 + changes.Length * 24 + 12 + choice.Length * 20 + 10 + 40 + 18;
		float time = (float)Clock.Elapsed.TotalSeconds;
		float shown = Math.Min(1f, time / 0.25f);
		float ease = 1f - (1f - shown) * (1f - shown);
		Rectangle panel = new Rectangle((Main.screenWidth - width) / 2, 84 - (int)((1f - ease) * 50f), width, height);
		_over = panel.Contains(UiKit.Mouse);
		if (_over)
		{
			Main.LocalPlayer.mouseInterface = true;
		}
		float glow = 0.5f + 0.5f * (float)Math.Sin(time * 3.5f);
		HubKit.Panel(sb, panel, Back * ease, Color.Lerp(Gold, Color.White, glow * 0.45f) * ease);
		HubKit.Panel(sb, new Rectangle(panel.X + 14, panel.Y + 64, panel.Width - 28, why.Length * 24 + changes.Length * 24 + 24), new Color(33, 43, 100) * (0.75f * ease), Color.Transparent);
		Rectangle slot = new Rectangle(panel.X + 16, panel.Y + 10, 50, 50);
		HubKit.Slot(sb, slot, Color.White * ease);
		HubIcon.Item(I.MagicMirror).Draw(sb, new Rectangle(slot.X + 7, slot.Y + 7 + (int)Math.Round(Math.Sin(time * 2.4f) * 2.0), 36, 36), Color.White * ease, 2f);
		int x = panel.X + 30;
		string title = L10n.T("This server teleports you to your pings");
		float titleWidth = panel.Right - 20 - (slot.Right + 14);
		float titleScale = Math.Min(0.6f, titleWidth / Math.Max(1f, FontAssets.DeathText.Value.MeasureString(title).X));
		Utils.DrawBorderStringBig(sb, title, new Vector2(slot.Right + 14, panel.Y + 38), Gold * ease, titleScale, 0f, 0.5f);
		int y = panel.Y + 75;
		foreach (string line in why)
		{
			HubKit.RawText(sb, line, x, y, Color.White * ease, TextScale);
			y += 24;
		}
		y += 10;
		foreach (string line in changes)
		{
			HubKit.RawText(sb, line, x, y, new Color(190, 225, 255) * ease, TextScale);
			y += 24;
		}
		y += 12;
		foreach (string line in choice)
		{
			HubKit.RawText(sb, line, panel.Center.X - HubKit.RawMeasure(line, SmallScale) / 2f, y, Gold * ease, SmallScale);
			y += 20;
		}
		y += 10;
		int button = (width - 48 - 12) / 2;
		if (UiKit.Button(sb, new Rectangle(panel.X + 24, y, button, 40), "Keep it on", KeepColor))
		{
			Close();
			PipeNet.AnswerNotice(keepOn: true);
		}
		else if (UiKit.Button(sb, new Rectangle(panel.X + 36 + button, y, button, 40), "Turn it off here", OffColor))
		{
			Close();
			PipeNet.AnswerNotice(keepOn: false);
		}
		UiKit.EndFrame();
	}
}
