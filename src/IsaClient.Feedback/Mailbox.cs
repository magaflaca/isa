using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using IsaClient.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Newtonsoft.Json;
using ReLogic.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameInput;

namespace IsaClient.Feedback;

public static class Mailbox
{
	private sealed class Letter
	{
		[JsonProperty("id")]
		public string Id;

		[JsonProperty("title")]
		public string Title;

		[JsonProperty("body")]
		public string Body;

		[JsonProperty("images")]
		public List<string> Images = new List<string>();

		[JsonProperty("link")]
		public string Link;

		[JsonProperty("linkText")]
		public string LinkText;

		[JsonProperty("date")]
		public DateTime Date;

		[JsonIgnore]
		public Picture[] Pictures;
	}

	private sealed class Picture
	{
		public Texture2D Texture;

		public Pixels Source;

		public bool Failed;

		/// <summary>Made again when the graphics device was replaced.</summary>
		public void Restore()
		{
			if (Texture != null && Texture.IsDisposed && Source != null)
			{
				Texture = Source.ToTexture(Main.instance.GraphicsDevice);
			}
		}
	}

	private sealed class Inbox
	{
		[JsonProperty("mail")]
		public List<Letter> Mail = new List<Letter>();
	}

	private sealed class Seen
	{
		[JsonProperty("read")]
		public List<string> Read = new List<string>();
	}

	[Setting("DevMail")]
	public static bool Enabled = true;

	private static readonly List<Letter> _letters = new List<Letter>();

	private static int _index;

	private static bool _started;

	private static bool _left;

	private static bool _leftRelease;

	private static string _hovered;

	private static float _scroll;

	private static float _scrollTarget;

	private static float _contentHeight;

	private static float _shown;

	private static Picture _zoomed;

	private static readonly Stopwatch Clock = Stopwatch.StartNew();

	private static string FilePath => Path.Combine(ClientSettings.IsaClientFolder, "Feedback", "Mail.json");

	public static bool IsModal => _letters.Count > 0 && Main.gameMenu && Main.menuMode == 0 && !Updater.IsModal && !Polls.IsModal;

	public static void BeginMenuFrame()
	{
		if (!_started && Main._isAsyncLoadComplete)
		{
			_started = true;
			if (Enabled)
			{
				Check();
			}
		}
		if (IsModal)
		{
			_left = Main.mouseLeft;
			_leftRelease = Main.mouseLeftRelease;
			Main.mouseLeft = false;
			Main.mouseLeftRelease = false;
			Main.mouseRight = false;
			Main.mouseRightRelease = false;
		}
	}

	public static void Set(bool on)
	{
		Enabled = on;
		ClientSettings.Save();
	}

	private static WebClient Client()
	{
		WebClient web = new WebClient();
		web.Encoding = Encoding.UTF8;
		web.Headers[HttpRequestHeader.UserAgent] = ClientInfo.Name + "/" + ClientInfo.FullVersion;
		web.Headers[HttpRequestHeader.CacheControl] = "no-cache";
		return web;
	}

	private static void Check()
	{
		string to = IsaClient.Identity.ClientIdentity.Text;
		Task.Run(delegate
		{
			try
			{
				ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
				using WebClient web = Client();
				Inbox inbox = JsonConvert.DeserializeObject<Inbox>(web.DownloadString(Updater.ServerUrl + "/api/mail/" + to));
				HashSet<string> read = new HashSet<string>(LoadSeen().Read);
				List<Letter> fresh = (inbox?.Mail ?? new List<Letter>()).Where(l => l?.Id != null && !string.IsNullOrWhiteSpace(l.Title) && !read.Contains(l.Id)).OrderBy(l => l.Date).ToList();
				if (fresh.Count == 0)
				{
					return;
				}
				foreach (Letter letter in fresh)
				{
					letter.Body = (letter.Body ?? "").Replace("\r\n", "\n");
					letter.Images = (letter.Images ?? new List<string>()).Where(u => u != null && u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)).Take(6).ToList();
					letter.Pictures = letter.Images.Select(_ => new Picture()).ToArray();
				}
				Main.QueueMainThreadAction(delegate
				{
					_letters.AddRange(fresh);
					_index = 0;
					_shown = 0f;
					ResetScroll();
					SoundEngine.PlaySound(10);
				});
				foreach (Letter letter in fresh)
				{
					for (int i = 0; i < letter.Images.Count; i++)
					{
						Download(letter.Images[i], letter.Pictures[i]);
					}
				}
			}
			catch (Exception ex)
			{
				Console.WriteLine("[IsaMail] " + ex.Message);
			}
		});
	}

	private static void Download(string url, Picture picture)
	{
		try
		{
			using WebClient web = Client();
			byte[] data = web.DownloadData(url);
			Pixels pixels = (data.Length <= 6 * 1024 * 1024) ? Pixels.TryDecode(data) : null;
			if (pixels == null)
			{
				picture.Failed = true;
				return;
			}
			pixels = pixels.Fit(1280, 1280);
			Main.QueueMainThreadAction(delegate
			{
				try
				{
					picture.Source = pixels;
					picture.Texture = pixels.ToTexture(Main.instance.GraphicsDevice);
				}
				catch (Exception ex)
				{
					picture.Failed = true;
					ClientLog.LogOnce(ex);
				}
			});
		}
		catch (Exception)
		{
			picture.Failed = true;
		}
	}

	private static Seen LoadSeen()
	{
		try
		{
			if (File.Exists(FilePath))
			{
				return JsonConvert.DeserializeObject<Seen>(File.ReadAllText(FilePath)) ?? new Seen();
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
		return new Seen();
	}

	private static void MarkRead(Letter letter)
	{
		try
		{
			Seen seen = LoadSeen();
			if (!seen.Read.Contains(letter.Id))
			{
				seen.Read.Add(letter.Id);
			}
			if (seen.Read.Count > 300)
			{
				seen.Read.RemoveRange(0, seen.Read.Count - 300);
			}
			Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
			File.WriteAllText(FilePath, JsonConvert.SerializeObject(seen, Formatting.Indented));
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
		string to = IsaClient.Identity.ClientIdentity.Text;
		string body = JsonConvert.SerializeObject(new { to, id = letter.Id });
		Task.Run(delegate
		{
			try
			{
				ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
				using WebClient web = Client();
				web.Headers[HttpRequestHeader.ContentType] = "application/json";
				web.UploadString(Updater.ServerUrl + "/api/mail/read", "POST", body);
			}
			catch (Exception)
			{
			}
		});
	}

	private static void Next()
	{
		Letter letter = _letters[_index];
		MarkRead(letter);
		_letters.RemoveAt(_index);
		foreach (Picture picture in letter.Pictures)
		{
			picture.Texture?.Dispose();
		}
		_zoomed = null;
		if (_index >= _letters.Count)
		{
			_index = 0;
		}
		ResetScroll();
		SoundEngine.PlaySound((_letters.Count > 0) ? 12 : 11);
	}

	private static void ResetScroll()
	{
		_scroll = 0f;
		_scrollTarget = 0f;
	}

	#region Drawing

	private static readonly Color Gold = new Color(255, 231, 69);

	private static readonly Color Soft = new Color(200, 205, 230);

	private static readonly Color Paper = new Color(247, 238, 214);

	private static readonly Color PaperEdge = new Color(150, 108, 64);

	private static readonly Color PaperLine = new Color(214, 222, 236);

	private static readonly Color Ink = new Color(58, 38, 24);

	private static readonly Color InkRed = new Color(150, 44, 34);

	private static readonly string[] Envelope =
	{
		"oooooooooooooooooo",
		"oWwwwwwwwwwwwwwwWo",
		"oWowwwwwwwwwwwwoWo",
		"oWWowwwwwwwwwwoWWo",
		"oWWWowwwwwwwwoWWWo",
		"oWWWWowwwwwwoWWWWo",
		"oWWWWWoowwooWWWWWo",
		"oWWWWWWRRRRWWWWWWo",
		"oWWWWWRRHRRRWWWWWo",
		"oWWWWWRRRRRRWWWWWo",
		"oWWWWosRRRRsoWWWWo",
		"oWWWosWWWWWWsoWWWo",
		"oWWosWWWWWWWWsoWWo",
		"osssssssssssssssso",
		"oooooooooooooooooo"
	};

	private static void Rect(SpriteBatch sb, Rectangle r, Color c)
	{
		sb.Draw(TextureAssets.MagicPixel.Value, r, c);
	}

	public static void Draw(SpriteBatch sb)
	{
		if (!IsModal)
		{
			return;
		}
		Main.LocalPlayer.mouseInterface = true;
		Letter letter = _letters[Math.Min(_index, _letters.Count - 1)];
		DynamicSpriteFont font = FontAssets.MouseText.Value;
		float time = (float)Clock.Elapsed.TotalSeconds;
		_shown = Math.Min(1f, _shown + 1f / 14f);
		float ease = 1f - (1f - _shown) * (1f - _shown);
		int sw = Main.screenWidth;
		int sh = Main.screenHeight;
		Rect(sb, new Rectangle(0, 0, sw + 2, sh + 2), Color.Black * (0.62f * ease));
		int width = Math.Min(760, sw - 40);
		int height = Math.Min(660, sh - 40);
		int slide = (int)((1f - ease) * 40f);
		Rectangle panel = new Rectangle((sw - width) / 2, (sh - height) / 2 + slide, width, height);
		Utils.DrawInvBG(sb, panel, new Color(33, 43, 79) * (0.97f * ease));
		Point mouse = new Point(Main.mouseX, Main.mouseY);
		string hovered = null;
		int bob = (int)Math.Round(Math.Sin(time * 2.4f) * 3.0);
		DrawEnvelope(sb, new Vector2(panel.X + 34, panel.Y + 20 + bob), 4);
		Utils.DrawBorderStringBig(sb, IsaClient.Languages.L10n.T("A message for you"), new Vector2(panel.X + 132, panel.Y + 22), Gold, 0.62f);
		string from = IsaClient.Languages.L10n.T("From the IsaClient team") + "  ·  " + letter.Date.ToLocalTime().ToString("d MMM yyyy");
		Shadowed(sb, font, from, new Vector2(panel.X + 134, panel.Y + 66), Soft, 0.82f);
		if (_letters.Count > 1)
		{
			string count = (_index + 1) + " / " + _letters.Count;
			Vector2 size = font.MeasureString(count) * 0.85f;
			Shadowed(sb, font, count, new Vector2(panel.Right - 24 - size.X, panel.Y + 26), Gold, 0.85f);
		}
		Rectangle paper = new Rectangle(panel.X + 22, panel.Y + 100, panel.Width - 44, panel.Height - 100 - 78);
		DrawPaper(sb, paper);
		Rectangle view = new Rectangle(paper.X + 26, paper.Y + 18, paper.Width - 52 - 10, paper.Height - 36);
		bool overPaper = paper.Contains(mouse);
		if (overPaper && PlayerInput.ScrollWheelDeltaForUI != 0 && _zoomed == null)
		{
			_scrollTarget -= Math.Sign(PlayerInput.ScrollWheelDeltaForUI) * 60f;
			PlayerInput.ScrollWheelDeltaForUI = 0;
		}
		float maxScroll = Math.Max(0f, _contentHeight - view.Height);
		_scrollTarget = MathHelper.Clamp(_scrollTarget, 0f, maxScroll);
		_scroll += (_scrollTarget - _scroll) * 0.3f;
		_contentHeight = DrawContent(sb, font, letter, view, mouse, ref hovered);
		if (maxScroll > 0f)
		{
			Rectangle track = new Rectangle(paper.Right - 16, paper.Y + 14, 6, paper.Height - 28);
			Rect(sb, track, PaperEdge * 0.25f);
			int thumbH = Math.Max(30, (int)(track.Height * view.Height / Math.Max(1f, _contentHeight)));
			int thumbY = track.Y + (int)((track.Height - thumbH) * (_scroll / maxScroll));
			Rect(sb, new Rectangle(track.X, thumbY, track.Width, thumbH), PaperEdge * 0.8f);
			if (_scroll < maxScroll - 4f)
			{
				string more = IsaClient.Languages.L10n.T("Scroll for more");
				Vector2 ms = font.MeasureString(more) * 0.72f;
				float pulse = 0.55f + 0.35f * (float)Math.Sin(time * 4f);
				sb.DrawString(font, more, new Vector2(paper.Center.X - ms.X / 2f, paper.Bottom - 22), PaperEdge * pulse, 0f, Vector2.Zero, 0.72f, SpriteEffects.None, 0f);
			}
		}
		string hint = IsaClient.Languages.L10n.T("Want to answer? Use Report a Bug in the IsaClient panel.");
		Vector2 hs = font.MeasureString(hint) * 0.72f;
		Shadowed(sb, font, hint, new Vector2(panel.X + 26, panel.Bottom - 50 + (40 - hs.Y) / 2f), Soft * 0.75f, 0.72f);
		int bw = 170;
		Rectangle ok = new Rectangle(panel.Right - 22 - bw, panel.Bottom - 62, bw, 44);
		string okText = (_letters.Count > 1) ? "Next message" : "Got it";
		if (Button(sb, font, ok, okText, mouse, primary: true, ref hovered))
		{
			Next();
		}
		if (!string.IsNullOrEmpty(letter.Link))
		{
			Rectangle link = new Rectangle(ok.X - 12 - bw, ok.Y, bw, 44);
			string linkText = string.IsNullOrWhiteSpace(letter.LinkText) ? IsaClient.Languages.L10n.T("Open link") : letter.LinkText;
			if (Button(sb, font, link, linkText, mouse, primary: false, ref hovered, translate: false))
			{
				Desktop.Open(letter.Link);
			}
		}
		if (_zoomed?.Texture != null)
		{
			DrawZoomed(sb, font);
		}
		if (hovered != null && hovered != _hovered)
		{
			SoundEngine.PlaySound(12);
		}
		_hovered = hovered;
	}

	private static void DrawEnvelope(SpriteBatch sb, Vector2 at, int px)
	{
		for (int y = 0; y < Envelope.Length; y++)
		{
			string row = Envelope[y];
			for (int x = 0; x < row.Length; x++)
			{
				Color? c = row[x] switch
				{
					'o' => new Color(70, 44, 30),
					'W' => new Color(250, 244, 230),
					'w' => new Color(226, 214, 192),
					's' => new Color(196, 182, 160),
					'R' => new Color(212, 56, 66),
					'H' => new Color(255, 150, 150),
					_ => null
				};
				if (c.HasValue)
				{
					Rect(sb, new Rectangle((int)at.X + x * px, (int)at.Y + y * px, px, px), c.Value);
				}
			}
		}
	}

	private static void DrawPaper(SpriteBatch sb, Rectangle paper)
	{
		Rect(sb, new Rectangle(paper.X + 5, paper.Y + 6, paper.Width, paper.Height), Color.Black * 0.35f);
		Rect(sb, paper, PaperEdge);
		Rectangle inner = new Rectangle(paper.X + 3, paper.Y + 3, paper.Width - 6, paper.Height - 6);
		Rect(sb, inner, Paper);
		Rect(sb, new Rectangle(inner.X, inner.Y, inner.Width, 2), Color.White * 0.6f);
		Rect(sb, new Rectangle(inner.X + 14, inner.Y, 2, inner.Height), new Color(232, 170, 160) * 0.6f);
		Rect(sb, new Rectangle(inner.Right - 22, inner.Y + 8, 14, 14), new Color(230, 214, 180));
		Rect(sb, new Rectangle(inner.Right - 20, inner.Y + 10, 10, 10), new Color(212, 56, 66) * 0.85f);
	}

	private static float DrawContent(SpriteBatch sb, DynamicSpriteFont font, Letter letter, Rectangle view, Point mouse, ref string hovered)
	{
		Rectangle old = sb.GraphicsDevice.ScissorRectangle;
		RasterizerState oldState = sb.GraphicsDevice.RasterizerState;
		sb.End();
		Rectangle clip = Rectangle.Intersect(Scaled(new Rectangle(view.X - 4, view.Y - 6, view.Width + 8, view.Height + 12)), new Rectangle(0, 0, sb.GraphicsDevice.Viewport.Width, sb.GraphicsDevice.Viewport.Height));
		sb.GraphicsDevice.ScissorRectangle = clip;
		RasterizerState scissor = new RasterizerState { CullMode = CullMode.None, ScissorTestEnable = true };
		sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, scissor, null, Main.UIScaleMatrix);
		float y = view.Y - _scroll;
		float titleScale = 1.15f;
		foreach (string line in Wrap(font, letter.Title, view.Width - 30, titleScale))
		{
			sb.DrawString(font, line, new Vector2(view.X + 1, y + 1), InkRed * 0.35f, 0f, Vector2.Zero, titleScale, SpriteEffects.None, 0f);
			sb.DrawString(font, line, new Vector2(view.X, y), InkRed, 0f, Vector2.Zero, titleScale, SpriteEffects.None, 0f);
			y += 30f;
		}
		y += 4f;
		for (int i = 0; i < Math.Min(view.Width, 220); i += 8)
		{
			Rect(sb, new Rectangle(view.X + i, (int)y, 4, 2), PaperEdge * 0.6f);
		}
		y += 16f;
		float bodyScale = 0.95f;
		foreach (string line in Wrap(font, letter.Body, view.Width, bodyScale))
		{
			if (line.Length > 0)
			{
				sb.DrawString(font, line, new Vector2(view.X, y), Ink, 0f, Vector2.Zero, bodyScale, SpriteEffects.None, 0f);
			}
			y += 25f;
		}
		for (int i = 0; i < letter.Pictures.Length; i++)
		{
			y += 14f;
			Picture picture = letter.Pictures[i];
			picture.Restore();
			if (picture.Texture == null)
			{
				Rectangle box = new Rectangle(view.X, (int)y, view.Width, 120);
				Rect(sb, box, PaperEdge * 0.12f);
				string text = IsaClient.Languages.L10n.T(picture.Failed ? "This picture could not be loaded" : "Loading picture...");
				Vector2 ts = font.MeasureString(text) * 0.8f;
				sb.DrawString(font, text, new Vector2(box.Center.X - ts.X / 2f, box.Center.Y - ts.Y / 2f), PaperEdge, 0f, Vector2.Zero, 0.8f, SpriteEffects.None, 0f);
				y += box.Height;
				continue;
			}
			Texture2D tex = picture.Texture;
			float fit = Math.Min(1f, Math.Min(view.Width / (float)tex.Width, 300f / tex.Height));
			int w = (int)(tex.Width * fit);
			int h = (int)(tex.Height * fit);
			Rectangle dest = new Rectangle(view.X + (view.Width - w) / 2, (int)y, w, h);
			Rect(sb, new Rectangle(dest.X - 6 + 4, dest.Y - 6 + 5, w + 12, h + 12), Color.Black * 0.25f);
			Rect(sb, new Rectangle(dest.X - 6, dest.Y - 6, w + 12, h + 12), Color.White);
			Rect(sb, new Rectangle(dest.X - 7, dest.Y - 7, w + 14, 1), PaperEdge * 0.5f);
			sb.Draw(tex, dest, Color.White);
			bool hover = _zoomed == null && Rectangle.Intersect(dest, view).Contains(mouse);
			if (hover)
			{
				hovered = "picture" + i;
				Rect(sb, dest, Color.White * 0.08f);
				string zoom = IsaClient.Languages.L10n.T("Click to see it bigger");
				Vector2 zs = font.MeasureString(zoom) * 0.75f;
				Rect(sb, new Rectangle((int)(dest.Center.X - zs.X / 2f - 8), dest.Bottom - 30, (int)zs.X + 16, 24), Color.Black * 0.6f);
				sb.DrawString(font, zoom, new Vector2(dest.Center.X - zs.X / 2f, dest.Bottom - 28), Color.White, 0f, Vector2.Zero, 0.75f, SpriteEffects.None, 0f);
				if (Clicked())
				{
					_zoomed = picture;
					SoundEngine.PlaySound(10);
				}
			}
			y += h + 6;
		}
		y += 10f;
		sb.End();
		sb.GraphicsDevice.ScissorRectangle = old;
		sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, oldState ?? Main.Rasterizer, null, Main.UIScaleMatrix);
		return y + _scroll - view.Y;
	}

	private static Rectangle Scaled(Rectangle r)
	{
		float s = Main.UIScale;
		return new Rectangle((int)(r.X * s), (int)(r.Y * s), (int)Math.Ceiling(r.Width * s), (int)Math.Ceiling(r.Height * s));
	}

	private static void DrawZoomed(SpriteBatch sb, DynamicSpriteFont font)
	{
		_zoomed.Restore();
		Texture2D tex = _zoomed.Texture;
		int sw = Main.screenWidth;
		int sh = Main.screenHeight;
		Rect(sb, new Rectangle(0, 0, sw + 2, sh + 2), Color.Black * 0.85f);
		float fit = Math.Min(1.5f, Math.Min((sw - 60) / (float)tex.Width, (sh - 90) / (float)tex.Height));
		int w = (int)(tex.Width * fit);
		int h = (int)(tex.Height * fit);
		Rectangle dest = new Rectangle((sw - w) / 2, (sh - h) / 2 - 10, w, h);
		Rect(sb, new Rectangle(dest.X - 4, dest.Y - 4, w + 8, h + 8), Color.White);
		sb.Draw(tex, dest, Color.White);
		string close = IsaClient.Languages.L10n.T("Click anywhere to close");
		Vector2 cs = font.MeasureString(close) * 0.8f;
		Shadowed(sb, font, close, new Vector2(sw / 2f - cs.X / 2f, dest.Bottom + 14), Soft, 0.8f);
		if (Clicked() || Main.keyState.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.Escape))
		{
			_zoomed = null;
			SoundEngine.PlaySound(11);
		}
	}

	private static List<string> Wrap(DynamicSpriteFont font, string text, float width, float scale)
	{
		List<string> lines = new List<string>();
		foreach (string paragraph in (text ?? "").Split('\n'))
		{
			if (paragraph.Trim().Length == 0)
			{
				lines.Add("");
				continue;
			}
			StringBuilder line = new StringBuilder();
			foreach (string word in paragraph.Split(' '))
			{
				string candidate = (line.Length == 0) ? word : (line + " " + word);
				if (font.MeasureString(candidate).X * scale <= width)
				{
					line.Clear().Append(candidate);
					continue;
				}
				if (line.Length > 0)
				{
					lines.Add(line.ToString());
					line.Clear();
				}
				string rest = word;
				while (rest.Length > 0 && font.MeasureString(rest).X * scale > width)
				{
					int take = rest.Length - 1;
					while (take > 1 && font.MeasureString(rest.Substring(0, take)).X * scale > width)
					{
						take--;
					}
					lines.Add(rest.Substring(0, take));
					rest = rest.Substring(take);
				}
				line.Append(rest);
			}
			lines.Add(line.ToString());
		}
		return lines;
	}

	private static bool Clicked()
	{
		if (_left && _leftRelease)
		{
			_leftRelease = false;
			return true;
		}
		return false;
	}

	private static bool Button(SpriteBatch sb, DynamicSpriteFont font, Rectangle box, string text, Point mouse, bool primary, ref string hovered, bool translate = true)
	{
		bool hover = _zoomed == null && box.Contains(mouse);
		Color face = primary ? (hover ? new Color(92, 170, 92) : new Color(66, 140, 70)) : (hover ? new Color(73, 94, 171) : (new Color(63, 82, 151) * 0.85f));
		Utils.DrawInvBG(sb, box, face);
		string label = translate ? IsaClient.Languages.L10n.T(text) : text;
		float scale = Math.Min(1f, (box.Width - 16) / Math.Max(1f, font.MeasureString(label).X));
		Vector2 size = font.MeasureString(label) * scale;
		Shadowed(sb, font, label, new Vector2(box.Center.X - size.X / 2f, box.Center.Y - size.Y / 2f + 3f), hover ? Gold : Color.White, scale);
		if (!hover)
		{
			return false;
		}
		hovered = text;
		return Clicked();
	}

	private static void Shadowed(SpriteBatch sb, DynamicSpriteFont font, string text, Vector2 at, Color color, float scale)
	{
		for (int i = 0; i < 4; i++)
		{
			Vector2 offset = new Vector2((i % 2 == 0) ? -1.5f : 1.5f, (i < 2) ? -1.5f : 1.5f);
			sb.DrawString(font, text, at + offset, Color.Black * 0.8f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
		}
		sb.DrawString(font, text, at, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
	}

	#endregion
}
