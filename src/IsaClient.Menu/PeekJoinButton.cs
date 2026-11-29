using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.UI;

namespace IsaClient.Menu;

/// <summary>The Peek button of a server in the multiplayer lobby (IsaClient.Networking.PeekJoin): the game's button backing with an eye.</summary>
public class PeekJoinButton : UIImageButton
{
	private static readonly string[] Eye =
	{
		"....k..k..k....",
		"...kkkkkkkkk...",
		".kkwwwwwwwwwkk.",
		"kwwwwbbbbbwwwwk",
		"kwwwbbhkkbbwwwk",
		"kwwwbbkkkbbwwwk",
		"kwwwwbbbbbwwwwk",
		".kkwwwwwwwwwkk.",
		"...kkkkkkkkk..."
	};

	public PeekJoinButton(float left)
		: base(Main.Assets.Request<Texture2D>("Images/UI/ButtonBacking", AssetRequestMode.ImmediateLoad))
	{
		VAlign = 1f;
		Left.Set(left, 0f);
	}

	protected override void DrawSelf(SpriteBatch spriteBatch)
	{
		base.DrawSelf(spriteBatch);
		CalculatedStyle box = GetDimensions();
		int width = Eye[0].Length;
		int height = Eye.Length;
		Rectangle area = new Rectangle((int)(box.X + (box.Width - width) / 2f), (int)(box.Y + (box.Height - height) / 2f), width, height);
		float opacity = IsMouseHovering ? _visibilityActive : _visibilityInactive;
		IsaClient.Gba.PixelArt.Draw(spriteBatch, Eye, area, c => Palette(c) * opacity);
	}

	private static Color Palette(char c)
	{
		return c switch
		{
			'k' => new Color(24, 24, 40),
			'w' => new Color(238, 240, 250),
			'b' => new Color(72, 156, 224),
			'h' => Color.White,
			_ => Color.Transparent
		};
	}
}
