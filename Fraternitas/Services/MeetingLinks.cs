namespace Fraternitas.Services;

public static class MeetingLinks
{
    public static string? ValidUrl(string? value)
    {
        var url = value?.Trim();
        return !string.IsNullOrEmpty(url) && url.Length <= 1000
            && Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            && !string.IsNullOrEmpty(uri.Host) ? url : null;
    }
}
