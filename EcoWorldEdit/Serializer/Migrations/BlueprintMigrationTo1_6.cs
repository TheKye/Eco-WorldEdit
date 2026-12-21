using Eco.Mods.WorldEdit.Model;
using Eco.Mods.WorldEdit.Utils.Eco;
using Eco.Shared.Painting;
using Eco.Shared.Utils;
using Newtonsoft.Json.Linq;

namespace Eco.Mods.WorldEdit.Serializer.Migrations
{
	internal sealed class BlueprintMigrationTo1_6 : IBlueprintVersionMigration
	{
		public Version TargetVersion { get; } = new(1, 6);
		public int Order => 0;

		public void Migrate(JObject root, MigrationInfo info)
		{
			BlueprintMigrationJson.RequireSourceVersion(root, new Version(1, 5));
			foreach (JObject block in BlueprintMigrationJson.Blocks(root))
			{
				JToken? legacyColor = block["Color"];
				if (legacyColor is null) continue;
				if (legacyColor.Type != JTokenType.Null)
				{
					string hex = BlueprintMigrationJson.RequireString(legacyColor, "Block Color", block);
					if (!string.IsNullOrEmpty(hex))
					{
						if (!BlockPaint.TryParseColor(hex, out ByteColor color))
							throw BlueprintMigrationJson.Error(legacyColor, "Block Color must be a hexadecimal RGB or RGBA value.");
						if (color.A > 0)
						{
							block[nameof(WorldEditBlock.Paint)] = JArray.FromObject(PaintFaceExtensions.All.Select(
								face => new BlockPaintLayer(face, 0, BlockPaintLayer.Solid, 0, color.HexRGBA)));
						}
					}
				}
				block.Remove("Color");
			}
			BlueprintMigrationJson.SetVersion(root, this.TargetVersion);
		}
	}
}
