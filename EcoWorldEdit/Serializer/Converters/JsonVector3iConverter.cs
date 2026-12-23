using Eco.Shared.Math;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eco.Mods.WorldEdit.Serializer.Converters
{
	internal class JsonVector3iConverter : JsonConverter
	{
		public override bool CanConvert(Type objectType) => objectType == typeof(Vector3i) || objectType == typeof(Vector3i?);

		public override object? ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
		{
			if (reader.TokenType == JsonToken.Null && objectType == typeof(Vector3i?)) return null;
			JArray array = JArray.Load(reader);
			return new Vector3i(
				(int)array[0],
				(int)array[1],
				(int)array[2]
			);
		}

		public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer)
		{
			if (value is not Vector3i vector)
			{
				writer.WriteNull();
				return;
			}
			JArray array = new() { vector.x, vector.y, vector.z };
			array.WriteTo(writer);
		}
	}
}
