using System;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace InPro.Models;

/// <summary>
/// Ensures System.Text.Json correctly deserializes JSON arrays into ObservableCollection&lt;T&gt;.
/// Without this converter, items within collections may be silently lost on deserialization.
/// </summary>
public class ObservableCollectionConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert)
    {
        if (!typeToConvert.IsGenericType) return false;
        return typeToConvert.GetGenericTypeDefinition() == typeof(ObservableCollection<>);
    }

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        var itemType = typeToConvert.GetGenericArguments()[0];
        var converterType = typeof(ObservableCollectionConverter<>).MakeGenericType(itemType);
        return (JsonConverter)Activator.CreateInstance(converterType)!;
    }
}

public class ObservableCollectionConverter<T> : JsonConverter<ObservableCollection<T>>
{
    public override ObservableCollection<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
            throw new JsonException($"Expected StartArray, got {reader.TokenType}");

        var collection = new ObservableCollection<T>();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndArray)
                return collection;

            var item = JsonSerializer.Deserialize<T>(ref reader, options);
            if (item != null)
                collection.Add(item);
        }
        throw new JsonException("Unterminated JSON array");
    }

    public override void Write(Utf8JsonWriter writer, ObservableCollection<T> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var item in value)
            JsonSerializer.Serialize(writer, item, options);
        writer.WriteEndArray();
    }
}
