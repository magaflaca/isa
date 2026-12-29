using System;
using System.Collections.Generic;
using IsaClient.Core;
using IsaClient.Networking;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using I = Terraria.ID.ItemID;

namespace IsaClient.Hub;

public static class HubServerCheck
{
	private static HubTheme Theme => HubTheme.Current;

	private static readonly Color Gold = new Color(236, 180, 60);

	private static readonly Color Red = new Color(150, 58, 58);

	private static readonly Color Green = new Color(70, 140, 80);

	private static string _typed = "";

	private static string _message;

	private static bool _messageBad;

	public static int Draw(SpriteBatch sb, int x, int y, int width)
	{
		int start = y;
		bool on = ServerDetection.Probe;
		Rectangle card = new Rectangle(x, y, width, 70);
		HubKit.Box(sb, card, Theme.Card * HubPrefs.Opacity);
		Rectangle picture = new Rectangle(card.X + 8, card.Y + 8, 54, 54);
		HubKit.Slot(sb, picture, Color.White * (on ? 1f : 0.5f));
		HubIcon.Item(I.Megaphone).Draw(sb, new Rectangle(picture.Center.X - 16, picture.Center.Y - 16, 32, 32), on ? Color.White : Color.Gray, 1.6f);
		int textX = picture.Right + 12;
		HubKit.Text(sb, "TShock Check on Join", textX, card.Y + 12, Color.White, 0.85f);
		HubKit.Chip(sb, on ? "ON" : "OFF", textX + (int)HubKit.Measure(IsaClient.Languages.L10n.T("TShock Check on Join"), 0.85f) + 10, card.Y + 11, on ? Theme.On * 0.7f : Red, Color.White, 0.66f);
		HubKit.Text(sb, "When you join, a test packet tells if the server runs TShock. Some anti-cheats take it as a cheat: add those servers below and they are never checked.", textX, card.Y + 36, Theme.Muted, 0.62f, card.Right - 150 - textX);
		Rectangle toggle = new Rectangle(card.Right - 132, card.Center.Y - 16, 120, 32);
		if (HubKit.Button(sb, "servercheck:toggle", toggle, on ? "Turn off" : "Turn on", on ? Red : Green))
		{
			ServerDetection.Probe = !on;
			Save();
		}
		y = card.Bottom + 14;
		y += Heading(sb, "This server", x, y);
		string current = ServerDetection.CurrentServer;
		Rectangle here = new Rectangle(x, y, width, 54);
		HubKit.Box(sb, here, Theme.Card * HubPrefs.Opacity * 0.85f);
		if (current.Length == 0)
		{
			HubKit.Text(sb, "Join a server and it shows here, so you can add it with one click.", here.X + 14, here.Y + 18, Theme.Muted, 0.68f, here.Width - 28);
		}
		else
		{
			bool builtInHere = ServerDetection.KnownTShock();
			bool skipped = builtInHere || ServerDetection.SkipsThisServer();
			HubIcon.Item(I.WorldGlobe).Draw(sb, new Rectangle(here.X + 12, here.Y + 11, 32, 32), Color.White, 1.2f);
			HubKit.RawText(sb, current, here.X + 54, here.Y + 8, Color.White, 0.8f, here.Width - 230);
			string state = skipped ? "Not checked here" : (ServerDetection.OnTshockServer ? "Checked: runs TShock" : "Checked when you join");
			HubKit.Text(sb, state, here.X + 54, here.Y + 30, skipped ? Gold : Theme.Muted, 0.62f, here.Width - 230);
			Rectangle button = new Rectangle(here.Right - 168, here.Center.Y - 15, 156, 30);
			if (builtInHere)
			{
				HubKit.Chip(sb, "Built in: never checked", button.X + 10, button.Y + 6, Theme.Accent * 0.6f, Color.White, 0.6f);
			}
			else if (skipped)
			{
				if (HubKit.Button(sb, "servercheck:here-remove", button, "Check it again", Theme.Accent, "Takes this server off the list."))
				{
					foreach (string entry in ServerDetection.SkipList())
					{
						if (ServerDetection.Matches(entry))
						{
							ServerDetection.RemoveSkip(entry);
						}
					}
					Say("Removed " + current + ".", bad: false);
				}
			}
			else if (HubKit.Button(sb, "servercheck:here-add", button, "Don't check here", Gold * 0.85f, "This server is never checked again."))
			{
				ServerDetection.AddSkip(current);
				Say("Added " + current + ".", bad: false);
			}
		}
		y = here.Bottom + 14;
		y += Heading(sb, "Servers not to check", x, y);
		Rectangle field = new Rectangle(x, y, width - 132, 34);
		string typed = HubKit.Field(sb, "servercheck:add", field, _typed, "IP or address, with :port if it isn't 7777", 120);
		bool enter = HubInput.Focus == "servercheck:add" && Main.inputTextEnter;
		if (typed != _typed)
		{
			_typed = typed;
			_message = null;
		}
		Rectangle add = new Rectangle(field.Right + 10, y + 1, 122, 32);
		bool canAdd = _typed.Trim().Length > 0;
		if (HubKit.Button(sb, "servercheck:add-button", add, "Add", Green, null, canAdd) || (enter && canAdd))
		{
			string entry = ServerDetection.NormalizeServer(_typed);
			if (ServerDetection.AddSkip(entry))
			{
				Say("Added " + entry + ".", bad: false);
				_typed = "";
			}
			else
			{
				Say(entry.IndexOf(' ') >= 0 ? "Write only the address, like 123.45.67.89:7777." : entry + " is already on the list.", bad: true);
			}
		}
		y += 40;
		if (_message != null)
		{
			HubKit.RawText(sb, _message, x + 4, y, _messageBad ? Theme.Danger : Theme.On, 0.64f, width - 8);
			y += 22;
		}
		List<string> list = ServerDetection.SkipList();
		foreach (string builtIn in ServerDetection.BuiltInSkips)
		{
			Rectangle row = new Rectangle(x, y, width, 44);
			HubKit.Box(sb, row, Theme.Card * HubPrefs.Opacity * 0.75f);
			HubIcon.Item(I.Wire).Draw(sb, new Rectangle(row.X + 12, row.Y + 8, 28, 28), Color.White * 0.8f, 1.1f);
			HubKit.RawText(sb, "Teeria", row.X + 50, row.Y + 6, Color.White, 0.76f, row.Width - 240);
			HubKit.RawText(sb, builtIn, row.X + 50, row.Y + 25, Theme.Muted, 0.6f);
			HubKit.Chip(sb, "Built in", row.Right - 100, row.Center.Y - 10, Theme.Accent * 0.6f, Color.White, 0.6f);
			if (ServerDetection.KnownTShock())
			{
				HubKit.Chip(sb, "You are here", row.X + 50 + (int)HubKit.Measure(builtIn, 0.6f) + 10, row.Y + 23, Gold * 0.6f, Color.White, 0.58f);
			}
			y = row.Bottom + 6;
		}
		if (list.Count == 0)
		{
			Rectangle empty = new Rectangle(x, y, width, 46);
			HubKit.Box(sb, empty, Theme.Card * HubPrefs.Opacity * 0.6f);
			HubKit.Text(sb, "You haven't added any server: the rest are checked when you join (if the check is on).", empty.X + 14, empty.Y + 15, Theme.Muted, 0.64f, empty.Width - 28);
			y = empty.Bottom + 8;
		}
		string remove = null;
		foreach (string entry in list)
		{
			Rectangle row = new Rectangle(x, y, width, 44);
			bool hover = HubInput.In(row) && HubInput.Hover("servercheck:row:" + entry);
			bool mine = ServerDetection.Matches(entry);
			HubKit.Box(sb, row, Color.Lerp(Theme.Card, Theme.CardHover, hover ? 0.6f : 0f) * HubPrefs.Opacity);
			HubIcon.Item(I.Wire).Draw(sb, new Rectangle(row.X + 12, row.Y + 8, 28, 28), Color.White, 1.1f);
			int colon = entry.LastIndexOf(':');
			string host = (colon > 0) ? entry.Substring(0, colon) : entry;
			string port = (colon > 0) ? entry.Substring(colon + 1) : "7777";
			HubKit.RawText(sb, host, row.X + 50, row.Y + 6, Color.White, 0.76f, row.Width - 240);
			HubKit.RawText(sb, IsaClient.Languages.L10n.T("Port") + " " + port, row.X + 50, row.Y + 25, Theme.Muted, 0.6f);
			if (mine)
			{
				float portWidth = HubKit.Measure(IsaClient.Languages.L10n.T("Port") + " " + port, 0.6f);
				HubKit.Chip(sb, "You are here", row.X + 50 + (int)portWidth + 10, row.Y + 23, Gold * 0.6f, Color.White, 0.58f);
			}
			Rectangle x2 = new Rectangle(row.Right - 112, row.Center.Y - 14, 100, 28);
			if (HubKit.Button(sb, "servercheck:remove:" + entry, x2, "Remove", Red, "Checked again when you join it."))
			{
				remove = entry;
			}
			y = row.Bottom + 6;
		}
		if (remove != null)
		{
			ServerDetection.RemoveSkip(remove);
			Say("Removed " + remove + ".", bad: false);
		}
		y += 4;
		HubKit.Text(sb, "A server without a port means port 7777. The name you typed to join and its IP both work. .detectserver force still checks a listed server when you ask.", x + 4, y, Theme.Muted, 0.62f, width - 8);
		y += 40;
		return y - start;
	}

	private static int Heading(SpriteBatch sb, string text, int x, int y)
	{
		HubKit.Text(sb, text, x + 4, y, Gold, 0.78f);
		HubKit.Line(sb, x + 4, y + 22, 120, Gold * 0.5f);
		return 30;
	}

	private static void Say(string text, bool bad)
	{
		_message = text;
		_messageBad = bad;
		HubInput.Sound(bad ? 11 : 12);
	}

	private static void Save()
	{
		ClientSettings.Save();
		HubInput.Sound(12);
	}
}
