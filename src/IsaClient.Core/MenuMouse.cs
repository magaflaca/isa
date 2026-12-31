using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameInput;

namespace IsaClient.Core;

public static class MenuMouse
{
	private static bool _held;

	public static bool JustPressed { get; private set; }

	public static void BeginFrame()
	{
		JustPressed = Main.mouseLeft && !_held;
		if (_held)
		{
			Main.mouseLeftRelease = false;
		}
		_held = Main.mouseLeft || PlayerInput.MouseInfo.LeftButton == ButtonState.Pressed;
	}
}
