using Eco.Gameplay.Painting;
using Eco.Mods.WorldEdit.Model;
using Eco.Mods.WorldEdit.Utils.Exceptions;
using Eco.Shared.Painting;
using Eco.Shared.Utils;

namespace Eco.Mods.WorldEdit.Utils.Eco
{
	internal static class BlockPaint
	{
		private static readonly PaintFace[] SideFaces = [PaintFace.Front, PaintFace.Right, PaintFace.Back, PaintFace.Left];

		public static IReadOnlyList<BlockPaintLayer> Capture(BlockPaintLayers paint)
		{
			List<BlockPaintLayer> layers = new();
			foreach (PaintFace face in PaintFaceExtensions.All)
			{
				for (byte slot = 0; slot < PaintLayer.LayersPerFace; slot++)
				{
					PaintLayer layer = paint[face, slot];
					if (layer.IsEmpty) continue;

					string? pattern = layer.Pattern == PaintLayer.SolidPattern
						? BlockPaintLayer.Solid
						: PaintPatternManager.Patterns.FirstOrDefault(entry => entry.Id == layer.Pattern).Pattern?.Name;
					if (pattern is null) throw new WorldEditCommandException($"Cannot capture unregistered paint pattern ID {layer.Pattern}.");
					layers.Add(new BlockPaintLayer(face, slot, pattern, layer.Rotation, layer.Color.HexRGBA));
				}
			}
			return layers;
		}

		public static BlockPaintLayers? Restore(IReadOnlyList<BlockPaintLayer>? layers)
		{
			if (layers is not { Count: > 0 }) return null;

			BlockPaintLayers paint = new();
			foreach (BlockPaintLayer layer in layers)
			{
				if (layer is null || !Enum.IsDefined(layer.Face) || layer.Slot >= PaintLayer.LayersPerFace || layer.Rotation >= PaintLayer.Rotations)
					throw new WorldEditCommandException("The blueprint contains an invalid paint face, slot, or rotation.");
				if (!paint[layer.Face, layer.Slot].IsEmpty)
					throw new WorldEditCommandException($"The blueprint contains duplicate paint at face {layer.Face}, slot {layer.Slot}.");
				if (!TryParseColor(layer.Color, out ByteColor color) || color.A == 0)
					throw new WorldEditCommandException($"Invalid paint color '{layer.Color}' at face {layer.Face}, slot {layer.Slot}.");

				ushort pattern = PaintLayer.SolidPattern;
				if (layer.Pattern != BlockPaintLayer.Solid)
				{
					pattern = PaintPatternManager.Patterns.FirstOrDefault(entry => entry.Pattern.Name == layer.Pattern).Id;
					if (pattern == PaintLayer.SolidPattern)
						throw new WorldEditCommandException($"Paint pattern '{layer.Pattern}' is unavailable on this server.");
				}
				paint[layer.Face, layer.Slot] = new PaintLayer(pattern, layer.Rotation, color);
			}
			return paint;
		}

		public static IReadOnlyList<BlockPaintLayer>? Rotate(IReadOnlyList<BlockPaintLayer>? paint, int quarterTurns)
		{
			if (quarterTurns == 0 || paint is not { Count: > 0 }) return paint;

			// A positive world yaw maps +Z to +X. The floor and ceiling use mirrored UV axes.
			return paint.Select(layer => layer.Face switch
			{
				PaintFace.Top when layer.Pattern != BlockPaintLayer.Solid => RotateLayer(layer, quarterTurns),
				PaintFace.Bottom when layer.Pattern != BlockPaintLayer.Solid => RotateLayer(layer, -quarterTurns),
				PaintFace.Top or PaintFace.Bottom => layer,
				_ => layer with { Face = RotateSide(layer.Face, quarterTurns) }
			}).ToArray();
		}

		private static BlockPaintLayer RotateLayer(BlockPaintLayer layer, int quarterTurns) =>
			layer with { Rotation = (byte)((layer.Rotation + PaintLayer.Rotations + quarterTurns) % PaintLayer.Rotations) };

		private static PaintFace RotateSide(PaintFace face, int quarterTurns)
		{
			int index = Array.IndexOf(SideFaces, face);
			if (index < 0) throw new WorldEditCommandException($"Invalid paint face '{face}'.");
			return SideFaces[(index + quarterTurns) % SideFaces.Length];
		}

		public static bool TryParseColor(string? value, out ByteColor color)
		{
			color = default;
			if (string.IsNullOrEmpty(value)) return false;
			string hex = value[0] == '#' ? value[1..] : value;
			if (hex.Length is not (6 or 8) || !hex.All(Uri.IsHexDigit)) return false;
			color = ByteColor.FromHex(hex);
			return true;
		}
	}
}
