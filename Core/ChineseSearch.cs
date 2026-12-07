using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Vermilune.Core;

/// <summary>
/// 中文 Mod 名到英文搜索词的映射。
/// 搜索接口本身只按英文标题匹配，这里做一层常用中文别名转换。
/// </summary>
public static class ChineseSearch
{
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["输入法冲突修复"] = "IMBlocker",
        ["输入法冲突"] = "IMBlocker",
        ["输入法"] = "IMBlocker",
        ["物品管理器"] = "JEI",
        ["配方查看器"] = "REI",
        ["苹果皮"] = "AppleSkin",
        ["旅行地图"] = "JourneyMap",
        ["小地图"] = "Xaero's Minimap",
        ["世界地图"] = "Xaero's World Map",
        ["鼠标手势"] = "Mouse Tweaks",
        ["机械动力"] = "Create",
        ["通用机械"] = "Mekanism",
        ["沉浸工程"] = "Immersive Engineering",
        ["热力膨胀"] = "Thermal Expansion",
        ["植物魔法"] = "Botania",
        ["匠魂"] = "Tinkers' Construct",
        ["更多箱子"] = "Iron Chests",
        ["背包"] = "Traveler's Backpack",
        ["饰品栏"] = "Curios",
        ["帕秋莉手册"] = "Patchouli",
        ["玉"] = "Jade",
        ["连接纹理"] = "Continuity",
        ["高清修复"] = "OptiFine",
        ["钠"] = "Sodium",
        ["锂"] = "Lithium",
        ["磷"] = "Phosphor",
        ["铟"] = "Indium",
        ["钠附加"] = "Sodium Extra",
        ["自动钓鱼"] = "AutoFish",
        ["中文字体修复"] = "Smooth Font",
        ["光影前置"] = "Iris Shaders",
        ["光影"] = "Iris Shaders",
        ["优化"] = "Sodium",
        ["家具"] = "MrCrayfish's Furniture Mod",
        ["农业"] = "Farming",
        ["暮色森林"] = "Twilight Forest",
        ["虚无世界"] = "Advent of Ascension",
        ["星系"] = "Galacticraft",
        ["工业时代"] = "Industrial Craft",
        ["建筑"] = "BuildCraft",
        ["铁路"] = "Railcraft",
        ["林业"] = "Forestry",
        ["神秘时代"] = "Thaumcraft",
        ["血魔法"] = "Blood Magic",
        ["交错次元"] = "The Betweenlands",
        ["深渊国度"] = "AbyssalCraft",
        ["游戏内信息"] = "WTHIT",
        ["信息显示"] = "Jade",
        ["耐久显示"] = "Durability Viewer",
        ["伤害显示"] = "ToroHealth",
        ["血量显示"] = "Health Overlay",
        ["战利品"] = "Lootr",
        ["任务"] = "FTB Quests",
        ["商店"] = "Shop",
        ["经济"] = "Economy",
    };

    // ---------- 内置的 PCL WikiEntries（Assets\WikiEntries.txt，已嵌入 exe，无需联网） ----------

    private static Dictionary<string, string>? _wikiEntries;
    private static readonly object WikiGate = new();

    private static Dictionary<string, string>? LoadWikiEntries()
    {
        if (_wikiEntries is not null) return _wikiEntries;
        lock (WikiGate)
        {
            if (_wikiEntries is not null) return _wikiEntries;
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                var name = assembly.GetManifestResourceNames()
                    .FirstOrDefault(n => n.EndsWith("WikiEntries.txt", StringComparison.OrdinalIgnoreCase));
                if (name is null) return null;
                using var stream = assembly.GetManifestResourceStream(name);
                if (stream is null) return null;
                using var reader = new StreamReader(stream, Encoding.UTF8);
                _wikiEntries = ParseWikiEntries(reader.ReadToEnd());
                Log.Info($"内置中文名库已加载：{_wikiEntries.Count} 条");
            }
            catch (Exception ex) { Log.Warn("加载内置中文名库失败：" + ex.Message); }
            return _wikiEntries;
        }
    }

    private static Dictionary<string, string> ParseWikiEntries(string text)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (line.Length == 0 || !line.Contains('|')) continue;

            foreach (var entry in line.Split('¨'))
            {
                var parts = entry.Split('|');
                if (parts.Length < 2) continue;

                var chinese = parts[^1].Trim();
                if (chinese.Length == 0) continue;

                var english = DeriveEnglishName(parts[0], chinese);
                if (string.IsNullOrWhiteSpace(english)) continue;

                chinese = chinese.TrimEnd('*').Trim();
                var baseName = chinese;
                var paren = chinese.IndexOf(" (", StringComparison.Ordinal);
                if (paren < 0) paren = chinese.IndexOf("（", StringComparison.Ordinal);
                if (paren > 0) baseName = chinese[..paren].Trim();

                if (baseName.Length > 0 &&
                    (!map.TryGetValue(baseName, out var existing) || english.Length < existing.Length))
                    map[baseName] = english;
                map[chinese] = english;
            }
        }
        return map;
    }

    private static string DeriveEnglishName(string slugs, string chinese)
    {
        var match = Regex.Match(chinese, @"\((?:[^()]*)\)\s*$");
        if (match.Success)
        {
            var inner = match.Value.Trim('(', ')', ' ').Trim();
            if (inner.Length > 1 && inner.All(c => c < 128) && Regex.IsMatch(inner, "[A-Za-z]"))
                return inner;
        }

        var slug = slugs;
        if (slug.Contains('@'))
        {
            var split = slug.Split('@');
            var mr = split.Length > 1 ? split[^1].Trim() : "";
            slug = mr.Length > 0 ? mr : split[0].Trim();
        }
        if (slug.Length == 0) return "";

        var words = slug.Replace('-', ' ').Replace('_', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", words.Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
    }

    private static string CleanSuffix(string text)
    {
        var cleaned = text
            .Replace("模组", "", StringComparison.OrdinalIgnoreCase)
            .Replace("整合包", "", StringComparison.OrdinalIgnoreCase)
            .Replace("mod", "", StringComparison.OrdinalIgnoreCase)
            .Trim();
        return cleaned.Length > 0 ? cleaned : text;
    }

    private static string? LookupWiki(string query)
    {
        var entries = _wikiEntries;
        if (entries is null) return null;

        var text = (query ?? "").Trim();
        if (text.Length == 0) return null;
        if (entries.TryGetValue(text, out var exact)) return exact;
        if (entries.TryGetValue(CleanSuffix(text), out var cleaned)) return cleaned;

        var candidates = entries
            .Where(kv => kv.Key.Length >= 2 && (kv.Key.StartsWith(CleanSuffix(text)) || CleanSuffix(text).StartsWith(kv.Key)))
            .OrderBy(kv => Math.Abs(kv.Key.Length - CleanSuffix(text).Length))
            .ThenBy(kv => kv.Key.Length)
            .Take(1)
            .ToList();
        return candidates.Count > 0 ? candidates[0].Value : null;
    }
    public static string Expand(string query)
    {
        var text = (query ?? "").Trim();
        if (text.Length == 0) return text;

        if (Aliases.TryGetValue(text, out var exact)) return exact;

        // 去掉“模组 / mod / 整合包”等后缀再匹配。
        var cleaned = text
            .Replace("模组", "", StringComparison.OrdinalIgnoreCase)
            .Replace("整合包", "", StringComparison.OrdinalIgnoreCase)
            .Replace("mod", "", StringComparison.OrdinalIgnoreCase)
            .Trim();
        if (cleaned.Length > 0 && Aliases.TryGetValue(cleaned, out var cleanedMatch)) return cleanedMatch;

        return text;
    }

    public static bool HasAlias(string query) =>
        Aliases.ContainsKey((query ?? "").Trim());

    private static readonly ConcurrentDictionary<string, string> Resolved = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 先查本地别名；未收录的中文名再去 MC 百科搜索一次，提取括号里的英文名。
    /// 这样不需要把 PCL 的整份 WikiEntries 数据库打进程序。
    /// </summary>
    public static async Task<string> ResolveAsync(string query, CancellationToken ct = default)
    {
        var text = (query ?? "").Trim();
        if (text.Length == 0) return text;

        var local = Expand(text);
        if (!string.Equals(local, text, StringComparison.OrdinalIgnoreCase)) return local;

        if (!Regex.IsMatch(text, @"[\u4e00-\u9fbb]")) return text;
        if (Resolved.TryGetValue(text, out var cached)) return cached;

        // 1) 内置 WikiEntries 数据库（离线可用，最全）
        try
        {
            LoadWikiEntries();
            var wikiHit = LookupWiki(text);
            if (!string.IsNullOrWhiteSpace(wikiHit))
            {
                Resolved[text] = wikiHit!;
                return wikiHit!;
            }
        }
        catch (Exception ex) { Log.Warn("内置中文名库查询失败：" + ex.Message); }

        using var aliasTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        aliasTimeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            var url = "https://search.mcmod.cn/s?key=" + Uri.EscapeDataString(text);
            var html = await HttpService.GetStringAsync(url, aliasTimeout.Token);
            foreach (Match match in Regex.Matches(html,
                         @"<a[^>]+href=""https://www\.mcmod\.cn/class/\d+\.html""[^>]*>(.*?)</a>",
                         RegexOptions.Singleline))
            {
                var title = Regex.Replace(match.Groups[1].Value, "<.*?>", "");
                title = WebUtility.HtmlDecode(title).Trim();
                if (title.Length == 0) continue;

                var english = Regex.Match(title, @"\(([^()]*)\)\s*$");
                if (!english.Success) continue;
                var candidate = english.Groups[1].Value.Trim();
                if (candidate.Length <= 1 || !candidate.All(c => c < 128)) continue;

                var chinesePart = title[..title.LastIndexOf('(')].Trim();
                if (chinesePart.Length > 0 && !chinesePart.Contains(text) && !text.Contains(chinesePart)) continue;

                Resolved[text] = candidate;
                return candidate;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            Log.Warn("中文名解析超时，回退原词。");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            Log.Warn("中文名解析失败：" + ex.Message);
        }

        Resolved[text] = text;
        return text;
    }
}
