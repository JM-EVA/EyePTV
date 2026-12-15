using System.Globalization;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace IptvPlayer.Desktop.Services;

/// <summary>Maakt van een logo-URL een klein plaatje. Een kapotte of lege URL geeft gewoon geen plaatje (nooit een fout).</summary>
public sealed class UrlToImageConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string s || string.IsNullOrWhiteSpace(s)) return null;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
        if (IptvPlayer.Engine.HostPolicy.IsPrivateUrl(uri)) return null; // een lijst mag je app geen plaatjes laten ophalen bij apparaten in je eigen netwerk

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = uri;
            // Kleine logo's in de lijst: 64 px. Grotere plaatjes (posters) geven hun breedte op via ConverterParameter.
            bmp.DecodePixelWidth = parameter is string p && int.TryParse(p, out var w) && w > 0 ? Math.Min(w, 800) : 64;
            bmp.CacheOption = BitmapCacheOption.OnDemand;
            bmp.EndInit();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
