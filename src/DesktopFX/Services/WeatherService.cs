using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DesktopFX.Services;

public sealed record WeatherNow(
    string City,
    string Text,
    string Temp,
    string FeelsLike,
    string WindDir,
    string WindScale,
    string Humidity);

public sealed record WeatherDay(
    string Date,
    string TextDay,
    string TempMax,
    string TempMin);

public sealed record WeatherReport(
    WeatherNow Now,
    IReadOnlyList<WeatherDay> Days);

public sealed class WeatherException : Exception
{
    public WeatherException(string message) : base(message)
    {
    }
}

/// <summary>和风天气(免费开发者接口)实时天气 + 三天预报。</summary>
public static class WeatherService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip
                | System.Net.DecompressionMethods.Deflate
                | System.Net.DecompressionMethods.Brotli,
        };

        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DesktopFX/1.1");
        return client;
    }

    public static async Task<WeatherReport> FetchAsync(
        string apiKey, string province, string city, string district, CancellationToken ct)
    {
        apiKey = apiKey.Trim();
        province = province.Trim();
        city = city.Trim();
        district = district.Trim();

        if (apiKey.Length == 0) throw new WeatherException("请先填写和风天气 API Key。");
        if (province.Length == 0 || city.Length == 0) throw new WeatherException("请先选择省份和城市。");
        if (district.Length == 0) throw new WeatherException("请先选择区县。");

        // 直辖市的市级名称是「市辖区」,用省份名作为上级过滤
        bool directAdmin = city == "市辖区" || city.Contains("直辖县级");
        string adm = directAdmin ? province : city;

        (string Id, string Name)? hit = await LookupAsync(apiKey, district, adm, ct);
        if (hit == null && adm.Length > 0)
        {
            hit = await LookupAsync(apiKey, district, string.Empty, ct);
        }

        if (hit == null)
        {
            hit = await LookupAsync(apiKey, directAdmin ? province : city, string.Empty, ct);
        }

        if (hit == null)
        {
            throw new WeatherException("没有找到这个地区,请重新选择省市区。");
        }

        string locationId = hit.Value.Id;
        string locationName = hit.Value.Name;

        WeatherNow now;
        using (JsonDocument doc = await GetJsonAsync(
            $"https://devapi.qweather.com/v7/weather/now" +
            $"?location={Uri.EscapeDataString(locationId)}&lang=zh&key={Uri.EscapeDataString(apiKey)}", ct))
        {
            string code = GetCode(doc);
            if (code != "200") throw new WeatherException(DescribeCode(code, "实时天气"));

            JsonElement n = doc.RootElement.GetProperty("now");
            now = new WeatherNow(
                locationName,
                n.GetProperty("text").GetString() ?? string.Empty,
                n.GetProperty("temp").GetString() ?? string.Empty,
                n.GetProperty("feelsLike").GetString() ?? string.Empty,
                n.GetProperty("windDir").GetString() ?? string.Empty,
                n.GetProperty("windScale").GetString() ?? string.Empty,
                n.GetProperty("humidity").GetString() ?? string.Empty);
        }

        var days = new List<WeatherDay>();
        using (JsonDocument doc = await GetJsonAsync(
            $"https://devapi.qweather.com/v7/weather/3d" +
            $"?location={Uri.EscapeDataString(locationId)}&lang=zh&key={Uri.EscapeDataString(apiKey)}", ct))
        {
            if (GetCode(doc) == "200" && doc.RootElement.TryGetProperty("daily", out JsonElement daily))
            {
                foreach (JsonElement d in daily.EnumerateArray())
                {
                    days.Add(new WeatherDay(
                        d.GetProperty("fxDate").GetString() ?? string.Empty,
                        d.GetProperty("textDay").GetString() ?? string.Empty,
                        d.GetProperty("tempMax").GetString() ?? string.Empty,
                        d.GetProperty("tempMin").GetString() ?? string.Empty));
                }
            }
        }

        return new WeatherReport(now, days);
    }

    private static async Task<JsonDocument> GetJsonAsync(string url, CancellationToken ct)
    {
        try
        {
            using HttpResponseMessage response =
                await Http.GetAsync(url, HttpCompletionOption.ResponseContentRead, ct);
            string body = await response.Content.ReadAsStringAsync(ct);

            try
            {
                return JsonDocument.Parse(body);
            }
            catch (JsonException)
            {
                throw new WeatherException(
                    $"天气服务返回了无法解析的数据(HTTP {(int)response.StatusCode})。");
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new WeatherException("请求超时,请检查网络或代理。");
        }
        catch (HttpRequestException)
        {
            throw new WeatherException("网络请求失败,请检查网络或代理。");
        }
    }

    private static async Task<(string Id, string Name)?> LookupAsync(
        string apiKey, string location, string adm, CancellationToken ct)
    {
        string admPart = adm.Length > 0 ? $"&adm={Uri.EscapeDataString(adm)}" : string.Empty;
        string url = "https://geoapi.qweather.com/v2/city/lookup" +
            $"?location={Uri.EscapeDataString(location)}{admPart}&number=1&lang=zh&key={Uri.EscapeDataString(apiKey)}";

        using JsonDocument doc = await GetJsonAsync(url, ct);
        string code = GetCode(doc);

        if (code != "200")
        {
            if (code is "401" or "402" or "403" or "429")
            {
                throw new WeatherException(DescribeCode(code, "地区查询"));
            }

            return null;
        }

        if (!doc.RootElement.TryGetProperty("location", out JsonElement locations) ||
            locations.GetArrayLength() == 0)
        {
            return null;
        }

        JsonElement first = locations[0];
        string id = first.GetProperty("id").GetString() ?? string.Empty;
        string name = first.GetProperty("name").GetString() ?? location;
        return id.Length > 0 ? (id, name) : null;
    }

    private static string GetCode(JsonDocument doc)
    {
        return doc.RootElement.TryGetProperty("code", out JsonElement code)
            ? code.GetString() ?? string.Empty
            : string.Empty;
    }

    private static string DescribeCode(string code, string stage)
    {
        return code switch
        {
            "204" or "400" => $"{stage}参数有误(代码 {code})。",
            "401" => "API Key 无效或类型不匹配(401)。",
            "402" => "访问次数超限或余额不足(402)。",
            "403" => "无访问权限(403),请检查 Key 的订阅与白名单设置。",
            "404" => $"{stage}:地区或数据不存在(404)。",
            "429" => "请求过于频繁(429),请稍后再试。",
            _ => $"天气服务返回错误(代码 {code})。",
        };
    }
}
