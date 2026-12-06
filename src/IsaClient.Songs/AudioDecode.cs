using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace IsaClient.Songs;

public static class AudioDecode
{
	[StructLayout(LayoutKind.Explicit, Size = 16)]
	private struct PropVariant
	{
		[FieldOffset(0)]
		public ushort Vt;

		[FieldOffset(8)]
		public long HVal;
	}

	[ComImport]
	[Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IMFSourceReader
	{
		[PreserveSig]
		int GetStreamSelection(int streamIndex, [MarshalAs(UnmanagedType.Bool)] out bool selected);

		[PreserveSig]
		int SetStreamSelection(int streamIndex, [MarshalAs(UnmanagedType.Bool)] bool selected);

		[PreserveSig]
		int GetNativeMediaType(int streamIndex, int mediaTypeIndex, out IMFMediaType mediaType);

		[PreserveSig]
		int GetCurrentMediaType(int streamIndex, out IMFMediaType mediaType);

		[PreserveSig]
		int SetCurrentMediaType(int streamIndex, IntPtr reserved, IMFMediaType mediaType);

		[PreserveSig]
		int SetCurrentPosition([MarshalAs(UnmanagedType.LPStruct)] Guid timeFormat, ref PropVariant position);

		[PreserveSig]
		int ReadSample(int streamIndex, int controlFlags, out int actualStreamIndex, out int streamFlags, out long timestamp, out IMFSample sample);
	}

	[ComImport]
	[Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IMFMediaType
	{
		void GetItem();

		void GetItemType();

		void CompareItem();

		void Compare();

		[PreserveSig]
		int GetUINT32([MarshalAs(UnmanagedType.LPStruct)] Guid key, out int value);

		void GetUINT64();

		void GetDouble();

		void GetGUID();

		void GetStringLength();

		void GetString();

		void GetAllocatedString();

		void GetBlobSize();

		void GetBlob();

		void GetAllocatedBlob();

		void GetUnknown();

		void SetItem();

		void DeleteItem();

		void DeleteAllItems();

		[PreserveSig]
		int SetUINT32([MarshalAs(UnmanagedType.LPStruct)] Guid key, int value);

		void SetUINT64();

		void SetDouble();

		[PreserveSig]
		int SetGUID([MarshalAs(UnmanagedType.LPStruct)] Guid key, [MarshalAs(UnmanagedType.LPStruct)] Guid value);
	}

	[ComImport]
	[Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IMFSample
	{
		void GetItem();

		void GetItemType();

		void CompareItem();

		void Compare();

		void GetUINT32();

		void GetUINT64();

		void GetDouble();

		void GetGUID();

		void GetStringLength();

		void GetString();

		void GetAllocatedString();

		void GetBlobSize();

		void GetBlob();

		void GetAllocatedBlob();

		void GetUnknown();

		void SetItem();

		void DeleteItem();

		void DeleteAllItems();

		void SetUINT32();

		void SetUINT64();

		void SetDouble();

		void SetGUID();

		void SetString();

		void SetBlob();

		void SetUnknown();

		void LockStore();

		void UnlockStore();

		void GetCount();

		void GetItemByIndex();

		void CopyAllItems();

		void GetSampleFlags();

		void SetSampleFlags();

		void GetSampleTime();

		void SetSampleTime();

		void GetSampleDuration();

		void SetSampleDuration();

		void GetBufferCount();

		void GetBufferByIndex();

		[PreserveSig]
		int ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
	}

	[ComImport]
	[Guid("045FA593-8799-42b8-BC8D-8968C6453507")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IMFMediaBuffer
	{
		[PreserveSig]
		int Lock(out IntPtr buffer, out int maxLength, out int currentLength);

		[PreserveSig]
		int Unlock();

		[PreserveSig]
		int GetCurrentLength(out int length);
	}

	[DllImport("mfplat.dll", ExactSpelling = true)]
	private static extern int MFStartup(int version, int flags);

	[DllImport("mfplat.dll", ExactSpelling = true)]
	private static extern int MFShutdown();

	[DllImport("mfplat.dll", ExactSpelling = true)]
	private static extern int MFCreateMediaType(out IMFMediaType mediaType);

	[DllImport("mfreadwrite.dll", ExactSpelling = true)]
	private static extern int MFCreateSourceReaderFromURL([MarshalAs(UnmanagedType.LPWStr)] string url, IntPtr attributes, out IMFSourceReader reader);

	private const int FirstAudioStream = -3;

	private const int AllStreams = -2;

	private static readonly Guid MajorType = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");

	private static readonly Guid SubType = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");

	private static readonly Guid AudioMajor = new Guid("73647561-0000-0010-8000-00AA00389B71");

	private static readonly Guid FloatFormat = new Guid("00000003-0000-0010-8000-00AA00389B71");

	private static readonly Guid Channels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");

	private static readonly Guid Rate = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");

	private static readonly Guid Bits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");

	public static float[] Mono(string path, int targetRate, double startSeconds, double durationSeconds, Func<bool> cancel, Action<float> progress)
	{
		if (!IsaClient.Core.HostOS.IsWindows)
		{
			if (Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase))
			{
				return Resample(Vorbis(path, out int oggRate), oggRate, targetRate, startSeconds, durationSeconds);
			}
			return DecodeFfmpeg(path, targetRate, startSeconds, durationSeconds, cancel, progress);
		}
		float[] result = null;
		Exception failure = null;
		System.Threading.Thread thread = new System.Threading.Thread(delegate()
		{
			try
			{
				result = DecodeMf(path, targetRate, startSeconds, durationSeconds, cancel, progress);
			}
			catch (Exception ex)
			{
				failure = ex;
			}
		});
		thread.SetApartmentState(System.Threading.ApartmentState.MTA);
		thread.IsBackground = true;
		thread.Start();
		thread.Join();
		if (failure != null)
		{
			string ext = Path.GetExtension(path).ToLowerInvariant();
			if (ext == ".ogg")
			{
				return Resample(Vorbis(path, out int rate), rate, targetRate, startSeconds, durationSeconds);
			}
			throw failure;
		}
		return result;
	}

	private static float[] DecodeMf(string path, int targetRate, double startSeconds, double durationSeconds, Func<bool> cancel, Action<float> progress)
	{
		int hr = MFStartup(0x20070, 0);
		if (hr < 0)
		{
			throw new InvalidOperationException("Windows Media Foundation is not available.");
		}
		IMFSourceReader reader = null;
		try
		{
			hr = MFCreateSourceReaderFromURL(path, IntPtr.Zero, out reader);
			if (hr < 0)
			{
				throw new InvalidDataException("Windows can't open this audio file (0x" + hr.ToString("X8") + ").");
			}
			reader.SetStreamSelection(AllStreams, false);
			reader.SetStreamSelection(FirstAudioStream, true);
			MFCreateMediaType(out IMFMediaType request);
			request.SetGUID(MajorType, AudioMajor);
			request.SetGUID(SubType, FloatFormat);
			request.SetUINT32(Bits, 32);
			hr = reader.SetCurrentMediaType(FirstAudioStream, IntPtr.Zero, request);
			Marshal.ReleaseComObject(request);
			if (hr < 0)
			{
				throw new InvalidDataException("This audio format is not supported by Windows.");
			}
			reader.GetCurrentMediaType(FirstAudioStream, out IMFMediaType current);
			current.GetUINT32(Channels, out int channels);
			current.GetUINT32(Rate, out int rate);
			Marshal.ReleaseComObject(current);
			if (channels < 1 || rate < 4000)
			{
				throw new InvalidDataException("Unsupported audio layout.");
			}
			if (startSeconds > 0)
			{
				PropVariant at = new PropVariant { Vt = 20, HVal = (long)(startSeconds * 10000000.0) };
				reader.SetCurrentPosition(Guid.Empty, ref at);
			}
			long limit = (durationSeconds > 0) ? (long)(durationSeconds * rate) : long.MaxValue;
			List<float> mono = new List<float>(rate * 60);
			while (mono.Count < limit)
			{
				if (cancel != null && cancel())
				{
					throw new OperationCanceledException();
				}
				hr = reader.ReadSample(FirstAudioStream, 0, out _, out int flags, out _, out IMFSample sample);
				if (hr < 0)
				{
					throw new InvalidDataException("The audio could not be read (0x" + hr.ToString("X8") + ").");
				}
				if (sample != null)
				{
					sample.ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
					buffer.Lock(out IntPtr data, out _, out int bytes);
					int count = bytes / 4;
					float[] block = new float[count];
					Marshal.Copy(data, block, 0, count);
					buffer.Unlock();
					Marshal.ReleaseComObject(buffer);
					Marshal.ReleaseComObject(sample);
					for (int i = 0; i + channels <= count && mono.Count < limit; i += channels)
					{
						float sum = 0f;
						for (int c = 0; c < channels; c++)
						{
							sum += block[i + c];
						}
						mono.Add(sum / channels);
					}
					if (mono.Count % (rate * 10) < count / channels)
					{
						progress?.Invoke(Math.Min(0.95f, mono.Count / (float)(rate * 240)));
					}
				}
				if ((flags & 0x2) != 0)
				{
					break;
				}
			}
			return Resample(mono.ToArray(), rate, targetRate, 0, 0);
		}
		finally
		{
			if (reader != null)
			{
				Marshal.ReleaseComObject(reader);
			}
			MFShutdown();
		}
	}

	private static float[] Vorbis(string path, out int rate)
	{
		using NVorbis.VorbisReader reader = new NVorbis.VorbisReader(path);
		rate = reader.SampleRate;
		int channels = reader.Channels;
		List<float> mono = new List<float>();
		float[] buffer = new float[channels * 4096];
		int read;
		while ((read = reader.ReadSamples(buffer, 0, buffer.Length)) > 0)
		{
			for (int i = 0; i + channels <= read; i += channels)
			{
				float sum = 0f;
				for (int c = 0; c < channels; c++)
				{
					sum += buffer[i + c];
				}
				mono.Add(sum / channels);
			}
		}
		return mono.ToArray();
	}

	private static float[] DecodeFfmpeg(string path, int targetRate, double startSeconds, double durationSeconds, Func<bool> cancel, Action<float> progress)
	{
		if (!IsaClient.Core.FfmpegTool.EnsureNow(null))
		{
			throw new InvalidOperationException("ffmpeg is needed to read this file on " + IsaClient.Core.HostOS.Name + ": install it with your package manager");
		}
		double total = durationSeconds;
		if (total <= 0)
		{
			TimeSpan length = IsaClient.Core.FfmpegTool.Probe(path).Duration;
			total = Math.Max(0.0, length.TotalSeconds - Math.Max(0.0, startSeconds));
		}
		string output = "-vn -ac 1 -ar " + targetRate + " -f f32le -acodec pcm_f32le";
		if (durationSeconds > 0)
		{
			output = "-t " + durationSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " " + output;
		}
		System.Diagnostics.Process process = IsaClient.Core.FfmpegTool.Decode(path, TimeSpan.FromSeconds(Math.Max(0.0, startSeconds)), output);
		try
		{
			Stream pcm = process.StandardOutput.BaseStream;
			List<float> samples = new List<float>(Math.Max(1024, (int)(total * targetRate)));
			byte[] buffer = new byte[65536];
			int carry = 0;
			int read;
			while ((read = pcm.Read(buffer, carry, buffer.Length - carry)) > 0)
			{
				if (cancel != null && cancel())
				{
					throw new OperationCanceledException();
				}
				int available = carry + read;
				int whole = available - available % 4;
				for (int i = 0; i < whole; i += 4)
				{
					samples.Add(BitConverter.ToSingle(buffer, i));
				}
				carry = available - whole;
				if (carry > 0)
				{
					Buffer.BlockCopy(buffer, whole, buffer, 0, carry);
				}
				if (total > 0)
				{
					progress?.Invoke((float)Math.Min(1.0, samples.Count / (total * targetRate)));
				}
			}
			process.WaitForExit(5000);
			if (samples.Count == 0)
			{
				throw new InvalidDataException("ffmpeg could not read this file");
			}
			return samples.ToArray();
		}
		finally
		{
			IsaClient.Core.FfmpegTool.Kill(process);
		}
	}

	public static float[] Resample(float[] input, int from, int to, double startSeconds, double durationSeconds)
	{
		if (startSeconds > 0 || durationSeconds > 0)
		{
			int first = (int)Math.Min(input.Length, Math.Max(0.0, startSeconds) * from);
			int count = (durationSeconds > 0) ? (int)Math.Min(input.Length - first, durationSeconds * from) : (input.Length - first);
			float[] cut = new float[Math.Max(0, count)];
			Array.Copy(input, first, cut, 0, cut.Length);
			input = cut;
		}
		if (from == to)
		{
			return input;
		}
		double ratio = (double)to / from;
		int outLength = (int)(input.Length * ratio);
		float[] output = new float[outLength];
		double cutoff = Math.Min(1.0, ratio) * 0.95;
		const int half = 16;
		double step = 1.0 / ratio;
		System.Threading.Tasks.Parallel.For(0, (outLength + 4095) / 4096, block =>
		{
			int end = Math.Min(outLength, (block + 1) * 4096);
			for (int n = block * 4096; n < end; n++)
			{
				double center = n * step;
				int c = (int)Math.Floor(center);
				double sum = 0.0;
				double weights = 0.0;
				for (int k = c - half + 1; k <= c + half; k++)
				{
					if (k < 0 || k >= input.Length)
					{
						continue;
					}
					double x = center - k;
					double sinc = (Math.Abs(x) < 1e-9) ? 1.0 : (Math.Sin(Math.PI * x * cutoff) / (Math.PI * x * cutoff));
					double w = 0.42 + 0.5 * Math.Cos(Math.PI * x / half) + 0.08 * Math.Cos(2.0 * Math.PI * x / half);
					double weight = sinc * w;
					sum += input[k] * weight;
					weights += weight;
				}
				output[n] = (weights != 0.0) ? (float)(sum / weights) : 0f;
			}
		});
		return output;
	}
}
