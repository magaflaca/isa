using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace IsaClient.Core;

public sealed class SteamPoster : Form
{
	private const int ArtW = 195;

	private const int ArtH = 135;

	private const int Px = 4;

	private sealed class Words
	{
		public string Title;

		public string Lead;

		public string[] Steps;

		public string Here;

		public string Need;

		public string Find;

		public string OpenFolder;

		public string OpenSteam;

		public string Close;

		public string NotFound;
	}

	private sealed class Button
	{
		public string Text;

		public bool Primary;

		public Action Click;

		public Rectangle Bounds;
	}

	private readonly bool _steamCause;

	private readonly Words _words;

	private readonly string _folder;

	private readonly string[] _args;

	private readonly float _k;

	private readonly Bitmap _static;

	private readonly Bitmap _frame;

	private readonly List<Button> _buttons = new List<Button>();

	private readonly Timer _timer;

	private readonly Font _title;

	private readonly Font _body;

	private readonly Font _small;

	private readonly Font _bold;

	private readonly Font _mono;

	private readonly Font _button;

	private Rectangle _closeBox;

	private int _hover = -1;

	private bool _hoverClose;

	private int _tick;

	private string _status;

	private float _textScale = 1f;

	public bool Relaunched { get; private set; }

	public static bool Show(bool steamCause, string[] args)
	{
		if (!HostOS.IsWindows)
		{
			return false;
		}
		try
		{
			Application.EnableVisualStyles();
		}
		catch (Exception)
		{
		}
		using SteamPoster poster = new SteamPoster(steamCause, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, AppDomain.CurrentDomain.BaseDirectory, args, 0f);
		poster.ShowDialog();
		return true;
	}

	public static void SavePreview(string path, string language, bool steamCause, string folder)
	{
		using SteamPoster poster = new SteamPoster(steamCause, language, folder, new string[0], 1f);
		poster._tick = 7;
		poster.RenderArt();
		using Bitmap bitmap = new Bitmap(poster.ClientSize.Width, poster.ClientSize.Height);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			poster.PaintAll(g);
		}
		bitmap.Save(path, ImageFormat.Png);
	}

	private SteamPoster(bool steamCause, string language, string folder, string[] args, float forcedScale)
	{
		_steamCause = steamCause;
		_words = Pick(language, steamCause);
		_folder = folder;
		_args = args;
		if (forcedScale > 0f)
		{
			_k = forcedScale;
		}
		else
		{
			using Graphics g = CreateGraphics();
			_k = Math.Max(1f, g.DpiX / 96f);
		}
		bool cjk = language == "zh" || language == "ja" || language == "ko";
		string face = cjk ? PickFont("Microsoft YaHei UI", "Microsoft YaHei", "SimSun") : PickFont("Segoe UI", "Tahoma", "Arial");
		_title = new Font(face, 25f * _k, FontStyle.Bold, GraphicsUnit.Pixel);
		_body = new Font(face, 16f * _k, FontStyle.Regular, GraphicsUnit.Pixel);
		_small = new Font(face, 13.5f * _k, FontStyle.Italic, GraphicsUnit.Pixel);
		_bold = new Font(face, 14.5f * _k, FontStyle.Bold, GraphicsUnit.Pixel);
		_mono = new Font(PickFont("Consolas", "Lucida Console", "Courier New"), 13f * _k, FontStyle.Regular, GraphicsUnit.Pixel);
		_button = new Font(face, 14f * _k, FontStyle.Bold, GraphicsUnit.Pixel);
		FormBorderStyle = FormBorderStyle.None;
		StartPosition = FormStartPosition.CenterScreen;
		ShowInTaskbar = true;
		Text = "IsaClient";
		KeyPreview = true;
		ClientSize = new Size(S(ArtW * Px), S(ArtH * Px));
		SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, value: true);
		try
		{
			Icon = Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
		}
		catch (Exception)
		{
		}
		if (!steamCause)
		{
			_buttons.Add(new Button { Text = _words.Find, Primary = true, Click = FindTerraria });
			_buttons.Add(new Button { Text = _words.OpenFolder, Click = () => Open(_folder) });
		}
		else
		{
			_buttons.Add(new Button { Text = _words.OpenSteam, Primary = true, Click = () => Open("steam://open/main") });
		}
		_buttons.Add(new Button { Text = _words.Close, Click = Close });
		_static = new Bitmap(ArtW, ArtH, PixelFormat.Format32bppArgb);
		_frame = new Bitmap(ArtW, ArtH, PixelFormat.Format32bppArgb);
		DrawStatic();
		RenderArt();
		_timer = new Timer { Interval = 110 };
		_timer.Tick += delegate
		{
			_tick++;
			RenderArt();
			Invalidate();
		};
		if (forcedScale <= 0f)
		{
			_timer.Start();
		}
	}

	private int S(float v)
	{
		return (int)Math.Round(v * _k);
	}

	private static string PickFont(params string[] names)
	{
		foreach (string name in names)
		{
			try
			{
				using Font f = new Font(name, 10f);
				if (string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))
				{
					return name;
				}
			}
			catch (Exception)
			{
			}
		}
		return SystemFonts.MessageBoxFont.Name;
	}

	private void FindTerraria()
	{
		_timer.Stop();
		bool moved = StartupHelp.RelocateIfOutside(_args, force: true);
		if (moved)
		{
			Relaunched = true;
			Close();
			return;
		}
		_status = _words.NotFound;
		_timer.Start();
		Invalidate();
	}

	private static void Open(string target)
	{
		try
		{
			Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
		}
		catch (Exception)
		{
		}
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
		if (e.KeyCode == Keys.Escape)
		{
			Close();
		}
		base.OnKeyDown(e);
	}

	protected override void OnFormClosed(FormClosedEventArgs e)
	{
		_timer.Stop();
		base.OnFormClosed(e);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_timer?.Dispose();
			_static?.Dispose();
			_frame?.Dispose();
			_title?.Dispose();
			_body?.Dispose();
			_small?.Dispose();
			_bold?.Dispose();
			_mono?.Dispose();
			_button?.Dispose();
		}
		base.Dispose(disposing);
	}

	[DllImport("user32.dll")]
	private static extern bool ReleaseCapture();

	[DllImport("user32.dll")]
	private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

	protected override void OnMouseMove(MouseEventArgs e)
	{
		int hover = _buttons.FindIndex(b => b.Bounds.Contains(e.Location));
		bool close = _closeBox.Contains(e.Location);
		if (hover != _hover || close != _hoverClose)
		{
			_hover = hover;
			_hoverClose = close;
			Cursor = (hover >= 0 || close) ? Cursors.Hand : Cursors.Default;
			Invalidate();
		}
		base.OnMouseMove(e);
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		_hover = -1;
		_hoverClose = false;
		Invalidate();
		base.OnMouseLeave(e);
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		if (e.Button == MouseButtons.Left && !_closeBox.Contains(e.Location) && !_buttons.Exists(b => b.Bounds.Contains(e.Location)))
		{
			ReleaseCapture();
			SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
			return;
		}
		base.OnMouseDown(e);
	}

	protected override void OnMouseClick(MouseEventArgs e)
	{
		if (e.Button == MouseButtons.Left)
		{
			if (_closeBox.Contains(e.Location))
			{
				Close();
				return;
			}
			Button button = _buttons.Find(b => b.Bounds.Contains(e.Location));
			button?.Click();
		}
		base.OnMouseClick(e);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		PaintAll(e.Graphics);
	}

	private void PaintAll(Graphics g)
	{
		g.InterpolationMode = InterpolationMode.NearestNeighbor;
		g.PixelOffsetMode = PixelOffsetMode.Half;
		g.DrawImage(_frame, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
		g.PixelOffsetMode = PixelOffsetMode.Default;
		g.InterpolationMode = InterpolationMode.HighQualityBicubic;
		DrawCloseBox(g);
		DrawText(g);
		DrawButtons(g);
	}

	private Rectangle ArtRect(int x, int y, int w, int h)
	{
		return new Rectangle(S(x * Px), S(y * Px), S(w * Px), S(h * Px));
	}

	private void DrawCloseBox(Graphics g)
	{
		_closeBox = ArtRect(162, 7, 7, 5);
		Color face = _hoverClose ? Color.FromArgb(214, 72, 56) : Color.FromArgb(168, 52, 40);
		PixelBox(g, _closeBox, face, Color.FromArgb(232, 120, 96), Color.FromArgb(110, 30, 24), Color.FromArgb(52, 22, 14));
		using Pen pen = new Pen(Color.FromArgb(255, 240, 230), S(3));
		int cx = _closeBox.X + _closeBox.Width / 2;
		int cy = _closeBox.Y + _closeBox.Height / 2;
		int r = S(5);
		g.SmoothingMode = SmoothingMode.None;
		g.DrawLine(pen, cx - r, cy - r, cx + r, cy + r);
		g.DrawLine(pen, cx - r, cy + r, cx + r, cy - r);
	}

	private void PixelBox(Graphics g, Rectangle r, Color face, Color light, Color dark, Color outline)
	{
		int p = Math.Max(1, S(Px * 0.75f));
		using (SolidBrush b = new SolidBrush(outline))
		{
			g.FillRectangle(b, r.X + p, r.Y, r.Width - p * 2, r.Height);
			g.FillRectangle(b, r.X, r.Y + p, r.Width, r.Height - p * 2);
		}
		Rectangle inner = Rectangle.Inflate(r, -p, -p);
		using (SolidBrush b = new SolidBrush(face))
		{
			g.FillRectangle(b, inner);
		}
		using (SolidBrush b = new SolidBrush(light))
		{
			g.FillRectangle(b, inner.X, inner.Y, inner.Width, p);
			g.FillRectangle(b, inner.X, inner.Y, p, inner.Height);
		}
		using (SolidBrush b = new SolidBrush(dark))
		{
			g.FillRectangle(b, inner.X, inner.Bottom - p, inner.Width, p);
			g.FillRectangle(b, inner.Right - p, inner.Y, p, inner.Height);
		}
	}

	private void DrawText(Graphics g)
	{
		Rectangle area = new Rectangle(S(29 * Px + 16), S(14 * Px + 10), S(138 * Px - 32), S(89 * Px - 16));
		for (int attempt = 0; attempt < 8; attempt++)
		{
			if (Layout(g, area, draw: false) <= area.Bottom)
			{
				break;
			}
			_textScale *= 0.92f;
		}
		int used = Layout(g, area, draw: false) - area.Y;
		if (used < area.Height)
		{
			area.Y += (area.Height - used) / 2;
		}
		Layout(g, area, draw: true);
	}

	private Font Scaled(Font f)
	{
		return (_textScale >= 0.999f) ? f : new Font(f.FontFamily, f.Size * _textScale, f.Style, GraphicsUnit.Pixel);
	}

	private int Layout(Graphics g, Rectangle area, bool draw)
	{
		Color ink = Color.FromArgb(58, 36, 18);
		Color title = Color.FromArgb(124, 40, 16);
		Color faint = Color.FromArgb(118, 84, 52);
		TextFormatFlags wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl;
		Font fTitle = Scaled(_title);
		Font fBody = Scaled(_body);
		Font fBold = Scaled(_bold);
		Font fSmall = Scaled(_small);
		Font fMono = Scaled(_mono);
		try
		{
			int y = area.Y;
			Size size = TextRenderer.MeasureText(g, _words.Title, fTitle, new Size(area.Width, 0), wrap);
			if (draw)
			{
				TextRenderer.DrawText(g, _words.Title, fTitle, new Rectangle(area.X, y, area.Width, size.Height), title, wrap | TextFormatFlags.HorizontalCenter);
			}
			y += size.Height + S(6);
			if (draw)
			{
				Divider(g, area.X + area.Width / 6, y, area.Width * 2 / 3);
			}
			y += S(12);
			size = TextRenderer.MeasureText(g, _words.Lead, fBody, new Size(area.Width, 0), wrap);
			if (draw)
			{
				TextRenderer.DrawText(g, _words.Lead, fBody, new Rectangle(area.X, y, area.Width, size.Height), ink, wrap);
			}
			y += size.Height + S(10);
			int badge = S(24);
			for (int i = 0; i < _words.Steps.Length; i++)
			{
				int textX = area.X + badge + S(10);
				int textW = area.Right - textX;
				size = TextRenderer.MeasureText(g, _words.Steps[i], fBody, new Size(textW, 0), wrap);
				int rowH = Math.Max(badge, size.Height);
				if (draw)
				{
					Badge(g, new Rectangle(area.X, y + Math.Max(0, (Math.Min(rowH, fBody.Height + S(4)) - badge) / 2), badge, badge), (i + 1).ToString(CultureInfo.InvariantCulture));
					TextRenderer.DrawText(g, _words.Steps[i], fBody, new Rectangle(textX, y + S(2), textW, size.Height), ink, wrap);
				}
				y += rowH + S(7);
			}
			y += S(3);
			size = TextRenderer.MeasureText(g, _words.Here, fBold, new Size(area.Width, 0), wrap);
			if (draw)
			{
				TextRenderer.DrawText(g, _words.Here, fBold, new Rectangle(area.X, y, area.Width, size.Height), ink, wrap);
			}
			y += size.Height + S(4);
			int boxH = fMono.Height + S(10);
			if (draw)
			{
				Rectangle box = new Rectangle(area.X, y, area.Width, boxH);
				using (SolidBrush b = new SolidBrush(Color.FromArgb(222, 202, 160)))
				{
					g.FillRectangle(b, box);
				}
				using (Pen pen = new Pen(Color.FromArgb(160, 120, 74), S(2)))
				{
					g.DrawRectangle(pen, box.X, box.Y, box.Width - 1, box.Height - 1);
				}
				TextRenderer.DrawText(g, _folder.TrimEnd('\\'), fMono, Rectangle.Inflate(box, -S(8), 0), Color.FromArgb(70, 44, 22), TextFormatFlags.VerticalCenter | TextFormatFlags.PathEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
			}
			y += boxH + S(8);
			string note = _status ?? _words.Need;
			size = TextRenderer.MeasureText(g, note, fSmall, new Size(area.Width, 0), wrap);
			if (draw)
			{
				TextRenderer.DrawText(g, note, fSmall, new Rectangle(area.X, y, area.Width, size.Height), (_status != null) ? title : faint, wrap | TextFormatFlags.HorizontalCenter);
			}
			y += size.Height;
			return y;
		}
		finally
		{
			if (!ReferenceEquals(fTitle, _title))
			{
				fTitle.Dispose();
				fBody.Dispose();
				fBold.Dispose();
				fSmall.Dispose();
				fMono.Dispose();
			}
		}
	}

	private void Divider(Graphics g, int x, int y, int width)
	{
		int p = S(3);
		using SolidBrush dark = new SolidBrush(Color.FromArgb(170, 128, 78));
		using SolidBrush gem = new SolidBrush(Color.FromArgb(176, 64, 36));
		for (int i = 0; i < width; i += p * 2)
		{
			g.FillRectangle(dark, x + i, y, p, p);
		}
		int cx = x + width / 2 - p;
		g.FillRectangle(gem, cx, y - p, p * 2, p * 3);
		g.FillRectangle(gem, cx - p, y, p * 4, p);
	}

	private void Badge(Graphics g, Rectangle r, string number)
	{
		PixelBox(g, r, Color.FromArgb(132, 82, 42), Color.FromArgb(184, 128, 70), Color.FromArgb(92, 56, 28), Color.FromArgb(54, 32, 16));
		using Font f = new Font(_bold.FontFamily, r.Height * 0.62f, FontStyle.Bold, GraphicsUnit.Pixel);
		TextRenderer.DrawText(g, number, f, r, Color.FromArgb(255, 224, 120), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
	}

	private void DrawButtons(Graphics g)
	{
		int gap = S(14);
		int height = S(36);
		int total = -gap;
		List<int> widths = new List<int>();
		foreach (Button b in _buttons)
		{
			int w = TextRenderer.MeasureText(g, b.Text, _button).Width + S(36);
			widths.Add(w);
			total += w + gap;
		}
		int x = (ClientSize.Width - total) / 2;
		int y = S(121 * Px) + (S(13 * Px) - height) / 2;
		for (int i = 0; i < _buttons.Count; i++)
		{
			Button b = _buttons[i];
			b.Bounds = new Rectangle(x, y, widths[i], height);
			bool hot = i == _hover;
			Color face = b.Primary ? (hot ? Color.FromArgb(96, 176, 80) : Color.FromArgb(74, 146, 62)) : (hot ? Color.FromArgb(124, 128, 156) : Color.FromArgb(96, 100, 124));
			Color light = b.Primary ? Color.FromArgb(146, 210, 116) : Color.FromArgb(158, 164, 192);
			Color dark = b.Primary ? Color.FromArgb(46, 98, 40) : Color.FromArgb(62, 64, 82);
			PixelBox(g, b.Bounds, face, light, dark, Color.FromArgb(24, 22, 30));
			Rectangle text = b.Bounds;
			TextRenderer.DrawText(g, b.Text, _button, new Rectangle(text.X + S(1), text.Y + S(2), text.Width, text.Height), Color.FromArgb(30, 30, 40), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
			TextRenderer.DrawText(g, b.Text, _button, text, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
			x += widths[i] + gap;
		}
	}

	private static Color C(int r, int g, int b)
	{
		return Color.FromArgb(r, g, b);
	}

	private static uint Hash(int x, int y, int salt)
	{
		uint h = (uint)(x * 374761393 + y * 668265263 + salt * 982451653);
		h = (h ^ (h >> 13)) * 1274126177u;
		return h ^ (h >> 16);
	}

	private void DrawStatic()
	{
		Bitmap a = _static;
		Color[] sky = { C(16, 18, 46), C(22, 26, 64), C(32, 36, 86), C(46, 48, 110), C(66, 60, 128), C(92, 72, 136) };
		int band = 112 / sky.Length + 1;
		for (int y = 0; y < ArtH; y++)
		{
			int i = Math.Min(sky.Length - 1, y / band);
			int into = y - i * band;
			for (int x = 0; x < ArtW; x++)
			{
				Color c = sky[i];
				if (i + 1 < sky.Length && into >= band - 3 && ((x + y) & 1) == 0)
				{
					c = sky[i + 1];
				}
				a.SetPixel(x, y, c);
			}
		}
		Moon(a, 183, 16, 7);
		for (int x = 0; x < ArtW; x++)
		{
			int far = 92 + (int)(5 * Math.Sin(x / 11.0) + 3 * Math.Sin(x / 4.3 + 1.7));
			for (int y = far; y < ArtH; y++)
			{
				a.SetPixel(x, y, C(36, 38, 84));
			}
			int near = 104 + (int)(4 * Math.Sin(x / 8.0 + 2.0) + 2 * Math.Sin(x / 3.1));
			for (int y = near; y < ArtH; y++)
			{
				a.SetPixel(x, y, C(28, 50, 62));
			}
		}
		for (int x = 0; x < ArtW; x++)
		{
			for (int y = 117; y < ArtH; y++)
			{
				Color c;
				if (y == 117)
				{
					if (Hash(x, y, 1) % 3 != 0)
					{
						continue;
					}
					c = C(86, 182, 74);
				}
				else if (y == 118)
				{
					c = C(92, 186, 78);
				}
				else if (y == 119)
				{
					c = C(60, 142, 58);
				}
				else if (y == 120 && Hash(x, y, 2) % 2 == 0)
				{
					c = C(60, 142, 58);
				}
				else
				{
					uint h = Hash(x, y, 3) % 23;
					c = (h == 0) ? C(126, 124, 134) : ((h < 5) ? C(94, 58, 32) : C(116, 74, 42));
				}
				a.SetPixel(x, y, c);
			}
		}
		Board(a, 22, 4, 152, 110);
	}

	private static void Moon(Bitmap a, int cx, int cy, int r)
	{
		for (int y = -r - 3; y <= r + 3; y++)
		{
			for (int x = -r - 3; x <= r + 3; x++)
			{
				int d = x * x + y * y;
				int px = cx + x;
				int py = cy + y;
				if (px < 0 || px >= ArtW || py < 0 || py >= ArtH)
				{
					continue;
				}
				if (d <= r * r)
				{
					Color c = C(244, 236, 204);
					if ((x - 2) * (x - 2) + (y + 2) * (y + 2) <= 3 || (x + 3) * (x + 3) + (y - 2) * (y - 2) <= 2 || (x == 1 && y == 4))
					{
						c = C(218, 206, 170);
					}
					else if (x + y > r - 2)
					{
						c = C(226, 214, 180);
					}
					a.SetPixel(px, py, c);
				}
				else if (d <= (r + 2) * (r + 2) && ((px + py) & 1) == 0)
				{
					Color under = a.GetPixel(px, py);
					a.SetPixel(px, py, C((under.R + 90) / 2, (under.G + 90) / 2, (under.B + 140) / 2));
				}
			}
		}
	}

	private static void Board(Bitmap a, int x0, int y0, int w, int h)
	{
		int x1 = x0 + w - 1;
		int y1 = y0 + h - 1;
		foreach (int post in new int[2] { x0 + 18, x1 - 22 })
		{
			for (int y = y1; y < 121; y++)
			{
				for (int x = post; x < post + 5; x++)
				{
					a.SetPixel(x, y, (x == post) ? C(70, 42, 22) : ((x == post + 4) ? C(58, 34, 18) : C(112, 70, 38)));
				}
			}
		}
		Color[] plank = { C(156, 100, 54), C(144, 92, 49) };
		for (int y = y0; y <= y1; y++)
		{
			for (int x = x0; x <= x1; x++)
			{
				bool corner = (x == x0 || x == x1) && (y == y0 || y == y1);
				if (corner)
				{
					continue;
				}
				Color c;
				if (x == x0 || x == x1 || y == y0 || y == y1)
				{
					c = C(52, 30, 14);
				}
				else if (x == x0 + 1 || y == y0 + 1)
				{
					c = C(190, 130, 74);
				}
				else if (x == x1 - 1 || y == y1 - 1)
				{
					c = C(92, 56, 28);
				}
				else
				{
					int row = (y - y0 - 2) / 9;
					int inRow = (y - y0 - 2) % 9;
					c = plank[row & 1];
					if (inRow == 8)
					{
						c = C(98, 60, 30);
					}
					else if (inRow == 0)
					{
						c = C(172, 114, 62);
					}
					else if (Hash(x / 3, y, row) % 11 == 0)
					{
						c = C(128, 80, 42);
					}
				}
				a.SetPixel(x, y, c);
			}
		}
		foreach (Point nail in new Point[4]
		{
			new Point(x0 + 3, y0 + 3),
			new Point(x1 - 4, y0 + 3),
			new Point(x0 + 3, y1 - 4),
			new Point(x1 - 4, y1 - 4)
		})
		{
			a.SetPixel(nail.X, nail.Y, C(214, 214, 224));
			a.SetPixel(nail.X + 1, nail.Y, C(150, 150, 166));
			a.SetPixel(nail.X, nail.Y + 1, C(150, 150, 166));
			a.SetPixel(nail.X + 1, nail.Y + 1, C(70, 54, 40));
		}
		int px0 = x0 + 7;
		int py0 = y0 + 9;
		int px1 = x1 - 7;
		int py1 = y1 - 6;
		for (int y = py0; y <= py1; y++)
		{
			for (int x = px0; x <= px1; x++)
			{
				bool edgeX = x == px0 || x == px1;
				bool edgeY = y == py0 || y == py1;
				if (edgeX && edgeY)
				{
					continue;
				}
				Color c;
				if (edgeX || edgeY)
				{
					c = C(120, 84, 46);
				}
				else if (x == px0 + 1 || y == py0 + 1)
				{
					c = C(250, 240, 214);
				}
				else if (x == px1 - 1 || y == py1 - 1)
				{
					c = C(214, 192, 150);
				}
				else
				{
					uint n = Hash(x, y, 9) % 29;
					c = (n == 0) ? C(228, 212, 176) : C(240, 228, 196);
				}
				a.SetPixel(x, y, c);
			}
		}
	}

	private void RenderArt()
	{
		using (Graphics g = Graphics.FromImage(_frame))
		{
			g.DrawImageUnscaled(_static, 0, 0);
		}
		Stars();
		Torch(185, 102);
		Slime(5, 117);
	}

	private void Stars()
	{
		for (int i = 0; i < 46; i++)
		{
			int x = (int)(Hash(i, 0, 21) % ArtW);
			int y = (int)(Hash(i, 1, 21) % 96);
			bool onBoard = x >= 20 && x <= 175 && y >= 2;
			bool onMoon = Math.Abs(x - 183) < 11 && Math.Abs(y - 16) < 11;
			if (onBoard || onMoon || _static.GetPixel(x, y).G > 44 && y > 85)
			{
				continue;
			}
			int phase = (int)((_tick + Hash(i, 2, 21) % 17) % 17);
			if (phase == 0)
			{
				continue;
			}
			bool big = Hash(i, 3, 21) % 5 == 0;
			Color c = (phase < 3) ? C(150, 150, 190) : C(236, 236, 255);
			_frame.SetPixel(x, y, c);
			if (big && phase > 4 && phase < 12)
			{
				Color halo = C(120, 120, 176);
				Set(x - 1, y, halo);
				Set(x + 1, y, halo);
				Set(x, y - 1, halo);
				Set(x, y + 1, halo);
			}
		}
	}

	private void Set(int x, int y, Color c)
	{
		if (x >= 0 && y >= 0 && x < ArtW && y < ArtH)
		{
			_frame.SetPixel(x, y, c);
		}
	}

	private void Torch(int x, int y)
	{
		for (int i = 0; i < 15; i++)
		{
			Set(x, y + i, C(104, 64, 34));
			Set(x + 1, y + i, C(78, 46, 24));
		}
		Set(x - 1, y + 1, C(70, 70, 82));
		Set(x + 2, y + 1, C(70, 70, 82));
		int f = _tick % 4;
		Color[] glow = { C(255, 238, 150), C(255, 188, 70), C(236, 110, 40) };
		Set(x, y, glow[0]);
		Set(x + 1, y, glow[0]);
		Set(x, y - 1, glow[(f == 2) ? 1 : 0]);
		Set(x + 1, y - 1, glow[1]);
		Set(x + ((f & 1) == 0 ? 0 : 1), y - 2, glow[1]);
		Set(x + ((f < 2) ? 1 : 0), y - 3, glow[2]);
		if (f == 1 || f == 3)
		{
			Set(x + ((f == 1) ? -1 : 2), y - 1, glow[2]);
		}
		if (f == 0)
		{
			Set(x, y - 4, glow[2]);
		}
		for (int dy = -4; dy <= 3; dy++)
		{
			for (int dx = -4; dx <= 5; dx++)
			{
				int px = x + dx;
				int py = y + dy;
				if (px < 0 || py < 0 || px >= ArtW || py >= ArtH || (dx >= 0 && dx <= 1 && dy >= -4))
				{
					continue;
				}
				int d = dx * dx + dy * dy;
				if (d < 18 && ((px + py + _tick) & 1) == 0)
				{
					Color under = _frame.GetPixel(px, py);
					_frame.SetPixel(px, py, C(Math.Min(255, under.R + 40), Math.Min(255, under.G + 24), under.B));
				}
			}
		}
	}

	private static readonly string[] SlimeRest =
	{
		"....oooooo....",
		"..oohhlllloo..",
		".ohhllllllllo.",
		"ohhllllllllllo",
		"ohllellllellbo",
		"olllellllellbo",
		"ollllllllllbbo",
		"obllllllllbbbo",
		".obbbbbbbbbbo.",
		"..oooooooooo.."
	};

	private static readonly string[] SlimeSquash =
	{
		"....oooooooo....",
		"..oohhlllllloo..",
		".ohhllllllllllo.",
		"ohllleelllleelbo",
		"olllllllllllllbo",
		"oblllllllllllbbo",
		".obbbbbbbbbbbbo.",
		"..oooooooooooo.."
	};

	private void Slime(int x, int ground)
	{
		int phase = _tick % 12;
		int lift = phase switch
		{
			3 => 2,
			4 => 4,
			5 => 5,
			6 => 5,
			7 => 4,
			8 => 2,
			_ => 0
		};
		string[] art = (phase == 0 || phase == 1 || phase == 10) ? SlimeSquash : SlimeRest;
		int top = ground - art.Length - lift;
		for (int row = 0; row < art.Length; row++)
		{
			string line = art[row];
			for (int col = 0; col < line.Length; col++)
			{
				Color? c = line[col] switch
				{
					'o' => C(26, 46, 112),
					'l' => C(72, 132, 236),
					'h' => C(176, 212, 255),
					'b' => C(48, 92, 190),
					'e' => C(18, 22, 44),
					_ => null
				};
				if (c.HasValue)
				{
					Set(x + col - (art.Length == SlimeSquash.Length ? 1 : 0), top + row, c.Value);
				}
			}
		}
		if (lift > 0)
		{
			for (int col = 2; col < 12; col++)
			{
				if (((col + _tick) & 1) == 0)
				{
					Color under = _frame.GetPixel(x + col, ground);
					Set(x + col, ground, C(under.R * 3 / 4, under.G * 3 / 4, under.B * 3 / 4));
				}
			}
		}
		Bubble(x + 3, top - 12);
	}

	private static readonly string[] Question =
	{
		".wwwwwww.",
		"wwwkkkwww",
		"wwkwwwkww",
		"wwwwwkwww",
		"wwwwkwwww",
		"wwwwwwwww",
		"wwwwkwwww",
		".wwwwwww.",
		"...ww....",
		"..w......"
	};

	private void Bubble(int x, int y)
	{
		if ((_tick / 6) % 4 == 3)
		{
			return;
		}
		for (int row = 0; row < Question.Length; row++)
		{
			for (int col = 0; col < Question[row].Length; col++)
			{
				char ch = Question[row][col];
				if (ch == 'w')
				{
					Set(x + col, y + row, C(250, 250, 255));
				}
				else if (ch == 'k')
				{
					Set(x + col, y + row, C(40, 40, 70));
				}
			}
		}
	}

	private static Words Pick(string language, bool steam)
	{
		Words w = Wording(language);
		Words other = Wording(language, steamCause: true);
		if (steam)
		{
			w.Title = other.Title;
			w.Lead = other.Lead;
			w.Steps = other.Steps;
		}
		return w;
	}

	private static Words Wording(string language, bool steamCause = false)
	{
		switch (language)
		{
		case "es":
			return steamCause ? new Words
			{
				Title = "Steam no dejó abrir Terraria",
				Lead = "IsaClient está en el lugar correcto, pero Steam no pudo iniciar el juego.",
				Steps = new[] { "Abre Steam e inicia sesión con la cuenta que tiene Terraria.", "Revisa que Terraria esté en tu biblioteca y bien instalado.", "Vuelve a abrir IsaClient." }
			} : new Words
			{
				Title = "Aquí no está Terraria",
				Lead = "IsaClient funciona junto con tu propio Terraria. Para abrirse tiene que estar dentro de la carpeta de Terraria, y ahora mismo no lo está.",
				Steps = new[] { "Abre la carpeta de Terraria. En Steam: clic derecho en Terraria > Administrar > Ver archivos locales.", "Mueve el archivo de IsaClient a esa carpeta, al lado del Terraria.exe original.", "Abre IsaClient desde ahí, con Steam abierto." },
				Here = "IsaClient está aquí:",
				Need = "Necesitas Terraria de Steam o de GOG.",
				Find = "Buscar Terraria",
				OpenFolder = "Abrir esta carpeta",
				OpenSteam = "Abrir Steam",
				Close = "Cerrar",
				NotFound = "No encontré Terraria. Muévelo a mano siguiendo los pasos."
			};
		case "pt":
			return steamCause ? new Words
			{
				Title = "O Steam não deixou o Terraria abrir",
				Lead = "O IsaClient está no lugar certo, mas o Steam não conseguiu iniciar o jogo.",
				Steps = new[] { "Abra o Steam e entre na conta que tem o Terraria.", "Verifique se o Terraria está na sua biblioteca e totalmente instalado.", "Abra o IsaClient de novo." }
			} : new Words
			{
				Title = "O Terraria não está aqui",
				Lead = "O IsaClient funciona junto com o seu próprio Terraria. Para abrir, ele precisa estar dentro da pasta do Terraria, e agora não está.",
				Steps = new[] { "Abra a pasta do Terraria. No Steam: botão direito em Terraria > Gerenciar > Procurar arquivos locais.", "Mova o arquivo do IsaClient para essa pasta, ao lado do Terraria.exe original.", "Abra o IsaClient de lá, com o Steam aberto." },
				Here = "O IsaClient está aqui:",
				Need = "Você precisa do Terraria da Steam ou da GOG.",
				Find = "Encontrar o Terraria",
				OpenFolder = "Abrir esta pasta",
				OpenSteam = "Abrir o Steam",
				Close = "Fechar",
				NotFound = "Não encontrei o Terraria. Mova o arquivo seguindo os passos."
			};
		case "fr":
			return steamCause ? new Words
			{
				Title = "Steam n'a pas laissé Terraria démarrer",
				Lead = "IsaClient est au bon endroit, mais Steam n'a pas pu lancer le jeu.",
				Steps = new[] { "Ouvrez Steam et connectez-vous au compte qui possède Terraria.", "Vérifiez que Terraria est dans votre bibliothèque et bien installé.", "Relancez IsaClient." }
			} : new Words
			{
				Title = "Terraria n'est pas ici",
				Lead = "IsaClient fonctionne avec votre propre Terraria. Pour démarrer, il doit être dans le dossier de Terraria, et ce n'est pas le cas.",
				Steps = new[] { "Ouvrez le dossier de Terraria. Dans Steam : clic droit sur Terraria > Gérer > Parcourir les fichiers locaux.", "Déplacez le fichier IsaClient dans ce dossier, à côté du Terraria.exe d'origine.", "Lancez IsaClient depuis là, avec Steam ouvert." },
				Here = "IsaClient se trouve ici :",
				Need = "Il faut Terraria sur Steam ou GOG.",
				Find = "Trouver Terraria",
				OpenFolder = "Ouvrir ce dossier",
				OpenSteam = "Ouvrir Steam",
				Close = "Fermer",
				NotFound = "Terraria introuvable. Déplacez le fichier en suivant les étapes."
			};
		case "de":
			return steamCause ? new Words
			{
				Title = "Steam hat Terraria nicht starten lassen",
				Lead = "IsaClient liegt am richtigen Ort, aber Steam konnte das Spiel nicht starten.",
				Steps = new[] { "Öffne Steam und melde dich mit dem Konto an, das Terraria besitzt.", "Prüfe, ob Terraria in deiner Bibliothek und vollständig installiert ist.", "Starte IsaClient erneut." }
			} : new Words
			{
				Title = "Terraria ist nicht hier",
				Lead = "IsaClient läuft zusammen mit deinem eigenen Terraria. Zum Starten muss es im Terraria-Ordner liegen, und das tut es gerade nicht.",
				Steps = new[] { "Öffne den Terraria-Ordner. In Steam: Rechtsklick auf Terraria > Verwalten > Lokale Dateien durchsuchen.", "Verschiebe die IsaClient-Datei in diesen Ordner, neben die originale Terraria.exe.", "Starte IsaClient von dort, während Steam läuft." },
				Here = "IsaClient liegt hier:",
				Need = "Du brauchst Terraria von Steam oder GOG.",
				Find = "Terraria suchen",
				OpenFolder = "Diesen Ordner öffnen",
				OpenSteam = "Steam öffnen",
				Close = "Schließen",
				NotFound = "Terraria nicht gefunden. Verschiebe die Datei wie beschrieben."
			};
		case "it":
			return steamCause ? new Words
			{
				Title = "Steam non ha fatto partire Terraria",
				Lead = "IsaClient è nel posto giusto, ma Steam non è riuscito ad avviare il gioco.",
				Steps = new[] { "Apri Steam ed entra con l'account che ha Terraria.", "Controlla che Terraria sia nella tua libreria e installato del tutto.", "Riapri IsaClient." }
			} : new Words
			{
				Title = "Terraria non è qui",
				Lead = "IsaClient funziona insieme al tuo Terraria. Per avviarsi deve stare nella cartella di Terraria, e adesso non c'è.",
				Steps = new[] { "Apri la cartella di Terraria. Su Steam: tasto destro su Terraria > Gestisci > Sfoglia i file locali.", "Sposta il file di IsaClient in quella cartella, accanto al Terraria.exe originale.", "Avvia IsaClient da lì, con Steam aperto." },
				Here = "IsaClient si trova qui:",
				Need = "Ti serve Terraria da Steam o GOG.",
				Find = "Trova Terraria",
				OpenFolder = "Apri questa cartella",
				OpenSteam = "Apri Steam",
				Close = "Chiudi",
				NotFound = "Terraria non trovato. Sposta il file seguendo i passi."
			};
		case "ru":
			return steamCause ? new Words
			{
				Title = "Steam не дал запустить Terraria",
				Lead = "IsaClient лежит в правильном месте, но Steam не смог запустить игру.",
				Steps = new[] { "Откройте Steam и войдите в аккаунт, где есть Terraria.", "Проверьте, что Terraria есть в библиотеке и полностью установлена.", "Запустите IsaClient снова." }
			} : new Words
			{
				Title = "Здесь нет Terraria",
				Lead = "IsaClient работает вместе с вашей Terraria. Чтобы запуститься, он должен лежать в папке Terraria, а сейчас он не там.",
				Steps = new[] { "Откройте папку Terraria. В Steam: правый клик по Terraria > Управление > Просмотреть локальные файлы.", "Переместите файл IsaClient в эту папку, рядом с оригинальным Terraria.exe.", "Запускайте IsaClient оттуда, при открытом Steam." },
				Here = "IsaClient сейчас здесь:",
				Need = "Нужна Terraria из Steam или GOG.",
				Find = "Найти Terraria",
				OpenFolder = "Открыть эту папку",
				OpenSteam = "Открыть Steam",
				Close = "Закрыть",
				NotFound = "Terraria не найдена. Переместите файл по шагам выше."
			};
		case "pl":
			return steamCause ? new Words
			{
				Title = "Steam nie pozwolił uruchomić Terrarii",
				Lead = "IsaClient jest we właściwym miejscu, ale Steam nie mógł uruchomić gry.",
				Steps = new[] { "Otwórz Steam i zaloguj się na konto, które ma Terrarię.", "Sprawdź, czy Terraria jest w bibliotece i w pełni zainstalowana.", "Uruchom IsaClient jeszcze raz." }
			} : new Words
			{
				Title = "Tu nie ma Terrarii",
				Lead = "IsaClient działa razem z twoją Terrarią. Żeby się uruchomić, musi być w folderze Terrarii, a teraz go tam nie ma.",
				Steps = new[] { "Otwórz folder Terrarii. W Steamie: prawy klik na Terraria > Zarządzaj > Przeglądaj pliki lokalne.", "Przenieś plik IsaClient do tego folderu, obok oryginalnego Terraria.exe.", "Uruchamiaj IsaClient stamtąd, przy włączonym Steamie." },
				Here = "IsaClient jest tutaj:",
				Need = "Potrzebujesz Terrarii ze Steama lub GOG.",
				Find = "Znajdź Terrarię",
				OpenFolder = "Otwórz ten folder",
				OpenSteam = "Otwórz Steam",
				Close = "Zamknij",
				NotFound = "Nie znaleziono Terrarii. Przenieś plik według kroków."
			};
		case "zh":
			return steamCause ? new Words
			{
				Title = "Steam 没有让 Terraria 启动",
				Lead = "IsaClient 的位置是对的，但 Steam 无法启动游戏。",
				Steps = new[] { "打开 Steam，并登录拥有 Terraria 的账号。", "确认 Terraria 在你的库中，并且已完整安装。", "重新打开 IsaClient。" }
			} : new Words
			{
				Title = "这里没有 Terraria",
				Lead = "IsaClient 需要和你自己的 Terraria 一起使用。它必须放在 Terraria 的文件夹里才能启动，但现在不在。",
				Steps = new[] { "打开 Terraria 的文件夹。在 Steam 中：右键点击 Terraria > 管理 > 浏览本地文件。", "把 IsaClient 文件移到这个文件夹里，放在原版 Terraria.exe 旁边。", "在 Steam 打开的情况下，从那里启动 IsaClient。" },
				Here = "IsaClient 现在的位置：",
				Need = "你需要 Steam 或 GOG 版的 Terraria。",
				Find = "帮我找 Terraria",
				OpenFolder = "打开这个文件夹",
				OpenSteam = "打开 Steam",
				Close = "关闭",
				NotFound = "没有找到 Terraria。请按照上面的步骤手动移动文件。"
			};
		default:
			return steamCause ? new Words
			{
				Title = "Steam didn't let Terraria start",
				Lead = "IsaClient is in the right place, but Steam couldn't start the game.",
				Steps = new[] { "Open Steam and log in to the account that has Terraria.", "Check that Terraria is in your library and fully installed.", "Open IsaClient again." }
			} : new Words
			{
				Title = "Terraria isn't here",
				Lead = "IsaClient works together with your own copy of Terraria. It has to be inside the Terraria folder to start, and right now it isn't.",
				Steps = new[] { "Open your Terraria folder. In Steam: right-click Terraria > Manage > Browse local files.", "Move the IsaClient file into that folder, next to the original Terraria.exe.", "Open IsaClient from there, with Steam open." },
				Here = "IsaClient is here:",
				Need = "You need Terraria from Steam or GOG.",
				Find = "Find Terraria for me",
				OpenFolder = "Open this folder",
				OpenSteam = "Open Steam",
				Close = "Close",
				NotFound = "Terraria wasn't found. Move the file by hand with the steps above."
			};
		}
	}
}
