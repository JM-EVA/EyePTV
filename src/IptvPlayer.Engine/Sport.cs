using System.Text.RegularExpressions;

namespace IptvPlayer.Engine;

/// <summary>
/// Herkent sport aan woorden in de zendernaam, de groep en de programmatitel. De gids levert geen categorieën,
/// dus dit blijft een inschatting.
/// </summary>
public static class Sport
{
    public const string Other = "Overig";

    private static Regex Words(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Niet "transport" of "paspoort".
    private static readonly Regex Channel = Words(@"(?<!tran)(?<!pas)sport|\b(espn|dazn|viaplay|f1)\b|voetbal");

    // Volgorde telt: de eerste die past wint ("US Open Golf" is golf, geen tennis).
    private static readonly (string Name, Regex Pattern)[] Kinds =
    {
        ("Golf", Words(@"\bgolf\b|\bpga\b|ryder cup")),
        ("Voetbal", Words(@"voetbal|eredivisie|champions league|europa league|conference league|premier league|\bla ?liga\b|bundesliga|\bserie a\b|ligue 1|\bknvb\b|keuken kampioen|nations league|\bfootball\b|\bsoccer\b")),
        ("Motorsport", Words(@"formule ?[1e]\b|formula ?[1e]\b|\bf1\b|grand prix|motogp|\brally\b|indycar|motorsport|superbike|motorcross")),
        ("Tennis", Words(@"tennis|\batp\b|\bwta\b|wimbledon|roland garros|us open|australian open|davis cup")),
        ("Wielrennen", Words(@"wielrennen|\bcycling\b|tour de france|giro d'italia|vuelta|veldrijden|cyclocross|parijs-roubaix|amstel gold")),
        ("Darts", Words(@"\bdarts\b|\bpdc\b")),
        ("Vechtsport", Words(@"\bboksen\b|\bboxing\b|\bufc\b|\bmma\b|kickboks")),
        ("Wintersport", Words(@"schaatsen|\bski(ën|ing)?\b|biatlon|snowboard|wintersport")),
    };

    // Overige sport die ook op een gewone zender herkenbaar is.
    private static readonly Regex General = Words(@"\bhockey\b|volleybal|basketbal|\bnba\b|\bnfl\b|handbal|atletiek|olympisch|snooker|\brugby\b|studio sport|nos sport|sportjournaal|paardensport|zwemmen");

    /// <summary>Alle soorten, in de volgorde van het filter.</summary>
    public static IReadOnlyList<string> Categories { get; } =
        new[] { "Voetbal", "Motorsport", "Tennis", "Wielrennen", "Darts", "Golf", "Vechtsport", "Wintersport", Other };

    public static bool IsSportChannel(PersonalChannel channel) =>
        Channel.IsMatch(channel.Group) || Channel.IsMatch(channel.Name) || Channel.IsMatch(channel.DisplayName);

    /// <summary>De soort sport van een programma, of null als het (op een gewone zender) geen sport lijkt.</summary>
    public static string? Classify(Programme programme, bool onSportChannel)
    {
        // Op een gewone zender alleen de titel: beschrijvingen noemen te vaak terloops een sport.
        var text = onSportChannel ? programme.Title + " " + programme.Description : programme.Title;
        foreach (var (name, pattern) in Kinds)
            if (pattern.IsMatch(text)) return name;
        return onSportChannel || General.IsMatch(programme.Title) ? Other : null;
    }
}
