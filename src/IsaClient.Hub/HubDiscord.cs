using System;
using System.Linq;
using IsaClient.Community;
using IsaClient.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using I = Terraria.ID.ItemID;

namespace IsaClient.Hub;

public static class HubDiscord
{
	private static HubTheme Theme => HubTheme.Current;

	private static readonly Color Blurple = new Color(88, 101, 242);

	private static readonly Color Red = new Color(150, 58, 58);

	public static void Hook()
	{
		if (DiscordPresence.ActiveCheats == null)
		{
			DiscordPresence.ActiveCheats = () => ClientHub.ActiveFeatures().Select((HubFeature f) => f.Title);
		}
	}

	public static int Draw(SpriteBatch sb, int x, int y, int width)
	{
		int start = y;
		bool on = DiscordPresence.Enabled;
		Rectangle card = new Rectangle(x, y, width, 66);
		HubKit.Box(sb, card, Theme.Card * HubPrefs.Opacity);
		Rectangle picture = new Rectangle(card.X + 8, card.Y + 8, 50, 50);
		HubKit.Fill(sb, picture, Blurple * (on ? 0.55f : 0.2f));
		HubIcon.Item(I.FairyBell).Draw(sb, new Rectangle(picture.Center.X - 16, picture.Center.Y - 16, 32, 32), on ? Color.White : Color.Gray, 1.8f);
		int textX = picture.Right + 12;
		HubKit.Text(sb, "Discord presence", textX, card.Y + 12, Color.White, 0.85f);
		HubKit.Chip(sb, on ? "ON" : "OFF", textX + (int)HubKit.Measure(IsaClient.Languages.L10n.T("Discord presence"), 0.85f) + 10, card.Y + 11, on ? Blurple : Red, Color.White, 0.66f);
		string status = !on ? "Off: your Discord profile doesn't show IsaClient." : (DiscordPresence.Connected ? "Your Discord profile shows what you are doing in IsaClient." : "Waiting for Discord: open the Discord app on this PC.");
		HubKit.Text(sb, status, textX, card.Y + 38, Theme.Muted, 0.68f, card.Right - 150 - textX);
		Rectangle button = new Rectangle(card.Right - 132, card.Center.Y - 16, 120, 32);
		if (HubKit.Button(sb, "discord:toggle", button, on ? "Turn off" : "Turn on", on ? Red : Blurple, on ? "Your profile stops showing IsaClient." : "Your profile shows IsaClient while you play."))
		{
			Set(ref DiscordPresence.Enabled, !on);
		}
		y = card.Bottom + 10;
		if (on)
		{
			y += Preview(sb, x, y, width) + 10;
		}
		y += Toggle(sb, "discord:server", x, y, width, "Server name, IP and port", "Shows the server's name and its IP and port, so friends can join. Off: only \"Playing on a server\".", ref DiscordPresence.ShowServer, on) + 6;
		y += Toggle(sb, "discord:players", x, y, width, "Players on the server", "How many players are on the server with you.", ref DiscordPresence.ShowPlayers, on) + 6;
		y += Toggle(sb, "discord:cheats", x, y, width, "Cheats on", "How many features you have turned on in this panel (just the number).", ref DiscordPresence.ShowCheats, on) + 6;
		y += Toggle(sb, "discord:button", x, y, width, "Download IsaClient button", "A button on your profile that opens client.hacks.win. Others see it, you don't.", ref DiscordPresence.DownloadButton, on) + 12;
		y += Custom(sb, "discord:top", x, y, width, "Your own first line", ref DiscordPresence.CustomTop, on) + 8;
		y += Custom(sb, "discord:bottom", x, y, width, "Your own second line", ref DiscordPresence.CustomBottom, on) + 10;
		HubKit.Text(sb, "Empty lines are filled in for you. The texts go in IsaClient's language (Discord doesn't tell apps which language you use). Discord must be open on this PC.", x + 4, y, Theme.Muted, 0.66f, width - 8);
		y += 40;
		return y - start;
	}

	private static int Preview(SpriteBatch sb, int x, int y, int width)
	{
		Rectangle box = new Rectangle(x, y, width, 84);
		HubKit.Box(sb, box, new Color(30, 31, 40) * 0.95f);
		HubKit.Fill(sb, new Rectangle(box.X, box.Y, 4, box.Height), Blurple);
		HubKit.Text(sb, "Playing", box.X + 16, box.Y + 8, Theme.Muted, 0.62f);
		HubKit.RawText(sb, "IsaClient", box.X + 16, box.Y + 24, Color.White, 0.8f);
		HubKit.RawText(sb, DiscordPresence.LastTop, box.X + 16, box.Y + 44, new Color(220, 222, 230), 0.7f, box.Width - 32);
		HubKit.RawText(sb, DiscordPresence.LastBottom, box.X + 16, box.Y + 62, new Color(180, 184, 196), 0.66f, box.Width - 32);
		return box.Height;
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
			Set(ref value, !value);
		}
		return row.Height;
	}

	private static int Custom(SpriteBatch sb, string id, int x, int y, int width, string title, ref string value, bool enabled)
	{
		HubKit.Text(sb, title, x + 4, y, enabled ? Theme.Text : Theme.Muted, 0.72f);
		string typed = HubKit.Field(sb, id, new Rectangle(x, y + 20, width, 32), value ?? "", "Automatic", DiscordPresence.MaxCustomLength);
		if (typed != (value ?? ""))
		{
			value = typed;
			ClientSettings.Save();
			DiscordPresence.Refresh();
		}
		return 52;
	}

	private static void Set(ref bool field, bool value)
	{
		field = value;
		ClientSettings.Save();
		HubInput.Sound(12);
		DiscordPresence.Refresh();
	}
}
