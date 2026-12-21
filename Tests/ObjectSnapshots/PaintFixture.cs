namespace Eco.Shared.Utils
{
	public readonly record struct ByteColor(string HexRGBA)
	{
		public byte A => this.HexRGBA is null ? (byte)0 : Convert.ToByte(this.HexRGBA[^2..], 16);

		public static ByteColor FromHex(string value)
		{
			string hex = value.TrimStart('#').ToUpperInvariant();
			return new ByteColor("#" + (hex.Length == 6 ? hex + "FF" : hex));
		}
	}
}

namespace Eco.Shared.Painting
{
	using Eco.Shared.Utils;

	public enum PaintFace : byte { Front, Back, Right, Left, Top, Bottom }

	public static class PaintFaceExtensions
	{
		public static readonly PaintFace[] All = Enum.GetValues<PaintFace>();
	}

	public readonly record struct PaintLayer(ushort Pattern, byte Rotation, ByteColor Color)
	{
		public const int LayersPerFace = 3;
		public const int Rotations = 4;
		public const ushort SolidPattern = 0;
		public bool IsEmpty => this.Color.A == 0;
	}

	public sealed class BlockPaintLayers
	{
		private readonly PaintLayer[,] _layers = new PaintLayer[PaintFaceExtensions.All.Length, PaintLayer.LayersPerFace];
		public PaintLayer this[PaintFace face, int slot]
		{
			get => this._layers[(int)face, slot];
			set => this._layers[(int)face, slot] = value;
		}

		public bool IsEmpty => this._layers.Cast<PaintLayer>().All(layer => layer.IsEmpty);
		public static BlockPaintLayers AllFaces(PaintLayer layer)
		{
			BlockPaintLayers paint = new();
			foreach (PaintFace face in PaintFaceExtensions.All) paint[face, 0] = layer;
			return paint;
		}
	}
}

namespace Eco.Gameplay.Painting
{
	public sealed record PaintPattern(string Name);

	public static class PaintPatternManager
	{
		public static IReadOnlyList<(ushort Id, PaintPattern Pattern)> Patterns { get; set; }
			= [(7, new PaintPattern("CenterLine")), (11, new PaintPattern("DashedLine"))];
	}
}

namespace Eco.World.Color
{
	using Eco.Shared.Math;
	using Eco.Shared.Painting;

	public interface IColoredBlock;

	public sealed class BlockColorManager
	{
		public static readonly BlockColorManager Obj = new();
		public readonly Dictionary<Vector3i, BlockPaintLayers> Paints = new();
		public BlockPaintLayers GetPaint(Vector3i position) => this.Paints.GetValueOrDefault(World.GetWrappedWorldPosition(position)) ?? new();
		public bool IsPainted(Vector3i position) => this.Paints.ContainsKey(World.GetWrappedWorldPosition(position));
		public bool ClearPaint(Vector3i position) => this.Paints.Remove(World.GetWrappedWorldPosition(position));

		public void SetPaint(Vector3i position, BlockPaintLayers paint)
		{
			if (paint.IsEmpty) this.ClearPaint(position);
			else this.Paints[World.GetWrappedWorldPosition(position)] = paint;
		}

		public void SetPaints(IEnumerable<(Vector3i Position, BlockPaintLayers Paint)> paints)
		{
			foreach (var (position, paint) in paints) this.SetPaint(position, paint);
		}
	}
}

namespace Eco.Mods.TechTree
{
	using Eco.World.Blocks;

	public class AsphaltConcreteCubeBlock : Block;
	public class AsphaltConcreteRampA90Block : Block;

	public abstract class RemovedRoadMarkingBlock(Type replacement, string? topPattern, byte topRotation) : Block
	{
		public Type Replacement { get; } = replacement;
		public string? TopPattern { get; } = topPattern;
		public byte TopRotation { get; } = topRotation;
	}

	public class AsphaltConcreteWhiteCubeBlock() : RemovedRoadMarkingBlock(typeof(AsphaltConcreteCubeBlock), "", 0);
	public class AsphaltConcreteWhiteEdgeBlock() : RemovedRoadMarkingBlock(typeof(AsphaltConcreteCubeBlock), null, 0);
	public class AsphaltConcreteWhiteRampDashLineA90Block() : RemovedRoadMarkingBlock(typeof(AsphaltConcreteRampA90Block), "DashedLine", 2);
}

namespace Eco.Mods.WorldEdit.Core.Managers
{
	internal sealed class TypeManager
	{
		public static readonly TypeManager Obj = new();
		public string GetString(Type type) => type.AssemblyQualifiedName!;
	}
}

namespace Eco.Mods.WorldEdit.Model
{
	internal class EcoBlueprint
	{
		public List<WorldEditBlock> Blocks { get; } = [];
		public List<WorldEditBlock> Plants { get; } = [];
		public List<WorldEditBlock> Objects { get; } = [];
	}

	internal class EcoBlueprintInfo
	{
		public Version? Version { get; }
		public AuthorInformation? Author { get; }
	}

	internal sealed record AuthorInformation(string Name, string SlgID, string SteamID);
}
