using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;

namespace IsaClient.Songs;

public static class SongArt
{
	public static Texture2D Pixel => TextureAssets.MagicPixel.Value;

	public static readonly Color Ink = new Color(14, 17, 34);

	public static readonly Color Grid = new Color(40, 48, 86);

	public static readonly Color IconGreen = new Color(126, 214, 96);

	public static void Fill(SpriteBatch sb, Rectangle r, Color c)
	{
		if (r.Width > 0 && r.Height > 0)
		{
			sb.Draw(Pixel, r, new Rectangle(0, 0, 1, 1), c);
		}
	}

	public static void Item(SpriteBatch sb, int type, Rectangle area, Color color, float maxScale = 2f)
	{
		try
		{
			Main.instance.LoadItem(type);
			Texture2D texture = TextureAssets.Item[type].Value;
			Rectangle frame = (Main.itemAnimations[type] != null) ? Main.itemAnimations[type].GetFrame(texture) : texture.Bounds;
			float scale = Math.Min(Math.Min((float)area.Width / frame.Width, (float)area.Height / frame.Height), maxScale);
			Vector2 size = new Vector2(frame.Width, frame.Height) * scale;
			sb.Draw(texture, new Vector2(area.X + (area.Width - size.X) / 2f, area.Y + (area.Height - size.Y) / 2f), frame, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
		}
		catch
		{
		}
	}

	public static SongInstrument Lead(Song song)
	{
		SongTrack top = song?.Tracks.OrderByDescending(t => t.Notes.Count).FirstOrDefault();
		return top?.Instrument ?? SongInstrument.Harp;
	}

	public static void Instruments(SpriteBatch sb, Song song, int x, int y, int size, int max = 5)
	{
		int i = 0;
		foreach (SongInstrument instrument in song.InstrumentsUsed.Take(max))
		{
			Item(sb, IsaClient.Songs.Instruments.Item(instrument), new Rectangle(x + i * (size + 2), y, size, size), Color.White, 1f);
			i++;
		}
	}

	public static void Note(SpriteBatch sb, Vector2 center, Color color, float scale, int kind = 0)
	{
		Main.instance.LoadProjectile(76 + kind);
		Texture2D tex = TextureAssets.Projectile[76 + kind].Value;
		sb.Draw(tex, center, null, color, 0f, tex.Size() / 2f, scale, SpriteEffects.None, 0f);
	}

	public static float Row(SongInstrument instrument, int key)
	{
		int low = IsaClient.Songs.Instruments.LowKey(instrument);
		int count = IsaClient.Songs.Instruments.KeyCount(instrument);
		return 1f - (key - low + 0.5f) / count;
	}

	public static void Roll(SpriteBatch sb, Song song, Rectangle area, double fromTick, double toTick, double playhead, float alpha = 1f)
	{
		Fill(sb, area, Ink * (0.85f * alpha));
		if (song == null || toTick <= fromTick)
		{
			return;
		}
		double span = toTick - fromTick;
		int bar = song.TicksPerBar;
		if (span / bar < area.Width / 6.0)
		{
			for (long t = (long)(Math.Ceiling(fromTick / bar) * bar); t < toTick; t += bar)
			{
				int x = area.X + (int)((t - fromTick) / span * area.Width);
				Fill(sb, new Rectangle(x, area.Y, 1, area.Height), Grid * (0.7f * alpha));
			}
		}
		int lanes = song.Tracks.Count;
		foreach (SongTrack track in song.Tracks)
		{
			Color color = IsaClient.Songs.Instruments.Color(track.Instrument) * ((track.Muted ? 0.3f : 0.95f) * alpha);
			int first = track.FirstAtOrAfter((int)Math.Floor(fromTick));
			int lastX = int.MinValue;
			int lastY = int.MinValue;
			for (int i = first; i < track.Notes.Count && track.Notes[i].Tick < toTick; i++)
			{
				SongNote n = track.Notes[i];
				int x = area.X + (int)((n.Tick - fromTick) / span * area.Width);
				int y = area.Y + 2 + (int)(Row(track.Instrument, n.Key) * (area.Height - 6));
				if (x == lastX && y == lastY)
				{
					continue;
				}
				lastX = x;
				lastY = y;
				int w = Math.Max(2, (int)(IsaClient.Songs.Instruments.SoundLengthMs(track.Instrument, n.Key) / song.TickMs / span * area.Width * 0.35));
				w = Math.Min(w, Math.Max(2, area.Right - x));
				Fill(sb, new Rectangle(x, y, w, 2), color * (0.45f + 0.55f * n.Velocity / 100f));
			}
		}
		if (playhead >= fromTick && playhead <= toTick)
		{
			int px = area.X + (int)((playhead - fromTick) / span * area.Width);
			Fill(sb, new Rectangle(px - 1, area.Y, 3, area.Height), Color.White * (0.18f * alpha));
			Fill(sb, new Rectangle(px, area.Y, 1, area.Height), Color.White * (0.9f * alpha));
		}
	}

	public static void Meters(SpriteBatch sb, Rectangle area, float alpha = 1f)
	{
		Fill(sb, area, Ink * (0.8f * alpha));
		int keys = 61;
		float w = (float)area.Width / keys;
		for (int k = 0; k < keys; k++)
		{
			float glow = SongPlayer.KeyGlow[k];
			int x0 = area.X + (int)(k * w);
			int x1 = area.X + (int)((k + 1) * w);
			int note = (k + 36) % 12;
			bool black = note == 1 || note == 3 || note == 6 || note == 8 || note == 10;
			int h = Math.Max(1, (int)(glow * (area.Height - 4)));
			Color c = Main.hslToRgb((k / (float)keys * 0.8f + 0.55f) % 1f, 0.8f, 0.62f);
			Fill(sb, new Rectangle(x0, area.Bottom - 2 - h, Math.Max(1, x1 - x0 - 1), h), c * (glow * alpha));
			Fill(sb, new Rectangle(x0, area.Bottom - 2, Math.Max(1, x1 - x0 - 1), 2), (black ? new Color(30, 34, 60) : new Color(120, 130, 170)) * alpha);
		}
		int lane = Math.Max(4, area.Height / 6);
		int bx = area.Right - 5 * 7 - 4;
		for (int i = 0; i < 5; i++)
		{
			SongInstrument instrument = (SongInstrument)i;
			float g = SongPlayer.InstrumentGlow[i];
			int h = Math.Max(2, (int)(g * (area.Height - 6)));
			Fill(sb, new Rectangle(bx + i * 7, area.Bottom - 3 - h, 5, h), IsaClient.Songs.Instruments.Color(instrument) * ((0.25f + 0.75f * g) * alpha));
		}
	}

	public static void PlayGlyph(SpriteBatch sb, Rectangle r, Color color)
	{
		int size = Math.Min(r.Width, r.Height);
		for (int row = 0; row < size; row++)
		{
			float t = row / (float)Math.Max(1, size - 1);
			int len = (int)(size * (1f - Math.Abs(t - 0.5f) * 2f) * 0.9f);
			Fill(sb, new Rectangle(r.X + (r.Width - size) / 2 + 2, r.Y + (r.Height - size) / 2 + row, len, 1), color);
		}
	}

	public static void PauseGlyph(SpriteBatch sb, Rectangle r, Color color)
	{
		int size = Math.Min(r.Width, r.Height);
		int bar = Math.Max(2, size / 3);
		int x = r.X + (r.Width - size) / 2;
		int y = r.Y + (r.Height - size) / 2;
		Fill(sb, new Rectangle(x + size / 6, y, bar, size), color);
		Fill(sb, new Rectangle(x + size - size / 6 - bar, y, bar, size), color);
	}

	public static void StopGlyph(SpriteBatch sb, Rectangle r, Color color)
	{
		int size = Math.Max(6, (int)(Math.Min(r.Width, r.Height) * 0.62f));
		Rectangle box = new Rectangle(r.X + (r.Width - size) / 2, r.Y + (r.Height - size) / 2, size, size);
		Color edge = new Color(16, 34, 18) * (color.A / 255f);
		Fill(sb, new Rectangle(box.X, box.Y - 1, box.Width, box.Height + 2), edge);
		Fill(sb, new Rectangle(box.X - 1, box.Y, box.Width + 2, box.Height), edge);
		Fill(sb, new Rectangle(box.X + 1, box.Y, box.Width - 2, box.Height), color);
		Fill(sb, new Rectangle(box.X, box.Y + 1, box.Width, box.Height - 2), color);
		Fill(sb, new Rectangle(box.X + 1, box.Y + 1, box.Width - 2, 1), Color.White * (0.35f * color.A / 255f));
	}

	public static void Disc(SpriteBatch sb, Song song, Rectangle box, float spin, float alpha = 1f)
	{
		Fill(sb, box, Ink * (0.6f * alpha));
		Vector2 c = box.Center.ToVector2();
		float radius = Math.Min(box.Width, box.Height) / 2f - 3f;
		SongInstrument lead = Lead(song);
		Color tint = IsaClient.Songs.Instruments.Color(lead);
		float pulse = SongPlayer.InstrumentGlow.Max();
		for (int ring = 0; ring < 3; ring++)
		{
			float r = radius * (1f - ring * 0.22f);
			int dots = 28 - ring * 6;
			for (int i = 0; i < dots; i++)
			{
				float a = spin * (ring % 2 == 0 ? 1f : -1.3f) + i * MathHelper.TwoPi / dots;
				Vector2 p = c + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * r;
				float shine = 0.25f + 0.55f * (0.5f + 0.5f * (float)Math.Sin(a * 2f + spin * 3f)) + pulse * 0.3f;
				Fill(sb, new Rectangle((int)p.X - 1, (int)p.Y - 1, 2, 2), tint * (shine * alpha));
			}
		}
		Item(sb, IsaClient.Songs.Instruments.Item(lead), new Rectangle((int)c.X - (int)(radius * 0.5f), (int)c.Y - (int)(radius * 0.5f), (int)radius, (int)radius), Color.White * alpha, 1.5f);
	}
}
