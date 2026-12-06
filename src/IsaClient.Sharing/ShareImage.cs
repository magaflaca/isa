using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IsaClient.ChatImages;
using IsaClient.Core;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace IsaClient.Sharing;

/// <summary>
/// Characters and schematics as Imgur pictures, for when the pipe is off: a card (the character's look and name, the
/// schematic's map) with the file hidden in its pixels (<see cref="PixelVault"/>). Imgur serves a picture the moment
/// it's up (archive.org can take minutes), and the chat only needs its short code.
/// <list type="bullet">
/// <item>Every upload is read back from Imgur and opened before it's used: if Imgur changed it past repair, it's sent
/// again, and after that the sender falls back to archive.org (which also gets a copy every time, as a spare).</item>
/// <item>The picture is made big enough for three copies of the file when it can be, and kept far under the size
/// Imgur turns into JPEG.</item>
/// <item>Fetching asks for PNG only, tries a few times, and checks the file's own code before using it.</item>
/// </list>
/// </summary>
public static class ShareImage
{
	/// <summary>Kept far below the 5 MB past which Imgur turns a PNG into a JPEG.</summary>
	private const int MaxPng = 4 * 1024 * 1024;

	/// <summary>The biggest picture made (pixels).</summary>
	private const int MaxPixels = 1600 * 1000;

	private static readonly Dictionary<string, ArchiveStore.Job> _uploads = new Dictionary<string, ArchiveStore.Job>();

	private static readonly Dictionary<string, ArchiveStore.Job> _fetches = new Dictionary<string, ArchiveStore.Job>();

	private static string Key(ShareKind kind, string key) => (char)ShareKinds.Letter(kind) + ":" + key;

	/// <summary>The upload of one of yours (null when none was started).</summary>
	public static ArchiveStore.Job Uploaded(ShareKind kind, string key)
	{
		lock (_uploads)
		{
			_uploads.TryGetValue(Key(kind, key), out ArchiveStore.Job job);
			return job;
		}
	}

	/// <summary>Starts (once) putting a file on Imgur inside a card; the job's Link is set when it's up and checked.</summary>
	public static ArchiveStore.Job Upload(ShareKind kind, string key, Func<byte[]> payload, Func<Pixels> cover)
	{
		lock (_uploads)
		{
			// A failed one stays failed for a while (the sender moves on to archive.org); linked again later, it's retried.
			if (_uploads.TryGetValue(Key(kind, key), out ArchiveStore.Job existing) && (!existing.Failed || (DateTime.Now - existing.Started).TotalMinutes < 2))
			{
				return existing;
			}
			ArchiveStore.Job job = new ArchiveStore.Job();
			_uploads[Key(kind, key)] = job;
			Task.Run(delegate
			{
				try
				{
					job.Link = Send(kind, payload(), cover, job);
					job.Done = job.Link != null;
					job.Failed = !job.Done;
				}
				catch (Exception ex)
				{
					job.Failed = true;
					job.Error = ex.Message;
					ClientLog.LogOnce(ex);
				}
				finally
				{
					job.Progress = 1f;
					job.Busy = false;
				}
			});
			return job;
		}
	}

	/// <summary>Makes the picture, uploads it and reads it back; twice if needed. The checked link, or null.</summary>
	private static string Send(ShareKind kind, byte[] payload, Func<Pixels> cover, ArchiveStore.Job job)
	{
		if (payload == null || payload.Length == 0)
		{
			return null;
		}
		byte[] png;
		Pixels art = cover();
		Pixels sized = (art != null) ? Fit(art, payload.Length) : null;
		png = (sized != null) ? PixelVault.Hide(sized, (byte)kind, payload) : null;
		if (png == null || png.Length > MaxPng)
		{
			job.Error = "too big for a picture";
			return null;
		}
		for (int round = 0; round < 2; round++)
		{
			ImgurClient.Upload upload = ImgurClient.Send(png, "isaclient.png", "image/png", p => job.Progress = p * 0.85f, null);
			// Read back what Imgur serves: only a link that gives the same file is used.
			for (int attempt = 0; attempt < 4; attempt++)
			{
				if (attempt > 0)
				{
					Thread.Sleep(1500 * attempt);
				}
				try
				{
					byte[] back = PixelVault.Extract(ImgurClient.Download(upload.Link, MaxPng * 2, null, "image/png"), out _);
					if (back != null && back.SequenceEqual(payload))
					{
						return upload.Link;
					}
				}
				catch (Exception)
				{
				}
			}
			ClientLog.LogOnce(new InvalidOperationException("Imgur didn't give back a shared file intact (" + upload.Link + ")."));
		}
		job.Error = "Imgur changed the picture";
		return null;
	}

	/// <summary>The card scaled up (pixel art stays sharp) until three copies fit, or at least one; null when even the biggest is too small.</summary>
	private static Pixels Fit(Pixels art, int payload)
	{
		int w = art.Width;
		int h = art.Height;
		float scale = 1f;
		while (PixelVault.Capacity((int)(w * scale), (int)(h * scale)) < payload * 3 && (w * scale) * (h * scale) * 1.21f <= MaxPixels)
		{
			scale *= 1.1f;
		}
		int sw = (int)(w * scale);
		int sh = (int)(h * scale);
		if (PixelVault.Capacity(sw, sh) < payload)
		{
			return null;
		}
		return art.Resized(sw, sh, smooth: false);
	}

	/// <summary>
	/// Fetches a file from its Imgur card (once per file): <paramref name="take"/> gets the bytes (off the main thread)
	/// and says whether they're the right ones; <paramref name="failed"/> runs when it can't be had this way.
	/// </summary>
	public static ArchiveStore.Job Fetch(ShareKind kind, string key, string link, Func<byte[], bool> take, Action failed)
	{
		lock (_fetches)
		{
			if (_fetches.TryGetValue(Key(kind, key), out ArchiveStore.Job existing))
			{
				return existing;
			}
			ArchiveStore.Job job = new ArchiveStore.Job();
			_fetches[Key(kind, key)] = job;
			Task.Run(delegate
			{
				try
				{
					for (int attempt = 0; attempt < 6 && !job.Done; attempt++)
					{
						if (attempt > 0)
						{
							Thread.Sleep(Math.Min(10000, 1500 * attempt));
						}
						try
						{
							byte[] image = ImgurClient.Download(link, MaxPng * 2, null, "image/png");
							job.Progress = 0.9f;
							byte[] file = PixelVault.Extract(image, out byte found);
							if (file != null && found == (byte)kind && take(file))
							{
								job.Done = true;
							}
						}
						catch (Exception)
						{
						}
					}
				}
				finally
				{
					job.Failed = !job.Done;
					job.Progress = 1f;
					job.Busy = false;
					if (job.Failed)
					{
						failed?.Invoke();
					}
				}
			});
			return job;
		}
	}

	#region Cards

	private static readonly XnaColor Muted = new XnaColor(154, 167, 190);

	private static Pixels Canvas(int w, int h, XnaColor top, XnaColor bottom)
	{
		Pixels b = new Pixels(w, h);
		b.FillGradient(new Microsoft.Xna.Framework.Rectangle(0, 0, w, h), top, bottom);
		b.Frame(new Microsoft.Xna.Framework.Rectangle(2, 2, w - 4, h - 4), new XnaColor(73, 94, 171), 4);
		return b;
	}

	private static void Footer(Pixels b, int w, int h, string text)
	{
		TextPixels.Draw(b, text, 12, h - 26, Muted, 0.72f);
	}

	public static Pixels CharacterCover(string name, StyleLook look)
	{
		look ??= new StyleLook();
		Pixels b = Canvas(360, 200, new XnaColor(44, 58, 108), new XnaColor(22, 28, 56));
		b.Fill(new Microsoft.Xna.Framework.Rectangle(16, 16, 112, 168), new XnaColor(0, 0, 0, 70));
		string[] rows =
		{
			"..hhhh..", ".hhhhhh.", "hhsssshh", "hseseshh", ".hsssshh", "..ssss..", ".uttttu.", "uttttttu",
			"sttttttS", "sttttttS", "..pppp..", "..pppp..", "..p..p..", "..p..p..", ".oo..oo."
		};
		Dictionary<char, XnaColor> colors = new Dictionary<char, XnaColor>
		{
			['h'] = look.HairColor, ['s'] = look.SkinColor, ['S'] = look.SkinColor, ['e'] = look.EyeColor,
			['t'] = look.ShirtColor, ['u'] = look.UnderShirtColor, ['p'] = look.PantsColor, ['o'] = look.ShoeColor
		};
		for (int y = 0; y < rows.Length; y++)
		{
			for (int x = 0; x < rows[y].Length; x++)
			{
				if (colors.TryGetValue(rows[y][x], out XnaColor c))
				{
					c.A = 255;
					b.Fill(new Microsoft.Xna.Framework.Rectangle(40 + x * 8, 32 + y * 9, 8, 9), c);
				}
			}
		}
		TextPixels.Draw(b, Short(name, 18), 138, 18, XnaColor.White, 1.25f, big: false, shadow: true);
		TextPixels.Draw(b, "IsaClient character", 140, 54, Muted, 0.8f);
		XnaColor[] palette = { look.HairColor, look.SkinColor, look.EyeColor, look.ShirtColor, look.UnderShirtColor, look.PantsColor, look.ShoeColor };
		for (int i = 0; i < palette.Length; i++)
		{
			XnaColor c = palette[i];
			c.A = 255;
			Disc(b, 154 + i * 28, 106, 10.5f, XnaColor.Black);
			Disc(b, 154 + i * 28, 106, 9.5f, c);
		}
		Footer(b, 360, 200, "Open it in IsaClient: the whole character is inside this picture.");
		return b;
	}

	private static void Disc(Pixels b, float cx, float cy, float radius, XnaColor color)
	{
		for (int y = (int)(cy - radius - 1); y <= (int)(cy + radius + 1); y++)
		{
			for (int x = (int)(cx - radius - 1); x <= (int)(cx + radius + 1); x++)
			{
				float d = (float)Math.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
				float a = Math.Max(0f, Math.Min(1f, radius - d + 0.5f));
				if (a > 0f)
				{
					b.Blend(x, y, new XnaColor(color.R, color.G, color.B, (byte)(a * 255)));
				}
			}
		}
	}

	public static Pixels SchematicCover(SchematicShare.Entry e)
	{
		Pixels b = Canvas(480, 320, new XnaColor(34, 52, 84), new XnaColor(18, 24, 44));
		Microsoft.Xna.Framework.Rectangle area = new Microsoft.Xna.Framework.Rectangle(16, 16, 448, 240);
		b.Fill(area, new XnaColor(10, 14, 28));
		XnaColor[] pixels = e?.Pixels;
		if (pixels != null && e.PreviewWidth > 0 && e.PreviewHeight > 0)
		{
			Pixels map = new Pixels(e.PreviewWidth, e.PreviewHeight);
			for (int i = 0; i < e.PreviewWidth * e.PreviewHeight; i++)
			{
				XnaColor c = pixels[i];
				map[i % e.PreviewWidth, i / e.PreviewWidth] = (c.A == 0) ? new XnaColor(10, 14, 28) : new XnaColor(c.R, c.G, c.B);
			}
			float fit = Math.Min((float)area.Width / map.Width, (float)area.Height / map.Height);
			int mw = Math.Max(1, (int)(map.Width * fit));
			int mh = Math.Max(1, (int)(map.Height * fit));
			b.Draw(map, new Microsoft.Xna.Framework.Rectangle(area.X + (area.Width - mw) / 2, area.Y + (area.Height - mh) / 2, mw, mh), smooth: false);
		}
		TextPixels.Draw(b, Short(e?.Name ?? "Schematic", 34), 14, 260, XnaColor.White, 1.05f, big: false, shadow: true);
		Footer(b, 480, 320, ((e != null) ? (e.Width + "x" + e.Height + " tiles. ") : "") + "Open it in IsaClient: the schematic is inside this picture.");
		return b;
	}

	private static string Short(string s, int max)
	{
		s = (s ?? "").Trim();
		return (s.Length > max) ? (s.Substring(0, max - 1) + "…") : s;
	}

	#endregion
}
