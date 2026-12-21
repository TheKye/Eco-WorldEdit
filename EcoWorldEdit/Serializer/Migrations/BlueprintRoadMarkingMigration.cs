using Eco.Mods.TechTree;
using Eco.Mods.WorldEdit.Core.Managers;
using Eco.Mods.WorldEdit.Model;
using Eco.Shared.Painting;
using Newtonsoft.Json.Linq;

namespace Eco.Mods.WorldEdit.Serializer.Migrations
{
	/// <summary>Applies Eco's legacy asphalt replacements to imported blocks.</summary>
	internal sealed class BlueprintRoadMarkingMigration : IBlueprintVersionMigration
	{
		public Version TargetVersion { get; } = new(1, 6);
		public int Order => 1;

		public void Migrate(JObject root, MigrationInfo info)
		{
			JArray blocks = BlueprintMigrationJson.RequireArray(root[nameof(EcoBlueprint.Blocks)], "Blueprint Blocks", root);
			Dictionary<string, RemovedRoadMarkingBlock?> replacements = new(StringComparer.Ordinal);
			foreach (JObject block in blocks.OfType<JObject>())
			{
				if (block[nameof(WorldEditBlock.BlockType)] is not { Type: JTokenType.String } typeToken) continue;

				string typeName = typeToken.Value<string>()!.Split(',', 2)[0].Trim();
				if (!typeName.StartsWith("Eco.Mods.TechTree.AsphaltConcrete", StringComparison.Ordinal)) continue;
				if (!replacements.TryGetValue(typeName, out RemovedRoadMarkingBlock? road))
				{
					Type? type = typeof(RemovedRoadMarkingBlock).Assembly.GetType(typeName);
					road = type is not null && !type.IsAbstract && type.IsSubclassOf(typeof(RemovedRoadMarkingBlock))
						? (RemovedRoadMarkingBlock?)Activator.CreateInstance(type)
						: null;
					replacements.Add(typeName, road);
				}
				if (road is null) continue;

				block[nameof(WorldEditBlock.BlockType)] = TypeManager.Obj.GetString(road.Replacement);
				if (road.TopPattern is null) continue;

				string pattern = road.TopPattern.Length == 0 ? BlockPaintLayer.Solid : road.TopPattern;
				JArray paint = block[nameof(WorldEditBlock.Paint)] as JArray ?? new JArray();
				BlockPaintLayer[] top = paint.Select(layer => layer.ToObject<BlockPaintLayer>()!)
					.Where(layer => layer.Face == PaintFace.Top).OrderBy(layer => layer.Slot).ToArray();
				const string white = "#FFFFFFFF";
				if (top.Length >= PaintLayer.LayersPerFace ||
					top.LastOrDefault() is { } last && last.Pattern == pattern && last.Rotation == road.TopRotation && last.Color == white)
					continue;
				byte slot = Enumerable.Range(0, PaintLayer.LayersPerFace).Select(index => (byte)index).First(index => top.All(layer => layer.Slot != index));
				paint.Add(JObject.FromObject(new BlockPaintLayer(PaintFace.Top, slot, pattern, road.TopRotation, white)));
				if (paint.Parent is null) block[nameof(WorldEditBlock.Paint)] = paint;
			}
		}
	}
}
