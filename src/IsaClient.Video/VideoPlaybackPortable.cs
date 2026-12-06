using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using IsaClient.Core;

namespace IsaClient.Video;

internal sealed partial class VideoPlayback
{
	private const int PortableFps = 30;

	private const int PortableMaxWidth = 1280;

	private const int PortableRate = 48000;

	private static FfmpegTool.Info ProbeInput(string input)
	{
		if (!FfmpegTool.EnsureNow(null))
		{
			throw new InvalidOperationException("ffmpeg is needed to play videos on " + HostOS.Name + ": install it with your package manager");
		}
		return FfmpegTool.Probe(input);
	}

	private void RunVideoPortable()
	{
		Process decoder = null;
		try
		{
			string input = _videoInput.FfmpegInput();
			FfmpegTool.Info info = ProbeInput(input);
			if (!info.HasVideo || info.Width <= 0 || info.Height <= 0)
			{
				throw new InvalidOperationException("This file has no picture");
			}
			if (info.Duration > TimeSpan.Zero)
			{
				SetDuration(info.Duration);
			}
			int width = Math.Min(PortableMaxWidth, info.Width) & ~1;
			int height = Math.Max(2, (int)Math.Round((double)info.Height * width / info.Width)) & ~1;
			VideoWidth = width;
			VideoHeight = height;
			int frameBytes = width * height * 4;
			byte[] frame = new byte[frameBytes];
			long start = Math.Max(0L, Interlocked.Exchange(ref _videoSeek, -1L));
			if (start == 0)
			{
				start = Math.Max(0L, PositionTicks);
			}
			while (!_stop)
			{
				FfmpegTool.Kill(decoder);
				decoder = FfmpegTool.Decode(input, TimeSpan.FromTicks(start), "-an -sn -vf fps=" + PortableFps + ",scale=" + width + ":" + height + " -f rawvideo -pix_fmt rgba");
				Stream pixels = decoder.StandardOutput.BaseStream;
				_videoDone = false;
				bool showNext = true;
				long index = 0;
				long restart = -1;
				while (!_stop)
				{
					long seek = Interlocked.Exchange(ref _videoSeek, -1L);
					if (seek >= 0)
					{
						restart = seek;
						break;
					}
					if (!ReadFully(pixels, frame, frameBytes))
					{
						_videoDone = true;
						if (_audioState != 1 || _audioDone)
						{
							CheckFinished();
						}
						while (!_stop && (restart = Interlocked.Exchange(ref _videoSeek, -1L)) < 0)
						{
							Thread.Sleep(20);
						}
						break;
					}
					long timestamp = start + index * TimeSpan.TicksPerSecond / PortableFps;
					index++;
					if (!showNext && !WaitForClock(timestamp))
					{
						continue;
					}
					PublishRgba(frame, width, height);
					showNext = false;
				}
				if (restart < 0)
				{
					break;
				}
				start = restart;
			}
		}
		catch (Exception ex)
		{
			if (!_stop)
			{
				_error = ex.Message;
				_stop = true;
				Failed?.Invoke(ex.Message);
			}
		}
		finally
		{
			FfmpegTool.Kill(decoder);
		}
	}

	private void PublishRgba(byte[] frame, int width, int height)
	{
		int pixels = width * height;
		uint[] back = _back;
		if (back == null || back.Length < pixels)
		{
			back = new uint[pixels];
		}
		Buffer.BlockCopy(frame, 0, back, 0, pixels * 4);
		for (int i = 0; i < pixels; i++)
		{
			back[i] |= 0xFF000000u;
		}
		lock (_frameLock)
		{
			_back = _front;
			_front = back;
			_frontWidth = width;
			_frontHeight = height;
			_newFrame = true;
		}
		HasPicture = true;
	}

	private static bool ReadFully(Stream stream, byte[] buffer, int count)
	{
		int got = 0;
		while (got < count)
		{
			int n = stream.Read(buffer, got, count - got);
			if (n <= 0)
			{
				return false;
			}
			got += n;
		}
		return true;
	}

	private static string Tempo(float speed)
	{
		if (Math.Abs(speed - 1f) < 0.001f)
		{
			return "";
		}
		string filters = "";
		float left = speed;
		while (left < 0.5f)
		{
			filters += "atempo=0.5,";
			left /= 0.5f;
		}
		while (left > 2f)
		{
			filters += "atempo=2.0,";
			left /= 2f;
		}
		return " -af " + filters + "atempo=" + left.ToString("0.####", CultureInfo.InvariantCulture);
	}

	private void RunAudioPortable()
	{
		Process decoder = null;
		PcmOutput output = null;
		try
		{
			string input;
			FfmpegTool.Info info;
			try
			{
				input = _audioInput.FfmpegInput();
				info = ProbeInput(input);
				if (!info.HasAudio)
				{
					throw new InvalidOperationException("no sound");
				}
			}
			catch (Exception) when (!_stop && HasVideo)
			{
				_audioState = 2;
				UseFreeClock();
				return;
			}
			if (info.Duration > TimeSpan.Zero)
			{
				SetDuration(info.Duration);
			}
			output = new PcmOutput(PortableRate, 2);
			const int Queue = 4;
			int frames = PortableRate / 20;
			short[] samples = new short[frames * 2];
			byte[] raw = new byte[samples.Length * 2];
			long baseTicks = Math.Max(0L, Interlocked.Exchange(ref _audioSeek, -1L));
			if (baseTicks == 0)
			{
				baseTicks = Math.Max(0L, _clockTicks);
			}
			float segmentSpeed = _speed;
			bool restart = true;
			bool endOfStream = false;
			bool pausedOut = false;
			Stream pcm = null;
			_audioState = 1;
			while (!_stop)
			{
				long seek = Interlocked.Exchange(ref _audioSeek, -1L);
				if (seek < 0 && _speedChanged)
				{
					_speedChanged = false;
					seek = PositionTicks;
				}
				if (seek >= 0)
				{
					baseTicks = seek;
					restart = true;
				}
				if (restart)
				{
					restart = false;
					FfmpegTool.Kill(decoder);
					output.Reset();
					segmentSpeed = _speed;
					decoder = FfmpegTool.Decode(input, TimeSpan.FromTicks(baseTicks), "-vn -sn" + Tempo(segmentSpeed) + " -f s16le -acodec pcm_s16le -ac 2 -ar " + PortableRate);
					pcm = decoder.StandardOutput.BaseStream;
					endOfStream = false;
					_audioDone = false;
					SetClockFromSound(baseTicks, running: false);
					if (pausedOut)
					{
						output.Pause();
					}
				}
				if (_paused != pausedOut)
				{
					pausedOut = _paused;
					if (pausedOut)
					{
						output.Pause();
					}
					else
					{
						output.Resume();
					}
				}
				int queued = output.Queued;
				while (!endOfStream && queued < Queue && !_stop)
				{
					int got = 0;
					while (got < raw.Length)
					{
						int n = pcm.Read(raw, got, raw.Length - got);
						if (n <= 0)
						{
							break;
						}
						got += n;
					}
					got -= got % 4;
					if (got == 0)
					{
						endOfStream = true;
						break;
					}
					Buffer.BlockCopy(raw, 0, samples, 0, got);
					int count = got / 2;
					float volume = _volume * _volume;
					if (volume < 0.999f)
					{
						for (int i = 0; i < count; i++)
						{
							samples[i] = (short)(samples[i] * volume);
						}
					}
					output.Submit(samples, count);
					queued++;
				}
				queued = output.Queued;
				long played = output.PlayedFrames * TimeSpan.TicksPerSecond / PortableRate;
				SetClockFromSound(baseTicks + (long)(played * segmentSpeed), queued > 0 && !pausedOut);
				_audioStarved = queued == 0 && !endOfStream;
				if (endOfStream && queued == 0 && !_audioDone)
				{
					_audioDone = true;
					UseFreeClockAfterSound();
					if (_videoDone || !HasVideo)
					{
						CheckFinished();
					}
				}
				Thread.Sleep(8);
			}
		}
		catch (Exception ex)
		{
			if (!_stop)
			{
				_error = ex.Message;
				_stop = true;
				Failed?.Invoke(ex.Message);
			}
		}
		finally
		{
			FfmpegTool.Kill(decoder);
			output?.Dispose();
		}
	}
}
