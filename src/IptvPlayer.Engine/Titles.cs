using System.Text.RegularExpressions;

namespace IptvPlayer.Engine;

/// <summary>Titels van films en series: zonder landcode tonen, en versies van dezelfde titel herkennen.</summary>
public static class Titles
{
    // Alleen bekende codes, in hoofdletters en met een streepje of |…|: zo blijft een titel als "IT: Chapter Two" heel.
    private const string Codes = "NL|EN|FR|DE|BE|UK|US|PL|ES|IT|PT|TR|AR|NF";
    private static readonly Regex Prefix = new(@"^\s*(?:\|(?<c>" + Codes + @")\||(?<c>" + Codes + @")\s*-)\s*(?=\S)", RegexOptions.Compiled);

    // Kwaliteit en taal maken er een andere versie van, geen andere titel. Het jaartal en "(US)" blijven wel meetellen.
    private static readonly Regex Variant = new(
        @"\b(4K|UHD|FHD|HD|SD|HEVC|1080p|720p)\b|[\(\[]\s*(NL|NL Gesproken|Nederlands|FR|PL|MULTI|MULTI SUB|FRENCH ENG-SUB)\s*[\)\]]",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string Clean(string name) => Prefix.Replace(name, "");

    /// <summary>"NL", "EN"…; null zonder landcode.</summary>
    public static string? Language(string name) => Prefix.Match(name) is { Success: true } m ? m.Groups["c"].Value : null;

    /// <summary>De kwaliteit die in de naam staat ("4K", "HD"…); null als er niets staat.</summary>
    public static string? Quality(string name) =>
        Variant.Matches(name).Select(m => m.Value).FirstOrDefault(v => v[0] is not ('(' or '['))?.ToUpperInvariant();

    /// <summary>Gelijk voor alle versies van één film of serie.</summary>
    public static string Key(string name) => TextUtil.NormalizeLoose(Variant.Replace(Clean(name), " "));
}
