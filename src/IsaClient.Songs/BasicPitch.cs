using System;
using System.Collections.Generic;
using System.IO;

namespace IsaClient.Songs;

public static class BasicPitch
{
	public const int SampleRate = 22050;

	private const int Hop = 256;

	private const int WindowSamples = SampleRate * 2 - Hop;

	private const int WindowFrames = 172;

	private const int OverlapFrames = 30;

	private const int OverlapSamples = OverlapFrames * Hop;

	private const int HopSamples = WindowSamples - OverlapSamples;

	private const int Bins = 88;

	private const int MidiOffset = 21;

	private const int EnergyTolerance = 11;

	private const int Batch = 4;

	private const double FramesPerSecond = SampleRate / (double)Hop;

	public sealed class Settings
	{
		public float Onset = 0.5f;

		public float Frame = 0.3f;

		public double MinNoteMs = 80;

		public double MinHz = 40;

		public double MaxHz = 2200;

		public static Settings ForDetail(int detail) => detail switch
		{
			0 => new Settings { Onset = 0.6f, Frame = 0.35f, MinNoteMs = 120 },
			2 => new Settings { Onset = 0.4f, Frame = 0.25f, MinNoteMs = 58 },
			_ => new Settings()
		};
	}

	private static byte[] _model;

	public static byte[] Model
	{
		get
		{
			if (_model == null)
			{
				using Stream stream = typeof(BasicPitch).Assembly.GetManifestResourceStream("IsaClient.Assets.BasicPitch.onnx");
				if (stream == null)
				{
					throw new FileNotFoundException("The note model is missing from this build.");
				}
				using MemoryStream ms = new MemoryStream();
				stream.CopyTo(ms);
				_model = ms.ToArray();
			}
			return _model;
		}
	}

	public static List<HeardNote> Transcribe(float[] audio, Settings settings, Action<float> progress, Func<bool> cancel)
	{
		Predict(audio, progress, cancel, out float[] notes, out float[] onsets, out int frames);
		return Notes(notes, onsets, frames, settings);
	}

	public static void Predict(float[] audio, Action<float> progress, Func<bool> cancel, out float[] notes, out float[] onsets, out int frames)
	{
		int length = audio.Length;
		float[] padded = new float[OverlapSamples / 2 + length];
		Array.Copy(audio, 0, padded, OverlapSamples / 2, length);
		List<int> starts = new List<int>();
		for (int i = 0; i < padded.Length; i += HopSamples)
		{
			starts.Add(i);
		}
		int keep = WindowFrames - OverlapFrames;
		int total = starts.Count * keep;
		frames = (int)Math.Floor(length * (86.0 / SampleRate));
		frames = Math.Min(frames, total);
		notes = new float[Math.Max(0, frames) * Bins];
		onsets = new float[Math.Max(0, frames) * Bins];
		using OnnxRuntime.Session session = new OnnxRuntime.Session(Model, Math.Max(1, Math.Min(4, Environment.ProcessorCount - 1)));
		for (int b = 0; b < starts.Count; b += Batch)
		{
			if (cancel != null && cancel())
			{
				throw new OperationCanceledException();
			}
			int count = Math.Min(Batch, starts.Count - b);
			float[] input = new float[count * WindowSamples];
			for (int w = 0; w < count; w++)
			{
				int start = starts[b + w];
				int n = Math.Min(WindowSamples, padded.Length - start);
				if (n > 0)
				{
					Array.Copy(padded, start, input, w * WindowSamples, n);
				}
			}
			float[][] outputs = session.Run("serving_default_input_2:0", input, new long[] { count, WindowSamples, 1 }, new[] { "StatefulPartitionedCall:1", "StatefulPartitionedCall:2" }, out long[][] shapes);
			int outFrames = (int)shapes[0][1];
			for (int w = 0; w < count; w++)
			{
				for (int f = OverlapFrames / 2; f < outFrames - OverlapFrames / 2; f++)
				{
					int target = (b + w) * keep + (f - OverlapFrames / 2);
					if (target >= frames)
					{
						break;
					}
					Array.Copy(outputs[0], (w * outFrames + f) * Bins, notes, target * Bins, Bins);
					Array.Copy(outputs[1], (w * outFrames + f) * Bins, onsets, target * Bins, Bins);
				}
			}
			progress?.Invoke((float)(b + count) / starts.Count);
		}
	}

	private static double FrameTime(int frame)
	{
		double offset = (Hop / (double)SampleRate) * (WindowFrames - WindowSamples / (double)Hop) + 0.0018;
		return frame * Hop / (double)SampleRate - offset * Math.Floor(frame / (double)WindowFrames);
	}

	private static int Bin(double hz) => (int)Math.Round(69.0 + 12.0 * Math.Log(hz / 440.0, 2.0) - MidiOffset);

	public static List<HeardNote> Notes(float[] frameAct, float[] onsetAct, int frames, Settings settings)
	{
		List<HeardNote> result = new List<HeardNote>();
		if (frames < 3)
		{
			return result;
		}
		float[] framesM = (float[])frameAct.Clone();
		float[] onsets = (float[])onsetAct.Clone();
		int minBin = Math.Max(0, Math.Min(Bins, Bin(settings.MinHz)));
		int maxBin = Math.Max(0, Math.Min(Bins, Bin(settings.MaxHz)));
		for (int t = 0; t < frames; t++)
		{
			for (int f = 0; f < Bins; f++)
			{
				if (f >= maxBin || f < minBin)
				{
					framesM[t * Bins + f] = 0f;
					onsets[t * Bins + f] = 0f;
				}
			}
		}
		float onsetMax = 0f;
		foreach (float v in onsets)
		{
			onsetMax = Math.Max(onsetMax, v);
		}
		float[] diff = new float[frames * Bins];
		float diffMax = 0f;
		for (int t = 2; t < frames; t++)
		{
			for (int f = 0; f < Bins; f++)
			{
				float d1 = framesM[t * Bins + f] - framesM[(t - 1) * Bins + f];
				float d2 = framesM[t * Bins + f] - framesM[(t - 2) * Bins + f];
				float d = Math.Max(0f, Math.Min(d1, d2));
				diff[t * Bins + f] = d;
				diffMax = Math.Max(diffMax, d);
			}
		}
		if (diffMax > 0f)
		{
			float scale = onsetMax / diffMax;
			for (int i = 0; i < onsets.Length; i++)
			{
				onsets[i] = Math.Max(onsets[i], diff[i] * scale);
			}
		}
		int minLength = (int)Math.Round(settings.MinNoteMs / 1000.0 * FramesPerSecond);
		float[] remaining = (float[])framesM.Clone();
		List<(int T, int F)> peaks = new List<(int, int)>();
		for (int t = 1; t < frames - 1; t++)
		{
			for (int f = 0; f < Bins; f++)
			{
				float v = onsets[t * Bins + f];
				if (v >= settings.Onset && v > onsets[(t - 1) * Bins + f] && v > onsets[(t + 1) * Bins + f])
				{
					peaks.Add((t, f));
				}
			}
		}
		for (int p = peaks.Count - 1; p >= 0; p--)
		{
			(int start, int f) = peaks[p];
			if (start >= frames - 1)
			{
				continue;
			}
			int i = start + 1;
			int k = 0;
			while (i < frames - 1 && k < EnergyTolerance)
			{
				k = (remaining[i * Bins + f] < settings.Frame) ? (k + 1) : 0;
				i++;
			}
			i -= k;
			if (i - start <= minLength)
			{
				continue;
			}
			for (int t = start; t < i; t++)
			{
				remaining[t * Bins + f] = 0f;
				if (f < Bins - 1)
				{
					remaining[t * Bins + f + 1] = 0f;
				}
				if (f > 0)
				{
					remaining[t * Bins + f - 1] = 0f;
				}
			}
			result.Add(Make(framesM, start, i, f));
		}
		Melodia(framesM, remaining, frames, settings, minLength, result);
		result.Sort((a, b) => a.Start.CompareTo(b.Start));
		return result;
	}

	private static HeardNote Make(float[] frames, int start, int end, int f)
	{
		double sum = 0;
		for (int t = start; t < end; t++)
		{
			sum += frames[t * Bins + f];
		}
		return new HeardNote
		{
			Start = FrameTime(start),
			End = FrameTime(end),
			Pitch = f + MidiOffset,
			Amplitude = (float)(sum / Math.Max(1, end - start))
		};
	}

	private static void Melodia(float[] frames, float[] remaining, int count, Settings settings, int minLength, List<HeardNote> result)
	{
		List<int> candidates = new List<int>();
		for (int i = 0; i < remaining.Length; i++)
		{
			if (remaining[i] > settings.Frame)
			{
				candidates.Add(i);
			}
		}
		candidates.Sort((a, b) =>
		{
			int c = remaining[b].CompareTo(remaining[a]);
			return (c != 0) ? c : a.CompareTo(b);
		});
		float[] original = (float[])remaining.Clone();
		foreach (int index in candidates)
		{
			if (remaining[index] <= settings.Frame || remaining[index] != original[index])
			{
				continue;
			}
			int mid = index / Bins;
			int f = index % Bins;
			remaining[index] = 0f;
			int i = mid + 1;
			int k = 0;
			while (i < count - 1 && k < EnergyTolerance)
			{
				k = (remaining[i * Bins + f] < settings.Frame) ? (k + 1) : 0;
				Clear(remaining, i, f);
				i++;
			}
			int end = i - 1 - k;
			i = mid - 1;
			k = 0;
			while (i > 0 && k < EnergyTolerance)
			{
				k = (remaining[i * Bins + f] < settings.Frame) ? (k + 1) : 0;
				Clear(remaining, i, f);
				i--;
			}
			int start = i + 1 + k;
			if (end - start <= minLength)
			{
				continue;
			}
			result.Add(Make(frames, start, end, f));
		}
	}

	private static void Clear(float[] remaining, int t, int f)
	{
		remaining[t * Bins + f] = 0f;
		if (f < Bins - 1)
		{
			remaining[t * Bins + f + 1] = 0f;
		}
		if (f > 0)
		{
			remaining[t * Bins + f - 1] = 0f;
		}
	}
}
