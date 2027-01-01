using System.Numerics;
using Eco.Mods.WorldEdit.Model.BlockData;
using Eco.World.Blocks;
using Newtonsoft.Json;

namespace Eco.Mods.WorldEdit.Model
{
	internal sealed record WorldEditBlock
	{
		public Type BlockType { get; init; }
		[JsonProperty("Position")] public Vector3 LocalPosition { get; init; }
		public IBlockData? BlockData { get; init; }
		[JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
		public IReadOnlyList<BlockPaintLayer>? Paint { get; init; }

		[JsonConstructor]
		public WorldEditBlock(Type blockType, Vector3 localPosition, IBlockData? blockData, IReadOnlyList<BlockPaintLayer>? paint)
		{
			this.BlockType = blockType ?? throw new ArgumentNullException(nameof(blockType));
			this.LocalPosition = localPosition;
			this.BlockData = blockData;
			this.Paint = paint;
		}

		/// <summary>Classifies the serialized payload, independently of the external game block type.</summary>
		public bool IsBlockInternally() => this.BlockData is null;
		public bool IsPlantInternally() => this.BlockData is PlantBlockData;
		public bool IsWorldObjectInternally() => this.BlockData is WorldObjectBlockData;
		public bool IsSupportedInternally() => this.IsBlockInternally() || this.IsPlantInternally() || this.IsWorldObjectInternally();

		public bool IsEmptyBlock()
		{
			if (this.BlockType.Equals(typeof(EmptyBlock))) { return true; }
			else if (this.IsWorldObjectInternally() && this.BlockData is WorldObjectBlockData objectData && objectData.WorldObjectType.Equals(typeof(EmptyBlock))) { return true; }
			return false;
		}
	}
}
