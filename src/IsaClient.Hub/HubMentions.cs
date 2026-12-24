using System;
using System.Collections.Generic;
using IsaClient.Community;
using IsaClient.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using I = Terraria.ID.ItemID;

namespace IsaClient.Hub;

public static class HubMentions
{
	private static HubTheme Theme => HubTheme.Current;

	private static readonly Color Gold = new Color(236, 180, 60);

	private static readonly Color Red = new Color(150, 58, 58);

	private static string _dragging;

	private static string _status;

	private static bool _choosing;

	public static int Draw(SpriteBatch sb, int x, int y, int width)
	{
		int start = y;
		bool on = MentionAlerts.Enabled;
		Rectangle card = new Rectangle(x, y, width, 70);
		HubKit.Box(sb, card, Theme.Card * HubPrefs.Opacity);
		Rectangle picture = new Rectangle(card.X + 8, card.Y + 8, 54, 54);
		HubKit.Slot(sb, picture, Color.White * (on ? 1f : 0.5f));
		float swing = on ? (float)Math.Sin(Main.GlobalTimeWrappedHourly * 6f) * 0.12f : 0f;
		Main.instance.LoadItem(I.Bell);
		Texture2D bell = Terraria.GameContent.TextureAssets.Item[I.Bell].Value;
		sb.Draw(bell, new Vector2(picture.Center.X, picture.Y + 12), null, on ? Color.White : Color.Gray, swing, new Vector2(bell.Width / 2f, 2f), 1.4f, SpriteEffects.None, 0f);
		int textX = picture.Right + 12;
		HubKit.Text(sb, "Mention Alerts", textX, card.Y + 12, Color.White, 0.85f);
		HubKit.Chip(sb, on ? "ON" : "OFF", textX + (int)HubKit.Measure(IsaClient.Languages.L10n.T("Mention Alerts"), 0.85f) + 10, card.Y + 11, on ? Theme.On * 0.7f : Red, Color.White, 0.66f);
		string status = on ? "A sound when someone writes your name in the chat, even with the game minimized or its sound off." : "Off: nothing happens when someone writes your name.";
		HubKit.Text(sb, status, textX, card.Y + 38, Theme.Muted, 0.66f, card.Right - 150 - textX);
		Rectangle toggle = new Rectangle(card.Right - 132, card.Center.Y - 16, 120, 32);
		if (HubKit.Button(sb, "mentions:toggle", toggle, on ? "Turn off" : "Turn on", on ? Red : new Color(70, 140, 80)))
		{
			MentionAlerts.Enabled = !on;
			Save();
		}
		y = card.Bottom + 14;
		y += Heading(sb, "Names that call you", x, y);
		string mine = (Main.LocalPlayer != null && !string.IsNullOrWhiteSpace(Main.LocalPlayer.name) && !Main.gameMenu) ? Main.LocalPlayer.name : IsaClient.Languages.L10n.T("your character's name");
		y += Toggle(sb, "mentions:myname", x, y, width, IsaClient.Languages.L10n.T("My character's name") + ": " + mine, "Alert when someone writes the name of the character you are playing.", ref MentionAlerts.MyName, on) + 8;
		HubKit.Text(sb, "More names (nicknames, your clan, your Discord name), separated by commas", x + 4, y, on ? Theme.Text : Theme.Muted, 0.68f, width - 8);
		y += 22;
		string typed = HubKit.Field(sb, "mentions:names", new Rectangle(x, y, width, 34), MentionAlerts.Names ?? "", "For example: Isa, Isabel, IsaClan", 300);
		if (typed != (MentionAlerts.Names ?? ""))
		{
			MentionAlerts.Names = typed;
			ClientSettings.Save();
		}
		y += 42;
		List<string> names = MentionAlerts.NameList();
		int chipX = x + 2;
		if (names.Count == 0)
		{
			HubKit.Text(sb, "No names yet: nothing can call you.", chipX, y + 2, Theme.Danger, 0.64f);
			y += 26;
		}
		else
		{
			HubKit.Text(sb, "Listening for:", chipX, y + 3, Theme.Muted, 0.64f);
			chipX += (int)HubKit.Measure(IsaClient.Languages.L10n.T("Listening for:"), 0.64f) + 8;
			foreach (string name in names)
			{
				int w = (int)HubKit.Measure(name, 0.66f) + 18;
				if (chipX + w > x + width)
				{
					chipX = x + 2;
					y += 24;
				}
				Rectangle chip = HubKit.Chip(sb, name, chipX, y, Gold * 0.55f, Color.White, 0.66f);
				chipX = chip.Right + 6;
			}
			y += 30;
		}
		y += 6;
		y += Heading(sb, "Tone", x, y);
		y += Tones(sb, x, y, width, on) + 10;
		HubKit.Text(sb, "Volume", x + 4, y + 4, on ? Theme.Text : Theme.Muted, 0.72f);
		HubKit.Text(sb, Math.Round(MentionAlerts.Volume * 100f) + "%", x + 80, y + 4, Gold, 0.72f);
		Rectangle slider = new Rectangle(x + 130, y + 2, width - 130 - 140, 22);
		if (_lastSavedVolume < 0f)
		{
			_lastSavedVolume = MentionAlerts.Volume;
		}
		float? volume = HubKit.Slider(sb, "mentions:volume", slider, MentionAlerts.Volume, on, ref _dragging);
		if (volume.HasValue)
		{
			MentionAlerts.Volume = (float)Math.Round(volume.Value * 20f) / 20f;
		}
		else if (_dragging == null && Math.Abs(_lastSavedVolume - MentionAlerts.Volume) > 0.001f)
		{
			_lastSavedVolume = MentionAlerts.Volume;
			ClientSettings.Save();
			MentionAlerts.PlayCurrent();
		}
		Rectangle test = new Rectangle(x + width - 128, y - 2, 128, 30);
		if (HubKit.Button(sb, "mentions:test", test, "Try it", Theme.Accent, "Plays the tone and shows the banner.", on))
		{
			MentionAlerts.Test();
		}
		y += 40;
		y += Heading(sb, "How it tells you", x, y);
		y += Toggle(sb, "mentions:banner", x, y, width, "Banner on screen", "A banner at the top with who called you and what they wrote.", ref MentionAlerts.Banner, on) + 6;
		y += Toggle(sb, "mentions:highlight", x, y, width, "Highlight in the chat", "The message shows in gold in the chat.", ref MentionAlerts.Highlight, on) + 6;
		y += Toggle(sb, "mentions:flash", x, y, width, "Blink in the taskbar", "When the game is minimized or behind other windows, its taskbar button blinks until you come back.", ref MentionAlerts.Flash, on) + 6;
		y += Toggle(sb, "mentions:away", x, y, width, "Only when I'm away", "Only alert while the game is minimized or behind other windows.", ref MentionAlerts.OnlyWhenAway, on) + 10;
		string footer = "The tone plays on its own, so muting the game or turning its sound down doesn't silence it. Your own messages never alert you." + ((MentionAlerts.Count > 0) ? " " + IsaClient.Languages.L10n.T("Mentions this session:") + " " + MentionAlerts.Count + " (" + MentionAlerts.LastFrom + ")" : "");
		HubKit.Text(sb, footer, x + 4, y, Theme.Muted, 0.64f, width - 8);
		y += 44;
		return y - start;
	}

	private static float _lastSavedVolume = -1f;

	private static int Heading(SpriteBatch sb, string text, int x, int y)
	{
		HubKit.Text(sb, text, x + 4, y, Gold, 0.78f);
		HubKit.Line(sb, x + 4, y + 22, 120, Gold * 0.5f);
		return 30;
	}

	private static int Tones(SpriteBatch sb, int x, int y, int width, bool enabled)
	{
		int columns = (width >= 560) ? 4 : 3;
		int gap = 8;
		int tileW = (width - gap * (columns - 1)) / columns;
		int tileH = 46;
		int count = MentionAlerts.Tones.Length + 1;
		for (int i = 0; i < count; i++)
		{
			int col = i % columns;
			int row = i / columns;
			Rectangle tile = new Rectangle(x + col * (tileW + gap), y + row * (tileH + gap), tileW, tileH);
			bool custom = i == MentionAlerts.Tones.Length;
			MentionAlerts.Tone tone = custom ? null : MentionAlerts.Tones[i];
			string id = custom ? MentionAlerts.CustomId : tone.Id;
			bool selected = MentionAlerts.ToneId == id;
			bool hover = enabled && HubInput.In(tile) && HubInput.Hover("mentions:tone:" + id, custom ? "Use a sound file from your PC (mp3, wav, ogg...). Up to " + MentionAlerts.MaxCustomSeconds + " seconds are kept." : "Click to use it (you hear it).");
			float glow = HubInput.Anim("mentions:tone:" + id, hover || selected);
			float fade = HubPrefs.Opacity * (enabled ? 1f : 0.6f);
			if (selected)
			{
				HubKit.Panel(sb, tile, Color.Lerp(Theme.CardHover, Theme.Accent, 0.35f + 0.15f * glow) * fade, Main.OurFavoriteColor * fade);
			}
			else
			{
				HubKit.Box(sb, tile, Color.Lerp(Theme.Card, Theme.CardHover, glow) * fade);
			}
			Rectangle iconBox = new Rectangle(tile.X + 8, tile.Y + 7, 32, 32);
			HubIcon icon = custom ? HubIcon.Item(I.MusicBox) : HubIcon.Item(tone.Icon);
			float bounce = (selected && enabled) ? (float)Math.Abs(Math.Sin(Main.GlobalTimeWrappedHourly * 3f)) * 2f : 0f;
			icon.Draw(sb, new Rectangle(iconBox.X, iconBox.Y - (int)bounce, iconBox.Width, iconBox.Height), enabled ? Color.White : Color.Gray, 1.2f);
			string name = custom ? (string.IsNullOrEmpty(MentionAlerts.CustomName) ? IsaClient.Languages.L10n.T("Your own sound") : MentionAlerts.CustomName) : IsaClient.Languages.L10n.T(tone.Name);
			HubKit.RawText(sb, name, iconBox.Right + 8, tile.Y + (custom ? 6 : 14), selected ? Color.White : Theme.Text, 0.72f, tile.Right - iconBox.Right - 14);
			if (custom)
			{
				string sub = _choosing ? "Reading the file..." : (_status ?? (string.IsNullOrEmpty(MentionAlerts.CustomName) ? "Choose a file" : "Click to change"));
				HubKit.Text(sb, sub, iconBox.Right + 8, tile.Y + 26, (_status != null) ? Theme.Danger : Theme.Muted, 0.6f, tile.Right - iconBox.Right - 14);
			}
			if (hover && HubInput.Clicked)
			{
				HubInput.Consume();
				if (custom)
				{
					if (!_choosing)
					{
						_choosing = true;
						_status = null;
						MentionAlerts.ChooseCustom(delegate(string error)
						{
							_choosing = false;
							_status = (error == null) ? null : IsaClient.Languages.L10n.T("That file can't be used:") + " " + error;
						});
					}
				}
				else
				{
					MentionAlerts.ToneId = id;
					ClientSettings.Save();
					MentionAlerts.Play(id);
				}
			}
		}
		int rows = (count + columns - 1) / columns;
		return rows * (tileH + gap) - gap;
	}

	private static int Toggle(SpriteBatch sb, string id, int x, int y, int width, string title, string description, ref bool value, bool enabled)
	{
		Rectangle row = new Rectangle(x, y, width, 46);
		bool hover = enabled && HubInput.In(row) && HubInput.Hover(id, description);
		HubKit.Box(sb, row, Color.Lerp(Theme.Card, Theme.CardHover, hover ? 0.6f : 0f) * HubPrefs.Opacity * (enabled ? 1f : 0.6f));
		HubKit.Text(sb, title, row.X + 12, row.Y + 6, enabled ? Color.White : Theme.Muted, 0.78f, row.Width - 90);
		HubKit.Text(sb, description, row.X + 12, row.Y + 26, Theme.Muted, 0.6f, row.Width - 90);
		HubKit.Switch(sb, id, new Rectangle(row.Right - 58, row.Center.Y - 11, 46, 22), value, hover, enabled);
		if (hover && HubInput.Clicked)
		{
			HubInput.Consume();
			value = !value;
			Save();
		}
		return row.Height;
	}

	private static void Save()
	{
		ClientSettings.Save();
		HubInput.Sound(12);
	}
}
