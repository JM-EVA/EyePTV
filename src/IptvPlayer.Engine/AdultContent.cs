using System.Text.RegularExpressions;

namespace IptvPlayer.Engine;

/// <summary>
/// Herkent erotiek aan de naam van de groep ("18| FOR ADULTS", "XXX") of het merk "[X]" voor een titel.
/// De app laat die nergens toe: <see cref="Library"/> gooit ze weg bij het ophalen en bij het lezen van bewaarde bestanden.
/// Woorden in een titel tellen bewust niet: "xXx" is een actiefilm en "18+" een leeftijdsgrens.
/// </summary>
public static class AdultContent
{
    private static readonly Regex GroupRx = new(
        @"(?<!\w)(adults?|xxx|porn\w*|erotic\w*|erotiek\w*|erotisch\w*|playboy|hustler|18\s*\+)(?!\w)|(?<!\d)18\s*\|",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TitleRx = new(
        @"^\s*\[\s*x\s*\]",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool IsAdult(string? group, string? name) =>
        (!string.IsNullOrEmpty(group) && GroupRx.IsMatch(group)) || (!string.IsNullOrEmpty(name) && TitleRx.IsMatch(name));

    public static bool IsAdult(PersonalChannel channel) => IsAdult(channel.Group, channel.Name);

    public static bool IsAdult(Channel channel) => IsAdult(channel.Group, channel.Name);
}
