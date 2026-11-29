using System;
using System.Collections.Generic;
using System.Linq;

namespace IsaClient.Songs;

public enum ConvertStyle
{
	Faithful,
	Bright,
	Melody
}

public sealed class ConvertOptions
{
	public static readonly string[] StyleNames = { "Every note (harp)", "Harp + bell for the highs", "Melody only" };

	public static readonly string[] StyleTips =
	{
		"Plays every note it hears on the harp, folding what doesn't fit into its two octaves.",
		"Like Every note, but the highest notes go to the bell instead of folding down.",
		"Keeps only the top line: a simpler, cleaner version."
	};

	public static readonly string[] DetailNames = { "Fewer notes", "Balanced", "More notes" };

	public static readonly string[] DrumNames = { "Drums when it has them", "Always add drums", "No drums" };

	public ConvertStyle Style = ConvertStyle.Faithful;

	public int Detail = 1;

	public int DrumMode;

	public bool Drums => DrumMode != 2;

	public bool TrimSilence = true;

	public double StartSeconds;

	public double DurationSeconds;

	public string Title;

	public string Author;

	public SongInstrument? ForceInstrument;

	public SongInstrument Pick(int program)
	{
		if (ForceInstrument.HasValue)
		{
			return ForceInstrument.Value;
		}
		if (program >= 8 && program <= 15)
		{
			return SongInstrument.Bell;
		}
		if (program >= 29 && program <= 31)
		{
			return SongInstrument.Axe;
		}
		return SongInstrument.Harp;
	}

	public ConvertOptions Copy() => (ConvertOptions)MemberwiseClone();
}

public struct HeardNote
{
	public double Start;

	public double End;

	public int Pitch;

	public float Amplitude;
}

public static class Arranger
{
	public static int BestShift(IEnumerable<int> pitches, SongInstrument instrument)
	{
		List<int> list = pitches.ToList();
		if (list.Count == 0 || !Instruments.Melodic(instrument))
		{
			return 0;
		}
		int low = Instruments.BaseMidi(instrument) + Instruments.MelodicLow;
		int high = Instruments.BaseMidi(instrument) + Instruments.MelodicHigh;
		int best = 0;
		int bestFit = -1;
		for (int octave = 0; octave <= 8; octave++)
		{
			int o = (octave % 2 == 0) ? (octave / 2) : (-(octave + 1) / 2);
			int fit = list.Count(p => p + o * 12 >= low && p + o * 12 <= high);
			if (fit > bestFit)
			{
				bestFit = fit;
				best = o;
			}
		}
		return best * 12;
	}

	public static int Velocity(float amount)
	{
		amount = Math.Max(0f, Math.Min(1f, amount));
		return Math.Max(8, Math.Min(100, (int)Math.Round(100.0 * Math.Pow(amount, 0.7))));
	}

	public static void Finish(Song song)
	{
		int length = 0;
		foreach (SongTrack t in song.Tracks)
		{
			t.Sort();
			length = Math.Max(length, t.Length);
		}
		int bar = song.TicksPerBar;
		int end = (int)Math.Ceiling((length + song.TicksPerBeat) / (double)bar) * bar;
		foreach (SongTrack t in song.Tracks)
		{
			t.End = end;
		}
	}

	public static Song FromHeard(List<HeardNote> heard, List<(double Time, int Key, float Strength)> drums, ConvertOptions options)
	{
		Song song = new Song
		{
			Title = string.IsNullOrWhiteSpace(options.Title) ? "Converted song" : options.Title.Trim(),
			Author = options.Author ?? "",
			Bpm = 120.0,
			TicksPerBeat = 24,
			BeatsPerBar = 4
		};
		double tickMs = song.TickMs;
		double lead = 0.0;
		if (options.TrimSilence)
		{
			double first = double.MaxValue;
			if (heard.Count > 0)
			{
				first = heard.Min(n => n.Start);
			}
			if (drums != null && drums.Count > 0)
			{
				first = Math.Min(first, drums.Min(d => d.Time));
			}
			if (first != double.MaxValue)
			{
				lead = Math.Max(0.0, first - 0.05);
			}
		}
		int Tick(double seconds) => Math.Max(0, (int)Math.Round((seconds - lead) * 1000.0 / tickMs));
		float loud = heard.Count == 0 ? 1f : Percentile(heard.Select(n => n.Amplitude).ToList(), 0.95f);
		float quiet = heard.Count == 0 ? 0f : Percentile(heard.Select(n => n.Amplitude).ToList(), 0.08f);
		int Vel(float a) => Velocity(0.25f + 0.75f * Math.Max(0f, Math.Min(1f, (a - quiet) / Math.Max(1e-4f, loud - quiet))));
		List<HeardNote> notes = heard;
		if (options.Style == ConvertStyle.Melody)
		{
			notes = Skyline(heard);
		}
		SongTrack harp = new SongTrack { Name = options.Style == ConvertStyle.Melody ? "Melody" : "Harp", Instrument = SongInstrument.Harp };
		SongTrack bell = new SongTrack { Name = "Highs", Instrument = SongInstrument.Bell };
		int shift = BestShift(notes.Select(n => n.Pitch), SongInstrument.Harp);
		int harpTop = Instruments.BaseMidi(SongInstrument.Harp) + Instruments.MelodicHigh;
		foreach (HeardNote n in notes)
		{
			int pitch = n.Pitch + shift;
			int tick = Tick(n.Start);
			int velocity = Vel(n.Amplitude);
			if (options.Style == ConvertStyle.Bright && pitch > harpTop)
			{
				bell.Notes.Add(new SongNote(tick, SongFormat.Fold(pitch - Instruments.BaseMidi(SongInstrument.Bell)), velocity));
				continue;
			}
			harp.Notes.Add(new SongNote(tick, SongFormat.Fold(pitch - Instruments.BaseMidi(SongInstrument.Harp)), velocity));
		}
		LimitPolyphony(harp, 6);
		if (harp.Notes.Count > 0)
		{
			song.Tracks.Add(harp);
		}
		if (bell.Notes.Count > 0)
		{
			LimitPolyphony(bell, 1);
			song.Tracks.Add(bell);
		}
		if (options.Drums && drums != null && drums.Count > 0)
		{
			SongTrack kit = new SongTrack { Name = "Drums", Instrument = SongInstrument.Drums, Volume = 0.8f };
			foreach ((double time, int key, float strength) in drums)
			{
				kit.Notes.Add(new SongNote(Tick(time), key, Velocity(Math.Min(1f, 0.35f + strength * 0.65f))));
			}
			if (kit.Notes.Count > 0)
			{
				song.Tracks.Add(kit);
			}
		}
		Finish(song);
		return song;
	}

	private static void LimitPolyphony(SongTrack track, int max)
	{
		track.Sort();
		List<SongNote> kept = new List<SongNote>(track.Notes.Count);
		int i = 0;
		while (i < track.Notes.Count)
		{
			int j = i;
			while (j < track.Notes.Count && track.Notes[j].Tick == track.Notes[i].Tick)
			{
				j++;
			}
			if (j - i <= max)
			{
				for (int k = i; k < j; k++)
				{
					kept.Add(track.Notes[k]);
				}
			}
			else
			{
				List<SongNote> group = track.Notes.GetRange(i, j - i);
				SongNote top = group.OrderByDescending(n => n.Key).First();
				List<SongNote> pick = new List<SongNote> { top };
				pick.AddRange(group.Where(n => !n.Equals(top)).OrderByDescending(n => n.Velocity).Take(max - 1));
				kept.AddRange(pick.OrderBy(n => n.Key));
			}
			i = j;
		}
		track.Notes.Clear();
		track.Notes.AddRange(kept);
	}

	private static List<HeardNote> Skyline(List<HeardNote> notes)
	{
		List<HeardNote> output = new List<HeardNote>();
		foreach (HeardNote n in notes.OrderBy(n => n.Start).ThenByDescending(n => n.Pitch))
		{
			if (output.Count > 0)
			{
				HeardNote last = output[output.Count - 1];
				if (n.Start - last.Start < 0.06)
				{
					continue;
				}
				if (n.Start < last.End && n.Pitch < last.Pitch - 2)
				{
					continue;
				}
			}
			output.Add(n);
		}
		return output;
	}

	private static float Percentile(List<float> values, float p)
	{
		if (values.Count == 0)
		{
			return 0f;
		}
		values.Sort();
		int index = (int)Math.Round((values.Count - 1) * p);
		return values[Math.Max(0, Math.Min(values.Count - 1, index))];
	}
}
