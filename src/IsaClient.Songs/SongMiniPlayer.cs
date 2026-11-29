using System;
using IsaClient.Core;
using IsaClient.Games;
using IsaClient.Music;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;

namespace IsaClient.Songs;

public static class SongMiniPlayer
{
	[Setting("SongMiniPlayer")]
	public static bool Visible = true;

	private static readonly GameOverlay.Panel _panel = new GameOverlay.Panel { Layer = "songs:mini" };

	private static bool _registered;

	private static bool _seeking;

	private const int Width = 340;

	private const int Height = 108;

	public static void Ensure()
	{
		if (_registered)
		{
			return;
		}
		_registered = true;
		MusicPlayerWindow.AddSurface(new MusicPlayerWindow.FloatingSurface
		{
			Layer = _panel.Layer,
			Shown = () => Visible && SongPlayer.Playing && !SongStudio.IsOpen && !Main.gameMenu && !IsaClient.Games.TetrisArt.OwnsMusic,
			ScreenRect = () => _panel.ScreenRect,
			Draw = Draw
		});
	}

	private static void Draw(SpriteBatch sb, int screenW, int screenH)
	{
		Song song = SongPlayer.Song;
		if (song == null)
		{
			return;
		}
		if (_panel.Position == null)
		{
			_panel.Position = new Vector2(screenW - Width - 20, screenH - Height - 260);
		}
		Rectangle r = GameOverlay.Place(_panel, Width, Height, screenW, screenH, 0);
		MusicDrawing.Box(sb, r, MusicPlayerWindow.BackColor * 0.96f);
		SongArt.Disc(sb, song, new Rectangle(r.X + 10, r.Y + 10, 60, 60), SongPlayer.Paused ? 0f : (float)Main.GlobalTimeWrappedHourly);
		float textX = r.X + 80;
		float textW = r.Right - textX - 52;
		MusicDrawing.RawText(sb, (song.Title ?? "").Replace("[", "(").Replace("]", ")"), textX, r.Y + 12, Color.White, 0.85f, textW);
		string status = IsaClient.Languages.L10n.T(SongPlayer.Paused ? "Paused" : "Playing") + (SongPerformer.Active ? ("  ·  " + IsaClient.Languages.L10n.T("everyone hears it")) : "");
		MusicDrawing.RawText(sb, status, textX, r.Y + 34, MusicPlayerWindow.MutedColor, 0.68f, textW);
		Main.instance.LoadItem(Instruments.Item(SongInstrument.Harp));
		if (MusicDrawing.BareIcon(sb, "songmini:studio", new Rectangle(r.Right - 44, r.Y + 9, 20, 20), Terraria.GameContent.TextureAssets.Item[Instruments.Item(SongInstrument.Harp)].Value, null, "Open it in the Song Studio", Color.White))
		{
			if (SongPlayer.Entry != null)
			{
				SongStudio.Open(SongPlayer.Entry);
			}
			else
			{
				SongStudio.New();
			}
			return;
		}
		if (MusicDrawing.BareIcon(sb, "songmini:close", new Rectangle(r.Right - 22, r.Y + 10, 15, 16), MusicDrawing.Tex("Images/MapDeath"), null, "Stop the song", Color.White))
		{
			SongPlayer.Stop();
			return;
		}
		int cx = (int)textX;
		int cy = r.Y + 52;
		const int size = 24;
		Texture2D playPause = MusicDrawing.Tex("Images/UI/IconPlayPause");
		if (MusicDrawing.IconButton(sb, "songmini:shuffle", new Rectangle(cx, cy, size, size), MusicDrawing.Tex("Images/UI/CharCreation/Randomize"), null, SongPlayer.Shuffle ? "Shuffle: on" : "Shuffle: off", SongPlayer.Shuffle))
		{
			SongPlayer.Shuffle = !SongPlayer.Shuffle;
			ClientSettings.Save();
		}
		cx += size + 4;
		if (MusicDrawing.IconButton(sb, "songmini:prev", new Rectangle(cx, cy, size, size), MusicDrawing.Tex("Images/UI/IconPrev"), null, "Previous song"))
		{
			SongPlayer.Next(forward: false);
		}
		cx += size + 4;
		if (MusicDrawing.IconButton(sb, "songmini:play", new Rectangle(cx, cy, size, size), playPause, new Rectangle(0, SongPlayer.Paused ? 0 : 16, 16, 16), SongPlayer.Paused ? "Play" : "Pause", active: !SongPlayer.Paused))
		{
			SongPlayer.TogglePause();
		}
		cx += size + 4;
		if (MusicDrawing.IconButton(sb, "songmini:next", new Rectangle(cx, cy, size, size), MusicDrawing.Tex("Images/UI/IconNext"), null, "Next song"))
		{
			SongPlayer.Next();
		}
		cx += size + 4;
		string[] repeats = { "Repeat: off", "Repeat: this song", "Repeat: all songs" };
		Rectangle repeat = new Rectangle(cx, cy, size, size);
		if (MusicDrawing.IconButton(sb, "songmini:repeat", repeat, MusicDrawing.Tex("Images/UI/IconReset"), null, repeats[(int)SongPlayer.Repeat], SongPlayer.Repeat != SongRepeat.Off))
		{
			SongPlayer.RepeatMode = (SongPlayer.RepeatMode + 1) % 3;
			ClientSettings.Save();
		}
		if (SongPlayer.Repeat == SongRepeat.One)
		{
			MusicDrawing.Text(sb, "1", repeat.Right - 9, repeat.Bottom - 15, MusicPlayerWindow.AccentColor, 0.6f);
		}
		cx += size + 8;
		SongArt.Meters(sb, new Rectangle(cx, cy + 2, r.Right - 10 - cx, size - 4));
		Rectangle bar = new Rectangle(r.X + 10, r.Bottom - 22, Width - 20, 6);
		bool hover = MusicPlayerWindow.MouseIn(new Rectangle(bar.X, bar.Y - 5, bar.Width, bar.Height + 10));
		if (hover)
		{
			MusicDrawing.Hover("songmini:seek", "Click or drag to jump");
			if (MusicPlayerWindow.Clicked)
			{
				MusicPlayerWindow.Clicked = false;
				MusicPlayerWindow.StartSurfaceDrag();
				_seeking = true;
			}
		}
		if (_seeking)
		{
			if (!MusicPlayerWindow.MouseDown)
			{
				_seeking = false;
			}
			else
			{
				SongPlayer.Seek(MathHelper.Clamp((MusicPlayerWindow.MousePoint.X - bar.X) / (float)bar.Width, 0f, 1f) * song.LengthTicks);
			}
		}
		MusicDrawing.ProgressBar(sb, bar, SongPlayer.Progress, MusicPlayerWindow.AccentColor, hover || _seeking);
		MusicDrawing.Text(sb, Song.Time(SongPlayer.PositionMs), r.X + 10, r.Bottom - 15, MusicPlayerWindow.MutedColor, 0.6f);
		string length = Song.Time(song.DurationMs);
		MusicDrawing.Text(sb, length, r.Right - 10 - MusicDrawing.Measure(length, 0.6f), r.Bottom - 15, MusicPlayerWindow.MutedColor, 0.6f);
		GameOverlay.Drag(_panel, new Rectangle(r.X, r.Y, r.Width - 52, 46), screenW, screenH);
	}
}
