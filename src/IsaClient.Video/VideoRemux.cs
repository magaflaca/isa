using System;
using System.IO;
using static IsaClient.Video.MediaInterop;

namespace IsaClient.Video;

/// <summary>
/// Puts a video's picture and sound into one .mp4 file with Media Foundation's sink writer, copying the streams as
/// they are (no encoding, so it takes seconds and loses nothing). YouTube serves them as two files.
/// </summary>
internal static class VideoRemux
{
	/// <summary>Writes <paramref name="output"/>; <paramref name="progress"/> gets 0..1 (by time written).</summary>
	public static void Write(MediaInput video, MediaInput audio, string output, TimeSpan duration, Action<float> progress, Func<bool> cancelled)
	{
		if (!IsaClient.Core.HostOS.IsWindows)
		{
			WriteFfmpeg(video, audio, output, duration, progress, cancelled);
			return;
		}
		IMFSinkWriter writer = null;
		IMFSourceReader videoReader = null;
		IMFSourceReader audioReader = null;
		// The sink picks the container from the extension, so the temporary file ends in ".mp4" too.
		string temp = Path.ChangeExtension(output, ".part.mp4");
		Check(MFStartup(MfVersion, 0), "MFStartup");
		try
		{
			if (File.Exists(temp))
			{
				File.Delete(temp);
			}
			Check(MFCreateAttributes(out var attributes, 1), "MFCreateAttributes");
			attributes.SetUINT32(SinkWriterDisableThrottling, 1);
			Check(MFCreateSinkWriterFromURL(temp, IntPtr.Zero, attributes, out writer), "Could not create the file");
			Release(attributes);
			int videoIndex = -1;
			int audioIndex = -1;
			if (video != null)
			{
				videoReader = OpenStream(video, FirstVideoStream, writer, out videoIndex);
			}
			if (audio != null)
			{
				audioReader = OpenStream(audio, FirstAudioStream, writer, out audioIndex);
			}
			Check(writer.BeginWriting(), "Could not start writing the file");
			long videoTime = (videoReader == null) ? long.MaxValue : 0L;
			long audioTime = (audioReader == null) ? long.MaxValue : 0L;
			while (videoTime != long.MaxValue || audioTime != long.MaxValue)
			{
				if (cancelled())
				{
					throw new OperationCanceledException();
				}
				// Always the stream that is behind, so the file comes out interleaved.
				bool takeVideo = videoTime <= audioTime;
				IMFSourceReader reader = takeVideo ? videoReader : audioReader;
				int stream = takeVideo ? FirstVideoStream : FirstAudioStream;
				int index = takeVideo ? videoIndex : audioIndex;
				Check(reader.ReadSample(stream, 0, out _, out var flags, out var timestamp, out var sample), "Could not read the video");
				if ((flags & EndOfStreamFlag) != 0)
				{
					Release(sample);
					if (takeVideo)
					{
						videoTime = long.MaxValue;
					}
					else
					{
						audioTime = long.MaxValue;
					}
					continue;
				}
				if ((flags & StreamTickFlag) != 0)
				{
					writer.SendStreamTick(index, timestamp);
				}
				if (sample != null)
				{
					Check(writer.WriteSample(index, sample), "Could not write the video");
					Release(sample);
				}
				if (takeVideo)
				{
					videoTime = Math.Max(videoTime, timestamp);
				}
				else
				{
					audioTime = Math.Max(audioTime, timestamp);
				}
				if (duration > TimeSpan.Zero)
				{
					long done = Math.Min(videoTime, audioTime);
					progress?.Invoke(Math.Min(1f, (float)((double)done / duration.Ticks)));
				}
			}
			Check(writer.DoFinalize(), "Could not finish the file");
			Release(writer);
			writer = null;
			if (File.Exists(output))
			{
				File.Delete(output);
			}
			File.Move(temp, output);
			progress?.Invoke(1f);
		}
		finally
		{
			Release(writer);
			Release(videoReader);
			Release(audioReader);
			MFShutdown();
			try
			{
				if (File.Exists(temp))
				{
					File.Delete(temp);
				}
			}
			catch
			{
			}
		}
	}

	private static IMFSourceReader OpenStream(MediaInput input, int stream, IMFSinkWriter writer, out int index)
	{
		IMFSourceReader reader = input.CreateReader(null);
		reader.SetStreamSelection(AllStreams, selected: false);
		Check(reader.SetStreamSelection(stream, selected: true), (stream == FirstVideoStream) ? "No picture to save" : "No sound to save");
		Check(reader.GetCurrentMediaType(stream, out var type), "GetCurrentMediaType");
		try
		{
			Check(writer.AddStream(type, out index), (stream == FirstVideoStream) ? "This picture format cannot go into an .mp4" : "This sound format cannot go into an .mp4");
			Check(writer.SetInputMediaType(index, type, IntPtr.Zero), "SetInputMediaType");
		}
		finally
		{
			Release(type);
		}
		return reader;
	}

	private static void WriteFfmpeg(MediaInput video, MediaInput audio, string output, TimeSpan duration, Action<float> progress, Func<bool> cancelled)
	{
		if (!IsaClient.Core.FfmpegTool.EnsureNow(null))
		{
			throw new InvalidOperationException("ffmpeg is needed to save videos on " + IsaClient.Core.HostOS.Name + ": install it with your package manager");
		}
		string temp = Path.ChangeExtension(output, ".part.mp4");
		if (File.Exists(temp))
		{
			File.Delete(temp);
		}
		System.Text.StringBuilder args = new System.Text.StringBuilder("-nostdin -hide_banner -loglevel error -y");
		int inputs = 0;
		string map = "";
		if (video != null)
		{
			args.Append(" -i ").Append(IsaClient.Core.FfmpegTool.Quote(video.FfmpegInput()));
			map += " -map " + inputs + ":v:0";
			inputs++;
		}
		if (audio != null)
		{
			args.Append(" -i ").Append(IsaClient.Core.FfmpegTool.Quote(audio.FfmpegInput()));
			map += " -map " + inputs + ":a:0";
			inputs++;
		}
		args.Append(map).Append(" -c copy -movflags +faststart -progress pipe:1 ").Append(IsaClient.Core.FfmpegTool.Quote(temp));
		System.Diagnostics.Process process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(IsaClient.Core.FfmpegTool.Path, args.ToString())
		{
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			CreateNoWindow = true
		});
		System.Text.StringBuilder errors = new System.Text.StringBuilder();
		process.ErrorDataReceived += (sender, e) =>
		{
			if (e.Data != null)
			{
				lock (errors)
				{
					errors.AppendLine(e.Data);
				}
			}
		};
		process.BeginErrorReadLine();
		try
		{
			string line;
			while ((line = process.StandardOutput.ReadLine()) != null)
			{
				if (cancelled())
				{
					throw new OperationCanceledException();
				}
				if (line.StartsWith("out_time_us=", StringComparison.Ordinal) && duration > TimeSpan.Zero && long.TryParse(line.Substring(12), out long microseconds))
				{
					progress?.Invoke((float)Math.Min(1.0, microseconds * 10.0 / duration.Ticks));
				}
			}
			process.WaitForExit();
			if (process.ExitCode != 0 || !File.Exists(temp))
			{
				string message;
				lock (errors)
				{
					message = errors.ToString().Trim();
				}
				throw new InvalidOperationException("ffmpeg could not save the video" + ((message.Length > 0) ? (": " + message.Split('\n')[0]) : "."));
			}
			if (File.Exists(output))
			{
				File.Delete(output);
			}
			File.Move(temp, output);
			progress?.Invoke(1f);
		}
		finally
		{
			IsaClient.Core.FfmpegTool.Kill(process);
			if (File.Exists(temp))
			{
				try
				{
					File.Delete(temp);
				}
				catch
				{
				}
			}
		}
	}
}
