using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace IsaClient.Songs;

public static class SongFormat
{
	public const string SongTag = "isaclient-song";

	public const string PackTag = "isaclient-songs";

	public const string Extension = ".isasong";

	private struct Raw
	{
		public int[] Keys;

		public double Units;

		public int Velocity;
	}

	public static List<Song> Read(string text)
	{
		List<Song> songs = new List<Song>();
		if (string.IsNullOrWhiteSpace(text))
		{
			return songs;
		}
		JToken root = JToken.Parse(text);
		Collect(root, songs);
		return songs;
	}

	public static bool LooksLikeSongs(string text)
	{
		try
		{
			return Read(text).Count > 0;
		}
		catch
		{
			return false;
		}
	}

	private static void Collect(JToken token, List<Song> songs)
	{
		if (token is JArray array)
		{
			foreach (JToken t in array)
			{
				Collect(t, songs);
			}
			return;
		}
		if (!(token is JObject o))
		{
			return;
		}
		if (o["songs"] is JArray list)
		{
			Collect(list, songs);
			return;
		}
		if (o["tracks"] is JArray)
		{
			Song s = (o["unitMs"] != null && o["bpm"] == null) ? ReadLegacy(o) : ReadSong(o);
			if (s != null && s.Tracks.Count > 0)
			{
				songs.Add(s);
			}
		}
	}

	private static Song ReadSong(JObject o)
	{
		Song song = new Song
		{
			Title = Str(o, "title", "Untitled"),
			Author = Str(o, "author", ""),
			Description = Str(o, "description", ""),
			Bpm = Math.Max(10.0, Math.Min(2000.0, (double?)o["bpm"] ?? 120.0)),
			TicksPerBeat = Math.Max(1, Math.Min(96, (int?)o["ticksPerBeat"] ?? 4)),
			BeatsPerBar = Math.Max(1, Math.Min(16, (int?)o["beatsPerBar"] ?? 4))
		};
		foreach (JObject t in ((JArray)o["tracks"]).OfType<JObject>())
		{
			SongInstrument? inst = Instruments.FromCode(Str(t, "instrument", Str(t, "inst", "harp")));
			if (!inst.HasValue)
			{
				continue;
			}
			SongTrack track = NewTrack(t, inst.Value);
			List<Raw> raw = ParseTokens(Str(t, "notes", Str(t, "data", "")), inst.Value, legacy: false);
			Place(track, raw, 1);
			song.Tracks.Add(track);
		}
		return song;
	}

	private static Song ReadLegacy(JObject o)
	{
		double unitMs = Math.Max(1.0, (double?)o["unitMs"] ?? 100.0);
		List<(SongTrack Track, List<Raw> Raw)> tracks = new List<(SongTrack, List<Raw>)>();
		foreach (JObject t in ((JArray)o["tracks"]).OfType<JObject>())
		{
			SongInstrument? inst = Instruments.FromCode(Str(t, "inst", Str(t, "instrument", "harp")));
			if (!inst.HasValue)
			{
				continue;
			}
			JToken vol = t["vol"] ?? t["volume"];
			SongTrack track = NewTrack(t, inst.Value);
			if (vol != null)
			{
				track.Volume = Clamp01((float)vol);
			}
			tracks.Add((track, ParseTokens(Str(t, "data", ""), inst.Value, legacy: true)));
		}
		int multiplier = 1;
		while (multiplier < 64 && tracks.Any(t => t.Raw.Any(r => Math.Abs(r.Units * multiplier - Math.Round(r.Units * multiplier)) > 1e-6)))
		{
			multiplier *= 2;
		}
		double tickMs = unitMs / multiplier;
		int tpb = (tickMs >= 30.0) ? 2 * multiplier : Math.Max(1, (int)Math.Round(60000.0 / (tickMs * 120.0)));
		double bpm = 60000.0 / (tickMs * tpb);
		while (bpm > 200.0 && tpb < 96)
		{
			tpb *= 2;
			bpm /= 2.0;
		}
		Song song = new Song
		{
			Title = Str(o, "title", Str(o, "key", "Untitled")),
			Bpm = bpm,
			TicksPerBeat = tpb,
			BeatsPerBar = 4
		};
		foreach ((SongTrack track, List<Raw> raw) in tracks)
		{
			Place(track, raw, multiplier);
			song.Tracks.Add(track);
		}
		return song;
	}

	private static SongTrack NewTrack(JObject t, SongInstrument instrument)
	{
		return new SongTrack
		{
			Name = Str(t, "name", ""),
			Instrument = instrument,
			Volume = Clamp01((float?)t["volume"] ?? 1f),
			Pan = Math.Max(-1f, Math.Min(1f, (float?)t["pan"] ?? 0f)),
			Loop = (bool?)t["loop"] ?? false,
			Muted = (bool?)t["muted"] ?? false
		};
	}

	private static void Place(SongTrack track, List<Raw> raw, int multiplier)
	{
		int tick = 0;
		foreach (Raw r in raw)
		{
			if (r.Keys != null)
			{
				foreach (int key in r.Keys)
				{
					track.Notes.Add(new SongNote(tick, key, r.Velocity));
				}
			}
			tick += (int)Math.Round(r.Units * multiplier);
		}
		track.End = tick;
		track.Sort();
	}

	private static List<Raw> ParseTokens(string data, SongInstrument instrument, bool legacy)
	{
		List<Raw> list = new List<Raw>();
		foreach (string token in (data ?? "").Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries))
		{
			if (token == "|")
			{
				continue;
			}
			int colon = token.LastIndexOf(':');
			if (colon <= 0)
			{
				continue;
			}
			string keys = token.Substring(0, colon);
			string rest = token.Substring(colon + 1);
			int velocity = 100;
			int at = rest.IndexOf('@');
			if (at >= 0)
			{
				if (double.TryParse(rest.Substring(at + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
				{
					velocity = (int)Math.Round(v);
				}
				rest = rest.Substring(0, at);
			}
			if (!double.TryParse(rest, NumberStyles.Float, CultureInfo.InvariantCulture, out double units) || units < 0)
			{
				continue;
			}
			Raw raw = new Raw { Units = units, Velocity = Math.Max(1, Math.Min(100, velocity)) };
			if (!keys.Equals("R", StringComparison.OrdinalIgnoreCase))
			{
				List<int> parsed = new List<int>();
				foreach (string k in keys.Split('+'))
				{
					if (ParseKey(instrument, k, legacy, out int key))
					{
						parsed.Add(key);
					}
				}
				raw.Keys = parsed.ToArray();
			}
			list.Add(raw);
		}
		return list;
	}

	private static bool ParseKey(SongInstrument instrument, string token, bool legacy, out int key)
	{
		key = 0;
		if (!Instruments.Melodic(instrument))
		{
			return Instruments.TryParseKey(instrument, token, out key);
		}
		if (!Instruments.TryParseMidi(token, out int midi))
		{
			return false;
		}
		key = legacy ? (midi - 60) : (midi - Instruments.BaseMidi(instrument));
		key = Fold(key);
		return true;
	}

	public static int Fold(int key)
	{
		while (key > Instruments.MelodicHigh)
		{
			key -= 12;
		}
		while (key < Instruments.MelodicLow)
		{
			key += 12;
		}
		return key;
	}

	public static string Write(Song song, bool indented = true)
	{
		return Json(song).ToString(indented ? Formatting.Indented : Formatting.None);
	}

	public static string WritePack(IEnumerable<Song> songs)
	{
		JObject pack = new JObject
		{
			["format"] = PackTag,
			["version"] = 1,
			["songs"] = new JArray(songs.Select(Json))
		};
		return pack.ToString(Formatting.Indented);
	}

	public static JObject Json(Song song)
	{
		JObject o = new JObject
		{
			["format"] = SongTag,
			["version"] = 1,
			["title"] = song.Title ?? "",
		};
		if (!string.IsNullOrEmpty(song.Author))
		{
			o["author"] = song.Author;
		}
		if (!string.IsNullOrEmpty(song.Description))
		{
			o["description"] = song.Description;
		}
		o["bpm"] = Math.Round(song.Bpm, 4);
		o["ticksPerBeat"] = song.TicksPerBeat;
		o["beatsPerBar"] = song.BeatsPerBar;
		JArray tracks = new JArray();
		foreach (SongTrack t in song.Tracks)
		{
			JObject jt = new JObject();
			if (!string.IsNullOrWhiteSpace(t.Name))
			{
				jt["name"] = t.Name;
			}
			jt["instrument"] = Instruments.Code(t.Instrument);
			jt["volume"] = Math.Round(t.Volume, 3);
			if (Math.Abs(t.Pan) > 0.001f)
			{
				jt["pan"] = Math.Round(t.Pan, 3);
			}
			if (t.Loop)
			{
				jt["loop"] = true;
			}
			if (t.Muted)
			{
				jt["muted"] = true;
			}
			jt["notes"] = Tokens(t);
			tracks.Add(jt);
		}
		o["tracks"] = tracks;
		return o;
	}

	public static string Tokens(SongTrack track)
	{
		StringBuilder sb = new StringBuilder();
		int tick = 0;
		List<SongNote> notes = track.Notes;
		int i = 0;
		while (i < notes.Count)
		{
			int at = notes[i].Tick;
			if (at > tick)
			{
				Append(sb, "R:" + (at - tick));
				tick = at;
			}
			int j = i;
			while (j < notes.Count && notes[j].Tick == at)
			{
				j++;
			}
			int group = i;
			while (group < j)
			{
				int velocity = notes[group].Velocity;
				int k = group;
				List<string> keys = new List<string>();
				while (k < j && notes[k].Velocity == velocity)
				{
					keys.Add(Instruments.Token(track.Instrument, notes[k].Key));
					k++;
				}
				int advance = 0;
				if (k >= j)
				{
					int next = (j < notes.Count) ? notes[j].Tick : Math.Max(track.End, at + 1);
					advance = Math.Max(0, next - at);
				}
				Append(sb, string.Join("+", keys) + ":" + advance + ((velocity >= 100) ? "" : ("@" + velocity)));
				tick += advance;
				group = k;
			}
			i = j;
		}
		if (track.End > tick)
		{
			Append(sb, "R:" + (track.End - tick));
		}
		return sb.ToString();
	}

	private static void Append(StringBuilder sb, string token)
	{
		if (sb.Length > 0)
		{
			sb.Append(' ');
		}
		sb.Append(token);
	}

	private static string Str(JObject o, string name, string fallback)
	{
		JToken t = o[name];
		return (t == null || t.Type == JTokenType.Null) ? fallback : t.ToString();
	}

	private static float Clamp01(float v) => Math.Max(0f, Math.Min(1f, v));
}
