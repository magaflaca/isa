using System;
using System.Collections.Generic;
using System.Linq;

namespace IsaClient.Songs;

public struct SongNote : IComparable<SongNote>
{
	public int Tick;

	public int Key;

	public int Velocity;

	public SongNote(int tick, int key, int velocity = 100)
	{
		Tick = tick;
		Key = key;
		Velocity = Math.Max(1, Math.Min(100, velocity));
	}

	public int CompareTo(SongNote other)
	{
		int c = Tick.CompareTo(other.Tick);
		return (c != 0) ? c : Key.CompareTo(other.Key);
	}
}

public sealed class SongTrack
{
	public string Name = "";

	public SongInstrument Instrument;

	public float Volume = 1f;

	public float Pan;

	public bool Loop;

	public bool Muted;

	public bool Solo;

	public int End;

	public readonly List<SongNote> Notes = new List<SongNote>();

	public string Title => string.IsNullOrWhiteSpace(Name) ? Instruments.Name(Instrument) : Name;

	public int LastTick => Notes.Count == 0 ? 0 : Notes[Notes.Count - 1].Tick;

	public int Length => Math.Max(End, Notes.Count == 0 ? 0 : LastTick + 1);

	public void Sort()
	{
		Notes.Sort();
		for (int i = Notes.Count - 1; i > 0; i--)
		{
			if (Notes[i].Tick == Notes[i - 1].Tick && Notes[i].Key == Notes[i - 1].Key)
			{
				Notes.RemoveAt(i);
			}
		}
	}

	public int FirstAtOrAfter(int tick)
	{
		int lo = 0;
		int hi = Notes.Count;
		while (lo < hi)
		{
			int mid = (lo + hi) / 2;
			if (Notes[mid].Tick < tick)
			{
				lo = mid + 1;
			}
			else
			{
				hi = mid;
			}
		}
		return lo;
	}

	public SongTrack Clone()
	{
		SongTrack t = new SongTrack
		{
			Name = Name,
			Instrument = Instrument,
			Volume = Volume,
			Pan = Pan,
			Loop = Loop,
			Muted = Muted,
			Solo = Solo,
			End = End
		};
		t.Notes.AddRange(Notes);
		return t;
	}
}

public sealed class Song
{
	public string Title = "Untitled";

	public string Author = "";

	public string Description = "";

	public double Bpm = 120.0;

	public int TicksPerBeat = 4;

	public int BeatsPerBar = 4;

	public readonly List<SongTrack> Tracks = new List<SongTrack>();

	public int Version;

	public double TickMs => 60000.0 / (Math.Max(1.0, Bpm) * Math.Max(1, TicksPerBeat));

	public int TicksPerBar => Math.Max(1, TicksPerBeat * Math.Max(1, BeatsPerBar));

	public int LengthTicks
	{
		get
		{
			int length = 0;
			foreach (SongTrack t in Tracks)
			{
				if (!t.Loop)
				{
					length = Math.Max(length, t.Length);
				}
			}
			if (length == 0)
			{
				foreach (SongTrack t in Tracks)
				{
					length = Math.Max(length, t.Length);
				}
			}
			return length;
		}
	}

	public double DurationMs => LengthTicks * TickMs;

	public int NoteCount => Tracks.Sum(t => t.Notes.Count);

	public IEnumerable<SongInstrument> InstrumentsUsed => Tracks.Where(t => t.Notes.Count > 0).Select(t => t.Instrument).Distinct();

	public void Touch()
	{
		Version++;
	}

	public Song Clone()
	{
		Song s = new Song
		{
			Title = Title,
			Author = Author,
			Description = Description,
			Bpm = Bpm,
			TicksPerBeat = TicksPerBeat,
			BeatsPerBar = BeatsPerBar
		};
		foreach (SongTrack t in Tracks)
		{
			s.Tracks.Add(t.Clone());
		}
		return s;
	}

	public static string Time(double ms)
	{
		int seconds = (int)Math.Max(0, ms / 1000.0);
		return (seconds / 60) + ":" + (seconds % 60).ToString("00");
	}
}
