using System;
using System.Collections.Generic;
using System.Linq;
using IsaClient.Core;
using IsaClient.Songs;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;

namespace IsaClient.Hub;

public static class HubSongs
{
	private static HubTheme Theme => HubTheme.Current;

	private static readonly Color Green = new Color(56, 128, 84);

	private static readonly Color Purple = new Color(96, 82, 170);

	private static readonly Color Red = new Color(150, 58, 58);

	private static readonly Color Blue = new Color(63, 82, 151);

	private static int _tab;

	private static readonly string[] Tabs = { "Library", "Convert", "Options" };

	private static int _filter;

	private static readonly string[] Filters = { "All", "Favorites", "Mine", "Included" };

	private static string _search = "";

	private static string _source = "";

	private static string _expanded;

	private static string _renaming;

	private static string _renameText = "";

	private static string _dragging;

	private static bool _seeking;

	public static void OpenLibrary()
	{
		_tab = 0;
	}

	public static void OpenConvert()
	{
		_tab = 1;
	}

	public static int Draw(SpriteBatch sb, int x, int y, int width)
	{
		int start = y;
		SongVisuals.Ensure();
		y = NowPlaying(sb, x, y, width) + 12;
		y = TabRow(sb, x, y, width) + 12;
		switch (_tab)
		{
		case 1:
			y = Convert(sb, x, y, width);
			break;
		case 2:
			y = Options(sb, x, y, width);
			break;
		default:
			y = Library(sb, x, y, width);
			break;
		}
		return y - start;
	}

	#region Pieces

	private static int Note(SpriteBatch sb, string text, int x, int y, int width)
	{
		string[] lines = HubKit.Wrap(text, width - 28, 0.7f, 6);
		Rectangle r = new Rectangle(x, y, width, 18 + lines.Length * 18);
		HubKit.Box(sb, r, Theme.Card * HubPrefs.Opacity);
		HubKit.RawText(sb, string.Join("\n", lines), r.X + 14, r.Y + 9, Theme.Muted, 0.7f);
		return r.Bottom;
	}

	private static int Heading(SpriteBatch sb, string text, int x, int y, int count = -1)
	{
		HubKit.Text(sb, text, x, y, Theme.Muted, 0.72f);
		if (count >= 0)
		{
			HubKit.Chip(sb, count.ToString(), x + (int)HubKit.Measure(text, 0.72f) + 8, y - 2, Color.Lerp(Theme.Slot, Theme.Accent, 0.3f), Color.White, 0.66f);
		}
		return y + 22;
	}

	private static string Plain(string text) => (text ?? "").Replace("[", "(").Replace("]", ")");

	private static int TabRow(SpriteBatch sb, int x, int y, int width)
	{
		int w = Math.Max(80, Math.Min(140, (width - 170) / Tabs.Length));
		for (int i = 0; i < Tabs.Length; i++)
		{
			Rectangle r = new Rectangle(x + i * (w + 6), y, w, 32);
			bool on = _tab == i;
			string label = Tabs[i];
			if (i == 1)
			{
				int busy = SongConvert.Jobs.Count(j => j.Busy);
				if (busy > 0)
				{
					label = IsaClient.Languages.L10n.T(label) + " (" + busy + ")";
				}
			}
			if (HubKit.Button(sb, "songs:tab" + i, r, label, on ? Color.Lerp(Theme.Slot, Theme.Accent, 0.55f) : Theme.Slot, null))
			{
				_tab = i;
			}
		}
		if (HubKit.Button(sb, "songs:studio", new Rectangle(x + width - 150, y, 150, 32), "Song Studio", Purple, "Write and edit songs on a piano roll, like a music program.", true, HubIcon.Item(508)))
		{
			if (SongStudio.IsOpen)
			{
				IsaClient.Music.MusicPlayerWindow.BringSurfaceToFront("songs:studio");
			}
			else
			{
				SongStudio.New();
			}
		}
		return y + 32;
	}

	#endregion

	#region Now playing

	private static int NowPlaying(SpriteBatch sb, int x, int y, int width)
	{
		Song song = SongPlayer.Song;
		bool active = SongPlayer.Playing;
		int h = 148;
		Rectangle r = new Rectangle(x, y, width, h);
		HubKit.Box(sb, r, Color.Lerp(Theme.Card, Theme.Accent, active ? 0.1f : 0.03f) * HubPrefs.Opacity);
		Rectangle art = new Rectangle(r.X + 12, r.Y + 12, 76, 76);
		if (song != null)
		{
			SongArt.Disc(sb, song, art, active && !SongPlayer.Paused ? (float)Main.GlobalTimeWrappedHourly * 0.8f : 0f);
		}
		else
		{
			HubKit.Fill(sb, art, Color.Black * 0.25f);
			HubIcon.Item(508).Draw(sb, new Rectangle(art.X + 18, art.Y + 18, 40, 40), Color.White * 0.5f, 2f);
		}
		int tx = art.Right + 14;
		int right = r.Right - 14;
		if (song == null)
		{
			HubKit.Text(sb, "Nothing playing", tx, r.Y + 16, Color.White, 0.9f);
			HubKit.Text(sb, "Pick a song below, convert one or write your own in the Song Studio.", tx, r.Y + 40, Theme.Muted, 0.7f, right - tx);
		}
		else
		{
			int chipRoom = 0;
			if (SongPerformer.Enabled && !Main.gameMenu && Main.netMode == 1)
			{
				Rectangle chip = HubKit.Chip(sb, "Everyone hears it", right - 30, r.Y + 15, new Color(70, 130, 90), Color.White, 0.6f, alignRight: true);
				chipRoom = chip.Width + 8;
			}
			HubKit.RawText(sb, Plain(song.Title), tx, r.Y + 14, Color.White, 0.92f, right - tx - 40 - chipRoom);
			string sub = (string.IsNullOrWhiteSpace(song.Author) ? "" : (Plain(song.Author) + "  ·  ")) + IsaClient.Languages.L10n.F("{0} tracks", song.Tracks.Count) + "  ·  " + Math.Round(song.Bpm) + " BPM";
			HubKit.RawText(sb, sub, tx, r.Y + 36, Theme.Muted, 0.68f, right - tx - 10);
			SongEntry entry = SongPlayer.Entry;
			if (entry != null && HubKit.BareIcon(sb, "songs:np:fav", new Rectangle(right - 22, r.Y + 14, 20, 20), HubIcon.Texture(entry.Favorite ? "Images/UI/ButtonFavoriteActive" : "Images/UI/ButtonFavoriteInactive"), entry.Favorite ? "Favorite" : "Add to favorites", Color.White))
			{
				entry.Favorite = !entry.Favorite;
			}
		}
		Rectangle roll = new Rectangle(tx, r.Y + 58, right - tx, 26);
		if (song != null)
		{
			SongArt.Roll(sb, song, roll, 0, Math.Max(1, song.LengthTicks), active ? SongPlayer.Position : -1);
			bool hover = HubInput.In(roll);
			if (hover)
			{
				HubInput.Hover("songs:seek", "Click or drag to jump");
				if (HubInput.Clicked)
				{
					_seeking = true;
				}
			}
			if (_seeking)
			{
				if (!HubInput.Down)
				{
					_seeking = false;
				}
				else
				{
					HubInput.Consume();
					double at = MathHelper.Clamp((HubInput.Mouse.X - roll.X) / (float)roll.Width, 0f, 1f) * song.LengthTicks;
					if (!SongPlayer.Playing)
					{
						SongPlayer.Play(SongPlayer.Entry ?? new SongEntry { Song = song }, (int)at);
					}
					else
					{
						SongPlayer.Seek(at);
					}
				}
			}
			string time = Song.Time(SongPlayer.PositionMs) + " / " + Song.Time(song.DurationMs);
			HubKit.RawText(sb, time, roll.X, roll.Bottom + 4, Theme.Muted, 0.62f);
		}
		else
		{
			HubKit.Fill(sb, roll, Color.Black * 0.25f);
		}
		int by = r.Bottom - 40;
		int bx = art.X;
		bool playing = active && !SongPlayer.Paused;
		const int size = 30;
		if (HubKit.IconButton(sb, "songs:shuffle", new Rectangle(bx, by, size, size), HubIcon.Texture("Images/UI/CharCreation/Randomize"), SongPlayer.Shuffle ? "Shuffle: on" : "Shuffle: off", SongPlayer.Shuffle))
		{
			SongPlayer.Shuffle = !SongPlayer.Shuffle;
			ClientSettings.Save();
		}
		bx += size + 6;
		if (HubKit.IconButton(sb, "songs:prev", new Rectangle(bx, by, size, size), HubIcon.Texture("Images/UI/IconPrev"), "Previous song", false, song != null))
		{
			SongPlayer.Next(forward: false);
		}
		bx += size + 6;
		if (HubKit.IconButton(sb, "songs:play", new Rectangle(bx, by - 4, size + 8, size + 8), HubIcon.Texture("Images/UI/IconPlayPause", new Rectangle(0, playing ? 16 : 0, 16, 16)), playing ? "Pause" : "Play", playing, song != null))
		{
			SongPlayer.TogglePause();
		}
		bx += size + 14;
		Rectangle stop = new Rectangle(bx, by, size, size);
		if (HubKit.Button(sb, "songs:stop", stop, "", Theme.Card, "Stop", active))
		{
			SongPlayer.Stop();
		}
		SongArt.StopGlyph(sb, new Rectangle(stop.X + 7, stop.Y + 7, 16, 16), SongArt.IconGreen * (active ? 1f : 0.4f));
		bx += size + 6;
		if (HubKit.IconButton(sb, "songs:next", new Rectangle(bx, by, size, size), HubIcon.Texture("Images/UI/IconNext"), "Next song", false, song != null))
		{
			SongPlayer.Next();
		}
		bx += size + 6;
		string[] repeats = { "Repeat: off", "Repeat: this song", "Repeat: all songs" };
		Rectangle repeat = new Rectangle(bx, by, size, size);
		if (HubKit.IconButton(sb, "songs:repeat", repeat, HubIcon.Texture("Images/UI/IconReset"), repeats[(int)SongPlayer.Repeat], SongPlayer.Repeat != SongRepeat.Off))
		{
			SongPlayer.RepeatMode = (SongPlayer.RepeatMode + 1) % 3;
			ClientSettings.Save();
		}
		if (SongPlayer.Repeat == SongRepeat.One)
		{
			HubKit.Text(sb, "1", repeat.Right - 9, repeat.Bottom - 15, Theme.Accent, 0.6f);
		}
		bx += size + 6;
		bx += 6;
		int meterW = Math.Max(0, right - bx - 150);
		if (meterW > 80)
		{
			SongArt.Meters(sb, new Rectangle(bx, by, meterW, 30));
			bx += meterW + 10;
		}
		Rectangle vol = new Rectangle(right - 130, by + 9, 130, 14);
		HubKit.Text(sb, "Volume", vol.X, vol.Y - 16, Theme.Muted, 0.58f);
		float? v = HubKit.Slider(sb, "songs:volume", vol, SongPlayer.Volume, true, ref _dragging);
		if (v.HasValue)
		{
			SongPlayer.Volume = v.Value;
		}
		return r.Bottom;
	}

	#endregion

	#region Library

	private static IEnumerable<SongEntry> Filtered()
	{
		IEnumerable<SongEntry> list = SongLibrary.All;
		switch (_filter)
		{
		case 1:
			list = list.Where(e => e.Favorite);
			break;
		case 2:
			list = list.Where(e => !e.BuiltIn);
			break;
		case 3:
			list = list.Where(e => e.BuiltIn);
			break;
		}
		string q = (_search ?? "").Trim();
		if (q.Length > 0)
		{
			list = list.Where(e => (e.Song.Title ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || (e.Song.Author ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
		}
		List<SongEntry> ordered = SongLibrary.Sort(list).ToList();
		return ordered.Where(e => e.Favorite).Concat(ordered.Where(e => !e.Favorite));
	}

	private static int Library(SpriteBatch sb, int x, int y, int width)
	{
		int bw = 112;
		int fieldW = Math.Max(160, width - bw * 3 - 18);
		_search = HubKit.Field(sb, "songs:search", new Rectangle(x, y, fieldW, 32), _search, "Search your songs...", 60, HubIcon.Item(508));
		int bx = x + fieldW + 6;
		if (HubKit.Button(sb, "songs:new", new Rectangle(bx, y, bw, 32), "New song", Green, "Opens an empty song in the Song Studio."))
		{
			SongStudio.New();
		}
		bx += bw + 6;
		if (HubKit.Button(sb, "songs:import", new Rectangle(bx, y, bw, 32), "Open file", Blue, "Songs (.isasong, .json), MIDI or audio files. You can also drop them on the game."))
		{
			SongFiles.Import();
		}
		bx += bw + 6;
		if (HubKit.Button(sb, "songs:paste", new Rectangle(bx, y, bw, 32), "Paste", Theme.Slot, "A song, a song file or a link from your clipboard."))
		{
			SongFiles.Paste();
		}
		y += 40;
		int fx = x;
		for (int i = 0; i < Filters.Length; i++)
		{
			int w = (int)HubKit.Measure(Filters[i], 0.7f) + 26;
			if (HubKit.Button(sb, "songs:filter" + i, new Rectangle(fx, y, w, 24), Filters[i], _filter == i ? Color.Lerp(Theme.Slot, Theme.Accent, 0.5f) : Theme.Card, null))
			{
				_filter = i;
			}
			fx += w + 6;
		}
		if (HubKit.Button(sb, "songs:folder", new Rectangle(x + width - 96, y, 96, 24), "Folder", Theme.Slot, "Opens IsaClient/Songs."))
		{
			try
			{
				System.IO.Directory.CreateDirectory(SongLibrary.Folder);
				System.Diagnostics.Process.Start(SongLibrary.Folder);
			}
			catch (Exception ex)
			{
				ClientLog.LogException(ex);
			}
		}
		if (HubKit.Button(sb, "songs:exportall", new Rectangle(x + width - 200, y, 98, 24), "Export all", Theme.Slot, "Saves the songs shown here in one file."))
		{
			List<Song> shown = Filtered().Select(e => e.Song).ToList();
			SongFiles.Export(shown, "IsaClient songs");
		}
		y += 32;
		List<SongEntry> list = Filtered().ToList();
		if (list.Count == 0)
		{
			return Note(sb, (_search ?? "").Trim().Length > 0 ? "No song has that name." : "No songs here yet.", x, y, width);
		}
		foreach (SongEntry entry in list)
		{
			y = Row(sb, entry, x, y, width) + 6;
		}
		return y;
	}

	private static int Row(SpriteBatch sb, SongEntry entry, int x, int y, int width)
	{
		Song song = entry.Song;
		string id = "songs:row:" + entry.Id.GetHashCode();
		bool expanded = _expanded == entry.Id;
		bool current = ReferenceEquals(SongPlayer.Song, song) && SongPlayer.Playing;
		int h = expanded ? 96 : 56;
		Rectangle r = new Rectangle(x, y, width, h);
		Color back = current ? Color.Lerp(Theme.Card, Theme.Accent, 0.2f) : Theme.Card;
		HubKit.Box(sb, r, back * HubPrefs.Opacity);
		Rectangle art = new Rectangle(r.X + 8, r.Y + 8, 40, 40);
		SongArt.Disc(sb, song, art, current && !SongPlayer.Paused ? (float)Main.GlobalTimeWrappedHourly : 0f);
		int tx = art.Right + 12;
		int buttonsW = 3 * 74 + 34 + 12;
		int textW = r.Right - buttonsW - tx;
		if (_renaming == entry.Id)
		{
			_renameText = HubKit.Field(sb, "songs:rename", new Rectangle(tx, r.Y + 8, Math.Max(120, textW), 26), _renameText, "Song name", 60, default, false, false);
			if (HubInput.Focus != "songs:rename" || Main.inputTextEnter)
			{
				if (!string.IsNullOrWhiteSpace(_renameText))
				{
					SongLibrary.Rename(entry, _renameText);
				}
				_renaming = null;
			}
		}
		else
		{
			HubKit.RawText(sb, Plain(song.Title), tx, r.Y + 9, Color.White, 0.8f, textW);
		}
		string info = Song.Time(song.DurationMs) + "  ·  " + (string.IsNullOrWhiteSpace(song.Author) ? (entry.BuiltIn ? IsaClient.Languages.L10n.T("Included") : IsaClient.Languages.L10n.T("Yours")) : Plain(song.Author));
		HubKit.RawText(sb, info, tx, r.Y + 30, Theme.Muted, 0.64f, Math.Max(40, textW - 80));
		int iconsX = tx + Math.Min((int)HubKit.Measure(info, 0.64f) + 10, Math.Max(40, textW - 78));
		SongArt.Instruments(sb, song, iconsX, r.Y + 29, 16);
		int bx = r.Right - 8;
		if (HubKit.BareIcon(sb, id + ":fav", new Rectangle(bx - 24, r.Y + 17, 22, 22), HubIcon.Texture(entry.Favorite ? "Images/UI/ButtonFavoriteActive" : "Images/UI/ButtonFavoriteInactive"), entry.Favorite ? "Favorite" : "Add to favorites", Color.White))
		{
			entry.Favorite = !entry.Favorite;
		}
		bx -= 34;
		Rectangle more = new Rectangle(bx - 70, r.Y + 13, 70, 30);
		if (HubKit.Button(sb, id + ":more", more, expanded ? "Less" : "More", Theme.Slot, null))
		{
			_expanded = expanded ? null : entry.Id;
		}
		bx = more.X - 4;
		Rectangle edit = new Rectangle(bx - 70, r.Y + 13, 70, 30);
		if (HubKit.Button(sb, id + ":edit", edit, "Edit", Purple, entry.BuiltIn ? "Opens a copy of it in the Song Studio." : "Opens it in the Song Studio."))
		{
			SongStudio.Open(entry);
		}
		bx = edit.X - 4;
		Rectangle play = new Rectangle(bx - 70, r.Y + 13, 70, 30);
		if (HubKit.Button(sb, id + ":play", play, current ? "Stop" : "Play", current ? Red : Green, current ? null : "Plays it for you (and for everyone with Perform for Everyone on)."))
		{
			if (current)
			{
				SongPlayer.Stop();
			}
			else
			{
				SongPlayer.PlayQueue(Filtered(), entry);
			}
		}
		if (expanded)
		{
			Rectangle roll = new Rectangle(tx, r.Y + 52, r.Right - 12 - tx, 10);
			SongArt.Roll(sb, song, roll, 0, Math.Max(1, song.LengthTicks), current ? SongPlayer.Position : -1);
			int ex = tx;
			int ey = r.Y + 66;
			void Small(string key, string label, Color color, string tip, bool enabled, Action run)
			{
				int w = (int)HubKit.Measure(label, 0.7f) + 24;
				if (HubKit.Button(sb, id + ":" + key, new Rectangle(ex, ey, w, 24), label, color, tip, enabled))
				{
					run();
				}
				ex += w + 6;
			}
			Small("send", "Send in chat", new Color(40, 110, 100), "Sends it in the chat: IsaClient players can play and keep it.", !Main.gameMenu, () => SongFiles.SendInChat(song));
			Small("export", "Export", Theme.Slot, "Saves it as a file (.isasong, .json or MIDI).", true, () => SongFiles.Export(new List<Song> { song }, song.Title));
			Small("copy", "Copy", Theme.Slot, "Copies the song as text.", true, () => SongFiles.CopyToClipboard(song));
			Small("dup", "Duplicate", Theme.Slot, "Makes a copy you can change.", true, delegate
			{
				Song copy = song.Clone();
				copy.Title = song.Title + " (copy)";
				SongLibrary.Add(copy);
			});
			if (!entry.BuiltIn)
			{
				Small("rename", "Rename", Theme.Slot, null, true, delegate
				{
					_renaming = entry.Id;
					_renameText = song.Title;
					HubInput.SetFocus("songs:rename");
				});
				Small("delete", "Delete", Red, "Deletes the file from IsaClient/Songs.", true, delegate
				{
					if (ReferenceEquals(SongPlayer.Song, song))
					{
						SongPlayer.Stop();
					}
					SongLibrary.Delete(entry);
					_expanded = null;
				});
			}
		}
		return r.Bottom;
	}

	#endregion

	#region Convert

	private static int Convert(SpriteBatch sb, int x, int y, int width)
	{
		y = Note(sb, "Turn any song into notes for the Terraria instruments: search YouTube, paste a link, or open a file from your PC (audio or MIDI). MIDI files come out exact; audio is listened to note by note, so simple pieces (piano, a single instrument) give the best result.", x, y, width) + 12;
		ConvertOptions o = HubSongsOptions.Current;
		int bw = 112;
		int fieldW = Math.Max(160, width - bw * 2 - 12);
		_source = HubKit.Field(sb, "songs:source", new Rectangle(x, y, fieldW, 32), _source, "Search words or a YouTube link...", 300, HubIcon.Item(IsaClient.Sharing.FileShare.Icon(IsaClient.Sharing.FileType.Audio)));
		bool link = SongConvert.IsLink(_source);
		bool enter = HubInput.Focus == "songs:source" && Main.inputTextEnter;
		int bx = x + fieldW + 6;
		if (HubKit.Button(sb, "songs:go", new Rectangle(bx, y, bw, 32), link ? "Convert" : "Search", Green, link ? "Converts this link." : "Searches YouTube.", (_source ?? "").Trim().Length > 0 && !SongConvert.Searching) || (enter && (_source ?? "").Trim().Length > 0))
		{
			if (link)
			{
				SongConvert.Start(_source.Trim(), o);
				_source = "";
			}
			else
			{
				SongConvert.Search(_source);
			}
		}
		bx += bw + 6;
		if (HubKit.Button(sb, "songs:file", new Rectangle(bx, y, bw, 32), "From a file", Blue, "Audio (mp3, wav, ogg, m4a, flac...) or MIDI."))
		{
			SongFiles.Import();
		}
		y += 40;
		int ow = (width - 6) / 2;
		if (HubKit.Button(sb, "songs:opt:style", new Rectangle(x, y, ow, 28), ConvertOptions.StyleNames[(int)o.Style], Theme.Slot, ConvertOptions.StyleTips[(int)o.Style] + " " + IsaClient.Languages.L10n.T("Click to change.")))
		{
			o.Style = (ConvertStyle)(((int)o.Style + 1) % ConvertOptions.StyleNames.Length);
		}
		if (HubKit.Button(sb, "songs:opt:detail", new Rectangle(x + ow + 6, y, ow, 28), ConvertOptions.DetailNames[o.Detail], Theme.Slot, "How many of the softer notes it keeps (audio only). Click to change."))
		{
			o.Detail = (o.Detail + 1) % 3;
		}
		y += 34;
		if (HubKit.Button(sb, "songs:opt:drums", new Rectangle(x, y, ow, 28), ConvertOptions.DrumNames[o.DrumMode], Theme.Slot, "Drums are added when the song has a beat. Click to change."))
		{
			o.DrumMode = (o.DrumMode + 1) % 3;
		}
		if (HubKit.Button(sb, "songs:opt:trim", new Rectangle(x + ow + 6, y, ow, 28), o.TrimSilence ? "Starts at the first note" : "Keeps the silence before", Theme.Slot, "Whether the silence at the start of the audio is kept."))
		{
			o.TrimSilence = !o.TrimSilence;
		}
		y += 38;
		List<ConvertJob> jobs = SongConvert.Jobs.ToList();
		if (jobs.Count > 0)
		{
			y = Heading(sb, "Conversions", x, y, jobs.Count);
			if (jobs.Any(j => !j.Busy) && HubKit.Button(sb, "songs:clearjobs", new Rectangle(x + width - 96, y - 26, 96, 24), "Clear", Theme.Slot, "Removes the finished ones from this list."))
			{
				SongConvert.Clear();
			}
			foreach (ConvertJob job in jobs)
			{
				y = Job(sb, job, x, y, width) + 6;
			}
			y += 6;
		}
		if (SongConvert.Searching)
		{
			y = Note(sb, IsaClient.Languages.L10n.F("Searching \"{0}\"...", SongConvert.SearchedFor), x, y, width) + 8;
		}
		else if (SongConvert.Results.Count > 0)
		{
			y = Heading(sb, IsaClient.Languages.L10n.F("Results for \"{0}\"", SongConvert.SearchedFor), x, y, SongConvert.Results.Count);
			foreach (SearchHit hit in SongConvert.Results.ToList())
			{
				Rectangle r = new Rectangle(x, y, width, 44);
				HubKit.Box(sb, r, Theme.Card * HubPrefs.Opacity);
				HubIcon.Item(IsaClient.Sharing.FileShare.Icon(IsaClient.Sharing.FileType.Audio)).Draw(sb, new Rectangle(r.X + 10, r.Y + 10, 24, 24), Color.White, 1f);
				HubKit.RawText(sb, Plain(hit.Title), r.X + 44, r.Y + 5, Color.White, 0.76f, width - 170);
				string sub = (string.IsNullOrEmpty(hit.Channel) ? "" : (Plain(hit.Channel) + "  ·  ")) + ((hit.Duration > 0) ? Song.Time(hit.Duration * 1000) : "");
				HubKit.RawText(sb, sub, r.X + 44, r.Y + 24, Theme.Muted, 0.62f, width - 170);
				if (HubKit.Button(sb, "songs:hit:" + hit.Id, new Rectangle(r.Right - 106, r.Y + 7, 96, 30), "Convert", Green, hit.Duration > 420 ? "Long videos take a while (and work best when they are one instrument)." : null))
				{
					ConvertOptions copy = o.Copy();
					copy.Author = hit.Channel;
					SongConvert.Start(hit.Url, copy, hit.Title);
				}
				y = r.Bottom + 6;
			}
		}
		return y;
	}

	private static int Job(SpriteBatch sb, ConvertJob job, int x, int y, int width)
	{
		Rectangle r = new Rectangle(x, y, width, 50);
		HubKit.Box(sb, r, Theme.Card * HubPrefs.Opacity);
		Color state = job.State switch
		{
			ConvertState.Done => new Color(120, 230, 140),
			ConvertState.Failed => new Color(240, 110, 110),
			ConvertState.Canceled => Theme.Muted,
			_ => Theme.Accent
		};
		HubIcon.Item(job.State == ConvertState.Done ? 508 : 3000).Draw(sb, new Rectangle(r.X + 10, r.Y + 12, 26, 26), Color.White * (job.Busy ? (0.6f + 0.4f * (float)Math.Sin(Main.GlobalTimeWrappedHourly * 5f)) : 1f), 1f);
		int buttons = (job.State == ConvertState.Done) ? 160 : 90;
		HubKit.RawText(sb, Plain(job.Result?.Song.Title ?? job.Title), r.X + 46, r.Y + 6, Color.White, 0.76f, width - buttons - 60);
		string stage = IsaClient.Languages.L10n.T(job.Stage) + (job.Busy ? ("  " + (int)(job.Progress * 100) + "%") : "") + ((job.Error != null) ? (": " + job.Error) : "");
		HubKit.RawText(sb, stage, r.X + 46, r.Y + 26, state, 0.62f, width - buttons - 60);
		if (job.Busy)
		{
			Rectangle track = new Rectangle(r.X + 46, r.Bottom - 6, width - buttons - 60, 3);
			HubKit.Fill(sb, track, Color.Black * 0.4f);
			HubKit.Fill(sb, new Rectangle(track.X, track.Y, (int)(track.Width * MathHelper.Clamp(job.Progress, 0f, 1f)), 3), Theme.Accent);
			if (HubKit.Button(sb, "songs:job:cancel:" + job.GetHashCode(), new Rectangle(r.Right - 86, r.Y + 10, 78, 30), "Cancel", Red, null))
			{
				job.Cancel();
			}
		}
		else if (job.State == ConvertState.Done && job.Result != null)
		{
			if (HubKit.Button(sb, "songs:job:play:" + job.GetHashCode(), new Rectangle(r.Right - 156, r.Y + 10, 72, 30), "Play", Green, null))
			{
				SongPlayer.Play(job.Result);
			}
			if (HubKit.Button(sb, "songs:job:edit:" + job.GetHashCode(), new Rectangle(r.Right - 80, r.Y + 10, 72, 30), "Edit", Purple, null))
			{
				SongStudio.Open(job.Result);
			}
		}
		return r.Bottom;
	}

	#endregion

	#region Options

	private static int Toggle(SpriteBatch sb, string id, int x, int y, int width, string title, string text, bool value, Action<bool> set, bool enabled = true)
	{
		string[] lines = HubKit.Wrap(text, width - 110, 0.66f, 4);
		int h = Math.Max(52, 30 + lines.Length * 17);
		Rectangle r = new Rectangle(x, y, width, h);
		bool hover = enabled && HubInput.In(r);
		HubKit.Box(sb, r, (hover ? Theme.CardHover : Theme.Card) * HubPrefs.Opacity);
		HubKit.Text(sb, title, r.X + 14, r.Y + 8, enabled ? Color.White : Theme.Muted, 0.8f, width - 110);
		HubKit.RawText(sb, string.Join("\n", lines), r.X + 14, r.Y + 28, Theme.Muted, 0.66f);
		Rectangle sw = new Rectangle(r.Right - 66, r.Y + (h - 26) / 2, 52, 26);
		HubKit.Switch(sb, id, sw, value, hover, enabled);
		if (hover && HubInput.Hover(id))
		{
			set(!value);
			ClientSettings.Save();
		}
		return r.Bottom;
	}

	private static int Choice(SpriteBatch sb, string id, int x, int y, int width, string title, string text, string value, Action<bool> step)
	{
		Rectangle r = new Rectangle(x, y, width, 52);
		bool hover = HubInput.In(r);
		HubKit.Box(sb, r, (hover ? Theme.CardHover : Theme.Card) * HubPrefs.Opacity);
		HubKit.Text(sb, title, r.X + 14, r.Y + 8, Color.White, 0.8f, width - 220);
		HubKit.Text(sb, text, r.X + 14, r.Y + 28, Theme.Muted, 0.66f, width - 220);
		Rectangle chip = new Rectangle(r.Right - 200, r.Y + 12, 186, 28);
		HubKit.Box(sb, chip, Theme.Slot);
		HubKit.TextCentered(sb, value, chip, Color.White, 0.72f);
		if (hover && HubInput.Hover(id, "Click: next. Right click: back."))
		{
			step(false);
			ClientSettings.Save();
		}
		if (hover && HubInput.RightClicked)
		{
			step(true);
			ClientSettings.Save();
		}
		return r.Bottom;
	}

	private static int Options(SpriteBatch sb, int x, int y, int width)
	{
		y = Heading(sb, "Who hears it", x, y);
		y = Toggle(sb, "songs:perform", x, y, width, "Perform for Everyone", "Online, every player near you hears your songs coming from your character and sees you play them, even without IsaClient. Nothing changes in your inventory: the server is told you hold each instrument on your cursor, note by note (like the paste does). Some servers may not like it.", SongPerformer.Enabled, v => SongPerformer.Enabled = v) + 6;
		y = Toggle(sb, "songs:phones", x, y, width, "Play for Phones & Consoles", "Tunes what you play for players on phones and consoles, whose game turns pitch into sound in a different way and plays high notes too low. Harp, bell and The Axe notes above F# go one octave down so they fit. Players on PC hear those notes out of tune while it's on (and so do you with Hear It Like Others Do). Guitar and drums don't change.", SongPerformer.ForPhones, v => SongPerformer.ForPhones = v) + 6;
		y += 8;
		y = Heading(sb, "Looks", x, y);
		y = Choice(sb, "songs:effect", x, y, width, "Note Effect", SongVisuals.EffectForEveryone ? "Comes out of you with every few notes: everyone around sees it." : "Comes out of you with every few notes.", SongVisuals.EffectName, back => SongVisuals.EffectIndex = (SongVisuals.EffectIndex + (back ? SongVisuals.EffectCount - 1 : 1)) % SongVisuals.EffectCount) + 6;
		y = Choice(sb, "songs:amount", x, y, width, "How Often", "How often the effect comes out on busy songs.", SongVisuals.Amounts[Math.Max(1, Math.Min(3, SongVisuals.Amount))], back => SongVisuals.Amount = (SongVisuals.Amount - 1 + (back ? 2 : 1)) % 3 + 1) + 6;
		if (SongVisuals.LocalNotes)
		{
			y = Choice(sb, "songs:colors", x, y, width, "Note Colors", "The color of the floating notes.", SongVisuals.ColorModes[Math.Max(0, Math.Min(2, SongVisuals.NoteColors))], back => SongVisuals.NoteColors = (SongVisuals.NoteColors + (back ? 2 : 1)) % 3) + 6;
		}
		y = Toggle(sb, "songs:held", x, y, width, "Show the Instrument on You", "You see the instrument of each note in your hand while a song plays. With Perform for Everyone the others see you play it.", SongVisuals.ShowInstrument, v => SongVisuals.ShowInstrument = v) + 6;
		y = Toggle(sb, "songs:mini", x, y, width, "Song Mini Player", "A small player with the notes on screen while a song plays: pause, skip or open the studio from it.", SongMiniPlayer.Visible, v => SongMiniPlayer.Visible = v) + 6;
		y += 8;
		y = Heading(sb, "Sound", x, y);
		y = Toggle(sb, "songs:asothers", x, y, width, "Hear It Like Others Do", "Your song sounds the way the server sends it to everyone: from your character, every note at the same volume and without pan. Off: you hear the full mix with each track's volume and pan.", SongPlayer.HearAsOthers, v => SongPlayer.HearAsOthers = v) + 6;
		y = Toggle(sb, "songs:quiet", x, y, width, "Quiet Game Music", "Lowers the game's music while a song plays.", SongPlayer.QuietMusic, v => SongPlayer.QuietMusic = v) + 6;
		y = Note(sb, "Commands: .song <name> plays a song, .song stop, .song next, .song alone opens this page, .studio opens the Song Studio.", x, y + 4, width);
		return y;
	}

	#endregion
}
