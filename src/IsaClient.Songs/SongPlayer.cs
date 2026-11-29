using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using IsaClient.Core;
using Terraria;

namespace IsaClient.Songs;

public enum SongRepeat
{
	Off,
	One,
	All
}

public static class SongPlayer
{
	[Setting("SongVolume", Min = 0, Max = 1)]
	public static float Volume = 0.85f;

	[Setting("SongRepeat")]
	public static int RepeatMode;

	[Setting("SongShuffle")]
	public static bool Shuffle;

	[Setting("SongHearAsOthers")]
	public static bool HearAsOthers;

	[Setting("SongQuietMusic")]
	public static bool QuietMusic = true;

	public static float GameMusicScale { get; private set; } = 1f;

	public static Song Song { get; private set; }

	public static SongEntry Entry { get; private set; }

	public static bool Playing { get; private set; }

	public static bool Paused { get; private set; }

	public static float Speed = 1f;

	public static int Transpose;

	public static int LoopStart = -1;

	public static int LoopEnd = -1;

	public static bool Previewing;

	public static double Position => _position;

	public static double PositionMs => _position * (Song?.TickMs ?? 0.0);

	public static float Progress => (Song == null || Song.LengthTicks <= 0) ? 0f : (float)Math.Max(0.0, Math.Min(1.0, _position / Song.LengthTicks));

	public static event Action<SongTrack, SongNote, float> NotePlayed;

	public static event Action Stopped;

	public static readonly float[] KeyGlow = new float[64];

	public static readonly float[] InstrumentGlow = new float[5];

	private static double _position;

	private static readonly Stopwatch _clock = Stopwatch.StartNew();

	private static double _lastMs;

	private static double _heardMs;

	private static bool _counted;

	private static readonly List<SongEntry> _queue = new List<SongEntry>();

	private static readonly Random _random = new Random();

	public static SongRepeat Repeat => (SongRepeat)Math.Max(0, Math.Min(2, RepeatMode));

	public static void Play(SongEntry entry, int fromTick = 0)
	{
		if (entry == null)
		{
			return;
		}
		Entry = entry;
		Start(entry.Song, fromTick);
	}

	public static void Play(Song song, int fromTick = 0)
	{
		Entry = null;
		Start(song, fromTick);
	}

	public static void PlayQueue(IEnumerable<SongEntry> entries, SongEntry first)
	{
		_queue.Clear();
		_queue.AddRange(entries);
		Play(first ?? _queue.FirstOrDefault());
	}

	private static void Start(Song song, int fromTick)
	{
		if (song == null)
		{
			return;
		}
		if (Playing)
		{
			SongPerformer.Release();
		}
		Song = song;
		LoopStart = LoopEnd = -1;
		_heardMs = 0.0;
		_counted = false;
		_position = Math.Max(0, fromTick);
		_lastMs = _clock.Elapsed.TotalMilliseconds;
		Playing = true;
		Paused = false;
		Previewing = false;
	}

	public static void Pause()
	{
		if (Playing && !Paused)
		{
			Paused = true;
			SongPerformer.Release();
		}
	}

	public static void Resume()
	{
		if (Playing && Paused)
		{
			Paused = false;
			_lastMs = _clock.Elapsed.TotalMilliseconds;
		}
	}

	public static void TogglePause()
	{
		if (!Playing)
		{
			if (Song != null)
			{
				Start(Song, 0);
			}
			return;
		}
		if (Paused)
		{
			Resume();
		}
		else
		{
			Pause();
		}
	}

	public static void Stop()
	{
		if (!Playing)
		{
			return;
		}
		Playing = false;
		Paused = false;
		SongPerformer.Release();
		Stopped?.Invoke();
	}

	public static void Seek(double tick)
	{
		if (Song == null)
		{
			return;
		}
		_position = Math.Max(0.0, Math.Min(Song.LengthTicks, tick));
		_lastMs = _clock.Elapsed.TotalMilliseconds;
	}

	public static bool IsCurrent(Song song) => song != null && ReferenceEquals(song, Song) && Playing;

	public static void Next(bool forward = true)
	{
		List<SongEntry> list = (_queue.Count > 0) ? _queue : SongLibrary.Ordered.ToList();
		if (list.Count == 0)
		{
			Stop();
			return;
		}
		int at = (Entry == null) ? -1 : list.IndexOf(Entry);
		int next;
		if (Shuffle && list.Count > 1)
		{
			do
			{
				next = _random.Next(list.Count);
			}
			while (next == at);
		}
		else
		{
			next = (at + (forward ? 1 : -1) + list.Count) % list.Count;
		}
		Play(list[next]);
	}

	public static void Update()
	{
		for (int i = 0; i < KeyGlow.Length; i++)
		{
			KeyGlow[i] *= 0.86f;
		}
		for (int i = 0; i < InstrumentGlow.Length; i++)
		{
			InstrumentGlow[i] *= 0.88f;
		}
		float quiet = (QuietMusic && Playing && !Paused) ? 0.2f : 1f;
		GameMusicScale += (quiet - GameMusicScale) * 0.06f;
		double now = _clock.Elapsed.TotalMilliseconds;
		double elapsed = now - _lastMs;
		_lastMs = now;
		if (!Playing || Paused || Song == null)
		{
			return;
		}
		try
		{
			Step(Math.Min(elapsed, 250.0));
			CountListen(Math.Min(elapsed, 250.0));
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
	}

	private static void CountListen(double elapsedMs)
	{
		if (_counted || Entry == null || Previewing || Song == null)
		{
			return;
		}
		_heardMs += elapsedMs;
		if (_heardMs >= Math.Min(20000.0, Song.DurationMs * 0.5))
		{
			_counted = true;
			SongLibrary.CountPlay(Entry);
		}
	}

	private static void Step(double elapsedMs)
	{
		Song song = Song;
		double tickMs = song.TickMs;
		double from = _position;
		double to = from + elapsedMs * Math.Max(0.1f, Speed) / tickMs;
		int length = song.LengthTicks;
		bool looping = LoopEnd > LoopStart && LoopStart >= 0;
		int end = looping ? Math.Min(LoopEnd, Math.Max(1, length)) : length;
		if (to >= end)
		{
			Fire(song, from, end);
			if (looping)
			{
				double over = to - end;
				_position = LoopStart + Math.Min(over, Math.Max(0, end - LoopStart));
				Fire(song, LoopStart, _position);
				return;
			}
			_position = end;
			Finished();
			return;
		}
		Fire(song, from, to);
		_position = to;
	}

	private static void Finished()
	{
		switch (Repeat)
		{
		case SongRepeat.One:
			_position = 0;
			_lastMs = _clock.Elapsed.TotalMilliseconds;
			return;
		case SongRepeat.All:
			Next();
			return;
		default:
			Stop();
			return;
		}
	}

	private static void Fire(Song song, double from, double to)
	{
		int a = (int)Math.Ceiling(from);
		int b = (int)Math.Ceiling(to);
		if (from <= 0.0)
		{
			a = 0;
		}
		if (b <= a)
		{
			return;
		}
		bool anySolo = song.Tracks.Any(t => t.Solo);
		int songLength = Math.Max(1, song.LengthTicks);
		List<(SongTrack, SongNote)> hits = null;
		foreach (SongTrack track in song.Tracks)
		{
			if (track.Muted || (anySolo && !track.Solo) || track.Notes.Count == 0)
			{
				continue;
			}
			if (track.Loop)
			{
				int period = Math.Max(1, track.Length);
				for (int cycle = a / period; cycle * period < b && cycle * period < songLength; cycle++)
				{
					int lo = Math.Max(a - cycle * period, 0);
					int hi = Math.Min(b - cycle * period, period);
					Collect(track, lo, hi, ref hits);
				}
			}
			else
			{
				Collect(track, a, b, ref hits);
			}
		}
		if (hits == null)
		{
			return;
		}
		SongPerformer.BeginFrame();
		foreach ((SongTrack track, SongNote note) in hits)
		{
			Emit(track, note);
		}
		SongPerformer.EndFrame();
	}

	private static void Collect(SongTrack track, int lo, int hi, ref List<(SongTrack, SongNote)> hits)
	{
		List<SongNote> notes = track.Notes;
		for (int i = track.FirstAtOrAfter(lo); i < notes.Count && notes[i].Tick < hi; i++)
		{
			(hits ??= new List<(SongTrack, SongNote)>()).Add((track, notes[i]));
		}
	}

	private static void Emit(SongTrack track, SongNote note)
	{
		int key = note.Key;
		if (Transpose != 0 && Instruments.Melodic(track.Instrument))
		{
			key = SongFormat.Fold(key + Transpose);
		}
		float velocity = note.Velocity / 100f;
		float volume = Volume * track.Volume * velocity;
		if (HearAsOthers)
		{
			SongSounds.PlayAsOthers(track.Instrument, key);
		}
		else
		{
			SongSounds.Play(track.Instrument, key, volume, track.Pan);
		}
		SongPerformer.Note(track.Instrument, key);
		Glow(track.Instrument, key, velocity);
		NotePlayed?.Invoke(track, new SongNote(note.Tick, key, note.Velocity), velocity);
	}

	public static void Glow(SongInstrument instrument, int key, float strength)
	{
		InstrumentGlow[(int)instrument] = Math.Max(InstrumentGlow[(int)instrument], strength);
		int slot = Slot(instrument, key);
		if (slot >= 0 && slot < KeyGlow.Length)
		{
			KeyGlow[slot] = Math.Max(KeyGlow[slot], strength);
		}
	}

	public static int Slot(SongInstrument instrument, int key)
	{
		if (Instruments.Melodic(instrument))
		{
			int midi = Instruments.BaseMidi(instrument) + key;
			return midi - 36;
		}
		return -1;
	}

	public static void PreviewNote(SongInstrument instrument, int key, int velocity = 100)
	{
		SongSounds.Play(instrument, key, Volume * velocity / 100f, 0f);
		Glow(instrument, key, velocity / 100f);
	}
}
