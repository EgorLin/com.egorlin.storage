using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace EgorLin.Storage.Serializer
{
	public class SerializerSaveJson : ISerializerSave, ISerializerSaveWarmup
	{
		private const int MaxPooledBuilderCapacity = 256 * 1024;

		[ThreadStatic]
		private static JsonSerializer _serializer;

		[ThreadStatic]
		private static Stack<StringBuilder> _builders;

		public string Serialize<T>(T value)
		{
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
			using (var stringReader = new StringReader(raw))
			using (var jsonReader = new JsonTextReader(stringReader))
			{
				return GetSerializer().Deserialize<T>(jsonReader);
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
