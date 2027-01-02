using System.Reflection;

namespace Stemline.Core;

/// <summary>Uygulama sürümü tek yerden okunur (csproj &lt;Version&gt;).</summary>
public static class AppVersion
{
    public const string Fallback = "1.5.0";

    public static string Current
    {
        get
        {
            var assembly = typeof(AppVersion).Assembly;
            var info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(info))
            {
                var plus = info.IndexOf('+');
                return plus >= 0 ? info[..plus] : info;
            }
            var version = assembly.GetName().Version;
            return version != null ? $"{version.Major}.{version.Minor}.{version.Build}" : Fallback;
        }
    }
}
