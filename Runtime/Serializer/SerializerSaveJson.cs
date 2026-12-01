using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using EgorLin.Storage.Save;
using EgorLin.Storage.StateMigrations;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace EgorLin.Storage.Serializer
{
	public class SerializerSaveJson : ISerializerSave, ISerializerSaveWarmup, ISerializerSaveDocument
	{
		private const int MaxPooledBuilderCapacity = 256 * 1024;

		[ThreadStatic]
		private static JsonSerializer _serializer;

		[ThreadStatic]
		private static Stack<StringBuilder> _builders;

		public string Serialize<T>(T value)
		{
			if (value is SaveDocument document)
			{
				return SerializeDocument(document);
			}

			var builder = RentBuilder();

			try
			{
				using (var stringWriter = new StringWriter(builder, CultureInfo.InvariantCulture))
				using (var jsonWriter = new JsonTextWriter(stringWriter)
				       {
					       Formatting = Formatting.None,
					       CloseOutput = false,
				       })
				{
					GetSerializer().Serialize(jsonWriter, value);
					jsonWriter.Flush();
				}

				return builder.ToString();
			}
			finally
			{
				ReturnBuilder(builder);
			}
		}

		public T Deserialize<T>(string raw)
		{
			if (typeof(T) == typeof(SaveDocument))
			{
				return (T)(object)DeserializeDocument(raw);
			}

			using (var stringReader = new StringReader(raw))
			using (var jsonReader = new JsonTextReader(stringReader))
			{
				return GetSerializer().Deserialize<T>(jsonReader);
			}
		}

		public string SerializeDocument(SaveDocument document)
		{			var builder = RentBuilder();

			try
			{
				using (var stringWriter = new StringWriter(builder, CultureInfo.InvariantCulture))
				using (var jsonWriter = new JsonTextWriter(stringWriter)
				       {
					       Formatting = Formatting.None,
					       CloseOutput = false,
				       })
				{
					WriteDocument(jsonWriter, document);
					jsonWriter.Flush();
				}

				return builder.ToString();
			}
			finally
			{
				ReturnBuilder(builder);
			}
		}

		private static void WriteDocument(JsonWriter writer, SaveDocument document)
		{
			writer.WriteStartObject();

			writer.WritePropertyName("SaveId");
			writer.WriteValue(document.SaveId);

			writer.WritePropertyName("FormatVersion");
			writer.WriteValue(document.FormatVersion);

			writer.WritePropertyName("BinaryTimestampUtc");
			writer.WriteValue(document.BinaryTimestampUtc);

			writer.WritePropertyName("MapStates");
			writer.WriteStartObject();

			if (document.MapStates != null)
			{
				foreach (var pair in document.MapStates)
				{
					writer.WritePropertyName(pair.Key);
					writer.WriteRawValue(pair.Value);
				}
			}

			writer.WriteEndObject();

			writer.WritePropertyName("MapMigration");
			writer.WriteStartObject();

			if (document.MapMigration != null)
			{
				foreach (var pair in document.MapMigration)
				{
					writer.WritePropertyName(pair.Key);
					writer.WriteStartObject();
					writer.WritePropertyName("Version");
					writer.WriteValue(pair.Value?.Version ?? 0);
					writer.WriteEndObject();
				}
			}

			writer.WriteEndObject();

			writer.WriteEndObject();
		}

		public SaveDocument DeserializeDocument(string raw)
		{
			if (string.IsNullOrEmpty(raw))
			{
				return new SaveDocument();
			}

			using (var stringReader = new StringReader(raw))
			using (var jsonReader = new JsonTextReader(stringReader))
			{
				var root = JObject.Load(jsonReader);
				var document = new SaveDocument();

				var saveId = root.Value<string>("SaveId");

				if (!string.IsNullOrEmpty(saveId))
				{
					document.SaveId = saveId;
				}

				document.FormatVersion = root.Value<int?>("FormatVersion") ?? SaveDocument.CurrentFormatVersion;
				document.BinaryTimestampUtc = root.Value<long?>("BinaryTimestampUtc") ?? 0;

				if (root["MapStates"] is JObject states)
				{
					foreach (var property in states.Properties())
					{
						document.MapStates[property.Name] = property.Value.Type == JTokenType.String
							? property.Value.Value<string>()
							: property.Value.ToString(Formatting.None);
					}
				}

				if (root["MapMigration"] is JObject migrations)
				{
					foreach (var property in migrations.Properties())
					{
						document.MapMigration[property.Name] = new StateMigration
						{
							Version = property.Value.Value<int?>("Version") ?? 0,
						};
					}
				}

				return document;
			}
		}

		public void Warmup(Type stateType)
		{
			if (stateType == null)
			{
				return;
			}

			try
			{
				WarmupContracts(GetSerializer(), stateType, new HashSet<Type>());
			}
			catch (Exception)
			{
				// Warmup is a best-effort optimization; it must never break loading.
			}
		}

		private static void WarmupContracts(JsonSerializer serializer, Type type, HashSet<Type> visited)
		{
			if (type == null || !visited.Add(type))
			{
				return;
			}

			var contract = serializer.ContractResolver.ResolveContract(type);

			switch (contract)
			{
				case JsonObjectContract objectContract:
					if (objectContract.Properties == null)
					{
						return;
					}

					foreach (var property in objectContract.Properties)
					{
						if (!property.Ignored)
						{
							WarmupContracts(serializer, property.PropertyType, visited);
						}
					}

					break;
				case JsonArrayContract arrayContract:
					WarmupContracts(serializer, arrayContract.CollectionItemType, visited);
					break;
				case JsonDictionaryContract dictionaryContract:
					WarmupContracts(serializer, dictionaryContract.DictionaryKeyType, visited);
					WarmupContracts(serializer, dictionaryContract.DictionaryValueType, visited);
					break;
			}
		}

		private static JsonSerializer GetSerializer()
		{
			return _serializer ??= CreateSerializer();
		}

		private static JsonSerializer CreateSerializer()
		{
			return JsonSerializer.CreateDefault();
		}

		private static StringBuilder RentBuilder()
		{
			var builders = _builders;

			if (builders != null && builders.Count > 0)
			{
				return builders.Pop();
			}

			return new StringBuilder(1024);
		}

		private static void ReturnBuilder(StringBuilder builder)
		{
			if (builder.Capacity > MaxPooledBuilderCapacity)
			{
				return;
			}

			builder.Clear();

			(_builders ??= new Stack<StringBuilder>()).Push(builder);
		}
	}
}
