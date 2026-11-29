using System;
using Microsoft.Xna.Framework;

namespace IsaClient.Songs;

public enum SongInstrument : byte
{
	Harp,
	Bell,
	Axe,
	Drums,
	Guitar
}

public static class Instruments
{
	public static readonly SongInstrument[] All = { SongInstrument.Harp, SongInstrument.Bell, SongInstrument.Axe, SongInstrument.Guitar, SongInstrument.Drums };

	public const int MelodicLow = -12;

	public const int MelodicHigh = 12;

	private static readonly string[] NoteNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

	public static readonly string[] DrumCodes = { "k", "tl", "tm", "th", "s", "ft", "chh", "hh", "c1", "c2" };

	public static readonly string[] DrumNames = { "Kick", "Low Tom", "Mid Tom", "High Tom", "Snare", "Floor Tom", "Closed Hi-Hat", "Open Hi-Hat", "Crash", "Splash" };

	public static readonly string[] Chords = { "G", "Am", "Bm", "C", "D", "Em" };

	private static readonly float[] ChordValues = { 0.08f, 0.25f, 0.42f, 0.58f, 0.75f, 0.92f };

	private static readonly int[] DrumSounds = { 60, 55, 56, 54, 61, 62, 57, 53, 58, 59 };

	private static readonly int[] DrumLengthMs = { 260, 380, 360, 320, 240, 420, 70, 1500, 1600, 900 };

	public static int[] ChordSounds = { 50, 52, 51, 47, 48, 49 };

	public static string Code(SongInstrument i) => i switch
	{
		SongInstrument.Bell => "bell",
		SongInstrument.Axe => "axe",
		SongInstrument.Drums => "drums",
		SongInstrument.Guitar => "guitar",
		_ => "harp"
	};

	public static SongInstrument? FromCode(string code)
	{
		switch ((code ?? "").Trim().ToLowerInvariant())
		{
		case "harp":
		case "arpa":
		case "magicalharp":
			return SongInstrument.Harp;
		case "bell":
		case "campana":
			return SongInstrument.Bell;
		case "axe":
		case "theaxe":
		case "hacha":
			return SongInstrument.Axe;
		case "drums":
		case "drum":
		case "bateria":
			return SongInstrument.Drums;
		case "guitar":
		case "guitarra":
			return SongInstrument.Guitar;
		default:
			return null;
		}
	}

	public static string Name(SongInstrument i) => i switch
	{
		SongInstrument.Bell => "Bell",
		SongInstrument.Axe => "The Axe",
		SongInstrument.Drums => "Drums",
		SongInstrument.Guitar => "Guitar",
		_ => "Harp"
	};

	public static int Item(SongInstrument i) => i switch
	{
		SongInstrument.Bell => 507,
		SongInstrument.Axe => 1305,
		SongInstrument.Drums => 4673,
		SongInstrument.Guitar => 4057,
		_ => 508
	};

	public static Color Color(SongInstrument i) => i switch
	{
		SongInstrument.Bell => new Color(110, 215, 255),
		SongInstrument.Axe => new Color(255, 112, 92),
		SongInstrument.Drums => new Color(140, 230, 120),
		SongInstrument.Guitar => new Color(205, 150, 255),
		_ => new Color(255, 210, 100)
	};

	public static bool Melodic(SongInstrument i) => i == SongInstrument.Harp || i == SongInstrument.Bell || i == SongInstrument.Axe;

	public static int LowKey(SongInstrument i) => Melodic(i) ? MelodicLow : 0;

	public static int HighKey(SongInstrument i) => i switch
	{
		SongInstrument.Drums => DrumCodes.Length - 1,
		SongInstrument.Guitar => Chords.Length - 1,
		_ => MelodicHigh
	};

	public static int KeyCount(SongInstrument i) => HighKey(i) - LowKey(i) + 1;

	public static bool ValidKey(SongInstrument i, int key) => key >= LowKey(i) && key <= HighKey(i);

	public static int BaseMidi(SongInstrument i) => i switch
	{
		SongInstrument.Bell => 84,
		SongInstrument.Axe => 48,
		_ => 72
	};

	public static string MidiName(int midi)
	{
		return NoteNames[((midi % 12) + 12) % 12] + (midi / 12 - 1);
	}

	public static bool IsBlackKey(SongInstrument i, int key)
	{
		if (!Melodic(i))
		{
			return false;
		}
		int n = ((BaseMidi(i) + key) % 12 + 12) % 12;
		return n == 1 || n == 3 || n == 6 || n == 8 || n == 10;
	}

	public static bool IsC(SongInstrument i, int key) => Melodic(i) && ((BaseMidi(i) + key) % 12 + 12) % 12 == 0;

	public static string KeyName(SongInstrument i, int key)
	{
		if (i == SongInstrument.Drums)
		{
			return (key >= 0 && key < DrumNames.Length) ? DrumNames[key] : "?";
		}
		if (i == SongInstrument.Guitar)
		{
			return (key >= 0 && key < Chords.Length) ? Chords[key] : "?";
		}
		return MidiName(BaseMidi(i) + key);
	}

	public static string Token(SongInstrument i, int key)
	{
		if (i == SongInstrument.Drums)
		{
			return DrumCodes[Math.Max(0, Math.Min(DrumCodes.Length - 1, key))];
		}
		if (i == SongInstrument.Guitar)
		{
			return Chords[Math.Max(0, Math.Min(Chords.Length - 1, key))];
		}
		return MidiName(BaseMidi(i) + key);
	}

	public static bool TryParseMidi(string name, out int midi)
	{
		midi = 0;
		if (string.IsNullOrEmpty(name) || name.Length < 2)
		{
			return false;
		}
		int digits = name.Length;
		while (digits > 0 && (char.IsDigit(name[digits - 1]) || name[digits - 1] == '-'))
		{
			digits--;
		}
		if (digits == 0 || digits == name.Length || !int.TryParse(name.Substring(digits), out int octave))
		{
			return false;
		}
		string pitch = name.Substring(0, digits);
		int semitone;
		switch (char.ToUpperInvariant(pitch[0]))
		{
		case 'C': semitone = 0; break;
		case 'D': semitone = 2; break;
		case 'E': semitone = 4; break;
		case 'F': semitone = 5; break;
		case 'G': semitone = 7; break;
		case 'A': semitone = 9; break;
		case 'B': semitone = 11; break;
		default: return false;
		}
		for (int c = 1; c < pitch.Length; c++)
		{
			if (pitch[c] == '#')
			{
				semitone++;
			}
			else if (pitch[c] == 'b')
			{
				semitone--;
			}
			else
			{
				return false;
			}
		}
		midi = (octave + 1) * 12 + semitone;
		return true;
	}

	public static bool TryParseKey(SongInstrument i, string token, out int key)
	{
		key = 0;
		if (i == SongInstrument.Drums)
		{
			int d = Array.FindIndex(DrumCodes, c => c.Equals(token, StringComparison.OrdinalIgnoreCase));
			if (d < 0)
			{
				d = Array.FindIndex(DrumNames, c => c.Replace(" ", "").Replace("-", "").Equals(token.Replace("-", ""), StringComparison.OrdinalIgnoreCase));
			}
			key = d;
			return d >= 0;
		}
		if (i == SongInstrument.Guitar)
		{
			key = Array.FindIndex(Chords, c => c.Equals(token, StringComparison.OrdinalIgnoreCase));
			return key >= 0;
		}
		if (!TryParseMidi(token, out int midi))
		{
			return false;
		}
		key = midi - BaseMidi(i);
		return ValidKey(i, key);
	}

	public static float Value(SongInstrument i, int key)
	{
		if (i == SongInstrument.Drums)
		{
			return (Math.Max(0, Math.Min(9, key)) + 0.5f) / 10f;
		}
		if (i == SongInstrument.Guitar)
		{
			return ChordValues[Math.Max(0, Math.Min(5, key))];
		}
		return Math.Max(-1f, Math.Min(1f, key / 12f));
	}

	public static int KeyOfValue(SongInstrument i, float value)
	{
		if (i == SongInstrument.Drums)
		{
			return Math.Max(0, Math.Min(9, (int)(value * 10f)));
		}
		if (i == SongInstrument.Guitar)
		{
			int best = 0;
			for (int c = 1; c < ChordValues.Length; c++)
			{
				if (Math.Abs(ChordValues[c] - value) < Math.Abs(ChordValues[best] - value))
				{
					best = c;
				}
			}
			return best;
		}
		return Math.Max(MelodicLow, Math.Min(MelodicHigh, (int)Math.Round(value * 12f)));
	}

	public static int DrumSound(int key) => DrumSounds[Math.Max(0, Math.Min(9, key))];

	public static int SoundLengthMs(SongInstrument i, int key) => i switch
	{
		SongInstrument.Bell => 160,
		SongInstrument.Axe => 900,
		SongInstrument.Guitar => 2600,
		SongInstrument.Drums => DrumLengthMs[Math.Max(0, Math.Min(9, key))],
		_ => 450
	};

	public static int GmDrumToKey(int note)
	{
		switch (note)
		{
		case 35:
		case 36:
			return 0;
		case 41:
		case 43:
			return 5;
		case 45:
		case 47:
			return 1;
		case 48:
			return 2;
		case 50:
			return 3;
		case 37:
		case 38:
		case 39:
		case 40:
			return 4;
		case 42:
		case 44:
			return 6;
		case 46:
			return 7;
		case 49:
		case 57:
		case 52:
			return 8;
		case 51:
		case 53:
		case 55:
		case 59:
			return 9;
		default:
			if (note < 41)
			{
				return 0;
			}
			if (note < 54)
			{
				return 6;
			}
			return -1;
		}
	}
}
