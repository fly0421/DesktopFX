using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;

namespace DesktopFX.Services;

public sealed class RegionNode
{
    public string Name { get; init; } = string.Empty;

    public List<RegionNode> Children { get; init; } = new();

    public override string ToString() => Name;
}

/// <summary>
/// 省 / 市 / 区县三级行政区划。
/// 数据来源:modood/Administrative-divisions-of-China(MIT),打包在 data/china-divisions.json。
/// </summary>
public static class ChinaRegions
{
    private static List<RegionNode>? _provinces;

    public static IReadOnlyList<RegionNode> Provinces => _provinces ??= Load();

    public static RegionNode? FindProvince(string name) =>
        Provinces.FirstOrDefault(p => p.Name == name);

    private static List<RegionNode> Load()
    {
        try
        {
            var resource = Application.GetResourceStream(
                new Uri("pack://application:,,,/data/china-divisions.json"));
            if (resource?.Stream == null) return new List<RegionNode>();

            using var document = JsonDocument.Parse(resource.Stream);
            return Parse(document.RootElement);
        }
        catch
        {
            return new List<RegionNode>();
        }
    }

    private static List<RegionNode> Parse(JsonElement array)
    {
        var list = new List<RegionNode>();
        if (array.ValueKind != JsonValueKind.Array) return list;

        foreach (JsonElement item in array.EnumerateArray())
        {
            var node = new RegionNode
            {
                Name = item.TryGetProperty("name", out JsonElement name)
                    ? name.GetString() ?? string.Empty
                    : string.Empty,
            };

            if (item.TryGetProperty("children", out JsonElement children) &&
                children.ValueKind == JsonValueKind.Array)
            {
                node.Children.AddRange(Parse(children));
            }

            if (node.Name.Length > 0)
            {
                list.Add(node);
            }
        }

        return list;
    }
}
