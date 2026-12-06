using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace IsaClient.Core;

public static class FfmpegTool
{
	private static readonly object Gate = new object();

	private static string _path;

	private static bool _searched;

	private static Task _installing;

	public static string Error { get; private set; }

	public static string Folder => System.IO.Path.Combine(ClientSettings.IsaClientFolder, "Tools", HostOS.Tag);

	private static string[] Downloads => HostOS.Kind switch
	{
		HostKind.Mac => LibretroCores.IsArm64 ? new[]
		{
			"https://ffmpeg.martin-riedl.de/redirect/latest/macos/arm64/release/ffmpeg.zip",
			"https://ffmpeg.martin-riedl.de/redirect/latest/macos/arm64/snapshot/ffmpeg.zip",
			"https://ffmpeg.martin-riedl.de/redirect/latest/macos/amd64/release/ffmpeg.zip",
			"https://ffmpeg.martin-riedl.de/redirect/latest/macos/amd64/snapshot/ffmpeg.zip"
		} : new[]
		{
			"https://ffmpeg.martin-riedl.de/redirect/latest/macos/amd64/release/ffmpeg.zip",
			"https://ffmpeg.martin-riedl.de/redirect/latest/macos/amd64/snapshot/ffmpeg.zip"
		},
		_ => LibretroCores.IsArm64 ? new[]
		{
			"https://ffmpeg.martin-riedl.de/redirect/latest/linux/arm64/release/ffmpeg.zip",
			"https://johnvansickle.com/ffmpeg/releases/ffmpeg-release-arm64-static.tar.xz",
			"https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-linuxarm64-gpl.tar.xz"
		} : new[]
		{
			"https://ffmpeg.martin-riedl.de/redirect/latest/linux/amd64/release/ffmpeg.zip",
			"https://ffmpeg.martin-riedl.de/redirect/latest/linux/amd64/snapshot/ffmpeg.zip",
			"https://johnvansickle.com/ffmpeg/releases/ffmpeg-release-amd64-static.tar.xz",
			"https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-linux64-gpl.tar.xz"
		}
	};

	public static string Path
	{
		get
		{
			lock (Gate)
			{
				if (_path != null && File.Exists(_path))
				{
					return _path;
				}
				if (!_searched || _path == null)
				{
					_searched = true;
					_path = Find();
				}
				return _path;
			}
		}
	}

	public static bool Ready => Path != null;

	private static string Find()
	{
		string own = System.IO.Path.Combine(Folder, "ffmpeg");
		if (File.Exists(own))
		{
			return own;
		}
		List<string> places = new List<string>();
		foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(System.IO.Path.PathSeparator))
		{
			if (dir.Length > 0)
			{
				places.Add(dir);
			}
		}
		places.AddRange(new[] { "/usr/bin", "/usr/local/bin", "/opt/homebrew/bin", "/opt/local/bin", "/snap/bin" });
		foreach (string dir in places)
		{
			try
			{
				string candidate = System.IO.Path.Combine(dir, "ffmpeg");
				if (File.Exists(candidate))
				{
					return candidate;
				}
			}
			catch
			{
			}
		}
		return null;
	}

	public static void Ensure(Action<string> say, Action then)
	{
		if (Ready)
		{
			then?.Invoke();
			return;
		}
		lock (Gate)
		{
			if (_installing == null || _installing.IsCompleted)
			{
				say?.Invoke("Downloading ffmpeg (first time only)...");
				_installing = Task.Run(() => Install(say));
			}
		}
		Task waiting = _installing;
		Task.Run(delegate
		{
			waiting.Wait();
			if (Ready)
			{
				then?.Invoke();
			}
		});
	}

	public static bool EnsureNow(Action<string> say)
	{
		if (Ready)
		{
			return true;
		}
		Task task;
		lock (Gate)
		{
			if (_installing == null || _installing.IsCompleted)
			{
				say?.Invoke("Downloading ffmpeg (first time only)...");
				_installing = Task.Run(() => Install(say));
			}
			task = _installing;
		}
		task.Wait();
		return Ready;
	}

	private static void Install(Action<string> say)
	{
		Directory.CreateDirectory(Folder);
		foreach (string url in Downloads)
		{
			string archive = System.IO.Path.Combine(Folder, url.EndsWith(".tar.xz", StringComparison.OrdinalIgnoreCase) ? "ffmpeg.tar.xz" : "ffmpeg.zip");
			try
			{
				using (WebClient client = new WebClient())
				{
					client.Headers[HttpRequestHeader.UserAgent] = "IsaClient";
					client.DownloadFile(url, archive);
				}
				string target = System.IO.Path.Combine(Folder, "ffmpeg");
				if (archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
				{
					using Ionic.Zip.ZipFile zip = Ionic.Zip.ZipFile.Read(archive);
					foreach (Ionic.Zip.ZipEntry entry in zip)
					{
						if (!entry.IsDirectory && System.IO.Path.GetFileName(entry.FileName) == "ffmpeg")
						{
							using FileStream output = File.Create(target);
							entry.Extract(output);
						}
					}
				}
				else
				{
					string unpack = System.IO.Path.Combine(Folder, "unpack");
					Directory.CreateDirectory(unpack);
					Run("tar", "-xJf \"" + archive + "\" -C \"" + unpack + "\"", 300000);
					foreach (string file in Directory.GetFiles(unpack, "ffmpeg", SearchOption.AllDirectories))
					{
						File.Copy(file, target, overwrite: true);
						break;
					}
					try
					{
						Directory.Delete(unpack, recursive: true);
					}
					catch
					{
					}
				}
				File.Delete(archive);
				if (File.Exists(target))
				{
					MakeExecutable(target);
					lock (Gate)
					{
						_path = target;
					}
					if (Run(target, "-version", 20000).IndexOf("ffmpeg", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						say?.Invoke("ffmpeg installed.");
						return;
					}
					File.Delete(target);
					lock (Gate)
					{
						_path = null;
					}
				}
			}
			catch (Exception ex)
			{
				Error = ex.Message;
				ClientLog.LogException(ex);
				try
				{
					File.Delete(archive);
				}
				catch
				{
				}
			}
		}
		say?.Invoke("Could not download ffmpeg: " + (Error ?? "no download worked") + ". Install ffmpeg with your package manager.");
	}

	public static void MakeExecutable(string path)
	{
		if (HostOS.IsWindows)
		{
			return;
		}
		Run("chmod", "+x \"" + path + "\"", 10000);
		if (HostOS.IsMac)
		{
			Run("xattr", "-d com.apple.quarantine \"" + path + "\"", 10000);
		}
	}

	public static string Run(string program, string arguments, int timeout)
	{
		try
		{
			using Process process = Process.Start(new ProcessStartInfo(program, arguments)
			{
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true
			});
			Task<string> error = process.StandardError.ReadToEndAsync();
			string output = process.StandardOutput.ReadToEnd();
			process.WaitForExit(timeout);
			return output + error.Result;
		}
		catch (Exception ex)
		{
			return ex.Message;
		}
	}

	public static string Quote(string argument)
	{
		return "\"" + (argument ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
	}

	public static Process Decode(string input, TimeSpan start, string output, string extraInput = null)
	{
		string path = Path ?? throw new InvalidOperationException("ffmpeg is not installed");
		StringBuilder args = new StringBuilder("-nostdin -hide_banner -loglevel error");
		if (input.StartsWith("http", StringComparison.OrdinalIgnoreCase))
		{
			args.Append(" -reconnect 1 -reconnect_streamed 1 -reconnect_delay_max 5");
		}
		if (start > TimeSpan.Zero)
		{
			args.Append(" -ss ").Append(start.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture));
		}
		if (!string.IsNullOrEmpty(extraInput))
		{
			args.Append(' ').Append(extraInput);
		}
		args.Append(" -i ").Append(Quote(input)).Append(' ').Append(output).Append(" -");
		Process process = Process.Start(new ProcessStartInfo(path, args.ToString())
		{
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			RedirectStandardInput = false,
			CreateNoWindow = true
		});
		process.ErrorDataReceived += delegate
		{
		};
		process.BeginErrorReadLine();
		return process;
	}

	public static void Kill(Process process)
	{
		if (process == null)
		{
			return;
		}
		try
		{
			if (!process.HasExited)
			{
				process.Kill();
			}
		}
		catch
		{
		}
		try
		{
			process.Dispose();
		}
		catch
		{
		}
	}

	public sealed class Info
	{
		public TimeSpan Duration;

		public int Width;

		public int Height;

		public bool HasVideo;

		public bool HasAudio;

		public int Channels;

		public int SampleRate;

		public int Rotation;
	}

	public static Info Probe(string input)
	{
		Info info = new Info();
		string path = Path;
		if (path == null)
		{
			return info;
		}
		string text = Run(path, "-hide_banner -nostdin -i " + Quote(input), 30000);
		Match duration = Regex.Match(text, @"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)");
		if (duration.Success)
		{
			info.Duration = TimeSpan.FromSeconds(int.Parse(duration.Groups[1].Value) * 3600 + int.Parse(duration.Groups[2].Value) * 60 + double.Parse(duration.Groups[3].Value, CultureInfo.InvariantCulture));
		}
		Match video = Regex.Match(text, @"Stream #[^\n]*Video:[^\n]*?\b(\d{2,5})x(\d{2,5})\b");
		if (video.Success)
		{
			info.HasVideo = true;
			info.Width = int.Parse(video.Groups[1].Value);
			info.Height = int.Parse(video.Groups[2].Value);
		}
		Match rotation = Regex.Match(text, @"rotation of (-?\d+(?:\.\d+)?) degrees");
		if (rotation.Success)
		{
			info.Rotation = ((int)Math.Round(double.Parse(rotation.Groups[1].Value, CultureInfo.InvariantCulture)) % 360 + 360) % 360;
			if (info.Rotation == 90 || info.Rotation == 270)
			{
				int swap = info.Width;
				info.Width = info.Height;
				info.Height = swap;
			}
		}
		Match audio = Regex.Match(text, @"Stream #[^\n]*Audio:[^\n]*?(\d{4,6}) Hz,\s*([^,\n]+)");
		if (audio.Success)
		{
			info.HasAudio = true;
			info.SampleRate = int.Parse(audio.Groups[1].Value);
			string layout = audio.Groups[2].Value.Trim();
			info.Channels = layout.StartsWith("mono") ? 1 : 2;
		}
		return info;
	}
}
