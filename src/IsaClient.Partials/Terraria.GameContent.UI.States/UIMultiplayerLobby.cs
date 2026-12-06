using Microsoft.Xna.Framework;
using Terraria.UI;

namespace Terraria.GameContent.UI.States;

public partial class UIMultiplayerLobby
{
	public partial class UIServerHeader
	{
		public override void LeftMouseDown(UIMouseEvent evt)
		{
			base.LeftMouseDown(evt);
			IsaClient.Menu.LobbySections.Press((int)_data.TypeId, _data.Collapsed);
		}

		public override void Update(GameTime gameTime)
		{
			base.Update(gameTime);
			IsaClient.Menu.LobbySections.Track((int)_data.TypeId, GetDimensions());
		}
	}
}
