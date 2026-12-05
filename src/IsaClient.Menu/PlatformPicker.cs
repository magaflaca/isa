using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.UI.Chat;
using IsaClient.Networking;

namespace IsaClient.Menu;

public static class PlatformPicker
{
	private const int IconPixels = 16;

	private const int RowHeight = 30;

	private const int Width = 236;

	private const int Padding = 6;

	private static readonly Dictionary<PlatformUser.Platform, Texture2D> Icons = new Dictionary<PlatformUser.Platform, Texture2D>();

	private static bool _open;

	private static Vector2 _anchor;

	private static float _fade;

	private static Rectangle _box;

	public static bool IsOpen => _open && Main.gameMenu && PlatformMode.CanChange;

	public static bool Blocks(Point mouse)
	{
		return IsOpen && _box.Contains(mouse);
	}

	public static void Toggle(Vector2 anchor)
	{
		_open = !_open;
		_anchor = anchor;
		_fade = 0f;
		SoundEngine.PlaySound(_open ? 10 : 11);
	}

	public static void Close()
	{
		_open = false;
	}

	public static Texture2D Icon(PlatformChoice choice)
	{
		if (!Icons.TryGetValue(choice.Id, out Texture2D texture) || texture == null || texture.IsDisposed)
		{
			texture = new Texture2D(Main.instance.GraphicsDevice, IconPixels, IconPixels);
			texture.SetData(Paint(choice));
			Icons[choice.Id] = texture;
		}
		return texture;
	}

	public static void DrawIcon(SpriteBatch sb, PlatformChoice choice, Vector2 center, int scale, Color tint)
	{
		Texture2D texture = Icon(choice);
		sb.Draw(texture, center, null, tint, 0f, new Vector2(IconPixels / 2f), scale, SpriteEffects.None, 0f);
	}

	public static void Draw(SpriteBatch sb, Point mouse)
	{
		if (!IsOpen)
		{
			_open = false;
			return;
		}
		_fade = Math.Min(1f, _fade + 0.15f);
		DynamicSpriteFont font = FontAssets.MouseText.Value;
		int height = Padding * 2 + 20 + PlatformMode.Choices.Length * RowHeight;
		int x = (int)_anchor.X;
		int y = (int)_anchor.Y;
		x = Math.Max(4, Math.Min(x, Main.screenWidth - Width - 4));
		y = Math.Max(4, Math.Min(y, Main.screenHeight - height - 4));
		y += (int)((1f - _fade) * 8f);
		_box = new Rectangle(x, y, Width, height);
		Utils.DrawInvBG(sb, _box, new Color(24, 28, 48) * (0.94f * _fade));
		Text(sb, font, "Play as", new Vector2(x + Padding + 4, y + Padding), new Color(255, 231, 69) * _fade, 0.8f);
		PlatformUser.Platform current = PlatformMode.Current;
		PlatformChoice hovered = null;
		int rowY = y + Padding + 20;
		foreach (PlatformChoice choice in PlatformMode.Choices)
		{
			Rectangle row = new Rectangle(x + Padding, rowY, Width - Padding * 2, RowHeight - 2);
			bool hover = row.Contains(mouse);
			bool selected = choice.Id == current;
			if (selected || hover)
			{
				Utils.DrawInvBG(sb, row, (selected ? new Color(73, 94, 171) : new Color(52, 60, 98)) * ((hover ? 0.95f : 0.75f) * _fade));
			}
			DrawIcon(sb, choice, new Vector2(row.X + 18, row.Center.Y), 2, Color.White * _fade);
			Color color = selected ? Color.White : (hover ? new Color(255, 240, 200) : new Color(205, 210, 225));
			Text(sb, font, choice.Name, new Vector2(row.X + 38, row.Y + 6), color * _fade, 0.85f);
			if (hover)
			{
				hovered = choice;
			}
			rowY += RowHeight;
		}
		if (_box.Contains(mouse))
		{
			Main.LocalPlayer.mouseInterface = true;
		}
		if (hovered != null)
		{
			Main.instance.MouseText(IsaClient.Languages.L10n.T(PlatformMode.Tooltip(hovered)), 0, 0);
		}
		if (Main.mouseLeft && Main.mouseLeftRelease)
		{
			Main.mouseLeftRelease = false;
			if (hovered != null)
			{
				PlatformMode.Choose(hovered.Id);
				_open = false;
			}
			else if (!_box.Contains(mouse))
			{
				_open = false;
			}
		}
		if (Main.keyState.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.Escape) && !Main.oldKeyState.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.Escape))
		{
			_open = false;
		}
	}

	private static void Text(SpriteBatch sb, DynamicSpriteFont font, string text, Vector2 position, Color color, float scale)
	{
		ChatManager.DrawColorCodedStringWithShadow(sb, font, IsaClient.Languages.L10n.T(text), position, color, 0f, Vector2.Zero, new Vector2(scale), -1f, 1.5f);
	}

	private static Color[] Paint(PlatformChoice choice)
	{
		Color[] pixels = new Color[IconPixels * IconPixels];
		Color outline = new Color(20, 22, 32);
		Color body = Rgb(choice.Body);
		Color accent = Rgb(choice.Accent);
		Color light = Color.Lerp(body, Color.White, 0.35f);
		Color shade = Color.Lerp(body, Color.Black, 0.3f);
		switch (choice.Look)
		{
		case PlatformLook.Monitor:
			Box(pixels, 1, 1, 14, 10, outline);
			Box(pixels, 2, 2, 12, 8, body);
			Box(pixels, 3, 3, 10, 6, accent);
			Box(pixels, 4, 4, 3, 1, Color.Lerp(accent, Color.White, 0.6f));
			Box(pixels, 4, 5, 1, 1, Color.Lerp(accent, Color.White, 0.6f));
			Box(pixels, 2, 9, 12, 1, shade);
			Box(pixels, 6, 11, 4, 2, outline);
			Box(pixels, 7, 11, 2, 2, shade);
			Box(pixels, 4, 13, 8, 2, outline);
			Box(pixels, 5, 13, 6, 1, body);
			break;
		case PlatformLook.Phone:
			Box(pixels, 4, 0, 8, 16, outline);
			Box(pixels, 5, 1, 6, 14, body);
			Box(pixels, 5, 2, 6, 10, accent);
			Box(pixels, 6, 3, 2, 1, Color.Lerp(accent, Color.White, 0.6f));
			Box(pixels, 6, 4, 1, 1, Color.Lerp(accent, Color.White, 0.6f));
			Box(pixels, 7, 13, 2, 1, light);
			Box(pixels, 7, 1, 2, 1, shade);
			break;
		default:
			Box(pixels, 1, 4, 14, 7, outline);
			Box(pixels, 0, 6, 16, 6, outline);
			Box(pixels, 2, 5, 12, 6, body);
			Box(pixels, 1, 7, 14, 4, body);
			Box(pixels, 1, 11, 4, 2, outline);
			Box(pixels, 11, 11, 4, 2, outline);
			Box(pixels, 2, 11, 2, 1, body);
			Box(pixels, 12, 11, 2, 1, body);
			Box(pixels, 2, 5, 12, 1, light);
			Box(pixels, 3, 8, 3, 1, shade);
			Box(pixels, 4, 7, 1, 3, shade);
			Box(pixels, 11, 7, 1, 1, accent);
			Box(pixels, 10, 8, 1, 1, accent);
			Box(pixels, 12, 8, 1, 1, accent);
			Box(pixels, 11, 9, 1, 1, accent);
			Box(pixels, 7, 7, 2, 1, shade);
			break;
		}
		return pixels;
	}

	private static void Box(Color[] pixels, int x, int y, int w, int h, Color color)
	{
		for (int j = y; j < y + h && j < IconPixels; j++)
		{
			for (int i = x; i < x + w && i < IconPixels; i++)
			{
				if (i >= 0 && j >= 0)
				{
					pixels[j * IconPixels + i] = color;
				}
			}
		}
	}

	private static Color Rgb(uint rgb)
	{
		return new Color((int)((rgb >> 16) & 0xFF), (int)((rgb >> 8) & 0xFF), (int)(rgb & 0xFF));
	}
}
