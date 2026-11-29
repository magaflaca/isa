using System;
using System.Collections.Generic;
using System.Linq;
using IsaClient.Core;
using IsaClient.Games;
using IsaClient.Music;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Audio;
using Terraria.GameInput;

namespace IsaClient.Songs;

public static class SongStudio
{
	private enum Drag
	{
		None,
		Move,
		Box,
		Erase,
		Velocity,
		Seek,
		Loop,
		Resize,
		Volume,
		Pan,
		Scroll
	}

	private const int HeaderH = 52;

	private const int TrackW = 214;

	private const int RulerH = 24;

	private const int KeysW = 58;

	private const int VelocityH = 64;

	private const int StatusH = 22;

	private const int OverviewH = 18;

	private static readonly GameOverlay.Panel _panel = new GameOverlay.Panel { Layer = "songs:studio" };

	private static bool _registered;

	private static bool _open;

	private static bool _focused;

	private static int _width = 1060;

	private static int _height = 640;

	public static Song Working { get; private set; }

	public static SongEntry Target { get; private set; }

	public static bool Dirty { get; private set; }

	private static int _track;

	private static double _scrollTick;

	private static float _px = 6f;

	private static float _scrollRow;

	private static int _snap = 2;

	private static readonly string[] SnapNames = { "Bar", "Beat", "1/2", "1/3", "1/4", "1/6", "1/8", "Free" };

	private static readonly HashSet<long> _selected = new HashSet<long>();

	private static Drag _drag;

	private static Point _dragFrom;

	private static double _dragTick;

	private static int _dragKey;

	private static int _moveTicks;

	private static int _moveKeys;

	private static List<SongNote> _dragNotes;

	private static Rectangle _box;

	private static double _cursor;

	private static bool _loop;

	private static int _loopStart = -1;

	private static int _loopEnd = -1;

	private static bool _follow = true;

	private static bool _record;

	private static readonly List<Song> _undo = new List<Song>();

	private static readonly List<Song> _redo = new List<Song>();

	private static List<(int Dt, int Key, int Vel)> _clipboard;

	private static SongInstrument _clipboardInstrument;

	private static KeyboardState _prevKeys;

	private static bool _prevMouse;

	private static string _title = "";

	private static int _lastKey = int.MinValue;

	private static Rectangle _grid;

	private static float _rowH = 18f;

	private static string _toast;

	private static double _toastUntil;

	public static bool IsOpen => _open;

	public static bool Focused => _open && _focused;

	private static SongTrack Track => (Working == null || Working.Tracks.Count == 0) ? null : Working.Tracks[Math.Max(0, Math.Min(Working.Tracks.Count - 1, _track))];

	private static void Ensure()
	{
		if (_registered)
		{
			return;
		}
		_registered = true;
		MusicPlayerWindow.AddSurface(new MusicPlayerWindow.FloatingSurface
		{
			Layer = _panel.Layer,
			Shown = () => _open,
			ScreenRect = () => _panel.ScreenRect,
			Draw = Draw
		});
	}

	public static void Open(SongEntry entry)
	{
		if (entry == null)
		{
			return;
		}
		if (!ConfirmLeave())
		{
			return;
		}
		Target = entry.BuiltIn ? null : entry;
		Working = entry.BuiltIn ? entry.Song.Clone() : entry.Song;
		if (entry.BuiltIn)
		{
			Working.Title = entry.Song.Title + " (my version)";
		}
		Begin();
	}

	public static void New()
	{
		if (!ConfirmLeave())
		{
			return;
		}
		Song song = new Song { Title = "New song", Bpm = 120, TicksPerBeat = 4, BeatsPerBar = 4 };
		song.Tracks.Add(new SongTrack { Name = "Melody", Instrument = SongInstrument.Harp, End = song.TicksPerBar * 8 });
		song.Tracks.Add(new SongTrack { Name = "Beat", Instrument = SongInstrument.Drums, End = song.TicksPerBar * 8 });
		Target = null;
		Working = song;
		Begin();
		Dirty = true;
	}

	private static bool ConfirmLeave()
	{
		if (!_open || !Dirty || Working == null)
		{
			return true;
		}
		Save();
		return true;
	}

	private static void Begin()
	{
		Ensure();
		_open = true;
		_focused = true;
		_track = 0;
		_scrollTick = 0;
		_cursor = 0;
		_selected.Clear();
		_undo.Clear();
		_redo.Clear();
		_title = Working.Title;
		_loop = false;
		_loopStart = _loopEnd = -1;
		Dirty = false;
		_px = Math.Max(1.5f, Math.Min(24f, 22f / Math.Max(1, Working.TicksPerBeat)));
		CenterRows();
		MusicPlayerWindow.BringSurfaceToFront(_panel.Layer);
		SoundEngine.PlaySound(10);
	}

	public static void Close()
	{
		if (!_open)
		{
			return;
		}
		if (Dirty)
		{
			Save();
		}
		if (SongPlayer.IsCurrent(Working) && SongPlayer.Entry == null)
		{
			SongPlayer.Stop();
		}
		SongPlayer.LoopStart = SongPlayer.LoopEnd = -1;
		_open = false;
		_focused = false;
		SoundEngine.PlaySound(11);
	}

	public static void Save()
	{
		if (Working == null)
		{
			return;
		}
		try
		{
			if (!string.IsNullOrWhiteSpace(_title) && _title.Trim() != Working.Title)
			{
				Working.Title = _title.Trim();
				if (Target != null)
				{
					SongLibrary.Rename(Target, Working.Title);
				}
			}
			if (Target == null)
			{
				Target = SongLibrary.Add(Working);
			}
			else
			{
				SongLibrary.Save(Target);
			}
			Dirty = false;
			Toast("Saved");
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
			ClientChat.Error("Could not save the song: " + ex.Message);
		}
	}

	private static void Toast(string text)
	{
		_toast = text;
		_toastUntil = Main.GlobalTimeWrappedHourly + 1.6;
	}

	#region Edits

	private static long Id(SongNote n) => ((long)n.Tick << 8) | (uint)(n.Key + 128);

	private static void Snapshot()
	{
		_undo.Add(Working.Clone());
		if (_undo.Count > 80)
		{
			_undo.RemoveAt(0);
		}
		_redo.Clear();
		Dirty = true;
		Working.Touch();
	}

	private static void Restore(List<Song> from, List<Song> to)
	{
		if (from.Count == 0)
		{
			return;
		}
		to.Add(Working.Clone());
		Song state = from[from.Count - 1];
		from.RemoveAt(from.Count - 1);
		Working.Tracks.Clear();
		foreach (SongTrack t in state.Tracks)
		{
			Working.Tracks.Add(t.Clone());
		}
		Working.Bpm = state.Bpm;
		Working.TicksPerBeat = state.TicksPerBeat;
		Working.BeatsPerBar = state.BeatsPerBar;
		_track = Math.Min(_track, Working.Tracks.Count - 1);
		_selected.Clear();
		Dirty = true;
		Working.Touch();
	}

	private static int SnapTicks
	{
		get
		{
			int tpb = Math.Max(1, Working.TicksPerBeat);
			return _snap switch
			{
				0 => Working.TicksPerBar,
				1 => tpb,
				2 => Math.Max(1, tpb / 2),
				3 => Math.Max(1, tpb / 3),
				4 => Math.Max(1, tpb / 4),
				5 => Math.Max(1, tpb / 6),
				6 => Math.Max(1, tpb / 8),
				_ => 1
			};
		}
	}

	private static int Snap(double tick)
	{
		int s = SnapTicks;
		return Math.Max(0, (int)Math.Floor(tick / s) * s);
	}

	private static int SnapRound(double tick)
	{
		int s = SnapTicks;
		return Math.Max(0, (int)Math.Round(tick / s) * s);
	}

	private static void AddNote(SongTrack track, int tick, int key, int velocity)
	{
		int at = track.FirstAtOrAfter(tick);
		while (at < track.Notes.Count && track.Notes[at].Tick == tick)
		{
			if (track.Notes[at].Key == key)
			{
				return;
			}
			at++;
		}
		track.Notes.Add(new SongNote(tick, key, velocity));
		track.Sort();
		track.End = Math.Max(track.End, tick + Working.TicksPerBeat);
	}

	private static void DeleteSelected()
	{
		SongTrack track = Track;
		if (track == null || _selected.Count == 0)
		{
			return;
		}
		Snapshot();
		track.Notes.RemoveAll(n => _selected.Contains(Id(n)));
		_selected.Clear();
	}

	private static void Copy(bool cut)
	{
		SongTrack track = Track;
		if (track == null || _selected.Count == 0)
		{
			return;
		}
		List<SongNote> notes = track.Notes.Where(n => _selected.Contains(Id(n))).ToList();
		int first = notes.Min(n => n.Tick);
		_clipboard = notes.Select(n => (n.Tick - first, n.Key, n.Velocity)).ToList();
		_clipboardInstrument = track.Instrument;
		Toast(IsaClient.Languages.L10n.F("Copied {0} notes", notes.Count));
		if (cut)
		{
			DeleteSelected();
		}
	}

	private static void Paste(int at)
	{
		SongTrack track = Track;
		if (track == null || _clipboard == null || _clipboard.Count == 0)
		{
			return;
		}
		Snapshot();
		_selected.Clear();
		bool sameKind = Instruments.Melodic(track.Instrument) == Instruments.Melodic(_clipboardInstrument) && (Instruments.Melodic(track.Instrument) || track.Instrument == _clipboardInstrument);
		foreach ((int dt, int key, int vel) in _clipboard)
		{
			int k = sameKind ? key : Math.Max(Instruments.LowKey(track.Instrument), Math.Min(Instruments.HighKey(track.Instrument), key));
			if (!Instruments.ValidKey(track.Instrument, k))
			{
				continue;
			}
			SongNote n = new SongNote(at + dt, k, vel);
			AddNote(track, n.Tick, n.Key, n.Velocity);
			_selected.Add(Id(n));
		}
	}

	private static void MoveSelection(int dt, int dk)
	{
		SongTrack track = Track;
		if (track == null || _selected.Count == 0)
		{
			return;
		}
		List<SongNote> moving = track.Notes.Where(n => _selected.Contains(Id(n))).ToList();
		if (moving.Any(n => n.Tick + dt < 0 || !Instruments.ValidKey(track.Instrument, n.Key + dk)))
		{
			return;
		}
		Snapshot();
		track.Notes.RemoveAll(n => _selected.Contains(Id(n)));
		_selected.Clear();
		foreach (SongNote n in moving)
		{
			SongNote m = new SongNote(n.Tick + dt, n.Key + dk, n.Velocity);
			AddNote(track, m.Tick, m.Key, m.Velocity);
			_selected.Add(Id(m));
		}
	}

	#endregion

	#region Update (keys)

	public static void Update()
	{
		if (!_open)
		{
			return;
		}
		if (Working == null)
		{
			_open = false;
			return;
		}
		bool mouse = Main.mouseLeft || Main.mouseRight;
		if (mouse && !_prevMouse && !_panel.ScreenRect.Contains(Main.mouseX, Main.mouseY) && !MusicPlayerWindow.SurfaceDragging)
		{
			_focused = false;
		}
		_prevMouse = mouse;
		KeyboardState keys = Main.keyState;
		bool typing = MusicPlayerWindow.FocusedField != null;
		bool canInput = _focused && Main.hasFocus && !Main.drawingPlayerChat && !Main.editSign && !Main.editChest && !typing;
		if (canInput)
		{
			HandleKeys(keys);
		}
		_prevKeys = keys;
		if (_follow && SongPlayer.IsCurrent(Working) && !SongPlayer.Paused && _grid.Width > 0)
		{
			double view = _grid.Width / _px;
			double at = SongPlayer.Position;
			if (at > _scrollTick + view * 0.85 || at < _scrollTick)
			{
				_scrollTick = Math.Max(0, at - view * 0.15);
			}
		}
		if (_loop && SongPlayer.IsCurrent(Working) && _loopEnd > _loopStart)
		{
			SongPlayer.LoopStart = _loopStart;
			SongPlayer.LoopEnd = _loopEnd;
		}
		else if (SongPlayer.IsCurrent(Working))
		{
			SongPlayer.LoopStart = SongPlayer.LoopEnd = -1;
		}
	}

	private static bool Pressed(KeyboardState keys, Keys key) => keys.IsKeyDown(key) && !_prevKeys.IsKeyDown(key);

	private static readonly Keys[] LowRow = { Keys.Z, Keys.S, Keys.X, Keys.D, Keys.C, Keys.V, Keys.G, Keys.B, Keys.H, Keys.N, Keys.J, Keys.M, Keys.OemComma, Keys.L, Keys.OemPeriod, Keys.OemSemicolon, Keys.OemQuestion };

	private static readonly Keys[] HighRow = { Keys.Q, Keys.D2, Keys.W, Keys.D3, Keys.E, Keys.R, Keys.D5, Keys.T, Keys.D6, Keys.Y, Keys.D7, Keys.U, Keys.I, Keys.D9, Keys.O, Keys.D0, Keys.P };

	private static readonly Keys[] NumberRow = { Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9, Keys.D0 };

	private static void HandleKeys(KeyboardState keys)
	{
		bool ctrl = keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl);
		bool shift = keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift);
		SongTrack track = Track;
		if (ctrl)
		{
			if (Pressed(keys, Keys.Z))
			{
				Restore(shift ? _redo : _undo, shift ? _undo : _redo);
			}
			else if (Pressed(keys, Keys.Y))
			{
				Restore(_redo, _undo);
			}
			else if (Pressed(keys, Keys.S))
			{
				Save();
			}
			else if (Pressed(keys, Keys.C))
			{
				Copy(cut: false);
			}
			else if (Pressed(keys, Keys.X))
			{
				Copy(cut: true);
			}
			else if (Pressed(keys, Keys.V))
			{
				Paste(Snap(_cursor));
			}
			else if (Pressed(keys, Keys.A) && track != null)
			{
				_selected.Clear();
				foreach (SongNote n in track.Notes)
				{
					_selected.Add(Id(n));
				}
			}
			else if (Pressed(keys, Keys.D) && track != null && _selected.Count > 0)
			{
				List<SongNote> sel = track.Notes.Where(n => _selected.Contains(Id(n))).ToList();
				int span = sel.Max(n => n.Tick) - sel.Min(n => n.Tick) + SnapTicks;
				Copy(cut: false);
				Paste(sel.Min(n => n.Tick) + span);
			}
			return;
		}
		if (Pressed(keys, Keys.Space))
		{
			TogglePlay();
		}
		if (Pressed(keys, Keys.Home))
		{
			_cursor = 0;
			_scrollTick = 0;
			if (SongPlayer.IsCurrent(Working))
			{
				SongPlayer.Seek(0);
			}
		}
		if (Pressed(keys, Keys.Delete) || Pressed(keys, Keys.Back))
		{
			DeleteSelected();
		}
		if (Pressed(keys, Keys.Escape))
		{
			if (_selected.Count > 0)
			{
				_selected.Clear();
			}
			else
			{
				_focused = false;
			}
		}
		if (_selected.Count > 0)
		{
			if (Pressed(keys, Keys.Up))
			{
				MoveSelection(0, shift ? 12 : 1);
			}
			if (Pressed(keys, Keys.Down))
			{
				MoveSelection(0, shift ? -12 : -1);
			}
			if (Pressed(keys, Keys.Left))
			{
				MoveSelection(-SnapTicks, 0);
			}
			if (Pressed(keys, Keys.Right))
			{
				MoveSelection(SnapTicks, 0);
			}
		}
		if (track == null)
		{
			return;
		}
		if (Instruments.Melodic(track.Instrument))
		{
			for (int i = 0; i < LowRow.Length; i++)
			{
				if (Pressed(keys, LowRow[i]))
				{
					Jam(track, Instruments.MelodicLow + i);
				}
			}
			for (int i = 0; i < HighRow.Length; i++)
			{
				if (Pressed(keys, HighRow[i]))
				{
					Jam(track, i);
				}
			}
		}
		else
		{
			int count = Instruments.KeyCount(track.Instrument);
			for (int i = 0; i < Math.Min(count, NumberRow.Length); i++)
			{
				if (Pressed(keys, NumberRow[i]))
				{
					Jam(track, i);
				}
			}
		}
	}

	private static void Jam(SongTrack track, int key)
	{
		if (!Instruments.ValidKey(track.Instrument, key))
		{
			return;
		}
		SongPlayer.PreviewNote(track.Instrument, key);
		_lastKey = key;
		if (!_record)
		{
			return;
		}
		bool live = SongPlayer.IsCurrent(Working) && !SongPlayer.Paused;
		int tick = live ? SnapRound(SongPlayer.Position) : Snap(_cursor);
		if (!live)
		{
			_cursor = tick + SnapTicks;
		}
		Snapshot();
		AddNote(track, tick, key, 100);
	}

	private static void TogglePlay()
	{
		if (SongPlayer.IsCurrent(Working))
		{
			if (SongPlayer.Paused)
			{
				SongPlayer.Resume();
			}
			else
			{
				SongPlayer.Pause();
				_cursor = SongPlayer.Position;
			}
			return;
		}
		if (Target != null)
		{
			SongPlayer.Play(Target, (int)_cursor);
		}
		else
		{
			SongPlayer.Play(Working, (int)_cursor);
		}
	}

	#endregion

	#region Drawing

	private static readonly Color Back = new Color(22, 26, 52);

	private static readonly Color Panel2 = new Color(30, 36, 70);

	private static readonly Color Gold = new Color(255, 214, 110);

	private static readonly Color Muted = new Color(150, 160, 195);

	private static void Draw(SpriteBatch sb, int screenW, int screenH)
	{
		int width = Math.Max(720, Math.Min(_width, screenW - 10));
		int height = Math.Max(440, Math.Min(_height, screenH - 10));
		Rectangle r = GameOverlay.Place(_panel, width, height, screenW, screenH, 0);
		GameOverlay.Window(sb, r, HeaderH);
		GameOverlay.Grip(sb, r);
		try
		{
			if (DrawHeader(sb, r))
			{
				return;
			}
			Rectangle body = new Rectangle(r.X + 10, r.Y + HeaderH, r.Width - 20, r.Height - HeaderH - 10 - StatusH);
			DrawTracks(sb, new Rectangle(body.X, body.Y, TrackW, body.Height));
			Rectangle main = new Rectangle(body.X + TrackW + 8, body.Y, body.Width - TrackW - 8, body.Height);
			DrawEditor(sb, main);
			DrawStatus(sb, new Rectangle(r.X + 12, r.Bottom - StatusH - 6, r.Width - 24, StatusH));
			DrawResize(sb, r);
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
		if (_focused)
		{
			PlayerInput.WritingText = true;
			Main.chatRelease = false;
		}
		if ((MusicPlayerWindow.Clicked || MusicPlayerWindow.RightClicked) && MusicPlayerWindow.MouseIn(r))
		{
			_focused = true;
		}
		GameOverlay.Drag(_panel, new Rectangle(r.X, r.Y, 300, HeaderH - 6), screenW, screenH);
	}

	private static bool Button(SpriteBatch sb, string id, Rectangle r, string label, Color color, string tip, bool enabled = true)
	{
		return MusicDrawing.TextButton(sb, "studio:" + id, r, label, color, tip, enabled);
	}

	private static bool Toggle(SpriteBatch sb, string id, Rectangle r, string label, bool on, string tip)
	{
		return MusicDrawing.TextButton(sb, "studio:" + id, r, label, on ? new Color(70, 130, 90) : Panel2, tip);
	}

	private static bool DrawHeader(SpriteBatch sb, Rectangle r)
	{
		SongArt.Disc(sb, Working, new Rectangle(r.X + 12, r.Y + 8, 36, 36), SongPlayer.IsCurrent(Working) && !SongPlayer.Paused ? (float)Main.GlobalTimeWrappedHourly : 0f);
		string before = _title;
		_title = MusicDrawing.Field(sb, "studio:title", new Rectangle(r.X + 56, r.Y + 10, 230, 30), _title, "Song name", 60, searchIcon: false);
		if (_title != before)
		{
			Dirty = true;
		}
		if (Dirty)
		{
			MusicDrawing.RawText(sb, "•", r.X + 290, r.Y + 12, Gold, 0.9f);
		}
		int x = r.X + 304;
		int y = r.Y + 11;
		bool playing = SongPlayer.IsCurrent(Working) && !SongPlayer.Paused;
		Rectangle play = new Rectangle(x, y, 34, 30);
		if (Button(sb, "play", play, "", playing ? new Color(70, 130, 90) : Panel2, playing ? "Pause (Space)" : "Play from the cursor (Space)"))
		{
			TogglePlay();
		}
		MusicDrawing.Icon(sb, MusicDrawing.Tex("Images/UI/IconPlayPause"), new Rectangle(0, playing ? 16 : 0, 16, 16), new Rectangle(play.X + 9, play.Y + 7, 16, 16), Color.White);
		x += 38;
		Rectangle stop = new Rectangle(x, y, 34, 30);
		if (Button(sb, "stop", stop, "", Panel2, "Stop and go back to the cursor"))
		{
			if (SongPlayer.IsCurrent(Working))
			{
				SongPlayer.Stop();
			}
		}
		SongArt.StopGlyph(sb, new Rectangle(stop.X + 9, stop.Y + 7, 16, 16), SongArt.IconGreen);
		x += 42;
		if (Toggle(sb, "loop", new Rectangle(x, y, 52, 30), "Loop", _loop, "Repeats the green part of the ruler (drag on the ruler to mark it)."))
		{
			_loop = !_loop;
			if (_loop && _loopEnd <= _loopStart)
			{
				_loopStart = Snap(_scrollTick);
				_loopEnd = _loopStart + Working.TicksPerBar * 4;
			}
		}
		x += 56;
		if (Toggle(sb, "follow", new Rectangle(x, y, 60, 30), "Follow", _follow, "The view follows the music while it plays."))
		{
			_follow = !_follow;
		}
		x += 64;
		if (MusicDrawing.TextButton(sb, "studio:rec", new Rectangle(x, y, 50, 30), "Rec", _record ? new Color(160, 50, 60) : Panel2, "Record: the keys you play (Z S X D C... and Q 2 W 3 E...) are written into the track. Stopped: each key goes at the cursor and moves it one step."))
		{
			_record = !_record;
		}
		x += 58;
		MusicDrawing.RawText(sb, IsaClient.Languages.L10n.T("BPM"), x, y + 6, Muted, 0.65f);
		x += 34;
		if (Button(sb, "bpm-", new Rectangle(x, y, 22, 30), "-", Panel2, "Slower (Shift: by 10)"))
		{
			Snapshot();
			Working.Bpm = Math.Max(20, Math.Round(Working.Bpm) - (Main.keyState.IsKeyDown(Keys.LeftShift) ? 10 : 1));
		}
		MusicDrawing.RawText(sb, Math.Round(Working.Bpm).ToString(), x + 26, y + 6, Color.White, 0.8f);
		if (Button(sb, "bpm+", new Rectangle(x + 58, y, 22, 30), "+", Panel2, "Faster (Shift: by 10)"))
		{
			Snapshot();
			Working.Bpm = Math.Min(400, Math.Round(Working.Bpm) + (Main.keyState.IsKeyDown(Keys.LeftShift) ? 10 : 1));
		}
		x += 88;
		if (Button(sb, "snap", new Rectangle(x, y, 74, 30), IsaClient.Languages.L10n.T("Grid") + " " + SnapNames[_snap], Panel2, "What notes snap to. Right click goes back."))
		{
			_snap = (_snap + 1) % SnapNames.Length;
		}
		if (MusicPlayerWindow.RightClicked && MusicPlayerWindow.MouseIn(new Rectangle(x, y, 74, 30)))
		{
			_snap = (_snap + SnapNames.Length - 1) % SnapNames.Length;
		}
		int right = r.Right - 12;
		if (MusicDrawing.BareIcon(sb, "studio:close", new Rectangle(right - 18, r.Y + 16, 17, 18), MusicDrawing.Tex("Images/MapDeath"), null, "Close (saves your changes)", Color.White))
		{
			Close();
			return true;
		}
		right -= 30;
		if (Button(sb, "save", new Rectangle(right - 60, y, 60, 30), "Save", Dirty ? new Color(60, 120, 80) : Panel2, "Saves it in your songs (Ctrl+S)."))
		{
			Save();
		}
		right -= 66;
		if (Button(sb, "share", new Rectangle(right - 64, y, 64, 30), "Share", new Color(90, 70, 150), "Sends this song in the chat.", !Main.gameMenu))
		{
			Save();
			SongFiles.SendInChat(Working);
		}
		right -= 70;
		if (Button(sb, "redo", new Rectangle(right - 30, y, 30, 30), ">", Panel2, "Redo (Ctrl+Y)", _redo.Count > 0))
		{
			Restore(_redo, _undo);
		}
		right -= 34;
		if (Button(sb, "undo", new Rectangle(right - 30, y, 30, 30), "<", Panel2, "Undo (Ctrl+Z)", _undo.Count > 0))
		{
			Restore(_undo, _redo);
		}
		return false;
	}

	private static void DrawTracks(SpriteBatch sb, Rectangle area)
	{
		MusicDrawing.Box(sb, area, Back * 0.9f);
		int y = area.Y + 8;
		MusicDrawing.Text(sb, "Tracks", area.X + 10, y, Muted, 0.66f);
		y += 20;
		int rowH = 50;
		int listBottom = area.Bottom - 150;
		for (int i = 0; i < Working.Tracks.Count; i++)
		{
			SongTrack t = Working.Tracks[i];
			Rectangle row = new Rectangle(area.X + 6, y, area.Width - 12, rowH);
			if (row.Bottom > listBottom)
			{
				MusicDrawing.RawText(sb, "+" + (Working.Tracks.Count - i), area.X + 12, y + 2, Muted, 0.6f);
				break;
			}
			bool selected = i == _track;
			bool hover = MusicPlayerWindow.MouseIn(row);
			Color accent = Instruments.Color(t.Instrument);
			MusicDrawing.Box(sb, row, selected ? Color.Lerp(Panel2, accent, 0.22f) : (hover ? Panel2 : Panel2 * 0.6f));
			MusicDrawing.Fill(sb, new Rectangle(row.X + 2, row.Y + 6, 3, row.Height - 12), accent * (selected ? 1f : 0.5f) * (0.5f + 0.5f * SongPlayer.InstrumentGlow[(int)t.Instrument]));
			SongArt.Item(sb, Instruments.Item(t.Instrument), new Rectangle(row.X + 9, row.Y + 7, 26, 26), Color.White, 1f);
			MusicDrawing.RawText(sb, t.Title, row.X + 40, row.Y + 5, t.Muted ? Muted : Color.White, 0.72f, row.Width - 100);
			MusicDrawing.RawText(sb, IsaClient.Languages.L10n.F("{0} notes", t.Notes.Count) + (t.Loop ? ("  ·  " + IsaClient.Languages.L10n.T("loop")) : ""), row.X + 40, row.Y + 21, Muted, 0.56f, row.Width - 100);
			Rectangle mute = new Rectangle(row.Right - 52, row.Y + 5, 22, 18);
			Rectangle solo = new Rectangle(row.Right - 27, row.Y + 5, 22, 18);
			if (MusicDrawing.TextButton(sb, "studio:m" + i, mute, "M", t.Muted ? new Color(150, 60, 60) : Back, "Mute this track"))
			{
				t.Muted = !t.Muted;
				Dirty = true;
			}
			if (MusicDrawing.TextButton(sb, "studio:s" + i, solo, "S", t.Solo ? new Color(170, 140, 50) : Back, "Solo: only the soloed tracks play"))
			{
				t.Solo = !t.Solo;
			}
			Rectangle vol = new Rectangle(row.X + 40, row.Bottom - 12, row.Width - 100, 6);
			Rectangle pan = new Rectangle(row.Right - 52, row.Bottom - 12, 47, 6);
			MusicDrawing.Fill(sb, vol, Color.Black * 0.45f);
			MusicDrawing.Fill(sb, new Rectangle(vol.X, vol.Y, (int)(vol.Width * t.Volume), vol.Height), accent * 0.85f);
			MusicDrawing.Fill(sb, pan, Color.Black * 0.45f);
			int panX = pan.X + (int)((t.Pan + 1f) / 2f * pan.Width);
			MusicDrawing.Fill(sb, new Rectangle(pan.Center.X, pan.Y, 1, pan.Height), Muted * 0.5f);
			MusicDrawing.Fill(sb, new Rectangle(panX - 2, pan.Y - 2, 4, pan.Height + 4), Color.White);
			if (MusicPlayerWindow.MouseIn(new Rectangle(vol.X, vol.Y - 4, vol.Width, vol.Height + 8)))
			{
				MusicDrawing.Hover("studio:vol" + i, IsaClient.Languages.L10n.F("Volume {0}%", (int)(t.Volume * 100)));
				if (MusicPlayerWindow.Clicked)
				{
					_drag = Drag.Volume;
					_dragKey = i;
					MusicPlayerWindow.Clicked = false;
					MusicPlayerWindow.StartSurfaceDrag();
					Snapshot();
				}
			}
			if (MusicPlayerWindow.MouseIn(new Rectangle(pan.X, pan.Y - 4, pan.Width, pan.Height + 8)))
			{
				MusicDrawing.Hover("studio:pan" + i, IsaClient.Languages.L10n.F("Pan {0} (right click centers it)", (t.Pan < -0.02f) ? "L" + (int)(-t.Pan * 100) : ((t.Pan > 0.02f) ? "R" + (int)(t.Pan * 100) : "C")));
				if (MusicPlayerWindow.Clicked)
				{
					_drag = Drag.Pan;
					_dragKey = i;
					MusicPlayerWindow.Clicked = false;
					MusicPlayerWindow.StartSurfaceDrag();
					Snapshot();
				}
				if (MusicPlayerWindow.RightClicked)
				{
					t.Pan = 0f;
					Dirty = true;
				}
			}
			if (hover && MusicPlayerWindow.Clicked)
			{
				if (_track != i)
				{
					_track = i;
					_selected.Clear();
					CenterRows();
				}
				MusicPlayerWindow.Clicked = false;
			}
			y = row.Bottom + 5;
		}
		if (_drag == Drag.Volume || _drag == Drag.Pan)
		{
			if (!MusicPlayerWindow.MouseDown || _dragKey >= Working.Tracks.Count)
			{
				_drag = Drag.None;
			}
			else
			{
				SongTrack t = Working.Tracks[_dragKey];
				Rectangle row = new Rectangle(area.X + 6, area.Y + 28 + _dragKey * (rowH + 5), area.Width - 12, rowH);
				if (_drag == Drag.Volume)
				{
					Rectangle vol = new Rectangle(row.X + 40, row.Bottom - 12, row.Width - 100, 6);
					t.Volume = MathHelper.Clamp((MusicPlayerWindow.MousePoint.X - vol.X) / (float)vol.Width, 0f, 1f);
				}
				else
				{
					Rectangle pan = new Rectangle(row.Right - 52, row.Bottom - 12, 47, 6);
					t.Pan = MathHelper.Clamp((MusicPlayerWindow.MousePoint.X - pan.X) / (float)pan.Width * 2f - 1f, -1f, 1f);
				}
				Dirty = true;
			}
		}
		int by = listBottom + 6;
		SongTrack track = Track;
		MusicDrawing.Text(sb, "Instrument", area.X + 10, by, Muted, 0.6f);
		by += 18;
		for (int i = 0; i < Instruments.All.Length; i++)
		{
			SongInstrument inst = Instruments.All[i];
			Rectangle slot = new Rectangle(area.X + 8 + i * 40, by, 36, 34);
			bool on = track != null && track.Instrument == inst;
			MusicDrawing.Box(sb, slot, on ? Color.Lerp(Panel2, Instruments.Color(inst), 0.35f) : Panel2 * 0.7f);
			SongArt.Item(sb, Instruments.Item(inst), new Rectangle(slot.X + 5, slot.Y + 4, 26, 26), Color.White * (on ? 1f : 0.65f), 1f);
			if (MusicPlayerWindow.MouseIn(slot))
			{
				MusicDrawing.Hover("studio:inst" + i, Instruments.Name(inst) + ((Instruments.Melodic(inst) ? ("  " + Instruments.KeyName(inst, Instruments.MelodicLow) + "-" + Instruments.KeyName(inst, Instruments.MelodicHigh)) : "")));
				if (MusicPlayerWindow.Clicked && track != null && !on)
				{
					MusicPlayerWindow.Clicked = false;
					ChangeInstrument(track, inst);
				}
			}
		}
		by += 42;
		int half = (area.Width - 22) / 2;
		if (MusicDrawing.TextButton(sb, "studio:addtrack", new Rectangle(area.X + 8, by, half, 26), "+ Track", new Color(60, 110, 80), "Adds a track (it starts with the instrument picked above)."))
		{
			Snapshot();
			Working.Tracks.Add(new SongTrack { Instrument = track?.Instrument ?? SongInstrument.Harp, End = Working.LengthTicks });
			_track = Working.Tracks.Count - 1;
			CenterRows();
		}
		if (MusicDrawing.TextButton(sb, "studio:deltrack", new Rectangle(area.X + 14 + half, by, half, 26), "Delete", new Color(130, 55, 55), "Deletes this track (Ctrl+Z brings it back).", Working.Tracks.Count > 1))
		{
			Snapshot();
			Working.Tracks.RemoveAt(_track);
			_track = Math.Max(0, Math.Min(_track, Working.Tracks.Count - 1));
			_selected.Clear();
			CenterRows();
		}
		by += 30;
		if (track != null)
		{
			if (MusicDrawing.TextButton(sb, "studio:looptrack", new Rectangle(area.X + 8, by, half, 26), track.Loop ? "Loops" : "Plays once", track.Loop ? new Color(70, 110, 140) : Panel2, "Loops: this track repeats until the song ends (for beats)."))
			{
				Snapshot();
				track.Loop = !track.Loop;
				if (track.Loop)
				{
					track.End = Math.Max(Working.TicksPerBar, (int)Math.Ceiling((track.LastTick + 1) / (double)Working.TicksPerBar) * Working.TicksPerBar);
				}
			}
			string[] meters = { "2/4", "3/4", "4/4", "6/8" };
			int[] beats = { 2, 3, 4, 6 };
			int at = Array.IndexOf(beats, Working.BeatsPerBar);
			if (MusicDrawing.TextButton(sb, "studio:meter", new Rectangle(area.X + 14 + half, by, half, 26), IsaClient.Languages.L10n.T("Bar") + " " + ((at >= 0) ? meters[at] : (Working.BeatsPerBar + "/4")), Panel2, "Beats in a bar (only the grid changes)."))
			{
				Snapshot();
				Working.BeatsPerBar = beats[(at + 1) % beats.Length];
			}
		}
	}

	private static void ChangeInstrument(SongTrack track, SongInstrument inst)
	{
		Snapshot();
		bool wasMelodic = Instruments.Melodic(track.Instrument);
		bool melodic = Instruments.Melodic(inst);
		if (wasMelodic && melodic)
		{
			int shift = Instruments.BaseMidi(track.Instrument) - Instruments.BaseMidi(inst);
			for (int i = 0; i < track.Notes.Count; i++)
			{
				SongNote n = track.Notes[i];
				track.Notes[i] = new SongNote(n.Tick, SongFormat.Fold(n.Key + shift), n.Velocity);
			}
		}
		else if (wasMelodic != melodic || track.Instrument != inst)
		{
			int high = Instruments.HighKey(inst);
			int low = Instruments.LowKey(inst);
			for (int i = 0; i < track.Notes.Count; i++)
			{
				SongNote n = track.Notes[i];
				int key = melodic ? SongFormat.Fold(n.Key) : ((n.Key % (high - low + 1) + (high - low + 1)) % (high - low + 1) + low);
				track.Notes[i] = new SongNote(n.Tick, key, n.Velocity);
			}
		}
		track.Instrument = inst;
		track.Sort();
		_selected.Clear();
		CenterRows();
	}

	private static void CenterRows()
	{
		SongTrack t = Track;
		if (t == null)
		{
			return;
		}
		int count = Instruments.KeyCount(t.Instrument);
		_scrollRow = 0;
		if (t.Notes.Count > 0 && _grid.Height > 0)
		{
			int visible = (int)(_grid.Height / Math.Max(10f, _rowH));
			double average = t.Notes.Average(n => Instruments.HighKey(t.Instrument) - n.Key);
			_scrollRow = (float)MathHelper.Clamp((float)(average - visible / 2.0), 0f, Math.Max(0, count - visible));
		}
	}

	private static double TickAt(int x) => _scrollTick + (x - _grid.X) / _px;

	private static int XOf(double tick) => _grid.X + (int)Math.Round((tick - _scrollTick) * _px);

	private static int KeyAt(int y, SongTrack t)
	{
		int row = (int)Math.Floor((y - _grid.Y) / _rowH + _scrollRow);
		return Instruments.HighKey(t.Instrument) - row;
	}

	private static float YOf(int key, SongTrack t) => _grid.Y + (Instruments.HighKey(t.Instrument) - key - _scrollRow) * _rowH;

	private static void DrawEditor(SpriteBatch sb, Rectangle area)
	{
		SongTrack track = Track;
		if (track == null)
		{
			return;
		}
		Rectangle ruler = new Rectangle(area.X + KeysW, area.Y, area.Width - KeysW, RulerH);
		Rectangle keys = new Rectangle(area.X, area.Y + RulerH, KeysW, area.Height - RulerH - VelocityH - OverviewH - 12);
		_grid = new Rectangle(area.X + KeysW, area.Y + RulerH, area.Width - KeysW, keys.Height);
		Rectangle velocity = new Rectangle(_grid.X, _grid.Bottom + 6, _grid.Width, VelocityH);
		int count = Instruments.KeyCount(track.Instrument);
		_rowH = Math.Max(12f, Math.Min(28f, (float)_grid.Height / count));
		float visibleRows = _grid.Height / _rowH;
		_scrollRow = MathHelper.Clamp(_scrollRow, 0f, Math.Max(0f, count - visibleRows));
		HandleWheel(area, count, visibleRows);
		DrawRuler(sb, ruler);
		DrawKeys(sb, keys, track);
		MusicPlayerWindow.BeginClip(sb, _grid);
		DrawGrid(sb, track);
		DrawNotes(sb, track);
		DrawPlayhead(sb, _grid);
		MusicPlayerWindow.EndClip(sb);
		DrawVelocity(sb, velocity, track);
		DrawOverview(sb, new Rectangle(_grid.X, velocity.Bottom + 6, _grid.Width, OverviewH));
		HandleGridMouse(track);
	}

	private static void HandleWheel(Rectangle area, int count, float visibleRows)
	{
		if (MusicPlayerWindow.WheelDelta == 0 || !MusicPlayerWindow.MouseIn(area))
		{
			return;
		}
		int wheel = MusicPlayerWindow.WheelDelta;
		MusicPlayerWindow.WheelDelta = 0;
		KeyboardState k = Main.keyState;
		bool ctrl = k.IsKeyDown(Keys.LeftControl) || k.IsKeyDown(Keys.RightControl);
		bool shift = k.IsKeyDown(Keys.LeftShift) || k.IsKeyDown(Keys.RightShift);
		if (ctrl)
		{
			double anchor = TickAt(MusicPlayerWindow.MousePoint.X);
			_px = MathHelper.Clamp(_px * (wheel > 0 ? 1.2f : 1f / 1.2f), 0.15f, 48f);
			_scrollTick = Math.Max(0, anchor - (MusicPlayerWindow.MousePoint.X - _grid.X) / _px);
		}
		else if (shift || count <= visibleRows + 0.01f || !MusicPlayerWindow.MouseIn(new Rectangle(_grid.X - KeysW, _grid.Y, _grid.Width + KeysW, _grid.Height)))
		{
			_scrollTick = Math.Max(0, _scrollTick - wheel / 120.0 * 60.0 / _px);
		}
		else
		{
			_scrollRow = MathHelper.Clamp(_scrollRow - wheel / 120f * 2f, 0f, Math.Max(0f, count - visibleRows));
		}
	}

	private static void DrawRuler(SpriteBatch sb, Rectangle ruler)
	{
		MusicDrawing.Fill(sb, ruler, Back);
		int bar = Working.TicksPerBar;
		int beat = Working.TicksPerBeat;
		double from = _scrollTick;
		double to = TickAt(ruler.Right);
		int barStep = Math.Max(1, (int)Math.Ceiling(40.0 / (bar * _px)));
		for (int b = (int)(from / bar); b * bar <= to; b++)
		{
			int x = XOf(b * bar);
			if (x < ruler.X)
			{
				continue;
			}
			MusicDrawing.Fill(sb, new Rectangle(x, ruler.Y + 10, 1, ruler.Height - 10), Muted * 0.7f);
			if (b % barStep == 0)
			{
				MusicDrawing.RawText(sb, (b + 1).ToString(), x + 3, ruler.Y + 2, Muted, 0.6f);
			}
			if (beat * _px > 8)
			{
				for (int s = 1; s < Working.BeatsPerBar; s++)
				{
					int bx = XOf(b * bar + s * beat);
					if (bx > ruler.X && bx < ruler.Right)
					{
						MusicDrawing.Fill(sb, new Rectangle(bx, ruler.Bottom - 6, 1, 6), Muted * 0.4f);
					}
				}
			}
		}
		if (_loopEnd > _loopStart)
		{
			int a = Math.Max(ruler.X, XOf(_loopStart));
			int b2 = Math.Min(ruler.Right, XOf(_loopEnd));
			if (b2 > a)
			{
				MusicDrawing.Fill(sb, new Rectangle(a, ruler.Y, b2 - a, 6), (_loop ? new Color(90, 220, 130) : Muted) * 0.75f);
			}
		}
		int cx = XOf(_cursor);
		if (cx >= ruler.X && cx <= ruler.Right)
		{
			for (int i = 0; i < 6; i++)
			{
				MusicDrawing.Fill(sb, new Rectangle(cx - 5 + i, ruler.Bottom - 7 + i, 11 - i * 2, 1), Gold);
			}
		}
		if (MusicPlayerWindow.MouseIn(ruler))
		{
			MusicDrawing.Hover("studio:ruler", "Click: move the cursor. Drag: mark the loop.");
			if (MusicPlayerWindow.Clicked)
			{
				MusicPlayerWindow.Clicked = false;
				MusicPlayerWindow.StartSurfaceDrag();
				_drag = Drag.Seek;
				_dragFrom = MusicPlayerWindow.MousePoint;
				_dragTick = Math.Max(0, TickAt(MusicPlayerWindow.MousePoint.X));
			}
		}
		if (_drag == Drag.Seek || _drag == Drag.Loop)
		{
			double now = Math.Max(0, TickAt(MusicPlayerWindow.MousePoint.X));
			if (_drag == Drag.Seek && Math.Abs(MusicPlayerWindow.MousePoint.X - _dragFrom.X) > 6)
			{
				_drag = Drag.Loop;
			}
			if (_drag == Drag.Loop)
			{
				_loopStart = SnapRound(Math.Min(_dragTick, now));
				_loopEnd = SnapRound(Math.Max(_dragTick, now));
				_loop = _loopEnd > _loopStart;
			}
			if (!MusicPlayerWindow.MouseDown)
			{
				if (_drag == Drag.Seek)
				{
					_cursor = (_snap == 7) ? _dragTick : SnapRound(_dragTick);
					if (SongPlayer.IsCurrent(Working))
					{
						SongPlayer.Seek(_cursor);
					}
				}
				_drag = Drag.None;
			}
		}
	}

	private static void DrawKeys(SpriteBatch sb, Rectangle keys, SongTrack track)
	{
		MusicDrawing.Fill(sb, keys, Back);
		MusicPlayerWindow.BeginClip(sb, keys);
		int high = Instruments.HighKey(track.Instrument);
		int low = Instruments.LowKey(track.Instrument);
		Point mouse = MusicPlayerWindow.MousePoint;
		for (int key = high; key >= low; key--)
		{
			float y = YOf(key, track);
			Rectangle row = new Rectangle(keys.X, (int)y, keys.Width, (int)Math.Ceiling(_rowH));
			if (row.Bottom < keys.Y || row.Y > keys.Bottom)
			{
				continue;
			}
			bool black = Instruments.IsBlackKey(track.Instrument, key);
			int slot = SongPlayer.Slot(track.Instrument, key);
			float glow = (slot >= 0 && slot < SongPlayer.KeyGlow.Length) ? SongPlayer.KeyGlow[slot] : ((track.Instrument == SongInstrument.Drums || track.Instrument == SongInstrument.Guitar) ? 0f : 0f);
			Color face = black ? new Color(40, 45, 72) : new Color(112, 122, 165);
			if (!Instruments.Melodic(track.Instrument))
			{
				face = (key % 2 == 0) ? new Color(48, 56, 96) : new Color(40, 46, 82);
			}
			bool hover = row.Contains(mouse) && MusicPlayerWindow.MouseIn(keys);
			face = Color.Lerp(face, Instruments.Color(track.Instrument), Math.Min(1f, glow * 0.9f + (hover ? 0.25f : 0f)));
			MusicDrawing.Fill(sb, new Rectangle(row.X, row.Y, row.Width - (black ? 16 : 0), row.Height - 1), face);
			if (!Instruments.Melodic(track.Instrument) || Instruments.IsC(track.Instrument, key) || _rowH >= 16)
			{
				string label = Instruments.KeyName(track.Instrument, key);
				Color ink = (black || !Instruments.Melodic(track.Instrument)) ? new Color(205, 212, 235) : Color.White;
				MusicDrawing.RawText(sb, label, row.X + 4, row.Y + (row.Height - 16) / 2f + 1f, ink, Math.Min(0.62f, _rowH / 26f), keys.Width - 6);
			}
			if (hover && MusicPlayerWindow.Clicked)
			{
				MusicPlayerWindow.Clicked = false;
				SongPlayer.PreviewNote(track.Instrument, key);
			}
		}
		MusicPlayerWindow.EndClip(sb);
	}

	private static void DrawGrid(SpriteBatch sb, SongTrack track)
	{
		MusicDrawing.Fill(sb, _grid, new Color(18, 21, 42));
		int high = Instruments.HighKey(track.Instrument);
		int low = Instruments.LowKey(track.Instrument);
		for (int key = high; key >= low; key--)
		{
			int y = (int)YOf(key, track);
			if (y + _rowH < _grid.Y || y > _grid.Bottom)
			{
				continue;
			}
			bool black = Instruments.IsBlackKey(track.Instrument, key);
			Color row = black ? new Color(15, 18, 36) : new Color(24, 28, 54);
			if (!Instruments.Melodic(track.Instrument))
			{
				row = (key % 2 == 0) ? new Color(24, 28, 54) : new Color(19, 22, 44);
			}
			MusicDrawing.Fill(sb, new Rectangle(_grid.X, y, _grid.Width, (int)Math.Ceiling(_rowH)), row);
			MusicDrawing.Fill(sb, new Rectangle(_grid.X, y, _grid.Width, 1), Color.Black * (Instruments.IsC(track.Instrument, key) ? 0.6f : 0.25f));
		}
		int bar = Working.TicksPerBar;
		int beat = Working.TicksPerBeat;
		int step = SnapTicks;
		double from = _scrollTick;
		double to = TickAt(_grid.Right);
		if (step * _px >= 6)
		{
			for (long t = (long)Math.Ceiling(from / step) * step; t <= to; t += step)
			{
				MusicDrawing.Fill(sb, new Rectangle(XOf(t), _grid.Y, 1, _grid.Height), new Color(34, 40, 74) * 0.6f);
			}
		}
		if (beat * _px >= 4)
		{
			for (long t = (long)Math.Ceiling(from / beat) * beat; t <= to; t += beat)
			{
				MusicDrawing.Fill(sb, new Rectangle(XOf(t), _grid.Y, 1, _grid.Height), new Color(46, 54, 98) * 0.8f);
			}
		}
		for (long t = (long)Math.Ceiling(from / bar) * bar; t <= to; t += bar)
		{
			MusicDrawing.Fill(sb, new Rectangle(XOf(t), _grid.Y, 1, _grid.Height), new Color(80, 92, 150) * 0.85f);
		}
		int end = XOf(Working.LengthTicks);
		if (end < _grid.Right)
		{
			MusicDrawing.Fill(sb, new Rectangle(Math.Max(_grid.X, end), _grid.Y, _grid.Right - Math.Max(_grid.X, end), _grid.Height), Color.Black * 0.25f);
		}
		if (_loopEnd > _loopStart && _loop)
		{
			int a = Math.Max(_grid.X, XOf(_loopStart));
			int b = Math.Min(_grid.Right, XOf(_loopEnd));
			if (b > a)
			{
				MusicDrawing.Fill(sb, new Rectangle(a, _grid.Y, b - a, _grid.Height), new Color(90, 220, 130) * 0.05f);
			}
		}
		foreach (SongTrack other in Working.Tracks)
		{
			if (ReferenceEquals(other, track) || other.Muted)
			{
				continue;
			}
			bool comparable = Instruments.Melodic(other.Instrument) == Instruments.Melodic(track.Instrument) && (Instruments.Melodic(track.Instrument) || other.Instrument == track.Instrument);
			if (!comparable)
			{
				continue;
			}
			Color ghost = Instruments.Color(other.Instrument) * 0.28f;
			for (int i = other.FirstAtOrAfter((int)Math.Floor(from)); i < other.Notes.Count && other.Notes[i].Tick <= to; i++)
			{
				SongNote n = other.Notes[i];
				int key = Instruments.Melodic(track.Instrument) ? (n.Key + Instruments.BaseMidi(other.Instrument) - Instruments.BaseMidi(track.Instrument)) : n.Key;
				if (!Instruments.ValidKey(track.Instrument, key))
				{
					continue;
				}
				int y = (int)YOf(key, track);
				int x = XOf(n.Tick);
				MusicDrawing.Fill(sb, new Rectangle(x, y + (int)(_rowH * 0.35f), Math.Max(3, NoteWidth(other, n)), Math.Max(2, (int)(_rowH * 0.3f))), ghost);
			}
		}
		if (_cursor >= from && _cursor <= to)
		{
			MusicDrawing.Fill(sb, new Rectangle(XOf(_cursor), _grid.Y, 1, _grid.Height), Gold * 0.55f);
		}
	}

	private static int NoteWidth(SongTrack track, SongNote n)
	{
		double ticks = Instruments.SoundLengthMs(track.Instrument, n.Key) / Working.TickMs;
		ticks = Math.Max(ticks, SnapTicks * 0.9);
		return (int)MathHelper.Clamp((float)(ticks * _px), 6f, 420f);
	}

	private static Rectangle NoteRect(SongTrack track, SongNote n)
	{
		int x = XOf(n.Tick);
		int y = (int)YOf(n.Key, track);
		return new Rectangle(x, y + 1, NoteWidth(track, n), Math.Max(4, (int)_rowH - 2));
	}

	private static void DrawNotes(SpriteBatch sb, SongTrack track)
	{
		Color color = Instruments.Color(track.Instrument);
		double from = TickAt(_grid.X - 420);
		double to = TickAt(_grid.Right);
		int moveDt = (_drag == Drag.Move) ? _moveTicks : 0;
		int moveDk = (_drag == Drag.Move) ? _moveKeys : 0;
		double playhead = SongPlayer.IsCurrent(Working) ? SongPlayer.Position : -1;
		for (int i = track.FirstAtOrAfter((int)Math.Max(0, Math.Floor(from))); i < track.Notes.Count && track.Notes[i].Tick <= to; i++)
		{
			SongNote n = track.Notes[i];
			bool selected = _selected.Contains(Id(n));
			if (selected && (moveDt != 0 || moveDk != 0))
			{
				n = new SongNote(n.Tick + moveDt, n.Key + moveDk, n.Velocity);
			}
			Rectangle r = NoteRect(track, n);
			float v = n.Velocity / 100f;
			bool sounding = playhead >= n.Tick && playhead < n.Tick + Math.Max(2, Instruments.SoundLengthMs(track.Instrument, n.Key) / Working.TickMs * 0.6);
			Color fill = Color.Lerp(color * 0.55f, color, v);
			if (sounding)
			{
				fill = Color.Lerp(fill, Color.White, 0.45f);
			}
			MusicDrawing.Fill(sb, r, Color.Black * 0.55f);
			MusicDrawing.Fill(sb, new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), fill);
			MusicDrawing.Fill(sb, new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, 1), Color.White * 0.35f);
			MusicDrawing.Fill(sb, new Rectangle(r.X + 1, r.Y + 1, 2, r.Height - 2), Color.White * (0.25f + 0.4f * v));
			if (selected)
			{
				MusicDrawing.Fill(sb, new Rectangle(r.X, r.Y, r.Width, 1), Gold);
				MusicDrawing.Fill(sb, new Rectangle(r.X, r.Bottom - 1, r.Width, 1), Gold);
				MusicDrawing.Fill(sb, new Rectangle(r.X, r.Y, 1, r.Height), Gold);
				MusicDrawing.Fill(sb, new Rectangle(r.Right - 1, r.Y, 1, r.Height), Gold);
			}
			if (r.Height >= 14 && r.Width >= 30 && _px > 3f)
			{
				MusicDrawing.RawText(sb, Instruments.KeyName(track.Instrument, n.Key), r.X + 5, r.Y + (r.Height - 16) / 2f + 2f, Color.White, Math.Min(0.55f, r.Height / 28f));
			}
		}
		if (_drag == Drag.Box)
		{
			MusicDrawing.Fill(sb, _box, Gold * 0.12f);
			MusicDrawing.Fill(sb, new Rectangle(_box.X, _box.Y, _box.Width, 1), Gold * 0.8f);
			MusicDrawing.Fill(sb, new Rectangle(_box.X, _box.Bottom, _box.Width, 1), Gold * 0.8f);
			MusicDrawing.Fill(sb, new Rectangle(_box.X, _box.Y, 1, _box.Height), Gold * 0.8f);
			MusicDrawing.Fill(sb, new Rectangle(_box.Right, _box.Y, 1, _box.Height), Gold * 0.8f);
		}
	}

	private static void DrawPlayhead(SpriteBatch sb, Rectangle grid)
	{
		if (!SongPlayer.IsCurrent(Working))
		{
			return;
		}
		int x = XOf(SongPlayer.Position);
		if (x < grid.X || x > grid.Right)
		{
			return;
		}
		MusicDrawing.Fill(sb, new Rectangle(x - 2, grid.Y, 5, grid.Height), Color.White * 0.1f);
		MusicDrawing.Fill(sb, new Rectangle(x, grid.Y, 1, grid.Height), Color.White * 0.9f);
	}

	private static SongNote? NoteAt(SongTrack track, Point p)
	{
		double from = TickAt(p.X - 420);
		SongNote? hit = null;
		for (int i = track.FirstAtOrAfter((int)Math.Max(0, Math.Floor(from))); i < track.Notes.Count && track.Notes[i].Tick <= TickAt(p.X); i++)
		{
			if (NoteRect(track, track.Notes[i]).Contains(p))
			{
				hit = track.Notes[i];
			}
		}
		return hit;
	}

	private static void HandleGridMouse(SongTrack track)
	{
		Point p = MusicPlayerWindow.MousePoint;
		bool over = MusicPlayerWindow.MouseIn(_grid);
		KeyboardState k = Main.keyState;
		bool shift = k.IsKeyDown(Keys.LeftShift) || k.IsKeyDown(Keys.RightShift);
		bool ctrl = k.IsKeyDown(Keys.LeftControl) || k.IsKeyDown(Keys.RightControl);
		if (over && _drag == Drag.None)
		{
			SongNote? under = NoteAt(track, p);
			int key = KeyAt(p.Y, track);
			if (under.HasValue)
			{
				SongNote u = under.Value;
				MusicDrawing.Hover("studio:note", Instruments.KeyName(track.Instrument, u.Key) + "  ·  " + IsaClient.Languages.L10n.F("bar {0}", u.Tick / Working.TicksPerBar + 1) + "  ·  " + IsaClient.Languages.L10n.F("velocity {0}", u.Velocity));
			}
			else if (Instruments.ValidKey(track.Instrument, key))
			{
				MusicDrawing.Hover("studio:grid", null);
			}
			if (MusicPlayerWindow.Clicked)
			{
				MusicPlayerWindow.Clicked = false;
				MusicPlayerWindow.StartSurfaceDrag();
				_dragFrom = p;
				if (shift && !under.HasValue)
				{
					_drag = Drag.Box;
					_box = new Rectangle(p.X, p.Y, 0, 0);
					return;
				}
				if (under.HasValue)
				{
					SongNote u = under.Value;
					if (shift)
					{
						if (!_selected.Remove(Id(u)))
						{
							_selected.Add(Id(u));
						}
						_drag = Drag.None;
						return;
					}
					if (!_selected.Contains(Id(u)))
					{
						_selected.Clear();
						_selected.Add(Id(u));
					}
					if (ctrl)
					{
						Copy(cut: false);
						Paste(track.Notes.Where(n => _selected.Contains(Id(n))).Min(n => n.Tick));
					}
					_drag = Drag.Move;
					_dragTick = u.Tick;
					_dragKey = u.Key;
					_moveTicks = 0;
					_moveKeys = 0;
					SongPlayer.PreviewNote(track.Instrument, u.Key, u.Velocity);
					_lastKey = u.Key;
					return;
				}
				if (Instruments.ValidKey(track.Instrument, key))
				{
					int tick = Snap(TickAt(p.X));
					Snapshot();
					int velocity = (_selected.Count == 1) ? track.Notes.Where(n => _selected.Contains(Id(n))).Select(n => n.Velocity).DefaultIfEmpty(100).First() : 100;
					AddNote(track, tick, key, velocity);
					SongNote made = new SongNote(tick, key, velocity);
					_selected.Clear();
					_selected.Add(Id(made));
					_drag = Drag.Move;
					_dragTick = tick;
					_dragKey = key;
					_moveTicks = 0;
					_moveKeys = 0;
					SongPlayer.PreviewNote(track.Instrument, key, velocity);
					_lastKey = key;
				}
				return;
			}
			if (MusicPlayerWindow.RightClicked)
			{
				_drag = Drag.Erase;
				Snapshot();
				EraseAt(track, p);
				return;
			}
		}
		switch (_drag)
		{
		case Drag.Move:
		{
			double tickNow = TickAt(p.X);
			int dt = (_snap == 7) ? (int)Math.Round(tickNow - TickAt(_dragFrom.X)) : (SnapRound(_dragTick + (tickNow - TickAt(_dragFrom.X))) - (int)_dragTick);
			int dk = KeyAt(p.Y, track) - KeyAt(_dragFrom.Y, track);
			List<SongNote> sel = track.Notes.Where(n => _selected.Contains(Id(n))).ToList();
			if (sel.Count > 0)
			{
				if (sel.Any(n => n.Tick + dt < 0))
				{
					dt = -sel.Min(n => n.Tick);
				}
				int maxKey = sel.Max(n => n.Key);
				int minKey = sel.Min(n => n.Key);
				dk = Math.Max(Instruments.LowKey(track.Instrument) - minKey, Math.Min(Instruments.HighKey(track.Instrument) - maxKey, dk));
			}
			if (dk != _moveKeys && sel.Count > 0)
			{
				int preview = _dragKey + dk;
				if (Instruments.ValidKey(track.Instrument, preview) && preview != _lastKey)
				{
					SongPlayer.PreviewNote(track.Instrument, preview, 80);
					_lastKey = preview;
				}
			}
			_moveTicks = dt;
			_moveKeys = dk;
			if (!MusicPlayerWindow.MouseDown)
			{
				_drag = Drag.None;
				if ((dt != 0 || dk != 0) && sel.Count > 0)
				{
					Snapshot();
					track.Notes.RemoveAll(n => _selected.Contains(Id(n)));
					_selected.Clear();
					foreach (SongNote n in sel)
					{
						SongNote m = new SongNote(n.Tick + dt, n.Key + dk, n.Velocity);
						AddNote(track, m.Tick, m.Key, m.Velocity);
						_selected.Add(Id(m));
					}
				}
				_moveTicks = _moveKeys = 0;
			}
			break;
		}
		case Drag.Box:
		{
			_box = new Rectangle(Math.Min(_dragFrom.X, p.X), Math.Min(_dragFrom.Y, p.Y), Math.Abs(p.X - _dragFrom.X), Math.Abs(p.Y - _dragFrom.Y));
			if (!MusicPlayerWindow.MouseDown)
			{
				_drag = Drag.None;
				foreach (SongNote n in track.Notes)
				{
					if (NoteRect(track, n).Intersects(_box))
					{
						_selected.Add(Id(n));
					}
				}
			}
			break;
		}
		case Drag.Erase:
			if (MusicPlayerWindow.RightDown)
			{
				EraseAt(track, p);
			}
			else
			{
				_drag = Drag.None;
			}
			break;
		}
	}

	private static void EraseAt(SongTrack track, Point p)
	{
		SongNote? under = NoteAt(track, p);
		if (under.HasValue)
		{
			SongNote u = under.Value;
			track.Notes.RemoveAll(n => n.Tick == u.Tick && n.Key == u.Key);
			_selected.Remove(Id(u));
			Dirty = true;
			Working.Touch();
		}
	}

	private static void DrawVelocity(SpriteBatch sb, Rectangle area, SongTrack track)
	{
		MusicDrawing.Fill(sb, area, new Color(16, 19, 38));
		MusicDrawing.Fill(sb, new Rectangle(area.X - KeysW, area.Y, KeysW - 4, area.Height), Back);
		MusicDrawing.Text(sb, "Velocity", area.X - KeysW + 4, area.Y + 4, Muted, 0.55f);
		for (int v = 1; v < 4; v++)
		{
			MusicDrawing.Fill(sb, new Rectangle(area.X, area.Bottom - area.Height * v / 4, area.Width, 1), Color.White * 0.05f);
		}
		MusicPlayerWindow.BeginClip(sb, area);
		Color color = Instruments.Color(track.Instrument);
		double from = TickAt(area.X);
		double to = TickAt(area.Right);
		for (int i = track.FirstAtOrAfter((int)Math.Max(0, Math.Floor(from))); i < track.Notes.Count && track.Notes[i].Tick <= to; i++)
		{
			SongNote n = track.Notes[i];
			int x = XOf(n.Tick);
			int h = (int)((area.Height - 6) * n.Velocity / 100f);
			bool selected = _selected.Contains(Id(n));
			Color c = selected ? Gold : color;
			MusicDrawing.Fill(sb, new Rectangle(x, area.Bottom - 2 - h, Math.Max(2, Math.Min(6, (int)(_px * SnapTicks * 0.6f))), h), c * 0.85f);
			MusicDrawing.Fill(sb, new Rectangle(x - 1, area.Bottom - 4 - h, Math.Max(4, Math.Min(8, (int)(_px * SnapTicks * 0.6f) + 2)), 3), c);
		}
		MusicPlayerWindow.EndClip(sb);
		Point p = MusicPlayerWindow.MousePoint;
		if (MusicPlayerWindow.MouseIn(area))
		{
			MusicDrawing.Hover("studio:velocity", "Drag up or down to set how loud the notes are (selected notes all at once).");
			if (MusicPlayerWindow.Clicked)
			{
				MusicPlayerWindow.Clicked = false;
				MusicPlayerWindow.StartSurfaceDrag();
				_drag = Drag.Velocity;
				Snapshot();
			}
		}
		if (_drag == Drag.Velocity)
		{
			if (!MusicPlayerWindow.MouseDown)
			{
				_drag = Drag.None;
				return;
			}
			int value = (int)MathHelper.Clamp((area.Bottom - 2 - p.Y) / (float)(area.Height - 6) * 100f, 1f, 100f);
			double at = TickAt(p.X);
			int best = -1;
			double bestD = double.MaxValue;
			int start = track.FirstAtOrAfter((int)Math.Max(0, Math.Floor(at - 12 / _px)));
			for (int i = start; i < track.Notes.Count && track.Notes[i].Tick <= at + 12 / _px; i++)
			{
				double d = Math.Abs(track.Notes[i].Tick - at);
				if (d < bestD)
				{
					bestD = d;
					best = i;
				}
			}
			if (best < 0)
			{
				return;
			}
			int tick = track.Notes[best].Tick;
			bool group = _selected.Contains(Id(track.Notes[best]));
			for (int i = 0; i < track.Notes.Count; i++)
			{
				SongNote n = track.Notes[i];
				if ((group && _selected.Contains(Id(n))) || (!group && n.Tick == tick && n.Key == track.Notes[best].Key))
				{
					track.Notes[i] = new SongNote(n.Tick, n.Key, value);
				}
			}
			Dirty = true;
		}
	}

	private static void DrawOverview(SpriteBatch sb, Rectangle area)
	{
		MusicDrawing.Fill(sb, new Rectangle(area.X - KeysW, area.Y, KeysW - 4, area.Height), Back);
		MusicDrawing.Text(sb, "Song", area.X - KeysW + 4, area.Y + 1, Muted, 0.55f);
		double view = _grid.Width / _px;
		double total = Math.Max(Math.Max(Working.LengthTicks, Working.TicksPerBar * 4), _scrollTick + view);
		double playhead = SongPlayer.IsCurrent(Working) ? SongPlayer.Position : _cursor;
		SongArt.Roll(sb, Working, area, 0, total, playhead);
		int x0 = area.X + (int)(_scrollTick / total * area.Width);
		int w = Math.Max(8, (int)(view / total * area.Width));
		Rectangle window = new Rectangle(x0, area.Y, Math.Min(w, area.Right - x0), area.Height);
		bool hover = MusicPlayerWindow.MouseIn(area);
		MusicDrawing.Fill(sb, window, Color.White * ((hover || _drag == Drag.Scroll) ? 0.16f : 0.1f));
		MusicDrawing.Fill(sb, new Rectangle(window.X, window.Y, window.Width, 1), Gold * 0.8f);
		MusicDrawing.Fill(sb, new Rectangle(window.X, window.Bottom - 1, window.Width, 1), Gold * 0.8f);
		MusicDrawing.Fill(sb, new Rectangle(window.X, window.Y, 1, window.Height), Gold * 0.8f);
		MusicDrawing.Fill(sb, new Rectangle(window.Right - 1, window.Y, 1, window.Height), Gold * 0.8f);
		if (hover)
		{
			MusicDrawing.Hover("studio:overview", "The whole song: drag to move along it (also the mouse wheel, Ctrl+wheel to zoom).");
			if (MusicPlayerWindow.Clicked)
			{
				MusicPlayerWindow.Clicked = false;
				MusicPlayerWindow.StartSurfaceDrag();
				_drag = Drag.Scroll;
				_dragFrom = window.Contains(MusicPlayerWindow.MousePoint) ? new Point(MusicPlayerWindow.MousePoint.X - window.X, 0) : new Point(window.Width / 2, 0);
			}
		}
		if (_drag == Drag.Scroll)
		{
			if (!MusicPlayerWindow.MouseDown)
			{
				_drag = Drag.None;
			}
			else
			{
				double at = (MusicPlayerWindow.MousePoint.X - _dragFrom.X - area.X) / (double)area.Width * total;
				_scrollTick = Math.Max(0, Math.Min(Math.Max(0, total - view * 0.5), at));
			}
		}
	}

	private static void DrawStatus(SpriteBatch sb, Rectangle r)
	{
		string time = Song.Time((SongPlayer.IsCurrent(Working) ? SongPlayer.Position : _cursor) * Working.TickMs) + " / " + Song.Time(Working.DurationMs);
		MusicDrawing.RawText(sb, time, r.X, r.Y + 3, Gold, 0.62f);
		string hint = (_toast != null && Main.GlobalTimeWrappedHourly < _toastUntil) ? IsaClient.Languages.L10n.T(_toast) : IsaClient.Languages.L10n.T(_focused ? "Click: add  ·  Drag: move  ·  Right click: delete  ·  Shift+drag: select  ·  Wheel: move  ·  Ctrl+wheel: zoom  ·  Keys Z-M / Q-P play notes" : "Click inside the studio to use the keyboard.");
		MusicDrawing.RawText(sb, hint, r.X + 110, r.Y + 3, Muted, 0.58f, r.Width - 300);
		string info = IsaClient.Languages.L10n.F("{0} notes", Working.NoteCount) + "  ·  " + (_selected.Count > 0 ? IsaClient.Languages.L10n.F("{0} selected", _selected.Count) : IsaClient.Languages.L10n.F("{0} tracks", Working.Tracks.Count));
		MusicDrawing.RawText(sb, info, r.Right - MusicDrawing.Measure(info, 0.58f) - 18, r.Y + 3, Muted, 0.58f);
	}

	private static void DrawResize(SpriteBatch sb, Rectangle r)
	{
		Rectangle grip = new Rectangle(r.Right - 16, r.Bottom - 16, 14, 14);
		for (int i = 0; i < 3; i++)
		{
			MusicDrawing.Fill(sb, new Rectangle(grip.Right - 4 - i * 4, grip.Bottom - 4, 2, 2), Muted * 0.8f);
			MusicDrawing.Fill(sb, new Rectangle(grip.Right - 4, grip.Bottom - 4 - i * 4, 2, 2), Muted * 0.8f);
		}
		if (MusicPlayerWindow.MouseIn(grip))
		{
			MusicDrawing.Hover("studio:resize", "Drag to resize");
			if (MusicPlayerWindow.Clicked)
			{
				MusicPlayerWindow.Clicked = false;
				MusicPlayerWindow.StartSurfaceDrag();
				_drag = Drag.Resize;
			}
		}
		if (_drag == Drag.Resize)
		{
			if (!MusicPlayerWindow.MouseDown)
			{
				_drag = Drag.None;
			}
			else
			{
				_width = Math.Max(720, MusicPlayerWindow.MousePoint.X - r.X + 8);
				_height = Math.Max(440, MusicPlayerWindow.MousePoint.Y - r.Y + 8);
				_panel.Position = new Vector2(r.X, r.Y);
			}
		}
	}

	#endregion
}
