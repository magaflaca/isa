using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace IsaClient.Songs;

public static class DrumFinder
{
	private const int Size = 1024;

	private const int Hop = 256;

	private const int Bins = Size / 2 + 1;

	public static float PercussiveShare { get; private set; }

	public static List<(double Time, int Key, float Strength)> Find(float[] audio, int rate, bool force, Func<bool> cancel)
	{
		List<(double, int, float)> hits = new List<(double, int, float)>();
		int frames = (audio.Length - Size) / Hop + 1;
		if (frames < 32)
		{
			return hits;
		}
		float[][] mag = Spectrogram(audio, frames);
		if (cancel != null && cancel())
		{
			throw new OperationCanceledException();
		}
		float[][] percussive = Separate(mag, frames, out float share);
		PercussiveShare = share;
		if (!force && share < 0.09f)
		{
			return hits;
		}
		double binHz = (double)rate / Size;
		int Band(double hz) => Math.Max(1, Math.Min(Bins - 1, (int)Math.Round(hz / binHz)));
		float[] low = BandSum(percussive, frames, Band(35), Band(130));
		float[] mid = BandSum(percussive, frames, Band(150), Band(1500));
		float[] noise = BandSum(percussive, frames, Band(2000), Band(6000));
		float[] high = BandSum(percussive, frames, Band(7000), Bins - 1);
		float[] flux = new float[frames];
		for (int t = 1; t < frames; t++)
		{
			double sum = 0;
			float[] now = percussive[t];
			float[] before = percussive[t - 1];
			for (int b = 1; b < Bins; b++)
			{
				double d = Math.Log(1.0 + now[b] * 10.0) - Math.Log(1.0 + before[b] * 10.0);
				if (d > 0)
				{
					sum += d;
				}
			}
			flux[t] = (float)sum;
		}
		float fluxMax = flux.Max();
		if (fluxMax <= 0f)
		{
			return hits;
		}
		for (int t = 0; t < frames; t++)
		{
			flux[t] /= fluxMax;
		}
		List<int> onsets = new List<int>();
		int wait = 0;
		for (int t = 3; t < frames - 3; t++)
		{
			if (wait > 0)
			{
				wait--;
				continue;
			}
			float v = flux[t];
			bool peak = true;
			for (int k = -3; k <= 3 && peak; k++)
			{
				if (k != 0 && flux[t + k] > v)
				{
					peak = false;
				}
			}
			if (!peak)
			{
				continue;
			}
			double mean = 0;
			int from = Math.Max(0, t - 10);
			int to = Math.Min(frames, t + 4);
			for (int k = from; k < to; k++)
			{
				mean += flux[k];
			}
			mean /= Math.Max(1, to - from);
			if (v > mean + 0.07)
			{
				onsets.Add(t);
				wait = 3;
			}
		}
		if (onsets.Count == 0)
		{
			return hits;
		}
		float Peak(float[] band, int t)
		{
			float m = 0f;
			for (int k = t; k < Math.Min(band.Length, t + 4); k++)
			{
				m = Math.Max(m, band[k]);
			}
			return m;
		}
		List<float[]> feats = onsets.Select(t => new[] { Peak(low, t), Peak(mid, t), Peak(noise, t), Peak(high, t) }).ToList();
		float[] reference = new float[4];
		for (int b = 0; b < 4; b++)
		{
			List<float> column = feats.Select(f => f[b]).OrderBy(v => v).ToList();
			reference[b] = column[(int)Math.Round((column.Count - 1) * 0.9)] + 1e-9f;
		}
		int decay = (int)(0.35 * rate / Hop);
		for (int i = 0; i < onsets.Count; i++)
		{
			int t = onsets[i];
			float l = feats[i][0] / reference[0];
			float m = feats[i][1] / reference[1];
			float n = feats[i][2] / reference[2];
			float h = feats[i][3] / reference[3];
			double time = t * Hop / (double)rate;
			float strength = Math.Min(1f, Math.Max(Math.Max(l, m), Math.Max(n, h)));
			if (l > 0.45f && l >= 0.7f * Math.Max(m, n))
			{
				hits.Add((time, 0, strength));
			}
			if (m > 0.4f && n > 0.35f && m >= 0.6f * l)
			{
				hits.Add((time, 4, strength));
			}
			if (h > 0.35f)
			{
				float later = high[Math.Min(t + decay, frames - 1)] / (Peak(high, t) + 1e-9f);
				hits.Add((time, (later > 0.45f && h > 0.8f) ? 8 : 6, strength));
			}
		}
		return hits;
	}

	private static float[] BandSum(float[][] spec, int frames, int from, int to)
	{
		float[] band = new float[frames];
		for (int t = 0; t < frames; t++)
		{
			float sum = 0f;
			for (int b = from; b < to; b++)
			{
				sum += spec[t][b];
			}
			band[t] = sum;
		}
		return band;
	}

	private static float[][] Spectrogram(float[] audio, int frames)
	{
		float[] window = new float[Size];
		for (int i = 0; i < Size; i++)
		{
			window[i] = (float)(0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / Size));
		}
		float[][] mag = new float[frames][];
		Parallel.For(0, frames, () => (new double[Size], new double[Size]), (t, _, buffers) =>
		{
			(double[] re, double[] im) = buffers;
			int start = t * Hop;
			for (int i = 0; i < Size; i++)
			{
				re[i] = audio[start + i] * window[i];
				im[i] = 0.0;
			}
			Fft(re, im);
			float[] row = new float[Bins];
			for (int b = 0; b < Bins; b++)
			{
				row[b] = (float)Math.Sqrt(re[b] * re[b] + im[b] * im[b]);
			}
			mag[t] = row;
			return buffers;
		}, _ => { });
		return mag;
	}

	private static float[][] Separate(float[][] mag, int frames, out float share)
	{
		const int span = 8;
		float[][] percussive = new float[frames][];
		double total = 0;
		double perc = 0;
		object sync = new object();
		Parallel.For(0, frames, () => (new float[span * 2 + 1], new float[span * 2 + 1], 0.0, 0.0), (t, _, state) =>
		{
			(float[] timeWin, float[] freqWin, double tot, double per) = state;
			float[] row = new float[Bins];
			for (int b = 0; b < Bins; b++)
			{
				int n = 0;
				for (int k = -span; k <= span; k++)
				{
					int tt = t + k;
					if (tt >= 0 && tt < frames)
					{
						timeWin[n++] = mag[tt][b];
					}
				}
				float harmonic = Median(timeWin, n);
				n = 0;
				for (int k = -span; k <= span; k++)
				{
					int bb = b + k;
					if (bb >= 0 && bb < Bins)
					{
						freqWin[n++] = mag[t][bb];
					}
				}
				float hit = Median(freqWin, n);
				float h2 = harmonic * harmonic;
				float p2 = hit * hit;
				float mask = (h2 + p2 > 0f) ? (p2 / (h2 + p2)) : 0f;
				float v = mag[t][b];
				row[b] = v * mask;
				tot += v * v;
				per += row[b] * row[b];
			}
			percussive[t] = row;
			return (timeWin, freqWin, tot, per);
		}, state =>
		{
			lock (sync)
			{
				total += state.Item3;
				perc += state.Item4;
			}
		});
		share = (total > 0) ? (float)(perc / total) : 0f;
		return percussive;
	}

	private static float Median(float[] values, int count)
	{
		Array.Sort(values, 0, count);
		return values[count / 2];
	}

	private static void Fft(double[] re, double[] im)
	{
		int n = re.Length;
		for (int i = 1, j = 0; i < n; i++)
		{
			int bit = n >> 1;
			for (; (j & bit) != 0; bit >>= 1)
			{
				j ^= bit;
			}
			j ^= bit;
			if (i < j)
			{
				(re[i], re[j]) = (re[j], re[i]);
				(im[i], im[j]) = (im[j], im[i]);
			}
		}
		for (int len = 2; len <= n; len <<= 1)
		{
			double angle = -2.0 * Math.PI / len;
			double wr = Math.Cos(angle);
			double wi = Math.Sin(angle);
			for (int i = 0; i < n; i += len)
			{
				double cr = 1.0;
				double ci = 0.0;
				for (int k = 0; k < len / 2; k++)
				{
					int a = i + k;
					int b = a + len / 2;
					double tr = re[b] * cr - im[b] * ci;
					double ti = re[b] * ci + im[b] * cr;
					re[b] = re[a] - tr;
					im[b] = im[a] - ti;
					re[a] += tr;
					im[a] += ti;
					double next = cr * wr - ci * wi;
					ci = cr * wi + ci * wr;
					cr = next;
				}
			}
		}
	}
}
