using CommunityToolkit.Mvvm.DependencyInjection;
using PhoenixReadCopilot.Core.Contracts.Services;

namespace PhoenixReadCopilot.Core.Helpers;

internal static class LocalizationExtensions
{
    private static readonly ILocalizationService _localizationService =
        Ioc.Default.GetRequiredService<ILocalizationService>();

    extension(string resourceKey)
    {
        internal string GetLocalized()
        {
            return _localizationService.GetString(resourceKey);
        }

        internal string GetLocalized(params object[] args)
        {
            return _localizationService.GetString(resourceKey, args);
        }

        internal string GetLocalizedPlural(int count, string singularKey, params object[] args)
        {
            string key = count == 1 ? singularKey : resourceKey;
            return _localizationService.GetString(key, args);
        }
    }
}
