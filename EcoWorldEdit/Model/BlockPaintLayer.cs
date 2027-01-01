using Eco.Shared.Painting;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace Eco.Mods.WorldEdit.Model
{
	/// <summary>One occupied paint slot. Pattern names are portable between worlds.</summary>
	internal sealed record BlockPaintLayer(
		[property: JsonProperty(Required = Required.Always), JsonConverter(typeof(StringEnumConverter))] PaintFace Face,
		[property: JsonProperty(Required = Required.Always)] byte Slot,
		[property: JsonProperty(Required = Required.Always)] string Pattern,
		[property: JsonProperty(Required = Required.Always)] byte Rotation,
		[property: JsonProperty(Required = Required.Always)] string Color)
	{
		public const string Solid = "Solid";
	}
}
