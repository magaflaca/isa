using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IsaClient.Core;
using IsaClient.Menu;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;

namespace IsaClient.Songs;

public static class SongFileDialog
{
	private static List<Song> _songs;

	private static string _source;

	private static string _audio;

	private static readonly HashSet<Song> _kept = new HashSet<Song>();

	private static float _scroll;

	private static ConvertOptions _options;

	public static bool IsOpen => _songs != null || _audio != null;

	public static void Open(List<Song> songs, string source)
	{
		Close();
		IsaClient.Sharing.FileShareDialog.Close();
		_songs = songs;
		_source = source;
		_scroll = 0f;
		SoundEngine.PlaySound(10);
	}

	public static void OpenAudio(string path)
	{
		Close();
		IsaClient.Sharing.FileShareDialog.Close();
		_audio = path;
		_options = HubSongsOptions.Current.Copy();
		_options.Title = Path.GetFileNameWithoutExtension(path);
		SoundEngine.PlaySound(10);
	}

	public static void Close()
	{
		if (_songs != null && _songs.Any(s => ReferenceEquals(s, SongPlayer.Song)) && SongPlayer.Entry == null)
		{
			SongPlayer.Stop();
		}
		_songs = null;
		_audio = null;
		_kept.Clear();
	}

	private static bool Kept(Song song) => _kept.Contains(song);

	public static void Draw(SpriteBatch sb, int screenW, int screenH)
	{
		if (_audio != null)
		{
			DrawAudio(sb, screenW, screenH);
		}
		else if (_songs != null)
		{
			DrawSongs(sb, screenW, screenH);
		}
		UiKit.EndFrame();
		if (Main.keyState.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.Escape))
		{
			Close();
		}
	}

	private static Rectangle Frame(SpriteBatch sb, int screenW, int screenH, int width, int height, string title)
	{
		width = Math.Min(width, screenW - 32);
		height = Math.Min(height, screenH - 32);
		Rectangle panel = new Rectangle((screenW - width) / 2, (screenH - height) / 2, width, height);
		UiKit.Panel(sb, panel, new Color(33, 43, 79) * 0.97f);
		Utils.DrawBorderStringBig(sb, IsaClient.Languages.L10n.T(title), new Vector2(panel.Center.X, panel.Y + 28), new Color(255, 231, 69), 0.5f, 0.5f, 0.5f);
		return panel;
	}

	private static void DrawSongs(SpriteBatch sb, int screenW, int screenH)
	{
		const int rowH = 64;
		int visible = Math.Min(_songs.Count, 4);
		Rectangle panel = Frame(sb, screenW, screenH, 640, 150 + visible * (rowH + 6) + 50, (_songs.Count == 1) ? "Song" : "Songs");
		UiKit.Text(sb, "[c/9AA7BE:" + IsaClient.Languages.L10n.F("From {0}", _source) + "]", panel.Center.X, panel.Y + 56, Color.White, 0.72f, panel.Width - 48, centered: true);
		Rectangle list = new Rectangle(panel.X + 20, panel.Y + 74, panel.Width - 40, visible * (rowH + 6));
		float content = _songs.Count * (rowH + 6);
		if (list.Contains(UiKit.Mouse) && PlayerInput_Scroll() != 0)
		{
			_scroll = MathHelper.Clamp(_scroll - PlayerInput_Scroll() * 0.4f, 0f, Math.Max(0f, content - list.Height));
		}
		int y = list.Y - (int)_scroll;
		foreach (Song song in _songs)
		{
			Rectangle row = new Rectangle(list.X, y, list.Width, rowH);
			y += rowH + 6;
			if (row.Bottom <= list.Y || row.Y >= list.Bottom)
			{
				continue;
			}
			Utils.DrawInvBG(sb, row, new Color(24, 30, 60) * 0.95f);
			Rectangle art = new Rectangle(row.X + 8, row.Y + 8, rowH - 16, rowH - 16);
			SongArt.Disc(sb, song, art, SongPlayer.IsCurrent(song) ? (float)Main.GlobalTimeWrappedHourly : 0f);
			int textX = art.Right + 12;
			int buttons = 3 * 92 + 16;
			UiKit.Text(sb, Safe(song.Title), textX, row.Y + 18, Color.White, 0.85f, row.Right - buttons - textX);
			string info = Song.Time(song.DurationMs) + "  ·  " + IsaClient.Languages.L10n.F("{0} tracks", song.Tracks.Count) + (string.IsNullOrWhiteSpace(song.Author) ? "" : ("  ·  " + Safe(song.Author)));
			UiKit.Text(sb, "[c/9AA7BE:" + info + "]", textX, row.Y + 40, Color.White, 0.7f, row.Right - buttons - textX);
			SongArt.Roll(sb, song, new Rectangle(textX, row.Bottom - 10, row.Right - buttons - textX - 8, 6), 0, Math.Max(1, song.LengthTicks), SongPlayer.IsCurrent(song) ? SongPlayer.Position : -1);
			int bx = row.Right - buttons + 8;
			bool playing = SongPlayer.IsCurrent(song);
			if (UiKit.Button(sb, new Rectangle(bx, row.Y + 14, 86, 36), playing ? "Stop" : "Listen", playing ? UiKit.Red : UiKit.Blue, true, "Plays it only for you."))
			{
				if (playing)
				{
					SongPlayer.Stop();
				}
				else
				{
					SongPlayer.Play(song);
				}
			}
			bx += 92;
			if (UiKit.Button(sb, new Rectangle(bx, row.Y + 14, 86, 36), Kept(song) ? "Kept" : "Keep", UiKit.Green, !Kept(song), "Adds it to your songs (Experimental > Songs)."))
			{
				Keep(song);
			}
			bx += 92;
			if (UiKit.Button(sb, new Rectangle(bx, row.Y + 14, 86, 36), "Edit", UiKit.Purple, true, "Opens it in the Song Studio (it's kept in your songs)."))
			{
				SongEntry entry = Keep(song);
				Close();
				SongStudio.Open(entry);
				return;
			}
		}
		int by = panel.Bottom - 54;
		int bw = (panel.Width - 48 - 10) / 2;
		if (_songs.Count > 1)
		{
			if (UiKit.Button(sb, new Rectangle(panel.X + 24, by, bw, 38), IsaClient.Languages.L10n.F("Keep all ({0})", _songs.Count), UiKit.Green, _songs.Any(s => !Kept(s))))
			{
				foreach (Song s in _songs)
				{
					Keep(s);
				}
			}
		}
		else if (UiKit.Button(sb, new Rectangle(panel.X + 24, by, bw, 38), "Send in chat", UiKit.Purple, !Main.gameMenu, "Sends this song in the chat."))
		{
			Song s = _songs[0];
			Close();
			SongFiles.SendInChat(s);
			return;
		}
		if (UiKit.Button(sb, new Rectangle(panel.X + 34 + bw, by, bw, 38), "Close", UiKit.Red))
		{
			Close();
		}
	}

	private static int PlayerInput_Scroll()
	{
		int wheel = Terraria.GameInput.PlayerInput.ScrollWheelDeltaForUI;
		Terraria.GameInput.PlayerInput.ScrollWheelDeltaForUI = 0;
		return wheel;
	}

	private static SongEntry Keep(Song song)
	{
		if (_kept.Contains(song))
		{
			return SongLibrary.All.FirstOrDefault(e => ReferenceEquals(e.Song, song));
		}
		_kept.Add(song);
		SongEntry entry = SongLibrary.Add(song);
		ClientChat.Info(IsaClient.Languages.L10n.F("Added \"{0}\" to your songs.", song.Title));
		return entry;
	}

	private static string Safe(string text) => (text ?? "").Replace("[", "(").Replace("]", ")");

	private static void DrawAudio(SpriteBatch sb, int screenW, int screenH)
	{
		Rectangle panel = Frame(sb, screenW, screenH, 560, 360, "Turn into a song");
		Rectangle icon = new Rectangle(panel.X + 24, panel.Y + 56, 64, 64);
		Utils.DrawInvBG(sb, icon, new Color(20, 26, 50) * 0.9f);
		SongArt.Item(sb, 508, new Rectangle(icon.X + 12, icon.Y + 12, 40, 40), Color.White);
		float textX = icon.Right + 16;
		float textW = panel.Right - 20 - textX;
		UiKit.Text(sb, Safe(Path.GetFileName(_audio)), textX, icon.Y + 18, Color.White, 0.9f, textW);
		UiKit.Text(sb, "[c/9AA7BE:" + IsaClient.Languages.L10n.T("IsaClient listens to it and writes the notes it hears for the Terraria instruments.") + "]", textX, icon.Y + 44, Color.White, 0.68f, textW);
		int y = icon.Bottom + 16;
		int w = panel.Width - 48;
		if (UiKit.Button(sb, new Rectangle(panel.X + 24, y, w, 34), IsaClient.Languages.L10n.T("Style") + ": " + IsaClient.Languages.L10n.T(ConvertOptions.StyleNames[(int)_options.Style]), UiKit.Blue, true, ConvertOptions.StyleTips[(int)_options.Style]))
		{
			_options.Style = (ConvertStyle)(((int)_options.Style + 1) % ConvertOptions.StyleNames.Length);
		}
		y += 40;
		if (UiKit.Button(sb, new Rectangle(panel.X + 24, y, w, 34), IsaClient.Languages.L10n.T("Detail") + ": " + IsaClient.Languages.L10n.T(ConvertOptions.DetailNames[_options.Detail]), UiKit.Blue, true, "How many of the softer notes it keeps."))
		{
			_options.Detail = (_options.Detail + 1) % 3;
		}
		y += 40;
		if (UiKit.Button(sb, new Rectangle(panel.X + 24, y, w, 34), IsaClient.Languages.L10n.T(ConvertOptions.DrumNames[_options.DrumMode]), UiKit.Blue, true, "Drums are added when the song has a beat."))
		{
			_options.DrumMode = (_options.DrumMode + 1) % 3;
		}
		int by = panel.Bottom - 54;
		int bw = (w - 10) / 2;
		if (UiKit.Button(sb, new Rectangle(panel.X + 24, by, bw, 38), "Convert", UiKit.Green))
		{
			SongConvert.Start(_audio, _options, _options.Title);
			ClientChat.Info("Converting: follow it in Experimental > Songs > Convert.");
			Close();
			return;
		}
		if (UiKit.Button(sb, new Rectangle(panel.X + 34 + bw, by, bw, 38), "Close", UiKit.Red))
		{
			Close();
		}
	}
}
