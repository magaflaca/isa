using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IsaClient.Core;
using IsaClient.Music;
using Terraria;

namespace IsaClient.Songs;

public enum ConvertState
{
	Waiting,
	Working,
	Done,
	Failed,
	Canceled
}

public sealed class ConvertJob
{
	public string Title;

	public string Source;

	public volatile string Stage = "Waiting";

	public volatile float Progress;

	public volatile ConvertState State;

	public string Error;

	public SongEntry Result;

	public ConvertOptions Options;

	public DateTime Started = DateTime.Now;

	internal volatile bool CancelRequested;

	public bool Busy => State == ConvertState.Waiting || State == ConvertState.Working;

	public void Cancel()
	{
		CancelRequested = true;
	}
}

public sealed class SearchHit
{
	public string Id;

	public string Title;

	public string Channel;

	public double Duration;

	public string Url => "https://www.youtube.com/watch?v=" + Id;
}

public static class SongConvert
{
	private static readonly List<ConvertJob> _jobs = new List<ConvertJob>();

	private static readonly SemaphoreSlim _slot = new SemaphoreSlim(1, 1);

	public static IReadOnlyList<ConvertJob> Jobs
	{
		get
		{
			lock (_jobs)
			{
				return _jobs.ToList();
			}
		}
	}

	public static List<SearchHit> Results = new List<SearchHit>();

	public static volatile bool Searching;

	public static string SearchedFor = "";

	public static volatile float InstallProgress = -1f;

	public static readonly string[] AudioExtensions = { ".mp3", ".wav", ".ogg", ".m4a", ".flac", ".aac", ".wma", ".mp4", ".webm", ".opus" };

	public static bool IsAudio(string path) => AudioExtensions.Contains(Path.GetExtension(path ?? "").ToLowerInvariant());

	public static bool IsMidi(string path)
	{
		string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
		return ext == ".mid" || ext == ".midi";
	}

	public static bool IsLink(string text)
	{
		text = (text ?? "").Trim();
		return text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("www.", StringComparison.OrdinalIgnoreCase) || text.StartsWith("youtu", StringComparison.OrdinalIgnoreCase);
	}

	public static void Clear()
	{
		lock (_jobs)
		{
			_jobs.RemoveAll(j => !j.Busy);
		}
	}

	public static void Search(string query)
	{
		query = (query ?? "").Trim();
		if (query.Length == 0 || Searching)
		{
			return;
		}
		Searching = true;
		SearchedFor = query;
		YtDlp.EnsureYtDlp(delegate
		{
			Task.Run(delegate
			{
				List<SearchHit> hits = new List<SearchHit>();
				try
				{
					YtDlp.RunYtDlp(new List<string> { "--flat-playlist", "--print", "ISASONG|%(id)s|%(duration)s|%(channel)s|%(title)s", "ytsearch12:" + query }, 90000, out string output, out _);
					foreach (string line in output.Split('\n'))
					{
						string trimmed = line.Trim();
						if (!trimmed.StartsWith("ISASONG|"))
						{
							continue;
						}
						string[] parts = trimmed.Split(new[] { '|' }, 5);
						if (parts.Length < 5 || parts[1].Length != 11)
						{
							continue;
						}
						double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double duration);
						hits.Add(new SearchHit { Id = parts[1], Duration = duration, Channel = (parts[3] == "NA") ? "" : parts[3], Title = parts[4] });
					}
				}
				catch (Exception ex)
				{
					ClientLog.LogException(ex);
				}
				finally
				{
					Results = hits;
					Searching = false;
				}
			});
		});
	}

	public static ConvertJob Start(string source, ConvertOptions options, string title = null)
	{
		ConvertJob job = new ConvertJob
		{
			Source = source,
			Options = options.Copy(),
			Title = !string.IsNullOrWhiteSpace(title) ? title : (IsLink(source) ? "Link" : Path.GetFileNameWithoutExtension(source))
		};
		if (!string.IsNullOrWhiteSpace(title))
		{
			job.Options.Title = title;
		}
		lock (_jobs)
		{
			_jobs.Insert(0, job);
			if (_jobs.Count > 30)
			{
				_jobs.RemoveAt(_jobs.Count - 1);
			}
		}
		Task.Run(() => Run(job));
		return job;
	}

	private static async Task Run(ConvertJob job)
	{
		await _slot.WaitAsync();
		string temp = null;
		try
		{
			if (job.CancelRequested)
			{
				throw new OperationCanceledException();
			}
			job.State = ConvertState.Working;
			Song song;
			string path = job.Source;
			if (IsLink(path))
			{
				job.Stage = "Getting the audio";
				path = temp = Download(job);
			}
			if (IsMidi(path))
			{
				job.Stage = "Reading the MIDI";
				ConvertOptions o = job.Options;
				song = MidiImport.Read(File.ReadAllBytes(path), string.IsNullOrWhiteSpace(o.Title) ? job.Title : o.Title, o);
			}
			else
			{
				song = FromAudio(job, path);
			}
			if (!string.IsNullOrWhiteSpace(job.Options.Author) && string.IsNullOrWhiteSpace(song.Author))
			{
				song.Author = job.Options.Author;
			}
			job.Stage = "Saving";
			ManualResetEventSlim saved = new ManualResetEventSlim();
			Main.QueueMainThreadAction(delegate
			{
				try
				{
					job.Result = SongLibrary.Add(song);
				}
				catch (Exception ex)
				{
					job.Error = ex.Message;
				}
				saved.Set();
			});
			saved.Wait(15000);
			if (job.Result == null)
			{
				throw new IOException(job.Error ?? "The song could not be saved.");
			}
			job.Progress = 1f;
			job.Stage = "Done";
			job.State = ConvertState.Done;
		}
		catch (OperationCanceledException)
		{
			job.State = ConvertState.Canceled;
			job.Stage = "Canceled";
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
			job.Error = ex.Message;
			job.State = ConvertState.Failed;
			job.Stage = "Failed";
		}
		finally
		{
			if (temp != null)
			{
				try
				{
					File.Delete(temp);
				}
				catch
				{
				}
			}
			_slot.Release();
			GC.Collect();
		}
	}

	private static Song FromAudio(ConvertJob job, string path)
	{
		ConvertOptions o = job.Options;
		job.Stage = "Reading the audio";
		job.Progress = 0.05f;
		float[] audio = AudioDecode.Mono(path, BasicPitch.SampleRate, o.StartSeconds, o.DurationSeconds, () => job.CancelRequested, p => job.Progress = 0.05f + p * 0.1f);
		if (audio.Length < BasicPitch.SampleRate)
		{
			throw new InvalidDataException("The audio is too short.");
		}
		if (!OnnxRuntime.Installed)
		{
			job.Stage = "Downloading the note finder (once, 4 MB)";
			OnnxRuntime.Install(p => job.Progress = 0.15f + p * 0.15f);
		}
		if (job.CancelRequested)
		{
			throw new OperationCanceledException();
		}
		job.Stage = "Finding the notes";
		List<HeardNote> notes = BasicPitch.Transcribe(audio, BasicPitch.Settings.ForDetail(o.Detail), p => job.Progress = 0.3f + p * 0.55f, () => job.CancelRequested);
		List<(double, int, float)> drums = null;
		if (o.DrumMode != 2 && audio.Length < BasicPitch.SampleRate * 60 * 6)
		{
			job.Stage = "Listening for drums";
			job.Progress = 0.88f;
			drums = DrumFinder.Find(audio, BasicPitch.SampleRate, o.DrumMode == 1, () => job.CancelRequested);
		}
		if (notes.Count == 0 && (drums == null || drums.Count == 0))
		{
			throw new InvalidDataException("No notes were found in this audio.");
		}
		job.Stage = "Arranging";
		job.Progress = 0.95f;
		if (string.IsNullOrWhiteSpace(o.Title))
		{
			o.Title = job.Title;
		}
		return Arranger.FromHeard(notes, drums, o);
	}

	private static string Download(ConvertJob job)
	{
		ManualResetEventSlim ready = new ManualResetEventSlim();
		YtDlp.EnsureYtDlp(ready.Set);
		while (!ready.Wait(250))
		{
			if (job.CancelRequested)
			{
				throw new OperationCanceledException();
			}
			if (!MusicPlayer.Installing && !File.Exists(MusicPlayer.YtDlpPath))
			{
				throw new IOException("yt-dlp could not be installed.");
			}
		}
		string folder = Path.Combine(ClientSettings.IsaClientFolder, "Songs", "Downloads");
		Directory.CreateDirectory(folder);
		string stamp = DateTime.Now.Ticks.ToString("x");
		string template = Path.Combine(folder, stamp).Replace("%", "%%") + ".%(ext)s";
		string url = job.Source.Trim();
		if (url.StartsWith("www.", StringComparison.OrdinalIgnoreCase) || url.StartsWith("youtu", StringComparison.OrdinalIgnoreCase))
		{
			url = "https://" + url;
		}
		int code = YtDlp.RunYtDlp(new List<string> { "--no-playlist", "--no-mtime", "--no-simulate", "--print", "ISATITLE|%(title)s|%(uploader)s", "-f", MusicPlayer.AudioFormat, "-o", template, url }, 1800000, out string output, out string error, addCommon: true, stop: () => job.CancelRequested);
		if (job.CancelRequested)
		{
			throw new OperationCanceledException();
		}
		foreach (string line in output.Split('\n'))
		{
			string trimmed = line.Trim();
			if (trimmed.StartsWith("ISATITLE|"))
			{
				string[] parts = trimmed.Split(new[] { '|' }, 3);
				if (parts.Length >= 2 && string.IsNullOrWhiteSpace(job.Options.Title))
				{
					job.Title = parts[1];
					job.Options.Title = parts[1];
				}
				if (parts.Length >= 3 && parts[2] != "NA" && string.IsNullOrWhiteSpace(job.Options.Author))
				{
					job.Options.Author = parts[2];
				}
			}
		}
		string file = Directory.GetFiles(folder, stamp + ".*").FirstOrDefault(f => !f.EndsWith(".part", StringComparison.OrdinalIgnoreCase));
		if (file == null)
		{
			string reason = (error ?? "").Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase));
			throw new IOException(reason ?? ("yt-dlp could not get that link (code " + code + ")."));
		}
		return file;
	}
}
