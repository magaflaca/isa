using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using IsaClient.Core;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace IsaClient.ChatImages;

/// <summary>
/// One picture ready to draw at one size (a chat thumbnail, the viewer): decoded by GDI+ and shrunk smoothly. An
/// animated GIF stays encoded: while it is drawn, the next frame is decoded on a background thread and put in the same
/// texture, so a long GIF costs one frame of memory.
/// </summary>
internal sealed class ImageFrames : IDisposable
{
	private readonly object _sync = new object();

	private GifDecoder _gif;

	private Pixels _still;

	/// <summary>The colors of a picture that doesn't move, to make its texture again if the graphics device changes.</summary>
	private XnaColor[] _stillColors;

	private int[] _delays;

	private Texture2D _texture;

	private XnaColor[] _ready;

	private int _readyIndex = -1;

	private int _shown = -1;

	private bool _decoding;

	private bool _disposed;

	private readonly Stopwatch _clock = new Stopwatch();

	private long _frameStart;

	/// <summary>Size of the decoded frames.</summary>
	public int Width { get; private set; }

	public int Height { get; private set; }

	/// <summary>Size of the picture itself.</summary>
	public int SourceWidth { get; private set; }

	public int SourceHeight { get; private set; }

	public int FrameCount { get; private set; } = 1;

	public bool Animated => FrameCount > 1;

	public static Microsoft.Xna.Framework.Point Measure(byte[] data, out bool animated)
	{
		if (!ImageInfo.TryMeasure(data, out int width, out int height, out animated))
		{
			throw new InvalidDataException("Not a picture");
		}
		return new Microsoft.Xna.Framework.Point(width, height);
	}

	public static ImageFrames Open(byte[] data, int maxWidth, int maxHeight, bool animate)
	{
		ImageFrames frames = new ImageFrames();
		try
		{
			int count = 1;
			if (GifDecoder.IsGif(data))
			{
				frames._gif = new GifDecoder(data);
				count = animate ? frames._gif.FrameCount : 1;
				frames.SourceWidth = frames._gif.Width;
				frames.SourceHeight = frames._gif.Height;
			}
			else
			{
				frames._still = IsaClient.ChatImages.PictureFiles.ReadPixels(data) ?? throw new InvalidDataException("Not a picture");
				frames.SourceWidth = frames._still.Width;
				frames.SourceHeight = frames._still.Height;
			}
			double scale = Math.Min(1.0, Math.Min((double)maxWidth / frames.SourceWidth, (double)maxHeight / frames.SourceHeight));
			frames.Width = Math.Max(1, (int)Math.Round(frames.SourceWidth * scale));
			frames.Height = Math.Max(1, (int)Math.Round(frames.SourceHeight * scale));
			frames.FrameCount = count;
			if (count > 1)
			{
				frames._delays = frames._gif.Delays();
			}
			frames._ready = frames.Decode(0);
			frames._readyIndex = 0;
			if (count <= 1)
			{
				frames._stillColors = frames._ready;
				frames.ReleaseImage();
			}
			return frames;
		}
		catch
		{
			frames.ReleaseImage();
			throw;
		}
	}

	private XnaColor[] Decode(int index)
	{
		lock (_sync)
		{
			Pixels frame = (_gif != null) ? _gif.Frame(index) : _still;
			if (frame == null)
			{
				return null;
			}
			Pixels sized = (frame.Width == Width && frame.Height == Height) ? frame : frame.Resized(Width, Height, smooth: Width < SourceWidth);
			return sized.ToColors(premultiply: true);
		}
	}

	/// <summary>Main thread, each time it is drawn: the texture (null until the first frame is ready), animated when <paramref name="animate"/>.</summary>
	public Texture2D Update(bool animate)
	{
		if (_disposed)
		{
			return null;
		}
		lock (_sync)
		{
			if (_texture != null && _texture.IsDisposed)
			{
				_texture = null;
				if (!Animated && _ready == null)
				{
					_ready = _stillColors;
					_readyIndex = 0;
					_shown = -1;
				}
			}
			if (_ready != null)
			{
				bool due = _shown < 0 || !_clock.IsRunning || _clock.ElapsedMilliseconds - _frameStart >= _delays[_shown];
				if (due)
				{
					if (_texture == null || _texture.IsDisposed)
					{
						_texture = new Texture2D(Main.instance.GraphicsDevice, Width, Height, mipMap: false, SurfaceFormat.Color);
					}
					_texture.SetData(_ready);
					long now = _clock.ElapsedMilliseconds;
					// Keeps time without drifting, but starts over after a pause (not drawn, game hitch).
					_frameStart = (_shown < 0 || now - _frameStart > 2 * _delays[_shown]) ? now : (_frameStart + _delays[_shown]);
					_shown = _readyIndex;
					_ready = null;
					_readyIndex = -1;
					if (!_clock.IsRunning)
					{
						_clock.Start();
					}
				}
			}
		}
		if (Animated && animate && _shown >= 0)
		{
			RequestDecode((_shown + 1) % FrameCount);
		}
		return _texture;
	}

	private void RequestDecode(int index)
	{
		lock (_sync)
		{
			if (_ready != null || _decoding || (_gif == null && _still == null))
			{
				return;
			}
			_decoding = true;
		}
		Task.Run(delegate
		{
			XnaColor[] pixels = null;
			try
			{
				pixels = Decode(index);
			}
			catch (Exception ex)
			{
				ClientLog.LogException(ex);
			}
			lock (_sync)
			{
				_decoding = false;
				if (pixels != null && !_disposed)
				{
					_ready = pixels;
					_readyIndex = index;
				}
			}
		});
	}

	private void ReleaseImage()
	{
		lock (_sync)
		{
			_gif = null;
			_still = null;
		}
	}

	/// <summary>
	/// Any thread. The texture goes on the next update, not now: it may already be in a sprite batch of this frame (a chip
	/// removed with a click is drawn first), and the batch draws everything at its end.
	/// </summary>
	public void Dispose()
	{
		_disposed = true;
		ReleaseImage();
		lock (_sync)
		{
			_ready = null;
			_stillColors = null;
		}
		Texture2D texture = _texture;
		_texture = null;
		if (texture != null)
		{
			Main.QueueMainThreadAction(texture.Dispose);
		}
	}
}
