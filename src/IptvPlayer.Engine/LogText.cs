using System.Text.RegularExpressions;

namespace IptvPlayer.Engine;

/// <summary>Maakt tekst veilig voor error.log: stream-links en foutmeldingen kunnen de inlog van de provider bevatten.</summary>
public static partial class LogText
{
    // user:wachtwoord@ in een link, en username=/password=/token= in een query; ook Xtream-paden /live/<user>/<pass>/<id>.
    [GeneratedRegex(@"(?<=://)[^/\s:@]+:[^/\s@]+(?=@)|(?<=[?&;](?:username|user|password|pass|token)=)[^&\s""']+|(?<=/(?:live|movie|series|timeshift)/)[^/\s]+/[^/\s]+(?=/)", RegexOptions.IgnoreCase)]
    private static partial Regex Secrets();

    public static string Redact(string text) => Secrets().Replace(text, "***");
}
