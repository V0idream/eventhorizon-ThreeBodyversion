using GameDatabase.Enums;
using GameDatabase.Model;
using UnityEngine;
using DatabaseComponent = GameDatabase.DataModel.Component;

namespace ShipEditor.Model
{
	public static class ComponentPlacement
	{
		public static Layout GetLayout(DatabaseComponent component, int rotation)
		{
			return ComponentLayoutRotation.Get(component.InstallationLayout, rotation & 3);
		}

		public static bool UsesSingleCellCursor(DatabaseComponent component, int rotation = 0)
		{
			if (component == null)
				return false;

			var layout = GetLayout(component, rotation);
			return component.IsDisassembler ||
				(component.InstallationVisualSize == 1 && layout.CellCount == 1);
		}

		public static Vector2Int GetAnchorOffset(DatabaseComponent component, int rotation = 0)
		{
			if (!UsesSingleCellCursor(component, rotation) || component.IsDisassembler)
				return Vector2Int.zero;

			var layout = GetLayout(component, rotation);
			for (var row = 0; row < layout.Size; ++row)
				for (var column = 0; column < layout.Size; ++column)
					if ((CellType)layout[column, row] != CellType.Empty)
						return new Vector2Int(column, row);

			return Vector2Int.zero;
		}
	}

	public static class CellIndex
	{
		public static ulong FromXY(int x, int y) => ((ulong)(uint)y << 32) + (uint)x;
		
		public static void GetXY(ulong index, out int x, out int y)
		{
			y = (int)(index >> 32);
			x = (int)(index & 0xFFFFFFFF);
		}
	}

	public static class ShipElementTypeExtensions
	{
		public static SatelliteLocation ToSatelliteLocation(this ShipElementType type)
		{
			switch (type)
			{
				case ShipElementType.SatelliteL:
					return SatelliteLocation.Left;
				case ShipElementType.SatelliteR:
					return SatelliteLocation.Right;
				default:
					throw new System.InvalidOperationException();
			}
		}

		public static ShipElementType ToShipElement(this SatelliteLocation type)
		{
			switch (type)
			{
				case SatelliteLocation.Left: 
					return ShipElementType.SatelliteL;
				case SatelliteLocation.Right: 
					return ShipElementType.SatelliteR;
				default:
					throw new System.InvalidOperationException();
			}
		}
	}
}
