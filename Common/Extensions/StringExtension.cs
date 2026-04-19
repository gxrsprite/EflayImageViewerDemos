using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;


public static class StringExtension
{
    public static bool IsNullOrEmpty(this string str)
    {
        return string.IsNullOrEmpty(str);
    }

    public static string Join(this string[] strs, string split)
    {
        return string.Join(split, strs);
    }

    public static string Join(this IEnumerable<string> strs, string split)
    {
        return string.Join(split, strs);
    }

    public static bool EqualIgnoreCase(this string str, string str2)
    {
        return str.Equals(str2, StringComparison.OrdinalIgnoreCase);
    }
}

