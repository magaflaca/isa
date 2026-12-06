using System;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Graphics;
using Terraria;
using Terraria.GameContent;

namespace IsaClient.Core;

public static class TextPixels
{
	private static SpriteBatch _batch;

	public static Vector2 Measure(string text, float scale, bool big = false)
	{
		DynamicSpriteFont font = big ? FontAssets.DeathText.Value : FontAssets.MouseText.Value;
		return font.MeasureString(text ?? "") * scale;
	}

	public static void Draw(Pixels target, string text, int x, int y, Color color, float scale, bool big = false, bool shadow = false)
	{
		if (string.IsNullOrEmpty(text))
		{
			return;
		}
		Pixels rendered = Render(text, color, scale, big, shadow);
		if (rendered != null)
		{
			target.Draw(rendered, new Rectangle(x, y, rendered.Width, rendered.Height));
		}
	}

	public static Pixels Render(string text, Color color, float scale, bool big = false, bool shadow = false)
	{
		if (string.IsNullOrEmpty(text) || Main.instance == null || Main.dedServ)
		{
			return null;
		}
		if (Thread.CurrentThread.Name == "Main Thread")
		{
			return RenderNow(text, color, scale, big, shadow);
		}
		Pixels result = null;
		using ManualResetEventSlim done = new ManualResetEventSlim(false);
		Main.QueueMainThreadAction(delegate
		{
			try
			{
				result = RenderNow(text, color, scale, big, shadow);
			}
			catch (Exception ex)
			{
				ClientLog.LogException(ex);
			}
			finally
			{
				done.Set();
			}
		});
		done.Wait(5000);
		return result;
	}

	private static Pixels RenderNow(string text, Color color, float scale, bool big, bool shadow)
	{
		GraphicsDevice device = Main.instance.GraphicsDevice;
		DynamicSpriteFont font = big ? FontAssets.DeathText.Value : FontAssets.MouseText.Value;
		Vector2 size = font.MeasureString(text) * scale;
		int width = Math.Max(1, (int)Math.Ceiling(size.X) + 4);
		int height = Math.Max(1, (int)Math.Ceiling(size.Y) + 4);
		RenderTargetBinding[] previous = device.GetRenderTargets();
		using RenderTarget2D target = new RenderTarget2D(device, width, height, mipMap: false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
		_batch ??= new SpriteBatch(device);
		device.SetRenderTarget(target);
		device.Clear(Color.Transparent);
		_batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
		if (shadow)
		{
			_batch.DrawString(font, text, new Vector2(3f, 3f), Color.Black * 0.6f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
		}
		_batch.DrawString(font, text, new Vector2(2f, 2f), color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
		_batch.End();
		device.SetRenderTargets(previous);
		Color[] colors = new Color[width * height];
		target.GetData(colors);
		Pixels pixels = new Pixels(width, height);
		for (int i = 0; i < colors.Length; i++)
		{
			Color c = colors[i];
			int a = c.A;
			int o = i * 4;
			if (a == 0)
			{
				continue;
			}
			pixels.Data[o] = (byte)Math.Min(255, c.R * 255 / a);
			pixels.Data[o + 1] = (byte)Math.Min(255, c.G * 255 / a);
			pixels.Data[o + 2] = (byte)Math.Min(255, c.B * 255 / a);
			pixels.Data[o + 3] = (byte)a;
		}
		return pixels;
	}
}
