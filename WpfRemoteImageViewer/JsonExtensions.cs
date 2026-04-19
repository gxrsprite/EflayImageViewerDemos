using Newtonsoft.Json.Linq;


public static class JsonExtensions
{
    public static T FindValue<T>(this JToken jt, params string[] names)
    {
        var jToken = jt.FindJToken(names);
        if (jToken == null)
        {
            return default;
        }
        return jToken.Value<T>();
    }

    public static T FindObject<T>(this JToken jt, params string[] names)
    {
        var jToken = jt.FindJToken(names);
        if (jToken == null)
        {
            return default;
        }
        return jToken.ToObject<T>();
    }
    public static JToken FindJToken(this JToken jt, params string[] names)
    {
        JToken jToken = jt;
        foreach (var name in names)
        {
            jToken = jToken.FindJToken(name);
            if (jToken == null)
            {
                return default;
            }
        }
        return jToken;
    }

    public static JToken FindJToken(this JToken jt, string name)
    {
        foreach (var jProperty in jt.Children<JProperty>())
        {
            if (jProperty.Name.EqualIgnoreCase(name))
            {
                return jProperty.First;
            }
        }
        return default;
    }

    /// <summary>
    /// 将对象转换成字典
    /// </summary>
    /// <param name="value"></param>
    public static Dictionary<string, string> ToDictionary(this JObject value)
    {
        var dictionary = new Dictionary<string, string>();
        if (value != null)
        {
            using var enumerator = value.GetEnumerator();
            while (enumerator.MoveNext())
            {
                var obj = enumerator.Current.Value ?? string.Empty;
                dictionary.Add(enumerator.Current.Key, obj + string.Empty);
            }
        }

        return dictionary;
    }
}