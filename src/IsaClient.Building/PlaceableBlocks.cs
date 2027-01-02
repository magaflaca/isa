using Terraria;
using Terraria.ID;

namespace IsaClient.Building;

internal static class PlaceableBlocks
{
	public static bool Arrives(bool wall, int type)
	{
		if (wall)
		{
			return Placement.ConvertUnsafeWall((ushort)type) == type && TileItemLookup.WallToItemDictionarySearch.ContainsKey(type);
		}
		if (type == TileID.MagicalIceBlock)
		{
			return false;
		}
		return ObjectPaste.FindPlaceItem(type) > 0 || PasteEngine.IsGrownOnBaseTile(type) || PasteEngine.ShouldPlaceThisTile(new Tile { type = (ushort)type });
	}
}
