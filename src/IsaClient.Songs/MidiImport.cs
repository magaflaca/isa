using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace IsaClient.Songs;

public static class MidiImport
{
	private struct MidiNote
	{
		public long Tick;

		public int Channel;

		public int Pitch;

		public int Velocity;

		public int Program;

		public int Track;
	}

	public static Song Read(byte[] data, string title, ConvertOptions options = null)
	{
		options ??= new ConvertOptions();
		int pos = 0;
		if (data.Length < 14 || Encoding.ASCII.GetString(data, 0, 4) != "MThd")
		{
			throw new InvalidDataException("This is not a MIDI file.");
		}
		int headerLength = BigInt(data, 4);
		int trackCount = BigShort(data, 10);
		int division = BigShort(data, 12);
		if ((division & 0x8000) != 0)
		{
			throw new InvalidDataException("MIDI files timed in SMPTE frames are not supported.");
		}
		pos = 8 + headerLength;
		List<MidiNote> notes = new List<MidiNote>();
		List<(long Tick, int MicrosPerBeat)> tempos = new List<(long, int)>();
		Dictionary<int, string> trackNames = new Dictionary<int, string>();
		int beatsPerBar = 4;
		for (int track = 0; track < trackCount && pos + 8 <= data.Length; track++)
		{
			string id = Encoding.ASCII.GetString(data, pos, 4);
			int length = BigInt(data, pos + 4);
			int start = pos + 8;
			int end = Math.Min(data.Length, start + length);
			pos = end;
			if (id != "MTrk")
			{
				continue;
			}
			int p = start;
			long tick = 0;
			int status = 0;
			int[] programs = new int[16];
			while (p < end)
			{
				tick += ReadVar(data, ref p);
				if (p >= end)
				{
					break;
				}
				int b = data[p];
				if (b >= 0x80)
				{
					status = b;
					p++;
				}
				if (status == 0xFF)
				{
					int type = data[p++];
					int len = (int)ReadVar(data, ref p);
					if (type == 0x51 && len >= 3)
					{
						tempos.Add((tick, (data[p] << 16) | (data[p + 1] << 8) | data[p + 2]));
					}
					else if (type == 0x03 && len > 0 && !trackNames.ContainsKey(track))
					{
						trackNames[track] = Encoding.UTF8.GetString(data, p, Math.Min(len, end - p)).Trim();
					}
					else if (type == 0x58 && len >= 2 && tick == 0)
					{
						beatsPerBar = Math.Max(1, Math.Min(16, (int)data[p]));
					}
					p += len;
					if (type == 0x2F)
					{
						break;
					}
					continue;
				}
				if (status == 0xF0 || status == 0xF7)
				{
					int len = (int)ReadVar(data, ref p);
					p += len;
					continue;
				}
				int kind = status & 0xF0;
				int channel = status & 0x0F;
				int d1 = (p < end) ? data[p++] : 0;
				int d2 = 0;
				if (kind != 0xC0 && kind != 0xD0)
				{
					d2 = (p < end) ? data[p++] : 0;
				}
				if (kind == 0x90 && d2 > 0)
				{
					notes.Add(new MidiNote { Tick = tick, Channel = channel, Pitch = d1, Velocity = d2, Program = programs[channel], Track = track });
				}
				else if (kind == 0xC0)
				{
					programs[channel] = d1;
				}
			}
		}
		if (notes.Count == 0)
		{
			throw new InvalidDataException("This MIDI file has no notes.");
		}
		tempos.Sort((x, y) => x.Tick.CompareTo(y.Tick));
		if (tempos.Count == 0 || tempos[0].Tick > 0)
		{
			tempos.Insert(0, (0, 500000));
		}
		double firstBpm = 60000000.0 / tempos[0].MicrosPerBeat;
		Song song = new Song
		{
			Title = string.IsNullOrWhiteSpace(title) ? "MIDI song" : title,
			Author = "",
			Bpm = Math.Round(firstBpm, 3),
			TicksPerBeat = 24,
			BeatsPerBar = beatsPerBar
		};
		double tickMs = song.TickMs;
		double MsOf(long t)
		{
			double ms = 0;
			for (int i = 0; i < tempos.Count; i++)
			{
				long from = tempos[i].Tick;
				long to = (i + 1 < tempos.Count) ? tempos[i + 1].Tick : long.MaxValue;
				if (t <= from)
				{
					break;
				}
				long span = Math.Min(t, to) - from;
				ms += span * (tempos[i].MicrosPerBeat / 1000.0) / division;
			}
			return ms;
		}
		double offset = options.TrimSilence ? MsOf(notes.Min(n => n.Tick)) : 0.0;
		foreach (var group in notes.GroupBy(n => (n.Track, n.Channel)).OrderBy(g => g.Key.Channel == 9 ? 1 : 0).ThenBy(g => g.Key.Track))
		{
			List<MidiNote> list = group.ToList();
			bool drums = group.Key.Channel == 9;
			if (drums && !options.Drums)
			{
				continue;
			}
			SongInstrument instrument = drums ? SongInstrument.Drums : options.Pick(list.GroupBy(n => n.Program).OrderByDescending(g => g.Count()).First().Key);
			SongTrack t = new SongTrack
			{
				Instrument = instrument,
				Name = trackNames.TryGetValue(group.Key.Track, out string name) ? name : ""
			};
			int shift = drums ? 0 : Arranger.BestShift(list.Select(n => n.Pitch), instrument);
			foreach (MidiNote n in list)
			{
				int key;
				if (drums)
				{
					key = Instruments.GmDrumToKey(n.Pitch);
					if (key < 0)
					{
						continue;
					}
				}
				else
				{
					key = SongFormat.Fold(n.Pitch + shift - Instruments.BaseMidi(instrument));
				}
				int at = (int)Math.Round((MsOf(n.Tick) - offset) / tickMs);
				t.Notes.Add(new SongNote(Math.Max(0, at), key, Arranger.Velocity(n.Velocity / 127f)));
			}
			t.Sort();
			if (t.Notes.Count > 0)
			{
				song.Tracks.Add(t);
			}
		}
		if (song.Tracks.Count == 0)
		{
			throw new InvalidDataException("Nothing in this MIDI file could be played.");
		}
		Arranger.Finish(song);
		return song;
	}

	private static int BigInt(byte[] d, int i) => (d[i] << 24) | (d[i + 1] << 16) | (d[i + 2] << 8) | d[i + 3];

	private static int BigShort(byte[] d, int i) => (d[i] << 8) | d[i + 1];

	private static long ReadVar(byte[] d, ref int p)
	{
		long value = 0;
		for (int i = 0; i < 4 && p < d.Length; i++)
		{
			byte b = d[p++];
			value = (value << 7) | (uint)(b & 0x7F);
			if ((b & 0x80) == 0)
			{
				break;
			}
		}
		return value;
	}

	public static byte[] Write(Song song)
	{
		const int ppq = 480;
		using MemoryStream ms = new MemoryStream();
		using BinaryWriter w = new BinaryWriter(ms);
		void Big32(int v)
		{
			w.Write((byte)(v >> 24));
			w.Write((byte)(v >> 16));
			w.Write((byte)(v >> 8));
			w.Write((byte)v);
		}
		void Big16(int v)
		{
			w.Write((byte)(v >> 8));
			w.Write((byte)v);
		}
		w.Write(Encoding.ASCII.GetBytes("MThd"));
		Big32(6);
		Big16(1);
		Big16(song.Tracks.Count + 1);
		Big16(ppq);
		List<byte[]> chunks = new List<byte[]>();
		using (MemoryStream t0 = new MemoryStream())
		{
			int micros = (int)Math.Round(60000000.0 / Math.Max(1.0, song.Bpm));
			WriteVar(t0, 0);
			t0.Write(new byte[] { 0xFF, 0x51, 0x03, (byte)(micros >> 16), (byte)(micros >> 8), (byte)micros }, 0, 6);
			byte[] titleBytes = Encoding.UTF8.GetBytes(song.Title ?? "");
			WriteVar(t0, 0);
			t0.WriteByte(0xFF);
			t0.WriteByte(0x03);
			WriteVar(t0, titleBytes.Length);
			t0.Write(titleBytes, 0, titleBytes.Length);
			WriteVar(t0, 0);
			t0.Write(new byte[] { 0xFF, 0x2F, 0x00 }, 0, 3);
			chunks.Add(t0.ToArray());
		}
		int channel = 0;
		foreach (SongTrack track in song.Tracks)
		{
			int ch = (track.Instrument == SongInstrument.Drums) ? 9 : channel;
			if (track.Instrument != SongInstrument.Drums)
			{
				channel = (channel + 1) % 16;
				if (channel == 9)
				{
					channel = 10;
				}
			}
			int program = track.Instrument switch
			{
				SongInstrument.Bell => 14,
				SongInstrument.Axe => 30,
				SongInstrument.Guitar => 25,
				_ => 46
			};
			List<(long Tick, byte[] Event)> events = new List<(long, byte[])>();
			events.Add((0, new byte[] { (byte)(0xC0 | ch), (byte)program }));
			double perTick = (double)ppq / Math.Max(1, song.TicksPerBeat);
			foreach (SongNote n in track.Notes)
			{
				List<int> pitches = new List<int>();
				if (track.Instrument == SongInstrument.Drums)
				{
					pitches.Add(new[] { 36, 45, 48, 50, 38, 41, 42, 46, 49, 55 }[Math.Max(0, Math.Min(9, n.Key))]);
				}
				else if (track.Instrument == SongInstrument.Guitar)
				{
					pitches.AddRange(new[] { new[] { 55, 59, 62 }, new[] { 57, 60, 64 }, new[] { 59, 62, 66 }, new[] { 60, 64, 67 }, new[] { 62, 66, 69 }, new[] { 64, 67, 71 } }[Math.Max(0, Math.Min(5, n.Key))]);
				}
				else
				{
					pitches.Add(Instruments.BaseMidi(track.Instrument) + n.Key);
				}
				long on = (long)Math.Round(n.Tick * perTick);
				long off = on + Math.Max(1, (long)Math.Round(Instruments.SoundLengthMs(track.Instrument, n.Key) / song.TickMs * perTick));
				byte velocity = (byte)Math.Max(1, Math.Min(127, n.Velocity * 127 / 100));
				foreach (int pitch in pitches)
				{
					events.Add((on, new byte[] { (byte)(0x90 | ch), (byte)pitch, velocity }));
					events.Add((off, new byte[] { (byte)(0x80 | ch), (byte)pitch, 0 }));
				}
			}
			events = events.OrderBy(e => e.Tick).ThenBy(e => (e.Event[0] & 0xF0) == 0x80 ? 0 : 1).ToList();
			using MemoryStream body = new MemoryStream();
			byte[] name = Encoding.UTF8.GetBytes(track.Title);
			WriteVar(body, 0);
			body.WriteByte(0xFF);
			body.WriteByte(0x03);
			WriteVar(body, name.Length);
			body.Write(name, 0, name.Length);
			long last = 0;
			foreach ((long tick, byte[] ev) in events)
			{
				WriteVar(body, tick - last);
				body.Write(ev, 0, ev.Length);
				last = tick;
			}
			WriteVar(body, 0);
			body.Write(new byte[] { 0xFF, 0x2F, 0x00 }, 0, 3);
			chunks.Add(body.ToArray());
		}
		foreach (byte[] chunk in chunks)
		{
			w.Write(Encoding.ASCII.GetBytes("MTrk"));
			Big32(chunk.Length);
			w.Write(chunk);
		}
		w.Flush();
		return ms.ToArray();
	}

	private static void WriteVar(Stream s, long value)
	{
		value = Math.Max(0, value);
		Stack<byte> bytes = new Stack<byte>();
		bytes.Push((byte)(value & 0x7F));
		value >>= 7;
		while (value > 0)
		{
			bytes.Push((byte)((value & 0x7F) | 0x80));
			value >>= 7;
		}
		while (bytes.Count > 0)
		{
			s.WriteByte(bytes.Pop());
		}
	}
}
