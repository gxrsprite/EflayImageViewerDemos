using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public static class JsonExtensions
{
    public static T? FindValue<T>(this JsonElement element, JsonTypeInfo<T> typeInfo, params string[] names)
    {
        JsonElement? found = element.FindElement(names);
        if (found is null)
            return default;

        return JsonSerializer.Deserialize(found.Value, typeInfo);
    }

    public static T? FindObject<T>(this JsonElement element, JsonTypeInfo<T> typeInfo, params string[] names)
    {
        JsonElement? found = element.FindElement(names);
        if (found is null)
            return default;

        return JsonSerializer.Deserialize(found.Value, typeInfo);
    }

    public static JsonElement? FindElement(this JsonElement element, params string[] names)
    {
        JsonElement? current = element;
        foreach (string name in names)
        {
            if (current is null)
                return null;

            current = current.Value.FindElement(name);
        }

        return current;
    }

    public static JsonElement? FindElement(this JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return null;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                return property.Value;
        }

        return null;
    }

    public static Dictionary<string, string> ToDictionary(this JsonElement element)
    {
        Dictionary<string, string> dictionary = [];
        if (element.ValueKind != JsonValueKind.Object)
            return dictionary;

        foreach (JsonProperty property in element.EnumerateObject())
        {
            dictionary[property.Name] = property.Value.ToString();
        }

        return dictionary;
    }
}
